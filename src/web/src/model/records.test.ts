import { describe, expect, it } from "vitest";
import {
  appendRecord,
  canStitch,
  draftAfterFrame,
  draftAfterRecord,
  normalizeAll,
  normalizeRecord,
  parseSnapshot,
  prependPage,
  countMessages,
  groupMore,
  photoIdsOf,
  PHOTO_GROUP_VISIBLE,
  PHOTO_MAX_IN_RECORD,
  toFeedRows,
  loadSteered,
  pendingSteered,
  saveSteered,
  steeredRows,
  STEERED_STORAGE_PREFIX,
  STEERED_TTL_MS,
  type Draft,
} from "./records";
import { makeT } from "../words";

const t = makeT({
  PhoneWebTurnFormat: "Ход {0}",
  PhoneWebTurnError: "Ход закончился ошибкой. Посмотрите на компьютер.",
  PhoneWebToolRunningFormat: "Выполняет: {0}",
  PhoneWebToolDoneFormat: "{0} — готово",
  PhoneWebToolFailedFormat: "{0} — не вышло",
  PhoneWebTurnSecondsFormat: "{0} с",
  PhoneWebTurnMinutesFormat: "{0} м {1} с",
  PhoneWebTurnCallsDone: "готово",
  PhoneWebTurnCallsRunning: "выполняет",
  PhoneWebTurnCallsFailed: "не вышло",
  // DEF-279: подпись свёрнутого блока размышлений шага.
  PhoneWebReasoning: "Размышления",
  // DEF-332: ход-продолжение без номера и пометка обрезанной шапки.
  PhoneWebTurnContinuation: "Ход-продолжение",
  PhoneWebTurnPartial: "Начало не загружено",
  PhoneWebAttachmentNote: "Вложение — посмотрите на компьютере",
});

const snapshotRaw = {
  header: { id: "session-1", createdAt: 1, title: "Починить калитку" },
  cursor: 6,
  hasMore: true,
  assistantDraft: { attemptId: "a", turn: 2, step: 1, startedAfterSeq: 6, text: "уже пишу" },
  records: [
    { type: "turn", seq: 1, time: 1, turn: 1 },
    { type: "user", seq: 2, time: 2, text: "привет" },
    { type: "assistant", seq: 3, time: 3, text: "ответ" },
    { type: "system/message", seq: 4, time: 4, text: "СЛУЖЕБНОЕ" },
    { type: "tool-call", seq: 5, time: 5, name: "dotnet test", callId: "c1" },
    { type: "tool-result", seq: 6, time: 6, callId: "c1", failed: true },
  ],
};

