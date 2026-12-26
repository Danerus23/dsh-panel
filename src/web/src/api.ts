// Двери калитки, которыми пользуется S1. Ни одного имени движка: телефон видит только эти адреса
// (контракт §2). Ответ читается как JSON; машинные коды человеку не показываются — калитка кладёт
// готовую фразу в `message`, а экран показывает её как есть.
import { collectDeviceHints } from "./model/deviceHints";
import { getConnectionSnapshot } from "./connection/connectionState";
import { writesAllowed } from "./connection/machine";

export type SessionsPayload = {
  items: unknown[];
  total: number;
  shown: number;
  /** S4a: подсказка калитки «список мог измениться» (переигровки событий нет — R1 §5.2). */
  stale: boolean;
  /** S6: `"ok"` — пространства прочитаны и группы есть; `"unread"` — группировки нет (`t3` ADR-3). */
  grouping: unknown;
  workspaces: unknown[];
  ungrouped: unknown;
};

export type PagePayload = {
  records: unknown[];
  hasMore: boolean;
};

export class ApiFailure extends Error {
  readonly status: number;
  /** `true` — вход истёк (401): экран входа, а не «ошибка списка». */
  readonly unauthorized: boolean;

  constructor(status: number, message: string) {
    super(message);
    this.status = status;
    this.unauthorized = status === 401;
  }
}

const DEFAULT_TIMEOUT_MS = 12_000;

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

async function readJson(response: Response): Promise<Record<string, unknown> | null> {
  const type = response.headers.get("content-type") ?? "";
  if (!type.toLowerCase().includes("application/json")) return null;
  try {
    const value: unknown = await response.json();
    return isRecord(value) ? value : null;
  } catch {
    return null;
  }
}

/** Фраза отказа: слова калитки, иначе пусто — экран подставит свой ключ вместо кода. */
function wordsOf(body: Record<string, unknown> | null): string {
  const message = body?.["message"];
  return typeof message === "string" ? message : "";
}

async function call(
  path: string,
  init: RequestInit,
  timeoutMs: number = DEFAULT_TIMEOUT_MS,
): Promise<{ response: Response; body: Record<string, unknown> | null }> {
  // DEF-309: запись в ПАНЕЛЬ (не-GET) уходит только при подтверждённом ONLINE единого состояния
  // соединения (heartbeat L2). Ввод и ЛОКАЛЬНАЯ очередь офлайн живут на клиенте и этим сторожем
  // не блокируются (§8). GET по-прежнему пробует сеть. Вход (`POST /pair`) — не запись в панель:
  // он сам устанавливает доступ, поэтому не сторожется.
  const method = (init.method ?? "GET").toUpperCase();
  if (
    method !== "GET" &&
    method !== "HEAD" &&
    path !== "/pair" &&
    !writesAllowed(getConnectionSnapshot().status)
  ) {
    throw new ApiFailure(0, "");
  }
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    const response = await fetch(path, {
      ...init,
      credentials: "same-origin",
      cache: "no-store",
      headers: {
        "Content-Type": "application/json",
        Accept: "application/json",
        ...(init.headers ?? {}),
      },
      signal: controller.signal,
    });
    const body = await readJson(response);
    return { response, body };
  } catch {
    // Сеть/таймаут: слов от калитки нет — экран скажет своё, а не машинное «network».
    throw new ApiFailure(0, "");
  } finally {
    clearTimeout(timer);
  }
}

function failed(response: Response, body: Record<string, unknown> | null): ApiFailure {
  return new ApiFailure(response.status, wordsOf(body));
}

function okOf(body: Record<string, unknown> | null): boolean {
  return body?.["ok"] === true;
}

function numberField(value: unknown): number {
  return typeof value === "number" && Number.isFinite(value) && value > 0 ? value : 0;
}

// ── вход ─────────────────────────────────────────────────────────────────────────────────────
/** `POST /pair` — шесть цифр. Успех только по `200` и `{ok:true}`; фраза отказа — словами. */
export async function pair(code: string): Promise<string> {
  const { response, body } = await call("/pair", {
    method: "POST",
    body: JSON.stringify({ code, ...(await collectDeviceHints()) }),
  });
  if (!response.ok || !okOf(body)) throw failed(response, body);
  return wordsOf(body);
}

