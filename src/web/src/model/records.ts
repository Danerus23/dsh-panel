// Лента сессии: нормализация записей калитки, склейка живого хода с готовым ответом
// и слияние страниц «раньше».
//
// Виды записей — ровно белый список контракта §2.2: turn, user, assistant, tool-call,
// tool-result, turn-end. Всё остальное (system/message, request/header, tool-аргументы)
// до этой модели не доходит вовсе — калитка их не отдаёт, а разбор всё равно проверяет вид.

import { MAX_FEED_TEXT } from "../config";
import type { T } from "../words";

export type TurnRecord = {
  type: "turn";
  seq: number;
  time: number;
  turn: number;
  /**
   * DEF-332: шапка синтезирована калиткой для обрезанного снимка — начало хода не загружено.
   * Это пометка о загруженном, а не выдуманное содержимое: показывается словами в шапке хода.
   */
  partial?: boolean;
};
export type UserRecord = {
  type: "user";
  seq: number;
  time: number;
  text: string;
  /** Вложение, которое телефону не показать картинкой (не фото) — остаётся строкой-подписью. */
  attachment: boolean;
  /**
   * id ФОТО вложений — по одному на снимок, в порядке отправки (t6: `attachments` записи).
   * Показываются группой 64 (кадр `B-group`), байты берёт дверь чтения вложения (t5).
   */
  photoIds: string[];
};
export type AssistantRecord = { type: "assistant"; seq: number; time: number; text: string };
/**
 * DEF-279 (слово владельца 13.12): размышление шага — ОТДЕЛЬНЫЙ вид записи того же потока.
 * Текст — блоки `reasoning` сообщения шага; калитка уже замаскировала пути и обрезала его
 * (`MaxReasoning` = 4000 знаков), клиент сторожит повторно тем же `clampText`.
 */
export type ReasoningRecord = { type: "reasoning"; seq: number; time: number; text: string };
export type ToolCallRecord = {
  type: "tool-call";
  seq: number;
  time: number;
  name: string;
  callId: string;
};
export type ToolResultRecord = {
  type: "tool-result";
  seq: number;
  time: number;
  callId: string;
  failed: boolean;
};
export type TurnEndRecord = {
  type: "turn-end";
  seq: number;
  time: number;
  turn: number;
  ok: boolean;
  reason: string;
};

export type FeedRecord =
  | TurnRecord
  | UserRecord
  | AssistantRecord
  | ReasoningRecord
  | ToolCallRecord
  | ToolResultRecord
  | TurnEndRecord;

/** Недописанный ответ агента: живёт отдельно от записей и снимается, когда пришёл готовый. */
export type Draft = {
  attemptId: string;
  turn: number;
  step: number;
  startedAfterSeq: number;
  text: string;
};

export type AssistantFrame = {
  phase: "start" | "text" | "end";
  attemptId: string;
  index?: number;
  text?: string;
  outcome?: { kind?: string; eventType?: string; seq?: number };
};

export type Snapshot = {
  header: { id: string; createdAt: number; title: string | null };
  cursor: number;
  hasMore: boolean;
  records: unknown[];
  assistantDraft: Draft | null;
};

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function num(value: unknown): number {
  return typeof value === "number" && Number.isFinite(value) ? value : 0;
}

function str(value: unknown, max: number = 200): string {
  if (typeof value !== "string") return "";
  return value.length > max ? `${value.slice(0, max)}…` : value;
}

/** Текст блока ≤ 20 000 знаков: больше калитка режет сама, клиент сторожит повторно. */
function clampText(value: unknown): string {
  return typeof value === "string" ? str(value, MAX_FEED_TEXT) : "";
}
/** Сколько миниатюр видно в группе до плитки «+N» (кадр `B-group`: 3 + «+2» на 5 фото). */
export const PHOTO_GROUP_VISIBLE = 3;

/**
 * Плитка «+N»: СКОЛЬКО ФОТО СКРЫТО за тремя видимыми (5 → «+2», 4 → «+1», 3 и меньше → нет плитки).
 *
 * ⚠️ Кадр `B-group` (R3, голос владельца) считает именно СКРЫТЫЕ: 5 фото = 3 миниатюры + «+2».
 * Формулу «одна миниатюра + «N−1»» (из текста контракта t8) кадр не подтверждает — там три
 * миниатюры; вид заморожен кадром, новых решений здесь не принимаем.
 */