describe("записи ленты", () => {
  it("снимок читается: заголовок, курсор, черновик", () => {
    const snapshot = parseSnapshot(snapshotRaw);
    expect(snapshot?.header.title).toBe("Починить калитку");
    expect(snapshot?.cursor).toBe(6);
    expect(snapshot?.hasMore).toBe(true);
    expect(snapshot?.assistantDraft?.text).toBe("уже пишу");
  });

  it("служебные виды записей не проходят в ленту", () => {
    const records = normalizeAll(snapshotRaw.records);
    expect(records.map((record) => record.type)).toEqual([
      "turn",
      "user",
      "assistant",
      "tool-call",
      "tool-result",
    ]);
    expect(JSON.stringify(records)).not.toContain("СЛУЖЕБНОЕ");
  });

  it("пустой ответ агента не становится строкой ленты", () => {
    // DEF-093: пузырь без текста — дыра в ленте. Калитка такие записи отбрасывает, веб — тоже.
    const rows = toFeedRows(
      normalizeAll([
        { type: "turn", seq: 1, time: 1, turn: 1 },
        { type: "assistant", seq: 2, time: 2, text: "" },
        { type: "assistant", seq: 3, time: 3, text: "   " },
        { type: "assistant", seq: 4, time: 4, text: "Сейчас проверю логи." },
        { type: "turn-end", seq: 5, time: 5, turn: 1, ok: true, reason: "completed" },
      ]),
      null,
      t,
    );
    const blocks = rows.filter((row) => row.kind === "turn-block");
    expect(blocks).toHaveLength(1);
    const block = blocks[0]!;
    // Последний текст хода — ГОТОВЫЙ ОТЧЁТ снаружи свёртки.
    expect(block.kind === "turn-block" ? block.report?.text : null).toBe("Сейчас проверю логи.");
    expect(block.kind === "turn-block" ? block.items : []).toEqual([]);
  });

  it("незнакомый вид, мусор и пустой снимок — null", () => {
    expect(normalizeRecord({ type: "request/header", seq: 1 })).toBeNull();
    expect(normalizeRecord("строка")).toBeNull();
    expect(parseSnapshot({ header: {}, records: [] })).toBeNull();
  });

  it("строки экрана: каждый ход — блок; два хода — два блока", () => {
    const oneTurn = toFeedRows(normalizeAll(snapshotRaw.records), null, t);
    expect(oneTurn.filter((row) => row.kind === "turn-block")).toHaveLength(1);

    const twoTurns = normalizeAll([
      ...snapshotRaw.records,
      { type: "turn", seq: 7, time: 7, turn: 2 },
    ]);
    expect(toFeedRows(twoTurns, null, t).filter((row) => row.kind === "turn-block")).toHaveLength(
      2,
    );
  });

  it("вызовы группируются по имени, исход без вызова не показывается", () => {
    const rows = toFeedRows(normalizeAll(snapshotRaw.records), null, t);
    const block = rows.find((row) => row.kind === "turn-block");
    expect(block).toBeDefined();
    const groups =
      block !== undefined && block.kind === "turn-block"
        ? block.items.filter((item) => item.kind === "group")
        : [];
    expect(groups).toHaveLength(1);
    expect(groups[0]!.kind === "group" ? groups[0]!.name : "").toBe("dotnet test");
    // Сырых строк «Выполняет: …» больше нет — только группа.
    expect(rows.some((row) => row.kind === "tool")).toBe(false);
    const orphan = normalizeAll([
      { type: "tool-result", seq: 1, time: 1, callId: "нет", failed: false },
    ]);
    expect(toFeedRows(orphan, null, t)).toHaveLength(0);
  });

  it("DEF-279: размышление — своя строка внутри хода, отчёт остаётся снаружи", () => {
    const records = normalizeAll([
      { type: "turn", seq: 1, time: 1, turn: 1 },
      { type: "user", seq: 2, time: 2, text: "привет" },
      { type: "reasoning", seq: 3, time: 3, text: "сверяю дубли" },
      { type: "assistant", seq: 4, time: 4, text: "готовый отчёт" },
      { type: "turn-end", seq: 5, time: 5, turn: 1, ok: true, reason: "completed" },
    ]);
    const rows = toFeedRows(records, null, t);
    const block = rows.find((row) => row.kind === "turn-block");
    expect(block).toBeDefined();
    const items = block !== undefined && block.kind === "turn-block" ? block.items : [];
    expect(items.map((item) => item.kind)).toEqual(["reasoning"]);
    expect(items[0]!.kind === "reasoning" ? items[0]!.text : "").toBe("сверяю дубли");
    // Готовый отчёт — по-прежнему последний текст и СНАРУЖИ свёртки (DEF-276 не сломан).
    expect(block !== undefined && block.kind === "turn-block" ? block.report?.text : null).toBe(
      "готовый отчёт",
    );
    // Размышление — не сообщение разговора: счёт «новых» считает слова, а не процесс.
    expect(countMessages(rows)).toBe(2);
  });

  it("DEF-332: снимок с середины хода (без turn) — один ход-продолжение с размышлением и группой вызовов", () => {
    // Замена прежнего ожидания «DEF-279: размышление вне хода — одиночная строка»: одиночный
    // ReasoningBlock при снимке с середины хода и был дефектом DEF-332. Теперь reasoning и
    // вызовы без записи `turn` собираются в ОДИН `turn-block` (ход-продолжение).
    const rows = toFeedRows(
      normalizeAll([
        { type: "reasoning", seq: 9, time: 9, text: "сверяю дубли" },
        { type: "tool-call", seq: 10, time: 10, name: "pwsh", callId: "c1" },
        { type: "tool-call", seq: 11, time: 11, name: "pwsh", callId: "c2" },
        { type: "tool-result", seq: 12, time: 12, callId: "c1", failed: false },
        { type: "tool-result", seq: 13, time: 13, callId: "c2", failed: false },
      ]),
      null,
      t,
    );
    expect(rows).toHaveLength(1);
    const block = rows[0]!;
    if (block.kind !== "turn-block") throw new Error("хода-продолжения нет");
    expect(block.label).toBe("Ход-продолжение");
    expect(block.partial).toBe(false);
    expect(block.startedAt).toBe(9);
    expect(block.endedAt).toBeNull();
    expect(block.items.map((item) => item.kind)).toEqual(["reasoning", "group"]);
    const reasoning = block.items[0]!;
    expect(reasoning.kind === "reasoning" ? reasoning.text : "").toBe("сверяю дубли");
    const group = block.items[1]!;
    expect(
      group.kind === "group" ? [group.name, group.count, group.done, group.results] : [],
    ).toEqual(["pwsh", 2, true, 2]);
    // Одиночных строк размышления и сырых чипов «Выполняет:» нет.
    expect(rows.some((row) => row.kind === "reasoning" || row.kind === "tool")).toBe(false);
  });

  it("DEF-332: turn-end закрывает ход-продолжение и даёт ему номер", () => {
    const rows = toFeedRows(
      normalizeAll([
        { type: "reasoning", seq: 20, time: 20, text: "сверяю" },
        { type: "tool-call", seq: 21, time: 21, name: "pwsh", callId: "c1" },
        { type: "tool-result", seq: 22, time: 22, callId: "c1", failed: false },
        { type: "assistant", seq: 23, time: 23, text: "готовый отчёт" },
        { type: "turn-end", seq: 24, time: 24, turn: 7, ok: true, reason: "completed" },
      ]),
      null,
      t,
    );
    expect(rows).toHaveLength(1);
    const block = rows[0]!;
    if (block.kind !== "turn-block") throw new Error("хода-продолжения нет");
    expect(block.label).toBe("Ход 7");
    expect(block.startedAt).toBe(20);
    expect(block.endedAt).toBe(24);
    expect(block.endSeq).toBe(24);
    // Последний текст закрытого хода — готовый отчёт снаружи свёртки (DEF-276 цел).
    expect(block.report?.text).toBe("готовый отчёт");
    expect(block.items.map((item) => item.kind)).toEqual(["reasoning", "group"]);
  });

  it("DEF-332: синтетическая шапка partial даёт пометку, а turn:0 — не «Ход 0»", () => {
    const partial = toFeedRows(
      normalizeAll([
        { type: "turn", seq: 30, time: 30, turn: 5, partial: true },
        { type: "reasoning", seq: 31, time: 31, text: "сверяю" },
        { type: "turn-end", seq: 32, time: 32, turn: 5, ok: true, reason: "completed" },
      ]),
      null,
      t,
    );
    const block = partial[0]!;
    if (block.kind !== "turn-block") throw new Error("хода нет");
    expect(block.label).toBe("Ход 5");
    expect(block.partial).toBe(true);

    const zero = toFeedRows(
      normalizeAll([
        { type: "turn", seq: 40, time: 40, turn: 0, partial: true },
        { type: "tool-call", seq: 41, time: 41, name: "pwsh", callId: "c1" },
      ]),
      null,
      t,
    );
    const live = zero[0]!;
    if (live.kind !== "turn-block") throw new Error("хода-продолжения нет");
    expect(live.label).toBe("Ход-продолжение");
    expect(live.label).not.toBe("Ход 0");
    expect(live.partial).toBe(true);
  });

  it("DEF-332: turn-end даёт номер и синтетической шапке с turn:0", () => {
    const rows = toFeedRows(
      normalizeAll([
        { type: "turn", seq: 45, time: 45, turn: 0, partial: true },
        { type: "tool-call", seq: 46, time: 46, name: "pwsh", callId: "c1" },
        { type: "turn-end", seq: 47, time: 47, turn: 7, ok: true, reason: "completed" },
      ]),
      null,
      t,
    );
    const block = rows[0]!;
    if (block.kind !== "turn-block") throw new Error("хода нет");
    expect(block.label).toBe("Ход 7");
    expect(block.endedAt).toBe(47);
    expect(block.partial).toBe(true);
  });

  it("ошибка хода — одна строка на ход, а не на кадр", () => {
    const records = normalizeAll([
      { type: "turn", seq: 1, time: 1, turn: 1 },
      { type: "turn-end", seq: 2, time: 2, turn: 1, ok: false, reason: "error" },
      { type: "turn-end", seq: 3, time: 3, turn: 1, ok: false, reason: "error" },
      { type: "turn-end", seq: 4, time: 4, turn: 2, ok: true, reason: "completed" },
    ]);
    const rows = toFeedRows(records, null, t);
    expect(rows.filter((row) => row.kind === "error")).toHaveLength(1);
  });

  it("черновик снимается готовым ответом, а не живёт второй строкой", () => {
    const draft: Draft = {
      attemptId: "a",
      turn: 2,
      step: 1,
      startedAfterSeq: 6,
      text: "Сейчас проверю логи.",
    };
    const durable = normalizeRecord({
      type: "assistant",
      seq: 7,
      time: 7,
      text: "Сейчас проверю логи.",
    });
    expect(durable).not.toBeNull();
    expect(draftAfterRecord(draft, durable!)).toBeNull();
    // Старый ответ (seq ≤ начала попытки) черновик не снимает.
    const older = normalizeRecord({ type: "assistant", seq: 5, time: 5, text: "старое" });
    expect(draftAfterRecord(draft, older!)).not.toBeNull();
  });

  it("живой кадр дописывает черновик, конец — снимает", () => {
    const started = draftAfterFrame(null, { phase: "start", attemptId: "a" });
    const first = draftAfterFrame(started, { phase: "text", attemptId: "a", text: "раз " });
    const second = draftAfterFrame(first, { phase: "text", attemptId: "a", text: "два" });
    expect(second?.text).toBe("раз два");
    expect(draftAfterFrame(second, { phase: "end", attemptId: "a" })).toBeNull();
  });

  it("одна и та же запись не появляется дважды", () => {
    const records = normalizeAll(snapshotRaw.records);
    const again = normalizeRecord({ type: "user", seq: 2, time: 2, text: "привет" });
    expect(appendRecord(records, again!)).toHaveLength(records.length);
  });

  it("догон: страницы остаются только без пересечения по seq", () => {
    const older = normalizeAll([{ type: "user", seq: 1, time: 1, text: "старое" }]);
    const fresh = normalizeAll([{ type: "user", seq: 5, time: 5, text: "новое" }]);
    expect(canStitch(older, fresh)).toBe(true);
    expect(canStitch(normalizeAll([{ type: "user", seq: 9, time: 9, text: "x" }]), fresh)).toBe(
      false,
    );
    expect(prependPage(fresh, older).map((record) => record.seq)).toEqual([1, 5]);
  });

  it("длинный текст режется до 20 000 знаков с многоточием", () => {
    const long = normalizeRecord({ type: "assistant", seq: 1, time: 1, text: "я".repeat(25_000) });
    expect(long?.type).toBe("assistant");
    if (long?.type === "assistant") {
      expect(long.text.length).toBeLessThanOrEqual(20_001);
      expect(long.text.endsWith("…")).toBe(true);
    }
  });
  it("счёт «новых» считает сообщения, а не служебные строки", () => {
    const rows = toFeedRows(
      normalizeAll([
        { type: "turn", seq: 1, time: 1, turn: 1 },
        { type: "user", seq: 2, time: 2, text: "привет" },
        { type: "assistant", seq: 3, time: 3, text: "ответ" },
        { type: "tool-call", seq: 4, time: 4, name: "dotnet test", callId: "c1" },
        { type: "tool-result", seq: 5, time: 5, callId: "c1", failed: false },
        { type: "turn-end", seq: 6, time: 6, turn: 1, ok: false, reason: "error" },
      ]),
      null,
      t,
    );
    // DEF-276: строк теперь три — человек, блок хода (с отчётом) и ошибка хода; сообщений — два:
    // человек и готовый отчёт хода (инструменты и ошибка — не разговор).
    expect(rows).toHaveLength(3);
    expect(countMessages(rows)).toBe(2);

    // Недописанный ответ — тоже сообщение, и он же не считается вторым, когда станет готовым.
    const withDraft = toFeedRows(
      normalizeAll([]),
      { attemptId: "a", turn: 0, step: 0, startedAfterSeq: 0, text: "пишу" },
      t,
    );
    expect(countMessages(withDraft)).toBe(1);
  });
});

