import { expect, test, type APIRequestContext, type Locator, type Page } from "@playwright/test";

// ВОЛНА 8, 5.4 (вердикт владельца 15.12 ~19:16 — вариант A, меню у текста, БЕЗ скрима):
// долгое нажатие на текст сообщения / отчёта хода / задачи в очереди → подсветка удержанного и
// меню с ОДНИМ действием «Копировать текст» (clipboard API). Тап мимо / Esc / прокрутка закрывают;
// у верхней кромки меню открывается ПОД целью. Клавиатурный путь: фокус на цели + contextmenu-клавиша.
// Подтверждение — тост «Скопировано» единого ToastStack 5 с; отказ буфера — тост того же языка.
// Мутация: убрать пункт меню / не копировать text / не закрывать по Esc — тест обязан упасть.

test.use({ permissions: ["clipboard-read", "clipboard-write"] });

const BASE = {
  authed: true,
  lang: "ru",
  list: "ok",
  pair: "ok",
  queue: "ok",
  question: "none",
  steady: false,
} as const;

/** Ждёт, пока CVI (трек C) досчитает раскладку длинной ленты: scrollHeight не меняется 300 мс. */
async function waitLayoutQuiet(page: Page): Promise<void> {
  await page.evaluate(
    () =>
      new Promise<void>((resolve) => {
        let last = document.documentElement.scrollHeight;
        let quiet = performance.now();
        const tick = () => {
          const now = document.documentElement.scrollHeight;
          if (now !== last) {
            last = now;
            quiet = performance.now();
          }
          if (performance.now() - quiet >= 300) {
            resolve();
            return;
          }
          window.requestAnimationFrame(tick);
        };
        window.requestAnimationFrame(tick);
      }),
  );
}

async function scenario(request: APIRequestContext): Promise<void> {
  await request.post("/__mock/scenario", { data: { ...BASE } });
}

/** Долгое нажатие мышью: pointerdown, удержание > LONG_PRESS_MS (500), отпускание. */
/** Долгое нажатие мышью: pointerdown, удержание > LONG_PRESS_MS (500), отпускание. */
async function longPress(page: Page, target: string | Locator): Promise<void> {
  const locator = typeof target === "string" ? page.locator(target).first() : target;
  const box = await locator.boundingBox();
  expect(box, "цель видима").not.toBeNull();
  const x = box!.x + box!.width / 2;
  const y = box!.y + box!.height / 2;
  await page.mouse.move(x, y);
  await page.mouse.down();
  await page.waitForTimeout(650);
  await page.mouse.up();
  await expect(page.getByRole("menu")).toBeVisible();
}