export function groupMore(total: number): number {
  return Math.max(0, Math.max(0, total) - Math.min(Math.max(0, total), PHOTO_GROUP_VISIBLE));
}

/** Форма id вложения двери (t5): `sha256:` и 64 шестнадцатеричных знака. Всё прочее — не фото. */
const ATTACHMENT_ID = /^sha256:[0-9a-f]{64}$/u;

/** Сколько фото берём из записи: предел 5 — норма ленты (R4), больше калитка не отдаст. */
export const PHOTO_MAX_IN_RECORD = 5;

/** id фото из записи: только годная форма, без повторов, не больше пяти (мусор молча отброшен). */
export function photoIdsOf(raw: unknown): string[] {
  if (!Array.isArray(raw)) return [];
  const out: string[] = [];
  for (const item of raw) {
    if (typeof item !== "string" || !ATTACHMENT_ID.test(item)) continue;
    if (out.includes(item)) continue;
    out.push(item);
    if (out.length >= PHOTO_MAX_IN_RECORD) break;
  }
  return out;
}

/**
 * Одна запись из потока/страницы. Незнакомый вид — `null`: лента не выдумывает строк,
 * которых не было в белом списке.
 */
export function normalizeRecord(raw: unknown): FeedRecord | null {
  if (!isRecord(raw)) return null;
  const seq = num(raw["seq"]);
  const time = num(raw["time"]);
  switch (raw["type"]) {
    case "turn":
      return { type: "turn", seq, time, turn: num(raw["turn"]), partial: raw["partial"] === true };
    case "user":
      return {
        type: "user",
        seq,
        time,
        text: clampText(raw["text"]),
        attachment: raw["attachment"] === true,
        photoIds: photoIdsOf(raw["attachments"]),
      };
    case "assistant":
      return { type: "assistant", seq, time, text: clampText(raw["text"]) };
    case "reasoning":
      // DEF-279: текст размышления — та же строка, что у слова агента, и тот же запас по длине.
      return { type: "reasoning", seq, time, text: clampText(raw["text"]) };
    case "tool-call":
      return {
        type: "tool-call",
        seq,
        time,
        name: str(raw["name"], 120),
        callId: str(raw["callId"], 200),
      };
    case "tool-result":
      return {
        type: "tool-result",
        seq,
        time,
        callId: str(raw["callId"], 200),
        failed: raw["failed"] === true,
      };
    case "turn-end":
      return {
        type: "turn-end",
        seq,
        time,
        turn: num(raw["turn"]),
        ok: raw["ok"] === true,
        reason: str(raw["reason"], 40),
      };
    default:
      return null;
  }
}

/** Снимок `snapshot` (кадр SSE) → модель; мусор в нём не роняет ленту. */
export function parseSnapshot(raw: unknown): Snapshot | null {
  if (!isRecord(raw)) return null;
  const header = isRecord(raw["header"]) ? raw["header"] : {};
  const id = typeof header["id"] === "string" ? header["id"] : "";
  if (id === "") return null;
  const recordsRaw = Array.isArray(raw["records"]) ? raw["records"] : [];
  const records: unknown[] = recordsRaw;
  const draftRaw = raw["assistantDraft"];
  let assistantDraft: Draft | null = null;
  if (isRecord(draftRaw)) {
    assistantDraft = {
      attemptId: str(draftRaw["attemptId"], 200),
      turn: num(draftRaw["turn"]),
      step: num(draftRaw["step"]),
      startedAfterSeq: num(draftRaw["startedAfterSeq"]),
      text: clampText(draftRaw["text"]),
    };
  }
  return {
    header: {
      id,
      createdAt: num(header["createdAt"]),
      title: typeof header["title"] === "string" ? str(header["title"], 200) : null,
    },
    cursor: num(raw["cursor"]),
    hasMore: raw["hasMore"] === true,
    records,
    assistantDraft,
  };
}

function keyOf(record: FeedRecord): string {
  const tail =
    record.type === "tool-call" || record.type === "tool-result"
      ? record.callId
      : record.type === "turn" || record.type === "turn-end"
        ? String(record.turn)
        : "";
  return `${record.type}:${record.seq}:${tail}`;
}

function compare(left: FeedRecord, right: FeedRecord): number {
  if (left.seq !== right.seq) return left.seq - right.seq;
  return keyOf(left).localeCompare(keyOf(right));
}

