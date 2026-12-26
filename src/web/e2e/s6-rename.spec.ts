import { expect, test } from "@playwright/test";

// S6: ПЕРЕИМЕНОВАНИЕ — карандаш в шапке ОТКРЫТОЙ сессии и «⋮» → «Переименовать» у пространства.
//
// Проверка держит обещания, которые видит человек, и то, что ушло в дверь:
//   * пустое и пробельное имя НЕ отправляется (кнопка погашена, причина словами), предел 40 виден;
//   * успех — новое имя в шапке/заголовке группы, шторка закрылась, в дверь ушло ровно `{request:{…}}`;
//   * отказ (409 «занято», 400 «пусто») — СЛОВАМИ калитки под полем, введённое не стирается;
//   * `cut` — движок укоротил сам, человеку это сказано;
//   * Esc закрывает шторку и возвращает фокус на орган-источник.

const WORDS = {
  renameSession: "Переименовать сессию",
  renameWorkspace: "Переименовать пространство",
  rename: "Переименовать",
  label: "Название",
  save: "Сохранить",
  cancel: "Отмена",
  empty: "Введите название",
  taken: "Это название уже занято. Выберите другое.",
  limit: "Предел — 40 знаков",
  tooLong: "Название длиннее 40 знаков — сократите.",
};

type MockState = {
  renameCalls: number;
  wrenameCalls: number;
  lastRename: { request?: { sessionId?: string; title?: string } } | null;
  lastWrename: { request?: { workspaceId?: string; title?: string } } | null;
};

async function mockState(page: import("@playwright/test").Page): Promise<MockState> {
  const response = await page.request.get("/__mock/s3");
  return (await response.json()) as MockState;
}

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      spaces: "two",
      rename: "ok",
      wrename: "ok",
    },
  });
});

test("сессия: карандаш в шапке открытой сессии переименовывает её", async ({ page }) => {
  await page.goto("/?session=session-live");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Починить калитку");

  // Карандаш — ИКОНКА-ОРГАН 44×44, видимого слова нет, имя — в `aria-label` (SC 2.5.3).
  const pencil = page.getByRole("button", { name: WORDS.renameSession });
  await expect(pencil).toHaveCount(1);
  const box = (await pencil.boundingBox())!;
  expect(Math.round(box.width), "цель карандаша ≥ 44").toBeGreaterThanOrEqual(44);
  expect(Math.round(box.height), "цель карандаша ≥ 44").toBeGreaterThanOrEqual(44);
  await expect(pencil).toHaveText("");

  await pencil.click();
  const sheet = page.getByRole("dialog");
  await expect(sheet).toBeVisible();
  await expect(sheet).toContainText(WORDS.renameSession);
  // Предел 40 ВИДЕН и число пришло из кода, а не из слов.
  await expect(sheet.getByText(WORDS.limit)).toBeVisible();
  await expect(sheet.getByText("16 / 40")).toBeVisible();

  const field = sheet.getByLabel(WORDS.label);
  await expect(field).toHaveValue("Починить калитку");
  await field.fill("Починить калитку и тесты");
  await sheet.getByRole("button", { name: WORDS.save }).click();

  // Шапка говорит новое имя, шторка закрылась, в дверь ушло ровно то, что просили.
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Починить калитку и тесты");
  await expect(page.getByRole("dialog")).toHaveCount(0);
  const state = await mockState(page);
  expect(state.renameCalls).toBe(1);
  expect(state.lastRename?.request?.sessionId).toBe("session-live");
  expect(state.lastRename?.request?.title).toBe("Починить калитку и тесты");
});

test("сессия: пустое и пробельное имя не отправляется, предел 40 держит кнопку", async ({
  page,
}) => {
  await page.goto("/?session=session-live");
  await page.getByRole("button", { name: WORDS.renameSession }).click();
  const sheet = page.getByRole("dialog");
  const field = sheet.getByLabel(WORDS.label);
  const save = sheet.getByRole("button", { name: WORDS.save });

  // Пробелы — это пусто: `trim()` тот же, что у калитки.
  await field.fill("   ");
  await expect(save).toBeDisabled();
  await expect(sheet.getByText(WORDS.empty)).toBeVisible();

  // Сверх предела — своя причина словами, и число в ней из константы.
  await field.fill("я".repeat(41));
  await expect(save).toBeDisabled();
  await expect(sheet.getByText(WORDS.tooLong)).toBeVisible();
  await expect(sheet.getByText("41 / 40")).toBeVisible();

  // Ни одного нажатия в дверь: погашенная кнопка и есть ответ.
  const state = await mockState(page);
  expect(state.renameCalls, "погашенная кнопка не шлёт").toBe(0);

  // Введённое не стирается: человек не набирает заново.
  await expect(field).toHaveValue("я".repeat(41));
});

test("сессия: занятое имя приходит СЛОВАМИ и не применяется", async ({ page, request }) => {
  await request.post("/__mock/scenario", { data: { rename: "conflict" } });
  await page.goto("/?session=session-live");
  await page.getByRole("button", { name: WORDS.renameSession }).click();

  const sheet = page.getByRole("dialog");
  const field = sheet.getByLabel(WORDS.label);
  await field.fill("Занятое имя");
  await sheet.getByRole("button", { name: WORDS.save }).click();

  await expect(sheet, "шторка осталась открытой — человек исправляет").toBeVisible();
  await expect(sheet.getByText(WORDS.taken)).toBeVisible();
  await expect(field, "введённое не стёрто").toHaveValue("Занятое имя");
  await expect(page.getByRole("heading", { level: 1 }), "имя не применено").toHaveText(
    "Починить калитку",
  );
});

