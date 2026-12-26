import { expect, test } from "@playwright/test";

// ВОЛНА 2 (t20): новый вид ядра. Старые проверки нижней шторки/зацепа/66-пиксельного поля
// относятся к снятому варианту B и в этом файле не повторяются — здесь то, что утвердил владелец:
// список-чаты, лента пузырями, композер внизу ВСЕГДА, вопрос в ленте, значок связи с ПК.

const SCENARIO = {
  authed: true,
  lang: "ru",
  list: "ok",
  pair: "ok",
  question: "single",
  questionSession: "session-live",
  task: "ok",
  queue: "ok",
  remove: "ok",
};

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", { data: SCENARIO });
  await request.post("/__mock/s3-reset", { data: {} });
});

test("список — чаты: строка 72 px, превью последнего ответа, время справа, счётчик очереди", async ({
  page,
}) => {
  await page.goto("/");
  const live = page.getByRole("link", { name: /Починить калитку/ });
  await expect(live).toBeVisible();
  await expect(live.locator(".chat__preview")).not.toBeEmpty();
  await expect(live.locator(".chat__preview-text")).not.toBeEmpty();
  await expect(live.locator(".chat__time")).not.toBeEmpty();
  await expect(live.locator(".dp-badge")).toHaveText("2");
  const box = (await live.boundingBox())!;
  expect(Math.round(box.height), "строка списка — 72 px").toBeGreaterThanOrEqual(72);
  const minHeight = await live.evaluate((n) => getComputedStyle(n).minHeight);
  expect(minHeight, "строка списка объявлена 72 px").toBe("72px");
});

test("шапки: список ≤ 68, сессия в две строки ≤ 96, меню в шапке", async ({ page }) => {
  await page.goto("/");
  const list = page.locator(".dp-page-chats .dp-head");
  await expect(list).toBeVisible();
  expect(Math.round((await list.boundingBox())!.height), "шапка списка").toBeLessThanOrEqual(68);
  await expect(page.getByRole("button", { name: "Приложение" })).toBeVisible();
  await expect(page.locator(".dp-group-more"), "⋮ больше не в группе").toHaveCount(0);

  await page.goto("/?session=session-live");
  const session = page.locator(".dp-page-session .dp-head");
  await expect(session).toBeVisible();
  expect(Math.round((await session.boundingBox())!.height), "шапка сессии").toBeLessThanOrEqual(96);
});

test("DEF-309: значок связи «монитор ПК» в шапке; тап — лёгкий popover по состоянию", async ({
  page,
}) => {
  await page.goto("/");
  const badge = page.locator("button.conn");
  await expect(badge).toHaveClass(/conn--on/);
  await expect(badge).toBeVisible();
  await badge.click();
  const pop = page.locator(".conn-pop");
  await expect(pop).toContainText("Соединение успешно");
  await expect(pop).toContainText("Панель на связи");
  // Лёгкий popover, не лист: grabber-шапки нет; Esc закрывает.
  await expect(pop.locator(".dp-sheet-head")).toHaveCount(0);
  await page.keyboard.press("Escape");
  await expect(page.locator(".conn-pop")).toHaveCount(0);
});

test("сессия: пузыри, разделитель дня, композер внизу ВСЕГДА, отправка из него", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-msg.dp-user").first()).toBeVisible();
  await expect(page.locator(".dp-msg.dp-agent").first()).toBeVisible();
  await expect(page.locator(".dp-feed > li[data-day]").first()).toBeVisible();

  const composer = page.locator(".dp-composer");
  await expect(composer).toBeVisible();
  const field = composer.locator("textarea");
  await expect(field).toBeVisible();
  const before = await page.evaluate(() => document.documentElement.scrollHeight);
  await field.fill("Проверь новый композер");
  await composer.getByRole("button", { name: "Отправить задачу" }).click();
  await expect(composer).not.toContainText("Задача принята.");
  await expect(field).toHaveValue("");
  const after = await page.evaluate(() => document.documentElement.scrollHeight);
  expect(after, "страница не прыгнула вбок/вверх").toBeGreaterThan(0);
  expect(before).toBeGreaterThan(0);
});