/** Упорядочить по `seq`, выбросить повторы (снимок и живой кадр могут принести одно и то же). */
export function sortUnique(records: FeedRecord[]): FeedRecord[] {
  const seen = new Set<string>();
  const out: FeedRecord[] = [];
  for (const record of [...records].sort(compare)) {
    const key = keyOf(record);
    if (seen.has(key)) continue;
    seen.add(key);
    out.push(record);
  }
  return out;
}

/** Нормализовать пачку записей, отбросив незнакомое. */
export function normalizeAll(raw: unknown[]): FeedRecord[] {
  const out: FeedRecord[] = [];
  for (const item of raw) {
    const record = normalizeRecord(item);
    if (record !== null) out.push(record);
  }
  return sortUnique(out);
}

/** Добавить живой кадр; та же запись второй раз не появляется. */
export function appendRecord(records: FeedRecord[], record: FeedRecord): FeedRecord[] {
  if (records.some((item) => keyOf(item) === keyOf(record))) return records;
  return sortUnique([...records, record]);
}

/** Черновик из снимка — это текст уже начатого ответа (только текст, без reasoning). */
export function draftText(draft: Draft | null): string {
  return draft?.text ?? "";
}

/** Готовый ответ снимает черновик: `assistant/message` новее начала попытки. */
export function draftAfterRecord(draft: Draft | null, record: FeedRecord): Draft | null {
  if (draft === null) return null;
  if (record.type === "assistant" && record.seq > draft.startedAfterSeq) return null;
  if (record.type === "turn-end") return null;
  return draft;
}

/** Живой кадр недописанного ответа: `start` открывает, `text` дописывает, `end` снимает. */
export function draftAfterFrame(draft: Draft | null, frame: AssistantFrame): Draft | null {
  if (frame.phase === "end") return null;
  if (frame.phase === "start") {
    return {
      attemptId: frame.attemptId,
      turn: 0,
      step: 0,
      startedAfterSeq: 0,
      text: draft !== null && draft.attemptId === frame.attemptId ? draft.text : "",
    };
  }
  const text = typeof frame.text === "string" ? frame.text : "";
  if (draft === null || draft.attemptId !== frame.attemptId) {
    return {
      attemptId: frame.attemptId,
      turn: 0,
      step: 0,
      startedAfterSeq: 0,
      text: clampText(text),
    };
  }
  return { ...draft, text: clampText(draft.text + text) };
}

/**
 * Стыковка загруженных ранее страниц со СВЕЖИМ снимком (догон после сна).
 * Страницы остаются, только если они строго старше снимка и не пересекаются с ним по `seq`;
 * иначе — сброс: лучше показать окно заново, чем склеить ленту с дырой.
 */
export function canStitch(older: FeedRecord[], snapshotRecords: FeedRecord[]): boolean {
  if (older.length === 0) return true;
  const snapshotFirst = snapshotRecords[0]?.seq ?? Number.POSITIVE_INFINITY;
  const olderLast = older[older.length - 1]?.seq ?? Number.NEGATIVE_INFINITY;
  return olderLast < snapshotFirst;
}

/** Страница «раньше»: старые записи перед уже показанными, без повторов. */
export function prependPage(records: FeedRecord[], page: FeedRecord[]): FeedRecord[] {
  if (page.length === 0) return records;
  return sortUnique([...page, ...records]);
}

// ── строки разметки ──────────────────────────────────────────────────────────────────────────

export type TurnGroupRow = {
  kind: "group";
  key: string;
  name: string;
  count: number;
  done: boolean;
  failed: boolean;
  /** Сколько результатов уже пришло — служебное для `done`, в разметку не идёт. */
  results: number;
  /** Аргументов вызовов калитка не отдаёт (§2.2) — в списке раскрытия стоит имя вызова. */
  calls: string[];
};
export type TurnTextRow = { kind: "text"; key: string; text: string };
/** DEF-279: строка «Размышления» внутри хода — ВСЕГДА свёрнута; в отчёт не попадает. */
export type TurnReasoningRow = { kind: "reasoning"; key: string; text: string };
export type TurnItem = TurnTextRow | TurnGroupRow | TurnReasoningRow;

