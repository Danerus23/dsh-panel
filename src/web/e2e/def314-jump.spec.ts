import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// DEF-314 (живая находка владельца 15.12 ~15:56, WebAPK 320×792, живая сессия): «Как только вставляю
// первую букву — текст прыгает». Живой замер капитана по CDP: прыжок +185,1 px к низу происходит при
// ФОКУСЕ/подъёме клавиатуры (6 scroll-событий за 84 мс), первый символ ленту уже не двигает; лента НЕ
// растёт (feedH const), композер 61,5 и резерв 62 не менялись, --dp-vv-inset остался 0px (offsetTop-пан).
// Причина фактом (стенд + код): это не пин DEF-286/297, а СТОРОЖ ЯКОРЯ ФОКУСА в useKeyboardInset:
//   1) он возвращал прокрутку только на `input` и после DEF-311 перебазировался при смене врезки —
//      поэтому НАТИВНЫЙ scroll-into-view фокуса/клавиатуры (браузер показывает поле над клавиатурой)
//      при чтении выше низа оставался: замер на стенде — при фокусе/клавиатуре без ввода лента молчит,
//      а живой кадр даёт +185 px;
//   2) наоборот, после того как человек сам прокрутил ВВЕРХ при уже открытой клавиатуре, первый же
//      символ возвращал scrollY к якорю фокуса (низу) — стенд: scrollY 220 → 1428 при неизменном
//      композере 62/44 (это и есть «прыжок при первом символе» из кадров владельца).
// Фикс: SessionScreen передаёт в композер свой `stick` («человек у низа», DEF-286). С лентой хук
// ввода не возвращает якорь фокуса: выше низа (stick=false) фокус/клавиатура держат ПОЗИЦИЮ ЧТЕНИЯ
// (сторож на фокусе/резюме клавиатуры, отменяется своим touchmove/wheel), ввод не скроллит; у низа
// (stick=true) — прежнее поведение DEF-311 (якорь фокуса). Без ленты («Новая задача») — то же самое.
// Инварианты: DEF-297/302 (подъём композера), DEF-286 (вход/живой рост у низа), DEF-311 (нет дрейфа),
// DEF-284 (зазор 12) — регресс отдельно.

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

/** Подставной `visualViewport` (как в def311/def288): клавиатура меняет только высоту. */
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
    const visible = (selector: string) => {
      const node = document.querySelector(selector) as HTMLElement | null;
      if (node === null) return false;
      const r = node.getBoundingClientRect();
      const s = getComputedStyle(node);
      return r.width > 0 && r.height > 0 && s.visibility !== "hidden" && s.display !== "none";
    };
    return {
      y: Math.round(window.scrollY),
      docH: document.documentElement.scrollHeight,
      innerH: window.innerHeight,
      rest: Math.round(document.documentElement.scrollHeight - window.scrollY - window.innerHeight),
      lastTop: last === null ? null : Math.round(last.getBoundingClientRect().top),
      composerH: Math.round(composer.getBoundingClientRect().height),
      fieldH: Math.round(field.getBoundingClientRect().height),
      value: field.value,
      toLast: visible(".dp-tolast"),
      toUp: visible(".dp-toup"),
      inset: getComputedStyle(document.documentElement).getPropertyValue("--dp-vv-inset").trim(),
    };
  });
}

async function openLongSession(page: Page): Promise<void> {
  await page.goto("/?session=session-long");
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.waitFor();
  await expect
    .poll(async () => (await shape(page)).rest, { message: "вход в сессию — у низа" })
    .toBeLessThanOrEqual(2);
}

test("DEF-314: чтение выше низа + фокус/клавиатура (нативный scroll-фокус эмулирован) — лента не прыгает", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 320, height: 792 });
  await scenario(request);
  await installFakeViewport(page);
  await openLongSession(page);
  await page.waitForTimeout(600);

  // Человек читает ВЫШЕ низа (700 px от конца): обе FAB видны, stick=false.
  await page.evaluate(() => window.scrollBy(0, -700));
  await page.waitForTimeout(600);
  const up = await shape(page);
  expect(up.rest, "чтение выше низа: до конца ленты ≥ 600 px").toBeGreaterThanOrEqual(600);
  expect(up.toLast, "обе FAB — признак чтения выше низа").toBe(true);
  expect(up.toUp, "верхняя — только >2 экранов (7.4), здесь её нет").toBe(false);
  const anchor = up.y;
  const lastTop = up.lastTop;

  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.focus();
  await page.waitForTimeout(100);
  await setKeyboard(page, 300);
  // Живой замер капитана: браузер сам (scroll-into-view фокуса) сдвинул окно на +185 px к низу
  // в момент подъёма клавиатуры. Стенд этого сам не делает (нет нативной клавиатуры) — эмулируем.
  await page.evaluate(() => window.scrollBy(0, 185));
  await page.waitForTimeout(1_100);

  const afterFocus = await shape(page);
  expect(afterFocus.y, "позиция чтения сохранена: нативный scroll-фокус возвращён").toBe(anchor);
  expect(afterFocus.lastTop, "лента не сдвинулась").toBe(lastTop);
  expect(afterFocus.toLast, "остались выше низа — FAB «к последнему» видна").toBe(true);

  // Первый символ при уже поднятой клавиатуре — тоже не двигает ленту.
  await page.keyboard.type("П");
  await page.waitForTimeout(400);
  const afterChar = await shape(page);
  expect(afterChar.value, "символ в поле").toBe("П");
  expect(afterChar.y, "первый символ не двигает страницу").toBe(anchor);
  expect(afterChar.lastTop, "первый символ не двигает ленту").toBe(lastTop);
  expect(afterChar.composerH, "композер не вырос").toBe(afterFocus.composerH);
  expect(afterChar.fieldH, "поле не выросло").toBe(afterFocus.fieldH);
  expect(afterChar.toLast, "человек всё ещё выше низа").toBe(true);
});

