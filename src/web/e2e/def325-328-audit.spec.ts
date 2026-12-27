import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// DEF-325/326/327/328 (волна долгов, t12) — четыре находки аудита волны 8 (SECURITY-NOTES F1–F4).
//
//   F1 / DEF-325: черновики (`dsh.phone.draft.*`) переживали 401/отвязку и «Очистить кэш».
//                 Теперь их снимает `clearOfflineCache` — общий путь `reloadForLogin` и кнопки.
//   F2 / DEF-326: «Очистить кэш» снимает и неотправленные задачи — карточка показывает счётчик
//                 очереди, итог называет её словами t2 (×3 языка).
//   F3 / DEF-327: контекст-меню и меню строки возвращают фокус на цель (Esc / выбор / клик мимо);
//                 после архивации строка уходит — фокус на следующую строку, иначе на заголовок.
//   F4 / DEF-328: «Вернуть» погашено, пока дверь архива не ответила (429 в полёте не шлём);
//                 отказ 409 при погашенном возврате возвращает строку, а не оставляет её скрытой.
//
// Стенд — подставная калитка `e2e/server.mjs`: `archiveDelay` изображает медленную дверь архива.

test.use({ permissions: ["clipboard-read", "clipboard-write"] });

const BASE = {
  authed: true,
  lang: "ru",
  list: "ok",
  health: "ok",
  panel: "ok",
  pair: "ok",
  question: "none",
  answer: "ok",
  cancel: "ok",
  task: "ok",
  newtask: "ok",
  stop: "stopped",
  queue: "empty",
  remove: "ok",
  steady: false,
  liveRunning: true,
  archive: "ok",
  unarchive: "ok",
  archiveDelay: 0,
} as const;

async function scenario(
  request: APIRequestContext,
  extra: Record<string, unknown> = {},
): Promise<void> {
  const response = await request.post("/__mock/scenario", { data: { ...BASE, ...extra } });
  expect(response.ok(), "сценарий стенда применён").toBe(true);
  await request.post("/__mock/s3-reset", { data: {} });
}

/** Очередь неотправленных задач — формат `dsh.phone.offlineQueue` (как в def313). */
const QUEUE_SEED = {
  v: 1,
  items: [
    {
      requestId: "def326-1",
      text: "неотправленная задача DEF-326",
      target: { kind: "session", sessionId: "session-done" },
      mode: "queue",
      queuedAt: 1000,
    },
  ],
};

const DRAFT_KEYS = ["dsh.phone.draft.new", "dsh.phone.draft.session-done"] as const;

function draftRaw(page: Page, key: string): Promise<string | null> {
  return page.evaluate((name) => window.localStorage.getItem(name), key);
}

/** Черновики (и посторонний ключ темы) лежат в хранилище до первого захода. */
async function seedDraftsOnce(page: Page, flag: string): Promise<void> {
  await page.addInitScript(
    ({ flag, keys }) => {
      if (window.sessionStorage.getItem(flag) === "1") return;
      window.sessionStorage.setItem(flag, "1");
      for (const key of keys) {
        window.localStorage.setItem(
          key,
          JSON.stringify({ v: 1, text: `текст ${key}`, requestId: "req-draft", savedAt: 1000 }),
        );
      }
      window.localStorage.setItem("dsh.phone.theme", "dark");
    },
    { flag, keys: [...DRAFT_KEYS] },
  );
}

// ── DEF-325 ─────────────────────────────────────────────────────────────────────────────────────

test("DEF-325: 401/отвязка снимает черновики (общий путь reloadForLogin), чужие ключи целы", async ({
  page,
}) => {
  await seedDraftsOnce(page, "def325-seeded");
  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  for (const key of DRAFT_KEYS) {
    expect(await draftRaw(page, key), `${key} лежит до 401`).not.toBeNull();
  }

  // Ровно ОДИН ответ 401: после перезагрузки калитка снова отвечает 200, страница поднимается.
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
  for (const key of DRAFT_KEYS) {
    await expect.poll(async () => draftRaw(page, key), { message: `401 снял ${key}` }).toBeNull();
  }
  expect(await draftRaw(page, "dsh.phone.theme"), "не черновик — цел").toBe("dark");
  await expect(page.locator(".dp-row.chat").first(), "после входа экран снова жив").toBeVisible();
});

