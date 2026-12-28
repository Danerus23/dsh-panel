// DEF-329 и DEF-324 (волна долгов, t6): рост композера у низа и шапка в ВИДИМОЙ области.
//
// Почему unit рядом с e2e (`e2e/def329-324-composer-head.spec.ts`): здесь — МЕХАНИЗМ и его числа,
// без вёрстки: (1) якорь фокуса у низа (`anchorWithGrowth`) растёт вместе с `--dp-bottom-reserve`,
// иначе сторож ввода возвращает страницу к старому низу и отменяет пин; (2) `--dp-vv-top` следует за
// `visualViewport.offsetTop`, а `top` шапки в CSS привязан к этой переменной.
//
// Мутации, которые обязаны уронить эти проверки:
//   * убрать рост запаса из цели возврата (`anchorWithGrowth` → `anchor`) — падает «рост композера…»;
//   * убрать `--dp-vv-top` из хука или `top: var(--dp-vv-top…)` из `.dp-head-session` — падает
//     «шапка в visualViewport при открытой клавиатуре»;
//   * DEF-358, мутация H10: вернуть безусловный offsetTop на scroll (снять ворота «клавиатура
//     или щипок») — падает «DEF-358: top-overscroll …».

import { readFileSync } from "node:fs";
import { join } from "node:path";
import { act, createElement, useRef, type ReactNode } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { anchorWithGrowth, useKeyboardInset } from "./useKeyboardInset";

/** Подставной `visualViewport`: настоящий read-only, высоту/панораму задаёт проверка. */
class FakeViewport extends EventTarget {
  height: number;
  offsetTop = 0;
  scale = 1;

  constructor() {
    super();
    this.height = window.innerHeight;
  }
}

let host: HTMLDivElement;
let root: Root;
let fake: FakeViewport;
let yPos: number;
let vvBefore: PropertyDescriptor | undefined;
let scrollToBefore: typeof window.scrollTo;

/** Форма без ленты: `useKeyboardInset(fieldRef)` без `stick` (ветка 2a). */
function FormHarness() {
  const fieldRef = useRef<HTMLTextAreaElement | null>(null);
  useKeyboardInset(fieldRef);
  return createElement("textarea", { ref: fieldRef, className: "probe-field" });
}

/** Сессия с лентой: `stick.current = true` (человек у низа) — ветка 2b. */
function FeedHarness() {
  const fieldRef = useRef<HTMLTextAreaElement | null>(null);
  const stickRef = useRef(true);
  useKeyboardInset(fieldRef, stickRef);
  return createElement("textarea", { ref: fieldRef, className: "probe-field" });
}

function render(node: ReactNode): HTMLTextAreaElement {
  act(() => {
    root.render(node);
  });
  const field = document.querySelector<HTMLTextAreaElement>(".probe-field");
  if (field === null) throw new Error("поле не отрисовано");
  return field;
}

const sleep = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

