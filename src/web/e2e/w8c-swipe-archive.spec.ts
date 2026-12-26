import { expect, test, type Page } from "@playwright/test";

// ВОЛНА 8 (трек C, 6.1): swipe-строка списка — АРХИВ + undo. Макет владельца 15.12, вариант A:
// короткий свайп открывает кнопку «Архив» (96 px), полный (>60 % ширины) архивирует СРАЗУ после
// отпускания (вибро 10 мс), undo-тост «Сессия в архиве · Вернуть» живёт 5 с; путь без жеста —
// долгое нажатие/правая кнопка/клавиша контекстного меню → то же меню «В архив» (WCAG 2.5.1).
// Закрепить вырезано (нет бэкенд-действия); вход «Архив» в меню списка — НЕ в скоупе волны.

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
      health: "ok",
      panel: "ok",
      spaces: "on",
      question: "none",
      archive: "ok",
      unarchive: "ok",
      ...overrides,
    },
  });
  await request.post("/__mock/s3-reset", { data: {} });
}

test.beforeEach(async ({ request }) => {
  await scenario(request);
});

async function rowOf(page: Page, sessionId: string) {
  return page.locator(`.w8-swipe:has(a[data-session="${sessionId}"])`);
}

/** Потянуть строку по горизонтали мышью (pointerType=mouse, как палец в 1:1). */
async function pullRow(page: Page, sessionId: string, ratio: number): Promise<void> {
  const row = await rowOf(page, sessionId);
  await expect(row).toBeVisible();
  const box = await row.boundingBox();
  if (box === null) throw new Error("нет рамки строки");
  const y = box.y + box.height / 2;
  const startX = box.x + box.width * 0.85;
  await page.mouse.move(startX, y);
  await page.mouse.down();
  await page.mouse.move(startX + box.width * ratio, y, { steps: 8 });
}

test("Волна 8 C: короткий свайп открывает кнопку «Архив» 96 px; тап — архив, тост и «Вернуть»", async ({
  page,
  request,
}) => {
  await page.goto("/");
  const link = page.locator('.dp-row.chat[data-session="session-done"]');
  await expect(link).toBeVisible();
  const header = page.locator("header .dp-meta");
  await expect(header).toContainText("4 сессии");

  // Короткий свайп (120 px из ~360): кнопка открыта, но строка ещё на месте.
  await pullRow(page, "session-done", -0.34);

  const row = await rowOf(page, "session-done");
  const front = row.locator(".w8-swipe-front");
  // 6.4: во время перетаскивания строка «приподнимается» (тень едет с ней).
  await expect(front).toHaveClass(/w8-swipe--drag/);
  expect(await front.evaluate((node) => getComputedStyle(node).boxShadow)).not.toBe("none");

  await page.mouse.up();
  await expect(row).toHaveClass(/w8-swipe--reveal/);

  const action = row.locator(".w8-swipe-action");
  await expect(action).toBeVisible();
  await expect(action).toHaveAttribute("aria-label", "В архив: Обновление панели");
  await expect(action).toContainText("Архив");
  expect((await action.boundingBox())?.width ?? 0).toBeCloseTo(96, 0);

  await action.click();

  // Строка свернулась, счётчик 4 → 3, тост с ОДНИМ действием.
  await expect(link).toHaveCount(0);
  await expect(header).toContainText("3 сессии");
  const toast = page.locator(".dp-toast-undo");
  await expect(toast).toContainText("Сессия в архиве");
  await expect(toast.getByRole("button", { name: "Вернуть" })).toBeVisible();

  const stats = (await (await request.get("/__mock/s3")).json()) as {
    archiveCalls: number;
    lastArchive: { sessionId?: string } | null;
  };
  expect(stats.archiveCalls).toBe(1);
  expect(stats.lastArchive?.sessionId).toBe("session-done");

  // Undo: строка возвращается на прежнее место, счётчик 3 → 4, дверь снимает архив.
  await toast.getByRole("button", { name: "Вернуть" }).click();
  await expect(link).toBeVisible();
  await expect(header).toContainText("4 сессии");
  await expect(toast).toHaveCount(0);

  const after = (await (await request.get("/__mock/s3")).json()) as {
    unarchiveCalls: number;
    lastUnarchive: { sessionId?: string } | null;
  };
  expect(after.unarchiveCalls).toBe(1);
  expect(after.lastUnarchive?.sessionId).toBe("session-done");
});