export type FeedRow =
  | {
      kind: "user";
      key: string;
      text: string;
      attachment: string | null;
      /** id фото этой реплики: группа 64 в ленте; пусто — фото нет. */
      photos: string[];
      /**
       * Время реплики, мс (кадр `B-group`, t8): под пузырём стоят дата и часы:минуты. Калитка t6
       * отдаёт время у каждой записи; 0/мусор — строки времени нет (выдумывать нельзя).
       */
      time: number;
    }
  | { kind: "assistant"; key: string; text: string }
  /** Размышление вне хода (обрезанная/чужая лента) — одиночный свёрнутый блок, без потерь. */
  | { kind: "reasoning"; key: string; text: string }
  | { kind: "tool"; key: string; text: string }
  | { kind: "error"; key: string; label: string }
  | { kind: "draft"; key: string; text: string }
  /**
   * DEF-276 (макет A, вердикт владельца 13.12): ХОД как в DSH — шапка с номером и временем,
   * внутри свёртки промежуточный текст и сгруппированные вызовы, готовый отчёт — СНАРУЖИ,
   * внизу (его не прячем никогда). Таймстампы берутся из записей хода (`turn.time` /
   * `turn-end.time`), ничего не выдумывается.
   */
  | {
      kind: "turn-block";
      key: string;
      label: string;
      /** DEF-332: шапка синтетическая (`partial:true`) — «начало не загружено». */
      partial: boolean;
      startedAt: number;
      endedAt: number | null;
      /** Номер последней записи хода: по нему счёт «новых» понимает, что в ходе пришло новое. */
      endSeq: number;
      items: TurnItem[];
      report: { key: string; text: string } | null;
      error: boolean;
    };

/** Копится текущий ход: записи до `turn-end` и после него. */
type Turning = {
  /** Номер хода; `null` — ход-продолжение без шапки (номер даст `turn-end`), `0` — шапка без номера. */
  turn: number | null;
  partial: boolean;
  startedAt: number;
  endedAt: number | null;
  endSeq: number;
  error: boolean;
  items: TurnItem[];
  groups: Map<string, TurnGroupRow>;
};

/** Закрыть ход: у ЗАВЕРШЁННОГО хода последний текст — ГОТОВЫЙ ОТЧЁТ (виден вне свёртки).
 *  У живого хода отчёта ещё нет — его текст остаётся внутри открытой свёртки. */
function closeTurn(turn: Turning, t: T): FeedRow {
  let report: { key: string; text: string } | null = null;
  if (turn.endedAt !== null) {
    for (let index = turn.items.length - 1; index >= 0; index -= 1) {
      const item = turn.items[index]!;
      if (item.kind === "text") {
        report = { key: item.key, text: item.text };
        turn.items.splice(index, 1);
        break;
      }
    }
  }
  return {
    kind: "turn-block",
    // DEF-332: `turn:0` и ход-продолжение без номера НЕ показываются как «Ход 0» — у них
    // своё слово; номер появляется, когда его даст `turn-end` (или настоящая шапка).
    key: `turn-block:${turn.turn === null || turn.turn === 0 ? "cont" : turn.turn}:${turn.startedAt}`,
    label:
      turn.turn === null || turn.turn === 0
        ? t("PhoneWebTurnContinuation")
        : t("PhoneWebTurnFormat", turn.turn),
    partial: turn.partial,
    startedAt: turn.startedAt,
    endedAt: turn.endedAt,
    endSeq: turn.endSeq,
    items: turn.items,
    report,
    error: turn.error,
  };
}

/**
 * Записи → строки экрана.
 *
 * DEF-276: каждая запись живёт ВНУТРИ своего хода; вызовы инструментов группируются по имени
 * (одна строка «pwsh ×3 · готово», раскрытие по тапу), последний текст хода выносится наружу
 * готовым отчётом. DEF-332: если запись `turn` не дошла (снимок с середины хода), размышления
 * и вызовы собираются в «ход-продолжение»; `turn-end` закрывает его и даёт номер. Одиночными
 * строками остаются только реплики человека и ответ агента вне хода — ничего не теряется.
 *
 * DEF-279: размышление шага — отдельная строка ВНУТРИ хода (свёрнутый блок «Размышления»),
 * а не текст хода: готовый отчёт по-прежнему последний текст и живёт снаружи свёртки.
 */