test("5.4: долгое нажатие на отчёт хода — подсветка, меню над текстом, копирование и тост 5 с", async ({
  page,
  request,
}) => {
  await scenario(request);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-feed276");
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();

  const target = page.locator(".dp-turn-report").first();
  await longPress(page, ".dp-turn-report");

  // Меню — у текста, БЕЗ скрима; подпись и пункт — из словаря.
  const menu = page.getByRole("menu", { name: "Действия с сообщением" });
  await expect(menu).toBeVisible();
  await expect(page.locator(".dp-sheet-scrim")).toHaveCount(0);
  const item = menu.getByRole("menuitem", { name: "Копировать текст" });
  await expect(item).toBeVisible();
  await expect(target, "удержанный текст подсвечен").toHaveClass(/dp-menu-held/u);
  await expect(target, "цель называет меню читалке").toHaveAttribute("aria-expanded", "true");
  // DEF-A (приёмка вида r1): класс был, но computed-фон перебивался правилом агента 0,3,0.
  const highlight = await page.evaluate(() => {
    const el = document.querySelector(".dp-turn-report") as HTMLElement;
    const probe = document.createElement("span");
    probe.style.cssText = "position:absolute;visibility:hidden;background:var(--dp-accent-wash);";
    document.body.appendChild(probe);
    const expected = getComputedStyle(probe).backgroundColor;
    probe.remove();
    const style = getComputedStyle(el);
    return { bg: style.backgroundColor, expected, shadow: style.boxShadow };
  });
  expect(highlight.bg, "фон удержанного = accent-wash (не карточка)").toBe(highlight.expected);
  expect(highlight.shadow, "ореол подсветки не снят").not.toBe("none");

  const above = await page.evaluate(() => {
    const anchor = document.querySelector(".dp-turn-report") as HTMLElement;
    const node = document.querySelector(".dp-context-menu") as HTMLElement;
    const a = anchor.getBoundingClientRect();
    const m = node.getBoundingClientRect();
    return { gap: Math.round(a.top - m.bottom), placement: node.dataset.placement };
  });
  expect(above.placement, "над целью").toBe("above");
  expect(Math.abs(above.gap), "зазор 8 px").toBeLessThanOrEqual(9);
  expect(above.gap, "меню не накрывает текст").toBeGreaterThanOrEqual(7);

  await item.click();
  await expect(page.getByRole("menu")).toHaveCount(0);
  await expect(page.locator(".dp-toast-copy")).toHaveText("Скопировано");
  expect(
    await page.evaluate(() => navigator.clipboard.readText()),
    "в буфере — исходный текст",
  ).toBe("Готовый отчёт: всё зелёное.");
  // Тост — 5 с, потом гаснет сам.
  await expect(page.locator(".dp-toast-copy")).toHaveCount(0, { timeout: 6_500 });
});

test("5.4: у верхней кромки меню открывается ПОД сообщением; Esc закрывает", async ({
  page,
  request,
}) => {
  await scenario(request);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-long-scroll");
  await expect(page.locator(".dp-feed li").last()).toBeVisible();
  await page.waitForTimeout(300);

  // Пятый ход — к верхней кромке (длинная лента это позволяет), чтобы над ним не было места.
  await page.evaluate(() => {
    const reports = document.querySelectorAll(".dp-turn-report");
    const target = reports[4] as HTMLElement | undefined;
    if (target === undefined) return;
    const top = target.getBoundingClientRect().top + window.scrollY;
    window.scrollTo(0, Math.max(0, top - 8));
  });
  // CVI длинной ленты (6.3, трек C) досчитывает раскладку ПОСЛЕ прыжка: ждём тишины и ставим цель
  // к кромке ещё раз — иначе цель уедет вверх уже до открытия (F2 r1), и «зазор 8» не проверить.
  await waitLayoutQuiet(page);
  await page.evaluate(() => {
    const reports = document.querySelectorAll(".dp-turn-report");
    const target = reports[4] as HTMLElement | undefined;
    if (target === undefined) return;
    const top = target.getBoundingClientRect().top + window.scrollY;
    window.scrollTo(0, Math.max(0, top - 8));
  });
  await waitLayoutQuiet(page);
  await expect(page.getByRole("menu")).toHaveCount(0);

  // Клавиатурный вход: цель у самой кромки (под липкой шапкой) — фокус без прокрутки и
  // contextmenu-событие (то же, что даёт Shift+F10); так проверяется именно флип меню.
  await page.evaluate(() => {
    const el = document.querySelectorAll(".dp-turn-report")[4] as HTMLElement;
    el.focus({ preventScroll: true });
    el.dispatchEvent(new MouseEvent("contextmenu", { bubbles: true, cancelable: true }));
  });
  await expect(page.getByRole("menu")).toBeVisible();
  const shape = await page.evaluate(() => {
    const anchor = document.querySelectorAll(".dp-turn-report")[4] as HTMLElement;
    const node = document.querySelector(".dp-context-menu") as HTMLElement;
    const a = anchor.getBoundingClientRect();
    const m = node.getBoundingClientRect();
    return {
      placement: node.dataset.placement,
      gap: Math.round(m.top - a.bottom),
      inViewport: m.top >= 0 && m.bottom <= window.innerHeight,
    };
  });
  expect(shape.placement, "не хватило места сверху — меню под целью").toBe("below");
  expect(Math.abs(shape.gap), "зазор 8 px").toBeLessThanOrEqual(9);
  expect(shape.inViewport, "меню не вылезает за экран").toBe(true);

  // Даём одиночному кадру пересчёта пройти до синтетического сдвига: так мутация «убрать
  // постоянный пересчёт» падает, а не ловится случайным совпадением кадров.
  await page.waitForTimeout(200);
  // F2: позиция — НЕ один раз. Сдвигаем раскладку над целью после открытия: меню обязано
  // последовать за ней (rAF-перемер). Без пересчёта зазор станет другим — мутация ловится.
  await page.evaluate(() => {
    const first = document.querySelector(".dp-feed > li") as HTMLElement;
    first.style.paddingBottom = "40px";
  });
  await expect
    .poll(
      async () =>
        page.evaluate(() => {
          const anchor = document.querySelectorAll(".dp-turn-report")[4] as HTMLElement;
          const menu = document.querySelector(".dp-context-menu") as HTMLElement;
          return Math.round(
            menu.getBoundingClientRect().top - anchor.getBoundingClientRect().bottom,
          );
        }),
      { message: "меню последовало за целью (зазор 8)" },
    )
    .toBe(8);

  await page.keyboard.press("Escape");
  await expect(page.getByRole("menu")).toHaveCount(0);
});

