import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// DEF-358 (находка владельца 28.12 ~22:56, сборка 2.6.1+phone-hygiene): «при отмотке к самому верху
// липкая шапка уезжает вниз, над ней чёрный зазор». Причина: `useKeyboardInset` писал
// `--dp-vv-top = visualViewport.offsetTop` безусловно на каждый `scroll`/`resize` вьюпорта, а на
// верхнем (rubber-band) overscroll видимая область на миг сдвигается вниз (`offsetTop` > 0) при
// ЗАКРЫТОЙ клавиатуре → шапка `.dp-head-session` (`top: var(--dp-vv-top, 0px)`) уезжала от верха.
// Врезка снизу такую защиту уже получила (t14: `bottomInset()` — только настоящая клавиатура),
// у верха её не было.
// Фикс: `--dp-vv-top` = offsetTop ТОЛЬКО при подлинной панораме — открытая клавиатура
// (`bottomInset() > 0`, тот же порог 200 px) или щипок (`scale > 1`); иначе 0px и шапка у верха.
// DEF-324 (клавиатура панорамирует → шапка у верха ВИДИМОЙ области) и DEF-302 (`--dp-vv-inset`)
// сохранены — второй тест это же проверяет.
// Стенд: подставной `visualViewport` (как в def329-324): bounce — offsetTop без клавиатуры.

const BASE = {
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
  steady: false,
  liveRunning: true,
} as const;

async function scenario(
  request: APIRequestContext,
  extra: Record<string, unknown> = {},
): Promise<void> {
  const response = await request.post("/__mock/scenario", { data: { ...BASE, ...extra } });
  expect(response.ok(), "сценарий стенда применён").toBe(true);
  await request.post("/__mock/s3-reset", { data: {} });
}

test.afterEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { steady: false, liveRunning: true, question: "none", queue: "empty" },
  });
  await request.post("/__mock/s3-reset", { data: {} });
});

type FakeViewport = EventTarget & { height: number; offsetTop: number; scale: number };

/** Подставной `visualViewport`: настоящий read-only; высоту и панораму задаёт проверка. */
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

/** Панорама видимой области (DEF-302): браузер сдвинул visualViewport внутрь layout-вьюпорта. */
async function setPan(page: Page, px: number): Promise<void> {
  await page.evaluate((top) => {
    const fake = (window as unknown as { __vv: FakeViewport }).__vv;
    fake.offsetTop = top;
    fake.dispatchEvent(new Event("scroll"));
    fake.dispatchEvent(new Event("resize"));
  }, px);
}

/** Верхний rubber-band (DEF-358): клавиатуры нет, видимая область на миг сдвинута вниз. */
async function setBounce(page: Page, px: number): Promise<void> {
  await page.evaluate((top) => {
    const fake = (window as unknown as { __vv: FakeViewport }).__vv;
    fake.offsetTop = top;
    fake.dispatchEvent(new Event("scroll"));
    fake.dispatchEvent(new Event("resize"));
  }, px);
}

type HeadShape = {
  headTop: number | null;
  headBottom: number | null;
  cssTop: string;
  vvTopVar: string;
  vvTop: number;
  fromVisibleTop: number | null;
  keyboard: string | null;
  inset: string;
  y: number;
  rest: number;
};

/** Шапка: её верх, --dp-vv-top, смещение относительно верха ВИДИМОЙ области и состояние страницы. */
async function header(page: Page): Promise<HeadShape> {
  return page.evaluate(() => {
    const head = document.querySelector(".dp-head-session") as HTMLElement | null;
    const cs = head === null ? null : getComputedStyle(head);
    const r = head === null ? null : head.getBoundingClientRect();
    const root = document.documentElement;
    const vv = window.visualViewport;
    return {
      headTop: r === null ? null : Math.round(r.top),
      headBottom: r === null ? null : Math.round(r.bottom),
      cssTop: cs?.top ?? "",
      vvTopVar: getComputedStyle(root).getPropertyValue("--dp-vv-top").trim(),
      vvTop: Math.round(vv?.offsetTop ?? 0),
      fromVisibleTop: r === null ? null : Math.round(r.top - (vv?.offsetTop ?? 0)),
      keyboard: root.getAttribute("data-keyboard"),
      inset: getComputedStyle(root).getPropertyValue("--dp-vv-inset").trim(),
      y: Math.round(window.scrollY),
      rest: Math.round(root.scrollHeight - window.scrollY - window.innerHeight),
    };
  });
}

/** Открыть длинную сессию у живого конца (DEF-286). */
async function openLongSession(page: Page): Promise<void> {
  await page.goto("/?session=session-long");
  await expect(page.locator(".dp-feed > li").last()).toBeVisible();
  await expect
    .poll(async () => (await header(page)).rest, { message: "вход в сессию — у низа" })
    .toBeLessThanOrEqual(2);
}

