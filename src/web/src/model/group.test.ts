// S6: ГРУППЫ ПРОСТРАНСТВ И СВОДКА СВЁРНУТОЙ ГРУППЫ — то, чем задача t6 отвечает за вид.
//
// Проверки держат ровно те обещания, которые видит человек:
//   * порядок групп — ПОРЯДОК РЕЕСТРА, «Без группы» последняя и только когда ей есть что показать;
//   * строка без пространства (и с НЕИЗВЕСТНЫМ пространством) не пропадает — она в «Без группы»;
//   * сводка: вопрос сильнее работы, работа сильнее «закончили»; пустая группа сводки не имеет;
//   * сумма очереди — сумма по строкам, и в свёрнутой группе она равна видимой;
//   * числа калитки (посчитанные по ВСЕМ строкам движка, `t3` ADR-4) сильнее посчитанных здесь;
//   * «по умолчанию» при создании — правило DSH: свежая сессия, иначе свежий `since`;
//   * `grouping:"unread"` — плоский список, а не «всё без группы».

import { describe, expect, it } from "vitest";
import { makeT } from "../words";
import {
  defaultWorkspace,
  groupRows,
  groupSummary,
  parseList,
  parseSession,
  rowsCounts,
  toRow,
  type SessionList,
  type WorkspaceItem,
} from "./list";

const t = makeT({
  PhoneWebStateWaiting: "Ждёт ответа",
  PhoneWebStateRunning: "Работает",
  PhoneWebStateBlank: "Ещё не было задачи",
  PhoneWebStateDone: "Закончила",
  PhoneWebUntitled: "Без названия",
  PhoneWebInboxFormat: "В очереди: {0}",
});

function session(overrides: Record<string, unknown> = {}): Record<string, unknown> {
  return {
    sessionId: "session-1",
    workspaceId: "ws-harness",
    title: "Починить калитку",
    updatedAt: 1761770000000,
    running: false,
    blank: false,
    question: false,
    stats: { turns: 1, steps: 1 },
    inbox: { nextTurn: 0, nextStep: 0 },
    outline: [],
    ...overrides,
  };
}

function space(
  id: string,
  title: string,
  counts: Partial<WorkspaceItem> = {},
): Record<string, unknown> {
  return {
    id,
    title,
    since: 1794800000000,
    sessions: 0,
    running: 0,
    waiting: 0,
    queued: 0,
    ...counts,
  };
}

/** Список так, как его отдаёт калитка (`grouping:"ok"`), и строки — через тот же `toRow`. */
function listOf(
  items: Record<string, unknown>[],
  workspaces: Record<string, unknown>[],
  ungrouped?: unknown,
): SessionList {
  const list = parseList({
    items,
    total: items.length,
    shown: items.length,
    grouping: "ok",
    workspaces,
    ungrouped,
  });
  return list;
}

const rowsOf = (list: SessionList) => list.items.map((item) => toRow(item, t));

describe("S6: группы списка", () => {
  it("порядок групп — как в реестре, «Без группы» последняя", () => {
    const list = listOf(
      [
        session({ sessionId: "s-a", workspaceId: "ws-a" }),
        session({ sessionId: "s-b", workspaceId: "ws-b" }),
        session({ sessionId: "s-none", workspaceId: null }),
      ],
      [space("ws-b", "Панель 2.0"), space("ws-a", "Harness")],
      { sessions: 1, running: 0, waiting: 0, queued: 0 },
    );

    const groups = groupRows(list, rowsOf(list));

    expect(groups.map((group) => group.title)).toEqual(["Панель 2.0", "Harness", ""]);
    expect(groups[2]!.ungrouped).toBe(true);
    expect(groups[0]!.rows.map((row) => row.item.sessionId)).toEqual(["s-b"]);
    expect(groups[1]!.rows.map((row) => row.item.sessionId)).toEqual(["s-a"]);
  });

  it("«Без группы» не рисуется, когда таких строк нет", () => {
    const list = listOf([session({ workspaceId: "ws-a" })], [space("ws-a", "Harness")], {
      sessions: 0,
      running: 0,
      waiting: 0,
      queued: 0,
    });

    const groups = groupRows(list, rowsOf(list));

    expect(groups).toHaveLength(1);
    expect(groups[0]!.ungrouped).toBe(false);
  });

  it("пространство без видимых строк остаётся заголовком (иначе в него не переименовать)", () => {
    const list = listOf(
      [session({ workspaceId: "ws-a" })],
      [space("ws-a", "Harness"), space("ws-empty", "Аудит")],
    );

    const groups = groupRows(list, rowsOf(list));

    expect(groups.map((group) => group.title)).toEqual(["Harness", "Аудит"]);
    expect(groups[1]!.rows).toEqual([]);
    expect(groupSummary(groups[1]!.counts)).toBeNull();
  });

  it("неизвестный workspaceId не теряет строку — она в «Без группы»", () => {
    const list = listOf(
      [session({ sessionId: "s-x", workspaceId: "ws-gone" })],
      [space("ws-a", "Harness")],
    );

    const groups = groupRows(list, rowsOf(list));

    expect(groups).toHaveLength(2);
    expect(groups[1]!.ungrouped).toBe(true);
    expect(groups[1]!.rows.map((row) => row.item.sessionId)).toEqual(["s-x"]);
  });

  it('grouping:"unread" — групп нет вовсе (плоский прежний список)', () => {
    const list = parseList({ items: [session()], total: 1, shown: 1 });

    expect(list.grouping).toBe("unread");
    expect(list.workspaces).toEqual([]);
    expect(groupRows(list, rowsOf(list))).toEqual([]);
  });
});

