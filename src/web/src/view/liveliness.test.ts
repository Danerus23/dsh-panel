// ВОЛНА 7 (трек C): чистые правила и обработчики живости.
//
// Проверяется то, что можно доказать без живого кадра (его делает e2e `w7-liveliness.spec.ts`):
//   * лесенка появления с капом 8;
//   * разность ключей ленты (новые строки, а не все подряд);
//   * `soften` — три пути (reduce → API → запасной CSS) и снятие `data-dp-soft`;
//   * `flashTarget` — класс вспышки и поведение прокрутки, reduce — без класса;
//   * pressed/ripple — pointerdown ставит классы, pointerup снимает, reduce не ставит.

import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { STAGGER_CAP, STAGGER_STEP_MS, freshKeys, staggerDelayMs } from "./arrivals";
import { FLASH_MS, SOFTEN_MS, flashTarget, soften } from "./motion";
import { RIPPLE_MS, installPressLayer, pressTarget } from "./press";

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

function setApi(api: ((callback: () => void) => { finished: Promise<void> }) | undefined): void {
  Object.defineProperty(document, "startViewTransition", {
    configurable: true,
    value: api,
  });
}

describe("живость: лесенка и новые строки", () => {
  it("шаг 20 мс и кап 8: после восьмой задержка не растёт", () => {
    expect(STAGGER_STEP_MS).toBe(20);
    expect(STAGGER_CAP).toBe(8);
    expect(staggerDelayMs(0)).toBe(0);
    expect(staggerDelayMs(7)).toBe(140);
    expect(staggerDelayMs(8)).toBe(160);
    expect(staggerDelayMs(9)).toBe(160);
    expect(staggerDelayMs(50)).toBe(160);
    expect(staggerDelayMs(-3)).toBe(0);
  });

  it("новые ключи — разность множеств, порядок ленты сохраняется", () => {
    const known = new Set(["a", "b"]);
    expect(freshKeys(known, ["a", "b", "c", "d"])).toEqual(["c", "d"]);
    expect(freshKeys(known, ["a", "b"])).toEqual([]);
    expect(freshKeys(new Set<string>(), ["x"])).toEqual(["x"]);
  });
});

describe("живость: soften (тема/язык)", () => {
  beforeEach(() => {
    setReduced(false);
    document.documentElement.removeAttribute("data-dp-soft");
    document.documentElement.classList.remove("dp-soften");
  });

  afterEach(() => {
    setApi(undefined);
    vi.restoreAllMocks();
  });

  it("число — 200 мс", () => {
    expect(SOFTEN_MS).toBe(200);
  });

  it("reduce: обновление сразу, API не зван, классов нет", () => {
    setReduced(true);
    const transition = vi.fn(() => ({ finished: Promise.resolve() }));
    setApi(transition);
    const update = vi.fn();

    soften(update);

    expect(update).toHaveBeenCalledTimes(1);
    expect(transition, "API в reduce не зовём").not.toHaveBeenCalled();
    expect(document.documentElement.classList.contains("dp-soften")).toBe(false);
    expect(document.documentElement.hasAttribute("data-dp-soft")).toBe(false);
  });

  it("API: обновление в колбэке, data-dp-soft на время перехода и снят после", async () => {
    const seen: string[] = [];
    let resolve!: () => void;
    const finished = new Promise<void>((done) => {
      resolve = done;
    });
    setApi((callback) => {
      seen.push(document.documentElement.dataset["dpSoft"] ?? "none");
      callback();
      return { finished };
    });
    const update = vi.fn(() => {
      seen.push(`update:${document.documentElement.dataset["dpSoft"] ?? "none"}`);
    });

    soften(update);

    expect(update).toHaveBeenCalledTimes(1);
    expect(seen).toEqual(["on", "update:on"]);
    expect(document.documentElement.dataset["dpSoft"]).toBe("on");
    resolve();
    await Promise.resolve();
    await Promise.resolve();
    expect(document.documentElement.dataset["dpSoft"], "после finished — снят").toBeUndefined();
  });

  it("API нет: обновление + класс dp-soften, снятие по animationend", () => {
    setApi(undefined);
    const update = vi.fn();

    soften(update);

    expect(update).toHaveBeenCalledTimes(1);
    const root = document.documentElement;
    expect(root.classList.contains("dp-soften")).toBe(true);
    root.dispatchEvent(new Event("animationend"));
    expect(root.classList.contains("dp-soften")).toBe(false);
  });
});

