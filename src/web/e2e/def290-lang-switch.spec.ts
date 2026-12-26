import { expect, test, type Page } from "@playwright/test";

// DEF-290 (слово владельца 13.12 ~22:43: «Язык не меняется»): сегменты языка в шторке настроек
// были СТАТУСОМ («язык берётся у телефона», выключены). Теперь это рабочий переключатель:
// выбор перекрывает язык телефона, персистентен (`dsh.phone.lang`) и перерисовывает ВСЁ без
// перезагрузки. Без выбора — язык телефона из `boot` (прежнее поведение).
//
// Мутация W38 (игнорировать выбор / вернуть disabled) красная на переключении.

const LANG_GROUP = /^(Язык|Language|语言)$/u;

async function openSettings(page: Page): Promise<void> {
  await page.goto("/?settings=1");
  await expect(page.getByRole("dialog")).toBeVisible();
  await expect(page.getByRole("group", { name: LANG_GROUP })).toBeVisible();
}

function langButtons(page: Page) {
  return page.getByRole("group", { name: LANG_GROUP }).getByRole("button");
}

test.describe("DEF-290: рабочий переключатель языка", () => {
  test.beforeEach(async ({ page, request }) => {
    await request.post("/__mock/scenario", {
      data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
    });
    // Мастер установки не должен накрывать страницу в этих проверках (DEF-268) — это не его предмет.
    await page.addInitScript(() => {
      try {
        const week = 7 * 24 * 60 * 60 * 1000;
        window.localStorage.setItem("dsh.phone.install.snoozeUntil", String(Date.now() + week));
      } catch {
        // без хранилища проверка языка всё равно валидна
      }
    });
  });

  // Сценарий стенда — ОБЩИЙ на сервер: тест «английский язык телефона» меняет его для всех,
  // кто идёт следом. Возвращаем язык телефона, иначе соседние спеки получат чужие слова.
  test.afterEach(async ({ request }) => {
    await request.post("/__mock/scenario", {
      data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
    });
  });

  test("все три сегмента включены, активный подсвечен по языку телефона", async ({ page }) => {
    await openSettings(page);
    const buttons = langButtons(page);
    await expect(buttons).toHaveCount(3);
    for (let index = 0; index < 3; index += 1) {
      await expect(buttons.nth(index), `сегмент ${index} включён`).toBeEnabled();
    }
    await expect(buttons.nth(0), "язык телефона (ru) — активен").toHaveClass(/dp-seg-btn--on/u);
    await expect(buttons.nth(1)).not.toHaveClass(/dp-seg-btn--on/u);
  });

  test("ru → en → zh: меню, шторка и числа меняются БЕЗ перезагрузки", async ({ page }) => {
    await openSettings(page);
    // Метка в window переживает только перерисовку; перезагрузка её сбросила бы.
    await page.evaluate(() => {
      (window as unknown as { __noReload?: boolean }).__noReload = true;
    });

    await langButtons(page).nth(1).click();
    await expect(page.locator(".dp-settings-label").nth(1)).toHaveText("Language");
    await expect(
      page.getByText("Interface language; defaults to your phone's language"),
    ).toBeVisible();
    await expect(page.getByRole("button", { name: "Appendix" })).toBeVisible();
    await expect(page.getByRole("dialog")).toContainText("MB");
    await expect(page.getByRole("dialog")).not.toContainText("МБ");

    await langButtons(page).nth(2).click();
    await expect(page.locator(".dp-settings-label").nth(1)).toHaveText("语言");
    await expect(page.getByText("界面语言；默认跟随手机语言")).toBeVisible();
    await expect(page.getByRole("button", { name: "附录" })).toBeVisible();
    await expect(page.getByRole("dialog")).toContainText("会话");

    expect(
      await page.evaluate(() => (window as unknown as { __noReload?: boolean }).__noReload),
      "переключение без перезагрузки",
    ).toBe(true);
    expect(await page.evaluate(() => document.documentElement.lang), "язык документа").toBe("zh");
  });

  test("выбор персистентен после перезагрузки", async ({ page }) => {
    await openSettings(page);
    await langButtons(page).nth(2).click();
    await expect(page.locator(".dp-settings-label").nth(1)).toHaveText("语言");

    await page.reload();
    // URL `?settings=1` — после перезагрузки шторка настроек уже открыта: проверяем её содержимое.
    await expect(page.getByRole("dialog")).toContainText("设置");
    await expect(page.locator(".dp-settings-label").nth(1)).toHaveText("语言");
    await expect(page.getByText("界面语言；默认跟随手机语言")).toBeVisible();
    expect(
      await page.evaluate(() => window.localStorage.getItem("dsh.phone.lang")),
      "выбор записан",
    ).toBe("zh");
  });

  test("без выбора — язык телефона; сброс возвращает к нему", async ({ page }) => {
    // Сначала человек выбрал en, потом выбор стёрт — страница обязана вернуться к языку телефона (ru).
    await openSettings(page);
    await langButtons(page).nth(1).click();
    await expect(page.getByRole("button", { name: "Appendix" })).toBeVisible();
    await page.evaluate(() => window.localStorage.removeItem("dsh.phone.lang"));
    await page.reload();

    await expect(page.getByRole("button", { name: "Приложение" })).toBeVisible();
    await openSettings(page);
    await expect(page.locator(".dp-settings-label").nth(1)).toHaveText("Язык");
    await expect(page.getByText("Язык интерфейса; по умолчанию — язык телефона")).toBeVisible();
    expect(await page.evaluate(() => window.localStorage.getItem("dsh.phone.lang"))).toBeNull();
  });

  test("английский язык телефона — сегмент en активен по умолчанию", async ({ page, request }) => {
    await request.post("/__mock/scenario", {
      data: { authed: true, lang: "en", list: "ok", pair: "ok" },
    });
    await openSettings(page);
    const buttons = langButtons(page);
    await expect(buttons.nth(1)).toHaveClass(/dp-seg-btn--on/u);
    await expect(page.locator(".dp-settings-label").nth(1)).toHaveText("Language");
    await expect(buttons.nth(0)).toBeEnabled();
  });
});