beforeEach(() => {
  (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  // jsdom без `pretendToBeVisual` не даёт rAF — сторож ввода возвращает позицию следующим кадром.
  window.requestAnimationFrame = ((callback: FrameRequestCallback) =>
    window.setTimeout(() => callback(0), 0)) as typeof window.requestAnimationFrame;
  window.cancelAnimationFrame = ((handle: number) =>
    window.clearTimeout(handle)) as typeof window.cancelAnimationFrame;

  fake = new FakeViewport();
  vvBefore = Object.getOwnPropertyDescriptor(window, "visualViewport");
  Object.defineProperty(window, "visualViewport", { configurable: true, get: () => fake });

  // Прокрутка под контролем: `scrollY` читается, `scrollTo` пишет.
  yPos = 0;
  Object.defineProperty(window, "scrollY", { configurable: true, get: () => yPos });
  scrollToBefore = window.scrollTo;
  Object.defineProperty(window, "scrollTo", {
    configurable: true,
    value: (_x: number, y: number) => {
      yPos = y;
    },
  });

  document.documentElement.style.removeProperty("--dp-keyboard-inset");
  document.documentElement.style.removeProperty("--dp-vv-top");
  document.documentElement.style.removeProperty("--dp-bottom-reserve");
  host = document.createElement("div");
  document.body.append(host);
  root = createRoot(host);
});

afterEach(() => {
  act(() => root.unmount());
  host.remove();
  document.body.innerHTML = "";
  if (vvBefore === undefined) {
    delete (window as unknown as { visualViewport?: unknown }).visualViewport;
  } else {
    Object.defineProperty(window, "visualViewport", vvBefore);
  }
  Object.defineProperty(window, "scrollTo", { configurable: true, value: scrollToBefore });
  document.documentElement.style.removeProperty("--dp-keyboard-inset");
  document.documentElement.style.removeProperty("--dp-vv-top");
  document.documentElement.style.removeProperty("--dp-bottom-reserve");
});

describe("DEF-329: рост композера у низа не перекрывает последнее сообщение", () => {
  it("anchorWithGrowth: рост запаса двигает цель на ту же величину, сжатие — не двигает", () => {
    // Живой замер DEF-329: якорь 5759, `--dp-bottom-reserve` 62 → 150 (композер 62 → 150 px).
    expect(anchorWithGrowth(5759, 62, 150), "рост запаса 88 px → цель 5847").toBe(5847);
    expect(anchorWithGrowth(5759, 150, 62), "сжатие не тянет вверх").toBe(5759);
    expect(anchorWithGrowth(5759, 62, 62), "без роста — прежний якорь").toBe(5759);
    expect(anchorWithGrowth(5759, 62, 150) - 5759, "цель = якорь + рост запаса").toBe(150 - 62);
  });

  it("рост композера не перекрывает последнее сообщение: сторож ввода не отменяет пин", async () => {
    document.documentElement.style.setProperty("--dp-bottom-reserve", "62px");
    yPos = 1000;
    const field = render(createElement(FeedHarness));
    act(() => {
      field.focus();
    });
    // Якорь снят на фокусе: позиция человека и запас 62 px.
    expect(yPos).toBe(1000);

    // Ввод: композер растёт, `--dp-bottom-reserve` пишется кадром ПОСЛЕ input (useBottomReserve).
    act(() => {
      field.dispatchEvent(new Event("input", { bubbles: true }));
    });
    await act(async () => {
      await sleep(50);
      document.documentElement.style.setProperty("--dp-bottom-reserve", "150px");
      await sleep(300);
    });

    // Возврат якоря на 200-мс проверке идёт уже к НОВОМУ низу: 1000 + (150 − 62), а не к 1000.
    expect(yPos, "страница уехала за ростом запаса").toBe(1088);
    expect(yPos - 1000, "сдвиг равен росту запаса (пин к новому низу)").toBe(150 - 62);
  });
});

describe("DEF-324: шапка в visualViewport при открытой клавиатуре", () => {
  it("useKeyboardInset трекает offsetTop → --dp-vv-top; врезка клавиатуры от scroll не меняется", () => {
    render(createElement(FormHarness));
    expect(document.documentElement.style.getPropertyValue("--dp-vv-top"), "на старте 0").toBe(
      "0px",
    );

    // Клавиатура поднята: врезка — только по resize.
    act(() => {
      fake.height = window.innerHeight - 300;
      fake.dispatchEvent(new Event("resize"));
    });
    expect(document.documentElement.style.getPropertyValue("--dp-keyboard-inset")).toBe("300px");
    expect(document.documentElement.style.getPropertyValue("--dp-vv-top")).toBe("0px");

    // Панорама видимой области (DEF-302): offsetTop 297. Верх видимой области — 297px.
    act(() => {
      fake.offsetTop = 297;
      fake.dispatchEvent(new Event("scroll"));
    });
    expect(document.documentElement.style.getPropertyValue("--dp-vv-top")).toBe("297px");
    expect(
      document.documentElement.style.getPropertyValue("--dp-keyboard-inset"),
      "scroll пишет только верх, врезку не трогает (t14)",
    ).toBe("300px");

    // Клавиатура опущена: высота вернулась, панорамы нет — шапка снова у 0.
    act(() => {
      fake.height = window.innerHeight;
      fake.offsetTop = 0;
      fake.dispatchEvent(new Event("resize"));
    });
    expect(document.documentElement.style.getPropertyValue("--dp-vv-top")).toBe("0px");
    expect(document.documentElement.style.getPropertyValue("--dp-keyboard-inset")).toBe("0px");
  });

  it("шапка в visualViewport при открытой клавиатуре: top привязан к --dp-vv-top", () => {
    render(createElement(FormHarness));
    const css = readFileSync(join(import.meta.dirname, "../styles/app.css"), "utf8");
    const headerRule = /\.dp-head-session \{[^}]*\}/u.exec(css)?.[0] ?? "";
    expect(headerRule, "правило шапки сессии найдено").toContain("position: sticky");
    expect(headerRule, "top шапки сессии — от верха ВИДИМОЙ области").toContain(
      "top: var(--dp-vv-top, 0px)",
    );
    // Это правило позже и специфичнее (`<страница> .dp-head`) — top обязан быть и в нём.
    const pageHeaderRule =
      /\.dp-page-chats \.dp-head,\s*\.dp-page-session \.dp-head \{[^}]*\}/u.exec(css)?.[0] ?? "";
    expect(pageHeaderRule, "правило .dp-page-session .dp-head найдено").toContain(
      "position: sticky",
    );
    expect(pageHeaderRule, "и оно тоже привязано к --dp-vv-top").toContain(
      "top: var(--dp-vv-top, 0px)",
    );

    // Переменная приходит из хука (проверено выше): 0 без панорамы, offsetTop при панораме.
    // DEF-358: панорама без клавиатуры — это overscroll-bounce; клавиатура поднята, как в DEF-324.
    act(() => {
      fake.height = window.innerHeight - 300;
      fake.dispatchEvent(new Event("resize"));
    });
    act(() => {
      fake.offsetTop = 297;
      fake.dispatchEvent(new Event("scroll"));
    });
    expect(document.documentElement.style.getPropertyValue("--dp-vv-top")).toBe("297px");
  });

  it("при снятии хука переменная снимается (не течёт в следующий экран)", () => {
    render(createElement(FormHarness));
    // DEF-358: offsetTop — подлинная панорама только при клавиатуре (или щипке).
    act(() => {
      fake.height = window.innerHeight - 300;
      fake.dispatchEvent(new Event("resize"));
    });
    act(() => {
      fake.offsetTop = 297;
      fake.dispatchEvent(new Event("scroll"));
    });
    expect(document.documentElement.style.getPropertyValue("--dp-vv-top")).toBe("297px");
    act(() => root.unmount());
    expect(document.documentElement.style.getPropertyValue("--dp-vv-top")).toBe("");
    expect(document.documentElement.style.getPropertyValue("--dp-keyboard-inset")).toBe("");
    // root unmounted — afterEach вызовет unmount повторно; создаём пустой, чтобы не падал.
    root = createRoot(document.createElement("div"));
  });
});

