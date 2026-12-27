import { beforeEach, describe, expect, it, vi } from "vitest";
import type { SessionsPayload } from "../api";
import type { FeedRecord } from "./records";
import {
  LIST_CACHE_LIMIT,
  CACHE_LIMIT_DEFAULT,
  CACHE_LIMIT_KEY,
  RECORD_CACHE_LIMIT,
  SESSION_CACHE_LIMIT,
  cacheUsage,
  clearOfflineCache,
  loadList,
  loadSession,
  pruneByLimit,
  readCacheLimit,
  saveList,
  saveSession,
  takePruneNotice,
  writeCacheLimit,
  loadQueue,
  saveQueue,
} from "./offlineCache";
import { restoreQueueView } from "./queue";
import { enqueueOfflineTask, getOfflineQueueSnapshot } from "./offlineQueue";

function payload(count: number): SessionsPayload {
  return {
    items: Array.from({ length: count }, (_, index) => ({
      sessionId: `s${index}`,
      title: `Сессия ${index}`,
      updatedAt: index,
      workspaceId: null,
      running: false,
      question: false,
      blank: false,
      turns: 0,
      steps: 0,
      inbox: 0,
      outline: "",
    })),
    total: count,
    shown: count,
    stale: false,
    grouping: "ok",
    workspaces: [],
    ungrouped: null,
  };
}

function record(seq: number): FeedRecord {
  return { type: "assistant", seq, time: seq, text: `ответ ${seq}` };
}

