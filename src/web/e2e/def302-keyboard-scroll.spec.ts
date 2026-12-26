import { expect, test, type Page } from "@playwright/test";

// DEF-302 (вердикт владельца 14.12): прокрутка чата при ОТКРЫТОЙ клавиатуре не отрывает композер
// от клавиатуры и не создаёт пустоту под лентой. Причина — `visualViewport.offsetTop`: видимая
// область может быть сдвинута вниз внутри layout-вьюпорта (`position: fixed` считается от
// layout-вьюпорта), поэтому её низ — `offsetTop + height`, а подъём органов —
// `layoutHeight − offsetTop − height` = высота клавиатуры − offsetTop.
//
// DEF-302 уточняет формулу DEF-273 (та запрещала offsetTop): живая приёмка показала, что без
// него при сдвинутой видимой области композер остаётся выше клавиатуры, а страница резервирует
// лишние 300 px — под лентой пустота. Инварианты DEF-288/297 остаются: высота клавиатуры —
// анимируемая 300-мс кривая; меняется ТОЛЬКО offsetTop (панорамирование при прокрутке) —
// подъём применяется сразу, без кривой, и композер приклеен к видимому низу кадр в кадр.

type FakeViewport = EventTarget & {
  height: number;
  offsetTop: number;
  scale: number;
};

/** Подставной `visualViewport` (как в def288/def297): настоящий read-only, поля задаёт проверка. */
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

/** Клавиатура высотой `px`: меняем высоту видимой области (offsetTop не трогаем) и шлём resize. */
async function setKeyboard(page: Page, px: number): Promise<void> {
  await page.evaluate((inset) => {
    const fake = (window as unknown as { __vv: FakeViewport }).__vv;
    fake.height = window.innerHeight - inset;
    fake.dispatchEvent(new Event("resize"));
  }, px);
}

/** Панорамирование видимой области на `pan` px (прокрутка чата с открытой клавиатурой). */
async function setPan(page: Page, pan: number): Promise<void> {
  await page.evaluate((offset) => {
    const fake = (window as unknown as { __vv: FakeViewport }).__vv;
    fake.offsetTop = offset;
    fake.dispatchEvent(new Event("scroll"));
  }, pan);
}

type Shape = {
  innerHeight: number;
  vvHeight: number;
  vvOffsetTop: number;
  inset: string;
  kb: string;
  keyboard: string | null;
  composerTop: number;
  composerBottom: number;
  stackBottom: number;
  lastRowBottom: number;
  restToBottom: number;
  paddingBottom: number;
  reserve: number;
};

/** Геометрия низа в layout-координатах + переменные врезки. */
async function shape(page: Page): Promise<Shape> {
  return page.evaluate(() => {
    const composer = document.querySelector(".dp-composer") as HTMLElement;
    const stack = document.querySelector(".dp-bottom") as HTMLElement | null;
    const pageRoot = document.querySelector("main.dp-page") as HTMLElement;
    const rows = document.querySelectorAll(".dp-feed li");
    const last = rows[rows.length - 1] as HTMLElement;
    const rootStyle = getComputedStyle(document.documentElement);
    const box = composer.getBoundingClientRect();
    return {
      innerHeight: window.innerHeight,
      vvHeight: Math.round(window.visualViewport?.height ?? -1),
      vvOffsetTop: Math.round(window.visualViewport?.offsetTop ?? -1),
      inset: rootStyle.getPropertyValue("--dp-vv-inset").trim(),
      kb: rootStyle.getPropertyValue("--dp-vv-kb").trim(),
      keyboard: document.documentElement.getAttribute("data-keyboard"),
      composerTop: Math.round(box.top),
      composerBottom: Math.round(box.bottom),
      stackBottom: stack === null ? -1 : Math.round(stack.getBoundingClientRect().bottom),
      lastRowBottom: Math.round(last.getBoundingClientRect().bottom),
      restToBottom: Math.round(
        document.documentElement.scrollHeight - window.scrollY - window.innerHeight,
      ),
      paddingBottom: Number.parseFloat(getComputedStyle(pageRoot).paddingBottom),
      reserve: Number.parseFloat(rootStyle.getPropertyValue("--dp-bottom-reserve")),
    };
  });
}

async function openLongSession(page: Page): Promise<void> {
  await page.goto("/?session=session-long");
  await expect(page.locator(".dp-feed li").last()).toBeVisible();
  await expect
    .poll(async () => (await shape(page)).restToBottom, { message: "вход в сессию — у низа" })
    .toBeLessThanOrEqual(2);
  await page.locator(".dp-composer textarea").focus();
}