// ── список ───────────────────────────────────────────────────────────────────────────────────
/** G1: дверь-подсказка «список мог измениться» — SSE, только кадры `stale` (без аттрибутов сессии). */
export const LIST_LIVE_PATH = "/api/phone/list/live";

/** `GET /api/phone/sessions` — только корневые, лимит 50, `{items,total,shown,stale}`. */
export async function loadSessions(): Promise<SessionsPayload> {
  const { response, body } = await call("/api/phone/sessions", { method: "GET" });
  if (!response.ok || body === null || !okOf(body) || !Array.isArray(body["items"]))
    throw failed(response, body);
  const items = body["items"] as unknown[];
  return {
    items,
    total: Math.max(numberField(body["total"]), items.length),
    shown: Math.max(numberField(body["shown"]), items.length),
    stale: body["stale"] === true,
    grouping: body["grouping"],
    workspaces: Array.isArray(body["workspaces"]) ? (body["workspaces"] as unknown[]) : [],
    ungrouped: body["ungrouped"],
  };
}

// ── догон «раньше» ───────────────────────────────────────────────────────────────────────────
/** `POST /api/session/page` — та же нормализованная запись, что и у потока (контракт §2.4). */
export async function loadPage(
  sessionId: string,
  throughSeq: number,
  beforeSeq: number | null,
): Promise<PagePayload> {
  const request: Record<string, unknown> = {
    address: { kind: "session", sessionId },
    throughSeq,
    maxMessages: 50,
  };
  if (beforeSeq !== null) request["beforeSeq"] = beforeSeq;
  const { response, body } = await call("/api/session/page", {
    method: "POST",
    body: JSON.stringify({ args: { request } }),
  });
  if (!response.ok || body === null || !okOf(body) || !Array.isArray(body["records"]))
    throw failed(response, body);
  return { records: body["records"] as unknown[], hasMore: body["hasMore"] === true };
}

// ── вопрос агента ───────────────────────────────────────────────────────────────
/** `GET /api/phone/question` — состояние вопроса. Это СОСТОЯНИЕ, а не ошибка: `none` — законный ответ. */
export async function loadQuestion(): Promise<Record<string, unknown>> {
  const { response, body } = await call("/api/phone/question", { method: "GET" });
  if (!response.ok || body === null) throw failed(response, body);
  return body;
}

/** `POST /answer` — все ответы одним вызовом; успех только по `200` и `{ok:true}`. */
export async function sendAnswer(eventId: string, answers: unknown[]): Promise<string> {
  const { response, body } = await call("/answer", {
    method: "POST",
    body: JSON.stringify({ eventId, answers }),
  });
  if (!response.ok || !okOf(body)) throw failed(response, body);
  return wordsOf(body);
}

/** `POST /cancel` — отмена хода; JSON-ответ (не 303/HTML), поэтому «отменено» решает конверт. */
export async function sendCancel(eventId: string): Promise<string> {
  const { response, body } = await call("/cancel", {
    method: "POST",
    body: JSON.stringify({ eventId }),
  });
  if (!response.ok || !okOf(body)) throw failed(response, body);
  return wordsOf(body);
}

// ── S3: задача, стоп, очередь ────────────────────────────────────────────────────────────────
//
// Пять дверей (контракт §2–§6) отвечают ГОТОВОЙ фразой в `message` — экран показывает её как
// есть и своих слов под код не придумывает. Сроки клиента — с запасом к срокам дверей
// (D1/D3/D5 12 с, D2 22 с, D4 3,5 с): ждать дольше двери нет смысла — ответа уже не будет.

export const PROMPT_TIMEOUT_MS = 14_000;
/**
 * Срок клиента у двери С ФОТО — 60 с (контракт t1 §2.3: чтение 40 с + ответ 45 с у двери,
 * защёлка 48 с; клиент обязан ждать дольше двери, иначе «принято» теряется на медленном
 * канале). У текстовой двери срок остаётся 14 с — он строкой выше.
 */
export const PROMPT_IMAGE_TIMEOUT_MS = 60_000;
export const NEW_TASK_TIMEOUT_MS = 24_000;
/**
 * Срок клиента у создания С ФОТО — 75 с (`_team\s6\t12-vlozheniya.md` §5, ADR-3): у двери ответ 55 с,
 * защёлка 58 с, и клиент обязан ждать ДОЛЬШЕ защёлки, иначе «создано» теряется на медленном канале,
 * а человек нажимает второй раз. Число — одна строка t6 в чужом проекте, и она здесь.
 */