describe("живость: подсветка перехода", () => {
  beforeEach(() => {
    setReduced(false);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("число — 600 мс", () => {
    expect(FLASH_MS).toBe(600);
  });

  it("класс dp-flash ставится и снимается по animationend; прокрутка плавная", () => {
    const target = document.createElement("div");
    document.body.append(target);
    const scrollIntoView = vi.fn();
    Object.defineProperty(target, "scrollIntoView", { configurable: true, value: scrollIntoView });

    flashTarget(target, { scroll: true });

    expect(target.classList.contains("dp-flash")).toBe(true);
    expect(scrollIntoView).toHaveBeenCalledWith({ block: "center", behavior: "smooth" });
    target.dispatchEvent(new Event("animationend"));
    expect(target.classList.contains("dp-flash")).toBe(false);
    target.remove();
  });

  it("reduce: без класса, прокрутка мгновенная", () => {
    setReduced(true);
    const target = document.createElement("div");
    document.body.append(target);
    const scrollIntoView = vi.fn();
    Object.defineProperty(target, "scrollIntoView", { configurable: true, value: scrollIntoView });

    flashTarget(target, { scroll: true });

    expect(target.classList.contains("dp-flash")).toBe(false);
    expect(scrollIntoView).toHaveBeenCalledWith({ block: "center", behavior: "auto" });
    target.remove();
  });
});

describe("живость: pressed/ripple", () => {
  let cleanup: (() => void) | null = null;

  beforeEach(() => {
    vi.useFakeTimers();
    setReduced(false);
    document.body.innerHTML = "";
  });

  afterEach(() => {
    cleanup?.();
    cleanup = null;
    vi.useRealTimers();
    document.body.innerHTML = "";
    vi.restoreAllMocks();
  });

  function pointer(type: string, target: Element): void {
    const event = new MouseEvent(type, { bubbles: true, clientX: 5, clientY: 6, button: 0 });
    target.dispatchEvent(event);
  }

  it("pointerdown ставит is-pressed и dp-ripple; pointerup снимает is-pressed, ripple доигрывает 220 мс", () => {
    const button = document.createElement("button");
    button.textContent = "Отправить";
    document.body.append(button);
    cleanup = installPressLayer(document);

    pointer("pointerdown", button);
    expect(button.classList.contains("is-pressed")).toBe(true);
    expect(button.classList.contains("dp-ripple")).toBe(true);
    expect(button.style.getPropertyValue("--dp-press-x")).toBe("5px");

    pointer("pointerup", button);
    expect(button.classList.contains("is-pressed")).toBe(false);
    expect(button.classList.contains("dp-ripple")).toBe(true);

    vi.advanceTimersByTime(RIPPLE_MS);
    expect(button.classList.contains("dp-ripple")).toBe(false);
  });

  it("reduce: классов нет вовсе", () => {
    setReduced(true);
    const button = document.createElement("button");
    document.body.append(button);
    cleanup = installPressLayer(document);

    pointer("pointerdown", button);

    expect(button.classList.contains("is-pressed")).toBe(false);
    expect(button.classList.contains("dp-ripple")).toBe(false);
  });

  it("выключенный/инертный/помеченный орган не получает отклик; клик по ребёнку — тот же орган", () => {
    const button = document.createElement("button");
    button.disabled = true;
    document.body.append(button);
    expect(pressTarget(button)).toBeNull();

    const off = document.createElement("button");
    off.setAttribute("aria-disabled", "true");
    document.body.append(off);
    expect(pressTarget(off)).toBeNull();

    const noPress = document.createElement("button");
    noPress.setAttribute("data-no-press", "");
    document.body.append(noPress);
    expect(pressTarget(noPress)).toBeNull();

    const inert = document.createElement("div");
    inert.setAttribute("inert", "");
    const inside = document.createElement("button");
    inert.append(inside);
    document.body.append(inert);
    expect(pressTarget(inside)).toBeNull();

    const good = document.createElement("button");
    const label = document.createElement("span");
    label.textContent = "Текст";
    good.append(label);
    document.body.append(good);
    expect(pressTarget(label)).toBe(good);
    expect(pressTarget(document.body)).toBeNull();
  });
});