describe("t37 офлайн-кэш", () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it("список хранит не больше 50 строк и время снимка", () => {
    const at = saveList(payload(60));
    const cached = loadList();
    expect(at).not.toBeNull();
    expect(cached?.data.items).toHaveLength(LIST_CACHE_LIMIT);
    expect(cached?.at).toBe(at);
  });

  it("лента хранит последние 100 записей", () => {
    saveSession(
      "s1",
      Array.from({ length: 120 }, (_, index) => record(index)),
    );
    const cached = loadSession("s1");
    expect(cached?.data).toHaveLength(RECORD_CACHE_LIMIT);
    expect(cached?.data[0]?.seq).toBe(20);
  });

  it("держит не больше 20 сессий и очищается целиком", () => {
    for (let index = 0; index < SESSION_CACHE_LIMIT + 5; index += 1) {
      saveSession(`s${index}`, [record(index)]);
    }
    let count = 0;
    for (let index = 0; index < window.localStorage.length; index += 1) {
      const key = window.localStorage.key(index);
      if (key?.startsWith("dsh.phone.cache.session.")) count += 1;
    }
    expect(count).toBeLessThanOrEqual(SESSION_CACHE_LIMIT);
    clearOfflineCache();
    expect(window.localStorage.length).toBe(0);
  });
  it("DEF-277: лимит по умолчанию 1 ГБ, хранится и читается; чужие значения отвергаются", () => {
    expect(readCacheLimit()).toBe(CACHE_LIMIT_DEFAULT);
    expect(writeCacheLimit(512 * 1024 * 1024)).toBe(true);
    expect(readCacheLimit()).toBe(512 * 1024 * 1024);
    expect(writeCacheLimit(123)).toBe(false);
    expect(readCacheLimit(), "мусор в хранилище — умолчание").toBe(512 * 1024 * 1024);
    window.localStorage.setItem(CACHE_LIMIT_KEY, "777");
    expect(readCacheLimit()).toBe(CACHE_LIMIT_DEFAULT);
  });

  it("DEF-277: cacheUsage считает сессии/сообщения/объём, настройки не считает", () => {
    saveSession("a", [record(1), record(2)]);
    saveSession("b", [record(3)]);
    const usage = cacheUsage();
    expect(usage.sessions).toBe(2);
    expect(usage.messages).toBe(3);
    expect(usage.bytes).toBeGreaterThan(0);
    // Настройка лимита — не контент кэша: объём от неё не растёт.
    const before = cacheUsage().bytes;
    writeCacheLimit(2 * 1024 * 1024 * 1024);
    expect(cacheUsage().bytes).toBe(before);
  });

  it("DEF-277: LRU — старые сессии уходят первыми, список и настройка остаются", () => {
    // Своё время снимка: так проверяется именно порядок LRU, а не часы теста.
    const put = (id: string, at: number, records: FeedRecord[]): void => {
      window.localStorage.setItem(
        `dsh.phone.cache.session.${id}`,
        JSON.stringify({ at, data: records }),
      );
    };
    put("old", 100, [record(1), record(2)]);
    put("mid", 200, [record(3)]);
    put("new", 300, [record(4)]);
    saveList(payload(1));
    writeCacheLimit(1024 * 1024 * 1024);

    const before = cacheUsage();
    const result = pruneByLimit(before.bytes - 1);
    expect(result).not.toBeNull();
    expect(result!.afterBytes).toBeLessThanOrEqual(before.bytes - 1);
    expect(result!.sessions).toBeGreaterThanOrEqual(1);
    expect(
      window.localStorage.getItem("dsh.phone.cache.session.old"),
      "самая старая ушла",
    ).toBeNull();
    expect(
      window.localStorage.getItem("dsh.phone.cache.session.new"),
      "новая осталась",
    ).not.toBeNull();
    expect(window.localStorage.getItem("dsh.phone.cache.list"), "список не трогаем").not.toBeNull();
    expect(readCacheLimit(), "настройка не тронута").toBe(1024 * 1024 * 1024);

    // Итог авто-очистки — одноразовое уведомление для строки «Кэш приведён к лимиту».
    expect(takePruneNotice()).toEqual(result);
    expect(takePruneNotice()).toBeNull();
  });

  it("DEF-277: ровно на лимите — не чистит; пусто — не падает", () => {
    putSession("one", 10, [record(1)]);
    const bytes = cacheUsage().bytes;
    expect(pruneByLimit(bytes), "на границе — ничего не удалено").toBeNull();
    expect(loadSession("one")).not.toBeNull();

    window.localStorage.clear();
    expect(pruneByLimit(1), "пустой кэш — нечего чистить").toBeNull();
  });

  it("DEF-277: отказ хранилища — честно false/null, а не «очищено»", () => {
    saveSession("kept", [record(1)]);
    const before = cacheUsage().bytes;
    const spy = vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("storage blocked");
    });
    expect(writeCacheLimit(512 * 1024 * 1024)).toBe(false);
    expect(saveSession("new", [record(2)])).toBeNull();
    spy.mockRestore();
    // Данные не пострадали: отказ не выдаётся за успех.
    expect(cacheUsage().bytes).toBeGreaterThanOrEqual(before);
    expect(loadSession("kept")).not.toBeNull();
  });

  it("DEF-277: ручная очистка оставляет настройку лимита", () => {
    writeCacheLimit(2 * 1024 * 1024 * 1024);
    saveSession("gone", [record(1)]);
    clearOfflineCache();
    expect(cacheUsage().sessions).toBe(0);
    expect(readCacheLimit()).toBe(2 * 1024 * 1024 * 1024);
  });
  it("DEF-309: снапшот очереди — успешный состав сохраняется и восстанавливается; unreadable не пишется", () => {
    const view = {
      status: "ok" as const,
      items: [
        {
          id: "i1",
          text: "Пункт очереди",
          chars: 14,
          placement: "queued" as const,
          createdAt: 100,
          attachments: [],
        },
      ],
      total: 1,
      shown: 1,
      hasMore: false,
    };
    expect(saveQueue("s1", view)).not.toBeNull();
    const cached = loadQueue("s1");
    expect(cached).not.toBeNull();
    expect(restoreQueueView(cached?.data)).toEqual(view);
    // «Не прочиталась» не снапшотим: офлайн показывается последний известный состав, а не ошибка.
    expect(saveQueue("s1", { status: "unreadable", message: "x" })).toBeNull();
    expect(restoreQueueView({ status: "ok", items: [{ id: "bad id", text: "x" }] })).toEqual({
      status: "ok",
      items: [],
      total: 0,
      shown: 0,
      hasMore: false,
    });
  });

  it("DEF-309: очередь уходит вместе с полной очисткой кэша", () => {
    saveQueue("gone", {
      status: "ok",
      items: [],
      total: 0,
      shown: 0,
      hasMore: false,
    });
    expect(loadQueue("gone")).not.toBeNull();
    clearOfflineCache();
    expect(loadQueue("gone")).toBeNull();
  });
  it("DEF-313: полная очистка снимает локальную офлайн-очередь — ключ и снимок в памяти", () => {
    expect(
      enqueueOfflineTask({
        requestId: "req-1",
        text: "неотправленная задача",
        sessionId: "s1",
        queuedAt: 1000,
      }),
    ).toBe(true);
    expect(getOfflineQueueSnapshot()).toHaveLength(1);
    expect(window.localStorage.getItem("dsh.phone.offlineQueue")).not.toBeNull();

    clearOfflineCache();

    expect(window.localStorage.getItem("dsh.phone.offlineQueue"), "ключ очереди снят").toBeNull();
    expect(getOfflineQueueSnapshot(), "снимок в памяти тоже пуст").toHaveLength(0);
  });
  it("DEF-325: полная очистка снимает и черновики — общий путь 401/отвязки и «Очистить кэш»", () => {
    window.localStorage.setItem(
      "dsh.phone.draft.new",
      JSON.stringify({ v: 1, text: "неотправленная задача", requestId: "r1", savedAt: 1 }),
    );
    window.localStorage.setItem(
      "dsh.phone.draft.session-done",
      JSON.stringify({ v: 1, text: "правка сессии", requestId: "r2", savedAt: 2 }),
    );
    window.localStorage.setItem("dsh.phone.theme", "dark");

    clearOfflineCache();

    expect(
      window.localStorage.getItem("dsh.phone.draft.new"),
      "черновик нового разговора снят",
    ).toBeNull();
    expect(
      window.localStorage.getItem("dsh.phone.draft.session-done"),
      "черновик сессии снят",
    ).toBeNull();
    expect(window.localStorage.getItem("dsh.phone.theme"), "не черновик — цел").toBe("dark");
  });
});

/** Запись сессии с заданным временем снимка — для проверки LRU-порядка. */
function putSession(id: string, at: number, records: FeedRecord[]): void {
  window.localStorage.setItem(
    `dsh.phone.cache.session.${id}`,
    JSON.stringify({ at, data: records }),
  );
}
