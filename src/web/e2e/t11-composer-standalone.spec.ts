import { expect, test, type Page } from "@playwright/test";

// DEF-270 (приёмка владельца 12.12, кадр own-05): в УСТАНОВЛЕННОМ приложении (standalone, WebAPK,
// viewport-fit=cover) композер «болтался» с большим зазором над системной полосой.
//
// Причина (замер): `--dp-vv-inset` считался как `innerHeight − visualViewport.height`. В standalone
// `innerHeight` включает системную полосу снизу, а `visualViewport.height` — нет: разница 107–130 px
// проходила порог 120 и стек поднимался, будто открыта клавиатура. Теперь: (1) считаем от
// `clientHeight` (тот же layout-вьюпорт, что и vv) и (2) порог клавиатуры 200 px (полоса ≤130,
// клавиатура 250–350). Проверяем: системная полоса НЕ поднимает композер; safe-area применён РОВНО
// один раз; настоящая клавиатура по-прежнему поднимает; браузерный путь (safe-area 0) — flush.

type FakeViewport = EventTarget & {
  height: number;
  offsetTop: number;
  scale: number;
  pageTop: number;
};

/** Подставной `visualViewport` (как в w16-keyboard): настоящий read-only. */
async function installFakeViewport(page: Page): Promise<void> {
  await page.addInitScript(() => {
    const fake = new EventTarget() as EventTarget & {
      height: number;
      offsetTop: number;
      scale: number;
      pageTop: number;
    };
    fake.height = window.innerHeight;
    fake.offsetTop = 0;
    fake.scale = 1;
    fake.pageTop = 0;
    Object.defineProperty(window, "visualViewport", { configurable: true, get: () => fake });
    (window as unknown as { __vv: typeof fake }).__vv = fake;
  });
}

/** Разница между layout-вьюпортом и видимой областью: 130 — системная полоса, 300 — клавиатура. */
async function setVisibleInset(page: Page, px: number): Promise<void> {
  await page.evaluate((inset) => {
    const fake = (window as unknown as { __vv: FakeViewport }).__vv;
    fake.height = window.innerHeight - inset;
    fake.dispatchEvent(new Event("resize"));
  }, px);
}

async function shape(page: Page) {
  return page.evaluate(() => {
    const composer = document.querySelector(".dp-composer-chat") as HTMLElement | null;
    const bottom = document.querySelector(".dp-bottom") as HTMLElement | null;
    if (composer === null || bottom === null) throw new Error("композер/стек не найдены");
    const composerBox = composer.getBoundingClientRect();
    const stackBox = bottom.getBoundingClientRect();
    const rootStyle = getComputedStyle(document.documentElement);
    return {
      innerHeight: window.innerHeight,
      clientHeight: document.documentElement.clientHeight,
      vvHeight: Math.round(window.visualViewport?.height ?? -1),
      inset: rootStyle.getPropertyValue("--dp-vv-inset").trim(),
      keyboard: document.documentElement.getAttribute("data-keyboard"),
      safeBottom: getComputedStyle(bottom).paddingBottom,
      composerBottom: Math.round(composerBox.bottom),
      stackBottom: Math.round(stackBox.bottom),
      gapToViewport: Math.round(window.innerHeight - composerBox.bottom),
    };
  });
}

test.beforeEach(async ({ page, request }) => {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      queue: "empty",
      question: "none",
      task: "ok",
    },
  });
  await page.setViewportSize({ width: 360, height: 800 });
  await installFakeViewport(page);
});

test("DEF-270: системная полоса standalone НЕ поднимает композер — safe-area ровно один раз", async ({
  page,
  context,
}) => {
  // Standalone-подпись системной полосы: безопасная зона снизу 48 px.
  const cdp = await context.newCDPSession(page);
  await cdp.send("Emulation.setSafeAreaInsetsOverride", {
    insets: { top: 0, left: 0, bottom: 48, right: 0 },
  });

  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-composer-chat")).toBeVisible();

  // Системная полоса: видимая область меньше layout-вьюпорта на 130 px.
  await setVisibleInset(page, 130);
  await page.waitForTimeout(250);

  const m = await shape(page);
  // Стек не поднят: 130 px — системная полоса, а не клавиатура.
  expect(m.inset, "системная полоса не должна становиться врезкой клавиатуры").toBe("0px");
  expect(m.keyboard, "признак клавиатуры выключен").toBe("off");
  // Safe-area применён РОВНО один раз: зазор под композером = 48, не 48+130.
  expect(m.safeBottom, "safe-area считается один раз").toBe("48px");
  expect(m.gapToViewport, "зазор = одна безопасная зона").toBe(48);
  expect(m.stackBottom, "стек приклеен к низу вьюпорта").toBe(m.innerHeight);
});

test("DEF-270: настоящая клавиатура по-прежнему поднимает композер", async ({ page, context }) => {
  const cdp = await context.newCDPSession(page);
  await cdp.send("Emulation.setSafeAreaInsetsOverride", {
    insets: { top: 0, left: 0, bottom: 48, right: 0 },
  });

  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-composer-chat")).toBeVisible();

  await setVisibleInset(page, 300);
  // DEF-297: своя кривая подъёма — 300 мс, ждём конец (раньше врезка ставилась мгновенно).
  await page.waitForTimeout(400);

  const m = await shape(page);
  expect(m.inset).toBe("300px");
  expect(m.keyboard).toBe("on");
  // Клавиатура + одна безопасная зона, без двойного счёта.
  expect(m.gapToViewport).toBe(348);
});

test("DEF-270: браузерный путь без safe-area — композер flush к низу", async ({ page }) => {
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-composer-chat")).toBeVisible();
  await page.waitForTimeout(200);

  const m = await shape(page);
  expect(m.inset).toBe("0px");
  expect(m.gapToViewport, "браузер: композер у низа (±1 px на границу)").toBeLessThanOrEqual(1);
});
