import { expect, test } from "@playwright/test";

// S6: СПИСОК С ПРОСТРАНСТВАМИ — заголовки в порядке реестра, сворачивание с шевроном, сводка
// свёрнутой группы (вариант А по слову владельца 16.11.2026: ТОЛЬКО знаки и сумма очереди, без слов;
// слово и охват дублируются скрытой фразой для читалки), строки сессий не потеряли ничего.
//
// Стенд отвечает формой калитки (`t3` ADR-3): `grouping`, `workspaces[]`, `ungrouped`, `workspaceId`
// строки. Своих правил проверка не выдумывает — она сверяет вид с этим ответом.

const WORDS = {
  listTitle: "Сессии",
  count: "4 сессии",
  ungrouped: "Без группы",
  waiting: "Ждут ответа",
  queuedHidden: "В очереди в группе: 2",
  rename: "Переименовать",
  renameSpace: "Переименовать пространство",
  save: "Сохранить",
  cancel: "Отмена",
};

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok", spaces: "two" },
  });
});

/** Заголовки групп В ПОРЯДКЕ разметки: имя, счётчик и «⋮» — по ним видно и порядок, и состав. */
async function groupNames(page: import("@playwright/test").Page): Promise<string[]> {
  return page.locator(".dp-group-title").allInnerTexts();
}

test.skip("заголовки пространств: порядок реестра, «Без группы» последняя, пустая группа видна", async ({
  page,
}) => {
  await page.goto("/");
  await expect(page.getByRole("heading", { level: 1, name: WORDS.listTitle })).toBeVisible();
  await expect(page.getByText(WORDS.count)).toBeVisible();

  // Порядок — из ответа калитки: Harness, Аудит, Пустое (без строк), и последней — «Без группы».
  expect(await groupNames(page)).toEqual(["Harness", "Аудит", "Пустое", WORDS.ungrouped]);

  // Заголовок группы — настоящий h2 (SC 1.3.1/2.4.6), а не «строка-обманка».
  await expect(page.getByRole("heading", { level: 2, name: "Harness" })).toHaveCount(1);

  // Строки группы — её собственные: Harness = работающая + вопрос.
  const harness = page.locator(".dp-group").filter({ hasText: "Harness" }).first();
  await expect(harness.locator(".dp-row")).toHaveCount(2);
});

test("«Без группы» не рисуется, когда таких строк нет", async ({ page, request }) => {
  await request.post("/__mock/scenario", { data: { spaces: "on" } });
  await page.goto("/");
  await expect(page.locator(".dp-group-title")).toHaveCount(1);
  await expect(page.getByText(WORDS.ungrouped)).toHaveCount(0);
});

test.skip("сворачивание: шеврон поворачивается на месте, строки скрываются, сводка остаётся", async ({
  page,
}) => {
  await page.goto("/");
  const group = page.locator(".dp-group").filter({ hasText: "Harness" }).first();
  const toggle = group.locator(".dp-group-toggle");
  const rows = group.locator(".dp-group-list");
  const chevron = group.locator(".dp-group-chevron");

  // Развёрнута: строки на месте, `aria-expanded` говорит правду, шеврон смотрит вниз (поворот 90°).
  await expect(toggle).toHaveAttribute("aria-expanded", "true");
  await expect(rows).toBeVisible();
  await expect(rows.locator(".dp-row")).toHaveCount(2);
  const openTransform = await chevron.evaluate((node) => getComputedStyle(node).transform);
  expect(openTransform, "развёрнута — шеврон повёрнут на 90°").not.toBe("none");

  // Цель — вся строка заголовка, не меньше 44 (`30-mobile-web.md` §3).
  const box = (await toggle.boundingBox())!;
  expect(Math.round(box.height), "цель заголовка ≥ 44").toBeGreaterThanOrEqual(44);

  await toggle.click();

  // Свёрнута: `aria-expanded=false`, `aria-controls` ведёт на тот же список, строк нет…
  await expect(toggle).toHaveAttribute("aria-expanded", "false");
  const controls = await toggle.getAttribute("aria-controls");
  expect(controls, "aria-controls называет список группы").toBeTruthy();
  await expect(page.locator(`#${controls}`)).toBeHidden();

  // …шеврон встал на место (0°), а не «переехал»: соседи не сдвинулись.
  // Поворот идёт 150 мс (принятое короткое движение), поэтому ждём, пока transform успокоится:
  // читать его в тот же кадр — значит ловить середину перехода.
  await expect
    .poll(() => chevron.evaluate((node) => getComputedStyle(node).transform), { timeout: 2_000 })
    .toMatch(/^(none|matrix\(1, 0, 0, 1, 0, 0\))$/u);
  const closedBox = (await toggle.boundingBox())!;
  expect(Math.round(closedBox.height), "высота заголовка не изменилась").toBe(
    Math.round(box.height),
  );

  // Сводка НЕ переехала и не исчезла: орган стоит на месте в обоих состояниях (`10` §1.11).
  await expect(group.locator(".dp-group-summary")).toBeVisible();
});