test("сессия: 400 от двери (имя не прошло проверку) — словами и без потери введённого", async ({
  page,
  request,
}) => {
  // Калитка отказала ДО движка: имя пустое после нормализации или запись не той формы
  // (t2 §2, строка 26 «Введите название»; одна фраза на один отказ, экран её не переписывает).
  await request.post("/__mock/scenario", { data: { rename: "bad" } });
  await page.goto("/?session=session-live");
  await page.getByRole("button", { name: WORDS.renameSession }).click();

  const sheet = page.getByRole("dialog");
  await sheet.getByLabel(WORDS.label).fill("Имя с хвостом  ");
  await sheet.getByRole("button", { name: WORDS.save }).click();

  await expect(sheet.getByText(WORDS.empty).first()).toBeVisible();
  await expect(sheet.getByLabel(WORDS.label), "введённое не стёрто").toHaveValue("Имя с хвостом  ");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Починить калитку");
});

test("сессия: движок укоротил имя — человеку это сказано (cut)", async ({ page, request }) => {
  await request.post("/__mock/scenario", { data: { rename: "cut" } });
  await page.goto("/?session=session-live");
  await page.getByRole("button", { name: WORDS.renameSession }).click();

  const sheet = page.getByRole("dialog");
  await sheet.getByLabel(WORDS.label).fill("Очень длинное имя");
  await sheet.getByRole("button", { name: WORDS.save }).click();

  // Принятое имя — в шапке, а шторка остаётся и говорит, что сохранилось короче.
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Очен");
  await expect(sheet.getByText(/Название сохранилось короче/u)).toBeVisible();
  await expect(sheet.getByLabel(WORDS.label)).toHaveValue("Очен");
});

test("сессия: отказ без слов калитки (обрыв) говорит свою фразу, а не молчит", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: { rename: "fail" } });
  await page.goto("/?session=session-live");
  await page.getByRole("button", { name: WORDS.renameSession }).click();

  const sheet = page.getByRole("dialog");
  await sheet.getByLabel(WORDS.label).fill("Новое имя");
  await sheet.getByRole("button", { name: WORDS.save }).click();

  await expect(sheet.getByText(/Переименовать не удалось/u)).toBeVisible();
  await expect(sheet.getByLabel(WORDS.label)).toHaveValue("Новое имя");
});

test("сессия: Esc закрывает шторку и возвращает фокус на карандаш", async ({ page }) => {
  await page.goto("/?session=session-live");
  const pencil = page.getByRole("button", { name: WORDS.renameSession });
  await pencil.click();
  await expect(page.getByRole("dialog")).toBeVisible();

  await page.keyboard.press("Escape");
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await expect(pencil).toBeFocused();
  // Ничего не ушло: закрытие — не сохранение.
  expect((await mockState(page)).renameCalls).toBe(0);
});

test.skip("пространство: «⋮» → «Переименовать» меняет имя группы", async ({ page }) => {
  await page.goto("/");
  await page.getByRole("button", { name: "Действия с пространством «Harness»" }).click();
  await page.getByRole("button", { name: WORDS.rename }).click();

  const sheet = page.getByRole("dialog");
  await expect(sheet).toContainText(WORDS.renameWorkspace);
  const field = sheet.getByLabel(WORDS.label);
  await expect(field).toHaveValue("Harness");
  await field.fill("Работа");
  await sheet.getByRole("button", { name: WORDS.save }).click();

  await expect(sheet, "шторка закрылась — имя видно в заголовке").toHaveCount(0);
  await expect(page.getByRole("heading", { level: 2, name: "Работа" })).toHaveCount(1);
  const state = await mockState(page);
  expect(state.wrenameCalls).toBe(1);
  expect(state.lastWrename?.request?.workspaceId).toBe("ws-harness");
  expect(state.lastWrename?.request?.title).toBe("Работа");
});

test.skip("пространство: занятое имя — словами, заголовок остаётся прежним", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: { wrename: "conflict" } });
  await page.goto("/");
  await page.getByRole("button", { name: "Действия с пространством «Harness»" }).click();
  await page.getByRole("button", { name: WORDS.rename }).click();

  const sheet = page.getByRole("dialog");
  await sheet.getByLabel(WORDS.label).fill("Аудит");
  await sheet.getByRole("button", { name: WORDS.save }).click();

  await expect(sheet.getByText(WORDS.taken)).toBeVisible();
  await expect(page.getByRole("heading", { level: 2, name: "Harness" })).toHaveCount(1);
});

test("шторка переименования на 320 px: цели 44, страница не едет вбок", async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 720 });
  await page.goto("/?session=session-live");
  await page.getByRole("button", { name: WORDS.renameSession }).click();

  const sheet = page.getByRole("dialog");
  const save = sheet.getByRole("button", { name: WORDS.save });
  const cancel = sheet.getByRole("button", { name: WORDS.cancel });
  const saveBox = (await save.boundingBox())!;
  const cancelBox = (await cancel.boundingBox())!;
  expect(Math.round(saveBox.height), "«Сохранить» ≥ 44").toBeGreaterThanOrEqual(44);
  expect(Math.round(cancelBox.height), "«Отмена» ≥ 44").toBeGreaterThanOrEqual(44);

  const fits = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    innerWidth: window.innerWidth,
  }));
  expect(fits.scrollWidth, "320: без прокрутки вбок").toBeLessThanOrEqual(fits.innerWidth + 1);
});