test("Волна 8 C: полный свайп (>60 %) архивирует сразу, вибро 10 мс, тост гаснет за 5 с", async ({
  page,
  request,
}) => {
  await page.addInitScript(() => {
    const record: number[] = [];
    Object.defineProperty(window, "__vibro", { configurable: true, value: record });
    Object.defineProperty(navigator, "vibrate", {
      configurable: true,
      value: (ms: number) => {
        record.push(ms);
        return true;
      },
    });
  });
  await page.goto("/");
  const link = page.locator('.dp-row.chat[data-session="session-done"]');
  await expect(link).toBeVisible();

  // 70 % ширины строки — дальше порога 60 %: отпускание = архив СРАЗУ, без тапа.
  await pullRow(page, "session-done", -0.7);
  await page.mouse.up();

  await expect(link).toHaveCount(0);
  await expect(page.locator(".dp-toast-undo")).toContainText("Сессия в архиве");
  expect(await page.evaluate(() => (window as unknown as { __vibro: number[] }).__vibro)).toEqual([
    10,
  ]);
  const stats = (await (await request.get("/__mock/s3")).json()) as { archiveCalls: number };
  expect(stats.archiveCalls).toBe(1);

  // Тоста нет через 5 с; сессия остаётся в архиве (undo — единственный вход, вход «Архив» вне скоупа).
  await expect(page.locator(".dp-toast-undo")).toHaveCount(0, { timeout: 7000 });
  await expect(link).toHaveCount(0);
});

test("Волна 8 C: путь без жеста — Shift+F10 на строке → меню «В архив» (WCAG 2.5.1)", async ({
  page,
  request,
}) => {
  await page.goto("/");
  const link = page.locator('.dp-row.chat[data-session="session-done"]');
  await expect(link).toBeVisible();
  // Ждём тишины анимации списка (stagger до 160+200 мс): иначе зазор меряется по едущей строке.
  await page.waitForTimeout(450);
  await link.focus();
  await page.keyboard.press("Shift+F10");

  const menu = page.getByRole("menu", { name: "Действия с сессией" });
  await expect(menu).toBeVisible();
  await expect(menu.getByRole("menuitem", { name: "В архив" })).toBeFocused();
  // Ждём конца анимации меню (scale .96 → 1, 150 мс): замер зазора — по СЕВШЕМУ месту меню.
  await page.waitForTimeout(250);

  // Вертикальный зазор меню НАД строкой — 8 px (макет: bottom: calc(100% + 8px)); было 6 px
  // (t13: rowmenu dark 3.8% >3%). Не ослаблять: мутация −60 даёт 6 → красная.
  const menuGap = await page.evaluate(() => {
    const node = document.querySelector('[role="menu"]');
    const row = document.querySelector('.w8-swipe:has(a[data-session="session-done"])');
    if (!(node instanceof HTMLElement) || !(row instanceof HTMLElement)) {
      throw new Error("нет меню или строки");
    }
    return Math.round(row.getBoundingClientRect().top - node.getBoundingClientRect().bottom);
  });
  expect(menuGap, "зазор меню над строкой 8 px (макет)").toBe(8);

  // Esc закрывает меню и возвращает фокус строке.
  await page.keyboard.press("Escape");
  await expect(menu).toHaveCount(0);
  await expect(link).toBeFocused();

  // Правая кнопка мыши — то же меню; пункт меню архивирует.
  await link.click({ button: "right" });
  await expect(menu).toBeVisible();
  await menu.getByRole("menuitem", { name: "В архив" }).click();

  await expect(page.locator('.dp-row.chat[data-session="session-done"]')).toHaveCount(0);
  await expect(page.locator(".dp-toast-undo")).toContainText("Сессия в архиве");
  const stats = (await (await request.get("/__mock/s3")).json()) as { archiveCalls: number };
  expect(stats.archiveCalls).toBe(1);
});

