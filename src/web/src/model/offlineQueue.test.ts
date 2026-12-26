// DEF-309 (часть 2): локальная офлайн-очередь — клиентское хранилище, без сети и таймеров.
// Главное: постановка, дедупликация по requestId, «Отклонить» чистит только свою сессию и
// отказ хранилища не выдаётся за успех.

import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  OFFLINE_QUEUE_KEY,
  clearOfflineQueue,
  clearOfflineQueueForSession,
  enqueueOfflineTask,
  getOfflineQueueSnapshot,
  removeOfflineItems,
  subscribeOfflineQueue,
} from "./offlineQueue";

beforeEach(() => {
  window.localStorage.clear();
  clearOfflineQueue();
});

describe("DEF-309: офлайн-очередь", () => {
  it("ставит задачу, читает её из хранилища и не дублирует тот же requestId", () => {
    expect(enqueueOfflineTask({ requestId: "req-1", text: "  Задача  ", sessionId: "s1" })).toBe(
      true,
    );
    const items = getOfflineQueueSnapshot();
    expect(items).toHaveLength(1);
    expect(items[0]).toMatchObject({
      requestId: "req-1",
      text: "Задача",
      target: { kind: "session", sessionId: "s1" },
      mode: "queue",
    });
    expect(enqueueOfflineTask({ requestId: "req-1", text: "Задача", sessionId: "s1" })).toBe(true);
    expect(getOfflineQueueSnapshot()).toHaveLength(1);
    const raw = JSON.parse(window.localStorage.getItem(OFFLINE_QUEUE_KEY) ?? "null") as {
      v?: number;
      items?: unknown[];
    };
    expect(raw.v).toBe(1);
    expect(raw.items).toHaveLength(1);
  });

  it("«Отклонить» чистит только свою сессию; отправленные уходят по requestId", () => {
    enqueueOfflineTask({ requestId: "req-a", text: "A", sessionId: "s1" });
    enqueueOfflineTask({ requestId: "req-b", text: "B", sessionId: "s2" });
    enqueueOfflineTask({ requestId: "req-c", text: "C", sessionId: "s1" });
    expect(removeOfflineItems(["req-a"])).toBe(true);
    expect(getOfflineQueueSnapshot().map((item) => item.requestId)).toEqual(["req-b", "req-c"]);
    expect(clearOfflineQueueForSession("s1")).toBe(true);
    expect(getOfflineQueueSnapshot().map((item) => item.requestId)).toEqual(["req-b"]);
  });

  it("битые записи и неверные поля не попадают в очередь (белый список)", async () => {
    window.localStorage.setItem(
      OFFLINE_QUEUE_KEY,
      JSON.stringify({
        v: 1,
        items: [
          {
            requestId: "ok-1",
            text: "годная",
            target: { kind: "session", sessionId: "s1" },
            queuedAt: 1,
          },
          {
            requestId: "bad id",
            text: "x",
            target: { kind: "session", sessionId: "s1" },
            queuedAt: 1,
          },
          {
            requestId: "ok-2",
            text: "   ",
            target: { kind: "session", sessionId: "s1" },
            queuedAt: 1,
          },
          {
            requestId: "ok-3",
            text: "x",
            target: { kind: "new", workspaceId: "w" },
            queuedAt: 1,
          },
        ],
      }),
    );
    // Свежий экземпляр модуля читает хранилище заново (кэш прежнего экземпляра — пуст).
    vi.resetModules();
    const fresh = await import("./offlineQueue");
    expect(fresh.getOfflineQueueSnapshot().map((item) => item.requestId)).toEqual(["ok-1"]);
    fresh.clearOfflineQueue();
  });

  it("отказ хранилища — false и никакого ложного пункта; подписчик получает изменение", () => {
    let calls = 0;
    const off = subscribeOfflineQueue(() => {
      calls += 1;
    });
    const spy = vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("quota");
    });
    expect(enqueueOfflineTask({ requestId: "req-x", text: "X", sessionId: "s1" })).toBe(false);
    spy.mockRestore();
    expect(getOfflineQueueSnapshot()).toHaveLength(0);
    expect(calls).toBe(0);

    expect(enqueueOfflineTask({ requestId: "req-y", text: "Y", sessionId: "s1" })).toBe(true);
    expect(calls).toBe(1);
    off();
  });
});