export function toFeedRows(records: FeedRecord[], draft: Draft | null, t: T): FeedRow[] {
  const toolNames = new Map<string, string>();
  for (const record of records) {
    if (record.type === "tool-call" && record.callId !== "")
      toolNames.set(record.callId, record.name);
  }
  const rows: FeedRow[] = [];
  const errorTurns = new Set<number>();
  let turning: Turning | null = null;

  /** DEF-332: ход-продолжение без шапки — номер неизвестен, его даст `turn-end`. */
  const openContinuation = (record: { seq: number; time: number }): Turning => ({
    turn: null,
    partial: false,
    startedAt: record.time,
    endedAt: null,
    endSeq: record.seq,
    error: false,
    items: [],
    groups: new Map<string, TurnGroupRow>(),
  });

  const flush = (endedAt: number | null): void => {
    if (turning === null) return;
    turning.endedAt = endedAt;
    rows.push(closeTurn(turning, t));
    turning = null;
  };

  for (const record of records) {
    switch (record.type) {
      case "turn":
        // Предыдущий ход не получил `turn-end` (обрезанная лента): закрываем его как есть.
        flush(record.time);
        turning = {
          turn: record.turn,
          partial: record.partial === true,
          startedAt: record.time,
          endedAt: null,
          endSeq: record.seq,
          error: false,
          items: [],
          groups: new Map<string, TurnGroupRow>(),
        };
        break;
      case "user":
        rows.push({
          kind: "user",
          key: `user:${record.seq}`,
          text: record.text,
          // Строка «посмотрите на компьютере» — только когда фото НЕТ, а вложение есть: фотографии
          // теперь видны на телефоне (дверь чтения t5), и эта подпись стала бы неправдой.
          attachment:
            record.photoIds.length === 0 && record.attachment ? t("PhoneWebAttachmentNote") : null,
          photos: record.photoIds,
          time: record.time,
        });
        break;
      case "assistant": {
        // Пустой (или из одних пробелов) ответ агента строкой ленты НЕ становится (DEF-093).
        if (record.text.trim() === "") break;
        if (turning !== null) {
          turning.endSeq = Math.max(turning.endSeq, record.seq);
          turning.items.push({ kind: "text", key: `text:${record.seq}`, text: record.text });
          break;
        }
        rows.push({ kind: "assistant", key: `assistant:${record.seq}`, text: record.text });
        break;
      }
      case "reasoning": {
        // DEF-279: пустое размышление строкой не становится (тот же принцип, что у DEF-093).
        // DEF-332: без шапки `turn` размышление открывает ход-продолжение, а не одиночный блок.
        if (record.text.trim() === "") break;
        if (turning === null) turning = openContinuation(record);
        turning.endSeq = Math.max(turning.endSeq, record.seq);
        turning.items.push({
          kind: "reasoning",
          key: `reasoning:${record.seq}`,
          text: record.text,
        });
        break;
      }
      case "tool-call": {
        // DEF-332: вызов без шапки `turn` открывает ход-продолжение — сырой строки «Выполняет:» нет.
        if (turning === null) turning = openContinuation(record);
        turning.endSeq = Math.max(turning.endSeq, record.seq);
        const existing = turning.groups.get(record.name);
        if (existing !== undefined) {
          existing.count += 1;
          existing.calls.push(record.name);
          existing.done = existing.results >= existing.count;
          break;
        }
        const group: TurnGroupRow = {
          kind: "group",
          key: `group:${turning.turn === null || turning.turn === 0 ? "cont" : turning.turn}:${record.seq}`,
          name: record.name,
          count: 1,
          done: false,
          failed: false,
          results: 0,
          calls: [record.name],
        };
        turning.groups.set(record.name, group);
        turning.items.push(group);
        break;
      }
      case "tool-result": {
        const name = toolNames.get(record.callId);
        if (name === undefined) break;
        // DEF-332: исход тоже входит в ход-продолжение: без шапки `turn` он не сыплется чипом.
        if (turning === null) turning = openContinuation(record);
        turning.endSeq = Math.max(turning.endSeq, record.seq);
        let group = turning.groups.get(name);
        if (group === undefined) {
          // Вызова в записях нет (обрезка), но имя известно по `callId`: заводим группу, иначе
          // исход молча пропал бы. Один результат — одна группа с одним вызовом.
          group = {
            kind: "group",
            key: `group:${turning.turn === null || turning.turn === 0 ? "cont" : turning.turn}:${record.seq}`,
            name,
            count: 1,
            done: false,
            failed: false,
            results: 0,
            calls: [name],
          };
          turning.groups.set(name, group);
          turning.items.push(group);
        }
        group.results += 1;
        group.failed = group.failed || record.failed;
        group.done = group.results >= group.count;
        break;
      }
      case "turn-end":
        if (
          turning !== null &&
          (turning.turn === null || turning.turn === 0 || turning.turn === record.turn)
        ) {
          // DEF-332: ход-продолжение (без шапки или с синтетической `turn:0`) получает номер
          // от своего конца.
          if (turning.turn === null || turning.turn === 0) turning.turn = record.turn;
          turning.endedAt = record.time;
          turning.endSeq = Math.max(turning.endSeq, record.seq);
          turning.error = !record.ok && record.reason === "error";
          if (turning.error && !errorTurns.has(record.turn)) {
            errorTurns.add(record.turn);
            rows.push(closeTurn(turning, t));
            turning = null;
            rows.push({
              kind: "error",
              key: `error:${record.turn}`,
              label: t("PhoneWebTurnError"),
            });
            break;
          }
          flush(record.time);
          break;
        }
        if (!record.ok && record.reason === "error" && !errorTurns.has(record.turn)) {
          errorTurns.add(record.turn);
          rows.push({ kind: "error", key: `error:${record.turn}`, label: t("PhoneWebTurnError") });
        }
        break;
    }
  }
  // Незакрытый ход — ЖИВОЙ: шапка будет тикать, пока не придёт `turn-end`.
  flush(null);
  const text = draftText(draft);
  if (text !== "") rows.push({ kind: "draft", key: `draft:${draft?.attemptId ?? ""}`, text });
  return rows;
}

