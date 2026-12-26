import { expect, test } from "@playwright/test";

// S6: СОЗДАНИЕ СЕССИИ — композер тот же, что в сессии, и добавлена ТОЛЬКО строка «Пространство»
// (слово владельца 16.11.2026, опрос r1 п. F). Выбор обязателен: без него кнопка не отправляет,
// а причина названа словами (`PhoneTaskWorkspaceRequired`). «Без группы» в списке нет.
//
// Проверка видит и вид, и то, что ушло в дверь: `POST /api/phone/new` обязан получить `workspaceId`.

const WORDS = {
  newTitle: "Новая задача",
  space: "Пространство",
  choose: "Выберите пространство",
  workspaces: "Рабочие пространства",
  noneTitle: "Пространств нет",
  none: "Создайте пространство в DSH на компьютере — после этого выбор появится здесь.",
  /** Слово t15: тихая пометка «по умолчанию» у первого пространства реестра. */
  defaultMark: "по умолчанию",
  send: "Отправить задачу",
  label: "Что сделать",
  attach: "Приложить фото",
};

type MockState = {
  newCalls: number;
  lastNew: { requestId?: string; text?: string; workspaceId?: string } | null;
};

async function mockState(page: import("@playwright/test").Page): Promise<MockState> {
  const response = await page.request.get("/__mock/s3");
  return (await response.json()) as MockState;
}

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok", spaces: "two", newtask: "ok" },
  });
  // Счётчики дверей — чистые: иначе «погашенная кнопка не шлёт» ловила бы вызовы соседнего теста.
  await request.post("/__mock/s3-reset", { data: {} });
});

test("строка «Пространство» стоит над полем, выбрано умолчание по правилу DSH", async ({
  page,
}) => {
  await page.goto("/?new=1");
  await expect(page.getByRole("heading", { level: 1, name: WORDS.newTitle })).toBeVisible();

  const row = page.locator(".dp-space-row");
  await expect(row).toHaveCount(1);
  // Подпись и значение — одной строкой; имя органа включает и то и другое.
  await expect(row).toContainText(WORDS.space);
  await expect(row).toContainText("Harness");
  await expect(row).toHaveAttribute("aria-label", `${WORDS.space}: Harness`);

  // По умолчанию — ПЕРВОЕ пространство порядка реестра (r2 §1.5), а не «самое свежее».
  // Строка стоит ВЫШЕ поля «Что сделать» (так решил вид: обязательный выбор виден до набора).
  const spaceTop = (await row.boundingBox())!.y;
  const fieldTop = (await page.locator(".dp-composer-input").boundingBox())!.y;
  expect(spaceTop, "строка пространства выше поля").toBeLessThan(fieldTop);

  // Композер — ТОТ ЖЕ, что в сессии: поле, счётчик, скрепка ВНУТРИ поля (слово владельца 22:23
  // «нет скрепки»; r2-vid §1.4 — убирать её из вида нельзя), «Отправить задачу».
  await expect(page.getByText(WORDS.label, { exact: true })).toBeVisible();
  await expect(page.getByRole("button", { name: WORDS.attach })).toHaveCount(1);
  await expect(page.getByRole("button", { name: WORDS.send })).toBeVisible();
  // Цель строки ≥ 44.
  const box = (await row.boundingBox())!;
  expect(Math.round(box.height), "цель строки ≥ 44").toBeGreaterThanOrEqual(44);
});

test("выбор пространства листом: список существующих, выбранное отмечено, «Без группы» нет", async ({
  page,
}) => {
  await page.goto("/?new=1");
  await page.locator(".dp-space-row").click();

  const sheet = page.getByRole("dialog");
  await expect(sheet).toContainText(WORDS.workspaces);
  // Порядок — реестра; «Пустое» тоже в списке (в нём нет строк, но создать сессию можно).
  const names = await sheet.locator(".dp-pick-name").allInnerTexts();
  expect(names).toEqual(["Harness", "Аудит", "Пустое"]);
  await expect(sheet.getByText("Без группы")).toHaveCount(0);
  // «Новое пространство…» в S6 НЕТ: дверь создания пространства отложена (правка капитана).
  await expect(sheet.getByText(/Новое пространство/u)).toHaveCount(0);

  // S6, t16: у ПЕРВОГО в реестре стоит ЧИТАЕМАЯ пометка «по умолчанию» (слово t15) — рядом с ним,
  // но не вместо знака выбора; на других рядах её нет.
  await expect(sheet.locator(".dp-pick-default")).toHaveCount(1);
  await expect(sheet.locator(".dp-pick-default")).toHaveText(WORDS.defaultMark);
  await expect(sheet.locator(".dp-pick-default")).not.toHaveAttribute("aria-hidden");
  await expect(
    sheet.getByRole("button", { name: new RegExp(WORDS.defaultMark, "u") }),
    "пометка читается в имени ряда — это сведения, а не украшение",
  ).toHaveCount(1);
  const marked = await sheet.locator(".dp-pick-row", { hasText: WORDS.defaultMark }).innerText();
  expect(marked, "пометка у первого пространства реестра").toContain("Harness");

  // Выбор человека виден строкой композера.
  await sheet.getByRole("button", { name: "Аудит" }).click();
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await expect(page.locator(".dp-space-row")).toContainText("Аудит");
});

