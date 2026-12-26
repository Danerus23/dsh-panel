import { expect, test, type Page } from "@playwright/test";

// DEF-313 (F1 аудита волны 7): локальная офлайн-очередь НЕ переживает 401/отвязку и «Очистить кэш».
//
// Очередь — это текст неотправленных задач в `dsh.phone.offlineQueue` (origin-scoped, без секретов).
// До этой волны `clearOfflineCache` снимал только ключи кэша, а сам ключ очереди и снимок в памяти
// оставались. Здесь проверяется КАЖДЫЙ из трёх путей:
//   * 401 списка — общий путь `reloadForLogin` (и явная чистка в `useSessions`);
//   * 401 другой двери (очередь сессии) — только общий путь `reloadForLogin`;
//   * меню «Очистить кэш» — даже когда кэш пуст, а очередь не пуста.
// Отвязка на телефоне не отличима от 401: калитка отвечает 401 на любую дверь, клиент чистит одно и то же.

const SEED = {
  v: 1,
  items: [
    {
      requestId: "def313-1",
      text: "неотправленная задача DEF-313",
      target: { kind: "session", sessionId: "session-done" },
      mode: "queue",
      queuedAt: 1000,
    },
  ],
};

/** Очередь лежит в хранилище до первого захода и НЕ пересоздаётся при перезагрузке страницы. */
async function seedQueueOnce(page: Page): Promise<void> {
  await page.addInitScript((seed) => {
    if (window.sessionStorage.getItem("def313-seeded") === "1") return;
    window.sessionStorage.setItem("def313-seeded", "1");
    window.localStorage.setItem("dsh.phone.offlineQueue", JSON.stringify(seed));
  }, SEED);
}

function queueRaw(page: Page): Promise<string | null> {
  return page.evaluate(() => window.localStorage.getItem("dsh.phone.offlineQueue"));
}

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", health: "ok", panel: "ok", question: "none" },
  });
});

test("DEF-313: 401 списка — очередь снята до экрана входа (ключ и снимок)", async ({ page }) => {
  await seedQueueOnce(page);
  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  expect(await queueRaw(page), "очередь лежит до 401").not.toBeNull();

  // Ровно ОДИН ответ 401: после перезагрузки калитка снова отвечает 200, и страница поднимается.
  let armed = true;
  await page.route("**/api/phone/sessions", async (route) => {
    if (!armed) {
      await route.continue();
      return;
    }
    armed = false;
    await route.fulfill({
      status: 401,
      contentType: "application/json",
      body: JSON.stringify({ ok: false, message: "Телефон не сопряжён с панелью." }),
    });
  });

  await page.reload();
  await expect.poll(() => queueRaw(page), { message: "401 снял очередь" }).toBeNull();
  // После повторной Авторизации (200) экран снова жив: вход не зациклился.
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
});

test("DEF-313: 401 другой двери (очередь сессии) — чистит общий путь reloadForLogin", async ({
  page,
}) => {
  await seedQueueOnce(page);
  let armed = true;
  await page.route("**/api/phone/queue*", async (route) => {
    if (!armed) {
      await route.continue();
      return;
    }
    armed = false;
    await route.fulfill({
      status: 401,
      contentType: "application/json",
      body: JSON.stringify({ ok: false, message: "Телефон не сопряжён с панелью." }),
    });
  });

  await page.goto("/?session=session-done");
  await expect.poll(() => queueRaw(page), { message: "401 очереди снял очередь" }).toBeNull();
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
});

test("DEF-313: «Очистить кэш» — очередь снимается даже когда кэш пуст", async ({ page }) => {
  await seedQueueOnce(page);
  await page.goto("/?settings=1");
  const sheet = page.getByRole("dialog");
  const cache = sheet.locator(".dp-card").first();

  expect(await queueRaw(page), "очередь лежит до очистки").not.toBeNull();

  await cache.getByRole("button", { name: "Очистить кэш" }).click();

  await expect.poll(() => queueRaw(page), { message: "кнопка сняла очередь" }).toBeNull();
  // Кэш пуст, но очищать было что — это НЕ «Кэш пуст — очищать нечего».
  await expect(cache.getByRole("status")).toContainText("Удалено:");
});

test("DEF-313: «Очистить кэш» — с кэшем и очередью уходят оба", async ({ page }) => {
  await seedQueueOnce(page);
  await page.addInitScript((seed) => {
    if (window.sessionStorage.getItem("def313-cache-seeded") === "1") return;
    window.sessionStorage.setItem("def313-cache-seeded", "1");
    window.localStorage.setItem(
      "dsh.phone.cache.list",
      JSON.stringify({
        at: 1000,
        data: {
          items: [
            {
              sessionId: "session-done",
              title: "Сессия",
              updatedAt: 1,
              workspaceId: null,
              running: false,
              question: false,
              blank: false,
              turns: 0,
              steps: 0,
              inbox: 0,
              outline: "",
            },
          ],
          total: 1,
          shown: 1,
          stale: false,
          grouping: "ok",
          workspaces: [],
          ungrouped: null,
        },
      }),
    );
    // Только чтобы «Очистить кэш» существовал как кнопка: сам кэш-лист уже лежит.
    void seed;
  }, SEED);

  await page.goto("/?settings=1");
  const cache = page.getByRole("dialog").locator(".dp-card").first();
  await cache.getByRole("button", { name: "Очистить кэш" }).click();

  await expect.poll(() => queueRaw(page), { message: "очередь снята" }).toBeNull();
  expect(
    await page.evaluate(() => window.localStorage.getItem("dsh.phone.cache.list")),
    "список кэша тоже снят",
  ).toBeNull();
});
