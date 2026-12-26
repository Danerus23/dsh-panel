import { expect, test, type Page } from "@playwright/test";

// DEF-289: карточка «Ждут ответа» уезжала ЛЕВЫМ краем за экран (живая приёмка 13.12 ~22:41:
// заголовок и левый край обрезаны, правый край ~82 % ширины). Причина: панель привязана к
// колокольчику (`right: 0`), а правее колокольчика стоит меню ⋮ — на 360 px правый край
// карточки = 302, ширина 320 → левый −18. Клампа не было. Правка — кламп по визуальному окну
// (`visualViewport`: WebAPK/зум) с ужатием ширины, если окно уже карточки.

type Shape = {
  inner: number;
  vv: { width: number; offsetLeft: number } | null;
  bellRight: number;
  left: number;
  right: number;
  width: number;
};

async function openBell(page: Page): Promise<void> {
  await page.goto("/");
  const bell = page.getByRole("button", { name: "Ждут ответа: 1" });
  await expect(bell).toBeVisible();
  await bell.click();
  await expect(page.locator("#dp-waiting-panel")).toBeVisible();
}

async function shape(page: Page): Promise<Shape> {
  return page.evaluate(() => {
    const bell = document.querySelector(".dp-waiting-button") as HTMLElement;
    const panel = document.querySelector("#dp-waiting-panel") as HTMLElement;
    const b = bell.getBoundingClientRect();
    const p = panel.getBoundingClientRect();
    const vv = window.visualViewport;
    return {
      inner: window.innerWidth,
      vv: vv === null ? null : { width: vv.width, offsetLeft: vv.offsetLeft },
      bellRight: b.right,
      left: p.left,
      right: p.right,
      width: p.width,
    };
  });
}

/** Подставной `visualViewport`: настоящий read-only, окно задаёт проверка (как def288). */
async function installFakeViewport(page: Page, width: number, offsetLeft: number): Promise<void> {
  await page.addInitScript(
    ({ width: w, offsetLeft: off }) => {
      const fake = new EventTarget() as EventTarget & {
        width: number;
        height: number;
        offsetLeft: number;
        offsetTop: number;
        scale: number;
        pageLeft: number;
        pageTop: number;
      };
      fake.width = w;
      fake.height = window.innerHeight;
      fake.offsetLeft = off;
      fake.offsetTop = 0;
      fake.scale = 1;
      fake.pageLeft = off;
      fake.pageTop = 0;
      Object.defineProperty(window, "visualViewport", { configurable: true, get: () => fake });
    },
    { width, offsetLeft },
  );
}

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "single",
      questionSession: "session-live",
    },
  });
});

test("DEF-289: карточка «Ждут ответа» целиком в экране — 360, 390, 768", async ({ page }) => {
  for (const [width, height] of [
    [360, 800],
    [390, 844],
    [768, 1024],
  ] as Array<[number, number]>) {
    await page.setViewportSize({ width, height });
    await openBell(page);
    const s = await shape(page);

    expect(s.left, `${width}: левый край в экране`).toBeGreaterThanOrEqual(8 - 1);
    expect(s.right, `${width}: правый край в экране`).toBeLessThanOrEqual(width - 8 + 1);
    expect(s.width, `${width}: ширина не больше CSS-предела`).toBeLessThanOrEqual(321);

    if (s.bellRight - s.width >= 8) {
      // Влезает — правый край под колокольчиком.
      expect(
        Math.abs(s.right - s.bellRight),
        `${width}: правый край у колокольчика`,
      ).toBeLessThanOrEqual(1.5);
    } else {
      // Не влезает — прижата к левому краю, но всё ещё пересекается с колокольчиком.
      expect(Math.abs(s.left - 8), `${width}: прижата к левому краю`).toBeLessThanOrEqual(1.5);
      expect(s.right, `${width}: карточка под колокольчиком`).toBeGreaterThanOrEqual(
        s.bellRight - 1,
      );
    }

    await page.keyboard.press("Escape");
    await expect(page.locator("#dp-waiting-panel")).toHaveCount(0);
  }
});

test("DEF-289: WebAPK/зум — кламп по visualViewport, а не по layout", async ({ page }) => {
  // Окно уже страницы и сдвинуто вправо (как при зуме/врезке WebAPK): layout 360, vv 280 @ 40.
  await installFakeViewport(page, 280, 40);
  await page.setViewportSize({ width: 360, height: 800 });
  await openBell(page);

  const s = await shape(page);
  expect(s.vv, "подставной vv виден продукту").not.toBeNull();
  expect(s.left, "левый край внутри ВИЗУАЛЬНОГО окна").toBeGreaterThanOrEqual(40 + 8 - 1.5);
  expect(s.right, "правый край внутри ВИЗУАЛЬНОГО окна").toBeLessThanOrEqual(40 + 280 - 8 + 1.5);
  // Окно (280) уже карточки (320) — ширина ужата, иначе клампа не существует.
  expect(s.width, "ширина ужата до окна").toBeLessThanOrEqual(280 - 16 + 1.5);
});

test("DEF-289: resize после открытия держит карточку в экране", async ({ page }) => {
  await page.setViewportSize({ width: 360, height: 800 });
  await openBell(page);

  await page.setViewportSize({ width: 320, height: 640 });
  await expect
    .poll(async () => (await shape(page)).left, { message: "после сужения — левый край в экране" })
    .toBeGreaterThanOrEqual(8 - 1.5);
  const s = await shape(page);
  expect(s.right, "правый край в экране").toBeLessThanOrEqual(320 - 8 + 1.5);
});

test("DEF-289: закрытие — Esc, тап вне и повторный тап по колокольчику", async ({ page }) => {
  const bell = page.getByRole("button", { name: "Ждут ответа: 1" });
  await openBell(page);

  // Esc закрывает и возвращает фокус на колокольчик.
  await page.keyboard.press("Escape");
  await expect(page.locator("#dp-waiting-panel")).toHaveCount(0);
  await expect(bell).toBeFocused();

  // Повторный тап по колокольчику закрывает (aria-expanded честно врёт/не врёт).
  await bell.click();
  await expect(page.locator("#dp-waiting-panel")).toBeVisible();
  await bell.click();
  await expect(page.locator("#dp-waiting-panel")).toHaveCount(0);

  // Тап вне панели закрывает; фокус не крадётся.
  await bell.click();
  await expect(page.locator("#dp-waiting-panel")).toBeVisible();
  await page.locator("h1").click();
  await expect(page.locator("#dp-waiting-panel")).toHaveCount(0);
});

test("DEF-289: содержимое не регрессировало — заголовок и строка сессии", async ({ page }) => {
  await openBell(page);
  const panel = page.locator("#dp-waiting-panel");
  await expect(panel.getByRole("heading", { name: "Ждут ответа" })).toBeVisible();
  await expect(panel.getByRole("link")).toContainText("Починить калитку");
  await expect(panel.getByRole("link")).toHaveAttribute("href", "/?session=session-live");
});