test("создание уходит дверью с выбранным пространством", async ({ page }) => {
  await page.goto("/?new=1");
  await page.locator(".dp-composer-input").fill("Собери отчёт по сборке");
  await page.getByRole("button", { name: WORDS.send }).click();

  await expect(page).toHaveURL(/session=session-created-1/u);
  const state = await mockState(page);
  expect(state.newCalls).toBe(1);
  expect(state.lastNew?.text).toBe("Собери отчёт по сборке");
  expect(state.lastNew?.workspaceId, "пространство ушло в дверь").toBe("ws-harness");
});

test("выбранное другое пространство — оно и уходит в дверь", async ({ page }) => {
  await page.goto("/?new=1");
  await page.locator(".dp-space-row").click();
  await page.getByRole("button", { name: "Аудит" }).click();
  await page.locator(".dp-composer-input").fill("Проверь сборку");
  await page.getByRole("button", { name: WORDS.send }).click();

  await expect(page).toHaveURL(/session=session-created-1/u);
  expect((await mockState(page)).lastNew?.workspaceId).toBe("ws-audit");
});

test("пространств нет: значение «Выберите пространство», кнопка не отправляет", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: { spaces: "none" } });
  await page.goto("/?new=1");

  const row = page.locator(".dp-space-row");
  await expect(row).toContainText(WORDS.choose);
  // Причина погашенной кнопки — словами рядом с ней (не молчание).
  await expect(page.getByText(WORDS.choose).last()).toBeVisible();

  await page.locator(".dp-composer-input").fill("Собери отчёт");
  const send = page.getByRole("button", { name: WORDS.send });
  await expect(send).toBeDisabled();

  // Лист говорит словами, что пространство создают на компьютере — и не обещает кнопку-обманку.
  await row.click();
  const sheet = page.getByRole("dialog");
  await expect(sheet.getByText(WORDS.noneTitle)).toBeVisible();
  await expect(sheet.getByText(WORDS.none)).toBeVisible();

  expect((await mockState(page)).newCalls, "погашенная кнопка не шлёт").toBe(0);
});

test("отказ двери создания: «пространства больше нет» словами, текст не стёрт", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: { newtask: "workspace-gone" } });
  await page.goto("/?new=1");
  await page.locator(".dp-composer-input").fill("Собери отчёт");
  await page.getByRole("button", { name: WORDS.send }).click();

  await expect(page.getByText(/Этого пространства больше нет на компьютере/u)).toBeVisible();
  // Введённое и выбранное пространство целы: человек исправляет, а не набирает заново.
  await expect(page.locator(".dp-composer-input")).toHaveValue("Собери отчёт");
  await expect(page.locator(".dp-space-row")).toContainText("Harness");
});

test("320 px: строка пространства и композер не ломаются, целей меньше 44 нет", async ({
  page,
}) => {
  await page.setViewportSize({ width: 320, height: 720 });
  await page.goto("/?new=1");

  const row = page.locator(".dp-space-row");
  const box = (await row.boundingBox())!;
  expect(Math.round(box.height), "строка ≥ 44").toBeGreaterThanOrEqual(44);
  expect(Math.round(box.width), "строка во всю колонку").toBeLessThanOrEqual(320);

  const send = page.getByRole("button", { name: WORDS.send });
  const sendBox = (await send.boundingBox())!;
  expect(Math.round(sendBox.height), "«Отправить задачу» ≥ 44").toBeGreaterThanOrEqual(44);

  const fits = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    innerWidth: window.innerWidth,
  }));
  expect(fits.scrollWidth, "320: без прокрутки вбок").toBeLessThanOrEqual(fits.innerWidth + 1);

  // 200 % — прокси `zoom: 2`: строка переносится, а не рвётся.
  await page.evaluate(() => {
    document.documentElement.style.zoom = "2";
  });
  const zoomed = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    innerWidth: window.innerWidth,
  }));
  expect(zoomed.scrollWidth, "200 %: без прокрутки вбок").toBeLessThanOrEqual(
    zoomed.innerWidth + 1,
  );
});