test("Волна 8 C: долгое нажатие (touch) открывает то же меню «В архив»", async ({ page }) => {
  await page.goto("/");
  const link = page.locator('.dp-row.chat[data-session="session-done"]');
  await expect(link).toBeVisible();
  const box = await link.boundingBox();
  if (box === null) throw new Error("нет рамки строки");
  await link.dispatchEvent("pointerdown", {
    pointerType: "touch",
    pointerId: 7,
    isPrimary: true,
    button: 0,
    clientX: box.x + box.width / 2,
    clientY: box.y + box.height / 2,
  });
  const menu = page.getByRole("menu", { name: "Действия с сессией" });
  await expect(menu).toBeVisible({ timeout: 2000 });
  await link.dispatchEvent("pointerup", {
    pointerType: "touch",
    pointerId: 7,
    isPrimary: true,
    button: 0,
  });
  await page.keyboard.press("Escape");
  await expect(menu).toHaveCount(0);
});

test("Волна 8 C: открыта только одна строка; свайп вправо закрывает", async ({ page }) => {
  await page.goto("/");
  await expect(page.locator('.dp-row.chat[data-session="session-done"]')).toBeVisible();

  await pullRow(page, "session-done", -0.34);
  await page.mouse.up();
  const first = await rowOf(page, "session-done");
  await expect(first).toHaveClass(/w8-swipe--reveal/);

  // Тянем вторую строку — первая закрывается, открыта только вторая.
  await pullRow(page, "session-done-2", -0.34);
  await page.mouse.up();
  const second = await rowOf(page, "session-done-2");
  await expect(second).toHaveClass(/w8-swipe--reveal/);
  await expect(first).not.toHaveClass(/w8-swipe--reveal/);

  // Свайп вправо по открытой строке — закрывает.
  const box = await second.boundingBox();
  if (box === null) throw new Error("нет рамки строки");
  const y = box.y + box.height / 2;
  await page.mouse.move(box.x + box.width * 0.3, y);
  await page.mouse.down();
  await page.mouse.move(box.x + box.width * 0.3 + 80, y, { steps: 6 });
  await page.mouse.up();
  await expect(second).not.toHaveClass(/w8-swipe--reveal/);
});

test("Волна 8 C: отказ 409 (сессия работает) — строка возвращается, слова калитки", async ({
  page,
  request,
}) => {
  await scenario(request, { archive: "active" });
  await page.goto("/");
  const link = page.locator('.dp-row.chat[data-session="session-done"]');
  await expect(link).toBeVisible();
  await link.click({ button: "right" });
  await page.getByRole("menuitem", { name: "В архив" }).click();

  // Строка вернулась (архив не состоялся), причина — словами калитки, а не кодом движка.
  await expect(link).toBeVisible();
  await expect(page.locator(".dp-toast-undo")).toContainText("Сессия ещё работает");
  await expect(page.locator(".dp-toast-undo")).not.toContainText("workspace/session-active");
});

test("Волна 8 C: отказ архива без слов двери — своя фраза; отказ возврата — строка снова скрыта", async ({
  page,
  request,
}) => {
  await scenario(request, { archive: "fail", unarchive: "fail" });
  await page.goto("/");
  const link = page.locator('.dp-row.chat[data-session="session-done"]');
  await expect(link).toBeVisible();
  await link.click({ button: "right" });
  await page.getByRole("menuitem", { name: "В архив" }).click();
  await expect(link).toBeVisible();
  await expect(page.locator(".dp-toast-undo")).toContainText("Архивировать не удалось");

  // Возврат тоже отказывает: локально строка снова уходит (сервер её не вернул), тост — причиной.
  await scenario(request, { archive: "ok", unarchive: "fail" });
  await link.click({ button: "right" });
  await page.getByRole("menuitem", { name: "В архив" }).click();
  await expect(link).toHaveCount(0);
  await page.locator(".dp-toast-undo").getByRole("button", { name: "Вернуть" }).click();
  await expect(page.locator('.dp-row.chat[data-session="session-done"]')).toHaveCount(0);
  await expect(page.locator(".dp-toast-undo")).toContainText("Вернуть не удалось");
});
