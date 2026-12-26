import { expect, test } from "@playwright/test";

// ВОЛНА 8, 5.1 (PROPOSAL: вибро 10 мс, rich-haptics в вебе недоступен):
// вибрация — ТОЛЬКО в причинный момент (commit): открытие long-press меню. Отказ navigator.vibrate —
// не ошибка жеста. Сдвиг пальца > 10 px — прокрутка, а не удержание: меню и вибро не срабатывают.
// Мутация: вызвать vibrate(20) / убрать vibrate() — тест обязан упасть.

test.beforeEach(async ({ page, request }) => {
  await page.addInitScript(() => {
    const calls: number[] = [];
    Object.defineProperty(window, "wave8Vibrate", { configurable: true, value: calls });
    Object.defineProperty(navigator, "vibrate", {
      configurable: true,
      value: (pattern: number | number[]) => {
        calls.push(typeof pattern === "number" ? pattern : -1);
        return true;
      },
    });
  });
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok", question: "none", steady: false },
  });
});

async function hold(page: import("@playwright/test").Page, dx = 0): Promise<void> {
  const box = await page.locator(".dp-turn-report").first().boundingBox();
  expect(box).not.toBeNull();
  const x = box!.x + box!.width / 2;
  const y = box!.y + box!.height / 2;
  await page.mouse.move(x, y);
  await page.mouse.down();
  if (dx !== 0) {
    await page.mouse.move(x + dx, y);
    await page.waitForTimeout(120);
  }
  await page.waitForTimeout(650);
  await page.mouse.up();
}

async function vibrations(page: import("@playwright/test").Page): Promise<number[]> {
  return page.evaluate(() => (window as unknown as { wave8Vibrate: number[] }).wave8Vibrate);
}

test("5.1: открытие long-press меню — вибро ровно 10 мс", async ({ page }) => {
  await page.goto("/?session=session-feed276");
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();
  expect(await vibrations(page), "до жеста — тишина").toEqual([]);
  await hold(page);
  await expect(page.getByRole("menu")).toBeVisible();
  expect(await vibrations(page), "один импульс 10 мс в момент открытия").toEqual([10]);
});

test("5.1: сдвиг пальца > 10 px — прокрутка, меню и вибро не срабатывают", async ({ page }) => {
  await page.goto("/?session=session-feed276");
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();
  await hold(page, 40);
  await expect(page.getByRole("menu")).toHaveCount(0);
  expect(await vibrations(page), "жест отменён — вибрации нет").toEqual([]);
});