export const NEW_TASK_IMAGE_TIMEOUT_MS = 75_000;
export const STOP_TIMEOUT_MS = 14_000;
export const QUEUE_TIMEOUT_MS = 8_000;

/** `200` D1/D2: `accepted` — только при `true`; `requestId` — эхо того, что отправляли. */
export type TaskAnswer = {
  sessionId: string;
  requestId: string;
  repeated: boolean;
  message: string;
};
/**
 * Два режима ОДНОЙ двери (контракт §3): `queue` — следующим ходом, `steer` — следующим шагом
 * ТЕКУЩЕГО хода («вклиниться»). Текущий вызов модели не прерывается ни в одном из них.
 */
export type PromptMode = "queue" | "steer";

/** `200` D3: два честных исхода — `stopped` и `idle` (второй — не ошибка). */
export type StopAnswer = { stopped: boolean; state: string; message: string };

/** `200` D5: `removed` и `gone` одинаково успешны (контракт §6.3). */
export type RemoveAnswer = { state: string; message: string };

function stringField(body: Record<string, unknown> | null, name: string): string {
  const value = body?.[name];
  return typeof value === "string" ? value : "";
}

/** `POST /api/phone/prompt` — задача в СУЩЕСТВУЮЩУЮ сессию. Успех — только `200` и `accepted`.
 *  `requestId` идёт тот же, что в черновике: на нём держится безопасный повтор (§7.1).
 *
 *  ФОТО — МАССИВОМ `images[]` (S3b-UI: серия до 5): дверь `prompt` с t6 принимает 1…5 картинок
 *  и кладёт их в содержание по порядку. Одиночное фото — тоже массив из одного: двух форм тела
 *  не держим, иначе телефон и калитка разошлись бы в том, как считать серию. */
export async function sendPrompt(
  sessionId: string,
  requestId: string,
  text: string,
  mode: PromptMode = "queue",
  images: readonly string[] | null = null,
): Promise<TaskAnswer> {
  // Тело — РОВНО те поля, что разрешает контракт §2.1: имя файла, тип и путь не уезжают никогда.
  // `mode` идёт ВСЕГДА (по умолчанию `queue`): так видно, какое из двух действий нажали.
  const body: Record<string, unknown> = { sessionId, requestId, text, mode };
  const withImage = images !== null && images.length > 0;
  if (withImage) body["images"] = [...images];
  const { response, body: answer } = await call(
    "/api/phone/prompt",
    { method: "POST", body: JSON.stringify(body) },
    // У двери с фото СВОЙ срок (60 с): ждать 14 с и объявить обрыв — значит потерять «принято»
    // на медленном канале (контракт §2.3).
    withImage ? PROMPT_IMAGE_TIMEOUT_MS : PROMPT_TIMEOUT_MS,
  );
  if (!response.ok || answer === null || !okOf(answer) || answer["accepted"] !== true)
    throw failed(response, answer);
  return {
    sessionId: stringField(answer, "sessionId") || sessionId,
    requestId: stringField(answer, "requestId") || requestId,
    repeated: false,
    message: stringField(answer, "message"),
  };
}
/** `POST /api/phone/new` — новый разговор и задача в него. `repeated` — повтор из карты калитки
 *  (второй разговор не создавался); человеку это не показывается, нужно проверкам.
 *
 *  S6: `workspaceId` ОБЯЗАТЕЛЕН (`t3` ADR-5): без него калитка отказывает `400` словами до движка —
 *  поэтому «Без группы» с телефона больше не появляется. Экран не посылает без выбора.
 */
export async function sendNewTask(
  requestId: string,
  text: string,
  workspaceId: string,
  images: readonly string[] | null = null,
): Promise<TaskAnswer> {
  // ФОТО — ТОЙ ЖЕ ФОРМОЙ, что у двери задачи (`images[]`, S3b): композер создания не отличается от
  // сессионного, и его скрепка обязана дойти до двери теми же байтами. Читает ли их дверь D2 —
  // вопрос калитки (t3 ADR-5 сегодня описывает тело без вложений); экран своих правил не выдумывает.
  const payload: Record<string, unknown> = { requestId, text, workspaceId };
  if (images !== null && images.length > 0) payload["images"] = [...images];
  const { response, body } = await call(
    "/api/phone/new",
    { method: "POST", body: JSON.stringify(payload) },
    images !== null && images.length > 0 ? NEW_TASK_IMAGE_TIMEOUT_MS : NEW_TASK_TIMEOUT_MS,
  );
  if (!response.ok || body === null || !okOf(body) || body["accepted"] !== true)
    throw failed(response, body);
  return {
    sessionId: stringField(body, "sessionId"),
    requestId: stringField(body, "requestId") || requestId,
    repeated: body["repeated"] === true,
    message: stringField(body, "message"),
  };
}

