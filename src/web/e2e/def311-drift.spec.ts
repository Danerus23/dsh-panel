import { expect, test, type Page } from "@playwright/test";

// DEF-311 (живое замечание №3 владельца 15.12.2026): «печатаю текст — чат чуть сползает вниз,
// хотя композер даже не расширился». Причина найдена замером: `useKeyboardInset` помнил якорь
// прокрутки на ФОКУСЕ (до подъёма клавиатуры) и на первом вводе возвращал страницу к нему —
// а DEF-297 к этому времени уже законно поднял живой конец вместе с врезкой. Возврат откатывал
// ровно высоту клавиатуры (замер до правки: scrollY 1193 → 893, композер 62 → 62).
//
// Норма: при неизменной высоте композера набор НЕ двигает ни страницу, ни ленту.
// Клавиатура здесь — подставной `visualViewport` (как в def288/def302/w16), на 360 и 320.

type FakeViewport = EventTarget & {
  height: number;
  offsetTop: number;
  scale: number;
};

async function installFakeViewport(page: Page): Promise<void> {
  await page.addInitScript(() => {
    const fake = new EventTarget() as EventTarget & {
      height: number;
      offsetTop: number;
      scale: number;
    };
    fake.height = window.innerHeight;
    fake.offsetTop = 0;
    fake.scale = 1;
    Object.defineProperty(window, "visualViewport", { configurable: true, get: () => fake });
    (window as unknown as { __vv: typeof fake }).__vv = fake;
  });
}

async function setKeyboard(page: Page, px: number): Promise<void> {
  await page.evaluate((inset) => {
    const fake = (window as unknown as { __vv: FakeViewport }).__vv;
    fake.height = window.innerHeight - inset;
    fake.dispatchEvent(new Event("resize"));
  }, px);
}

async function shape(page: Page) {
  return page.evaluate(() => {
    const items = document.querySelectorAll(".dp-feed li");
    const last = items[items.length - 1] as HTMLElement | null;
    const composer = document.querySelector(".dp-composer-chat") as HTMLElement;
    const field = document.querySelector(
      ".dp-composer-chat .dp-composer-input",
    ) as HTMLTextAreaElement;
    return {
      y: window.scrollY,
      lastTop: last === null ? null : Math.round(last.getBoundingClientRect().top),
      composerH: Math.round(composer.getBoundingClientRect().height),
      fieldH: Math.round(field.getBoundingClientRect().height),
      restToBottom: Math.round(
        document.documentElement.scrollHeight - window.scrollY - window.innerHeight,
      ),
      value: field.value,
      focused: document.activeElement === field,
    };
  });
}

test.afterEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { steady: false, liveRunning: true, question: "none", queue: "empty" },
  });
  await request.post("/__mock/s3-reset", { data: {} });
});

test("DEF-311: набор без роста композера не двигает ленту (клавиатура открыта, 360 и 320)", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "none",
      answer: "ok",
      cancel: "ok",
      task: "ok",
      newtask: "ok",
      stop: "stopped",
      queue: "empty",
      remove: "ok",
      steady: true,
      liveRunning: true,
    },
  });
  await installFakeViewport(page);

  for (const [width, height] of [
    [360, 800],
    [320, 720],
  ] as Array<[number, number]>) {
    await page.setViewportSize({ width, height });
    await page.goto("/?session=session-live");
    const field = page.locator(".dp-composer-chat .dp-composer-input");
    await field.waitFor();
    // Прошлый круг (другая ширина) мог сохранить черновик — начинаем с чистого поля.
    await field.fill("");
    // Живой поток успевает отдать свой черновик (700 мс) — дальше лента стоит.
    await page.waitForTimeout(1_100);
    await expect
      .poll(async () => (await shape(page)).restToBottom, {
        message: `${width}: вход в сессию — у низа`,
      })
      .toBeLessThanOrEqual(2);

    await field.focus();
    await page.waitForTimeout(100);
    await setKeyboard(page, 300);
    // Сначала дождаться конца кривой DEF-297 (врезка = 300px): пин идёт кадр в кадр с ней.
    await expect
      .poll(
        async () =>
          await page.evaluate(() =>
            getComputedStyle(document.documentElement).getPropertyValue("--dp-vv-inset").trim(),
          ),
        { message: `${width}: врезка клавиатуры доехала (300px)`, timeout: 10_000 },
      )
      .toBe("300px");
    await expect
      .poll(async () => (await shape(page)).restToBottom, {
        message: `${width}: клавиатура поднята — лента у низа`,
        timeout: 10_000,
      })
      .toBeLessThanOrEqual(2);
    await page.waitForTimeout(150);
    const before = await shape(page);
    expect(before.focused, `${width}: поле в фокусе`).toBe(true);

    // Короткий текст в одну строку: композер НЕ растёт — значит и лента двигаться не вправе.
    await page.keyboard.type("проверка", { delay: 60 });
    await page.waitForTimeout(350);
    const after = await shape(page);

    expect(after.value, `${width}: набранное в поле`).toBe("проверка");
    expect(after.composerH, `${width}: композер не вырос`).toBe(before.composerH);
    expect(after.fieldH, `${width}: поле не выросло`).toBe(before.fieldH);
    expect(after.y, `${width}: страница не сдвинулась при наборе`).toBe(before.y);
    expect(after.lastTop, `${width}: лента не сдвинулась при наборе`).toBe(before.lastTop);
    expect(after.focused, `${width}: фокус остался в поле`).toBe(true);
  }
});
