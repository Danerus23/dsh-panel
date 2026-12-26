import { chromium, expect, test } from "@playwright/test";
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

import { BASE_URL } from "./base";

// DEF-285 (живая приёмка владельца 13.12 ~22:1x и ~22:35): нижняя шторка не закрывалась очевидным
// способом — видимой кнопки не было, «потянуть вниз» обновляло страницу (pull-to-refresh Chrome в
// standalone), системная «назад» в WebAPK закрывала приложение, а свайп вниз по зацепке лист не
// закрывал. Скрайм и Esc были единственным путём.
//
// Вердикт владельца 14.12 (DEF-301) ОТМЕНЯЕТ кнопку: «убери кнопки закрытия» — в шапке листа кнопки
// «Закрыть» больше нет, grabber остаётся; доступный путь = Esc/системная «назад»/light-dismiss
// (лист — нативный <dialog> в top layer) и свайп вниз. Норма здесь: (1) кнопки «Закрыть» нет;
// (2) свайп вниз по шапке/зацепу закрывает лист, прокрутка содержимого — нет; (3) «назад» закрывает
// лист и НЕ уходит из приложения; (4) в standalone pull-to-refresh погашен `overscroll-behavior-y:
// contain` (обычный скролл работает); (5) фон (light-dismiss) и Esc закрывают.

type DragTarget = { x: number; y: number };

async function drag(
  page: import("@playwright/test").Page,
  from: DragTarget,
  dy: number,
): Promise<void> {
  await page.mouse.move(from.x, from.y);
  await page.mouse.down();
  await page.mouse.move(from.x, from.y + dy, { steps: 8 });
  await page.mouse.up();
}

