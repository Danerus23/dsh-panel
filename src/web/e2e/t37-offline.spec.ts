import { expect, test } from "@playwright/test";

test.describe("t37 офлайн и клавиатура", () => {
  test("список и лента читаются из кэша после перезапуска без сети", async ({ page, context }) => {
    await page.goto("/");
    await page.locator(".dp-row.chat").first().waitFor();
    const href = await page.locator(".dp-row.chat").first().getAttribute("href");
    expect(href).not.toBeNull();
    await page.goto(href!);
    await expect(page.locator(".dp-feed li").first()).toBeVisible();

    const offline = await context.newPage();
    await offline.route("**/api/**", (route) => route.abort());
    await offline.goto(href!, { waitUntil: "domcontentloaded" });
    await offline.evaluate(() => window.dispatchEvent(new Event("offline")));
    await expect(offline.locator(".conn"), "значок офлайна").toHaveClass(/conn--off/);
    await expect(offline.locator(".dp-feed li").first()).toBeVisible();

    await offline.goto("/", { waitUntil: "domcontentloaded" });
    await offline.evaluate(() => window.dispatchEvent(new Event("offline")));
    await expect(offline.locator(".conn")).toHaveClass(/conn--off/);
    await expect(offline.locator(".dp-row.chat").first()).toBeVisible();
    // DEF-309: плашки и кнопки «Повторить» больше нет — один значок, переподключение само.
    await expect(offline.locator(".dp-offline-bar")).toHaveCount(0);
    await expect(offline.getByRole("button", { name: "Повторить" })).toHaveCount(0);
    await offline.evaluate(() => window.dispatchEvent(new Event("online")));
    // Сеть вернулась — проба панели и ONLINE без полос «Обновление…/Обновлено».
    await expect(offline.locator(".conn")).toHaveClass(/conn--on/, { timeout: 6000 });
  });

  // DEF-258: навигация на «/» при ПОЛНОСТЬЮ снятой сети обязана дать offline.html из SW,
  // а не ERR_CONNECTION_REFUSED (ранний return «/» стоял до ветки navigate). Мутация M6.
  test("DEF-258: «/» без сети — offline.html, а не отказ соединения", async ({ page, context }) => {
    await page.goto("/");
    await page.evaluate(async () => {
      await navigator.serviceWorker.ready;
    });
    await context.setOffline(true);
    await page.goto("/", { waitUntil: "domcontentloaded" });
    await expect(page.locator("[data-offline-title]")).toBeVisible();
    await page.goto("/foo", { waitUntil: "domcontentloaded" });
    await expect(page.locator("[data-offline-title]")).toBeVisible();
    await context.setOffline(false);
  });
  test("320/390/673/820 — композер без горизонтали", async ({ page }) => {
    await page.goto("/");
    await page.locator(".dp-row.chat").first().waitFor();
    const href = await page.locator(".dp-row.chat").first().getAttribute("href");
    for (const width of [320, 390, 673, 820]) {
      await page.setViewportSize({ width, height: width === 820 ? 1180 : 844 });
      await page.goto(href!);
      await expect(page.locator(".dp-composer")).toBeVisible();
      const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
      expect(scrollWidth).toBeLessThanOrEqual(width);
      const box = await page.locator(".dp-composer").boundingBox();
      expect(box).not.toBeNull();
      expect(box!.x).toBeGreaterThanOrEqual(0);
      expect(box!.x + box!.width).toBeLessThanOrEqual(width + 1);
    }
  });
  test.describe("DEF-277: лимит кэша и авто-очистка", () => {
    test("лимит 512МБ/1ГБ/2ГБ: по умолчанию 1 ГБ, выбор сохраняется после перезагрузки", async ({
      page,
    }) => {
      await page.goto("/?sheet=settings");
      const sheet = page.getByRole("dialog");
      const limit = sheet.getByRole("group", { name: "Лимит кэша (авто-очистка)" });
      await expect(limit.getByRole("button")).toHaveCount(3);
      await expect(limit.getByRole("button", { name: "1 ГБ" })).toHaveClass(/dp-seg-btn--on/u);
      await expect(limit.getByRole("button", { name: "512 МБ" })).toBeVisible();
      await expect(limit.getByRole("button", { name: "2 ГБ" })).toBeVisible();

      await limit.getByRole("button", { name: "512 МБ" }).click();
      await expect(limit.getByRole("button", { name: "512 МБ" })).toHaveClass(/dp-seg-btn--on/u);
      expect(
        await page.evaluate(() => window.localStorage.getItem("dsh.phone.cache.limit")),
        "выбор лимита сохранён",
      ).toBe(String(512 * 1024 * 1024));

      await page.reload();
      const again = page
        .getByRole("dialog")
        .getByRole("group", { name: "Лимит кэша (авто-очистка)" });
      await expect(again.getByRole("button", { name: "512 МБ" })).toHaveClass(/dp-seg-btn--on/u);
    });

    test("состояние «Кэш приведён к лимиту» числом — одноразовое, после перезагрузки молчит", async ({
      page,
    }) => {
      // Снимок авто-очистки кладём сами (в браузере 1 ГБ не набрать), только ОДИН раз: сид через
      // initScript вернулся бы после reload и проверка одноразовости стала бы бессмысленной.
      await page.goto("/?sheet=settings");
      await page.evaluate(() => {
        window.localStorage.setItem(
          "dsh.phone.cache.limit-notice",
          JSON.stringify({
            at: 1,
            data: {
              sessions: 2,
              messages: 3,
              beforeBytes: 2_000_000,
              afterBytes: 900_000,
              limit: 1024 * 1024 * 1024,
            },
          }),
        );
      });
      await page.reload();
      const auto = page.getByRole("dialog").locator(".dp-cache-auto");
      await expect(auto).toContainText("Кэш приведён к лимиту");
      await expect(auto).toContainText("Удалено: 2 сессий · 3 сообщений");
      await expect(auto).toContainText("из 1 ГБ");

      await page.reload();
      await expect(
        page.getByRole("dialog").locator(".dp-cache-auto"),
        "уведомление одноразовое",
      ).toHaveCount(0);
    });

    test("отказ хранилища: лимит не сохранён — причина словами", async ({ page }) => {
      await page.addInitScript(() => {
        const original = Storage.prototype.setItem;
        Storage.prototype.setItem = function (key: string, value: string): void {
          if (key === "dsh.phone.cache.limit") throw new Error("storage blocked");
          original.call(this, key, value);
        };
      });
      await page.goto("/?sheet=settings");
      const sheet = page.getByRole("dialog");
      await sheet
        .getByRole("group", { name: "Лимит кэша (авто-очистка)" })
        .getByRole("button", { name: "2 ГБ" })
        .click();
      await expect(sheet.getByRole("alert")).toContainText(
        "Не удалось сохранить лимит: хранилище браузера недоступно.",
      );
      // Старый лимит остался активным — отказ не переключил сегмент.
      await expect(
        sheet
          .getByRole("group", { name: "Лимит кэша (авто-очистка)" })
          .getByRole("button", { name: "1 ГБ" }),
      ).toHaveClass(/dp-seg-btn--on/u);
    });
  });
});
