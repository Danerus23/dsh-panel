// Правило движения (D4): пути браузера, числа и самоограничение API — чистыми функциями.
// Живой переход здесь не проверяется (jsdom его не умеет) — это делает e2e.

import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  API_BUDGET_MS,
  FADE_MS,
  SHEET_DISMISS_PX,
  SHEET_DISMISS_VELOCITY,
  SHEET_SETTLE_MS,
  SHEET_SPRING_EASE,
  rubberBand,
  sheetDismiss,
  sheetDragOffset,
  FALLBACK_SHIFT_PX,
  MOTION_EASE,
  SCREEN_MS,
  SCREEN_SHIFT_PX,
  apiBudgetSpent,
  budgetSpent,
  markEnteringScreen,
  motionPath,
  navigate,
  noteTransition,
  prefersReducedMotion,
  resetApiBudget,
} from "./motion";

describe("движение: пути и числа", () => {
  it("одна кривая и два числа — D4 §2", () => {
    expect(SCREEN_MS).toBe(200);
    expect(FADE_MS).toBe(150);
    expect(SCREEN_SHIFT_PX).toBe(16);
    expect(FALLBACK_SHIFT_PX).toBe(8);
    expect(API_BUDGET_MS).toBe(400);
    expect(MOTION_EASE).toBe("cubic-bezier(0.215, 0.61, 0.355, 1)");
  });

  it("порядок путей: reduce → API → запасной", () => {
    expect(motionPath(true, true, false)).toBe("reduce");
    expect(motionPath(true, false, false)).toBe("reduce");
    expect(motionPath(false, true, false)).toBe("api");
    expect(motionPath(false, false, false)).toBe("fallback");
    // Потолок исчерпан — API больше не берём, даже когда он есть.
    expect(motionPath(false, true, true)).toBe("fallback");
  });

  it("потолок 400 мс: ровно 400 — ещё можно, 401 — уже нет", () => {
    expect(budgetSpent(200)).toBe(false);
    expect(budgetSpent(400)).toBe(false);
    expect(budgetSpent(401)).toBe(true);
  });

  it("замер длиннее потолка выключает API в этой сессии навсегда", () => {
    resetApiBudget();
    noteTransition(300);
    expect(apiBudgetSpent()).toBe(false);
    noteTransition(450);
    expect(apiBudgetSpent()).toBe(true);
    noteTransition(150);
    expect(apiBudgetSpent(), "короткий переход не возвращает API").toBe(true);
    resetApiBudget();
    expect(apiBudgetSpent()).toBe(false);
  });
});

describe("движение: вход экрана", () => {
  /** jsdom не знает `matchMedia`: подменяем его явно — это и есть вход в наше правило. */
  function setReduced(matches: boolean): void {
    Object.defineProperty(window, "matchMedia", {
      configurable: true,
      value: vi.fn(() => ({
        matches,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
      })),
    });
  }

  beforeEach(() => {
    setReduced(false);
    document.body.innerHTML = "<main></main>";
  });

  afterEach(() => {
    document.body.innerHTML = "";
    vi.restoreAllMocks();
  });

  it("запасной путь метит `main.dp-enter` и снимает класс по концу анимации", () => {
    const main = document.querySelector("main")!;
    markEnteringScreen();
    expect(main.classList.contains("dp-enter")).toBe(true);

    main.dispatchEvent(new Event("animationend"));
    expect(main.classList.contains("dp-enter")).toBe(false);
  });

  it("navigate без API (jsdom) выполняет обновление и ставит запасной класс", () => {
    const update = vi.fn();
    navigate(update, "forward");
    expect(update).toHaveBeenCalledTimes(1);
    expect(document.querySelector("main")!.classList.contains("dp-enter")).toBe(true);
    expect(document.documentElement.dataset.nav).toBe("forward");
  });

  it("reduce: обновление есть, а класса входа нет", () => {
    setReduced(true);
    expect(prefersReducedMotion()).toBe(true);

    const update = vi.fn();
    navigate(update, "back");
    expect(update).toHaveBeenCalledTimes(1);
    expect(document.querySelector("main")!.classList.contains("dp-enter")).toBe(false);
  });

  it("ошибка API не мешает навигации: экран меняется запасным путём", () => {
    Object.defineProperty(document, "startViewTransition", {
      configurable: true,
      value: () => {
        throw new Error("переход не начался");
      },
    });

    const update = vi.fn();
    navigate(update, "forward");

    expect(update, "навигация выполнена, несмотря на отказ API").toHaveBeenCalledTimes(1);
    expect(document.querySelector("main")!.classList.contains("dp-enter")).toBe(true);
  });
});

describe("движение: физика шторки (волна 8, 4.1)", () => {
  it("порог 64 и spring 240 мс с linear() и лёгким overshoot — числа не ослаблены", () => {
    expect(SHEET_DISMISS_PX).toBe(64);
    expect(SHEET_DISMISS_VELOCITY).toBe(0.5);
    expect(SHEET_SETTLE_MS).toBe(240);
    expect(SHEET_SETTLE_MS).toBeGreaterThanOrEqual(150);
    expect(SHEET_SETTLE_MS).toBeLessThanOrEqual(250);
    expect(SHEET_SPRING_EASE.startsWith("linear(")).toBe(true);
    // overshoot у spring: хотя бы одно значение больше 1 (иначе это не spring, а ease).
    const values = SHEET_SPRING_EASE.replace(/^linear\(|\)$/gu, "")
      .split(",")
      .map((part) => Number.parseFloat(part.trim()));
    expect(values.some((value) => value > 1)).toBe(true);
  });

  it("rubber-band: малое перетягивание почти 1:1, большое упирается в 0.55·dim", () => {
    expect(rubberBand(0, 500)).toBe(0);
    expect(rubberBand(10, 500)).toBeCloseTo((10 * 500 * 0.55) / (500 + 5.5), 5);
    expect(rubberBand(10, 500)).toBeLessThan(10);
    const big = rubberBand(100000, 500);
    expect(big).toBeGreaterThan(250);
    // Асимптота формулы — сам размер поверхности (не больше): перетягивание не бесконечно.
    expect(big).toBeLessThan(500);
    expect(rubberBand(1000000, 500)).toBeGreaterThan(rubberBand(100000, 500));
    expect(rubberBand(1000000, 500)).toBeLessThan(500);
  });

  it("смещение за пальцем: вниз ровно 1:1, вверх — rubber-band (меньше сдвига пальца)", () => {
    expect(sheetDragOffset(0, 600)).toBe(0);
    expect(sheetDragOffset(12, 600)).toBe(12);
    expect(sheetDragOffset(120, 600)).toBe(120);
    expect(sheetDragOffset(-100, 600)).toBeLessThan(0);
    expect(Math.abs(sheetDragOffset(-100, 600))).toBeLessThan(100);
    expect(sheetDragOffset(-100, 600)).toBeCloseTo(-rubberBand(100, 600), 6);
  });

  it("закрытие: порог 64 ИЛИ скорость вниз; вверх и медленный недобор — возврат", () => {
    expect(sheetDismiss(0, 0)).toBe(false);
    expect(sheetDismiss(63, 0)).toBe(false);
    expect(sheetDismiss(64, 0)).toBe(true);
    expect(sheetDismiss(20, 0.6)).toBe(true);
    expect(sheetDismiss(20, 0.49)).toBe(false);
    // Скорость ВВЕРХ (отрицательная) не закрывает лист даже на пороге.
    expect(sheetDismiss(10, -2)).toBe(false);
  });
});