/** `POST /api/phone/stop` — отменить текущий ход. `stopped:false` — «уже не работает», не отказ. */
export async function sendStop(sessionId: string): Promise<StopAnswer> {
  const { response, body } = await call(
    "/api/phone/stop",
    { method: "POST", body: JSON.stringify({ sessionId }) },
    STOP_TIMEOUT_MS,
  );
  if (!response.ok || body === null || !okOf(body)) throw failed(response, body);
  return {
    stopped: body["stopped"] === true,
    state: stringField(body, "state"),
    message: stringField(body, "message"),
  };
}

/** `GET /api/phone/queue?session=…` — очередь одной сессии. Разбор по белому списку — в модели. */
export async function loadQueue(sessionId: string): Promise<Record<string, unknown>> {
  const { response, body } = await call(
    `/api/phone/queue?session=${encodeURIComponent(sessionId)}`,
    { method: "GET" },
    QUEUE_TIMEOUT_MS,
  );
  if (!response.ok || body === null || !okOf(body)) throw failed(response, body);
  return body;
}

/** `POST /api/phone/queue/remove` — убрать ОДИН пункт. Повтор идемпотентен по исходу (§6.3). */
export async function removeQueueItem(sessionId: string, itemId: string): Promise<RemoveAnswer> {
  const { response, body } = await call("/api/phone/queue/remove", {
    method: "POST",
    body: JSON.stringify({ sessionId, itemId }),
  });
  if (!response.ok || body === null || !okOf(body)) throw failed(response, body);
  return { state: stringField(body, "state"), message: stringField(body, "message") };
}

/**
 * ДЕЙСТВИЯ ОЧЕРЕДИ (S3b-UI, t9; двери t6): `steer` — отправить один пункт в текущий ход,
 * `edit` — править ТЕКСТ пункта. Свои адреса (не общая ветка), свой срок: у двери 12 с (t6) — у
 * клиента 14 с, иначе «принято» теряется на медленном канале.
 *
 * Тело — ровно `sessionId` + `itemId` (+`text` у правки): ни статуса, ни даты, ни фото.
 * `409` у steer — вклиниться некуда (спящий ход), `409` у edit — пункт с фото не правится; оба
 * приходят СЛОВАМИ калитки, экран их не пересказывает.
 */
export const QUEUE_ACTION_TIMEOUT_MS = 14_000;

/** `POST /api/phone/queue/steer`: `200 steered` — ушёл в текущий ход, `200 gone` — его уже нет. */
export async function steerQueueItem(sessionId: string, itemId: string): Promise<RemoveAnswer> {
  const { response, body } = await call(
    "/api/phone/queue/steer",
    { method: "POST", body: JSON.stringify({ sessionId, itemId }) },
    QUEUE_ACTION_TIMEOUT_MS,
  );
  if (!response.ok || body === null || !okOf(body)) throw failed(response, body);
  return { state: stringField(body, "state"), message: stringField(body, "message") };
}

/** `POST /api/phone/queue/edit`: только текст; фото-пункт отказывает калитка (409 словами). */
export async function editQueueItem(
  sessionId: string,
  itemId: string,
  text: string,
): Promise<RemoveAnswer> {
  const { response, body } = await call(
    "/api/phone/queue/edit",
    { method: "POST", body: JSON.stringify({ sessionId, itemId, text }) },
    QUEUE_ACTION_TIMEOUT_MS,
  );
  if (!response.ok || body === null || !okOf(body)) throw failed(response, body);
  return { state: stringField(body, "state"), message: stringField(body, "message") };
}
// ── чтение вложения (S3b-UI) ─────────────────────────────────────────────────────────────────
//
// ФОТО ЛЕНТЫ читаются ОДНОЙ дверью калитки (t5): `GET /api/phone/attachment?session=&id=&
// size=preview|full` — тело ответа БАЙТЫ картинки, а не JSON. Имя `session/attachment` движка
// телефон не знает; адрес строит эта функция, своих адресов наружу не бывает.
//
// Срок и защёлки двери (2 чтения разом, 10 отказов → пауза, кэш 5 минут) живут В КАЛИТКЕ —
// телефон их не повторяет, а просто не шлёт больше двух чтений сразу (см. `PhotoViewer.tsx`).

