import { expect, test, type APIRequestContext } from "@playwright/test";

// DEF-318 (живое замечание владельца 15.12 ~16:2x): при возврате из сессии в список на секунду
// появлялся текст бейджа копии («Данные на HH:MM»), будто офлайн. Причина: useSessions/useLive
// сначала отдают кэш (cachedAt≠null), затем online-ответ обнуляет cachedAt; гейт был только
// `cachedAt !== null`. Владелец: бейдж копии — ТОЛЬКО вне ONLINE (PANEL_LOST/OFFLINE).
// Здесь и проверяем: online — ни одного кадра с бейджем; panel-lost — бейдж есть с cachedAt.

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
  health: "ok",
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

test.afterEach(async ({ request }) => {
  await scenario(request);
});

/** Покадровый сторож: попал ли `.dp-copy-badge` в DOM хотя бы на один кадр. */
async function watchBadge(page: import("@playwright/test").Page): Promise<void> {
  await page.evaluate(() => {
    const w = window as unknown as { __badgeFrames: string[] };
    w.__badgeFrames = [];
    const tick = () => {
      if (document.querySelector(".dp-copy-badge") !== null) {
        w.__badgeFrames.push(location.pathname + location.search);
      }
      requestAnimationFrame(tick);
    };
    requestAnimationFrame(tick);
  });
}

async function badgeFrames(page: import("@playwright/test").Page): Promise<string[]> {
  return page.evaluate(() => (window as unknown as { __badgeFrames: string[] }).__badgeFrames);
}

test("DEF-318: онлайн вход в сессию → назад в список → бейджа копии нет ни в один кадр", async ({
  page,
}) => {
  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  await expect(page.locator(".conn--on")).toBeVisible({ timeout: 20_000 });
  await expect
    .poll(async () => page.evaluate(() => localStorage.getItem("dsh.phone.cache.list") !== null))
    .toBe(true);

  // Замедляем online-ответ списка: на реальной сети первый кадр из кэша живёт дольше тика;
  // без задержки локальный ответ успевает до кадра и старый баг не воспроизводится.
  await page.route("**/api/phone/sessions**", async (route) => {
    await new Promise((resolve) => setTimeout(resolve, 500));
    await route.continue();
  });

  await watchBadge(page);

  // 1) Онлайн-вход в сессию: кэш сессии тоже cache-first — бейджа быть не должно.
  await page.locator(".dp-row.chat").first().click();
  await expect(page).toHaveURL(/session=/u);
  await expect(page.locator(".dp-head-session h1")).toBeVisible();
  await expect(page.locator(".dp-copy-badge")).toHaveCount(0);
  await expect
    .poll(async () =>
      page.evaluate(() =>
        Object.keys(localStorage).some((key) => key.startsWith("dsh.phone.cache.session.")),
      ),
    )
    .toBe(true);
  await page.waitForTimeout(1000);
  await expect(page.locator(".dp-copy-badge")).toHaveCount(0);

  // 2) Назад в список: именно здесь cachedAt на первом кадре мигал бейджем до online-ответа.
  await page.locator(".dp-head-back").click();
  await expect(page).toHaveURL(/\/$/u);
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  await expect(page.locator(".dp-copy-badge"), "сразу после навигации").toHaveCount(0);
  await page.waitForTimeout(1000);
  await expect(page.locator(".dp-copy-badge"), "через 1 с").toHaveCount(0);

  // 3) Второй онлайн-вход в ту же сессию — кэш сессии уже есть (cachedAt≠null на первом кадре).
  await page.locator(".dp-row.chat").first().click();
  await expect(page).toHaveURL(/session=/u);
  await expect(page.locator(".dp-head-session h1")).toBeVisible();
  await expect(page.locator(".dp-copy-badge"), "вход в сессию с кэшем").toHaveCount(0);
  await page.waitForTimeout(1000);
  await expect(page.locator(".dp-copy-badge")).toHaveCount(0);

  expect(await badgeFrames(page), "ни одного кадра с бейджем в онлайне").toEqual([]);
});

test("DEF-318: вне ONLINE (панель недоступна) — бейдж копии ЕСТЬ с cachedAt", async ({
  page,
  request,
}) => {
  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  await expect(page.locator(".conn--on")).toBeVisible({ timeout: 20_000 });
  await expect
    .poll(async () => page.evaluate(() => localStorage.getItem("dsh.phone.cache.list") !== null))
    .toBe(true);

  // Сеть браузера есть, панель недоступна: heartbeat даёт PANEL_LOST, список — из снимка.
  await scenario(request, { health: "down" });
  await page.context().route("**/api/phone/sessions**", (route) => route.abort());
  await page.reload();
  await expect(page.locator(".dp-row.chat").first()).toBeVisible({ timeout: 8_000 });
  await expect(page.locator(".conn--lost")).toBeVisible({ timeout: 20_000 });

  const badge = page.locator(".dp-copy-badge");
  await expect(badge).toHaveCount(1);
  await expect(badge).toContainText(/Данные на \d{2}:\d{2}/u);
  expect(await badge.getAttribute("data-copy-at")).toMatch(/^\d+$/u);
  await page.waitForTimeout(1000);
  await expect(badge, "вне ONLINE бейдж остаётся").toHaveCount(1);
});
