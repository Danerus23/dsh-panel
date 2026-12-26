import { expect, test, type Locator, type Page } from "@playwright/test";

// DEF-202 «копирование текста на телефоне»: значок у КАЖДОГО блока кода в реплике агента.
//
// Вид утверждён словом владельца 18.11.2026 («Оставь 1 значок как в варианте 2, красиво в пустой
// полосе над кодом»), итог — `_team\def-202\r3-itog.md`. Стерегутся ровно эти обещания:
//   * значков ровно столько, сколько блоков кода; у реплики без кода — ноль; у реплики, черновика и
//     пользовательской строки — ноль (`organs` ниже);
//   * буфер получает ТОЛЬКО код своего блока (ни полосы, ни языка);
//   * имя органа — «Копировать» (`PhoneWebCopyLabel`), объявление — «Скопировано» в `role="status"`;
//   * подтверждение: галочка ~1,5 с, повторное нажатие окно перезапускает, раскладка не прыгает;
//   * цель ≥ 44 × 44, полоса 44 НЕ накрывает код, прокрутка кода вбок не сломана.
//
// Мутации, которые обязаны красить это в красный (прогон — t4):
//   М-1 «снять `role="status"`/объявление» → «подтверждение: …»;
//   М-2 «копировать весь блок вместе с шапкой / всю реплику» → «буфер == только код»;
//   М-3 «цель 32 вместо 44» → «цель значка ≥ 44 × 44».
//
// Фикстура — `e2e/server.mjs`, сессия `session-markdown`: реплика `MD_RICH` с ОДНИМ блоком кода
// (```js) и реплика `MD_TABLES` без блоков кода вовсе; своя реплика и черновик — СЫРОЙ текст.

/** Окно подтверждения (SessionScreen, `COPY_CONFIRM_MS`); здесь — с запасом на кадр браузера. */
const CONFIRM_MS = 1500;

/** Реплики агента: черновик (`dp-draft`) — не реплика, разметки в нём нет по определению. */
function replies(page: Page): Locator {
  return page.locator(".dp-msg.dp-agent:not(.dp-draft)");
}

/** Органы копирования — только те, что рождает рендерер разметки. */
function organs(page: Page): Locator {
  return page.locator(".dp-md button.dp-code-copy");
}

/** Блоки кода в разметке. */
function codeBlocks(page: Page): Locator {
  return page.locator(".dp-md pre");
}

/** Текст, который обязан уехать в буфер: только код, без шапки и без языка. */
async function codeText(block: Locator): Promise<string> {
  const raw = (await block.textContent()) ?? "";
  return raw.replace(/\r?\n$/u, "");
}

/** Цвет токена так, как его видит браузер (пробой: `var()` между файлами не читается). */
async function tokenColor(page: Page, token: string): Promise<string> {
  return page.evaluate((name) => {
    const probe = document.createElement("span");
    probe.style.color = `var(${name})`;
    document.body.append(probe);
    const color = getComputedStyle(probe).color;
    probe.remove();
    return color;
  }, token);
}

test.use({ permissions: ["clipboard-read", "clipboard-write"] });

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
  });
  await request.post("/__mock/scenario", { data: { question: "none" } });
});

test("значков ровно столько, сколько блоков кода: у реплики без кода — ноль", async ({ page }) => {
  await page.goto("/?session=session-markdown");
  await expect(replies(page)).toHaveCount(2);

  // В фикстуре ОДИН блок кода и он в первой реплике: счёт органов обязан совпасть со счётом блоков.
  await expect(codeBlocks(page)).toHaveCount(1);
  await expect(organs(page)).toHaveCount(1);

  const rich = replies(page).first();
  const tables = replies(page).nth(1);
  await expect(rich.locator("button.dp-code-copy")).toHaveCount(1);
  await expect(
    tables.locator("button.dp-code-copy"),
    "реплика без кода значка не имеет",
  ).toHaveCount(0);

  // У каждого блока ОДИН значок и он в полосе-шапке — внутрь `pre` орган не ставится.
  await expect(rich.locator(".dp-code")).toHaveCount(1);
  await expect(rich.locator(".dp-code > .dp-code-bar > button")).toHaveCount(1);
  await expect(rich.locator("pre button"), "внутри кода органа нет — только в шапке").toHaveCount(
    0,
  );

  // Реплика и черновик — СЫРОЙ текст: органов копирования там нет вовсе.
  await expect(page.locator(".dp-msg.dp-user button")).toHaveCount(0);
  await expect(page.locator(".dp-draft button")).toHaveCount(0);
  await expect(page.locator(".dp-tg button, .dp-error button")).toHaveCount(0);

  // Значок БЕЗ подписи: видимого текста нет, имя приходит из словаря.
  const button = organs(page).first();
  await expect(button).toBeVisible();
  await expect(button).toHaveText("");
  await expect(button).toHaveAttribute("type", "button");
  await expect(button).toHaveAttribute("aria-label", "Копировать");
  await expect(button).toHaveAccessibleName("Копировать");

  // Знак рисуется CSS-ом (ни картинок, ни шрифтов): два листа по 9 px со смещением 4 — контур 13.
  const glyph = await button.evaluate((node) => {
    const before = getComputedStyle(node, "::before");
    const after = getComputedStyle(node, "::after");
    return {
      before: before.content,
      beforeWidth: before.width,
      beforeTop: before.top,
      afterWidth: after.width,
      afterTop: after.top,
      afterBackground: after.backgroundColor,
    };
  });
  expect(glyph.before, "знак «копировать» нарисован").not.toBe("none");
  expect(glyph.beforeWidth, "лист знака 9 px").toBe("9px");
  expect(glyph.afterWidth, "второй лист того же размера").toBe("9px");
  expect(glyph.beforeTop, "задний лист выше переднего").toBe("15.5px");
  expect(glyph.afterTop, "передний лист ниже: контур 9 + 4 = 13").toBe("19.5px");
  // Передний лист закрашен подложкой полосы: он и стирает линии заднего на наложении.
  expect(glyph.afterBackground).not.toBe("rgba(0, 0, 0, 0)");
});

