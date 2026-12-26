import { expect, test, type Page } from "@playwright/test";

// DEF-309 (волна 7): ЕДИНОЕ состояние соединения L1 × L2.
//   * «мобильная сеть» (navigator.onLine = true, панель недоступна) — это PANEL_LOST (янтарный),
//     а НЕ зелёный ONLINE: сеть устройства ≠ панель достижима (корень DEF-309);
//   * OFFLINE (авиарежим) — красный слэш сразу; сеть вернулась — проба и ONLINE;
//   * PROBING — пульс, пока проба не ответила;
//   * один значок: старых плашек «Нет связи»/«Повторить» и «Переподключиться» в шапке нет;
//   * тап — лёгкий popover БЕЗ grabber, текст по состоянию + последнее соединение.

type Scenario = {
  post: (url: string, options: { data: Record<string, unknown> }) => Promise<unknown>;
};

async function scenario(request: Scenario, health = "ok"): Promise<void> {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "none",
      queue: "ok",
      health,
    },
  });
}

test.beforeEach(async ({ request }) => {
  await scenario(request);
});

test.afterEach(async ({ request }) => {
  // Стенд один на весь прогон: не наследуем «упавшую панель» следующим спекам.
  await scenario(request);
});

async function waitOnline(page: Page): Promise<void> {
  await expect(page.locator("button.conn")).toHaveClass(/conn--on/, { timeout: 10_000 });
}

test("DEF-309: мобильная сеть (onLine=true, панель недоступна) = PANEL_LOST, не зелёный", async ({
  page,
  request,
}) => {
  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  await waitOnline(page);
  // Успешная проба записала «последнее соединение» — его покажет popover.
  await expect
    .poll(async () =>
      page.evaluate(() => window.localStorage.getItem("dsh.phone.lastConnectedAt") ?? ""),
    )
    .not.toBe("");

  // Сеть устройства ЕСТЬ (onLine=true), панель перестала отвечать — ровно «мобильная сеть вне дома».
  await scenario(request, "down");
  expect(await page.evaluate(() => navigator.onLine)).toBe(true);
  await expect(page.locator("button.conn"), "после 2 провалов подряд — PANEL_LOST").toHaveClass(
    /conn--lost/,
    { timeout: 20_000 },
  );
  await expect(page.locator("button.conn")).not.toHaveClass(/conn--on/);
  expect(await page.evaluate(() => navigator.onLine), "сеть устройства не пропадала").toBe(true);

  // Один индикатор — значок. Плашек и кнопок повторения больше нет.
  await expect(page.locator(".dp-offline-bar")).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Повторить" })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Переподключиться" })).toHaveCount(0);
  await expect(page.locator("button.conn")).toHaveAttribute("aria-label", "Панель недоступна");

  // Тап — лёгкий popover по состоянию (без grabber и без листа).
  await page.locator("button.conn").click();
  const pop = page.locator(".conn-pop");
  await expect(pop).toBeVisible();
  await expect(pop).toContainText("Панель недоступна");
  await expect(pop).toContainText("Сеть есть, но панель не отвечает");
  await expect(pop).toContainText("Последнее соединение");
  // DEF-317: «Работаю из кэша» (первое лицо) заменено на безличное «Данные из кэша».
  await expect(pop).toContainText("Данные из кэша");
  await expect(pop).not.toContainText("Работаю из кэша");
  await expect(pop.locator(".conn-pop-meta b")).not.toBeEmpty();
  await expect(page.locator(".dp-connection-sheet")).toHaveCount(0);

  // Панель вернулась — одного успеха достаточно; focus даёт мгновенную пробу (без ожидания таймера).
  await scenario(request, "ok");
  await page.evaluate(() => window.dispatchEvent(new Event("focus")));
  await waitOnline(page);
  await expect(page.locator("button.conn")).toHaveAttribute("aria-label", "Соединение успешно");
});