test.describe("DEF-285: лист закрывается очевидным способом", () => {
  test("настройки: кнопки «Закрыть» нет, grabber на месте", async ({ page }) => {
    await page.goto("/?settings=1");
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();

    await expect(
      dialog.getByRole("button", { name: "Закрыть", exact: true }),
      "кнопки «Закрыть» нет (вердикт владельца 14.12, DEF-301)",
    ).toHaveCount(0);
    await expect(dialog.locator(".dp-sheet-close"), ".dp-sheet-close удалён").toHaveCount(0);

    const grab = dialog.locator(".dp-sheet-grabber span");
    await expect(grab, "grabber остаётся").toBeVisible();
    const box = await grab.boundingBox();
    expect(box, "grabber измеряется").not.toBeNull();
    expect(Math.round(box!.width), "ширина зацепа 40").toBe(40);
    expect(Math.round(box!.height), "высота зацепа 4").toBe(4);
  });

  test("меню: кнопки «Закрыть» нет; фон (light-dismiss) закрывает лист", async ({ page }) => {
    await page.goto("/");
    await page.getByRole("button", { name: "Приложение" }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await expect(dialog.getByRole("button", { name: "Закрыть", exact: true })).toHaveCount(0);
    await page.waitForTimeout(300);

    const box = await dialog.boundingBox();
    expect(box, "рамка листа измеряется").not.toBeNull();
    await page.mouse.click(8, Math.max(8, box!.y - 40));
    await expect(page.getByRole("dialog"), "клик по фону закрывает").toHaveCount(0);
  });

  test("«Связь с ПК»: Esc закрывает popover, фокус возвращается на значок", async ({ page }) => {
    await page.goto("/");
    const conn = page.locator("button.conn");
    await expect(conn).toHaveClass(/conn--on/);
    await conn.click();
    const dialog = page.locator(".conn-pop");
    await expect(dialog).toContainText("Соединение успешно");
    await expect(dialog.getByRole("button", { name: "Закрыть", exact: true })).toHaveCount(0);

    await page.keyboard.press("Escape");
    await expect(page.locator(".conn-pop")).toHaveCount(0);
    // Фокус вернулся на орган открытия (DEF-285: возврат фокуса сохранён).
    await expect
      .poll(() => page.evaluate(() => document.activeElement?.getAttribute("aria-label")))
      .toBe("Соединение успешно");
  });

  test("свайп вниз по шапке закрывает лист", async ({ page }) => {
    await page.goto("/?settings=1");
    await expect(page.getByRole("dialog")).toBeVisible();
    // Въезд листа — 200 мс: меряем шапку уже на месте, иначе палец попадает по скрайму.
    await page.waitForTimeout(300);

    const head = await page.locator(".dp-sheet-head").boundingBox();
    expect(head).not.toBeNull();
    await drag(page, { x: head!.x + 20, y: head!.y + head!.height / 2 }, 120);

    await expect(page.getByRole("dialog")).toHaveCount(0);
  });

  test("прокрутка содержимого листа свайпом НЕ закрывает", async ({ page }) => {
    // Низкое окно: содержимое настроек не помещается и лист прокручивается.
    await page.setViewportSize({ width: 360, height: 460 });
    await page.goto("/?settings=1");
    await expect(page.getByRole("dialog")).toBeVisible();
    await page.waitForTimeout(300);

    const body = await page.locator(".dp-settings-body").boundingBox();
    expect(body).not.toBeNull();
    await drag(page, { x: body!.x + body!.width / 2, y: body!.y + 40 }, 140);

    await expect(page.getByRole("dialog"), "жест по содержимому лист не закрывает").toBeVisible();
  });

  test("системная «назад» закрывает лист, а не приложение", async ({ page }) => {
    await page.goto("/");
    await page.getByRole("button", { name: "Приложение" }).click();
    await expect(page.getByRole("dialog")).toBeVisible();

    await page.evaluate(() => window.history.back());
    await expect(page.getByRole("dialog")).toHaveCount(0);
    // Приложение на месте: тот же экран списка, а не выход/логин.
    await expect(page.getByRole("button", { name: "Приложение" })).toBeVisible();
    expect(new URL(page.url()).pathname).toBe("/");
  });

  test("фон и Esc по-прежнему закрывают", async ({ page }) => {
    // Фон (light-dismiss): короткое меню, над ним видимый ::backdrop.
    await page.goto("/");
    await page.getByRole("button", { name: "Приложение" }).click();
    await expect(page.getByRole("dialog")).toBeVisible();
    await page.waitForTimeout(300);
    const box = await page.getByRole("dialog").boundingBox();
    expect(box).not.toBeNull();
    await page.mouse.click(8, Math.max(8, box!.y - 40));
    await expect(page.getByRole("dialog")).toHaveCount(0);
    // Закрытие снимает запись истории отложенно (`history.back`): дожидаемся её, чтобы следующий
    // `goto` не оборвался этим переходом.
    await expect
      .poll(() =>
        page.evaluate(() => (window.history.state as { dpSheet?: unknown } | null)?.dpSheet),
      )
      .toBeUndefined();

    // Esc: настройки (лист во всю высоту — фона над ним нет, Esc работает).
    await page.goto("/?settings=1");
    await expect(page.getByRole("dialog")).toBeVisible();
    await page.keyboard.press("Escape");
    await expect(page.getByRole("dialog")).toHaveCount(0);
  });

  test("standalone: pull-to-refresh погашен, обычный скролл жив", async () => {
    const userDataDir = mkdtempSync(join(tmpdir(), "dsh-def285-standalone-"));
    const context = await chromium.launchPersistentContext(userDataDir, {
      channel: "msedge",
      headless: true,
      viewport: { width: 360, height: 800 },
      args: [`--app=${BASE_URL}/`, "--window-size=360,800"],
    });

    try {
      const page = context.pages()[0] ?? (await context.waitForEvent("page"));
      await page.request.post(`${BASE_URL}/__mock/scenario`, {
        data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
      });
      await page.goto(`${BASE_URL}/`);
      await page.waitForSelector(".dp-page.dp-page-chats .dp-head");

      const shape = await page.evaluate(() => {
        const html = getComputedStyle(document.documentElement);
        const body = getComputedStyle(document.body);
        return {
          standalone: matchMedia("(display-mode: standalone)").matches,
          htmlOverscroll: html.overscrollBehaviorY,
          bodyOverscroll: body.overscrollBehaviorY,
        };
      });

      expect(shape.standalone, "окно --app = standalone").toBe(true);
      expect(shape.htmlOverscroll, "потянуть вниз не обновляет страницу").toBe("contain");
      expect(shape.bodyOverscroll, "то же на body").toBe("contain");

      // Обычная прокрутка ленты не сломана: у длинной сессии есть куда ехать.
      await page.goto(`${BASE_URL}/?session=session-long`);
      await page.waitForSelector(".dp-feed");
      const moved = await page.evaluate(() => {
        window.scrollTo(0, 240);
        return window.scrollY;
      });
      expect(moved, "лента прокручивается").toBeGreaterThan(0);
    } finally {
      await context.close();
      rmSync(userDataDir, { recursive: true, force: true });
    }
  });
});
