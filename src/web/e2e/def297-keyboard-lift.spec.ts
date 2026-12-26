import { expect, test, type Page } from "@playwright/test";

// DEF-297 (вердикт владельца 14.12): при открытии клавиатуры чат и поле поднимаются ПЛАВНО —
// своя кривая 250–350 мс от первого события `visualViewport` (rAF-анимация врезки к цели), а не
// мгновенный скачок. Покадрово следовать за кривой ОС в вебе невозможно: ОС отдаёт лишь редкие
// события resize, промежуточных кадров клавиатуры нет — поэтому предел назван честно.
//
// Второе обещание: низ удерживается при открытой клавиатуре и во время live-потока — новые
// сообщения не уводят ленту от низа. Инварианты DEF-288 целы и проверяются его собственной
// спекой (композер над клавиатурой ≤8 px, без resize-события, прокрутка не смещает, скрытие
// вниз, браузерный flush). Здесь — `keyboard-step` (кривая) и `keyboard-live` (удержание).

type FakeViewport = EventTarget & {
  height: number;
  offsetTop: number;
  scale: number;
};

/** Подставной `visualViewport` (как в def288/w16): настоящий read-only, высоту задаёт проверка. */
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

/** Клавиатура высотой `px`: меняем высоту видимой области и шлём `resize`. */
async function setKeyboard(page: Page, px: number): Promise<void> {
  await page.evaluate((inset) => {
    const fake = (window as unknown as { __vv: FakeViewport }).__vv;
    fake.height = window.innerHeight - inset;
    fake.dispatchEvent(new Event("resize"));
  }, px);
}

type Shape = {
  innerHeight: number;
  vvHeight: number;
  inset: string;
  keyboard: string | null;
  composerTop: number | null;
  composerBottom: number | null;
  lastRowBottom: number | null;
  restToBottom: number;
};

/** Геометрия низа: композер, последняя строка ленты и остаток до низа страницы. */
async function shape(page: Page): Promise<Shape> {
  return page.evaluate(() => {
    const composer = document.querySelector(".dp-composer") as HTMLElement | null;
    const rows = document.querySelectorAll(".dp-feed li");
    const last = rows[rows.length - 1] as HTMLElement | undefined;
    const root = getComputedStyle(document.documentElement);
    const box = composer?.getBoundingClientRect();
    return {
      innerHeight: window.innerHeight,
      vvHeight: Math.round(window.visualViewport?.height ?? -1),
      inset: root.getPropertyValue("--dp-vv-inset").trim(),
      keyboard: document.documentElement.getAttribute("data-keyboard"),
      composerTop: box === undefined ? null : Math.round(box.top),
      composerBottom: box === undefined ? null : Math.round(box.bottom),
      lastRowBottom: last === undefined ? null : Math.round(last.getBoundingClientRect().bottom),
      restToBottom: Math.round(
        document.documentElement.scrollHeight - window.scrollY - window.innerHeight,
      ),
    };
  });
}

async function openLongSession(page: Page): Promise<void> {
  await page.goto("/?session=session-long");
  await expect(page.locator(".dp-feed li").last()).toBeVisible();
  // Длинная лента открывается у живого конца (DEF-286) — ждём, пока пин снимка устоится.
  await expect
    .poll(async () => (await shape(page)).restToBottom, { message: "вход в сессию — у низа" })
    .toBeLessThanOrEqual(2);
  await page.locator(".dp-composer textarea").focus();
}

test.beforeEach(async ({ page, request }) => {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "none",
      queue: "empty",
      liveRunning: true,
      task: "ok",
    },
  });
  await installFakeViewport(page);
});

