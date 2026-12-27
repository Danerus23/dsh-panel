// Подставная калитка для e2e: НЕ продукт, а стенд. Отдаёт собранную оболочку из `WebAssets`,
// статику `/assets/*`, двери S1 с выдуманными сессиями и SSE-поток с заранее разыгранными кадрами.
//
// Зачем свой стенд: живая калитка поднимает движок и трогает данные владельца, а проверять надо
// ПОВЕДЕНИЕ ЭКРАНА (дедупликация черновика, догон, состояния). Двери повторяют контракт §2.

import http from "node:http";
import { createReadStream, existsSync, readFileSync } from "node:fs";
import { extname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const HERE = fileURLToPath(new URL(".", import.meta.url));
const WEB = resolve(HERE, "../../DshPanel/WebAssets");
const DICT = resolve(HERE, "../../DshPanel/Localization");
const PORT = Number(process.env.PORT ?? 43217);

/** S6: отказы-слова калитки, которые появятся в словарях панели вместе с t5 (текст — t2 §2, 24/28). */
const S6_GATE_WORDS = {
  ru: {
    PhoneRenameTaken: "Это название уже занято. Выберите другое.",
    PhoneTaskWorkspaceGone: "Этого пространства больше нет на компьютере. Выберите другое.",
    PhoneRenameSubagent: "Это подчинённая сессия: переименовать её с телефона нельзя.",
  },
  en: {
    PhoneRenameTaken: "That name is already used. Choose another one.",
    PhoneTaskWorkspaceGone: "That workspace is no longer on the computer. Choose another one.",
    PhoneRenameSubagent: "This is a subagent session: it cannot be renamed from the phone.",
  },
  zh: {
    PhoneRenameTaken: "该名称已被占用，请换一个。",
    PhoneTaskWorkspaceGone: "电脑上已没有该工作空间，请换一个。",
    PhoneRenameSubagent: "这是子会话，无法在手机上重命名。",
  },
};

const overlay = JSON.parse(readFileSync(join(HERE, "fixtures/words-overlay.json"), "utf8"));
const panel = {
  ru: JSON.parse(readFileSync(join(DICT, "ru.json"), "utf8")),
  en: JSON.parse(readFileSync(join(DICT, "en.json"), "utf8")),
  zh: JSON.parse(readFileSync(join(DICT, "zh.json"), "utf8")),
};
// Стенд говорит СЛОВАМИ ПАНЕЛИ; фикстура — запасной путь для ключей, которых в панели ещё нет.
// `WORDS_FROM_PANEL=1` — проверка «живая страница не показывает имена ключей»: берём ТОЛЬКО панель.
const panelOnly = process.env.WORDS_FROM_PANEL === "1";
const WORDS = panelOnly
  ? { ru: panel.ru, en: panel.en, zh: panel.zh }
  : {
      ru: { ...panel.ru, ...overlay.ru, ...S6_GATE_WORDS.ru },
      en: { ...panel.en, ...overlay.en, ...S6_GATE_WORDS.en },
      zh: { ...panel.zh, ...overlay.zh, ...S6_GATE_WORDS.zh },
    };

const shell = readFileSync(join(WEB, "shell.html"), "utf8");
const assets = JSON.parse(readFileSync(join(WEB, "assets.json"), "utf8"));

const MIME = {
  ".js": "text/javascript; charset=utf-8",
  ".css": "text/css; charset=utf-8",
  ".svg": "image/svg+xml",
  ".png": "image/png",
  ".woff2": "font/woff2",
  ".map": "application/json",
  ".html": "text/html; charset=utf-8",
  ".webmanifest": "application/manifest+json; charset=utf-8",
};

/** Состояние стенда. Тест меняет его через `POST /__mock/scenario`. */
let scenario = {
  authed: true,
  lang: "ru",
  list: "ok",
  // DEF-309: heartbeat панели. `down` — панель упала (сеть устройства при этом есть: L1=true, L2=false).
  health: "ok",
  // DEF-309 (часть 2): `panel: "down"` — «мобильная сеть»: сеть есть, панель недоступна (оболочка/двери/health 503).
  panel: "ok",
  pair: "ok",
  question: "none",
  answer: "ok",
  cancel: "ok",
  // S3: двери задачи, стопа и очереди (контракт §2–§6)
  task: "ok",
  newtask: "ok",
  stop: "stopped",
  queue: "ok",
  remove: "ok",
  // W5: живой список — одна строка меняет слово по подсказке; поток подсказки может рваться.
  w5Running: true,
  // W14 (DEF-150): строка `session-live` говорит «работает», пока его живой ход не кончился
  // (`turn-end` ниже снимает флаг — как это делает настоящая калитка, `PhoneLive.cs`).
  liveRunning: true,
  listLive: "ok",
  // S3b-UI (t8): фото в чате — какие записи с вложениями добавить к ленте `session-live`
  // (`single`/`group`/`gone`) и как отвечает дверь чтения (`ok`/`gone`/`unreadable`/`slow`).
  // По умолчанию — ничего: чужие проверки видят ПРЕЖНЮЮ ленту (счёт строк не смеет поменяться).
  photoFeed: "none",
  attachment: "ok",
  // S3b-UI (t9): как отвечают действия очереди — ok / fail (edit 502) / unavailable (steer 409).
  steer: "ok",
  edit: "ok",
  // S6: пространства в ответе списка. "on" — одно пространство на все строки (так живёт владелец);
  // "two" — два пространства и «Без группы»; "running" — одна группа работает и никто не спрашивает
  // (нужно для кружка работы: вопрос сильнее работы, и в "two" он всегда перебивает);
  // "none" — пространств нет вовсе (композер без выбора); "unread" — группировки нет (плоский список).
  spaces: "on",
  // S6: как отвечают двери переименования: ok / conflict (409) / bad (400) / fail (502 без слов) / cut.
  rename: "ok",
  wrename: "ok",
  // ВОЛНА 8 (6.1): как отвечают двери архива: ok / active (409) / gone (404) / fail (502 без слов).
  archive: "ok",
  unarchive: "ok",
  // DEF-328 (t12): задержка ответа двери архива в мс (проверка «Вернуть» в полёте); 0 — сразу.
  archiveDelay: 0,
};

/** Последнее тело `POST /answer` — чтобы проверка видела, что ушло, а не только что показалось. */
let lastAnswer = null;

/** S3: тела и счётчики дверей — проверка видит, что ушло, а не только что показалось. */
let lastPrompt = null;
let lastNew = null;
let promptCalls = 0;
let newCalls = 0;
let stopCalls = 0;
let designMode = false;
let lastQueueSession = "";
/** S4a: счётчики чтения списка и очереди — «таймера нет» и «живой кадр не опрос» доказываются числом. */
let listCalls = 0;
let queueCalls = 0;
/** W10 (§5.2): сколько раз стучали в `POST /answer` — «Далее» обязано НЕ отправлять, и это число. */
let answerCalls = 0;
/** S4a: одноразовая подсказка `stale` — калитка «снимает флаг, выдавая ответ» (R1 §5.2). */
let stalePending = 0;
/** S3b-UI (t8): сколько раз лента читала вложение — «миниатюра из двери, а не из воздуха». */
let attachmentCalls = 0;
/** S3b-UI (t9): счётчики и тела действий очереди — проверка видит, что ушло. */
let steerCalls = 0;
let editCalls = 0;
let lastSteer = null;
let lastEdit = null;
/** S6: тела и счётчики дверей переименования — проверка видит, что ушло, а не только что показалось. */
let renameCalls = 0;
let wrenameCalls = 0;
let lastRename = null;
let lastWrename = null;
/** ВОЛНА 8 (6.1): архив/возврат — счётчики, тела и локальный архивный набор стенда. */
let archiveCalls = 0;
let unarchiveCalls = 0;
let lastArchive = null;
let lastUnarchive = null;
let archivedMock = new Set();
/** S3b-UI (t9): просмотр обязан просить ПОЛНЫЙ кадр (`size=full`), миниатюры — превью. */
let fullCalls = 0;
let previewCalls = 0;
/** S4a: НОМЕР ЗАХОДА в поток `session-retry` — первый отказ постоянный, второй живой. */
let liveSeq = 0;
/** S4a/D2: номер захода в поток `session-lost-many` — длинный снимок отдаётся только первый раз. */
let lostSeq = 0;
/** Догруз старых (D1 §4.2): сколько страниц уже отдано и сколько раз просили — «одна за подход». */
let pageCalls = 0;
let olderPage = 0;
/** Хвост S4a: живой поток `session-long` — в него льёт `POST /__mock/push` («новые, пока человек листал»). */
let longStream = null;
/** W5: живые подсказки списка — поток `GET /api/phone/list/live` и счётчики открытий/закрытий. */
const listLiveStreams = new Set();
let listLiveOpens = 0;
let listLiveCloses = 0;
/** t11: живые потоки СЕССИЙ (`GET /api/phone/live`) — в них стенд шлёт эхо вклинивания. */
const liveStreams = new Set();
/**
 * t11: ВКЛИНИВШИЕСЯ пункты. Движок переносит их из `next-turn` в ТЕКУЩИЙ ход (`next-step`):
 * в списке сессий они больше НЕ очередь — бейдж телефона считает только `nextTurn`.
 */
let steeredItems = [];
// S3b-UI (t17): эхо журнала ДОЛЖНО пережить перезагрузку страницы — иначе проверка «ушёл в список и
// вернулся» увидела бы пустую ленту на исправном продукте (движок-то запись сохраняет). Поэтому
// эхо кладётся и в снимок журнала, а не только в живой поток.
let steeredEchoRecords = [];
/** Номер записи для эха вклинивания: выше `FEED` (seq 1…6), чтобы запись встала в конец ленты. */
let steerEchoSeq = 60;
/** Хвост S4a: номер записи для этих сообщений; сбрасывается новым сценарием (как все счётчики). */
/** Хвост S4a: номер записи для этих сообщений; сбрасывается новым сценарием (как все счётчики).
 *  DEF-276: старше 200 — выше любой записи фикстуры `session-long` (ходы 8×10 + turn-end), иначе
 *  «новое» не было бы новым по `seq`. */
let pushSeq = 200;
/** S4a: имя события `queue` в живом потоке и его форма — как у `GET /api/phone/queue`. */

/** Очередь стенда: её меняют D1 и D5, её читает D4. */
let queueItems = [
  // S3b-UI (t9): у пункта есть ВРЕМЯ (эпоха мс) и ВЛОЖЕНИЯ (id/mediaType/bytes) — так их отдаёт
  // калитка t6. Первый пункт массива — ПЕРВЫЙ К ОТПРАВКЕ: экран рендерит его внизу в «Следующем».
  {
    id: "item-steering",
    text: "Сначала посмотри журнал сборки.",
    chars: 31,
    placement: "steering",
    createdAt: 1794655867000,
    attachments: [],
  },
  {
    id: "item-queued",
    text: "Потом почини два упавших теста.",
    chars: 32,
    placement: "queued",
    createdAt: 1794655927000,
    attachments: [],
  },
];

function queueBody(lang) {
  const sessionId = lastQueueSession || "session-live";
  const base = { ok: true, sessionId };
  if (scenario.queue === "no-live")
    return {
      status: 200,
      body: {
        ...base,
        state: "no-live",
        total: 0,
        shown: 0,
        hasMore: false,
        items: [],
        message: WORDS[lang].PhoneQueueNoLive,
      },
    };
  if (scenario.queue === "unreadable")
    return { status: 502, body: { ok: false, message: WORDS[lang].PhoneQueueUnreadable } };
  if (scenario.queue === "busy")
    return { status: 429, body: { ok: false, message: WORDS[lang].PhoneQueueBusy } };
  if (scenario.queue === "empty")
    return {
      status: 200,
      body: { ...base, state: "ok", total: 0, shown: 0, hasMore: false, items: [] },
    };
  /** Фото-сценарий: СОБСТВЕННЫЙ изменяемый состав — правка B меняет его, как настоящую очередь. */
  if (scenario.queue === "photo") {
    // S3b-UI (t9): пункт с ФОТО — миниатюра 44 слева и просмотр с неё; время у пункта есть.
    return {
      status: 200,
      body: {
        ...base,
        state: "ok",
        total: photoItems.length,
        shown: photoItems.length,
        hasMore: false,
        items: photoItems,
      },
    };
  }
  if (scenario.queue === "many") {
    const long = `${"Длинный пункт очереди. ".repeat(12)}конец`;
    const items = Array.from({ length: 20 }, (_, index) => ({
      id: `item-many-${index}`,
      text: index === 0 ? `${long.slice(0, 299)}…` : `Пункт ${index + 1}`,
      chars: index === 0 ? long.length : 8,
      placement: index % 2 === 0 ? "steering" : "queued",
    }));
    return {
      status: 200,
      body: { ...base, state: "ok", total: 45, shown: 20, hasMore: true, items },
    };
  }
  if (scenario.queue === "manyEqual") {
    // S4a, D2 F-06: `hasMore: true` при `shown == total` — строка «Показаны первые N из N» не должна печататься.
    const items = queueItems.map((item, index) => ({ ...item, id: `item-eq-${index}` }));
    return {
      status: 200,
      body: {
        ...base,
        state: "ok",
        total: items.length,
        shown: items.length,
        hasMore: true,
        items,
      },
    };
  }
  return {
    status: 200,
    body: {
      ...base,
      state: "ok",
      total: queueItems.length,
      shown: queueItems.length,
      hasMore: false,
      items: queueItems,
    },
  };
}
const SESSION_LIVE = {
  sessionId: "session-live",
  title: "Починить калитку",
  updatedAt: 1761770000000,
  running: true,
  blank: false,
  question: false,
  stats: { turns: 2, steps: 5 },
  outline: [
    { turn: 2, seq: 41, prompt: "Проверь сборку", response: "Сборка прошла. Упали два теста." },
  ],
  inbox: { nextTurn: 0, nextStep: 0 },
};
const SESSION_QUESTION = {
  sessionId: "session-question",
  title: "Собрать список сессий",
  updatedAt: 1761769000000,
  running: false,
  blank: false,
  question: true,
  stats: { turns: 4, steps: 12 },
  outline: [{ turn: 4, seq: 30, prompt: "Что дальше?", response: "Нужен ваш выбор." }],
  inbox: { nextTurn: 0, nextStep: 0 },
};
const SESSION_BLANK = {
  sessionId: "session-blank",
  title: null,
  updatedAt: 1761768000000,
  running: false,
  blank: true,
  question: false,
  stats: { turns: 0, steps: 0 },
  outline: [],
  inbox: { nextTurn: 0, nextStep: 0 },
};
const SESSION_DONE = {
  sessionId: "session-done",
  title: "Обновление панели",
  updatedAt: 1761767000000,
  running: false,
  blank: false,
  question: false,
  stats: { turns: 7, steps: 20 },
  // t11: бейдж — только `nextTurn` (очередь): два пункта ЖДУТ хода, поэтому счёт 2, а `nextStep` в него не входит.
  outline: [{ turn: 7, seq: 99, prompt: "Собери", response: "Готово." }],
  inbox: { nextTurn: 2, nextStep: 0 },
};

/** Второй blank: на телефоне 6 строк, из них 2 пустые — видимых 4 (D1 §6, приёмка 11.11.2026). */
const SESSION_BLANK2 = {
  sessionId: "session-blank-2",
  title: null,
  updatedAt: 1761766000000,
  running: false,
  blank: true,
  question: false,
  stats: { turns: 0, steps: 0 },
  outline: [],
  inbox: { nextTurn: 0, nextStep: 0 },
};

/** Шестая строка — обычная сессия: вместе с live, question и done их четыре ВИДИМЫХ из шести. */
const SESSION_DONE2 = {
  sessionId: "session-done-2",
  title: "Проверка сборки",
  updatedAt: 1761766000000,
  running: false,
  blank: false,
  question: false,
  stats: { turns: 5, steps: 11 },
  outline: [{ turn: 5, seq: 60, prompt: "Проверь", response: "Готово." }],
  inbox: { nextTurn: 0, nextStep: 0 },
};

/**
 * S6: приделать к ответу списка пространства и workspaceId строк — ТАК ЖЕ, как это сделает калитка
 * (t3 ADR-3): порядок групп — порядок реестра, «Без группы» — псевдогруппа клиента, числа сводки
 * считаются по строкам, которые телефон ПОКАЗЫВАЕТ (blank не в счёт, кроме строки с вопросом).
 *
 * Стенд не выдумывает правил: он повторяет форму ответа из проекта, чтобы проверка вида не
 * разошлась с калиткой.
 */
function visibleRows(items) {
  return items.filter((item) => item.blank !== true || item.question === true);
}

function countsOf(rows) {
  return {
    sessions: rows.length,
    running: rows.filter((row) => row.running === true).length,
    waiting: rows.filter((row) => row.question === true).length,
    queued: rows.reduce((sum, row) => sum + Number(row.inbox?.nextTurn ?? 0), 0),
  };
}

function designBody() {
  const at = (h, m) => {
    const d = new Date();
    d.setHours(h, m, 0, 0);
    return d.getTime();
  };
  const items = [
    {
      ...SESSION_LIVE,
      sessionId: "design-live",
      title: "Починить калитку",
      updatedAt: at(12, 41),
      outline: [{ turn: 3, seq: 9, prompt: "Почини", response: "разбираю D16" }],
      inbox: { nextTurn: 2, nextStep: 0 },
      workspaceId: "ws-harness",
    },
    {
      ...SESSION_LIVE,
      sessionId: "design-question",
      title: "Собрать список сессий",
      updatedAt: at(12, 16),
      running: false,
      question: true,
      stats: { turns: 2, steps: 4 },
      outline: [],
      inbox: { nextTurn: 0, nextStep: 0 },
      workspaceId: "ws-harness",
    },
    {
      ...SESSION_DONE,
      sessionId: "design-done",
      title: "Обновление панели",
      updatedAt: at(11, 58),
      outline: [{ turn: 7, seq: 9, prompt: "Собери", response: "42 файла, 0 ошибок" }],
      inbox: { nextTurn: 0, nextStep: 0 },
      workspaceId: "ws-harness",
    },
    {
      ...SESSION_DONE2,
      sessionId: "design-build",
      title: "Проверка сборки",
      updatedAt: at(10, 22),
      outline: [{ turn: 5, seq: 6, prompt: "Проверь", response: "2768 тестов зелёные" }],
      inbox: { nextTurn: 0, nextStep: 0 },
      workspaceId: "ws-harness",
    },
    {
      ...SESSION_LIVE,
      sessionId: "design-long",
      title: "Длинная лента",
      updatedAt: at(9, 0) - 86400000,
      running: false,
      stats: { turns: 0, steps: 0 },
      outline: [],
      inbox: { nextTurn: 0, nextStep: 0 },
      workspaceId: null,
    },
  ];
  return {
    ok: true,
    stale: false,
    total: 5,
    shown: 5,
    items,
    grouping: "ok",
    workspaces: [
      {
        id: "ws-harness",
        title: "Harness",
        since: 1794850000000,
        ...countsOf(items.filter((i) => i.workspaceId === "ws-harness")),
      },
    ],
    ungrouped: countsOf(items.filter((i) => i.workspaceId === null)),
  };
}

function applySpaces(body) {
  if (body.ok !== true || !Array.isArray(body.items)) return body;
  if (designMode) return body;
  if (scenario.spaces === "unread") return body;
  // Проверки ПУСТОГО экрана (list: empty/allBlank) живут в плоском режиме: там своё пустое состояние
  // с прежними словами. Группировка с пустым пространством проверяется сценарием spaces: "two".
  if (scenario.list === "empty" || scenario.list === "allBlank") return body;

  if (scenario.spaces === "none") {
    return { ...body, grouping: "ok", workspaces: [], ungrouped: countsOf([]) };
  }

  if (scenario.spaces === "two") {
    // Два пространства и «Без группы»: хватает, чтобы проверить порядок, сворачивание и сводку.
    const owner = {
      "session-live": "ws-harness",
      "session-question": "ws-harness",
      "session-done-2": "ws-audit",
    };
    const items = body.items.map((item) =>
      owner[item.sessionId] === undefined
        ? { ...item, workspaceId: null }
        : { ...item, workspaceId: owner[item.sessionId] },
    );
    const bySpace = (id) => visibleRows(items).filter((item) => item.workspaceId === id);
    const loose = visibleRows(items).filter((item) => item.workspaceId === null);
    return {
      ...body,
      items,
      grouping: "ok",
      workspaces: [
        {
          id: "ws-harness",
          title: "Harness",
          since: 1794850000000,
          ...countsOf(bySpace("ws-harness")),
        },
        { id: "ws-audit", title: "Аудит", since: 1794800000000, ...countsOf(bySpace("ws-audit")) },
        // Пространство БЕЗ строк остаётся заголовком — иначе в него не переименовать (t3 ADR-3 п. 9).
        { id: "ws-empty", title: "Пустое", since: 1794700000000, ...countsOf([]) },
      ],
      ungrouped: countsOf(loose),
    };
  }

  if (scenario.spaces === "running") {
    // Одна группа работает, вопросов нет — так видно наш кружок работы в сводке.
    const items = body.items.map((item) => ({
      ...item,
      workspaceId: "ws-harness",
      question: false,
    }));
    const rows = visibleRows(items);
    return {
      ...body,
      items,
      grouping: "ok",
      workspaces: [{ id: "ws-harness", title: "Harness", since: 1794850000000, ...countsOf(rows) }],
      ungrouped: countsOf([]),
    };
  }

  // "on" — одно пространство на все строки (быт владельца): заголовок есть, «Без группы» нет.
  const items = body.items.map((item) => ({ ...item, workspaceId: "ws-harness" }));
  const rows = visibleRows(items);
  return {
    ...body,
    items,
    grouping: "ok",
    workspaces: [{ id: "ws-harness", title: "Harness", since: 1794850000000, ...countsOf(rows) }],
    ungrouped: countsOf([]),
  };
}

function listBody(lang) {
  listCalls += 1;
  const stale = stalePending > 0 || scenario.stale === true;
  if (designMode) return { status: 200, body: designBody() };
  if (stalePending > 0) stalePending -= 1;
  if (scenario.list === "error")
    return { status: 502, body: { ok: false, message: WORDS[lang].PhoneWebListUnreadable } };
  if (scenario.list === "empty")
    return { status: 200, body: { ok: true, stale, total: 0, shown: 0, items: [] } };
  // W5: одна строка, меняющая слово по подсказке (running → false без возврата на вкладку).
  if (scenario.list === "w5") {
    const items = [
      {
        ...SESSION_LIVE,
        sessionId: "session-w5",
        title: "Живой список",
        running: scenario.w5Running !== false,
      },
    ];
    return { status: 200, body: { ok: true, stale, total: 1, shown: 1, items } };
  }
  // W14 (DEF-150): строка сессии ГОВОРИТ «Работает» (работает подчинённая), а лента кончается
  // `turn-end`. Раньше шапка печатала «Закончила» — ровно жалоба владельца 12.11.2026.
  // `running` переключается `POST /__mock/w5 {running}`: тест видит, что шапка гаснет сама.
  if (scenario.list === "headLive") {
    const items = [
      {
        ...SESSION_DONE,
        sessionId: "session-idle",
        title: "Спокойная сессия",
        running: scenario.w5Running !== false,
      },
    ];
    return { status: 200, body: { ok: true, stale, total: 1, shown: 1, items } };
  }
  if (scenario.list === "many") {
    const items = [];
    for (let i = 0; i < 50; i += 1) {
      items.push({ ...SESSION_DONE, sessionId: `session-many-${i}`, title: `Сессия ${i + 1}` });
    }
    return { status: 200, body: { ok: true, stale, total: 60, shown: 50, items } };
  }
  // D1 §6: blank с ВИСЯЩИМ ВОПРОСОМ остаётся и говорит «Ждёт ответа» — вопрос не пустота.
  if (scenario.list === "blankQuestion") {
    const items = [
      SESSION_LIVE,
      {
        ...SESSION_BLANK,
        sessionId: "session-blank-question",
        question: true,
        updatedAt: 1761769000000,
      },
      SESSION_BLANK2,
      SESSION_QUESTION,
    ];
    return {
      status: 200,
      body: { ok: true, stale, total: items.length, shown: items.length, items },
    };
  }
  // D1 §6: все строки пустые → существующее пустое состояние, а не пустой список.
  if (scenario.list === "allBlank") {
    const items = [SESSION_BLANK, SESSION_BLANK2];
    return {
      status: 200,
      body: { ok: true, stale, total: items.length, shown: items.length, items },
    };
  }
  // D3/W4: строки списка расходятся с живым потоком — источник шапки живой.
  // session-many: строка «Закончила», а в сессии идёт ход. session-created-1: строка есть, лента пуста.
  if (scenario.list === "quietRoot") {
    const items = [
      { ...SESSION_DONE2, sessionId: "session-many", title: "Длинная сессия" },
      { ...SESSION_DONE2, sessionId: "session-created-1", title: "Созданная сессия" },
    ];
    return {
      status: 200,
      body: { ok: true, stale, total: items.length, shown: items.length, items },
    };
  }
  // 6 строк, из них 2 blank (слово владельца 11.11.2026): видимых 4, и «Сессий: 4».
  const items = [
    // W14: флаг строки живой сессии — из состояния стенда, а не зашит «true» (иначе после
    // `turn-end` строка продолжала бы говорить «Работает» и шапка никогда бы не гасла).
    // t11: бейдж строки — ТОЛЬКО `nextTurn` (очередь), вклинившиеся (`nextStep`) в него не входят:
    // движок уже унёс их в текущий ход, и телефон их в очереди не покажет.
    {
      ...SESSION_LIVE,
      running: scenario.liveRunning !== false,
      inbox: { nextTurn: queueItems.length, nextStep: steeredItems.length },
    },
    SESSION_QUESTION,
    SESSION_BLANK,
    SESSION_BLANK2,
    SESSION_DONE,
    SESSION_DONE2,
  ];
  // DEF-291: отдельная строка с числом ходов — только по сценарию list: "meta", чтобы не менять
  // состав списка соседним проверкам (def284 и др. меряют зазор в своём сценарии).
  if (scenario.list === "meta") {
    items.push({
      ...SESSION_LIVE,
      sessionId: "session-meta",
      title: "Мета шапки",
      stats: { turns: 12, steps: 40 },
      inbox: { nextTurn: 0, nextStep: 0 },
    });
  }

  return {
    status: 200,
    body: { ok: true, stale, total: items.length, shown: items.length, items },
  };
}

const T = (() => {
  const d = new Date();
  d.setHours(12, 41, 0, 0);
  return d.getTime();
})();
const FEED = [
  { type: "turn", seq: 1, time: T, turn: 1 },
  { type: "user", seq: 2, time: T, text: "Проверь сборку и скажи, что упало." },
  { type: "assistant", seq: 3, time: T, text: "Сборка прошла. Упали два теста в наборе калитки." },
  { type: "tool-call", seq: 4, time: T, name: "dotnet test", callId: "call-1" },
  { type: "tool-result", seq: 5, time: T, callId: "call-1", failed: false },
  { type: "assistant", seq: 6, time: T, text: "Сейчас смотрю журнал." },
];

// ── S3b-UI (t8): ФОТО В ЧАТЕ ───────────────────────────────────────────────────────────────────
//
// Записи с вложениями добавляются к ленте ТОЛЬКО по сценарию `photoFeed`: чужие проверки считают
// строки `session-live` (s3/session), и молчаливое добавление сломало бы их числа.

/** id в форме двери вложения (t5): `sha256:` и 64 шестнадцатеричных знака. */
const photoId = (n) => `sha256:${n.toString(16).padStart(64, "0")}`;

const PHOTO_BASE = [
  {
    id: "item-photo",
    text: "",
    chars: 0,
    placement: "queued",
    createdAt: 1794655867000,
    attachments: [
      { id: photoId(5), mediaType: "image/jpeg", bytes: 2048 },
      { id: photoId(6), mediaType: "image/jpeg", bytes: 2048 },
    ],
  },
  {
    id: "item-plain",
    text: "Текстовый пункт после фото.",
    chars: 25,
    placement: "steering",
    createdAt: 1794655927000,
    attachments: [],
  },
];
let photoItems = PHOTO_BASE.map((item) => ({ ...item }));

/** Записи человека с фото для ленты `session-live` — по сценарию. */
function photoFeedRecords() {
  switch (scenario.photoFeed) {
    case "single":
      return [{ type: "user", seq: 20, time: T, text: "", attachments: [photoId(1)] }];
    case "group":
      return [
        {
          type: "user",
          seq: 21,
          time: T,
          text: "Снимки со стенда",
          attachments: [1, 2, 3, 4, 5].map(photoId),
        },
      ];
    case "gone":
      return [{ type: "user", seq: 22, time: T, text: "", attachments: [photoId(9)] }];
    default:
      return [];
  }
}

// НАСТОЯЩИЕ БАЙТЫ JPEG (1×1, стандартный минимальный кадр): дверь чтения отдаёт картинку, а не
// JSON, и миниатюра в ленте обязана её ДЕКОДИРОВАТЬ — проверка смотрит `naturalWidth`.
const JPEG_BYTES = Buffer.from(
  "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/wAALCAABAAEBAREA/8QAFAABAAAAAAAAAAAAAAAAAAAACf/EABQQAQAAAAAAAAAAAAAAAAAAAAD/2gAIAQEAAD8A/2Q==",
  "base64",
);

function sendAttachment(res) {
  res.writeHead(200, {
    "Content-Type": "image/jpeg",
    "Content-Length": String(JPEG_BYTES.length),
    // Как у калитки (t5): браузер не кэширует кадр, кэш живёт в памяти калитки.
    "Cache-Control": "private, no-store",
  });
  res.end(JPEG_BYTES);
}

// S3c: реплика агента с разметкой и с КАЖДОЙ границей владельца в одном тексте —
// разрешённое (абзац, заголовок, список, код, цитата, ссылка) и запрещённое (сырой HTML, картинка,
// разрешённое (абзац, заголовок, список, код, цитата, ссылка, таблица) и запрещённое (сырой HTML,
// картинка, чужие схемы). Так одна проверка видит и то, и другое рядом.
const MD_LONG_CODE = `const veryLongLine = "${"0123456789".repeat(14)}"; // строка длиннее окна телефона`;
const MD_RICH = [
  "## Итог проверки",
  "",
  "Сборка **прошла**, но *два* теста упали — см. `dp-gate.test.ts`.",
  "",
  "- пункт раз",
  "- пункт два",
  "  - вложенный",
  "",
  "> Цитата из журнала.",
  "",
  "```js",
  MD_LONG_CODE,
  "```",
  "",
  "| проверка | итог |",
  "| --- | --- |",
  "| сборка | зелёная |",
  "",
  "Картинка: ![схема сборки](https://example.com/scheme.png)",
  "",
  "Сырой HTML: <b>жирный тегом</b>, <script>alert(1)</script>, <img src=x onerror=alert(2)>",
  "",
  "Ссылки: [годная](https://example.com/x), [злая](javascript:alert(3)), [рядом](/session/1).",
].join("\n");

// D12 (t3): ТАБЛИЦА — ОРГАН ЛЕНТЫ. Одна реплика со всеми сценариями брифа 1–12: широкая на шесть
// столбцов, широкая на восемь (для 720), длинная ячейка и слово без пробелов, код и ссылка
// в ячейке, markdown-картинка в ячейке, пустая (только шапка) и XSS-набор в ячейках. Таблиц здесь
// СЕМЬ, и они в ОДНОЙ реплике — так проверяется и «несколько таблиц» (сценарий 9).
// Тексты — из стенда нормы (`_team\d12-tablicy\kadry\stand-norma.html`), чтобы замеры вёрстки
// (539 / 897 / 328 / 688) совпадали с нормой D1: числа проверок ниже — не выдуманные.
const MD_TABLES = [
  "## Таблицы в отчёте",
  "",
  "Широкая таблица — шесть столбцов:",
  "",
  "| Шаг | Что | Кто | Когда | Статус | Заметка |",
  "| --- | --- | --- | --- | --- | --- |",
  "| 1 | Сценарии и края | капитан | 15.11 | готово | без кода |",
  "| 2 | Опрос по виду | дизайн-лидер | 15.11 | готово | кадры 360/720 |",
  "| 3 | Код таблицы | мобильная веб | 16.11 | ждёт | DOMPurify |",
  "| 4 | Гейт и мутации | проверяющий | 16.11 | ждёт | 10 проверок |",
  "",
  "Восемь столбцов — на 720 тоже шире реплики:",
  "",
  "| № | Проверка | Итог | Время | Цвет | Замечания | Сборка | Файл |",
  "| --- | --- | --- | --- | --- | --- | --- | --- |",
  "| 1 | сборка решения | 0 ошибок компиляции | 2:10 | зелёный | замечаний нет | build-250d210 | Лог сборки |",
  "| 2 | юнит-тесты C# | 2483 прошли | 4:02 | зелёный | DEF-197 мигает под нагрузкой | test-250d210 | Лог тестов |",
  "| 3 | e2e пульта | 232 прошли | 6:18 | зелёный | стенд на порту 43217 | e2e-250d210 | Лог e2e |",
  "",
  "Длинная ячейка — абзац целиком, без кнопки:",
  "",
  "| Пункт | Комментарий |",
  "| --- | --- |",
  '| DEF-187 | `format:check` зелёный только в этом рабочем дереве: prettier `endOfLine: lf` против CRLF свежего checkout — лечится одной строкой `"endOfLine": "auto"`, а не правилом `.gitattributes`. |',
  "| DEF-197 | Таймерные тесты мигают под нагрузкой; названо, не блокер. |",
  "| sha256 | 4f1c9a0e5b7d2c8f3a6e1b4d7f0a9c2e5b8d1f4a7c0e3b6d9f2a5c8e1b4d7f0a |",
  "",
  "Код и ссылка в ячейке:",
  "",
  "| Что | Чем |",
  "| --- | --- |",
  "| allowlist | `MARKUP_ALLOWED_TAGS` — `table`, `thead`, `tbody`, `tr`, `th`, `td` |",
  "| ссылка | [WCAG 2.2](https://www.w3.org/TR/WCAG22/) — та же вкладка |",
  "",
  "Картинка в ячейке — только её alt-текст:",
  "",
  "| Файл | Схема |",
  "| --- | --- |",
  "| отчёт | ![схема таблицы](https://example.com/table.png) |",
  "",
  "Пустая — только шапка, тела нет:",
  "",
  "| Шаг | Что | Кто | Когда | Статус | Заметка |",
  "| --- | --- | --- | --- | --- | --- |",
  "",
  "XSS в ячейках:",
  "",
  "| а | б |",
  "| --- | --- |",
  "| <script>alert(1)</script> | <img src=x onerror=alert(2)> |",
  '| <div style="color:red" onclick="alert(3)">накрыть</div> | [клик](javascript:alert(4)) |',
  '| <span style="color:red">алый</span> | <table><tr><td colspan="2" rowspan="2">свой</td></tr></table> |',
].join("\n");

const OLDER = [
  { type: "turn", seq: 1, time: T - 100, turn: 1 },
  { type: "user", seq: 2, time: T - 99, text: "Самое первое сообщение человека." },
  { type: "assistant", seq: 3, time: T - 98, text: "Самое первое сообщение агента." },
];

function readBody(req, done) {
  let raw = "";
  req.on("data", (chunk) => {
    raw += chunk;
  });
  req.on("end", () => done(raw));
}

/** Ответ двери вопроса по сценарию: форма та же, что у калитки (контракт §2.3). */
function questionBody(words) {
  const sessionId = scenario.questionSession ?? "session-live";
  const base = {
    eventId: "evt-1",
    sessionId,
    fromSubagent: scenario.fromSubagent === true,
    expiresAt: new Date(Date.now() + 600_000).toISOString(),
    remainingSeconds: 600,
  };
  const single = [
    {
      id: "q1",
      question: "Что делаем с упавшими тестами?",
      detail: "Два теста в наборе калитки.",
      header: "Сборка",
      options: [
        { label: "Починить сейчас" },
        { label: "Оставить как есть", description: "Запишем в долги" },
        { label: "Сначала посмотреть журнал" },
      ],
    },
  ];

  switch (scenario.question) {
    case "single":
      return { state: "question", ...base, questions: single };
    case "multi":
      return {
        state: "question",
        ...base,
        questions: [
          {
            id: "q1",
            question: "Какие проверки запустить?",
            options: [{ label: "Сборка" }, { label: "Тесты" }, { label: "Формат" }],
            multiSelect: true,
          },
        ],
      };
    case "two":
      return {
        state: "question",
        ...base,
        questions: [
          single[0],
          {
            id: "q2",
            question: "Какие проверки?",
            options: [{ label: "Сборка" }, { label: "Тесты" }],
            multiSelect: true,
          },
        ],
      };
    case "nooptions":
      return {
        state: "question",
        ...base,
        questions: [{ id: "q1", question: "Опишите словами, что сделать." }],
      };
    case "fallback":
      return { state: "question", ...base, sessionId: "", questions: single };
    case "taken":
      return { state: "taken", eventId: "evt-1", message: words.PhonePageTaken };
    case "unreadable":
      return { state: "unreadable", eventId: "evt-1", message: words.PhonePageUnreadable };
    case "no-answer":
      return {
        state: "no-answer",
        eventId: "evt-1",
        message: String(words.PhoneGateQuestionNoAnswerFormat).replace("{0}", "10"),
      };
    case "answered":
      return { state: "answered", eventId: "evt-1", message: words.PhonePageAnswered };
    case "cancelled":
      return { state: "cancelled", eventId: "evt-1", message: words.PhonePageCancelled };
    default:
      return { state: "none", message: words.PhoneGateNoQuestionNow };
  }
}

function json(res, status, body) {
  const text = JSON.stringify(body);
  res.writeHead(status, {
    "Content-Type": "application/json; charset=utf-8",
    "Cache-Control": "no-store",
    "X-Content-Type-Options": "nosniff",
  });
  res.end(text);
}

function html(res, body) {
  res.writeHead(200, {
    "Content-Type": "text/html; charset=utf-8",
    "Cache-Control": "no-store",
    "X-Content-Type-Options": "nosniff",
  });
  res.end(body);
}

function escapeHtml(value) {
  return String(value)
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
}

function page(lang) {
  const words = WORDS[lang];
  const boot = {
    lang,
    authed: scenario.authed,
    device: "телефон",
    words,
    // DEF-290: веб переключает язык без перезагрузки — стенд отдаёт ВСЕ три словаря тем же
    // путём, что и калитка (`wordsByLang`).
    wordsByLang: WORDS,
  };
  return shell
    .replaceAll("__LANG__", lang)
    .replaceAll("__TITLE__", escapeHtml(words.PhonePageTitle ?? ""))
    .replaceAll("__BOOT__", escapeHtml(JSON.stringify(boot)))
    .replaceAll("__LOADING__", escapeHtml(words.PhoneWebLoading ?? ""))
    .replaceAll("__BOOT_FALLBACK__", escapeHtml(words.PhoneWebBootFallback ?? ""))
    .replaceAll("__NOSCRIPT_TITLE__", escapeHtml(words.PhoneWebNoScriptTitle ?? ""))
    .replaceAll("__NOSCRIPT_TEXT__", escapeHtml(words.PhoneWebNoScript ?? ""))
    .replaceAll("__JS__", assets.js)

    .replaceAll("__CSS__", assets.css)
    .replaceAll("__MANIFEST__", assets.manifest ?? "/assets/app.webmanifest");
}

function sse(res, lang) {
  res.writeHead(200, {
    "Content-Type": "text/event-stream; charset=utf-8",
    "Cache-Control": "no-store",
    "X-Content-Type-Options": "nosniff",
    Connection: "keep-alive",
  });
  const send = (event, data) => {
    if (res.writableEnded) return;
    res.write(`event: ${event}\ndata: ${JSON.stringify(data)}\n\n`);
  };
  const timers = [];
  const later = (ms, fn) => timers.push(setTimeout(fn, ms));
  const stop = () => {
    for (const timer of timers) clearTimeout(timer);
    timers.length = 0;
  };
  res.on("close", stop);
  // t7: «оборвать поток» — закрыть ответ СЕРВЕРА. Тогда страница видит конец потока сразу
  // (а не молчание до 45-секундного сторожа) и пробует переподключиться — это и проверяет сценарий 8.
  const cut = () => {
    stop();
    if (!res.writableEnded) res.end();
  };
  return { send, later, stop, cut };
}

const server = http.createServer((req, res) => {
  const url = new URL(req.url ?? "/", `http://127.0.0.1:${PORT}`);
  const lang = scenario.lang;
  const words = WORDS[lang];

  // t7 (сценарий 8 брифа «нет сети»): ОБОРВАТЬ ВСЕ ОТКРЫТЫЕ ЖИВЫЕ ПОТОКИ. Проверка ставит
  // `context.setOffline(true)` и зовёт эту дверь: поток кончается, страница пробует переподключиться —
  // попытка падает, а уже нарисованная таблица обязана остаться. Без двери ждать 45-секундного сторожа.
  if (url.pathname === "/__mock/cut-live" && req.method === "POST") {
    for (const stream of liveStreams) stream.cut();
    json(res, 200, { ok: true, cut: liveStreams.size });
    return;
  }

  // DEF-309 (часть 2): панель недоступна целиком (сеть устройства есть). `/`, двери и `/health` — 503;
  // сам стенд, `/assets/*` и `/sw.js` живы: SW-кэш отдаёт оболочку и статику, проверка видит кэш-старт.
  if (
    scenario.panel === "down" &&
    (url.pathname === "/" ||
      url.pathname === "/health" ||
      url.pathname === "/pair" ||
      url.pathname.startsWith("/api/"))
  ) {
    res.writeHead(503, {
      "Content-Type": "text/html; charset=utf-8",
      "Cache-Control": "no-store",
    });
    res.end("<!doctype html><title>panel down</title>");
    return;
  }

  if (url.pathname === "/health") {
    // DEF-309: тот же публичный ответ, что и у продукта (PhoneGate.cs): 200 {"ok":true}, no-store.
    // `slow` — ответ задерживается (1.3 с): видно состояние PROBING (пульс), пока проба идёт.
    // `down` — панель не отвечает, хотя сеть устройства есть (мобильная сеть вне дома).
    if (scenario.health === "slow") {
      setTimeout(() => json(res, 200, { ok: true }), 1300);
      return;
    }
    if (scenario.health === "down") {
      res.writeHead(503, {
        "Content-Type": "application/json; charset=utf-8",
        "Cache-Control": "no-store",
      });
      res.end('{"ok":false}');
      return;
    }
    json(res, 200, { ok: true });
    return;
  }

  // ── чтение вложения (S3b-UI, дверь t5) ────────────────────────────────────────────────────
  //
  // Тело — БАЙТЫ катинки, а не JSON (так отвечает калитка после t5). Отказы — как у неё же:
  // 404 — «больше не хранится» (нет вложения / чужой id / срок), 502 — «не открылось».
  if (url.pathname === "/api/phone/attachment" && req.method === "GET") {
    attachmentCalls += 1;
    const size = url.searchParams.get("size") ?? "preview";
    if (size === "full") fullCalls += 1;
    else previewCalls += 1;
    const session = url.searchParams.get("session") ?? "";
    const id = url.searchParams.get("id") ?? "";
    const known = /^sha256:[0-9a-f]{64}$/u.test(id);
    if (scenario.attachment === "slow") {
      setTimeout(() => sendAttachment(res), 900);
      return;
    }
    if (!known || session === "" || scenario.attachment === "gone") {
      json(res, 404, { ok: false, message: words.PhoneTaskAttachmentGone });
      return;
    }
    if (scenario.attachment === "unreadable") {
      json(res, 502, { ok: false, message: words.PhoneTaskAttachmentUnreadable });
      return;
    }
    sendAttachment(res);
    return;
  }

  if (url.pathname === "/__mock/scenario" && req.method === "POST") {
    let raw = "";
    req.on("data", (chunk) => {
      raw += chunk;
    });
    req.on("end", () => {
      try {
        const patch = JSON.parse(raw);
        scenario = { ...scenario, ...patch };
        // Новый сценарий — чистые счётчики: проверка числа запросов не наследует чужие.
        listCalls = 0;
        queueCalls = 0;
        stalePending = patch.staleOnce === true ? 1 : 0;
        liveSeq = 0;
        lostSeq = 0;
        pageCalls = 0;
        olderPage = 0;
        pushSeq = 200;
        // ВКЛИНИВАНИЕ (t21): новый сценарий — чистое состояние вклинивания, как и прочие счётчики.
        // Без этого эхо журнала прошлого теста (`steeredEchoRecords`) оставалось в снимке ленты
        // и текло в следующие проверки: падал `s3-строка-исхода-над-шаром…` в полном прогоне.
        steeredItems = [];
        steeredEchoRecords = [];
        steerEchoSeq = 60;
        // W5-флаг живёт В СЦЕНАРИИ (`scenario.w5Running`), отдельной переменной его нет; здесь
        // стояло `w5Running = true` — в strict-модуле это ReferenceError ПОСЛЕ применения патча,
        // и стенд отвечал 400 при живом патче (находка L1 F3).
        scenario.w5Running = true;
        // DEF-328 (t12): медленная дверь архива — только по заказу проверки, не липнет к следующей.
        scenario.archiveDelay = Number(patch.archiveDelay) > 0 ? Number(patch.archiveDelay) : 0;
        // W14: строка живой сессии — снова «работает»: иначе `turn-end` прошлого теста оставил бы
        // шапку следующего в «Закончила» (тот же класс дефекта, что `olderPage` в W12).
        scenario.liveRunning = patch.liveRunning !== false;
        // t21: «ход идёт без turn-end» (steady) — тоже НЕ липнет к следующему сценарию. Поле жило в
        // общем `scenario`, и первый же тест, поставивший `steady: true` (w12, вклинивание), оставлял
        // его после себя: `w4-live.spec.ts` следом ждал «turn-end — Закончила» и не дожидался.
        scenario.steady = patch.steady === true;
        listLiveOpens = 0;
        listLiveCloses = 0;
        renameCalls = 0;
        wrenameCalls = 0;
        lastRename = null;
        lastWrename = null;
        archiveCalls = 0;
        unarchiveCalls = 0;
        lastArchive = null;
        lastUnarchive = null;
        archivedMock = new Set();
        json(res, 200, { ok: true });
      } catch {
        json(res, 400, { ok: false, message: "bad scenario" });
      }
    });
    return;
  }

  if (url.pathname === "/sw.js") {
    const file = join(WEB, "sw.js");
    if (!existsSync(file)) {
      json(res, 404, { ok: false, message: "not found" });
      return;
    }
    res.writeHead(200, {
      "Content-Type": "text/javascript; charset=utf-8",
      "Cache-Control": "no-cache",
      "Service-Worker-Allowed": "/",
    });
    createReadStream(file).pipe(res);
    return;
  }

  if (url.pathname === "/") {
    designMode = url.searchParams.get("design") === "1";
    html(res, page(lang));
    return;
  }

  if (url.pathname.startsWith("/assets/")) {
    const name = url.pathname.slice("/assets/".length);
    if (name.includes("..") || name.includes("\\") || name.includes("\0")) {
      json(res, 404, { ok: false, message: "not found" });
      return;
    }
    const file = join(WEB, "assets", name);
    if (!existsSync(file)) {
      json(res, 404, { ok: false, message: "not found" });
      return;
    }
    // DEF-283: заголовки — ЗЕРКАЛО продукта (`PhoneWeb.CacheControlForAsset`): манифест не кэшируется
    // вовсе (иначе WebAPK минтится из годовой копии), html-документы спрашивают сервер, хэш-ассеты — immutable.
    const ext = extname(name);
    const cache =
      ext === ".webmanifest"
        ? "no-store"
        : ext === ".html"
          ? "no-cache"
          : "public, max-age=31536000, immutable";
    res.writeHead(200, {
      "Content-Type": MIME[ext] ?? "application/octet-stream",
      "Cache-Control": cache,
    });
    createReadStream(file).pipe(res);
    return;
  }

  if (url.pathname === "/api/phone/sessions") {
    const { status, body } = listBody(lang);
    // ВОЛНА 8 (6.1): архивный набор стенда — как у калитки: список отдаётся УЖЕ БЕЗ архивных.
    const items = Array.isArray(body.items) ? body.items : [];
    const shown = items.filter((item) => !archivedMock.has(item.sessionId));
    const gone = items.length - shown.length;
    const filtered =
      gone === 0
        ? body
        : { ...body, items: shown, total: Math.max(0, (body.total ?? items.length) - gone) };
    json(res, status, applySpaces(filtered));
    return;
  }

  if (url.pathname === "/api/phone/question") {
    json(res, 200, questionBody(words));
    return;
  }

  if (url.pathname === "/__mock/last-answer" && req.method === "GET") {
    json(res, 200, { ok: true, body: lastAnswer });
    return;
  }

  // Хвост S4a: «новые сообщения, пока человек был не внизу» — проверка не ждёт таймера стенда,
  // а САМА решает, когда пришли новые: телу `{ count }`, по умолчанию — два.
  if (url.pathname === "/__mock/push" && req.method === "POST") {
    readBody(req, (raw) => {
      let count = 2;
      try {
        const body = JSON.parse(raw);
        if (Number.isFinite(Number(body.count))) count = Math.max(1, Number(body.count));
      } catch {
        // пустое тело — шлём два, как договорено в проверке
      }
      if (longStream === null) {
        json(res, 409, { ok: false, message: "нет живого потока session-long" });
        return;
      }
      for (let i = 0; i < count; i += 1) {
        longStream.send("event", {
          record: { type: "assistant", seq: pushSeq, time: T, text: `Новое сообщение ${pushSeq}.` },
        });
        pushSeq += 1;
      }
      json(res, 200, { ok: true, last: pushSeq - 1 });
    });
    return;
  }

  // W5: дверь-подсказка `GET /api/phone/list/live` — SSE, только кадры `stale` (как G1).
  if (url.pathname === "/api/phone/list/live") {
    const stream = sse(res, lang);
    listLiveStreams.add(stream);
    listLiveOpens += 1;
    res.on("close", () => {
      listLiveStreams.delete(stream);
      listLiveCloses += 1;
    });
    // Сценарий `listLive: "error"`: первый заход рвётся кадром `error` — клиент обязан тихо
    // переподключиться (второй заход уже нормальный), а человеку не сказать ни слова.
    if (scenario.listLive === "error" && listLiveOpens === 1) {
      setTimeout(() => {
        stream.send("error", { code: "lost" });
        res.end();
      }, 150);
    }
    return;
  }

  // W5: подсказка «список мог измениться» — тест сам решает, когда её послать.
  if (url.pathname === "/__mock/list-hint" && req.method === "POST") {
    readBody(req, (raw) => {
      let count = 1;
      try {
        const body = JSON.parse(raw);
        if (Number.isFinite(Number(body.count))) count = Math.max(1, Number(body.count));
      } catch {
        // пустое тело — один кадр
      }
      let sent = 0;
      for (let i = 0; i < count; i += 1)
        for (const stream of listLiveStreams) {
          stream.send("stale", {});
          sent += 1;
        }
      json(res, 200, { ok: true, sent, streams: listLiveStreams.size });
    });
    return;
  }

  // W5: переключить строку списка «Работает ↔ Закончила» (без подсказки — её шлёт list-hint).
  if (url.pathname === "/__mock/w5" && req.method === "POST") {
    readBody(req, (raw) => {
      try {
        const body = JSON.parse(raw);
        if (typeof body.running === "boolean") scenario.w5Running = body.running;
      } catch {
        // пустое тело — ничего не меняем
      }
      json(res, 200, { ok: true, running: scenario.w5Running !== false });
    });
    return;
  }

  if (url.pathname === "/api/session/page") {
    pageCalls += 1;
    // R4: отказ догруза «раньше» — сценарий older: "fail".
    if (scenario.older === "fail") {
      json(res, 503, { ok: false, message: "связь с кабинетом управления не отвечает" });
      return;
    }
    // D1 §4.2: страницы старше снимка session-many — по 2 записи, hasMore у первой.
    if (scenario.older === "pages") {
      olderPage += 1;
      const page = olderPage;
      if (page <= 2) {
        const base = page === 1 ? 30 : 20;
        json(res, 200, {
          ok: true,
          hasMore: page < 2,
          records: [
            {
              type: "user",
              seq: base + 1,
              time: T - base,
              text: `Старое сообщение человека, страница ${page}.`,
            },
            {
              type: "assistant",
              seq: base + 2,
              time: T - base,
              text: `Старое сообщение агента, страница ${page}.`,
            },
          ],
        });
        return;
      }
    }
    json(res, 200, { ok: true, records: OLDER, hasMore: false });
    return;
  }

  // Сторож сертификата мастера установки (DEF-255): лёгкий HTTPS-проба-эндпоинт, как у калитки.
  if (url.pathname === "/setup/ping") {
    res.writeHead(204, { "Cache-Control": "no-store" });
    res.end();
    return;
  }

  if (url.pathname === "/pair" && req.method === "POST") {
    if (scenario.pair === "bad") {
      json(res, 403, { ok: false, message: "Код не подошёл — панель показывает новый." });
      return;
    }
    json(res, 200, { ok: true, message: "" });
    return;
  }

  if (url.pathname === "/answer" && req.method === "POST") {
    readBody(req, (raw) => {
      // Считаем ЛЮБОЙ заход в дверь ответа — и удачный, и отказный: «Далее» не должна давать ни одного.
      answerCalls += 1;
      if (scenario.answer === "stale") {
        json(res, 403, { ok: false, message: words.PhoneGateStaleQuestion });
        return;
      }
      if (scenario.answer === "not-taken") {
        json(res, 502, { ok: false, message: words.PhoneGateAnswerNotTaken });
        return;
      }
      try {
        lastAnswer = JSON.parse(raw);
      } catch {
        lastAnswer = { raw };
      }
      scenario.question = "answered";
      json(res, 200, { ok: true, message: words.PhonePageAnswered });
    });
    return;
  }

  if (url.pathname === "/cancel" && req.method === "POST") {
    readBody(req, () => {
      if (scenario.cancel === "fail") {
        json(res, 502, {
          ok: false,
          message: String(words.PhonePageCancelFailedFormat).replace("{0}", "движок молчит"),
        });
        return;
      }
      scenario.question = "cancelled";
      json(res, 200, { ok: true, message: words.PhonePageCancelled });
    });
    return;
  }

  if (url.pathname === "/ask") {
    html(
      res,
      `<!doctype html><html lang="${lang}"><body><h1>${escapeHtml(words.PhonePageQuestionTitle)}</h1></body></html>`,
    );
    return;
  }

  if (url.pathname === "/api/phone/live") {
    const id = url.searchParams.get("session") ?? "";
    const stream = sse(res, lang);
    // t11: поток сессии запоминается — в него придёт ЭХО вклинивания (запись `user` в текущем ходе.)
    liveStreams.add(stream);
    res.on("close", () => liveStreams.delete(stream));
    // Хвост S4a: ДЛИННАЯ лента для органа «к последнему» — страница выше окна, догруза НЕТ
    // (иначе прокрутка вверх сама подгружала бы старые и мешала бы мерить порог появления).
    if (id === "session-long" || id === "session-long-scroll") {
      // DEF-276: восемь РАЗНЫХ завершённых ходов — свёрнутые блоки ниже прежних сырых строк,
      // поэтому запас под прокрутку набирается числом ходов (проверки пары требуют «не у низа»).
      // Волна 8 (7.4): `session-long-scroll` — та же лента, но длиннее двух экранов на всех
      // ширинах (проверка «к началу — только >2 экранов» и старые пары/FAB). `session-long`
      // остаётся коротким (8 ходов), чтобы не менять числа чужих проверок.
      const pages = id === "session-long-scroll" ? 32 : 8;
      const records = Array.from({ length: pages }).flatMap((_, page) => [
        ...FEED.map((record) => ({
          ...record,
          seq: record.seq + page * 10,
          time: T + page * 10,
          ...(record.type === "turn" ? { turn: page + 1 } : {}),
        })),
        {
          type: "turn-end",
          seq: 100 + page,
          time: T + page * 10 + 9,
          turn: page + 1,
          ok: true,
          reason: "completed",
        },
      ]);
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Длинная лента" },
        cursor: 40,
        hasMore: false,
        records,
        assistantDraft: null,
      });
      // В этот поток льёт `POST /__mock/push` — «новые, пока человек листал выше».
      longStream = stream;
      // Волна 8: у длинной ленты seq записей выше 200 — новым сообщениям нужен больший
      // номер, иначе они окажутся «старее» и счёт новых/рост ленты их не увидят.
      if (id === "session-long-scroll") pushSeq = 1000;
      res.on("close", () => {
        if (longStream === stream) longStream = null;
      });
      return;
    }
    // Хвост S4a: поток ОТКРЫТ и МОЛЧИТ — экран остаётся в «подключаюсь» (F-07, одна строка).
    // Волна 8 (7.4): ДЛИННАЯ лента с ЖИВЫМ ходом внизу — «к началу» показывается только
    // после >2 экранов прокрутки, а таймер живого хода должен быть не под FAB на такой ленте.
    if (id === "session-live-long") {
      const pages = 10;
      const records = Array.from({ length: pages }).flatMap((_, page) => [
        ...FEED.map((record) => ({
          ...record,
          seq: record.seq + page * 10,
          time: T + page * 10,
          ...(record.type === "turn" ? { turn: page + 1 } : {}),
        })),
        {
          type: "turn-end",
          seq: 100 + page,
          time: T + page * 10 + 9,
          turn: page + 1,
          ok: true,
          reason: "completed",
        },
      ]);
      records.push(
        { type: "turn", seq: 200, time: T + 100, turn: pages + 1 },
        { type: "user", seq: 201, time: T + 101, text: "Запускай." },
        { type: "assistant", seq: 202, time: T + 102, text: "Сейчас проверю." },
        { type: "tool-call", seq: 203, time: T + 103, name: "pwsh", callId: "c1" },
      );
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Длинная лента в работе" },
        cursor: 210,
        hasMore: false,
        records,
        assistantDraft: null,
      });
      return;
    }
    if (id === "session-silent") return;
    // S3c: разметка реплики агента и её границы — своя сессия, чтобы не мешать остальным проверкам.
    if (id === "session-markdown") {
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Разметка ленты" },
        cursor: 6,
        hasMore: false,
        records: [
          // Своя реплика — СЫРОЙ текст (сценарий 10): таблица GFM у человека НЕ рендерится, «|» видны
          // как есть (разметка — только у агента, правило S3c).
          {
            type: "user",
            seq: 1,
            time: T,
            text: "**что это** — мои слова, не разметка\n\n| своя | таблица |\n| --- | --- |\n| a | b |",
          },
          { type: "assistant", seq: 2, time: T, text: MD_RICH },
          { type: "assistant", seq: 3, time: T, text: MD_TABLES },
        ],
        // Черновик — СЫРОЙ текст (D1 §2): разметка появляется, когда реплика стала записью.
        assistantDraft: {
          attemptId: "attempt-md",
          turn: 1,
          step: 0,
          startedAfterSeq: 2,
          text: "**черновик** ещё пишется",
        },
      });
      return;
    }
    if (id === "session-error") {
      stream.send("error", { code: "no-session", message: words.PhoneWebSessionMissing });
      res.end();
      return;
    }
    if (id === "session-toomany") {
      stream.send("error", { code: "too-many", message: words.PhoneWebTooManyScreens });
      res.end();
      return;
    }
    if (id === "session-empty") {
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Пустая сессия" },
        cursor: 0,
        hasMore: false,
        records: [],
        assistantDraft: null,
      });
      return;
    }
    if (id === "session-idle") {
      // Ход кончился: стоп не нужен, полоса в базовом виде (для бюджета высоты).
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Спокойная сессия" },
        cursor: 8,
        hasMore: false,
        records: [
          ...FEED,
          { type: "turn-end", seq: 7, time: T, turn: 1, ok: true, reason: "completed" },
        ],
        assistantDraft: null,
      });
      return;
    }
    if (id === "session-created-1") {
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Созданная сессия" },
        cursor: 0,
        hasMore: false,
        records: [],
        assistantDraft: null,
      });
      return;
    }

    // W7 (трек C): приход СООБЩЕНИЯ вне хода — новая самостоятельная строка (assistant), а не
    // текст внутри живого хода. Служит named-проверке fade+slide; чужие сценарии не тронуты.
    if (id === "session-w7-arrive") {
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Приход сообщения" },
        cursor: 1,
        hasMore: false,
        records: [{ type: "user", seq: 1, time: T, text: "Старое сообщение." }],
        assistantDraft: null,
      });
      stream.later(300, () => {
        stream.send("event", {
          record: { type: "assistant", seq: 2, time: T + 1000, text: "Новое сообщение пришло." },
        });
      });
      return;
    }

    if (id === "session-empty-assistant") {
      // DEF-093: старая/чужая калитка присылает ПУСТОЙ ответ агента — пузыря быть не должно,
      // а непустой рядом виден. Отдельная сессия: состояние не протекает в другие проверки.
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Пустые ответы агента" },
        cursor: 6,
        hasMore: false,
        records: FEED,
        assistantDraft: null,
      });
      stream.later(300, () => {
        stream.send("event", { record: { type: "assistant", seq: 7, time: T, text: "" } });
        stream.send("event", { record: { type: "assistant", seq: 9, time: T, text: "   " } });
        stream.send("event", {
          record: { type: "assistant", seq: 10, time: T, text: "Непустой ответ агента." },
        });
        stream.send("event", {
          record: { type: "turn-end", seq: 11, time: T, turn: 2, ok: true, reason: "completed" },
        });
      });
      return;
    }
    // D1 §4.2: страница КОРОЧЕ ОКНА — прокрутки нет, старые добираются САМИ, кадр за кадром.
    if (id === "session-short") {
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Короткая сессия" },
        cursor: 41,
        hasMore: true,
        records: [{ type: "assistant", seq: 41, time: T, text: "Короткая лента: одна запись." }],
        assistantDraft: null,
      });
      return;
    }
    if (id === "session-feed276") {
      // DEF-276: ход по модели DSH — 38 с, два вызова pwsh, готовый отчёт последним текстом.
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Лента по ходам" },
        cursor: 9,
        hasMore: false,
        records: [
          { type: "turn", seq: 1, time: T, turn: 1 },
          { type: "user", seq: 2, time: T + 1000, text: "Проверь сборку." },
          { type: "assistant", seq: 3, time: T + 2000, text: "Промежуточный текст хода." },
          // DEF-279: размышление шага — отдельная запись того же потока (калитка шлёт её видом
          // `reasoning`); на экране — свёрнутый блок «Размышления».
          { type: "reasoning", seq: 3, time: T + 2500, text: "Сверяю дубли меню и настроек…" },
          { type: "tool-call", seq: 4, time: T + 3000, name: "pwsh", callId: "c1" },
          { type: "tool-call", seq: 5, time: T + 4000, name: "pwsh", callId: "c2" },
          { type: "tool-result", seq: 6, time: T + 5000, callId: "c1", failed: false },
          { type: "tool-result", seq: 7, time: T + 6000, callId: "c2", failed: false },
          { type: "assistant", seq: 8, time: T + 37000, text: "Готовый отчёт: всё зелёное." },
          { type: "turn-end", seq: 9, time: T + 38000, turn: 1, ok: true, reason: "completed" },
        ],
        assistantDraft: null,
      });
      return;
    }
    // DEF-286: ход УЖЕ ИДЁТ, когда человек входит: снимок — только реплика человека, а КРУПНЫЙ
    // кусок живого текста приезжает кадром `assistant` после него (строка длиннее допуска 24 px).
    // На этом старый экран терял низ: пин срабатывал на снимке, а рост потока уже не держал.
    if (id === "session-streaming") {
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Поток в работе" },
        cursor: 2,
        hasMore: false,
        records: [
          { type: "turn", seq: 1, time: T, turn: 1 },
          { type: "user", seq: 2, time: T + 1000, text: "Пиши длинно, я смотрю." },
        ],
        assistantDraft: null,
      });
      const long = Array.from(
        { length: 18 },
        (_, index) =>
          `Строка живого потока ${index + 1}: агент пишет отчёт по шагам и сверяет числа.`,
      ).join("\n\n");
      stream.later(250, () => {
        stream.send("assistant", { phase: "start", attemptId: "attempt-stream", index: 0 });
        stream.send("assistant", {
          phase: "text",
          attemptId: "attempt-stream",
          index: 0,
          text: long,
        });
      });
      stream.later(900, () => {
        stream.send("assistant", {
          phase: "text",
          attemptId: "attempt-stream",
          index: 1,
          text: " Хвост потока.",
        });
      });
      return;
    }

    // DEF-291: ход идёт, черновика ещё нет, число ходов известно из строки списка (12) — ровно
    // строка владельца «Работает · Готовит следующий шаг · Ходов: 12» (проверка переноса меты).
    if (id === "session-meta") {
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Мета шапки" },
        cursor: 3,
        hasMore: false,
        records: [
          { type: "turn", seq: 1, time: T, turn: 1 },
          { type: "user", seq: 2, time: T + 1000, text: "Проверь мету шапки." },
          { type: "assistant", seq: 3, time: T + 2000, text: "Смотрю." },
        ],
        assistantDraft: null,
      });
      return;
    }

    if (id === "session-feed276-live") {
      // DEF-276: ход идёт (без `turn-end`) — шапка «работает · 0:..», механика видна.
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Лента в работе" },
        cursor: 4,
        hasMore: false,
        records: [
          { type: "turn", seq: 1, time: T, turn: 1 },
          { type: "user", seq: 2, time: T + 1000, text: "Запускай." },
          { type: "assistant", seq: 3, time: T + 2000, text: "Сейчас проверю." },
          {
            type: "reasoning",
            seq: 4,
            time: T + 2500,
            text: "Проверяю, что блок останется свёрнутым в работе.",
          },
          { type: "tool-call", seq: 4, time: T + 3000, name: "pwsh", callId: "c1" },
        ],
        assistantDraft: null,
      });
      return;
    }
    if (id.startsWith("session-many")) {
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Длинная сессия" },
        cursor: 40,
        hasMore: true,
        records: FEED.map((record) => ({ ...record, seq: record.seq + 40 })),
        assistantDraft: null,
      });
      return;
    }
    if (id === "session-retry") {
      // S4a: первый заход — ПОСТОЯННЫЙ отказ (автоповтора нет), второй — живой поток.
      // Так видно, что «Переподключиться» действительно зовёт повтор, а не просто стоит.
      liveSeq += 1;
      if (liveSeq === 1) {
        stream.send("error", { code: "too-many", message: words.PhoneWebTooManyScreens });
        res.end();
        return;
      }
      stream.send("snapshot", {
        header: { id, createdAt: T, title: "Починённая связь" },
        cursor: 0,
        hasMore: false,
        records: [],
        assistantDraft: null,
      });
      return;
    }
    if (id === "session-lost") {
      // S4a/D2 F-04: НЕ финальный обрыв (код `lost`, автоповтор есть) — на экране должна быть
      // ровно одна строка состояния, без одновременного «Подключаюсь…».
      stream.send("error", { code: "lost", message: "" });
      return;
    }
    if (id === "session-lost-many") {
      // То же, но с ДЛИННОЙ лентой: так проверяется, что «Переподключиться» живёт в липкой шапке
      // и видна человеку, который долистал до низа, а не только в конце страницы.
      // Снимок отдаётся ОДИН раз: на повторных заходах только обрыв, иначе статус мигал бы
      // «живой ↔ обрыв» и кнопка исчезала бы из проверки.
      lostSeq += 1;
      if (lostSeq === 1) {
        const many = Array.from({ length: 4 }).flatMap((_, page) =>
          FEED.map((record) => ({ ...record, seq: record.seq + page * 10 })),
        );
        stream.send("snapshot", {
          header: { id, createdAt: T, title: "Оборванная связь" },
          cursor: 46,
          hasMore: false,
          records: many,
          assistantDraft: null,
        });
        stream.later(200, () => stream.send("error", { code: "lost", message: "" }));
        return;
      }
      stream.send("error", { code: "lost", message: "" });
      return;
    }

    // Живой ход: снимок → черновик (start/text) → готовый ответ (event) → конец хода.
    stream.send("snapshot", {
      header: { id, createdAt: T, title: "Починить калитку" },
      cursor: 6,
      hasMore: false,
      // S3b-UI (t8): записи с фото добавляются ТОЛЬКО по сценарию `photoFeed` (см. photoFeedRecords).
      records: [...FEED, ...photoFeedRecords(), ...steeredEchoRecords],
      assistantDraft: null,
    });

    // S4a: очередь приезжает кадром `queue` ИЗ ЭТОГО ЖЕ потока — форма та же, что у D4.
    // Кадр при открытии + (по сценарию `queueFrame: "add"`) ещё один через `queueFrameDelay` мс
    // (по умолчанию 2400): проверка видит, что состав вырос БЕЗ нажатия и без опроса.
    // ⚠️ Кадр — производное от ТОГО ЖЕ ответа двери D4: иначе стенд соврал бы про сценарии
    // no-live/unreadable/busy/many (и проверки ловили бы не тот вид). Числа берём из ответа.
    const sendQueue = (extra) => {
      // R8b: кадр собирается из ТЕКУЩЕГО состава очереди стенда (ответ D4 на ЭТОТ миг) плюс
      // `extra`, но в саму очередь НИЧЕГО не пишется: иначе живой кадр оставлял бы пункт в стенде
      // и счёт протекал бы в следующие проверки (ловилось `s4a`: ожидали 2 пункта, получали 3).
      const answer = queueBody(lang);
      const base = answer.status === 200 && answer.body.state === "ok" ? answer.body : null;
      if (base === null) return;
      const items = extra === null ? base.items : [...base.items, extra];
      stream.send("queue", {
        ok: true,
        state: "ok",
        sessionId: id,
        total: Math.max(Number(base.total) || 0, items.length),
        shown: items.length,
        hasMore: base.hasMore === true || extra !== null,
        items,
      });
    };
    sendQueue(null);
    if (scenario.queueFrame === "add") {
      // Задержка настраивается (`queueFrameDelay`): проверке нужно успеть убрать всё до кадра.
      const when = Number(scenario.queueFrameDelay) > 0 ? Number(scenario.queueFrameDelay) : 2400;
      stream.later(when, () =>
        sendQueue({
          id: "item-live",
          text: "Пункт из живого кадра.",
          chars: 22,
          placement: "queued",
        }),
      );
    }
    // Кадры НАЧАЛА хода: без них приложение считает ход спящим (шапка «Закончила», «Отправить»
    // законно погашена — поведение t9).
    const sendTurnStart = () => {
      stream.send("assistant", { phase: "start", attemptId: "attempt-1", index: 0 });
      stream.send("assistant", {
        phase: "text",
        attemptId: "attempt-1",
        index: 0,
        text: "Сейчас проверю ",
      });
      stream.send("assistant", { phase: "text", attemptId: "attempt-1", index: 1, text: "логи." });
    };
    // t21: «ход ИДЁТ без turn-end» — для проверок, которым нужен ЖИВОЙ ход. Раньше здесь стоял
    // выход ДО кадров: ход выглядел спящим, «Отправить в текущий ход» гасла по норме t9 — и
    // тест вклинивания падал не по делу (находка F1 ворот-3). Кадры — с той же задержкой 700 мс:
    // клиент успевает подписаться на поток.
    stream.later(700, sendTurnStart);
    if (scenario.steady === true) return;
    stream.later(1800, () => {
      stream.send("event", {
        record: { type: "assistant", seq: 7, time: T, text: "Сейчас проверю логи." },
      });
      stream.send("event", {
        record: { type: "turn-end", seq: 8, time: T, turn: 2, ok: true, reason: "completed" },
      });
      // W14 (DEF-150): ход корня кончился — настоящая калитка в этот же миг перестаёт помечать
      // строку как «работает» и шлёт подсказку списка. Стенд делает то же самое: иначе шапка
      // честно держала бы «Работает» вечно (строка осталась бы снимком на момент открытия).
      scenario.liveRunning = false;
      for (const live of listLiveStreams) live.send("stale", {});
    });
    return;
  }

  // ── S3: пять дверей (формы ответов — контракт §2.3, §3.3, §4.3, §5.3, §6.3) ──────────────

  // W5: числа живого списка — «одно чтение на порог», «поток закрыт после ухода».
  if (url.pathname === "/__mock/w5" && req.method === "GET") {
    json(res, 200, {
      ok: true,
      listCalls,
      listLiveOpens,
      listLiveCloses,
      listLiveOpen: listLiveStreams.size,
    });
    return;
  }

  if (url.pathname === "/__mock/s3" && req.method === "GET") {
    json(res, 200, {
      ok: true,
      promptCalls,
      newCalls,
      stopCalls,
      lastPrompt,
      lastNew,
      lastQueueSession,
      queue: queueItems,
      listCalls,
      queueCalls,
      pageCalls,
      answerCalls,
      // S3b-UI (t8): сколько раз лента/просмотр читали вложение — дверь одна и та же.
      attachmentCalls,
      steerCalls,
      editCalls,
      renameCalls,
      wrenameCalls,
      lastRename,
      lastWrename,
      archiveCalls,
      unarchiveCalls,
      lastArchive,
      lastUnarchive,
      archived: [...archivedMock],
      lastSteer,
      lastEdit,
      fullCalls,
      previewCalls,
    });
    return;
  }

  if (url.pathname === "/__mock/s3-reset" && req.method === "POST") {
    promptCalls = 0;
    newCalls = 0;
    stopCalls = 0;
    attachmentCalls = 0;
    steerCalls = 0;
    editCalls = 0;
    steeredItems = [];
    steeredEchoRecords = [];
    steerEchoSeq = 60;
    lastSteer = null;
    lastEdit = null;
    archiveCalls = 0;
    unarchiveCalls = 0;
    lastArchive = null;
    lastUnarchive = null;
    archivedMock = new Set();
    fullCalls = 0;
    previewCalls = 0;
    lastPrompt = null;
    lastNew = null;
    answerCalls = 0;
    // W10: тело последнего `POST /answer` — тоже состояние стенда: без сброса «„Далее“ не
    // отправляла» проверялось бы против тела СОСЕДНЕГО теста.
    lastAnswer = null;
    // W12: счётчик старших страниц — тоже состояние стенда. Без сброса проверки догруза
    // зависели бы от порядка файлов: страниц всего две, и их «разбирали» предыдущие тесты.
    olderPage = 0;
    queueItems = [
      {
        id: "item-steering",
        text: "Сначала посмотри журнал сборки.",
        chars: 31,
        placement: "steering",
        createdAt: 1794655867000,
        attachments: [],
      },
      {
        id: "item-queued",
        text: "Потом почини два упавших теста.",
        chars: 32,
        placement: "queued",
        createdAt: 1794655927000,
        attachments: [],
      },
    ];
    photoItems = PHOTO_BASE.map((item) => ({ ...item }));
    json(res, 200, { ok: true });
    return;
  }

  // ── S6: ДВЕ ДВЕРИ ПЕРЕИМЕНОВАНИЯ (t3 ADR-1: адреса свои, имён движка телефон не знает) ──────────
  //
  // Стенд повторяет контракт калитки: тело — ровно {request:{...}}, успех — 200 {ok,title,cut,message},
  // занятое имя — 409 словами, пустое — 400 словами, «движок молчит» — 502 (и тогда экран говорит
  // свою фразу). Ничего своего стенд не выдумывает.
  // ── ВОЛНА 8 (6.1): ДВЕ ДВЕРИ АРХИВА — свои адреса, как у калитки (имён движка телефон не знает) ──
  // Тело — `{sessionId}` (калитка принимает и обёртку request); успех — 200 {ok:true};
  // работающая — 409 словами; исчезнувшая — 404; «движок молчит» — 502 (экран говорит свою фразу).
  if (url.pathname === "/api/phone/session/archive" && req.method === "POST") {
    readBody(req, (raw) => {
      archiveCalls += 1;
      try {
        lastArchive = JSON.parse(raw);
      } catch {
        lastArchive = { raw };
      }
      const sessionId = typeof lastArchive?.sessionId === "string" ? lastArchive.sessionId : "";
      // DEF-328 (t12): `archiveDelay` — медленная дверь; и успех, и ошибки уходят по этим часам.
      const wait = Number(scenario.archiveDelay) > 0 ? Number(scenario.archiveDelay) : 0;
      const answer = (status, body) => {
        if (wait > 0) setTimeout(() => json(res, status, body), wait);
        else json(res, status, body);
      };
      if (scenario.archive === "active") {
        answer(409, { ok: false, message: words.PhoneArchiveActive });
        return;
      }
      if (scenario.archive === "gone") {
        answer(404, { ok: false, message: words.PhoneArchiveSessionGone });
        return;
      }
      if (scenario.archive === "fail") {
        answer(502, { ok: false, message: "" });
        return;
      }
      if (sessionId === "") {
        answer(400, { ok: false, message: words.PhoneTaskBadSession });
        return;
      }
      archivedMock.add(sessionId);
      answer(200, { ok: true });
    });
    return;
  }

  if (url.pathname === "/api/phone/session/unarchive" && req.method === "POST") {
    readBody(req, (raw) => {
      unarchiveCalls += 1;
      try {
        lastUnarchive = JSON.parse(raw);
      } catch {
        lastUnarchive = { raw };
      }
      const sessionId = typeof lastUnarchive?.sessionId === "string" ? lastUnarchive.sessionId : "";
      if (scenario.unarchive === "fail") {
        json(res, 502, { ok: false, message: "" });
        return;
      }
      if (sessionId === "") {
        json(res, 400, { ok: false, message: words.PhoneTaskBadSession });
        return;
      }
      archivedMock.delete(sessionId);
      json(res, 200, { ok: true });
    });
    return;
  }

  if (url.pathname === "/api/phone/session/rename" && req.method === "POST") {
    readBody(req, (raw) => {
      renameCalls += 1;
      try {
        lastRename = JSON.parse(raw);
      } catch {
        lastRename = { raw };
      }
      const title = typeof lastRename?.request?.title === "string" ? lastRename.request.title : "";
      if (scenario.rename === "conflict") {
        json(res, 409, { ok: false, message: words.PhoneRenameTaken });
        return;
      }
      if (scenario.rename === "bad") {
        json(res, 400, { ok: false, message: words.PhoneRenameEmpty });
        return;
      }
      if (scenario.rename === "subagent") {
        json(res, 403, { ok: false, message: words.PhoneRenameSubagent });
        return;
      }
      if (scenario.rename === "fail") {
        // Калитка не смогла собрать фразу (обрыв): экран обязан сказать своё, а не молчать.
        json(res, 502, { ok: false, message: "" });
        return;
      }
      if (scenario.rename === "cut") {
        // Движок режет по байтам: имя сохранилось короче — телефон обязан это сказать (cut).
        json(res, 200, { ok: true, title: title.slice(0, 4), cut: true, message: "" });
        return;
      }
      json(res, 200, { ok: true, title, cut: false, message: "" });
    });
    return;
  }

  if (url.pathname === "/api/phone/workspace/rename" && req.method === "POST") {
    readBody(req, (raw) => {
      wrenameCalls += 1;
      try {
        lastWrename = JSON.parse(raw);
      } catch {
        lastWrename = { raw };
      }
      const title =
        typeof lastWrename?.request?.title === "string" ? lastWrename.request.title : "";
      const workspaceId =
        typeof lastWrename?.request?.workspaceId === "string"
          ? lastWrename.request.workspaceId
          : "";
      if (scenario.wrename === "conflict") {
        json(res, 409, { ok: false, message: words.PhoneRenameTaken });
        return;
      }
      if (scenario.wrename === "bad") {
        json(res, 400, { ok: false, message: words.PhoneRenameEmpty });
        return;
      }
      if (scenario.wrename === "fail") {
        json(res, 502, { ok: false, message: "" });
        return;
      }
      json(res, 200, { ok: true, workspaceId, title, cut: false, message: "" });
    });
    return;
  }

  if (url.pathname === "/api/phone/prompt" && req.method === "POST") {
    readBody(req, (raw) => {
      promptCalls += 1;
      try {
        lastPrompt = JSON.parse(raw);
      } catch {
        lastPrompt = { raw };
      }
      const reply = () => {
        // S3b-UI: СЕРИЯ ФОТО — массив `images` 1…5 (t6). Шесть — отказ СЛОВАМИ, как у живой
        // калитки: стенд повторяет контракт, а не выдумывает свой предел.
        if (Array.isArray(lastPrompt?.images) && lastPrompt.images.length > 5) {
          json(res, 400, {
            ok: false,
            message: String(words.PhoneTaskImageManyFormat ?? "").replace("{0}", "5"),
          });
          return;
        }
        if (scenario.task === "busy") {
          json(res, 403, { ok: false, message: words.PhoneTaskBusy });
          return;
        }
        // S3b: отказ ПРО САМУ ПОСЫЛКУ (400) — повтор теми же байтами тупик: кнопка обязана
        // остаться «Отправить задачу», а фото и текст — на месте (`t2` §6.3).
        if (scenario.task === "image-big") {
          json(res, 400, {
            ok: false,
            message: String(words.PhoneTaskImageTooBigFormat).replace("{0}", "20,0 МБ"),
          });
          return;
        }
        if (scenario.task === "not-taken") {
          json(res, 502, {
            ok: false,
            message: String(words.PhoneTaskNotTakenFormat).replace(
              "{0}",
              words.PhoneTaskReasonNoConnection,
            ),
          });
          return;
        }
        const text = typeof lastPrompt?.text === "string" ? lastPrompt.text : "";
        queueItems = [
          ...queueItems,
          { id: `item-accepted-${promptCalls}`, text, chars: text.length, placement: "steering" },
        ];
        json(res, 200, {
          ok: true,
          accepted: true,
          sessionId: lastPrompt?.sessionId ?? "session-live",
          requestId: lastPrompt?.requestId ?? "",
          // S3b: режим возвращается ЭХОМ выбора (контракт §2.4) — стенд своего не выдумывает.
          mode: lastPrompt?.mode ?? "queue",
          message: words.PhoneTaskAccepted,
        });
      };
      // `slow` — дверь думает 1,2 с: проверка двойного нажатия видит, что второй POST не ушёл.
      if (scenario.task === "slow") setTimeout(reply, 1_200);
      else reply();
    });
    return;
  }

  if (url.pathname === "/api/phone/new" && req.method === "POST") {
    readBody(req, (raw) => {
      newCalls += 1;
      try {
        lastNew = JSON.parse(raw);
      } catch {
        lastNew = { raw };
      }
      // S6: без пространства дверь ОТКАЗЫВАЕТ до движка (t3 ADR-5 п. 1) — и это словами.
      const wanted = typeof lastNew?.workspaceId === "string" ? lastNew.workspaceId : "";
      if (wanted === "") {
        json(res, 400, { ok: false, message: words.PhoneTaskWorkspaceRequired });
        return;
      }
      if (scenario.newtask === "workspace-gone") {
        json(res, 409, { ok: false, message: words.PhoneTaskWorkspaceGone });
        return;
      }
      if (scenario.newtask === "fail") {
        json(res, 502, {
          ok: false,
          message: String(words.PhoneTaskNewFailedFormat).replace(
            "{0}",
            words.PhoneTaskReasonNoConnection,
          ),
        });
        return;
      }
      json(res, 200, {
        ok: true,
        accepted: true,
        sessionId: "session-created-1",
        requestId: lastNew?.requestId ?? "",
        repeated: false,
        message: words.PhoneTaskNewAccepted,
      });
    });
    return;
  }

  if (url.pathname === "/api/phone/stop" && req.method === "POST") {
    readBody(req, () => {
      stopCalls += 1;
      if (scenario.stop === "fail") {
        json(res, 502, {
          ok: false,
          message: String(words.PhoneStopFailedFormat).replace(
            "{0}",
            words.PhoneTaskReasonNoConnection,
          ),
        });
        return;
      }
      if (scenario.stop === "idle") {
        json(res, 200, { ok: true, stopped: false, state: "idle", message: words.PhoneStopIdle });
        return;
      }
      json(res, 200, { ok: true, stopped: true, state: "stopped", message: words.PhoneStopDone });
    });
    return;
  }

  if (url.pathname === "/api/phone/queue" && req.method === "GET") {
    if (scenario.queue === "slow") {
      // Чтение «идёт» 900 мс: проверка видит, что экран не теряет состав в это время.
      setTimeout(() => {
        queueCalls += 1;
        const answer = queueBody(lang);
        json(res, answer.status, answer.body);
      }, 900);
      return;
    }
    queueCalls += 1;
    lastQueueSession = url.searchParams.get("session") ?? "";
    const { status, body } = queueBody(lang);
    json(res, status, body);
    return;
  }

  // ── S3b-UI (t9, t4): ДЕЙСТВИЯ ПУНКТА — steer и edit (двери t6/t4) ────────────────────────
  //
  // Стенд повторяет КОНТРАКТ КАЛИТКИ, а не выдумывает: `steer` уносит пункт из очереди (2→1) и
  // отвечает `steered`; занятый ход — `409` теми же словами, что у калитки (`PhoneTaskNotTakenFormat`).
  // `edit` текстового пункта меняет ТОЛЬКО текст и не трогает `createdAt`. ФОТО-пункт — вариант B
  // (t3): тот же текст и ТЕ ЖЕ фото уходят НОВЫМ пунктом (своё время — `createdAt`), старый убирается
  // только после успеха; отказ — `502` словами t2, старый на месте. Новых кадров стенд не читает: id
  // фото переносятся как есть — так вид листа и очереди не подменяется.
  if (url.pathname === "/api/phone/queue/steer" && req.method === "POST") {
    readBody(req, (raw) => {
      let parsed = null;
      try {
        parsed = JSON.parse(raw);
      } catch {
        parsed = null;
      }
      steerCalls += 1;
      lastSteer = parsed;
      const itemId = typeof parsed?.itemId === "string" ? parsed.itemId : "";
      if (scenario.steer === "unavailable") {
        json(res, 409, {
          ok: false,
          message: String(words.PhoneTaskNotTakenFormat).replace(
            "{0}",
            words.PhoneTaskReasonNoConnection,
          ),
        });
        return;
      }
      const item = queueItems.find((each) => each.id === itemId);
      if (item === undefined) {
        json(res, 200, { ok: true, state: "gone", message: words.PhoneQueueAlreadyGone });
        return;
      }
      queueItems = queueItems.filter((each) => each.id !== itemId);
      // ДВИЖОК: пункт ушёл из `next-turn` в ТЕКУЩИЙ ход (`next-step`). Стенд повторяет это и в списке
      // сессий (см. `listBody`): бейдж телефона — только то, что ещё ждёт хода.
      steeredItems = [
        ...steeredItems,
        { text: item.text, photos: (item.attachments ?? []).map((photo) => photo.id) },
      ];
      // ЭХО ЖУРНАЛА (сценарий `steerEcho: "on"`): движок записывает вклинившееся сообщение в текущем
      // ходу — запись приходит кадром `event` С ЗАДЕРЖКОЙ, чтобы проверка успела увидеть локальную
      // строку ДО записи и убедиться, что после записи она осталась ОДНА.
      if (scenario.steerEcho === "on") {
        const echo = {
          type: "user",
          seq: steerEchoSeq,
          time: T,
          text: item.text,
          attachments: (item.attachments ?? []).map((photo) => photo.id),
        };
        steerEchoSeq += 1;
        const delay = Number(scenario.steerEchoDelay) > 0 ? Number(scenario.steerEchoDelay) : 1200;
        steeredEchoRecords = [...steeredEchoRecords, echo];
        for (const stream of liveStreams) {
          stream.later(delay, () => stream.send("event", { record: echo }));
        }
      }
      json(res, 200, { ok: true, state: "steered", message: words.PhoneTaskAccepted });
    });
    return;
  }

  if (url.pathname === "/api/phone/queue/edit" && req.method === "POST") {
    readBody(req, (raw) => {
      let parsed = null;
      try {
        parsed = JSON.parse(raw);
      } catch {
        parsed = null;
      }
      editCalls += 1;
      lastEdit = parsed;
      const itemId = typeof parsed?.itemId === "string" ? parsed.itemId : "";
      const text = typeof parsed?.text === "string" ? parsed.text : "";
      // ФОТО-СЦЕНАРИЙ живёт своим составом: правка B меняет именно его (в `queueItems` его нет).
      const list = scenario.queue === "photo" ? photoItems : queueItems;
      const put = (next) => {
        if (list === photoItems) photoItems = next;
        else queueItems = next;
      };
      const item = list.find((each) => each.id === itemId);
      if (item === undefined) {
        json(res, 200, { ok: true, state: "gone", message: words.PhoneQueueAlreadyGone });
        return;
      }
      // ФОТО-ПУНКТ ПЕРЕСОЗДАЁТСЯ (вариант B, t3/t4), а не отказывает: лист правки больше НЕ получает
      // 409 по фото. Порядок как у калитки: новый пункт (тот же текст, те же кадры) — потом уборка
      // старого. Отказ (502) и частичный исход (`two-items`) — сценариями стенда.
      if (Array.isArray(item.attachments) && item.attachments.length > 0) {
        if (scenario.edit === "photo-fail" || scenario.edit === "photo-unreadable") {
          const message =
            scenario.edit === "photo-fail"
              ? String(words.PhoneQueueEditPhotoFailedFormat).replace(
                  "{0}",
                  words.PhoneTaskReasonNoConnection,
                )
              : words.PhoneQueueEditPhotoUnreadable;
          json(res, 502, { ok: false, message });
          return;
        }
        // НОВЫЙ ПУНКТ: своё время (эпоха мс) — по нему экран покажет другое время; место то же.
        const fresh = {
          ...item,
          id: `${item.id}-new-${editCalls}`,
          text,
          chars: text.length,
          createdAt: Date.now(),
        };
        if (scenario.edit === "photo-two-items") {
          put([...list, fresh]);
          json(res, 200, {
            ok: true,
            state: "two-items",
            message: words.PhoneQueueEditPhotoTwoItems,
          });
          return;
        }
        put(list.map((each) => (each.id === itemId ? fresh : each)));
        json(res, 200, { ok: true, state: "saved", message: words.PhoneQueueEditPhotoSaved });
        return;
      }
      if (scenario.edit === "fail") {
        json(res, 502, {
          ok: false,
          message: String(words.PhoneQueueEditFailedFormat).replace(
            "{0}",
            words.PhoneTaskReasonNoConnection,
          ),
        });
        return;
      }
      queueItems = queueItems.map((each) =>
        each.id === itemId ? { ...each, text, chars: text.length } : each,
      );
      json(res, 200, { ok: true, state: "edited", message: words.PhoneQueueSaved });
    });
    return;
  }

  if (url.pathname === "/api/phone/queue/remove" && req.method === "POST") {
    readBody(req, (raw) => {
      let parsed = null;
      try {
        parsed = JSON.parse(raw);
      } catch {
        parsed = null;
      }
      const itemId = parsed?.itemId ?? "";
      if (scenario.remove === "gone") {
        queueItems = queueItems.filter((item) => item.id !== itemId);
        json(res, 200, { ok: true, state: "gone", message: words.PhoneQueueAlreadyGone });
        return;
      }
      if (scenario.remove === "fail") {
        json(res, 502, {
          ok: false,
          message: String(words.PhoneQueueRemoveFailedFormat).replace(
            "{0}",
            words.PhoneTaskReasonNoConnection,
          ),
        });
        return;
      }
      if (!queueItems.some((item) => item.id === itemId)) {
        json(res, 200, { ok: true, state: "gone", message: words.PhoneQueueAlreadyGone });
        return;
      }
      queueItems = queueItems.filter((item) => item.id !== itemId);
      json(res, 200, { ok: true, state: "removed", message: words.PhoneQueueRemoved });
    });
    return;
  }

  json(res, 404, { ok: false, message: "not found" });
});

// Занятый порт — громкий отказ: иначе Playwright подхватил бы ЧУЖОЙ стенд и проверки соврали бы
// (DEF-096, находка приёмки t21). Код возврата ≠ 0 виден и в конфиге, и в ручном запуске.
server.on("error", (error) => {
  if (error.code === "EADDRINUSE") {
    process.stderr.write(
      `стенд: порт 127.0.0.1:${PORT} уже занят чужим процессом — остановите его или задайте DSH_E2E_PORT\n`,
    );
  } else {
    process.stderr.write(`стенд не поднялся: ${String(error)}\n`);
  }
  process.exit(1);
});

server.listen(PORT, "127.0.0.1", () => {
  process.stdout.write(`mock gate on http://127.0.0.1:${PORT}\n`);
});