test("DEF-325: «Очистить кэш» снимает черновики вместе с очередью", async ({ page, request }) => {
  await scenario(request);
  await seedDraftsOnce(page, "def325-clear-seeded");
  await page.addInitScript((seed) => {
    if (window.sessionStorage.getItem("def325-queue-seeded") === "1") return;
    window.sessionStorage.setItem("def325-queue-seeded", "1");
    window.localStorage.setItem("dsh.phone.offlineQueue", JSON.stringify(seed));
  }, QUEUE_SEED);

  await page.goto("/?settings=1");
  const cache = page.getByRole("dialog").locator(".dp-card").first();
  for (const key of DRAFT_KEYS) {
    expect(await draftRaw(page, key), `${key} лежит до очистки`).not.toBeNull();
  }

  await cache.getByRole("button", { name: "Очистить кэш" }).click();

  for (const key of DRAFT_KEYS) {
    await expect
      .poll(async () => draftRaw(page, key), { message: `«Очистить кэш» снял ${key}` })
      .toBeNull();
  }
  expect(await draftRaw(page, "dsh.phone.theme"), "тема — не черновик, цела").toBe("dark");
  await expect(cache.getByRole("status")).toContainText("Удалено:");
});

// ── DEF-326 ─────────────────────────────────────────────────────────────────────────────────────

test("DEF-326: карточка и итог «Очистить кэш» называют очередь — ru/en/zh", async ({
  page,
  request,
}) => {
  const LABEL = { ru: "В очереди", en: "Queued", zh: "排队中" } as const;
  const CLEAR = { ru: "Очистить кэш", en: "Clear cache", zh: "清除缓存" } as const;
  const RESULT = {
    ru: "Очередь неотправленных задач тоже очищена",
    en: "The queue of unsent tasks was cleared too",
    zh: "未发送任务的队列也已清除",
  } as const;

  for (const lang of ["ru", "en", "zh"] as const) {
    await scenario(request, { lang });
    // У каждого языка свой ключ-метка: после очистки очередь сидируется заново для нового языка.
    await page.addInitScript(
      ({ flag, seed }) => {
        if (window.sessionStorage.getItem(flag) === "1") return;
        window.sessionStorage.setItem(flag, "1");
        window.localStorage.setItem("dsh.phone.offlineQueue", JSON.stringify(seed));
      },
      { flag: `def326-${lang}`, seed: QUEUE_SEED },
    );

    await page.goto("/?settings=1");
    const cache = page.getByRole("dialog").locator(".dp-card").first();
    const queueRow = cache.locator(".dp-kv").filter({ hasText: LABEL[lang] });
    await expect(queueRow, `${lang}: в карточке строка очереди`).toHaveCount(1);
    await expect(queueRow.locator(".dp-kv__v"), `${lang}: счётчик очереди`).toHaveText("1");

    await cache.getByRole("button", { name: CLEAR[lang] }).click();
    await expect(cache.getByRole("status"), `${lang}: итог очистки называет очередь`).toContainText(
      RESULT[lang],
    );
  }
});

// ── DEF-327 ─────────────────────────────────────────────────────────────────────────────────────

test("DEF-327: контекст-меню возвращает фокус на цель — Esc, выбор пункта и клик мимо", async ({
  page,
  request,
}) => {
  await scenario(request, { list: "ok", queue: "ok" });
  await page.goto("/?session=session-feed276");
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();

  const target = page.locator(".dp-turn-report").first();
  await expect(target).toBeVisible();
  const menu = page.getByRole("menu", { name: "Действия с сообщением" });

  // Esc закрывает и возвращает фокус цели (раньше фокус падал в `body`).
  await target.focus();
  await page.keyboard.press("Shift+F10");
  await expect(menu).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(menu).toHaveCount(0);
  await expect(target, "Esc: фокус на цели").toBeFocused();

  // Выбор пункта (копирование) — тоже на цель.
  await page.keyboard.press("Shift+F10");
  await expect(menu).toBeVisible();
  await menu.getByRole("menuitem", { name: "Копировать текст" }).click();
  await expect(menu).toHaveCount(0);
  await expect(page.locator(".dp-toast-copy")).toHaveText("Скопировано");
  await expect(target, "выбор пункта: фокус на цели").toBeFocused();

  // Клик мимо — закрывает и возвращает фокус цели, а не в `body`.
  await page.keyboard.press("Shift+F10");
  await expect(menu).toBeVisible();
  await page.mouse.click(4, 300);
  await expect(menu).toHaveCount(0);
  await expect(target, "клик мимо: фокус на цели").toBeFocused();
});