// ── ВКЛИНИВАНИЕ: сообщение видно СРАЗУ ────────────────────────────────────────────────────────
//
// Замечание владельца 15.11.2026: после «вклинить» сообщение появляется в ленте только когда
// кончится ход: лента берёт реплики человека из журнала, а вклинивание уходит в ТЕКУЩИЙ ход.
// Поэтому экран ставит такую строку САМ — по успешному ответу двери steer, — а когда движок
// наконец запишет её в журнал, строка СНИМАЕТСЯ (сверка текст + те же фото, один-к-одному):
// дубля не бывает, а до записи человек видит своё сообщение сразу.

/** Вклинившееся сообщение: `id` — id пункта очереди (по нему живёт строка), `photos` — id вложений. */
export type SteeredMessage = { id: string; text: string; photos: string[]; time: number };

/** Текст для сверки с записью журнала: края и лишние пробелы не должны рождать «дубль». */
function sameText(left: string, right: string): boolean {
  return left.trim().replace(/\s+/gu, " ") === right.trim().replace(/\s+/gu, " ");
}

/** Те же фото без учёта порядка — как их отдаёт журнал и как их знает пункт очереди. */
function samePhotos(left: readonly string[], right: readonly string[]): boolean {
  if (left.length !== right.length) return false;
  const one = [...left].sort();
  const other = [...right].sort();
  return one.every((value, index) => value === other[index]);
}

/**
 * Какие вклинившиеся сообщения ЕЩЁ НЕ пришли записью журнала. Сверка идёт ОДИН-К-ОДНОМУ: пришла
 * запись — снимается ровно одна локальная строка; две одинаковые отправки гасятся двумя записями,
 * а не одной (иначе одна из них исчезла бы из ленты преждевременно).
 */
export function pendingSteered(
  records: readonly FeedRecord[],
  pending: readonly SteeredMessage[],
): SteeredMessage[] {
  const echoed = records
    .filter((record): record is UserRecord => record.type === "user")
    .map((record) => ({ text: record.text, photos: record.photoIds, used: false }));
  return pending.filter((entry) => {
    const match = echoed.find(
      (row) => !row.used && sameText(row.text, entry.text) && samePhotos(row.photos, entry.photos),
    );
    if (match === undefined) return true;
    match.used = true;
    return false;
  });
}

/** Строки ленты для вклинившихся сообщений, которых в записях ещё нет (см. `pendingSteered`). */
export function steeredRows(
  records: readonly FeedRecord[],
  pending: readonly SteeredMessage[],
): FeedRow[] {
  return pendingSteered(records, pending).map((entry) => ({
    kind: "user" as const,
    key: `user:steered:${entry.id}`,
    text: entry.text,
    // Пункт очереди — это текст и/или ФОТО: подписи «посмотрите на компьютере» тут неоткуда взять.
    attachment: null,
    photos: entry.photos,
    time: entry.time,
  }));
}

