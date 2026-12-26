import { expect, test, type Page } from "@playwright/test";

// DEF-315 (вердикт владельца 15.12): без подтверждённой панели последнее «Работает» не факт —
// в строке списка и мете шапки сессии статичное «Состояние неизвестно» (нейтральная отметка, без
// кольца/пульса), превью и «Ходов: N» остаются. «Закончила»/вопрос не меняются. ONLINE и возврат
// связи — снова фактическое состояние из live/списка.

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

const conn = (page: Page) => page.locator("button.conn");
const liveRow = (page: Page) => page.locator('.dp-row.chat[data-session="session-live"]');
const doneRow = (page: Page) => page.locator('.dp-row.chat[data-session="session-done"]');
const metaState = (page: Page) => page.locator(".dp-page-session .dp-meta-state");

test.beforeEach(async ({ request }) => {
  await scenario(request);
});

test.afterEach(async ({ request }) => {
  // Стенд один на прогон: не наследуем упавшую/возвращённую health и steady.
  await scenario(request);
  await request.post("/__mock/s3-reset", { data: {} });
});

test("DEF-315: офлайн + последний running → «Состояние неизвестно», без анимации", async ({
  page,
  request,
}) => {
  await scenario(request, { steady: true });
  await page.goto("/");
  await expect(conn(page)).toHaveClass(/conn--on/);
  const row = liveRow(page);
  await expect(row.locator(".chat__state")).toHaveText("Работает");
  await expect(row.locator(".dp-state-mark.dp-state-accent .dp-ring-spin")).toHaveCount(1);
  await expect(row.locator(".chat__preview-text")).toContainText("Сборка прошла. Упали два теста.");

  await scenario(request, { steady: true, health: "down" });
  await expect(conn(page)).toHaveClass(/conn--lost/, { timeout: 20_000 });

  await expect(row.locator(".chat__state"), "список: последнее «Работает» — не факт").toHaveText(
    "Состояние неизвестно",
  );
  await expect(row.locator(".dp-state-mark.dp-state-neutral"), "нейтральная отметка").toBeVisible();
  await expect(row.locator(".dp-state-mark.dp-state-accent")).toHaveCount(0);
  await expect(row.locator(".dp-ring-spin"), "кольца/пульса нет").toHaveCount(0);
  expect(
    await row
      .locator(".dp-state-mark svg")
      .first()
      .evaluate((el) => getComputedStyle(el).animationName),
    "отметка статична",
  ).toBe("none");
  await expect(row.locator(".chat__preview-text"), "превью остаётся").toContainText(
    "Сборка прошла. Упали два теста.",
  );

  // Шапка сессии: та же правда из строки списка; ходы — последний известный факт.
  await page.goto("/?session=session-live");
  await expect(conn(page)).toHaveClass(/conn--lost/, { timeout: 20_000 });
  await expect(metaState(page)).toContainText("Состояние неизвестно");
  await expect(metaState(page).locator(".dp-state-mark.dp-state-neutral")).toBeVisible();
  await expect(metaState(page).locator(".dp-ring-spin")).toHaveCount(0);
  await expect(page.locator(".dp-page-session .dp-meta-turns")).toHaveText("Ходов: 2");
});

test("DEF-315: офлайн + done → «Закончила» не меняется", async ({ page, request }) => {
  await scenario(request);
  await page.goto("/");
  await expect(conn(page)).toHaveClass(/conn--on/);
  const row = doneRow(page);
  await expect(row.locator(".chat__state")).toHaveText("Закончила");

  await scenario(request, { health: "down" });
  await expect(conn(page)).toHaveClass(/conn--lost/, { timeout: 20_000 });
  await expect(
    row.locator(".chat__state"),
    "завершённый факт не становится неизвестным",
  ).toHaveText("Закончила");
  await expect(row.locator(".dp-state-mark.dp-state-good")).toBeVisible();
  await expect(row.locator(".chat__state")).not.toHaveText("Состояние неизвестно");

  await page.goto("/?session=session-done");
  await expect(conn(page)).toHaveClass(/conn--lost/, { timeout: 20_000 });
  await expect(metaState(page)).toContainText("Закончила");
  await expect(metaState(page)).not.toContainText("Состояние неизвестно");
  await expect(page.locator(".dp-page-session .dp-meta-turns")).toHaveText("Ходов: 7");
});

test("DEF-315: ONLINE → фактическое состояние", async ({ page, request }) => {
  await scenario(request, { steady: true });
  await page.goto("/");
  await expect(conn(page)).toHaveClass(/conn--on/);
  const row = liveRow(page);
  await expect(row.locator(".chat__state")).toHaveText("Работает");
  await expect(row.locator(".dp-state-mark.dp-state-accent .dp-ring-spin")).toHaveCount(1);
  await expect(doneRow(page).locator(".chat__state")).toHaveText("Закончила");

  await page.goto("/?session=session-live");
  await expect(conn(page)).toHaveClass(/conn--on/);
  await expect(metaState(page)).toContainText("Работает");
  await expect(metaState(page).locator(".dp-state-mark.dp-state-accent .dp-ring-spin")).toHaveCount(
    1,
  );
  await expect(metaState(page)).not.toContainText("Состояние неизвестно");
  await expect(page.locator(".dp-page-session .dp-meta-turns")).toHaveText("Ходов: 2");
});

test("DEF-315: возврат связи → фактическое состояние вместо неизвестного", async ({
  page,
  request,
}) => {
  await scenario(request, { steady: true });
  await page.goto("/");
  await expect(conn(page)).toHaveClass(/conn--on/);
  const row = liveRow(page);
  await expect(row.locator(".chat__state")).toHaveText("Работает");

  await scenario(request, { steady: true, health: "down" });
  await expect(conn(page)).toHaveClass(/conn--lost/, { timeout: 20_000 });
  await expect(row.locator(".chat__state")).toHaveText("Состояние неизвестно");

  await scenario(request, { steady: true, health: "ok" });
  await page.evaluate(() => window.dispatchEvent(new Event("focus")));
  await expect(conn(page)).toHaveClass(/conn--on/, { timeout: 10_000 });
  await expect(row.locator(".chat__state"), "список вернулся к факту").toHaveText("Работает");
  await expect(row.locator(".dp-state-mark.dp-state-accent .dp-ring-spin")).toHaveCount(1);

  await page.goto("/?session=session-live");
  await expect(conn(page)).toHaveClass(/conn--on/);
  await expect(metaState(page), "шапка вернулась к факту из live").toContainText("Работает");
  await expect(metaState(page).locator(".dp-state-mark.dp-state-accent .dp-ring-spin")).toHaveCount(
    1,
  );
  await expect(metaState(page)).not.toContainText("Состояние неизвестно");
});
