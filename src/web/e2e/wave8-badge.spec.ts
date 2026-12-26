import { expect, test, type Page } from "@playwright/test";

// ВОЛНА 8, 5.2 (Badging API): число новых сообщений открытой сессии — на значке приложения.
// Новые пришли, пока человек читает выше → setAppBadge(число); вернулся к живому концу —
// clearAppBadge(). API может отсутствовать — молча. Push при закрытом приложении вырезан (X.6).
// Мутация: не звать setAppBadge / не снимать на нуле — тест обязан упасть.

type BadgeCalls = { set: number[]; clear: number };

async function stubBadge(page: Page): Promise<void> {
  await page.addInitScript(() => {
    const calls: BadgeCalls = { set: [], clear: 0 };
    Object.defineProperty(window, "wave8BadgeCalls", { configurable: true, value: calls });
    Object.defineProperty(navigator, "setAppBadge", {
      configurable: true,
      value: (count?: number) => {
        calls.set.push(typeof count === "number" ? count : -1);
        return Promise.resolve();
      },
    });
    Object.defineProperty(navigator, "clearAppBadge", {
      configurable: true,
      value: () => {
        calls.clear += 1;
        return Promise.resolve();
      },
    });
  });
}

test("5.2: новые сообщения выше низа — setAppBadge(число); возврат к низу — clearAppBadge", async ({
  page,
  request,
}) => {
  await stubBadge(page);
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      queue: "empty",
      question: "none",
      steady: false,
    },
  });
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-long-scroll");
  await expect(page.locator(".dp-feed li").last()).toBeVisible();
  await page.waitForTimeout(300);

  // Отъехали от живого конца (нижняя FAB видна).
  await page.evaluate(() => window.scrollTo(0, window.innerHeight * 2 + 100));
  const down = page.locator(".dp-tolast");
  await expect(down).toBeVisible();

  // Живой поток приносит новое, пока человек читает выше.
  const pushed = await request.post("/__mock/push", { data: { count: 1 } });
  expect(pushed.ok()).toBe(true);
  await expect(down.locator(".dp-tolast-badge")).toHaveText("1");
  await expect
    .poll(async () =>
      page.evaluate(
        () => (window as unknown as { wave8BadgeCalls: BadgeCalls }).wave8BadgeCalls.set,
      ),
    )
    .toContain(1);

  // Вернулся к живому концу — счёт 0, значок снят.
  const before = await page.evaluate(
    () => (window as unknown as { wave8BadgeCalls: BadgeCalls }).wave8BadgeCalls.clear,
  );
  await down.click();
  await expect
    .poll(
      async () =>
        page.evaluate(
          () => (window as unknown as { wave8BadgeCalls: BadgeCalls }).wave8BadgeCalls.clear,
        ),
      { message: "clearAppBadge вызван на нуле" },
    )
    .toBeGreaterThan(before);
});

test("5.2: уход с экрана сессии снимает значок (чужое число не висит)", async ({
  page,
  request,
}) => {
  await stubBadge(page);
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      queue: "empty",
      question: "none",
      steady: false,
    },
  });
  await page.goto("/?session=session-long-scroll");
  await expect(page.locator(".dp-feed li").last()).toBeVisible();
  await page.waitForTimeout(300);
  await page.evaluate(() => window.scrollTo(0, window.innerHeight * 2 + 100));
  await expect(page.locator(".dp-tolast")).toBeVisible();
  await request.post("/__mock/push", { data: { count: 1 } });
  await expect
    .poll(async () =>
      page.evaluate(
        () => (window as unknown as { wave8BadgeCalls: BadgeCalls }).wave8BadgeCalls.set,
      ),
    )
    .toContain(1);

  const before = await page.evaluate(
    () => (window as unknown as { wave8BadgeCalls: BadgeCalls }).wave8BadgeCalls.clear,
  );
  await page.getByRole("button", { name: "К списку сессий" }).click();
  await expect
    .poll(
      async () =>
        page.evaluate(
          () => (window as unknown as { wave8BadgeCalls: BadgeCalls }).wave8BadgeCalls.clear,
        ),
      { message: "уход с экрана — clearAppBadge" },
    )
    .toBeGreaterThan(before);
});