test("DEF-358: отмотка к самому верху + overscroll — шапка на месте, чёрного зазора нет", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 320, height: 792 });
  await scenario(request);
  await installFakeViewport(page);
  await openLongSession(page);

  const head = page.locator(".dp-head-session");
  await expect(head, "шапка сессии на месте").toBeVisible();

  // Отмотка к самому верху — жестом человека (колесо вверх), чтобы `stick` снимался, как в жизни.
  await page.evaluate(() => {
    window.dispatchEvent(
      new WheelEvent("wheel", { deltaY: -1_000_000, bubbles: true, cancelable: true }),
    );
    window.scrollTo(0, 0);
  });
  await page.waitForTimeout(300);
  await expect
    .poll(async () => (await header(page)).y, { message: "страница у самого верха" })
    .toBe(0);
  await page.waitForTimeout(100);
  const atTop = await header(page);
  expect(atTop.vvTopVar, "у верха без клавиатуры --dp-vv-top = 0").toBe("0px");
  // Шапка на своём месте (у страницы сверху поле 54 px — `.dp-page`), не вытолкнута вниз.
  const naturalTop = atTop.headTop ?? -1;
  expect(naturalTop, "шапка у страницы (natural top)").toBeGreaterThanOrEqual(0);
  expect(atTop.cssTop, "без панорамы top шапки — 0px").toBe("0px");

  // Верхний rubber-band: видимая область на миг сдвигается вниз (offsetTop > 0), клавиатура закрыта.
  // До фикса каждый такой кадр писал в --dp-vv-top 40/120/160 и уводил шапку вниз.
  for (const bounce of [40, 120, 160]) {
    await setBounce(page, bounce);
    await page.waitForTimeout(60);
    const m = await header(page);
    expect(m.vvTop, `стенд: bounce ${bounce} — offsetTop видимой области`).toBe(bounce);
    expect(m.vvTopVar, `bounce ${bounce}: --dp-vv-top не следует за overscroll`).toBe("0px");
    expect(m.cssTop, `bounce ${bounce}: top шапки — 0px`).toBe("0px");
    expect(
      m.headTop,
      `bounce ${bounce}: шапка на месте (не уезжает вниз; natural top ${naturalTop})`,
    ).toBe(naturalTop);
    expect(m.keyboard, `bounce ${bounce}: клавиатуры нет`).toBe("off");
    expect(m.y, `bounce ${bounce}: страница всё ещё у верха`).toBe(0);
  }

  // Палец отпущен: видимая область вернулась — состояние прежнее.
  await setBounce(page, 0);
  await page.waitForTimeout(100);
  const released = await header(page);
  expect(released.vvTopVar, "после отпускания --dp-vv-top = 0").toBe("0px");
  expect(released.headTop, "после отпускания шапка на месте").toBe(naturalTop);
  console.log(
    `DEF358: bounce 0/40/120/160 → --dp-vv-top ${atTop.vvTopVar}/${released.vvTopVar}; headTop natural=${naturalTop} released=${released.headTop}; y=${released.y}`,
  );
});

test("DEF-358: клавиатура по-прежнему панорамирует шапку (DEF-324 сохранён)", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 320, height: 792 });
  await scenario(request);
  await installFakeViewport(page);
  await openLongSession(page);

  const field = page.locator(".dp-composer .dp-composer-input");
  await field.focus();
  await page.waitForTimeout(100);
  await setKeyboard(page, 300);
  await expect
    .poll(async () => (await header(page)).inset, { message: "клавиатура учтена (300px)" })
    .toBe("300px");
  await expect
    .poll(async () => (await header(page)).rest, { message: "страница у низа" })
    .toBeLessThanOrEqual(2);

  // Клавиатура панорамирует visualViewport (offsetTop 297) — шапка обязана стоять у верха ВИДИМОЙ
  // области, как в DEF-324: ворота DEF-358 открыты настоящей клавиатуре.
  await setPan(page, 297);
  await expect
    .poll(async () => (await header(page)).vvTopVar, {
      message: "--dp-vv-top следует за offsetTop при клавиатуре",
    })
    .toBe("297px");
  await page.waitForTimeout(400);

  const m = await header(page);
  expect(m.keyboard, "признак клавиатуры включён").toBe("on");
  expect(m.headTop, `шапка у верха видимой области (top=${m.headTop}, visibleTop=${m.vvTop})`).toBe(
    m.vvTop,
  );
  expect(m.fromVisibleTop, "шапка у верха ВИДИМОЙ области").toBe(0);
  console.log(
    `DEF358-kb: head=${m.headTop}..${m.headBottom} cssTop=${m.cssTop}; vvTop=${m.vvTop}; vv-top-var=${m.vvTopVar}; inset=${m.inset}`,
  );
});