test("5.4: тап мимо меню закрывает его", async ({ page, request }) => {
  await scenario(request);
  await page.goto("/?session=session-feed276");
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();
  await longPress(page, ".dp-turn-report");
  await expect(page.getByRole("menu")).toBeVisible();
  await page.mouse.click(4, 300);
  await expect(page.getByRole("menu")).toHaveCount(0);
});

test("5.4: клавиатурный путь — фокус на сообщении + Shift+F10, первый пункт в фокусе, Enter копирует", async ({
  page,
  request,
}) => {
  await scenario(request);
  await page.goto("/?session=session-feed276");
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();

  const target = page.locator(".dp-turn-report").first();
  await expect(target).toHaveAttribute("tabindex", "0");
  await target.focus();
  await page.keyboard.press("Shift+F10");

  const menu = page.getByRole("menu", { name: "Действия с сообщением" });
  await expect(menu, "клавиша контекстного меню открывает то же меню").toBeVisible();
  const item = menu.getByRole("menuitem", { name: "Копировать текст" });
  await expect(item, "первый пункт — в фокусе").toBeFocused();
  await page.keyboard.press("Enter");
  await expect(page.locator(".dp-toast-copy")).toHaveText("Скопировано");
  expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(
    "Готовый отчёт: всё зелёное.",
  );
});

test("5.4: текст задачи в очереди — то же меню и копирование исходного текста", async ({
  page,
  request,
}) => {
  await scenario(request);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-feed276");
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();
  const queueRow = page.locator(".dp-queue-row");
  await expect(queueRow).toBeVisible({ timeout: 8_000 });
  await queueRow.click();
  // Раскрытие очереди меняет раскладку низа — даём ей встать до замера цели.
  await page.waitForTimeout(300);
  const text = page.locator(".dp-queue-text").first();
  await expect(text).toBeVisible();
  const original = (await text.innerText()).trim();

  await longPress(page, ".dp-queue-text");
  const menu = page.getByRole("menu", { name: "Действия с задачей" });
  await expect(menu).toBeVisible();
  await menu.getByRole("menuitem", { name: "Копировать текст" }).click();
  await expect(page.locator(".dp-toast-copy")).toHaveText("Скопировано");
  expect(
    await page.evaluate(() => navigator.clipboard.readText()),
    "текст пункта, не подпись",
  ).toBe(original);
});