export const ATTACHMENT_READ_PATH = "/api/phone/attachment";

/** Адрес чтения вложения: `preview` — миниатюра ленты, `full` — кадр просмотра. */
export function attachmentUrl(
  sessionId: string,
  attachmentId: string,
  size: "preview" | "full" = "preview",
): string {
  const session = encodeURIComponent(sessionId);
  const id = encodeURIComponent(attachmentId);
  return `${ATTACHMENT_READ_PATH}?session=${session}&id=${id}&size=${size}`;
}

// ── S6: ПЕРЕИМЕНОВАНИЕ, ПРОСТРАНСТВА, ПАПКИ ──────────────────────────────────────────
//
// ДВЕ двери записи — свои адреса, а не общая ветка `/api/<имя>` (`t3` ADR-1): имена движка
// `session/rename` и `workspace/rename` в белый список НЕ входят, и телефон их не знает.
// Тело — ровно `{request:{…}}`: того же вида, что у прочих дверей движка (`t3` §4).
// Срок у клиента 14 с при двери 12 с: ждать дольше двери нет смысла.

export const SESSION_RENAME_PATH = "/api/phone/session/rename";
export const WORKSPACE_RENAME_PATH = "/api/phone/workspace/rename";
export const RENAME_TIMEOUT_MS = 14_000;

/** Ответ двери переименования: `cut` — движок всё-таки укоротил имя (тогда это надо сказать). */
export type RenameAnswer = { title: string; workspaceId: string; cut: boolean; message: string };

function renameAnswer(body: Record<string, unknown>, fallbackTitle: string): RenameAnswer {
  return {
    title: stringField(body, "title") || fallbackTitle,
    workspaceId: stringField(body, "workspaceId"),
    cut: body["cut"] === true,
    message: stringField(body, "message"),
  };
}

/** `POST /api/phone/session/rename` — имя сессии. Отказы приходят СЛОВАМИ калитки. */
export async function sendSessionRename(sessionId: string, title: string): Promise<RenameAnswer> {
  const { response, body } = await call(
    SESSION_RENAME_PATH,
    { method: "POST", body: JSON.stringify({ request: { sessionId, title } }) },
    RENAME_TIMEOUT_MS,
  );
  if (!response.ok || body === null || !okOf(body)) throw failed(response, body);
  return renameAnswer(body, title);
}

/** `POST /api/phone/workspace/rename` — имя пространства (`409` — имя занято, словами). */
export async function sendWorkspaceRename(
  workspaceId: string,
  title: string,
): Promise<RenameAnswer> {
  const { response, body } = await call(
    WORKSPACE_RENAME_PATH,
    { method: "POST", body: JSON.stringify({ request: { workspaceId, title } }) },
    RENAME_TIMEOUT_MS,
  );
  if (!response.ok || body === null || !okOf(body)) throw failed(response, body);
  return renameAnswer(body, title);
}

// ── ВОЛНА 8 (6.1): архив сессии и возврат из него ────────────────────────────────────────────
// Свои двери калитки (слова приходят в `message`): имён движка телефон не знает. Тело — плоское
// `{sessionId}` (калитка принимает и обёртку `request`). Успех — только 200 и `{ok:true}`.
const ARCHIVE_PATH = "/api/phone/session/archive";
const UNARCHIVE_PATH = "/api/phone/session/unarchive";

/** `POST /api/phone/session/archive` — сессия в архив (свайп/меню строки). */
export async function sendSessionArchive(sessionId: string): Promise<void> {
  const { response, body } = await call(ARCHIVE_PATH, {
    method: "POST",
    body: JSON.stringify({ sessionId }),
  });
  if (!response.ok || body === null || !okOf(body)) throw failed(response, body);
}

/** `POST /api/phone/session/unarchive` — «Вернуть» из undo-тоста (архив обратим). */
export async function sendSessionUnarchive(sessionId: string): Promise<void> {
  const { response, body } = await call(UNARCHIVE_PATH, {
    method: "POST",
    body: JSON.stringify({ sessionId }),
  });
  if (!response.ok || body === null || !okOf(body)) throw failed(response, body);
}