// ── ВКЛИНИВАНИЕ ЖИВЁТ ЗА СЕССИЕЙ, А НЕ В ЭКРАНЕ (t17) ────────────────────────────────────────────
//
// Замечание живой приёмки 15.11.2026 (сборка accept-s3b-ui-9940c07): после «вклинить» сообщение
// видно сразу, но уход в список сессий и возврат в ту же сессию его теряли. Журнал движка получит
// запись только к концу хода, а локальная строка жила в состоянии экрана и умирала вместе с ним.
// Теперь строки лежат в `sessionStorage` ПОД КЛЮЧОМ СЕССИИ: экран читает их при монтировании и
// пишет после каждого изменения. Ключ на сессию — чужие строки не показываются и не смешиваются.

/** Ключ хранилища на сессию: `dsh.steered:<sessionId>` (t17). */
export const STEERED_STORAGE_PREFIX = "dsh.steered:";

/**
 * Сколько локальная строка ждёт журнал, если движок так и не запишет (ход отменён) — НАЗВАННАЯ
 * граница, а не умолчание: старше этого срока строка снимается при следующем чтении (t17).
 */
export const STEERED_TTL_MS = 30 * 60_000;

/** Хранилище вкладки; недоступно (запрет, приватный режим) — работаем как раньше, без сохранения. */
function steerStorage(): Storage | null {
  try {
    return typeof window === "undefined" ? null : window.sessionStorage;
  } catch {
    return null;
  }
}

/** Строка из хранилища — та же форма, что `SteeredMessage`; всё прочее отбрасываем молча. */
function isSteered(value: unknown): value is SteeredMessage {
  if (typeof value !== "object" || value === null) return false;
  const entry = value as Partial<SteeredMessage>;
  return (
    typeof entry.id === "string" &&
    entry.id !== "" &&
    typeof entry.text === "string" &&
    typeof entry.time === "number" &&
    Number.isFinite(entry.time) &&
    Array.isArray(entry.photos) &&
    entry.photos.every((photo) => typeof photo === "string")
  );
}

/** Строки вклинивания ЭТОЙ сессии; битое, чужое по форме и просроченное — вон (t17). */
export function loadSteered(sessionId: string, now = Date.now()): SteeredMessage[] {
  const storage = steerStorage();
  if (storage === null || sessionId === "") return [];
  const key = STEERED_STORAGE_PREFIX + sessionId;
  const raw = storage.getItem(key);
  if (raw === null) return [];
  let parsed: unknown;
  try {
    parsed = JSON.parse(raw);
  } catch {
    storage.removeItem(key);
    return [];
  }
  if (!Array.isArray(parsed)) {
    storage.removeItem(key);
    return [];
  }
  return parsed.filter(
    (entry): entry is SteeredMessage => isSteered(entry) && now - entry.time <= STEERED_TTL_MS,
  );
}

/** Записать строки сессии; пусто — ключ снимается (схлопывание/отказ: хранить нечего, t17). */
export function saveSteered(sessionId: string, rows: readonly SteeredMessage[]): void {
  const storage = steerStorage();
  if (storage === null || sessionId === "") return;
  const key = STEERED_STORAGE_PREFIX + sessionId;
  if (rows.length === 0) {
    storage.removeItem(key);
    return;
  }
  storage.setItem(key, JSON.stringify(rows));
}
/**
 * Счёт сообщений в ленте — то, что человек читает как разговор:
 * реплики человека, ответы агента и ещё недописанный ответ (он же станет готовым — ровно один раз).
 * Служебные строки (разделитель хода, инструменты, ошибка хода) не считаются: «Выполняет: dotnet test»
 * — не сообщение, а ход работы (`50` §1: величина без смысла не печатается).
 */
export function countMessages(rows: FeedRow[]): number {
  let count = 0;
  for (const row of rows) {
    // DEF-276: готовый отчёт хода живёт ВНУТРИ `turn-block` — он тоже сообщение (иначе «новые»
    // не заметили бы готовый ответ).
    if (row.kind === "user" || row.kind === "assistant" || row.kind === "draft") count += 1;
    if (row.kind === "turn-block") {
      // Готовый отчёт — сообщение. У ЖИВОГО хода отчёта ещё нет, но пришедший текст — уже новое
      // сообщение для счётчика «к последнему» (иначе живой ответ не считался бы).
      if (row.report !== null || row.items.some((item) => item.kind === "text")) count += 1;
    }
  }
  return count;
}