test("DEF-327: меню строки — клик мимо возвращает фокус строке; архив — на следующую строку/заголовок", async ({
  page,
  request,
}) => {
  await scenario(request, { list: "ok", spaces: "on" });
  await page.goto("/");
  const row = page.locator('.dp-row.chat[data-session="session-done"]');
  await expect(row).toBeVisible();
  // Тишина анимации списка (stagger): иначе фокус/зазоры меряются по едущей строке.
  await page.waitForTimeout(450);

  const rowMenu = page.getByRole("menu", { name: "Действия с сессией" });
  await row.focus();
  await page.keyboard.press("Shift+F10");
  await expect(rowMenu).toBeVisible();
  await page.mouse.click(4, 300);
  await expect(rowMenu).toHaveCount(0);
  await expect(row, "клик мимо меню строки: фокус строке").toBeFocused();

  // Архив строки: она исчезает, фокус — на следующую строку списка (session-done-2).
  await row.focus();
  await page.keyboard.press("Shift+F10");
  await expect(rowMenu).toBeVisible();
  await rowMenu.getByRole("menuitem", { name: "В архив" }).click();
  await expect(row).toHaveCount(0);
  await expect(
    page.locator('.dp-row.chat[data-session="session-done-2"]'),
    "после архивации фокус — на следующей строке",
  ).toBeFocused();

  // Последняя/единственная строка: фокус уходит на заголовок списка, а не в `body`.
  await scenario(request, { list: "w5", spaces: "on" });
  await page.goto("/");
  const only = page.locator('.dp-row.chat[data-session="session-w5"]');
  await expect(only).toBeVisible();
  await page.waitForTimeout(450);
  await only.focus();
  await page.keyboard.press("Shift+F10");
  await expect(rowMenu).toBeVisible();
  await rowMenu.getByRole("menuitem", { name: "В архив" }).click();
  await expect(only).toHaveCount(0);
  await expect(page.locator(".dp-head h1"), "без строк фокус — на заголовке").toBeFocused();
});

// ── DEF-328 ─────────────────────────────────────────────────────────────────────────────────────

test("DEF-328: «Вернуть» погашено, пока дверь архива в полёте (429 не шлём); после ответа — живое", async ({
  page,
  request,
}) => {
  await scenario(request, { archive: "ok", archiveDelay: 900 });
  await page.goto("/");
  const link = page.locator('.dp-row.chat[data-session="session-done"]');
  await expect(link).toBeVisible();
  await page.waitForTimeout(450);

  await link.click({ button: "right" });
  await page.getByRole("menuitem", { name: "В архив" }).click();
  await expect(link).toHaveCount(0);

  const toast = page.locator(".dp-toast-undo");
  await expect(toast).toContainText("Сессия в архиве");
  const undo = toast.getByRole("button", { name: "Вернуть" });
  await expect(undo, "в полёте «Вернуть» погашено").toHaveAttribute("aria-disabled", "true");

  // Нажатие погашенного возврата НИЧЕГО не шлёт (иначе дверь ответила бы 429 своей защёлкой).
  // `aria-disabled` не `disabled`: человек может нажать — клик обязан не слать отмену.
  // Playwright сам ждёт снятия aria-disabled, поэтому шлём событие клика напрямую.
  await undo.dispatchEvent("click");
  let stats = (await (await request.get("/__mock/s3")).json()) as {
    archiveCalls: number;
    unarchiveCalls: number;
  };
  expect(stats.unarchiveCalls, "в полёте возврат не отправляется").toBe(0);

  // Дверь ответила — «Вернуть» оживает, возврат уходит один раз и строка возвращается.
  await expect(undo, "после ответа «Вернуть» живое").toHaveAttribute("aria-disabled", "false", {
    timeout: 4000,
  });
  await undo.click();
  await expect(link).toBeVisible();
  stats = (await (await request.get("/__mock/s3")).json()) as {
    archiveCalls: number;
    unarchiveCalls: number;
  };
  expect(stats.archiveCalls).toBe(1);
  expect(stats.unarchiveCalls).toBe(1);
});

test("DEF-328: край 409+undo — «Вернуть» в полёте погашено, строка возвращается, скрытой не остаётся", async ({
  page,
  request,
}) => {
  await scenario(request, { archive: "active", archiveDelay: 900 });
  await page.goto("/");
  const link = page.locator('.dp-row.chat[data-session="session-done"]');
  await expect(link).toBeVisible();
  await page.waitForTimeout(450);

  await link.click({ button: "right" });
  await page.getByRole("menuitem", { name: "В архив" }).click();
  await expect(link).toHaveCount(0);

  const toast = page.locator(".dp-toast-undo");
  await expect(toast).toContainText("Сессия в архиве");
  const undo = toast.getByRole("button", { name: "Вернуть" });
  await expect(undo, "в полёте «Вернуть» погашено").toHaveAttribute("aria-disabled", "true");
  // Клик по погашенному возврату до прихода 409 — тот самый край: он не уводит строку в скрытое.
  await undo.dispatchEvent("click");

  await expect(link, "409 вернул строку — она на месте").toBeVisible({ timeout: 4000 });
  await expect(toast, "тост — причина отказа словами калитки").toContainText("Сессия ещё работает");
  const stats = (await (await request.get("/__mock/s3")).json()) as {
    archiveCalls: number;
    unarchiveCalls: number;
  };
  expect(stats.unarchiveCalls, "погашенный возврат не слал отмену до ответа").toBe(0);
  expect(stats.archiveCalls, "один архив — одна дверь").toBe(1);
});