describe("S6: сводка группы — только знаки и сумма очереди", () => {
  it("вопрос сильнее работы, работа сильнее «закончили»", () => {
    expect(groupSummary({ sessions: 5, running: 2, waiting: 1, queued: 2 })).toEqual({
      tone: "warn",
      wordKey: "PhoneWebGroupStateWaiting",
      queued: 2,
    });
    expect(groupSummary({ sessions: 5, running: 2, waiting: 0, queued: 0 })).toEqual({
      tone: "accent",
      wordKey: "PhoneWebGroupStateRunning",
      queued: 0,
    });
    expect(groupSummary({ sessions: 5, running: 0, waiting: 0, queued: 0 })).toEqual({
      tone: "good",
      wordKey: "PhoneWebGroupStateDone",
      queued: 0,
    });
  });

  it("пустая группа сводки не имеет: галочка была бы ложью", () => {
    expect(groupSummary({ sessions: 0, running: 0, waiting: 0, queued: 0 })).toBeNull();
  });

  it("сумма очереди группы равна сумме бейджей её строк", () => {
    const list = listOf(
      [
        session({ sessionId: "s-1", workspaceId: "ws-a", inbox: { nextTurn: 2, nextStep: 0 } }),
        session({ sessionId: "s-2", workspaceId: "ws-a", inbox: { nextTurn: 3, nextStep: 9 } }),
      ],
      [space("ws-a", "Harness")],
    );
    const rows = rowsOf(list);

    // `nextStep` в очереди телефона НЕ считается (правило 15.11.2026): 2 + 3, а не 2 + 12.
    expect(rowsCounts(rows).queued).toBe(5);
    expect(rowsCounts(rows).sessions).toBe(2);
  });

  it("числа калитки сильнее: они посчитаны по ВСЕМ строкам движка, а не по показанным", () => {
    const list = listOf(
      [session({ sessionId: "s-1", workspaceId: "ws-a", running: true })],
      [space("ws-a", "Harness", { sessions: 12, running: 3, waiting: 1, queued: 7 })],
    );
    const groups = groupRows(list, rowsOf(list));

    expect(groups[0]!.counted).toBe(true);
    expect(groups[0]!.counts).toEqual({ sessions: 12, running: 3, waiting: 1, queued: 7 });
    // А по ВИДИМЫМ строкам было бы 1 / 1 / 0 / 0 — та самая ложь, ради которой числа считает калитка.
    expect(rowsCounts(groups[0]!.rows)).toEqual({ sessions: 1, running: 1, waiting: 0, queued: 0 });
  });
});

describe("S6: «пространство по умолчанию» — ПЕРВОЕ В ПОРЯДКЕ РЕЕСТРА", () => {
  it("первое в ответе калитки, а не «самое свежее» (слово владельца 16.11.2026, r2 §1.5)", () => {
    const list = listOf(
      [
        session({ sessionId: "s-a", workspaceId: "ws-a", updatedAt: 1000 }),
        session({ sessionId: "s-b", workspaceId: "ws-b", updatedAt: 9000 }),
      ],
      [space("ws-a", "Harness", { since: 10 }), space("ws-b", "Панель 2.0", { since: 9999 })],
    );

    // Реестр говорит Harness первым — он и выбран, хотя сессия свежее в «Панель 2.0».
    expect(defaultWorkspace(list)?.id).toBe("ws-a");
  });

  it("порядок — тот же, что у групп на экране (одна правда о реестре)", () => {
    const list = listOf(
      [],
      [space("ws-old", "Старое", { since: 100 }), space("ws-new", "Новое", { since: 700 })],
    );
    const groups = groupRows(list, []);

    expect(defaultWorkspace(list)?.id).toBe(groups[0]!.key);
  });

  it("пространств нет — умолчания нет (и «Без группы» не выдумывается)", () => {
    expect(defaultWorkspace(parseList({ items: [], total: 0, shown: 0 }))).toBeNull();
    expect(defaultWorkspace(null)).toBeNull();
  });
});

describe("S6: разбор строки и списка", () => {
  it("workspaceId читается; без него — null (строка «Без группы»)", () => {
    expect(parseSession(session())!.workspaceId).toBe("ws-harness");
    expect(parseSession(session({ workspaceId: undefined }))!.workspaceId).toBeNull();
    expect(parseSession(session({ workspaceId: "" }))!.workspaceId).toBeNull();
  });

  it("пространство без id отбрасывается, а не становится пустым заголовком", () => {
    const list = parseList({
      items: [],
      total: 0,
      shown: 0,
      grouping: "ok",
      workspaces: [{ title: "Без id" }, space("ws-a", "Harness")],
    });

    expect(list.workspaces.map((item) => item.id)).toEqual(["ws-a"]);
  });

  it("больше 64 пространств — лишние не читаются (предел калитки)", () => {
    const many = Array.from({ length: 70 }, (_, index) =>
      space(`ws-${index}`, `Пространство ${index}`),
    );
    const list = parseList({ items: [], total: 0, shown: 0, grouping: "ok", workspaces: many });

    expect(list.workspaces).toHaveLength(64);
  });
});
