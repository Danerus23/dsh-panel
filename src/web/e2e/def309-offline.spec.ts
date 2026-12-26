import { expect, test, type Page } from "@playwright/test";

// DEF-309 (волна 7, часть 2): cache-first оболочка + снапшоты + офлайн-очередь со сверкой.
//   * reopen на «мобильной сети» (onLine=true, панель недоступна) отдаёт оболочку ИЗ КЭША SW сразу,
//     список/лента/очередь — из localStorage; без splash, ERR_FAILED и плашки;
//   * очередь снапшотится: офлайн — последний состав, НЕ «Очередь не прочиталась»;
//   * офлайн-ввод ставит задачу в ЛОКАЛЬНУЮ очередь; при возврате ONLINE появляется предложение,
//     но НЕ отправляется само — только по «Отправить»; «Отклонить» очищает;
//   * стоп офлайн погашен, ввод остаётся активным; live-поток возобновляется ONLINE.

type ScenarioRequest = {
  post: (url: string, options: { data: Record<string, unknown> }) => Promise<unknown>;
};

async function scenario(
  request: ScenarioRequest,
  overrides: Record<string, unknown> = {},
): Promise<void> {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "none",
      queue: "ok",
      task: "ok",
      health: "ok",
      panel: "ok",
      steady: false,
      ...overrides,
    },
  });
}

test.beforeEach(async ({ request }) => {
  await scenario(request);
  // Счётчики дверей общие на весь прогон стенда: свой старт — 0 (promptCalls/stopCalls).
  await request.post("/__mock/s3-reset", { data: {} });
});

test.afterEach(async ({ request }) => {
  // Стенд один на прогон: не наследуем «упавшую панель»/steady/счётчики следующим спекам.
  await scenario(request);
  await request.post("/__mock/s3-reset", { data: {} });
});

/** Онлайн-список + SW активен и контролирует страницу + оболочка `/` уже в SW-кэше. */
async function prepareShellCache(page: Page): Promise<void> {
  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  await page.evaluate(async () => {
    await navigator.serviceWorker.ready;
  });
  if (await page.evaluate(() => navigator.serviceWorker.controller === null)) {
    await page.reload();
    await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  }
  // Навигация под контролем SW: cache-first кладёт оболочку в кэш (при первом заходе — из сети).
  await page.reload();
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
}

test("DEF-309: cache-first оболочка — reopen на мобильной сети = кэш, без плашки и ERR_FAILED", async ({
  page,
  request,
}) => {
  await prepareShellCache(page);
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
  await expect(page.locator(".dp-queue-row")).toBeVisible();
  await expect
    .poll(async () =>
      page.evaluate(
        () => window.localStorage.getItem("dsh.phone.cache.queue.session-live") !== null,
      ),
    )
    .toBe(true);

  // Сеть устройства ЕСТЬ, панель недоступна целиком (оболочка + двери + health → 503).
  await scenario(request, { panel: "down" });
  expect(await page.evaluate(() => navigator.onLine)).toBe(true);
  const started = Date.now();
  await page.reload({ waitUntil: "domcontentloaded" });
  await expect(page.locator(".dp-feed li").first(), "лента из снапшота").toBeVisible({
    timeout: 2500,
  });
  const elapsed = Date.now() - started;
  expect(elapsed, "оболочка из SW-кэша, без ожидания сети").toBeLessThan(2500);

  await expect(page.locator(".dp-queue-row"), "очередь из снапшота").toBeVisible();
  await expect(
    page.locator(".dp-page-session header .dp-meta"),
    "мета — последнее известное",
  ).toBeVisible();
  expect(await page.evaluate(() => navigator.onLine), "это мобильная сеть, не авиарежим").toBe(
    true,
  );
  await expect(page.locator("[data-offline-title]"), "не offline.html").toHaveCount(0);
  await expect(page.locator(".dp-offline-bar"), "плашки связи нет").toHaveCount(0);
  await expect(page.locator(".dp-error-block"), "ошибки списка/сессии нет").toHaveCount(0);
  await expect(page.locator("button.conn")).toHaveClass(/conn--lost/, { timeout: 20_000 });
});

test("DEF-309: снапшот очереди — офлайн последний состав, не «Очередь не прочиталась»", async ({
  page,
  request,
}) => {
  await prepareShellCache(page);
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
  await expect(page.locator(".dp-queue-row")).toBeVisible();
  await expect
    .poll(async () =>
      page.evaluate(
        () => window.localStorage.getItem("dsh.phone.cache.queue.session-live") !== null,
      ),
    )
    .toBe(true);
  await page.locator(".dp-queue-row").click();
  await expect(page.locator(".dp-queue-item").first()).toBeVisible();

  await scenario(request, { panel: "down" });
  await page.reload({ waitUntil: "domcontentloaded" });
  await expect(page.locator(".dp-feed li").first()).toBeVisible({ timeout: 2500 });
  await expect(page.locator(".dp-queue-row"), "очередь из кэша офлайн").toBeVisible();
  await expect(page.getByText("Очередь не прочиталась")).toHaveCount(0);
  await expect(page.locator(".dp-queue .dp-error-block")).toHaveCount(0);
  await page.locator(".dp-queue-row").click();
  await expect(page.locator(".dp-queue-item").first()).toBeVisible();
  await expect(page.getByText("Потом почини два упавших теста.")).toBeVisible();
});

