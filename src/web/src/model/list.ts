// Строка списка сессий: разбор ответа калитки и СЛОВА состояния.
//
// Правило выбора состояния (контракт §3.1): «Ждёт ответа» важнее «Работает» важнее
// «Ещё не было задачи» важнее «Закончила». Цвет — не единственный носитель (WCAG 1.4.1),
// поэтому состояние всегда словом.

import { MAX_TITLE, LIST_LIMIT, WORKSPACES_MAX } from "../config";
import type { T } from "../words";
import type { WordKey } from "../i18n";

export type SessionItem = {
  sessionId: string;
  /** S6: пространство строки (`null` — ни в одном; такую рисует «Без группы»). */
  workspaceId: string | null;
  title: string | null;
  updatedAt: number;
  running: boolean;
  blank: boolean;
  question: boolean;
  turns: number;
  steps: number;
  inbox: number;
  outline: string;
};

export type SessionList = {
  items: SessionItem[];
  total: number;
  shown: number;
  /**
   * S6: состояние ЗНАНИЯ о пространствах, а не ошибка. `ok` — группы есть; `unread` — группировки
   * нет (старая калитка, отказ чтения пространств, >64 пространств/>4096 адресов) и список рисуется
   * плоским, как до S6 (`t3` ADR-3 п. 6: «третьего состояния нет»).
   */
  grouping: Grouping;
  /** Пространства В ПОРЯДКЕ РЕЕСТРА движка (`t3` ADR-3 п. 1); пусто при `grouping:"unread"`. */
  workspaces: WorkspaceItem[];
  /** Числа «Без группы» от калитки; `null` — не присланы (тогда считаем по видимым строкам). */
  ungrouped: GroupCounts | null;
};

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

/**
 * ЧЕТЫРЕ ЧИСЛА ГРУППЫ (`t3` ADR-4) — одни и те же у пространства и у «Без группы».
 * `sessions` — строки группы по правилу видимости телефона; `running` — хоть одна работает (в т. ч.
 * подчинённой); `waiting` — хоть одна ждёт ответа; `queued` — СУММА `inbox.nextTurn` по группе.
 */
export type GroupCounts = { sessions: number; running: number; waiting: number; queued: number };

/** Пространство в ответе списка: `since` — `createdAt` реестра (правило «по умолчанию», `t3` ADR-5). */
export type WorkspaceItem = { id: string; title: string; since: number } & GroupCounts;

/** Состояние знания о пространствах: `ok` — группы, `unread` — плоский список. */
export type Grouping = "ok" | "unread";

function text(value: unknown, max: number): string {
  if (typeof value !== "string") return "";
  const trimmed = value.trim();
  return trimmed.length > max ? trimmed.slice(0, max) : trimmed;
}

function count(value: unknown): number {
  return typeof value === "number" && Number.isFinite(value) && value > 0 ? Math.floor(value) : 0;
}

/**
 * Одна строка из ответа калитки. Поля читаются ПОИМЁННО: чего нет в белом списке — того нет
 * и в модели. Строка без `sessionId` отбрасывается (это поломка, а не сессия).
 */
export function parseSession(raw: unknown): SessionItem | null {
  if (!isRecord(raw)) return null;
  const sessionId = text(raw["sessionId"], 128);
  if (sessionId === "") return null;
  const stats = isRecord(raw["stats"]) ? raw["stats"] : {};
  const inbox = isRecord(raw["inbox"]) ? raw["inbox"] : {};
  const outlineRaw = Array.isArray(raw["outline"]) ? raw["outline"] : [];
  const lastOutline = outlineRaw.length > 0 ? outlineRaw[outlineRaw.length - 1] : null;
  const outline = isRecord(lastOutline) ? text(lastOutline["response"], 120) : "";
  const title = raw["title"] === null ? null : text(raw["title"], MAX_TITLE);
  return {
    sessionId,
    workspaceId: text(raw["workspaceId"], 128) || null,
    title: title === "" ? null : title,
    updatedAt: count(raw["updatedAt"]),
    running: raw["running"] === true,
    blank: raw["blank"] === true,
    question: raw["question"] === true,
    turns: count(stats["turns"]),
    steps: count(stats["steps"]),
    // БЕЙДЖ — ТОЛЬКО ТА ОЧЕРЕДЬ, КОТОРУЮ ТЕЛЕФОН МОЖЕТ ПОКАЗАТЬ И УБРАТЬ (замечание владельца
    // 15.11.2026): вклинившиеся пункты уже ушли в ТЕКУЩИЙ ход (`nextStep`) — их в очереди нет,
    // и «2» при пустой очереди было ложью. Считаем только `nextTurn`.
    inbox: count(inbox["nextTurn"]),
    outline,
  };
}

