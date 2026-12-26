import { expect, test, type APIRequestContext } from "@playwright/test";

// DEF-316 (живая находка владельца 15.12 ~16:08, тёмная тема, 320 CSS): markdown-таблица в
// ответе агента была ШИРЕ пузыря и экрана, колонки обрезались, горизонтальной прокрутки внутри
// пузыря не было.
//
// Причина (замер до правки, 320): `.dp-md` с таблицей наследовал D16 `width: 60ch` = 485 px, а
// пузырь был 288; `.dp-table-wrap { max-width:100% }` считал 100% от 485 и scrollWidth == clientWidth
// (485) — прокрутки нет; страница режется `.dp-page-session { overflow-x: clip }`.
// Правка: реплике С ТАБЛИЦЕЙ — width:100% (ширина пузыря), max-width:none остаётся; текст-дети
// держат 60ch. Ширина пузыря/колонки (DEF-294) не менялась; вид таблицы — прежние токены.
//
// Named-норма для мутации «убрать overflow-x обёртки» и «вернуть .dp-md width:60ch при таблице».

const BASE = {
  authed: true,
  lang: "ru",
  list: "ok",
  pair: "ok",
  question: "none",
  answer: "ok",
  cancel: "ok",
  task: "ok",
  newtask: "ok",
  stop: "stopped",
  queue: "ok",
  remove: "ok",
  spaces: "on",
  liveRunning: true,
  steady: false,
  listLive: "ok",
  photoFeed: "none",
  attachment: "ok",
  steer: "ok",
  edit: "ok",
  rename: "ok",
  wrename: "ok",
} as const;

async function scenario(
  request: APIRequestContext,
  extra: Record<string, unknown> = {},
): Promise<void> {
  const response = await request.post("/__mock/scenario", { data: { ...BASE, ...extra } });
  expect(response.ok(), "сценарий стенда применён").toBe(true);
  await request.post("/__mock/s3-reset", { data: {} });
}

test.beforeEach(async ({ request }) => {
  await scenario(request);
});

/** Горизонтальный СВАЙП пальцем по обёртке (CDP touch): обёртка едет вправо, окно — нет. */
async function swipeLeft(
  page: import("@playwright/test").Page,
  context: import("@playwright/test").BrowserContext,
  box: { x: number; y: number; width: number; height: number },
): Promise<void> {
  const client = await context.newCDPSession(page);
  const y = Math.round(box.y + Math.min(box.height / 2, 30));
  const start = Math.round(box.x + box.width - 12);
  const delta = Math.round(Math.min(140, box.width - 24));
  await client.send("Input.dispatchTouchEvent", {
    type: "touchStart",
    touchPoints: [{ x: start, y, id: 1 }],
  });
  for (let step = 1; step <= 8; step += 1) {
    await client.send("Input.dispatchTouchEvent", {
      type: "touchMove",
      touchPoints: [{ x: start - (delta * step) / 8, y, id: 1 }],
    });
    await page.waitForTimeout(20);
  }
  await page.waitForTimeout(50);
  await client.send("Input.dispatchTouchEvent", { type: "touchEnd", touchPoints: [] });
}

for (const width of [320, 360] as const) {
  test(`DEF-316: широкая markdown-таблица в ответе агента скроллится ВНУТРИ пузыря (${width})`, async ({
    browser,
  }) => {
    const context = await browser.newContext({
      viewport: { width, height: 800 },
      hasTouch: true,
    });
    const page = await context.newPage();
    await page.goto("/?session=session-markdown");

    // T_WIDE: 6 столбцов, длинные ячейки (фикстура MD_TABLES, первая таблица отчёта).
    const wrap = page.locator(".dp-msg.dp-agent .dp-table-wrap").filter({ hasText: "Кто" }).first();
    await expect(wrap).toBeVisible();
    const table = wrap.locator("table");
    await expect(table).toBeVisible();
    const info = await wrap.evaluate((wrapper) => {
      const tab = wrapper.querySelector("table") as HTMLElement;
      const msg = wrapper.closest(".dp-msg") as HTMLElement;
      const feed = document.querySelector(".dp-feed") as HTMLElement;
      const feedStyle = getComputedStyle(feed);
      const contentWidth =
        feed.clientWidth -
        parseFloat(feedStyle.paddingLeft || "0") -
        parseFloat(feedStyle.paddingRight || "0");
      const msgRect = msg.getBoundingClientRect();
      const feedRect = feed.getBoundingClientRect();
      return {
        pageScrollWidth: document.documentElement.scrollWidth,
        innerWidth: window.innerWidth,
        wrapClientWidth: wrapper.clientWidth,
        wrapScrollWidth: wrapper.scrollWidth,
        wrapOverflowX: getComputedStyle(wrapper).overflowX,
        tableWidth: Math.round(tab.getBoundingClientRect().width),
        columns: tab.querySelectorAll("thead th").length,
        msgWidth: Math.round(msgRect.width),
        msgLeft: msgRect.left,
        msgRight: msgRect.right,
        feedLeft: feedRect.left,
        feedRight: feedRect.right,
        feedContentWidth: contentWidth,
      };
    });

    expect(info.columns, "широкая таблица — 3+ колонки").toBeGreaterThanOrEqual(3);
    expect(info.pageScrollWidth, "страница горизонтально не распирается").toBeLessThanOrEqual(
      info.innerWidth,
    );
    expect(info.msgWidth, "пузырь ≤ колонки ленты (доступной ширины)").toBeLessThanOrEqual(
      info.feedContentWidth + 1,
    );
    expect(info.msgLeft, "пузырь не левее ленты").toBeGreaterThanOrEqual(info.feedLeft - 1);
    expect(info.msgRight, "пузырь не правее ленты").toBeLessThanOrEqual(info.feedRight + 1);
    expect(info.wrapScrollWidth, "обёртка прокручивается внутри").toBeGreaterThan(
      info.wrapClientWidth,
    );
    expect(info.wrapOverflowX, "прокрутка — свойство обёртки").toBe("auto");
    expect(info.tableWidth, "широкое содержимое — сама таблица").toBeGreaterThan(
      info.wrapClientWidth,
    );

    await wrap.scrollIntoViewIfNeeded();
    const box = (await wrap.boundingBox())!;
    await swipeLeft(page, context, box);
    await expect
      .poll(() => wrap.evaluate((node) => (node as HTMLElement).scrollLeft))
      .toBeGreaterThan(0);
    const after = await page.evaluate(() => ({
      windowScrollX: window.scrollX,
      pageScrollWidth: document.documentElement.scrollWidth,
      innerWidth: window.innerWidth,
    }));
    expect(after.windowScrollX, "свайп таблицы не двигает страницу вбок").toBe(0);
    expect(after.pageScrollWidth, "после свайпа страница всё ещё одномерна").toBeLessThanOrEqual(
      after.innerWidth,
    );

    await context.close();
  });
}