test("DEF-309: офлайн-ввод в локальную очередь; при ONLINE сверка НЕ авто, «Отправить» — по нажатию", async ({
  page,
  request,
}) => {
  await page.goto("/?session=session-done");
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
  await expect(page.locator("button.conn")).toHaveClass(/conn--on/);
  await expect(
    page.locator(".dp-composer-send"),
    "ход в этой сессии закончен — есть отправка",
  ).toBeVisible();

  // Панель пропала, сеть устройства осталась.
  await scenario(request, { health: "down" });
  await expect(page.locator("button.conn")).toHaveClass(/conn--lost/, { timeout: 20_000 });

  const field = page.locator(".dp-composer textarea");
  await expect(field, "ввод офлайн не блокируется").toBeEditable();
  await field.fill("офлайн-задача из очереди");
  await page.locator(".dp-composer-send").click();

  // Задача ушла в ЛОКАЛЬНУЮ очередь, в сеть — ни одного POST.
  await expect
    .poll(async () =>
      page.evaluate(() => {
        const raw = window.localStorage.getItem("dsh.phone.offlineQueue");
        return raw === null ? 0 : ((JSON.parse(raw) as { items?: unknown[] }).items?.length ?? 0);
      }),
    )
    .toBe(1);
  await expect(field).toHaveValue("");
  const strip = page.locator(".dp-offline-queue");
  await expect(strip).toContainText("Офлайн-очередь: 1");
  await expect(
    page.locator(".dp-offline-queue-send"),
    "офлайн отправка не предлагается",
  ).toHaveCount(0);
  const before = (await (await request.get("/__mock/s3")).json()) as { promptCalls: number };
  expect(before.promptCalls, "постановка офлайн не уходит в панель").toBe(0);

  // Панель вернулась: свежий live-снимок, предложение есть — но само ничего не отправляет.
  await scenario(request, { health: "ok" });
  await page.evaluate(() => window.dispatchEvent(new Event("focus")));
  await expect(page.locator("button.conn")).toHaveClass(/conn--on/, { timeout: 10_000 });
  await expect(
    page.locator(".dp-offline-queue-send"),
    "предложение на фоне свежего live",
  ).toBeVisible({
    timeout: 10_000,
  });
  await page.waitForTimeout(1_500);
  const afterReturn = (await (await request.get("/__mock/s3")).json()) as { promptCalls: number };
  expect(afterReturn.promptCalls, "авто-отправки при возврате связи НЕТ").toBe(0);

  await page.getByRole("button", { name: "Просмотреть" }).click();
  await expect(page.locator(".dp-offline-queue-list")).toContainText("офлайн-задача из очереди");

  await page.getByRole("button", { name: "Отправить", exact: true }).click();
  await expect
    .poll(
      async () =>
        ((await (await request.get("/__mock/s3")).json()) as { promptCalls: number }).promptCalls,
    )
    .toBe(1);
  const sent = (await (await request.get("/__mock/s3")).json()) as {
    lastPrompt: { sessionId?: string; text?: string; mode?: string } | null;
  };
  expect(sent.lastPrompt?.sessionId).toBe("session-done");
  expect(sent.lastPrompt?.text).toBe("офлайн-задача из очереди");
  expect(sent.lastPrompt?.mode).toBe("queue");
  await expect(strip).toHaveCount(0);
});

test("DEF-309: офлайн-очередь — «Отклонить» очищает без отправки", async ({ page, request }) => {
  await page.addInitScript(() => {
    window.localStorage.setItem(
      "dsh.phone.offlineQueue",
      JSON.stringify({
        v: 1,
        items: [
          {
            requestId: "seed-1",
            text: "отклонить меня",
            target: { kind: "session", sessionId: "session-done" },
            mode: "queue",
            queuedAt: 1000,
          },
        ],
      }),
    );
  });
  await page.goto("/?session=session-done");
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
  await expect(page.locator("button.conn")).toHaveClass(/conn--on/);
  await expect(page.locator(".dp-offline-queue")).toContainText("Офлайн-очередь: 1");
  // Предложение «Отправить» появляется только после свежего live-снимка.
  await expect(page.locator(".dp-offline-queue-send")).toBeVisible();
  await page.getByRole("button", { name: "Просмотреть" }).click();
  await expect(page.locator(".dp-offline-queue-list")).toContainText("отклонить меня");
  await page.getByRole("button", { name: "Отклонить" }).click();
  await expect(page.locator(".dp-offline-queue")).toHaveCount(0);
  const stats = (await (await request.get("/__mock/s3")).json()) as { promptCalls: number };
  expect(stats.promptCalls, "отклонённая задача не уходит в панель").toBe(0);
});

test("DEF-309: стоп офлайн погашен, ввод активен; живой поток ждёт ONLINE", async ({
  page,
  request,
}) => {
  await scenario(request, { steady: true });
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed li").first()).toBeVisible();
  await expect(page.locator("button.conn")).toHaveClass(/conn--on/);
  const stop = page.locator(".dp-composer-stop-button");
  await expect(stop, "ход идёт — в слоте стоп").toBeVisible();

  await scenario(request, { steady: true, health: "down" });
  await expect(page.locator("button.conn")).toHaveClass(/conn--lost/, { timeout: 20_000 });
  // B гасит стоп НАТИВНЫМ `disabled` (stopOff = stop === null ‖ stop.busy ‖ offline) — проверяем
  // именно этот механизм; смысл «стоп офлайн не нажать» сохранён (программный клик ниже).
  await expect(stop, "стоп офлайн погашен (нативный disabled)").toBeDisabled();
  await expect(page.locator(".dp-composer textarea"), "ввод остаётся активным").toBeEditable();
  // Программный клик по погашенному стопу не уходит в сеть.
  await stop.evaluate((node) => (node as HTMLButtonElement).click());
  await page.waitForTimeout(400);
  const stats = (await (await request.get("/__mock/s3")).json()) as { stopCalls: number };
  expect(stats.stopCalls, "стоп офлайн не исполняется").toBe(0);
});
