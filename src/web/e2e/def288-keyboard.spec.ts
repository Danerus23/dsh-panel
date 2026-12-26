import { expect, test, type Page } from "@playwright/test";

// DEF-288 (живая приёмка владельца 13.12 ~22:39, кадр сессии с клавиатурой): в WebAPK при начале
// ввода стек оставался там, где владелец начал ввод (середина экрана), с большим зазором до верх
// клавиатуры; после скрытия клавиатуры возвращался вниз.
//
// Причина (код + замер стендом): врезка `--dp-vv-inset` пересчитывалась ТОЛЬКО по
// `visualViewport.resize`. В установленном приложении клавиатура может подняться без этого события
// (или событие приходит раньше, чем layout-высота досчитала новую), и застывшая врезка оставляет
// стек на прежнем месте — ровно «середина экрана + зазор». Формула DEF-273 (только высота, без
// offsetTop) верная; не хватало ТРИГГЕРОВ и досева после них.
//
// Норма: с открытой клавиатурой стек стоит НЕПОСРЕДСТВЕННО над её верхом (зазор ≤8 px), прокрутка
// ленты его не смещает, скрытие клавиатуры возвращает к низу; браузерный путь без клавиатуры —
// flush к низу (DEF-270 не сломан).

type FakeViewport = EventTarget & {
  height: number;
  offsetTop: number;
  scale: number;
  pageTop: number;
};

/** Подставной `visualViewport` (как в t11/w16): настоящий read-only, высоту задаёт проверка. */
async function installFakeViewport(page: Page): Promise<void> {
  await page.addInitScript(() => {
    const fake = new EventTarget() as EventTarget & {
      height: number;
      offsetTop: number;
      scale: number;
      pageTop: number;
    };
    fake.height = window.innerHeight;
    fake.offsetTop = 0;
    fake.scale = 1;
    fake.pageTop = 0;
    Object.defineProperty(window, "visualViewport", { configurable: true, get: () => fake });
    (window as unknown as { __vv: typeof fake }).__vv = fake;
  });
}

/** Клавиатура с высотой `px`: меняем высоту видимой области; `fire` — слать ли `resize`. */
async function setKeyboard(page: Page, px: number, fire: boolean): Promise<void> {
  await page.evaluate(
    ({ inset, withEvent }) => {
      const fake = (window as unknown as { __vv: FakeViewport }).__vv;
      fake.height = window.innerHeight - inset;
      if (withEvent) fake.dispatchEvent(new Event("resize"));
    },
    { inset: px, withEvent: fire },
  );
}

/** Геометрия низа: композер против «верха клавиатуры» = высоты видимой области. */
async function shape(page: Page) {
  return page.evaluate(() => {
    const composer = document.querySelector(".dp-composer") as HTMLElement | null;
    if (composer === null) throw new Error("композер не найден");
    const root = getComputedStyle(document.documentElement);
    const box = composer.getBoundingClientRect();
    return {
      innerHeight: window.innerHeight,
      composerBottom: Math.round(box.bottom),
      vvHeight: Math.round(window.visualViewport?.height ?? -1),
      inset: root.getPropertyValue("--dp-vv-inset").trim(),
      keyboard: document.documentElement.getAttribute("data-keyboard"),
    };
  });
}

async function openSession(page: Page): Promise<void> {
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-composer textarea")).toBeVisible();
  await page.waitForTimeout(200);
}

test.describe("DEF-288: стек над клавиатурой", () => {
  test("клавиатура поднята — композер над её верхом ≤8 px", async ({ page }) => {
    await installFakeViewport(page);
    await openSession(page);

    await setKeyboard(page, 300, true);
    // DEF-297: врезка едет своей кривой 300 мс — ждём её конец (400 > 300), а не мгновенный скачок.
    await page.waitForTimeout(400);

    const m = await shape(page);
    expect(m.inset, "врезка = высота клавиатуры").toBe("300px");
    expect(m.keyboard, "признак клавиатуры включён").toBe("on");
    expect(m.composerBottom - m.vvHeight, "зазор композер → верх клавиатуры").toBeLessThanOrEqual(
      8,
    );
    expect(
      m.composerBottom - m.vvHeight,
      "композер не уезжает под клавиатуру",
    ).toBeGreaterThanOrEqual(-8);
  });

  test("клавиатура без события resize: фокус + досев догоняют врезку", async ({ page }) => {
    // В WebAPK `visualViewport.resize` при фокусе может не прийти (или прийти раньше layout-высоты).
    // Проверка меняет высоту видимой области БЕЗ события: пересчёт обязан случиться по фокусу и
    // досеву (DEF-288), иначе стек остаётся на месте начала ввода.
    await installFakeViewport(page);
    await openSession(page);

    await page.locator(".dp-composer textarea").focus();
    await setKeyboard(page, 300, false);
    await page.waitForTimeout(800);

    const m = await shape(page);
    expect(m.inset, "врезка догнала клавиатуру без resize-события").toBe("300px");
    expect(m.composerBottom - m.vvHeight, "зазор ≤8 px").toBeLessThanOrEqual(8);
  });

  test("прокрутка ленты с клавиатурой не смещает композер", async ({ page }) => {
    await installFakeViewport(page);
    await openSession(page);
    await setKeyboard(page, 300, true);
    await page.waitForTimeout(400); // DEF-297: конец кривой врезки

    const before = await shape(page);
    await page.evaluate(() => {
      // DEF-302: прокрутка САМОЙ СТРАНИЦЫ (offsetTop видимой области не меняется) — стек стоит
      // на месте. Панорамирование видимой области (offsetTop) — отдельное обещание, его стережёт
      // named `def302`: там композер обязан ехать к видимому низу.
      window.scrollTo(0, 200);
    });
    await page.waitForTimeout(250);
    const after = await shape(page);

    expect(after.inset, "прокрутка страницы не меняет врезку").toBe(before.inset);
    expect(after.composerBottom, "композер не сдвинулся прокруткой страницы").toBe(
      before.composerBottom,
    );
  });

  test("скрытие клавиатуры возвращает композер к низу", async ({ page }) => {
    await installFakeViewport(page);
    await openSession(page);
    await setKeyboard(page, 300, true);
    await page.waitForTimeout(400); // DEF-297: конец кривой подъёма

    await setKeyboard(page, 0, true);
    await page.waitForTimeout(400); // DEF-297: конец кривой спуска

    const m = await shape(page);
    expect(m.inset, "врезка снята").toBe("0px");
    expect(m.keyboard).toBe("off");
    expect(m.innerHeight - m.composerBottom, "композер у низа").toBeLessThanOrEqual(1);
  });

  test("браузерный путь без клавиатуры — flush к низу (DEF-270 цел)", async ({ page }) => {
    await openSession(page);
    const m = await shape(page);
    expect(m.inset).toBe("0px");
    expect(m.innerHeight - m.composerBottom, "зазор до низа ≤1 px").toBeLessThanOrEqual(1);
  });
});