/** Открыть клавиатуру 300 px и дождаться конца кривой DEF-297 (и низа ленты). */
async function openKeyboard(page: Page): Promise<Shape> {
  await setKeyboard(page, 300);
  await expect
    .poll(async () => (await shape(page)).inset, { message: "клавиатура учтена (300px)" })
    .toBe("300px");
  await expect
    .poll(async () => (await shape(page)).restToBottom, { message: "лента у низа" })
    .toBeLessThanOrEqual(2);
  return shape(page);
}

/** На каждый сдвиг видимой области: композер у её низа, пустоты под лентой нет. */
async function expectGlued(page: Page, pan: number): Promise<Shape> {
  await expect
    .poll(async () => (await shape(page)).inset, { message: `врезка при offsetTop=${pan}` })
    .toBe(`${300 - pan}px`);
  await expect
    .poll(async () => (await shape(page)).restToBottom, {
      message: `низ ленты при offsetTop=${pan}`,
    })
    .toBeLessThanOrEqual(2);
  const m = await shape(page);
  const visibleBottom = m.vvOffsetTop + m.vvHeight;
  expect(m.keyboard, "клавиатура всё ещё поднята").toBe("on");
  expect(m.kb, "высота клавиатуры в --dp-vv-kb не зависит от сдвига").toBe("300px");
  expect(
    m.composerBottom - visibleBottom,
    `композер над клавиатурой ≤8 px (offsetTop=${pan})`,
  ).toBeLessThanOrEqual(8);
  expect(
    m.composerBottom - visibleBottom,
    `композер не под клавиатурой (offsetTop=${pan})`,
  ).toBeGreaterThanOrEqual(-8);
  expect(m.stackBottom, "низ стека = видимый низ").toBe(visibleBottom);
  // Пустоты под лентой нет: последняя реплика стоит над композером с дыханием 12 px,
  // а страница резервирует ровно запас стека + ЭФФЕКТИВНУЮ врезку (не полную клавиатуру).
  const breath = m.composerTop - m.lastRowBottom;
  expect(breath, `лента не под композером (offsetTop=${pan})`).toBeGreaterThanOrEqual(0);
  expect(breath, `под лентой нет пустоты (offsetTop=${pan})`).toBeLessThanOrEqual(16);
  expect(
    m.paddingBottom - m.reserve,
    `резерв страницы = эффективная врезка (offsetTop=${pan})`,
  ).toBeCloseTo(300 - pan, 0);
  return m;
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

test.describe("DEF-302: прокрутка с открытой клавиатурой", () => {
  test("offsetTop учтён: композер у видимого низа, пустоты под лентой нет", async ({ page }) => {
    await openLongSession(page);
    const opened = await openKeyboard(page);
    expect(opened.inset, "без сдвига врезка = клавиатуре").toBe("300px");
    expect(opened.composerBottom - opened.vvHeight, "до сдвига — зазор ≤8").toBeLessThanOrEqual(8);

    // Прокрутка чата с открытой клавиатурой двигает видимую область: offsetTop растёт до
    // высоты клавиатуры (видимый низ уходит вниз по layout-вьюпорту), затем возвращается.
    for (const pan of [100, 200, 300, 150, 0]) {
      await setPan(page, pan);
      const m = await expectGlued(page, pan);
      expect(m.vvOffsetTop, "сценарий: offsetTop применён").toBe(pan);
    }
  });

  test("прокрутка ленты вверх при открытой клавиатуре не отрывает композер", async ({ page }) => {
    await openLongSession(page);
    await openKeyboard(page);
    await setPan(page, 150);
    await expectGlued(page, 150);

    // Человек листает ленту ВВЕРХ (не у низа): композер всё равно у видимого низа.
    await page.evaluate(() => window.scrollTo(0, 200));
    await page.waitForTimeout(150);
    const mid = await shape(page);
    const visibleBottom = mid.vvOffsetTop + mid.vvHeight;
    expect(mid.restToBottom, "лента прокручена вверх — не у низа").toBeGreaterThan(2);
    expect(
      mid.composerBottom - visibleBottom,
      "композер у видимого низа и при прокрутке вверх",
    ).toBeLessThanOrEqual(8);
    expect(mid.composerBottom - visibleBottom).toBeGreaterThanOrEqual(-8);
    expect(mid.inset, "врезка не зависит от положения прокрутки").toBe("150px");
  });
});