/**
 * Ответ целиком: `items` — как есть, но каждая строка проходит разбор и лимит 50.
 *
 * S6: тот же ответ несёт пространства. Читаем их ТОЛЬКО когда калитка сказала `grouping:"ok"` и
 * прислала массив: иначе — плоский список, как до S6. Членства и путей в модели нет и не бывает
 * (`03` п. 4: источник правды — реестр движка); `workspaceId` — единственное новое поле строки.
 */
export function parseList(payload: {
  items: unknown[];
  total: number;
  shown: number;
  grouping?: unknown;
  workspaces?: unknown[];
  ungrouped?: unknown;
}): SessionList {
  const items: SessionItem[] = [];
  for (const raw of payload.items.slice(0, LIST_LIMIT)) {
    const item = parseSession(raw);
    if (item !== null) items.push(item);
  }

  const grouping: Grouping =
    payload.grouping === "ok" && Array.isArray(payload.workspaces) ? "ok" : "unread";

  const workspaces: WorkspaceItem[] = [];
  if (grouping === "ok") {
    for (const raw of (payload.workspaces ?? []).slice(0, WORKSPACES_MAX)) {
      const item = parseWorkspace(raw);
      if (item !== null) workspaces.push(item);
    }
  }

  const ungrouped = isRecord(payload.ungrouped) ? parseCounts(payload.ungrouped) : null;

  return {
    items,
    total: Math.max(payload.total, items.length),
    shown: Math.min(payload.shown, items.length),
    // Пустой список пространств при `grouping:"ok"` — законный ответ (чистая установка): группы
    // строятся НЕЗАВИСИМО от строк (`t3` ADR-3 п. 9), и заголовки видны — иначе в них не переименовать.
    grouping: grouping === "ok" && workspaces.length > 0 ? "ok" : "unread",
    workspaces: workspaces.length > 0 && grouping === "ok" ? workspaces : [],
    ungrouped: grouping === "ok" ? ungrouped : null,
  };
}

/** Одно пространство из ответа: без `id` запись отбрасывается — это поломка, а не пространство. */
export function parseWorkspace(raw: unknown): WorkspaceItem | null {
  if (!isRecord(raw)) return null;
  const id = text(raw["id"], 128);
  if (id === "") return null;
  return {
    id,
    title: text(raw["title"], MAX_TITLE),
    since: count(raw["since"]),
    ...parseCounts(raw),
  };
}

/** Четыре числа группы; чего нет — тот ноль (не «неизвестно»: калитка считает их всегда). */
function parseCounts(raw: Record<string, unknown>): GroupCounts {
  return {
    sessions: count(raw["sessions"]),
    running: count(raw["running"]),
    waiting: count(raw["waiting"]),
    queued: count(raw["queued"]),
  };
}

/**
 * Ключ слова состояния. Порядок важен: вопрос — сильнее работы.
 * `questionSessionId` — корневая сессия висящего вопроса из опроса (2 с): метка в списке
 * ставится по нему, а не ждёт ответа списка (10 с), иначе карточка и строка расходятся.
 */
export function stateWordKey(item: SessionItem, questionSessionId: string | null = null): WordKey {
  if (item.question || (questionSessionId !== null && questionSessionId === item.sessionId)) {
    return "PhoneWebStateWaiting";
  }
  if (item.running) return "PhoneWebStateRunning";
  if (item.blank) return "PhoneWebStateBlank";
  return "PhoneWebStateDone";
}
/** Тон состояния — цвет и значок вместе со словом (карточка 32a О-3; `10-foundations.md` §3.1).
 *  Порядок — ТОТ ЖЕ, что у слова: одна правда, две выдачи (слово и тон). */
export type StateTone = "warn" | "accent" | "neutral" | "good";

const TONE: Partial<Record<WordKey, StateTone>> = {
  PhoneWebStateWaiting: "warn",
  PhoneWebStateRunning: "accent",
  PhoneWebStateBlank: "neutral",
  PhoneWebStateUnknown: "neutral",
  PhoneWebStateDone: "good",
};

/** Тон по слову состояния — ТА ЖЕ таблица, что у `stateTone` (одна правда, две выдачи). */
export function toneForWord(key: WordKey): StateTone {
  return TONE[key] ?? "good";
}

/** Тон по тем же трём флагам, что и слово. Неизвестное слово — «закончила»: так решает слово. */
export function stateTone(item: SessionItem, questionSessionId: string | null = null): StateTone {
  return toneForWord(stateWordKey(item, questionSessionId));
}

