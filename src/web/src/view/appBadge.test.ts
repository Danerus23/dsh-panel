import { afterEach, describe, expect, it, vi } from "vitest";
import { applyAppBadge } from "./appBadge";

// Волна 8 (5.2): Badging API — число на значке и снятие. API может отсутствовать: это не ошибка.

afterEach(() => {
  Reflect.deleteProperty(navigator, "setAppBadge");
  Reflect.deleteProperty(navigator, "clearAppBadge");
});

describe("appBadge", () => {
  it("count > 0 — setAppBadge(число)", () => {
    const set = vi.fn(() => Promise.resolve());
    Object.defineProperty(navigator, "setAppBadge", { configurable: true, value: set });
    applyAppBadge(3);
    expect(set).toHaveBeenCalledWith(3);
  });

  it("count = 0 — clearAppBadge", () => {
    const clear = vi.fn(() => Promise.resolve());
    Object.defineProperty(navigator, "clearAppBadge", { configurable: true, value: clear });
    applyAppBadge(0);
    expect(clear).toHaveBeenCalledTimes(1);
  });

  it("API нет — молча, без исключения", () => {
    expect(() => applyAppBadge(5)).not.toThrow();
    expect(() => applyAppBadge(0)).not.toThrow();
  });
});
