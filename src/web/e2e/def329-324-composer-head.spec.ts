import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// DEF-329 и DEF-324 (живые находки владельца 16.12, семья «клавиатура/композер»).
//
// DEF-329: «при наборе композер налазит на текст чата — лента не сдвигается плавно». Замер CDP (Fold,
// 16.12): до набора композер 62 (top 731), последнее сообщение bottom 719 → зазор 12; после набора
// 113 знаков композер вырос до 150 (top 643), `--dp-bottom-reserve` 62→150, НО scrollY 5759 не
// изменился и последнее сообщение осталось bottom 719 → перекрытие 76 px. Причина: рост композера
// (запаса) поднимает pin-to-bottom (эффект `[reserve]` в SessionScreen), но сторож якоря фокуса
// `useKeyboardInset` на вводе возвращает страницу к СТАРОМУ якорю фокуса — и пин отменяется.
// Фикс: у низа (stick=true) якорь учитывает рост запаса снизу: цель возврата = якорь + рост
// `--dp-bottom-reserve` с мига фокуса; лента плавно допинивается, последнее сообщение — над композером.
//
// DEF-324: «при начале печати шапка уезжает вверх, клавиатура с композером выталкивает». Замер CDP
// (Fold, 16.12): шапка `position:sticky; top:0` привязана к LAYOUT-вьюпорту (head top 0..78),
// клавиатура панорамирует visualViewport вниз (`offsetTop 297`, height 490) → шапка ВЫШЕ видимой
// области 297..787. Фикс: `useKeyboardInset` пишет `--dp-vv-top = visualViewport.offsetTop`, а
// `.dp-head-session` стоит на `top: var(--dp-vv-top, 0px)` — шапка у верха ВИДИМОЙ области.
//
// Стенд: подставной `visualViewport` (как в def297/def311/def314) — клавиатура меняет высоту, панорама
// (DEF-302) — offsetTop. Стендовая лента `session-long` — та же, что в замерах владельца.
// Инварианты: DEF-284 (зазор 12), DEF-286 (вход у низа), DEF-297/302/311/314 — своими спеками.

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

type Shape = {
  innerHeight: number;
  vvHeight: number;
  vvTop: number;
  vvTopVar: string;
  inset: string;
  keyboard: string | null;
  composerH: number;
  composerTop: number;
  lastBottom: number;
  reserve: number;
  docH: number;
  y: number;
  rest: number;
  value: string;
};

/** Геометрия низа: композер, последняя строка ленты (в потоке, не портал), запас и вьюпорты. */
async function shape(page: Page): Promise<Shape> {
  return page.evaluate(() => {
    const composer = document.querySelector(".dp-composer") as HTMLElement | null;
    const rows = [...document.querySelectorAll(".dp-feed > li")].filter(
      (row) => row.getBoundingClientRect().height > 0,
    );
    const last = rows[rows.length - 1] as HTMLElement | undefined;
    const root = document.documentElement;
    const cs = getComputedStyle(root);
    const box = composer?.getBoundingClientRect();
    const field = document.querySelector(
      ".dp-composer .dp-composer-input",
    ) as HTMLTextAreaElement | null;
    const vv = window.visualViewport;
    return {
      innerHeight: window.innerHeight,
      vvHeight: Math.round(vv?.height ?? -1),
      vvTop: Math.round(vv?.offsetTop ?? 0),
      vvTopVar: cs.getPropertyValue("--dp-vv-top").trim(),
      inset: cs.getPropertyValue("--dp-vv-inset").trim(),
      keyboard: root.getAttribute("data-keyboard"),
      composerH: box === undefined ? 0 : Math.round(box.height),
      composerTop: box === undefined ? 0 : Math.round(box.top),
      lastBottom: last === undefined ? 0 : Math.round(last.getBoundingClientRect().bottom),
      reserve: Number.parseFloat(cs.getPropertyValue("--dp-bottom-reserve")),
      docH: root.scrollHeight,
      y: Math.round(window.scrollY),
      rest: Math.round(root.scrollHeight - window.scrollY - window.innerHeight),
      value: field?.value ?? "",
    };
  });
}

/** Открыть длинную сессию у живого конца (DEF-286) и дать пину снимка устояться. */
async function openLongSession(page: Page): Promise<void> {
  await page.goto("/?session=session-long");
  await expect(page.locator(".dp-feed > li").last()).toBeVisible();
  await expect
    .poll(async () => (await shape(page)).rest, { message: "вход в сессию — у низа" })
    .toBeLessThanOrEqual(2);
}