// ── ФОТО РЕПЛИКИ (S3b-UI, кадр `B-group`) ─────────────────────────────────────────────────────

describe("вложения реплики: id фото и плитка «+N»", () => {
  const id = (n: number) => `sha256:${"0123456789abcdef".repeat(4).slice(0, 63)}${n}`;

  it("годные id берутся без повторов и не больше пяти: мусор — не фото", () => {
    expect(photoIdsOf([id(1), id(2)])).toEqual([id(1), id(2)]);
    expect(photoIdsOf([id(1), id(1), id(2)]), "повтор не второй снимок").toEqual([id(1), id(2)]);
    expect(photoIdsOf([id(1), id(2), id(3), id(4), id(5), id(6)]), "предел 5").toHaveLength(
      PHOTO_MAX_IN_RECORD,
    );
    // Форма двери вложения (t5): без `sha256:` или не 64 hex — это не вложение, а чужой мусор.
    expect(photoIdsOf(["sha256:коротко", "abc", 42, null, { id: id(1) }])).toEqual([]);
    expect(photoIdsOf("sha256:abc")).toEqual([]);
    expect(photoIdsOf(undefined)).toEqual([]);
  });

  it("плитка «+N» считает СКРЫТЫЕ: 5 фото = 3 миниатюры + «+2» (кадр `B-group`)", () => {
    expect(PHOTO_GROUP_VISIBLE).toBe(3);
    expect(groupMore(0)).toBe(0);
    expect(groupMore(1)).toBe(0);
    expect(groupMore(2)).toBe(0);
    expect(groupMore(3)).toBe(0);
    expect(groupMore(4)).toBe(1);
    expect(groupMore(5)).toBe(2);
    // Мусор не даёт отрицательной плитки.
    expect(groupMore(-2)).toBe(0);
  });

  it("строка ленты несёт id фото, а подпись «посмотрите на компьютере» остаётся только без фото", () => {
    const withPhoto = toFeedRows(
      normalizeAll([{ type: "user", seq: 2, time: 2, text: "", attachments: [id(1), id(2)] }]),
      null,
      t,
    );
    expect(withPhoto[0]?.kind).toBe("user");
    if (withPhoto[0]?.kind !== "user") return;
    expect(withPhoto[0].photos).toEqual([id(1), id(2)]);
    expect(withPhoto[0].attachment, "фото видно — подписи про компьютер нет").toBeNull();

    // Вложение, которое не фото (флага довольно) — по-прежнему строкой-подписью.
    const note = toFeedRows(
      normalizeAll([{ type: "user", seq: 3, time: 3, text: "", attachment: true }]),
      null,
      t,
    );
    if (note[0]?.kind !== "user") throw new Error("строка человека не собралась");
    expect(note[0].photos).toEqual([]);
    expect(note[0].attachment).toBe("Вложение — посмотрите на компьютере");
  });
});