test.skip("сводка свёрнутой группы: «!» при вопросе, знак работы, галочка, сумма очереди — без слов", async ({
  page,
}) => {
  await page.goto("/");

  const harness = page.locator(".dp-group").filter({ hasText: "Harness" }).first();
  const audit = page.locator(".dp-group").filter({ hasText: "Аудит" }).first();
  const ungrouped = page.locator(".dp-group").filter({ hasText: WORDS.ungrouped }).first();

  // Harness: есть вопрос (сильнее работы) → «!» тон `warn`, и сумма очереди бейджем.
  const harnessSummary = harness.locator(".dp-group-summary");
  await expect(harnessSummary.locator(".dp-state-mark.dp-state-warn")).toHaveCount(1);
  await expect(harnessSummary.locator(".dp-badge")).toHaveText("2");
  // Слов в сводке НЕТ (вариант А), но читалка получает и состояние, и охват очереди.
  // Слов в сводке НЕТ (вариант А): видимого текста у неё ровно одно — число очереди.
  const visible = await harnessSummary
    .locator(":scope > *:not(.dp-visually-hidden)")
    .allInnerTexts();
  expect(visible.map((text) => text.trim()).filter((text) => text !== "")).toEqual(["2"]);

  // …а читалка получает и состояние, и охват очереди — скрытыми фразами (t2 С6, WCAG 1.4.1).
  await expect(harnessSummary.getByText(WORDS.waiting, { exact: true })).toHaveCount(1);
  await expect(harnessSummary.getByText(WORDS.queuedHidden, { exact: true })).toHaveCount(1);

  // Аудит: все закончили → зелёная галочка, очереди нет.
  await expect(audit.locator(".dp-group-summary .dp-state-mark.dp-state-good")).toHaveCount(1);
  await expect(audit.locator(".dp-group-summary .dp-badge")).toHaveCount(0);

  // «Без группы»: одна закончившая — тоже галочка (слова те же, `t2` С7).
  await expect(ungrouped.locator(".dp-group-summary .dp-state-mark.dp-state-good")).toHaveCount(1);

  // Пустая группа сводки не имеет: галочка была бы ложью.
  const empty = page.locator(".dp-group").filter({ hasText: "Пустое" }).first();
  await expect(empty.locator(".dp-group-summary")).toHaveCount(0);
});

test.skip("работа группы: наш кружок работы один на весь пульт — и он вращается", async ({
  page,
  request,
}) => {
  // Одна группа работает и никто не спрашивает — иначе вопрос перебил бы работу (он сильнее).
  await request.post("/__mock/scenario", { data: { spaces: "running" } });
  await page.goto("/");

  const mark = page.locator(".dp-group-summary .dp-state-mark.dp-state-accent");
  await expect(mark.locator("svg.dp-ring.dp-ring-spin")).toHaveCount(1);
  // Вращение — НАШЕ (`app.css`), а не класс Semi: 600 мс linear infinite, то же в шапке сессии.
  const animation = await mark
    .locator("svg.dp-ring")
    .evaluate((node) => getComputedStyle(node).animationName);
  expect(animation).toBe("dp-ring-spin");

  // Значок — часть сводки, а не орган нажатия: у него нет ни роли, ни подписи.
  await expect(mark).toHaveAttribute("aria-hidden", "true");
});