/**
 * DEF-315 (вердикт владельца 15.12): без подтверждённой панели последнее «Работает» — не факт о
 * текущем ходе. Показываем нейтральное статичное «Состояние неизвестно» (без кольца/пульса);
 * завершённое («Закончила» и т.д.) не трогаем — оно остаётся фактом. В ONLINE — как раньше.
 */
export function stateForConnection(
  key: WordKey,
  online: boolean,
): { key: WordKey; tone: StateTone } {
  if (!online && key === "PhoneWebStateRunning") {
    return { key: "PhoneWebStateUnknown", tone: toneForWord("PhoneWebStateUnknown") };
  }
  return { key, tone: toneForWord(key) };
}

export type ListRow = {
  item: SessionItem;
  href: string;
  title: string;
  state: string;
  /** Тон для значка состояния: слово остаётся, цвет — второй носитель. */
  tone: StateTone;
  /** Фраза для чтения с экрана («В очереди: 3») — видимое число кратно ей. */
  inbox: string | null;
  /** То же число — для видимого бейджа: счётчик приметой «строка нажимаема», а не фразой. */
  inboxCount: number | null;
};

/** Готовая строка для разметки: имя, слово состояния, «в очереди» (только когда > 0). */
export function toRow(
  item: SessionItem,
  t: T,
  questionSessionId: string | null = null,
  online = true,
): ListRow {
  const shown = stateForConnection(stateWordKey(item, questionSessionId), online);
  return {
    item,
    href: `/?session=${encodeURIComponent(item.sessionId)}`,
    title: item.title ?? t("PhoneWebUntitled"),
    state: t(shown.key),
    tone: shown.tone,
    inbox: item.inbox > 0 ? t("PhoneWebInboxFormat", item.inbox) : null,
    inboxCount: item.inbox > 0 ? item.inbox : null,
  };
}

/**
 * Строки, которые телефон ПОКАЗЫВАЕТ. `blank` (сессия без единой задачи) скрывается, как в DSH
 * (слово владельца 11.11.2026); исключение — строка с висящим вопросом: вопрос не пустота (D1 §6).
 * `questionSessionId` — корневая сессия вопроса из опроса (2 с): метка не ждёт ответа списка.
 */
export function visibleItems(
  items: SessionItem[],
  questionSessionId: string | null = null,
): SessionItem[] {
  return items.filter(
    (item) =>
      !item.blank ||
      item.question ||
      (questionSessionId !== null && questionSessionId === item.sessionId),
  );
}

/**
 * Числа списка на экране: `count` — ВИДИМЫЕ строки («Сессий: N» = видимым, D1 §6), `total` —
 * `total` калитки минус скрытые на этой странице (хвост «Показаны последние N из M»).
 * `truncated` — обрезка была (`shown < total`): только она даёт право печатать хвост.
 */
export function visibleCounts(
  list: SessionList,
  questionSessionId: string | null = null,
): { count: number; total: number; truncated: boolean } {
  const shown = visibleItems(list.items, questionSessionId);
  const hidden = list.items.length - shown.length;
  return {
    count: shown.length,
    total: Math.max(list.total - hidden, shown.length),
    truncated: list.shown < list.total,
  };
}

// ── S6: ГРУППЫ ПРОСТРАНСТВ ─────────────────────────────────────────────────────────────────────
//
// Группа — это пространство реестра и его ВИДИМЫЕ строки. Членства телефон не знает и не выдумывает:
// принадлежность строки говорит калитка полем `workspaceId` (`t3` ADR-3). Своего порядка групп нет:
// порядок — ПОРЯДОК РЕЕСТРА, как у DSH (слово владельца).
//
// «Без группы» — ПСЕВДОГРУППА КЛИЕНТА: в `workspaces` её нет (`t3` ADR-3 п. 5). Она стоит последней
// и рисуется только когда в ней есть строки (или калитка назвала их число): пустой группы не рисуем.

export type SessionGroup = {
  /** `id` пространства или `""` у «Без группы» — ключ для состояния сворачивания. */
  key: string;
  /** Имя пространства как есть; у «Без группы» — пустая строка (слово берёт экран). */
  title: string;
  ungrouped: boolean;
  rows: ListRow[];
  /**
   * Числа сводки. Когда калитка их прислала — они СЧИТАНЫ ПО ВСЕМ строкам движка (`t3` ADR-4),
   * а не по показанным 50; когда нет — считаны по видимым строкам и `counted=false`.
   */
  counts: GroupCounts;
  /** `true` — числа от калитки; `false` — посчитаны здесь по видимым строкам. */
  counted: boolean;
};

