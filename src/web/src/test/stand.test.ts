// Сторож стенда и адреса: две находки приёмки t21 не должны вернуться молча.
//
// DEF-096: `reuseExistingServer: true` подхватывал ЧУЖОЙ стенд, занявший порт (другое дерево,
// другой билд) — и мутации выглядели зелёными, хотя проверялся чужой код. Ловится чтением конфига:
// сторож краснеет ровно тогда, когда переиспользование вернули.
//
// DEF-097: адрес стенда был зашит строкой `127.0.0.1:43217` в `perf.spec.ts` и `s3.spec.ts` —
// сменить порт или гонять два дерева рядом было нельзя. Адрес теперь один, в `e2e/base.ts`.

import { readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { act, createElement, createRef } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { useKeyboardInset } from "../hooks/useKeyboardInset";
import {
  bottomInset,
  useVisualViewportInset,
  visualViewportInset,
} from "../hooks/useVisualViewportInset";

const ROOT = join(import.meta.dirname, "..", "..");

function read(relative: string): string {
  return readFileSync(join(ROOT, relative), "utf8");
}

describe("стенд e2e", () => {
  it("не переиспользует чужой стенд, а падает громко (DEF-096)", () => {
    const config = read("playwright.config.ts");

    // Смотрим ДЕЙСТВУЮЩУЮ настройку, а не комментарий о ней: строки-комментарии отбрасываем.
    const code = config
      .split(/\r?\n/)
      .filter((line) => !line.trimStart().startsWith("//") && !line.trimStart().startsWith("*"))
      .join("\n");

    expect(code, "reuseExistingServer обязан быть false").toContain("reuseExistingServer: false");
    expect(code, "true вернул бы ложные зелёные").not.toContain("reuseExistingServer: true");
  });

  it("адрес стенда живёт в одном месте, а не в проверках (DEF-097)", () => {
    const base = read("e2e/base.ts");
    expect(base, "порт по умолчанию — в base.ts").toContain("DSH_E2E_PORT");
    expect(base, "адрес по умолчанию — в base.ts").toContain("DSH_E2E_BASE_URL");

    const specs = readdirSync(join(ROOT, "e2e")).filter(
      (name) => name.endsWith(".spec.ts") && name !== "base.ts",
    );
    expect(specs.length, "проверки e2e на месте").toBeGreaterThan(5);

    const hardcoded = specs.filter((name) => read(join("e2e", name)).includes("127.0.0.1:43217"));
    expect(hardcoded, `зашитый адрес вернулся в: ${hardcoded.join(", ")}`).toEqual([]);
  });
});

// ── t14: НИЖНИЙ СТЕК НЕ ДВИГАЕТСЯ ОТ АДРЕСНОЙ СТРОКИ ──────────────────────────────────────────
//
// Замечание владельца 15.11.2026 (скрин 17:33): при прокрутке ленты нижняя панель отрывается от
// низа, а когда палец отпущен — пристыковывается обратно. Причина: врезка снизу считалась из
// `visualViewport` БЕЗ разбора — и адресная строка Chrome (десятки px) поднимала органы, а
// `useKeyboardInset` ещё и пересчитывал её на каждом `visualViewport.scroll`, то есть во время жеста.
//
// Здесь сторож — на самих хуках: адресная строка и прокрутка НЕ двигают ни одной переменной,
// а клавиатура (сотни px) — двигает, как раньше.

type FakeViewport = EventTarget & { height: number; offsetTop: number; scale: number };

describe("нижний стек: врезка снизу — только клавиатура (t14)", () => {
  let host: HTMLDivElement;
  let root: Root;
  let fake: FakeViewport;
  const innerH = window.innerHeight;

  const readVars = () => ({
    vv: document.documentElement.style.getPropertyValue("--dp-vv-inset"),
    kb: document.documentElement.style.getPropertyValue("--dp-keyboard-inset"),
    keyboard: document.documentElement.getAttribute("data-keyboard"),
  });

  const flush = async () => {
    await act(async () => {
      await new Promise((done) => window.setTimeout(done, 5));
    });
  };

  const vvEvent = async (type: "resize" | "scroll") => {
    await act(async () => {
      fake.dispatchEvent(new Event(type));
    });
    await flush();
  };

  /** DEF-297: врезка едет rAF-кривой 300 мс — дожидаемся показанного числа (до 1 с). */
  const settleVv = async (expected: string) => {
    for (let attempt = 0; attempt < 200; attempt += 1) {
      await flush();
      if (readVars().vv === expected) return;
    }
  };

  beforeEach(() => {
    (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
    fake = Object.assign(new EventTarget(), {
      height: innerH,
      offsetTop: 0,
      scale: 1,
    }) as FakeViewport;
    Object.defineProperty(window, "visualViewport", { configurable: true, get: () => fake });
    // Кадр — тем же путём, что в браузере (сразу после события).
    window.requestAnimationFrame = ((callback: FrameRequestCallback) =>
      window.setTimeout(() => callback(0), 0)) as typeof window.requestAnimationFrame;
    window.cancelAnimationFrame = ((handle: number) =>
      window.clearTimeout(handle)) as typeof window.cancelAnimationFrame;
    host = document.createElement("div");
    document.body.append(host);
    root = createRoot(host);

    // Проба: те же ДВА хука, что живут на экране сессии, + поле для якоря прокрутки.
    const fieldRef = createRef<HTMLTextAreaElement>();
    const Probe = () => {
      useVisualViewportInset();
      useKeyboardInset(fieldRef);
      return createElement("textarea", { ref: fieldRef });
    };
    act(() => {
      root.render(createElement(Probe));
    });
  });

  afterEach(() => {
    act(() => root.unmount());
    host.remove();
    delete (window as unknown as { visualViewport?: unknown }).visualViewport;
    document.documentElement.style.removeProperty("--dp-vv-inset");
    document.documentElement.style.removeProperty("--dp-vv-kb");
    document.documentElement.style.removeProperty("--dp-keyboard-inset");
    document.documentElement.removeAttribute("data-keyboard");
  });

  it("адресная строка (десятки px) НЕ поднимает органы и не ставит признак клавиатуры", async () => {
    expect(readVars()).toEqual({ vv: "0px", kb: "0px", keyboard: "off" });

    // Chrome прячет адресную строку на прокрутке: `visualViewport.resize` с высотой минус панель.
    fake.height = innerH - 56;
    await vvEvent("resize");
    expect(readVars(), "адресная строка не двигает стек").toEqual({
      vv: "0px",
      kb: "0px",
      keyboard: "off",
    });

    // И тот же сдвиг кадром `scroll` (раньше `useKeyboardInset` его слушал).
    fake.height = innerH - 40;
    await vvEvent("scroll");
    expect(readVars(), "прокрутка не двигает поле").toEqual({
      vv: "0px",
      kb: "0px",
      keyboard: "off",
    });

    // Промежуточная высота в середине транзиции — тоже мимо.
    fake.height = innerH - 96;
    await vvEvent("resize");
    expect(readVars(), "середина транзиции адресной строки").toEqual({
      vv: "0px",
      kb: "0px",
      keyboard: "off",
    });
  });

  it("клавиатура (сотни px) — поднимает и стек, и поле; закрытие возвращает вниз", async () => {
    fake.height = innerH - 300;
    await vvEvent("resize");
    await settleVv("300px");
    expect(readVars(), "клавиатура поднята").toEqual({
      vv: "300px",
      kb: "300px",
      keyboard: "on",
    });

    fake.height = innerH;
    await vvEvent("resize");
    await settleVv("0px");
    expect(readVars(), "клавиатура закрыта").toEqual({
      vv: "0px",
      kb: "0px",
      keyboard: "off",
    });
  });

  it("DEF-302: offsetTop сдвигает эффективную врезку, но не высоту клавиатуры", async () => {
    fake.height = innerH - 300;
    await vvEvent("resize");
    await settleVv("300px");

    // Видимая область сдвинулась вниз внутри layout-вьюпорта (прокрутка с клавиатурой):
    // подъём органов = 300 − 200 = 100px СРАЗУ (это не смена клавиатуры — без 300-мс кривой).
    fake.offsetTop = 200;
    await vvEvent("scroll");
    expect(readVars().vv, "врезка = клавиатура − offsetTop").toBe("100px");
    expect(readVars().keyboard, "клавиатура всё ещё поднята").toBe("on");
    expect(
      document.documentElement.style.getPropertyValue("--dp-vv-kb"),
      "высота клавиатуры для потолков не изменилась",
    ).toBe("300px");

    fake.offsetTop = 0;
    await vvEvent("scroll");
    expect(readVars().vv, "возврат сдвига — снова 300px").toBe("300px");
  });
  it("нет `visualViewport` — переменные нулевые и ничего не падает", async () => {
    delete (window as unknown as { visualViewport?: unknown }).visualViewport;
    expect(visualViewportInset()).toBe(0);
    expect(bottomInset()).toBe(0);
  });
});