test("DEF-314: живая сессия — прочитал выше (клавиатура открыта) и первый символ не возвращает к низу; live-рост не тянет", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 320, height: 792 });
  await scenario(request);
  await installFakeViewport(page);
  await openLongSession(page);
  await page.waitForTimeout(600);

  // У низа, клавиатура открыта: человек набрал «Пе» (якорь фокуса — низ), затем сам прокрутил вверх.
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.focus();
  await page.waitForTimeout(100);
  await setKeyboard(page, 300);
  await expect
    .poll(async () => (await shape(page)).inset, { message: "клавиатура учтена (300px)" })
    .toBe("300px");
  await expect
    .poll(async () => (await shape(page)).rest, { message: "у низа после подъёма клавиатуры" })
    .toBeLessThanOrEqual(2);
  await page.waitForTimeout(150);
  await page.keyboard.type("Пе");
  await page.waitForTimeout(300);
  expect((await shape(page)).value).toBe("Пе");

  const beforeUp = await shape(page);
  await page.evaluate((y) => window.scrollTo(0, Math.max(0, y - 600)), beforeUp.y);
  await page.waitForTimeout(350);
  const up = await shape(page);
  expect(up.rest, "человек читает выше низа").toBeGreaterThanOrEqual(300);
  expect(up.toLast, "FAB «к последнему» видна — не у низа").toBe(true);
  const anchor = up.y;
  const lastTop = up.lastTop;

  // ПЕРВЫЙ СИМВОЛ ПОСЛЕ СВОЕЙ ПРОКРУТКИ: до фикса возвращал scrollY к якорю фокуса (низу) — 220→1428.
  await page.keyboard.type("р");
  await page.waitForTimeout(400);
  const afterChar = await shape(page);
  expect(afterChar.value, "символ в поле").toBe("Пер");
  expect(afterChar.y, "первый символ НЕ возвращает к низу").toBe(anchor);
  expect(afterChar.lastTop, "лента не сдвинулась").toBe(lastTop);
  expect(afterChar.composerH, "композер не вырос").toBe(up.composerH);
  expect(afterChar.fieldH, "поле не выросло").toBe(up.fieldH);
  expect(afterChar.toLast, "человек остался выше низа").toBe(true);

  // Живой поток приносит новое сообщение, пока человек не у низа: stick=false — вниз не тянет (DEF-286).
  const beforePush = await shape(page);
  const pushed = await request.post("/__mock/push", { data: { count: 1 } });
  expect(pushed.ok(), "живой кадр отправлен").toBe(true);
  await expect
    .poll(async () => (await shape(page)).docH, { message: "живой поток вырос" })
    .toBeGreaterThan(beforePush.docH);
  await page.waitForTimeout(400);
  const afterPush = await shape(page);
  expect(afterPush.y, "live-рост не тянет ленту вниз, пока читаешь выше").toBe(anchor);
  expect(afterPush.toLast, "после live-кадра человек всё ещё выше низа").toBe(true);
});

test("DEF-314: вне ONLINE (панель не отвечает) чтение выше + фокус/клавиатура — лента тоже не прыгает", async ({
  page,
  request,
  context,
}) => {
  // Живая матрица владельца: офлайн дефекта не даёт; норма фикса едина — состояние соединения не
  // должно менять правило «выше низа фокус/клавиатура не двигают ленту».
  await page.setViewportSize({ width: 320, height: 792 });
  await scenario(request);
  await installFakeViewport(page);
  await openLongSession(page);
  await page.waitForTimeout(600);

  await page.evaluate(() => window.scrollBy(0, -700));
  await page.waitForTimeout(600);
  const up = await shape(page);
  expect(up.rest, "чтение выше низа").toBeGreaterThanOrEqual(600);
  const anchor = up.y;
  const lastTop = up.lastTop;

  await context.setOffline(true);
  await page.waitForTimeout(300);
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.focus();
  await page.waitForTimeout(100);
  await setKeyboard(page, 300);
  await page.evaluate(() => window.scrollBy(0, 185));
  await page.waitForTimeout(1_100);
  const after = await shape(page);
  expect(after.y, "вне ONLINE позиция чтения сохранена").toBe(anchor);
  expect(after.lastTop, "вне ONLINE лента не сдвинулась").toBe(lastTop);
  expect(after.value, "поле не тронуто").toBe("");

  await context.setOffline(false);
});