/** Четыре числа по ВИДИМЫМ строкам: та же правда, что у калитки, но в пределах показанного. */
export function rowsCounts(rows: readonly ListRow[]): GroupCounts {
  let running = 0;
  let waiting = 0;
  let queued = 0;
  for (const row of rows) {
    if (row.tone === "accent") running += 1;
    if (row.tone === "warn") waiting += 1;
    queued += row.inboxCount ?? 0;
  }
  return { sessions: rows.length, running, waiting, queued };
}

/**
 * Группы списка. `grouping:"unread"` — пустой массив: экран рисует плоский список (как до S6).
 *
 * Группа без видимых строк ОСТАЁТСЯ в списке: иначе в неё нельзя было бы переименовать пространство
 * (`t3` ADR-3 п. 9), а сводки у неё нет (`groupSummary` вернёт `null`).
 */
export function groupRows(list: SessionList, rows: readonly ListRow[]): SessionGroup[] {
  if (list.grouping !== "ok" || list.workspaces.length === 0) return [];

  const groups: SessionGroup[] = list.workspaces.map((space) => ({
    key: space.id,
    title: space.title,
    ungrouped: false,
    rows: [],
    counts: {
      sessions: space.sessions,
      running: space.running,
      waiting: space.waiting,
      queued: space.queued,
    },
    counted: true,
  }));

  const byId = new Map(groups.map((group) => [group.key, group]));
  /** Строки без пространства из реестра: неизвестный `id` тоже сюда — иначе строка бы ПРОПАЛА. */
  const loose: ListRow[] = [];

  for (const row of rows) {
    const id = row.item.workspaceId;
    const group = id === null ? undefined : byId.get(id);
    if (group === undefined) loose.push(row);
    else group.rows.push(row);
  }

  const ungrouped = list.ungrouped;
  const looseCounts = ungrouped === null ? rowsCounts(loose) : ungrouped;

  // «Без группы» — только когда ей есть что показать: строки или число от калитки.
  if (loose.length > 0 || looseCounts.sessions > 0) {
    groups.push({
      key: "",
      title: "",
      ungrouped: true,
      rows: loose,
      counts:
        ungrouped === null
          ? looseCounts
          : { ...looseCounts, sessions: Math.max(looseCounts.sessions, loose.length) },
      counted: ungrouped !== null,
    });
  }

  return groups;
}

/** Состояние группы: знак, тон и слово — ТОТ ЖЕ порядок, что у строки (вопрос сильнее работы). */
export type GroupSummary = {
  tone: StateTone;
  wordKey: WordKey;
  queued: number;
};

/**
 * Сводка свёрнутой (и развёрнутой — орган не переезжает) группы.
 * `waiting > 0` → вопрос; иначе `running > 0` → работа; иначе `sessions > 0` → «закончили»;
 * пустая группа сводки не имеет (`null`) — нечего summarить, и «галочка» была бы ложью.
 */
export function groupSummary(counts: GroupCounts): GroupSummary | null {
  if (counts.waiting > 0) {
    return { tone: "warn", wordKey: "PhoneWebGroupStateWaiting", queued: counts.queued };
  }
  if (counts.running > 0) {
    return { tone: "accent", wordKey: "PhoneWebGroupStateRunning", queued: counts.queued };
  }
  if (counts.sessions > 0) {
    return { tone: "good", wordKey: "PhoneWebGroupStateDone", queued: counts.queued };
  }
  return null;
}

/**
 * Пространство ПО УМОЛЧАНИЮ при создании сессии — ПЕРВОЕ В ПОРЯДКЕ РЕЕСТРА.
 *
 * ⚠️ Это СЛОВО ВЛАДЕЛЬЦА 16.11.2026 (r2, дословно): «Пространство должно ставить по умолчанию первое,
 * потом когда появятся мультидоступ то будет ставиться первое доступное пользователю». Оно отменяет
 * прежнее правило проекта (t3 ADR-5 п. 3 — «пространство с самой свежей сессией»): правда о порядке —
 * реестр движка, и порядок групп на экране тот же, поэтому «первое» совпадает с первой группой списка.
 *
 * Правило будущего мультидоступа записано здесь же, чтобы потом не переписывать вид: «первое» =
 * первое ДОСТУПНОЕ этому пользователю. Сегодня прав не разграничиваем («все как администраторы»),
 * поэтому «доступное» = «всё»: меняется только список, порядок остаётся реестровым.
 */
export function defaultWorkspace(list: SessionList | null): WorkspaceItem | null {
  if (list === null || list.grouping !== "ok" || list.workspaces.length === 0) return null;
  return list.workspaces[0] ?? null;
}