// ── t11: ВКЛИНИВАНИЕ ВИДНО СРАЗУ, БЕЗ ДУБЛЯ ─────────────────────────────────────────────────
//
// Владелец 15.11.2026: после «вклинить» сообщение в ленте появляется только после конца хода.
// Правило экрана: строка ставится САМА по успеху двери steer и СНИМАЕТСЯ ровно тогда, когда
// движок запишет её в журнал — сверка текст + те же фото, ОДИН-К-ОДНОМУ.

describe("вклинившееся сообщение в ленте", () => {
  /** id в форме двери вложения (64 шестнадцатеричных знака) — как его отдаёт журнал. */
  const id = (n: number) => `sha256:${"0123456789abcdef".repeat(4).slice(0, 63)}${n}`;
  const message = { id: "item-1", text: "Проверь логи.", photos: [id(7), id(8)], time: 500 };

  it("до записи журнала — строка есть, и она обычная реплика человека (текст, фото, время)", () => {
    const rows = steeredRows([], [message]);
    expect(rows).toHaveLength(1);
    const row = rows[0];
    if (row?.kind !== "user") throw new Error("строка человека не собралась");
    expect(row.text).toBe("Проверь логи.");
    expect(row.photos).toEqual([id(7), id(8)]);
    expect(row.time).toBe(500);
    expect(row.key).toBe("user:steered:item-1");
  });

  it("пришла запись журнала — ровно ОДНА строка (локальная снята), а не две", () => {
    const echo = normalizeAll([
      { type: "user", seq: 9, time: 600, text: "Проверь логи.", attachments: [id(7), id(8)] },
    ]);
    expect(pendingSteered(echo, [message]), "сверка нашла запись").toEqual([]);
    const rows = [...toFeedRows(echo, null, t), ...steeredRows(echo, [message])];
    expect(
      rows.filter((row) => row.kind === "user"),
      "одна реплика, не две",
    ).toHaveLength(1);
  });

  it("сверка терпима к пробелам и порядку фото — иначе был бы вечный дубль", () => {
    const echo = normalizeAll([
      { type: "user", seq: 9, time: 600, text: "  Проверь   логи. ", attachments: [id(8), id(7)] },
    ]);
    expect(pendingSteered(echo, [message])).toEqual([]);
  });

  it("чужая реплика того же текста НЕ гасит вклинившуюся: сверка — по фото тоже", () => {
    const other = normalizeAll([
      { type: "user", seq: 9, time: 600, text: "Проверь логи.", attachments: [id(1)] },
    ]);
    expect(pendingSteered(other, [message])).toHaveLength(1);
    const textOnly = normalizeAll([{ type: "user", seq: 9, time: 600, text: "Проверь логи." }]);
    expect(pendingSteered(textOnly, [message]), "без фото — не та запись").toHaveLength(1);
  });

  it("две одинаковые отправки гасятся ДВУМЯ записями, а не одной", () => {
    const second = { ...message, id: "item-2" };
    const one = normalizeAll([
      { type: "user", seq: 9, time: 600, text: "Проверь логи.", attachments: [id(7), id(8)] },
    ]);
    expect(pendingSteered(one, [message, second]), "погашена одна").toHaveLength(1);
    const two = normalizeAll([
      { type: "user", seq: 9, time: 600, text: "Проверь логи.", attachments: [id(7), id(8)] },
      { type: "user", seq: 10, time: 700, text: "Проверь логи.", attachments: [id(7), id(8)] },
    ]);
    expect(pendingSteered(two, [message, second]), "погашены обе").toEqual([]);
  });
});
// ── ХРАНИЛИЩЕ ВКЛИНИВАНИЯ ЗА СЕССИЕЙ (t17) ────────────────────────────────────────────────────────
//
// Замечание живой приёмки 15.11.2026: «вклинить» → строка видна, но уход в список сессий и возврат
// её теряли (строка жила в состоянии экрана). Теперь строки лежат в `sessionStorage` под ключом
// сессии; здесь — сам склад: сохранение, восстановление, схлопывание (пусто = ключ снят),
// разделение сессий, просроченное и битое.