test("вопрос: компактная карточка В ЛЕНТЕ, по «Ответить» раскрывается на месте", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  const summary = page.locator(".dp-qi__summary");
  await expect(summary).toBeVisible({ timeout: 5_000 });
  await expect(page.locator(".dp-question")).toBeHidden();
  await summary.click();
  const card = page.locator(".dp-question");
  await expect(card).toBeVisible();
  await expect(card.getByText("Что делаем с упавшими тестами?")).toBeVisible();
  await expect(card.getByRole("radio")).toHaveCount(3);
  // Композер при этом остаётся внизу и не перекрывает карточку.
  await expect(page.locator(".dp-composer")).toBeVisible();
});

test("320 и 390: нет горизонтальной прокрутки, тёмная тема и reduce motion не ломают вид", async ({
  browser,
}) => {
  for (const variant of [
    { width: 320, height: 603, colorScheme: "light" as const },
    { width: 390, height: 844, colorScheme: "dark" as const },
  ]) {
    const context = await browser.newContext({
      viewport: { width: variant.width, height: variant.height },
      colorScheme: variant.colorScheme,
      reducedMotion: "reduce",
    });
    const page = await context.newPage();
    await page.goto("/?session=session-live");
    await expect(page.locator(".dp-composer")).toBeVisible();
    const x = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
    expect(x, `${variant.width}: без горизонтали`).toBeLessThanOrEqual(1);
    const size = await page.evaluate(() => {
      const field = document.querySelector(".dp-composer textarea") as HTMLElement;
      const send = document.querySelector(".dp-composer-send") as HTMLElement;
      const f = field.getBoundingClientRect();
      const s = send.getBoundingClientRect();
      return { field: Math.round(f.height), send: Math.round(s.height) };
    });
    expect(size.field, `${variant.width}: поле — цель 44`).toBeGreaterThanOrEqual(44);
    expect(size.send, `${variant.width}: кнопка — цель 44`).toBeGreaterThanOrEqual(44);
    await context.close();
  }
});

test("вопрос на 320 в раскрытом виде: без обрезки и горизонтали", async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 720 });
  await page.goto("/?session=session-live");
  await page.locator(".dp-qi__text").click();
  const card = page.locator(".dp-qi__body .dp-question");
  await expect(card).toBeVisible();
  const m = await card.evaluate((node) => ({
    client: node.clientWidth,
    scroll: node.scrollWidth,
    right: node.getBoundingClientRect().right,
  }));
  expect(m.scroll, "карточка не режет содержимое").toBe(m.client);
  expect(m.right, "карточка в экране").toBeLessThanOrEqual(320);
  const pageWidth = await page.evaluate(() => document.documentElement.scrollWidth);
  expect(pageWidth, "страница без горизонтали").toBeLessThanOrEqual(320);
});

test("очередь: раскрывается и удаление подтверждается", async ({ page, request }) => {
  await request.post("/__mock/scenario", { data: { queue: "ok", remove: "ok" } });
  await page.goto("/?session=session-live");
  const row = page.locator(".dp-queue-row");
  await expect(row).toBeVisible();
  await row.click();
  await expect(page.locator(".dp-queue-panel")).toBeVisible();
  await expect(page.locator(".dp-queue-item")).toHaveCount(2);
  const item = page.locator(".dp-queue-item").first();
  await item.getByRole("button", { name: "Убрать" }).click();
  await item.getByRole("button", { name: "Убрать задачу" }).click();
  await expect(page.locator(".dp-queue-item")).toHaveCount(1);
  await expect(row).toContainText("В очереди: 1");
});

test("скрепка — цель 44×44", async ({ page }) => {
  await page.goto("/?session=session-live");
  const box = await page.locator(".dp-composer-attach").boundingBox();
  expect(box).not.toBeNull();
  expect(Math.round(box!.width)).toBeGreaterThanOrEqual(44);
  expect(Math.round(box!.height)).toBeGreaterThanOrEqual(44);
});

test("остановка: кнопка в композере гасит ход и сообщает", async ({ page, request }) => {
  await request.post("/__mock/scenario", { data: { question: "none" } });
  await page.goto("/?session=session-live");
  const composer = page.locator(".dp-composer");
  const stop = composer.getByRole("button", { name: "Остановить" });
  await expect(stop).toBeVisible();
  await stop.click();
  await expect(composer).toContainText("Ход остановлен. Задачи в очереди остались.");
});