test("DEF-309: ONLINE popover — «Соединение успешно», последний отклик; Esc закрывает и возвращает фокус", async ({
  page,
}) => {
  await page.goto("/");
  await waitOnline(page);
  const badge = page.locator("button.conn");
  await expect(badge).toHaveAttribute("aria-label", "Соединение успешно");
  await badge.click();
  const pop = page.locator(".conn-pop");
  await expect(pop).toContainText("Соединение успешно");
  await expect(pop).toContainText("Панель на связи, данные обновляются в реальном времени");
  await expect(pop).toContainText("Последний отклик");
  await expect(pop.locator(".conn-pop-meta b")).toHaveText("только что");

  await page.keyboard.press("Escape");
  await expect(pop).toHaveCount(0);
  await expect(badge, "фокус вернулся на значок").toBeFocused();
});

test("DEF-309: OFFLINE (авиарежим) — красный слэш сразу, без сети; сеть вернулась — ONLINE", async ({
  page,
  context,
}) => {
  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  await waitOnline(page);

  const started = Date.now();
  await context.setOffline(true);
  await expect(page.locator("button.conn")).toHaveClass(/conn--off/, { timeout: 1_000 });
  expect(Date.now() - started, "красный значок — сразу, без гистерезиса").toBeLessThan(600);
  await expect(page.locator("button.conn")).toHaveAttribute("aria-label", "Нет сети");

  // У офлайна свой текст, а не «панель недоступна»; последнее соединение известно.
  await page.locator("button.conn").click();
  const pop = page.locator(".conn-pop");
  await expect(pop).toContainText("Нет сети");
  await expect(pop).toContainText("Данные из кэша");
  await expect(pop).toContainText("Последнее соединение");

  // Сеть вернулась — L1 есть, панель отвечает → снова ONLINE (без кнопки «Повторить»).
  await context.setOffline(false);
  await expect(page.locator("button.conn")).toHaveClass(/conn--on/, { timeout: 10_000 });
  await expect(page.getByRole("button", { name: "Повторить" })).toHaveCount(0);
});

test("DEF-309: PROBING — пульс, пока проба панели не ответила", async ({ page, request }) => {
  await scenario(request, "slow");
  await page.goto("/");
  await expect(page.locator("button.conn")).toHaveClass(/conn--probe/, { timeout: 2_000 });
  await expect(page.locator("button.conn .conn-badge")).toHaveCount(0);
  await expect(page.locator("button.conn")).toHaveAttribute("aria-label", "Проверка соединения…");
  // DEF-317: тело PROBING — простое, без техжаргона; показываем, пока проба не ответила.
  await page.locator("button.conn").click();
  const probingPop = page.locator(".conn-pop-body");
  await expect(probingPop, "тело PROBING — простое").toHaveText(
    "Проверка связи с панелью. Обычно занимает несколько секунд.",
  );
  await expect(probingPop).not.toContainText("гистерезис");
  await page.keyboard.press("Escape");
  await expect(page.locator("button.conn")).toHaveClass(/conn--on/, { timeout: 10_000 });
});

test("DEF-309: сессия без сети — один значок, «Связь с панелью оборвалась» и «Переподключиться» убраны", async ({
  page,
  context,
  request,
}) => {
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
  await waitOnline(page);

  await context.setOffline(true);
  await expect(page.locator("button.conn")).toHaveClass(/conn--off/, { timeout: 1_000 });
  await expect(page.locator(".dp-offline-bar")).toHaveCount(0);

  await context.setOffline(false);
  await waitOnline(page);

  // Живой поток оборвался при ДОСТУПНОЙ панели (L3/поток, не связь): значок остаётся зелёным,
  // отдельной строки связи и кнопки «Переподключиться» в шапке нет — поток повторяет сам.
  const cut = await request.post("/__mock/cut-live");
  expect((await cut.json()) as { cut?: number }).toHaveProperty("cut");
  await page.waitForTimeout(1_500);
  await expect(page.locator("button.conn")).toHaveClass(/conn--on/);
  await expect(page.locator(".dp-head > .dp-status")).toHaveCount(0);
  await expect(page.locator(".dp-head .dp-reconnect")).toHaveCount(0);
});