test("DEF-329: рост композера не перекрывает последнее сообщение", async ({ page, request }) => {
  await page.setViewportSize({ width: 320, height: 792 });
  await scenario(request);
  await installFakeViewport(page);
  await openLongSession(page);

  const field = page.locator(".dp-composer .dp-composer-input");
  await field.focus();
  await page.waitForTimeout(100);
  await setKeyboard(page, 300);
  await expect
    .poll(async () => (await shape(page)).inset, { message: "клавиатура учтена (300px)" })
    .toBe("300px");
  await expect
    .poll(async () => (await shape(page)).rest, {
      message: "у низа после подъёма клавиатуры",
    })
    .toBeLessThanOrEqual(2);
  await page.waitForTimeout(400);

  const before = await shape(page);
  expect(before.keyboard, "признак клавиатуры включён").toBe("on");
  expect(before.composerTop - before.lastBottom, "до набора — дыхание 12").toBe(12);

  // Набор в несколько строк: поле растёт до 6 строк, композер и запас снизу — вместе с ним.
  await page.keyboard.insertText("строка один\nстрока два\nстрока три\nстрока четыре");
  await page.waitForTimeout(800);
  const after = await shape(page);

  expect(after.value, "текст в поле").toContain("строка четыре");
  expect(after.composerH, "композер вырос от набора").toBeGreaterThan(before.composerH + 40);
  expect(after.reserve, "запас снизу вырос вместе с композером").toBeGreaterThan(
    before.reserve + 40,
  );
  expect(after.y - before.y, "scrollY догнал рост запаса (повторный пин к новому низу)").toBe(
    Math.round(after.reserve - before.reserve),
  );
  // ГЛАВНОЕ: последняя строка ленты — над композером, перекрытия нет (замер DEF-329: было 76 px).
  const overlap = after.lastBottom - after.composerTop;
  expect(overlap, `перекрытие последней строки композером = ${overlap} px`).toBeLessThanOrEqual(0);
  expect(after.rest, "страница у низа после роста композера").toBeLessThanOrEqual(2);
  expect(
    after.composerTop - after.lastBottom,
    "дыхание ленты у низа сохранено (12 px, DEF-284)",
  ).toBeLessThanOrEqual(12);
  expect(
    after.composerTop - after.lastBottom,
    "последняя строка не уехала под композер",
  ).toBeGreaterThanOrEqual(0);
  console.log(
    `DEF329: before composer=${before.composerTop}/${before.composerH} last=${before.lastBottom} reserve=${before.reserve} y=${before.y}; after composer=${after.composerTop}/${after.composerH} last=${after.lastBottom} reserve=${after.reserve} y=${after.y} overlap=${overlap} rest=${after.rest}`,
  );
});

test("DEF-324: шапка в visualViewport при открытой клавиатуре", async ({ page, request }) => {
  await page.setViewportSize({ width: 320, height: 792 });
  await scenario(request);
  await installFakeViewport(page);
  await openLongSession(page);

  const header = page.locator(".dp-head-session");
  await expect(header, "шапка сессии на месте").toBeVisible();
  const field = page.locator(".dp-composer .dp-composer-input");
  await field.focus();
  await page.waitForTimeout(100);
  await setKeyboard(page, 300);
  await expect
    .poll(async () => (await shape(page)).inset, { message: "клавиатура учтена (300px)" })
    .toBe("300px");
  await expect
    .poll(async () => (await shape(page)).rest, { message: "страница у низа" })
    .toBeLessThanOrEqual(2);

  // Панорама видимой области (живой замер: offsetTop 297 при высоте 490): layout-вьюпорт остался
  // 792, а ВИДИМАЯ область — 297..789. Шапка обязана стоять у верха видимой области, а не у 0.
  await setPan(page, 297);
  await expect
    .poll(async () => (await shape(page)).vvTopVar, { message: "--dp-vv-top следует за offsetTop" })
    .toBe("297px");
  await page.waitForTimeout(400);

  const m = await page.evaluate(() => {
    const head = document.querySelector(".dp-head-session") as HTMLElement | null;
    const cs = head === null ? null : getComputedStyle(head);
    const r = head === null ? null : head.getBoundingClientRect();
    const vv = window.visualViewport;
    return {
      headTop: r === null ? null : Math.round(r.top),
      headBottom: r === null ? null : Math.round(r.bottom),
      position: cs?.position ?? "",
      cssTop: cs?.top ?? "",
      vvTop: Math.round(vv?.offsetTop ?? 0),
      vvBottom: Math.round((vv?.offsetTop ?? 0) + (vv?.height ?? 0)),
      layoutH: window.innerHeight,
    };
  });
  const visibleTop = m.vvTop;
  const visibleBottom = m.vvBottom;
  expect(m.position, "шапка липкая").toBe("sticky");
  expect(
    m.headTop,
    `шапка у верха видимой области (top=${m.headTop}, visibleTop=${visibleTop})`,
  ).toBe(visibleTop);
  expect(
    m.headTop!,
    "шапка не выше видимой области (было 0 при offsetTop 297)",
  ).toBeGreaterThanOrEqual(visibleTop);
  expect(m.headBottom!, "шапка целиком в видимой области").toBeLessThanOrEqual(visibleBottom + 1);
  const comp = await shape(page);
  expect(comp.inset, "врезка = клавиатура − панорама").toBe("3px");
  expect(comp.rest, "лента у низа и при панораме").toBeLessThanOrEqual(2);
  console.log(
    `DEF324: head=${m.headTop}..${m.headBottom} cssTop=${m.cssTop}; visible=${visibleTop}..${visibleBottom} layout=${m.layoutH}; vv-top-var=${comp.vvTopVar}; inset=${comp.inset}; rest=${comp.rest}`,
  );
});