test.describe("DEF-297: плавный подъём и удержание низа", () => {
  test("keyboard-step: кривая 250–350 мс, промежуточные кадры, низ удержан", async ({ page }) => {
    // Часы стенда — ПОД НАШИМ КОНТРОЛЕМ: в headless rAF под нагрузкой приходит пачками
    // (замер: кадры 123/131/143 → 400 мс), и по ним нельзя честно судить о кривой. `page.clock`
    // даёт ровные 16-мс кадры той же логике хука (rAF + performance.now), что и на телефоне.
    await page.clock.install();
    await openLongSession(page);

    // DEF-320 (tests-only): часы Playwright ИДУТ в реальном времени, пока не поставлены на паузу.
    // В полном прогоне между замером Date.now() и приходом pauseAt страница успевает сдвинуть
    // часы на десятки/сотни мс, и pauseAt(этот замер) падает «Cannot fast-forward to the past»
    // (два красных полных прогона r4). Держим это окно открытым (250 мс — как задержка полного
    // прогона) и целимся на 1 с вперёд от ТЕКУЩЕГО времени страницы: цель заведомо в будущем;
    // от соседних спек время не зависит — у каждого теста свой page и своя установка часов.
    const now = await page.evaluate(() => Date.now());
    await page.waitForTimeout(250);
    await page.clock.pauseAt(now + 1_000);

    const before = await shape(page);
    expect(before.inset, "до клавиатуры врезки нет").toBe("0px");
    expect(before.composerBottom, "композер у низа до подъёма").toBe(before.innerHeight);

    // resize — в том же evaluate, что и метка старта; дальше ведём время по 16 мс и после
    // каждого кадра читаем врезку, bottom композера и bottom последней строки ленты.
    await page.evaluate(() => {
      const fake = (window as unknown as { __vv: FakeViewport }).__vv;
      (window as unknown as { __liftStart: number }).__liftStart = performance.now();
      fake.height = window.innerHeight - 300;
      fake.dispatchEvent(new Event("resize"));
    });

    type Frame = { t: number; inset: string; composerBottom: number; lastBottom: number | null };
    const frames: Frame[] = [];
    for (let index = 0; index < 25; index += 1) {
      await page.clock.runFor(16);
      frames.push(
        await page.evaluate(() => {
          const root = document.documentElement;
          const composer = document.querySelector(".dp-composer") as HTMLElement;
          const rows = document.querySelectorAll(".dp-feed li");
          const last = rows[rows.length - 1] as HTMLElement | undefined;
          return {
            t: Math.round(
              performance.now() - (window as unknown as { __liftStart: number }).__liftStart,
            ),
            inset: root.style.getPropertyValue("--dp-vv-inset").trim(),
            composerBottom: Math.round(composer.getBoundingClientRect().bottom),
            lastBottom: last === undefined ? null : Math.round(last.getBoundingClientRect().bottom),
          };
        }),
      );
    }

    const values = frames.map((frame) => Number.parseInt(frame.inset, 10));
    expect(
      values.every((value) => Number.isFinite(value)),
      "кадры несут число врезки",
    ).toBe(true);
    // Промежуточные кадры: не 0 → 300 одним скачком.
    const middle = values.filter((value) => value > 0 && value < 300);
    expect(
      new Set(middle).size,
      `промежуточных значений врезки ≥4 (увидели ${[...new Set(middle)].slice(0, 8).join(", ")})`,
    ).toBeGreaterThanOrEqual(4);
    for (let index = 1; index < values.length; index += 1) {
      expect(values[index], "подъём без отката назад").toBeGreaterThanOrEqual(values[index - 1]!);
    }
    // Поле тоже едет, а не прыгает: bottom композера принимает промежуточные положения.
    const composerMiddle = frames
      .map((frame) => frame.composerBottom)
      .filter((bottom) => bottom > before.innerHeight - 300 && bottom < before.innerHeight);
    expect(
      new Set(composerMiddle).size,
      "композер проходит промежуточные положения",
    ).toBeGreaterThanOrEqual(4);
    // Последняя строка ленты поднимается вместе с низом (чат едет той же кривой), а не остаётся
    // под клавиатурой на время анимации.
    const lastMiddle = frames
      .map((frame) => frame.lastBottom)
      .filter(
        (bottom): bottom is number =>
          bottom !== null && bottom < (before.lastRowBottom ?? Infinity),
      );
    expect(
      new Set(lastMiddle).size,
      "лента поднимается вместе с композером",
    ).toBeGreaterThanOrEqual(3);

    // Длительность: от старта (первое событие) до первого кадра с целью. Номинал кривой 300 мс;
    // округление до px закрывает её раньше, страховочный таймер — не позже 300 мс.
    const settle = frames.find((frame) => frame.inset === "300px");
    expect(settle, "врезка доехала до 300px").toBeDefined();
    const duration = settle!.t;
    expect(duration, `длительность подъёма ${duration} мс — не короче 250`).toBeGreaterThanOrEqual(
      250,
    );
    expect(duration, `длительность подъёма ${duration} мс — не длиннее 350`).toBeLessThanOrEqual(
      350,
    );

    const after = await shape(page);
    console.log(
      `DEF297 keyboard-step: duration=${duration}ms, intermediate=${new Set(middle).size}, composer=${before.composerBottom}→${after.composerBottom}, lastRow=${before.lastRowBottom}→${after.lastRowBottom}, rest=${after.restToBottom}`,
    );
    expect(after.inset, "врезка = клавиатуре").toBe("300px");
    expect(after.keyboard, "признак клавиатуры включён").toBe("on");
    expect(
      after.composerBottom! - after.vvHeight,
      "композер над клавиатурой ≤8 px",
    ).toBeLessThanOrEqual(8);
    expect(
      after.composerBottom! - after.vvHeight,
      "композер не под клавиатурой",
    ).toBeGreaterThanOrEqual(-8);
    expect(after.restToBottom, "страница у своего низа").toBeLessThanOrEqual(2);
    expect(after.lastRowBottom, "последняя строка выше композера").not.toBeNull();
    expect(after.lastRowBottom!, "лента не под композером").toBeLessThanOrEqual(
      after.composerTop! + 1,
    );
  });

  test("keyboard-live: с открытой клавиатурой новые сообщения держат низ", async ({
    page,
    request,
  }) => {
    await openLongSession(page);
    await setKeyboard(page, 300);
    await expect
      .poll(async () => (await shape(page)).inset, { message: "клавиатура учтена" })
      .toBe("300px");
    // Концевая пауза кривой: к этому мигу уже стоит цель, а пин догоняет рост страницы.
    await expect
      .poll(async () => (await shape(page)).restToBottom, {
        message: "после подъёма страница у низа",
      })
      .toBeLessThanOrEqual(2);

    const opened = await shape(page);
    expect(opened.keyboard, "признак клавиатуры на корне").toBe("on");
    expect(
      opened.composerBottom! - opened.vvHeight,
      "композер над клавиатурой ≤8 px",
    ).toBeLessThanOrEqual(8);
    expect(opened.restToBottom, "после подъёма страница у низа").toBeLessThanOrEqual(2);
    expect(opened.lastRowBottom!, "последняя строка над композером").toBeLessThanOrEqual(
      opened.composerTop! + 1,
    );

    // LIVE-ПОТОК: два новых сообщения приходят при ОТКРЫТОЙ клавиатуре.
    const pushed = await request.post("/__mock/push", { data: { count: 2 } });
    const { last } = (await pushed.json()) as { last: number };
    await expect(page.getByText(`Новое сообщение ${last}.`), "живое доехало").toBeVisible();

    await expect
      .poll(async () => (await shape(page)).restToBottom, { message: "новые записи держат низ" })
      .toBeLessThanOrEqual(2);
    await expect
      .poll(
        async () => {
          const current = await shape(page);
          return current.lastRowBottom! - current.composerTop!;
        },
        { message: "новая строка не ушла под композер" },
      )
      .toBeLessThanOrEqual(1);
    const live = await shape(page);
    expect(live.inset, "клавиатура осталась открытой").toBe("300px");
    expect(live.keyboard).toBe("on");
    expect(live.composerBottom, "композер не уехал от клавиатуры").toBe(opened.composerBottom);
    expect(live.composerBottom! - live.vvHeight, "зазор ≤8 px и после потока").toBeLessThanOrEqual(
      8,
    );
    expect(live.restToBottom, "лента всё ещё у своего низа").toBeLessThanOrEqual(2);
    expect(live.lastRowBottom, "новая последняя строка выше композера").not.toBeNull();
    expect(live.lastRowBottom!, "новая строка видна над клавиатурой").toBeLessThanOrEqual(
      live.vvHeight,
    );
    console.log(
      `DEF297 keyboard-live: gap=${opened.composerBottom! - opened.vvHeight}, openedRest=${opened.restToBottom}, openedLastComposer=${opened.lastRowBottom! - opened.composerTop!}; liveRest=${live.restToBottom}, liveLastComposer=${live.lastRowBottom! - live.composerTop!}, inset=${live.inset}`,
    );
    // Орган «к последнему» не появился: человек оставался внизу.
    await expect(page.locator(".dp-tolast"), "органа «к последнему» нет").toHaveCount(0);
  });
});