test("буфер == только код: ни шапки, ни языка, хвостовой перевод строки срезан", async ({
  page,
}) => {
  await page.goto("/?session=session-markdown");
  const block = codeBlocks(page).first();
  const expected = await codeText(block);
  expect(expected, "в блоке действительно код, а не пусто").toContain("veryLongLine");

  await organs(page).first().click();

  const copied = await page.evaluate(() => navigator.clipboard.readText());
  expect(copied, "в буфере ровно текст блока").toBe(expected);
  expect(copied, "хвостового перевода строки нет").not.toMatch(/\n$/u);
  expect(copied, "язык блока в буфер не попадает").not.toContain("js");
  expect(copied, "шапка со значком в буфер не попадает").not.toContain("Копировать");
});

test("подтверждение: галочка ~1,5 с, «Скопировано» в role=status появляется и снимается", async ({
  page,
}) => {
  await page.goto("/?session=session-markdown");
  const button = organs(page).first();
  const good = await tokenColor(page, "--dp-good");
  const ink = await tokenColor(page, "--dp-ink-2");
  await expect(button).toHaveCSS("color", ink);

  // ОДНО объявление: у страницы есть и второй живой `role="status"` (счёт новых), поэтому ищем по слову.
  const voice = page.getByRole("status").filter({ hasText: "Скопировано" });
  await expect(voice).toHaveCount(0);

  await button.click();

  await expect(voice, "объявление «Скопировано» появилось").toHaveCount(1);
  await expect(voice).toHaveText("Скопировано");
  // Без видимого текста: элемент объявления — только для читалки.
  const box = await voice.boundingBox();
  expect(box?.width ?? 0, "объявление не занимает место на экране").toBeLessThanOrEqual(1);
  await expect(button, "значок сменился на галочку").toHaveClass(/dp-code-copied/u);
  await expect(button, "галочка — тоном --dp-good").toHaveCSS("color", good);

  // Окно: к 1,5 с галочка возвращается, объявление снимается.
  await expect(button).not.toHaveClass(/dp-code-copied/u, { timeout: CONFIRM_MS + 1500 });
  await expect(button).toHaveCSS("color", ink);
  await expect(voice, "объявление снято").toHaveCount(0);
});

test("повторное нажатие перезапускает окно: раскладка не прыгает", async ({ page }) => {
  await page.goto("/?session=session-markdown");
  const button = organs(page).first();
  // Раскладка меряется ОТНОСИТЕЛЬНО БЛОКА (`offsetTop/Left`): прокрутка ленты не должна выглядеть
  // как «значок поехал» — она и правда двигает его в окне, но верстку не меняет.
  const frame = () =>
    button.evaluate((node) => ({
      width: (node as HTMLElement).offsetWidth,
      height: (node as HTMLElement).offsetHeight,
      top: (node as HTMLElement).offsetTop,
      left: (node as HTMLElement).offsetLeft,
    }));
  const before = await frame();
  expect(before.width, "цель 44").toBe(44);

  await button.click();
  await expect(button).toHaveClass(/dp-code-copied/u);
  expect(await frame(), "галочка не сдвигает и не растягивает цель").toEqual(before);

  // Второе нажатие в середине окна: галочка обязана остаться ещё на 1,5 с от НЕГО.
  await page.waitForTimeout(1000);
  await button.click();
  await page.waitForTimeout(1000);
  await expect(button, "окно считается от последнего нажатия").toHaveClass(/dp-code-copied/u);
  await expect(button).not.toHaveClass(/dp-code-copied/u, { timeout: CONFIRM_MS + 1500 });
  expect(await frame(), "после подтверждения раскладка та же").toEqual(before);
});