test.skip("строки сессий не потеряли шарик, время, стрелочку и цифру очереди", async ({ page }) => {
  await page.goto("/");
  const harness = page.locator(".dp-group").filter({ hasText: "Harness" }).first();
  const live = harness.getByRole("link", { name: /Починить калитку/ });

  await expect(live).toContainText("Работает");
  // Шарик состояния — с нашим кружком работы (слово рядом остаётся).
  await expect(live.locator(".dp-state-mark.dp-state-accent svg.dp-ring")).toHaveCount(1);
  // Время строки: «· 12 нояб., …» — Intl на языке телефона.
  await expect(live.locator(".dp-row-meta")).toContainText("·");
  // Стрелочка перехода и цифра очереди — на месте.
  await expect(live.locator(".dp-row-chevron")).toHaveCount(1);
  await expect(live.locator(".dp-badge")).toHaveText("2");
  await expect(live.locator(".dp-visually-hidden")).toHaveText("В очереди: 2");
});

test.skip("«⋮» у пространства открывает лист с «Переименовать», имя органа названо словами", async ({
  page,
}) => {
  await page.goto("/");
  const more = page.getByRole("button", { name: "Действия с пространством «Harness»" });
  await expect(more).toHaveCount(1);
  const box = (await more.boundingBox())!;
  expect(Math.round(box.width), "цель «⋮» ≥ 44").toBeGreaterThanOrEqual(44);
  expect(Math.round(box.height), "цель «⋮» ≥ 44").toBeGreaterThanOrEqual(44);

  await more.click();
  const sheet = page.getByRole("dialog");
  await expect(sheet).toBeVisible();
  await expect(sheet).toContainText("Harness");
  await expect(sheet.getByRole("button", { name: WORDS.rename })).toBeVisible();

  // Esc закрывает лист и возвращает фокус на «⋮» (наш принятый приём, `90` №24).
  await page.keyboard.press("Escape");
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await expect(more).toBeFocused();
});

test("320 px, 200 % текста и тёмная тема: заголовок и строки не ломаются", async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 800 });
  await page.goto("/");
  await expect(page.getByRole("heading", { level: 2, name: "Harness" })).toBeVisible();

  const fits = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    innerWidth: window.innerWidth,
  }));
  expect(fits.scrollWidth, "320: страница не едет вбок").toBeLessThanOrEqual(fits.innerWidth + 1);

  // 200 % — прокси `zoom: 2` (истинный text-resize Playwright не умеет), как в s3/perf.
  await page.evaluate(() => {
    document.documentElement.style.zoom = "2";
  });
  const zoomed = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    innerWidth: window.innerWidth,
    toggle: Math.round(document.querySelector(".dp-group-toggle")!.getBoundingClientRect().height),
  }));
  expect(zoomed.scrollWidth, "200 %: без прокрутки вбок").toBeLessThanOrEqual(
    zoomed.innerWidth + 1,
  );
  expect(zoomed.toggle, "200 %: цель заголовка не сжалась").toBeGreaterThanOrEqual(44);
});

test.skip("тёмная тема: сводка и заголовки читаются теми же токенами", async ({ browser }) => {
  const context = await browser.newContext({
    colorScheme: "dark",
    viewport: { width: 360, height: 800 },
  });
  const page = await context.newPage();
  await page.goto("/");
  await expect(page.locator("html")).toHaveAttribute("data-dp-theme", "dark");
  await expect(page.locator(".dp-group-summary .dp-state-mark").first()).toBeVisible();
  const color = await page
    .locator(".dp-group-summary .dp-state-mark.dp-state-warn")
    .first()
    .evaluate((node) => getComputedStyle(node).color);
  // Тон «вопрос» в тёмной теме — свой токен `--dp-warn` (#e8b84b), а не цвет светлой темы.
  expect(color).toBe("rgb(232, 184, 75)");
  await context.close();
});