describe("DEF-358: top-overscroll (rubber-band) не уводит шапку вниз", () => {
  it("отмотка к верху без клавиатуры → --dp-vv-top 0; клавиатура → offsetTop применён (DEF-324)", () => {
    render(createElement(FormHarness));

    // Владелец 28.12: отмотка к самому верху. Rubber-band на миг сдвигает видимую область
    // (offsetTop > 0), клавиатуры нет. Шапка обязана остаться у верха (--dp-vv-top = 0).
    act(() => {
      fake.offsetTop = 40;
      fake.dispatchEvent(new Event("scroll"));
    });
    expect(
      document.documentElement.style.getPropertyValue("--dp-vv-top"),
      "bounce 40 при закрытой клавиатуре",
    ).toBe("0px");

    act(() => {
      fake.offsetTop = 120;
      fake.dispatchEvent(new Event("scroll"));
    });
    expect(
      document.documentElement.style.getPropertyValue("--dp-vv-top"),
      "bounce 120 при закрытой клавиатуре",
    ).toBe("0px");

    // Клавиатура поднята — это уже подлинная панорама (DEF-324): offsetTop применён.
    act(() => {
      fake.height = window.innerHeight - 300;
      fake.dispatchEvent(new Event("resize"));
    });
    act(() => {
      fake.offsetTop = 297;
      fake.dispatchEvent(new Event("scroll"));
    });
    expect(
      document.documentElement.style.getPropertyValue("--dp-vv-top"),
      "клавиатура панорамирует → шапка у верха видимой области",
    ).toBe("297px");
  });

  it("клавиатура опущена — остаточный offsetTop (bounce) сбрасывает --dp-vv-top на 0", () => {
    render(createElement(FormHarness));
    act(() => {
      fake.height = window.innerHeight - 300;
      fake.dispatchEvent(new Event("resize"));
      fake.offsetTop = 297;
      fake.dispatchEvent(new Event("scroll"));
    });
    expect(document.documentElement.style.getPropertyValue("--dp-vv-top")).toBe("297px");

    // Клавиатура ушла: visualViewport.resize; offsetTop в этот миг ещё ненулевой (bounce).
    act(() => {
      fake.height = window.innerHeight;
      fake.dispatchEvent(new Event("resize"));
    });
    expect(
      document.documentElement.style.getPropertyValue("--dp-vv-top"),
      "после опускания клавиатуры шапка снова у верха",
    ).toBe("0px");
  });

  it("щипок (scale > 1): сдвиг видимой области — подлинная панорама, offsetTop применён", () => {
    render(createElement(FormHarness));
    act(() => {
      fake.scale = 2;
      fake.offsetTop = 60;
      fake.dispatchEvent(new Event("scroll"));
    });
    expect(
      document.documentElement.style.getPropertyValue("--dp-vv-top"),
      "при щипке шапка у верха ВИДИМОЙ области",
    ).toBe("60px");
  });
});