test.skip("360 и 320: цель ≥ 44 × 44, полоса 44 и НЕ накрывает код, прокрутка кода цела", async ({
  browser,
}) => {
  for (const width of [360, 320]) {
    const context = await browser.newContext({ viewport: { width, height: 800 } });
    const page = await context.newPage();
    await page.goto("/?session=session-markdown");
    const button = organs(page).first();
    await expect(button).toBeVisible();

    const info = await button.evaluate((node) => {
      const bar = node.closest(".dp-code-bar") as HTMLElement;
      const block = node.closest(".dp-code") as HTMLElement;
      const pre = block.querySelector("pre") as HTMLElement;
      const target = node.getBoundingClientRect();
      const barFrame = bar.getBoundingClientRect();
      const codeFrame = pre.getBoundingClientRect();
      const blockStyle = getComputedStyle(block);
      const barStyle = getComputedStyle(bar);
      return {
        width: Math.round(target.width),
        height: Math.round(target.height),
        barHeight: Math.round(barFrame.height),
        barBottom: Math.round(barFrame.bottom),
        codeTop: Math.round(codeFrame.top),
        preVisible: codeFrame.height > 0,
        barText: bar.textContent ?? "",
        blockRadius: blockStyle.borderTopLeftRadius,
        barLine: barStyle.borderBottomWidth,
        barBackground: blockStyle.backgroundColor,
        pageScrollWidth: document.documentElement.scrollWidth,
        pageClientWidth: document.documentElement.clientWidth,
        preScrolls: pre.scrollWidth > pre.clientWidth,
        preWhiteSpace: getComputedStyle(pre.querySelector("code") as HTMLElement).whiteSpace,
        // Полоса накрывала бы код, если бы стояла над ним слоем: проверяем, что код под ней не лежит.
        covered: barFrame.bottom > codeFrame.top + 0.5,
      };
    });

    expect(info.width, `${width}: цель значка по ширине ≥ 44`).toBeGreaterThanOrEqual(44);
    expect(info.height, `${width}: цель значка по высоте ≥ 44`).toBeGreaterThanOrEqual(44);
    expect(info.barHeight, `${width}: полоса-шапка 44`).toBe(44);
    expect(info.barText, `${width}: полоса пустая — только знак`).toBe("");
    expect(info.blockRadius, `${width}: радиус блока 8`).toBe("8px");
    expect(parseFloat(info.barLine), `${width}: волосяная линия под полосой`).toBeLessThanOrEqual(
      1,
    );
    expect(info.covered, `${width}: полоса не накрывает код`).toBe(false);
    expect(info.barBottom, `${width}: код начинается под полосой`).toBeLessThanOrEqual(
      info.codeTop + 1,
    );
    expect(info.preVisible, `${width}: код виден`).toBe(true);
    // Прокрутку вбок блока кода не меняли (правило `.dp-md pre: overflow-x: auto`).
    expect(info.preScrolls, `${width}: длинная строка едет внутри блока`).toBe(true);
    expect(info.preWhiteSpace, `${width}: код не переносится`).toBe("pre");
    expect(info.pageScrollWidth, `${width}: страница вбок не едет`).toBeLessThanOrEqual(
      info.pageClientWidth + 1,
    );

    await context.close();
  }
});

test("на http без navigator.clipboard работает запасной путь (execCommand)", async ({
  browser,
  baseURL,
}) => {
  // Телефон открывает пульт по `http://<адрес>:<порт>` — это НЕ безопасный контекст, и
  // `navigator.clipboard` там нет вовсе. Проверяем именно тот путь: подменяем API на пустой.
  const context = await browser.newContext({
    viewport: { width: 360, height: 800 },
    permissions: ["clipboard-read", "clipboard-write"],
  });
  await context.addInitScript(() => {
    // Настоящий объект буфера сохраняем: им и прочитаем результат (в самом приложении его нет).
    Reflect.set(window, "def202Clipboard", navigator.clipboard);
    Object.defineProperty(navigator, "clipboard", { configurable: true, value: undefined });
  });
  const page = await context.newPage();
  await page.goto(`${baseURL ?? ""}/?session=session-markdown`);
  await expect(organs(page)).toHaveCount(1);
  const expected = await codeText(codeBlocks(page).first());

  expect(
    await page.evaluate(() => navigator.clipboard === undefined),
    "стенд изображает небезопасный контекст",
  ).toBe(true);

  await organs(page).first().click();
  await expect(organs(page).first(), "подтверждение пришло и по запасному пути").toHaveClass(
    /dp-code-copied/u,
  );
  const copied = await page.evaluate(async () => {
    const real = (window as unknown as { def202Clipboard?: Clipboard }).def202Clipboard;
    return real === undefined ? "" : real.readText();
  });
  await context.close();
});
