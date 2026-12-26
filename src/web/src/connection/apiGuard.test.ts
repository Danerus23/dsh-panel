// DEF-309: api-сторож. Не-GET в ПАНЕЛЬ при state≠ONLINE не должен даже начинать fetch;
// GET и вход (`POST /pair`, он сам устанавливает доступ) сторож не трогает.
// Состояние подменяем модулем единого хранилища: проверяем именно сторож, без браузера.

import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { ConnectionStatus } from "./machine";

const connection = vi.hoisted(() => ({ status: "ONLINE" as ConnectionStatus }));

vi.mock("./connectionState", () => ({
  getConnectionSnapshot: () => ({
    status: connection.status,
    network: connection.status !== "OFFLINE",
    failures: 0,
    lastConnectedAt: null,
  }),
}));

import { ApiFailure, loadSessions, pair, sendStop } from "../api";

const fetchMock = vi.fn();

function jsonResponse(body: Record<string, unknown>, status = 200): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    headers: {
      get: (name: string): string | null =>
        name.toLowerCase() === "content-type" ? "application/json" : null,
    },
    json: async () => body,
  } as unknown as Response;
}

beforeEach(() => {
  connection.status = "ONLINE";
  fetchMock.mockReset();
  vi.stubGlobal("fetch", fetchMock);
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("DEF-309: guard не-GET к панели", () => {
  it("PANEL_LOST / OFFLINE / PROBING: запись не уходит даже в сеть (fetch не вызван)", async () => {
    for (const status of ["PANEL_LOST", "OFFLINE", "PROBING"] as const) {
      connection.status = status;
      fetchMock.mockClear();
      await expect(sendStop("session-live"), status).rejects.toBeInstanceOf(ApiFailure);
      expect(fetchMock, `${status}: fetch не должен начинаться`).not.toHaveBeenCalled();
    }
  });

  it("ONLINE: запись проходит обычным путём (POST на дверь)", async () => {
    fetchMock.mockResolvedValue(
      jsonResponse({ ok: true, stopped: true, state: "idle", message: "Остановлено" }),
    );
    const answer = await sendStop("session-live");
    expect(answer.stopped).toBe(true);
    expect(fetchMock).toHaveBeenCalledTimes(1);
    const init = fetchMock.mock.calls[0]?.[1] as RequestInit | undefined;
    expect((init?.method ?? "GET").toUpperCase()).toBe("POST");
  });

  it("GET при PANEL_LOST не блокируется (кэш/чтение — не запись)", async () => {
    connection.status = "PANEL_LOST";
    fetchMock.mockResolvedValue(
      jsonResponse({ ok: true, items: [], total: 0, shown: 0, stale: false }),
    );
    const payload = await loadSessions();
    expect(payload.items).toEqual([]);
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it("вход POST /pair не сторожется: он и устанавливает доступ", async () => {
    connection.status = "PROBING";
    fetchMock.mockResolvedValue(jsonResponse({ ok: true, message: "Готово" }));
    await expect(pair("123456")).resolves.toBe("Готово");
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(String(fetchMock.mock.calls[0]?.[0])).toBe("/pair");
  });
});