describe("хранилище вклинивания за сессией", () => {
  const message = (id: string, time = Date.now()) => ({
    id,
    text: `Пункт ${id}`,
    photos: [`sha256:${"a".repeat(64)}`],
    time,
  });
  const key = (sessionId: string) => STEERED_STORAGE_PREFIX + sessionId;

  it("сохранили и восстановили — те же строки, ключ свой у сессии", () => {
    saveSteered("session-live", [message("item-1"), message("item-2")]);
    expect(window.sessionStorage.getItem(key("session-live"))).not.toBeNull();
    const back = loadSteered("session-live");
    expect(back.map((entry) => entry.id)).toEqual(["item-1", "item-2"]);
    expect(back[0]?.text).toBe("Пункт item-1");
    expect(back[0]?.photos).toHaveLength(1);
  });

  it("схлопывание: пусто — ключ СНЯТ, а не пустой массив в хранилище", () => {
    saveSteered("session-live", [message("item-1")]);
    saveSteered("session-live", []);
    expect(window.sessionStorage.getItem(key("session-live")), "ключа нет").toBeNull();
    expect(loadSteered("session-live")).toEqual([]);
  });

  it("сессии не смешиваются: строки одной не видны другой и не переписываются её сохранением", () => {
    saveSteered("session-a", [message("a-1")]);
    saveSteered("session-b", [message("b-1")]);
    expect(loadSteered("session-a").map((entry) => entry.id)).toEqual(["a-1"]);
    expect(loadSteered("session-b").map((entry) => entry.id)).toEqual(["b-1"]);
    expect(loadSteered("session-c")).toEqual([]);
  });

  it("просроченное снимается при чтении: строка живёт не дольше названного срока", () => {
    const now = 1_000_000_000;
    saveSteered("session-live", [
      message("fresh", now - STEERED_TTL_MS + 1000),
      message("stale", now - STEERED_TTL_MS - 1),
    ]);
    expect(loadSteered("session-live", now).map((entry) => entry.id)).toEqual(["fresh"]);
  });

  it("битое хранилище не роняет экран: мусор/не массив/чужая форма — пусто, ключ снят", () => {
    window.sessionStorage.setItem(key("session-a"), "{не json");
    expect(loadSteered("session-a")).toEqual([]);
    expect(window.sessionStorage.getItem(key("session-a")), "битый ключ снят").toBeNull();

    window.sessionStorage.setItem(key("session-b"), JSON.stringify({ rows: [] }));
    expect(loadSteered("session-b"), "не массив — пусто").toEqual([]);
    expect(window.sessionStorage.getItem(key("session-b"))).toBeNull();

    window.sessionStorage.setItem(
      key("session-c"),
      JSON.stringify([{ id: "ok", text: "текст", photos: [], time: Date.now() }, { id: 7 }, null]),
    );
    expect(
      loadSteered("session-c").map((entry) => entry.id),
      "годная строка осталась",
    ).toEqual(["ok"]);
  });
});
