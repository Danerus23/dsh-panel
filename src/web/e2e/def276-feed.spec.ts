import { expect, test } from "@playwright/test";

// DEF-276 (вердикт владельца 13.12: макет A + уточнение по скрину DSH): лента показывает ХОДЫ.
// Шапка «Ход N · время» («38 с»/«1 м 5 с»; рабочий — «работает · 0:42»); внутри свёртки —
// промежуточный текст и сгруппированные вызовы («pwsh ×2 · готово», раскрытие до списка);
// ГОТОВЫЙ ОТЧЁТ — всегда виден СНАРУЖИ свёртки. Поведение агента/калитки не меняется.

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
  });
});

test("DEF-276: ход — шапка со временем, механика свёрнута, готовый отчёт снаружи", async ({
  page,
}) => {
  await page.goto("/?session=session-feed276");

  const block = page.locator(".dp-turn-block");
  await expect(block).toHaveCount(1);
  // Время хода из записей: T+38000 − T = 38 с (ничего не выдумано).
  await expect(page.locator(".dp-turn-sum")).toContainText("Ход 1");
  await expect(page.locator(".dp-turn-sum")).toContainText("38 с");

  // По завершении механика СВЁРНУТА: внутри неё промежуточный текст, снаружи — только отчёт.
  await expect(page.locator(".dp-turn-details")).not.toHaveAttribute("open", "");
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();
  await expect(page.getByText("Промежуточный текст хода.")).toBeHidden();

  // Сырых строк «Выполняет: X / X — готово» больше НЕТ.
  await expect(page.locator(".dp-feed .dp-tool")).toHaveCount(0);
  const feedText = await page.locator(".dp-feed").innerText();
  expect(feedText, "нет сырых чипов «Выполняет:»").not.toContain("Выполняет:");
});

test("DEF-276: раскрытие хода — промежуточный текст и группа «pwsh ×2 · готово» со списком", async ({
  page,
}) => {
  await page.goto("/?session=session-feed276");
  await page.locator(".dp-turn-sum").click();

  await expect(page.getByText("Промежуточный текст хода.")).toBeVisible();
  await expect(page.locator(".dp-tg-name")).toHaveText("pwsh ×2");
  await expect(page.locator(".dp-tg-state")).toHaveText("готово");

  // Раскрытие группы — список вызовов (аргументов калитка не отдаёт, показываем имена).
  await page.locator(".dp-tg-sum").click();
  await expect(page.locator(".dp-tg-list span")).toHaveCount(2);
});

test("DEF-276: живой ход — «работает · 0:..», механика открыта, группа «выполняет»", async ({
  page,
}) => {
  await page.goto("/?session=session-feed276-live");

  const details = page.locator(".dp-turn-details");
  await expect(details).toHaveAttribute("open", "");
  await expect(page.locator(".dp-turn-time")).toContainText(/Работает · \d+:\d\d/u);
  await expect(page.locator(".dp-turn-time")).toHaveClass(/dp-turn-time--live/u);
  // Промежуточный текст виден (ход открыт), отчёта снаружи ещё нет.
  await expect(page.getByText("Сейчас проверю.")).toBeVisible();
  await expect(page.locator(".dp-tg-state")).toHaveText("выполняет");
  await expect(page.locator(".dp-turn-report")).toHaveCount(0);
});

// DEF-279 (слово владельца 13.12, макет feed-a, блок `think`): размышления агента приходят новой
// записью `reasoning` того же потока и показываются СВЁРНУТЫМ блоком «Размышления» — раскрытие
// только тапом. Готовый отчёт остаётся снаружи свёртки (DEF-276 не сломан).
test("DEF-279: размышления — свёрнутый блок, раскрытие тапом, отчёт снаружи", async ({ page }) => {
  await page.goto("/?session=session-feed276");

  // Ход по завершении свёрнут — разворачиваем его, как это сделал бы человек.
  await page.locator(".dp-turn-sum").click();

  const think = page.locator(".dp-think");
  await expect(think).toHaveCount(1);
  await expect(page.locator(".dp-think-name")).toHaveText("Размышления");

  // БЛОК СВЁРНУТ по умолчанию: атрибута `open` нет, текст в нём не виден.
  await expect(think).not.toHaveAttribute("open", "");
  await expect(page.getByText("Сверяю дубли меню и настроек…")).toBeHidden();

  // Готовый отчёт — ВНЕ свёртки и виден без всяких тапов.
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();

  // Раскрытие — тап по сводке; текст появляется, отчёт не двигается.
  await page.locator(".dp-think-sum").click();
  await expect(think).toHaveAttribute("open", "");
  await expect(page.getByText("Сверяю дубли меню и настроек…")).toBeVisible();
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();
});

test("DEF-279: в ЖИВОМ ходе блок размышлений тоже свёрнут", async ({ page }) => {
  await page.goto("/?session=session-feed276-live");

  // Живой ход раскрыт (DEF-276), но размышление — нет: свёрнутость не зависит от работы.
  await expect(page.locator(".dp-turn-details")).toHaveAttribute("open", "");

  const think = page.locator(".dp-think");
  await expect(think).toHaveCount(1);
  await expect(think).not.toHaveAttribute("open", "");
  await expect(page.getByText("Проверяю, что блок останется свёрнутым в работе.")).toBeHidden();

  await page.locator(".dp-think-sum").click();
  await expect(page.getByText("Проверяю, что блок останется свёрнутым в работе.")).toBeVisible();
});
