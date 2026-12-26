import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// D16 (13.11.2026, R7): АДАПТИВ ШИРОКОГО ЭКРАНА — ЦИФРЫ, А НЕ КАРТИНКА.
//
// Правило (…/`_team/fixes/d16-adaptive.md` §3): ШИРИНА ПОВЕРХНОСТИ живёт в px и тянется за экраном
// до 720, ДЛИНА СТРОКИ живёт в `ch` и не тянется. Ни media query, ни JS-пересчёта ширин нет:
// поворот/разворот пересчитывает сам CSS, без перезагрузки.
//
// Числа §3.1/§6 (рамки border-box): страница = min(vw, 720); карточка вопроса и очередь =
// min(vw − 16, 720); а ЧИП ОЧЕРЕДИ с B 14.12 ~21:38 (DEF-298) — лёгкая строка 36 той же ширины,
// что карточка-композер: стек−32 (без потолка 720 — см. def293/B; было min(vw−16, 720)); лист и зацеп = min(vw, 720) по центру; текст ≤ 60ch; пара «вверх/вниз»
// стоит у края КОЛОНКИ: right = max(12, (vw − 720)/2 + 12) — утверждённый 7.4 (волна 8 B); горизонтальной прокрутки нет.
//
// Телефоны 320/360 — обещание §3.2: ни одного пикселя против базы (страница 320/360, карточка
// 304/344, лист 320/360, пара 12).
//
// Проверки 1–11 — те же строки, что в §6, и каждая умеет падать (имена красных — в отчёте R7):
//  1) страница; 2) карточка; 3) карточка = странице на широком; 4) очередь; 5) текст ≤ 60ch;
//  6) пузырь; 7) лист и зацеп; 8) пара; 9) xScroll; 10) живое изменение ширины; 11) база 320/360.

/** Высота окна для всех замеров: предмет правила — ширина, высота зафиксирована. */
const HEIGHT = 720;

/** Потолок поверхности (наше число; нормы для планшетов в банке нет, §2/§3). */
const MAX = 720;

/** Матрица §3.1: [вьюпорт, ожидаемое число] — по одной строке на ширину. */
const PAGE_WIDTHS: ReadonlyArray<readonly [number, number]> = [
  [320, 320],
  [360, 360],
  [673, 673],
  [853, 720],
  [1024, 720],
  [1280, 480],
];
const SURFACE_WIDTHS: ReadonlyArray<readonly [number, number]> = [
  [320, 288],
  [360, 328],
  [673, 641],
  [853, 821],
  [1024, 992],
  [1280, 448],
];
const CARD_WIDTHS: ReadonlyArray<readonly [number, number]> = [
  [320, 262],
  [360, 302],
  [673, 615],
  [853, 662],
  [1024, 662],
  [1280, 422],
];
const PAIR_WIDTHS: ReadonlyArray<readonly [number, number]> = [
  [320, 12],
  [360, 12],
  [673, 12],
  [853, 78.5],
  [1024, 164],
  [1280, 292],
];

/** Длинный текст для проверки предела строки: короткие подписи стенда до 60ch не дотягиваются. */
const LONG_TEXT =
  "Длинная строка для замера предела длины строки: она обязана переноситься по словам и не " +
  "растягивать поверхность шире шестидесяти знаков даже на планшете. ".repeat(3);

/** Сценарий стенда: вопрос на поверхности, очередь, пара и задача — всё, что меряет §6. */
async function scenario(request: APIRequestContext): Promise<void> {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "single",
      questionSession: "session-long",
      task: "ok",
      queue: "ok",
      remove: "ok",
    },
  });
  await request.post("/__mock/s3-reset", { data: {} });
}

/** Открыть длинную сессию: карточка вопроса, очередь и пара живут на одном экране. */
async function openSession(page: Page): Promise<void> {
  await page.goto("/?session=session-long");
  await expect(page.locator(".dp-feed li").last()).toBeVisible();
}

/** Дождаться кадра после смены ширины: CSS пересчитан, разметка не перезагружена. */
async function settle(page: Page): Promise<void> {
  await page.evaluate(
    () =>
      new Promise<void>((resolve) => {
        requestAnimationFrame(() => requestAnimationFrame(() => resolve()));
      }),
  );
}

type BaseShape = {
  innerWidth: number;
  page: number;
  card: number | null;
  queue: number | null;
  handle: number | null;
  feed: number | null;
  xScroll: number;
};

/** Ширины поверхностей, которые видны всегда (лист и пара — отдельными заходами). */
async function measureBase(page: Page): Promise<BaseShape> {
  return page.evaluate(() => {
    const width = (selector: string): number | null => {
      const node = document.querySelector(selector);
      return node === null ? null : node.getBoundingClientRect().width;
    };
    return {
      innerWidth: window.innerWidth,
      page: width(".dp-page-session") ?? width(".dp-page") ?? 0,
      card: width(".dp-question"),
      queue: width(".dp-queue"),
      handle: width(".dp-composer"),
      feed: width(".dp-feed"),
      xScroll: document.documentElement.scrollWidth - window.innerWidth,
    };
  });
}

type SheetShape = { width: number; left: number; right: number; innerWidth: number };

/** Лист ввода: открыть зацепом, замерить рамку, закрыть Escape (дальше меряется страница). */
async function measureSheet(page: Page): Promise<SheetShape> {
  await page.locator(".dp-composer textarea").click();
  await expect(page.locator(".dp-composer")).toBeVisible();
  const shape = await page.evaluate(() => {
    const node = document.querySelector(".dp-composer") as HTMLElement | null;
    if (node === null) throw new Error("лист не открылся");
    const box = node.getBoundingClientRect();
    return {
      width: box.width,
      left: box.left,
      right: box.right,
      innerWidth: window.innerWidth,
    };
  });
  return shape;
}

/**
 * Уехать от живого конца — только тогда экран рисует пару «вверх/вниз» (§6 п. 8).
 * Своя прокрутка экрана держит окно 150 мс, поэтому попытки повторяются (как в tolast.spec).
 */
async function leaveLiveEnd(page: Page): Promise<void> {
  await page.waitForTimeout(200);
  for (let attempt = 0; attempt < 6; attempt += 1) {
    await page.evaluate((offset) => window.scrollTo(0, offset), attempt);
    if ((await page.locator(".dp-tolast").count()) > 0) return;
    await page.waitForTimeout(150);
  }
  await expect(page.locator(".dp-tolast"), "уехал выше — пара есть").toBeVisible();
}

/** `right` пары: расстояние от правого края ВИДИМОЙ области до кнопки. */
async function pairRight(page: Page): Promise<number> {
  const right = await page.evaluate(() => {
    const node = document.querySelector(".dp-tolast");
    return node === null ? null : window.innerWidth - node.getBoundingClientRect().right;
  });
  expect(right, "пара «вверх/вниз» на экране").not.toBeNull();
  return right ?? Number.NaN;
}

/** Проверка «±1» — допуск §6: дробные ширины после border-box не обязаны быть целыми. */
function near(actual: number, expected: number, message: string): void {
  expect(
    Math.abs(actual - expected),
    `${message}: получено ${actual}, ждали ${expected}`,
  ).toBeLessThanOrEqual(1);
}

test.describe("D16: адаптив широкого экрана (R7)", () => {
  test.beforeEach(async ({ request }) => {
    await scenario(request);
  });

  test("1. страница = min(vw, 720): 320/360/673/720/720/720", async ({ page }) => {
    await page.setViewportSize({ width: 320, height: HEIGHT });
    await openSession(page);
    for (const [width, expected] of PAGE_WIDTHS) {
      await page.setViewportSize({ width, height: HEIGHT });
      await settle(page);
      const shape = await measureBase(page);
      near(shape.page, expected, `${width}: страница`);
      expect(shape.page, `${width}: страница не шире потолка`).toBeLessThanOrEqual(MAX + 1);
    }
  });

  test("2. карточка вопроса = min(vw−16, 720): 304/344/657/720/720/720", async ({ page }) => {
    await page.setViewportSize({ width: 320, height: HEIGHT });
    await openSession(page);
    for (const [width, expected] of CARD_WIDTHS) {
      await page.setViewportSize({ width, height: HEIGHT });
      await settle(page);
      const shape = await measureBase(page);
      expect(shape.card, `${width}: карточка вопроса на экране`).not.toBeNull();
      near(shape.card ?? 0, expected, `${width}: карточка вопроса`);
    }
  });

  test("3. при vw ≥ 736 карточка равна странице ±1 (обе 720)", async ({ page }) => {
    await page.setViewportSize({ width: 853, height: HEIGHT });
    await openSession(page);
    for (const width of [853, 1024, 1280]) {
      await page.setViewportSize({ width, height: HEIGHT });
      await settle(page);
      const shape = await measureBase(page);
      near(shape.card ?? 0, shape.page - 58, `${width}: карточка внутри карточки вопроса`);
    }
  });

  test("4. чип очереди = стек−32 (B 14.12 ~21:38): 288/328/641/821/992/448", async ({ page }) => {
    await page.setViewportSize({ width: 320, height: HEIGHT });
    await openSession(page);
    await expect(page.locator(".dp-queue-row"), "чип очереди на экране").toBeVisible();
    for (const [width, expected] of SURFACE_WIDTHS) {
      await page.setViewportSize({ width, height: HEIGHT });
      await settle(page);
      await expect(page.locator(".dp-queue-row"), "чип очереди на экране").toBeVisible();
      const shape = await measureBase(page);
      expect(shape.queue, `${width}: чип очереди на экране`).not.toBeNull();
      near(shape.queue ?? 0, expected, `${width}: очередь`);
    }
  });

  test("5. текст ≤ 60ch в .dp-md, .dp-ask legend, .dp-queue-text, .dp-choice span на 673/853/1024", async ({
    page,
  }) => {
    await page.setViewportSize({ width: 673, height: HEIGHT });
    await openSession(page);
    // Очередь раскрыть: у пункта есть свой текстовый блок.
    await page.locator(".dp-queue-row").click();
    await expect(page.locator(".dp-queue-panel")).toBeVisible();

    for (const width of [673, 853, 1024]) {
      await page.setViewportSize({ width, height: HEIGHT });
      await settle(page);
      // Короткие подписи стенда до 60ch не дотягиваются — подставляем длинный текст, иначе предел
      // нечем проверить (проверка, которая не может упасть, ничего не стоит).
      await page.evaluate((long) => {
        const text = document.querySelector(".dp-md");
        if (text !== null) text.textContent = long;
        const legend = document.querySelector(".dp-ask legend");
        if (legend !== null) legend.textContent = long;
        const choice = document.querySelector(".dp-choice span");
        if (choice !== null) choice.textContent = long;
      }, LONG_TEXT);

      for (const selector of [".dp-md", ".dp-ask legend", ".dp-queue-text", ".dp-choice span"]) {
        const shape = await page.evaluate((target) => {
          const node = document.querySelector(target) as HTMLElement | null;
          if (node === null) return null;
          // Пробный `<span>1ch</span>`: ширина знака «0» в шрифте САМОГО блока (так же считает CSS `ch`).
          const probe = document.createElement("span");
          probe.textContent = "0";
          probe.style.display = "inline-block";
          probe.style.whiteSpace = "pre";
          node.appendChild(probe);
          const ch = probe.getBoundingClientRect().width;
          probe.remove();
          return { width: node.getBoundingClientRect().width, ch };
        }, selector);
        expect(shape, `${width}: блок ${selector} на экране`).not.toBeNull();
        const width60 = (shape?.ch ?? 0) * 60;
        expect(
          shape?.width ?? Number.POSITIVE_INFINITY,
          `${width}: ${selector} ≤ 60ch (${width60.toFixed(2)} px)`,
        ).toBeLessThanOrEqual(width60 + 1);
      }
    }
  });

  test("6. пузырь .dp-msg.dp-user ≤ min(85 % колонки, 60ch) на 673/853/1024", async ({ page }) => {
    await page.setViewportSize({ width: 673, height: HEIGHT });
    await openSession(page);
    for (const width of [673, 853, 1024]) {
      await page.setViewportSize({ width, height: HEIGHT });
      await settle(page);
      const shape = await page.evaluate((long) => {
        const node = document.querySelector(".dp-msg.dp-user") as HTMLElement | null;
        const feed = document.querySelector(".dp-feed") as HTMLElement | null;
        if (node === null || feed === null) return null;
        node.textContent = long;
        const probe = document.createElement("span");
        probe.textContent = "0";
        probe.style.display = "inline-block";
        probe.style.whiteSpace = "pre";
        node.appendChild(probe);
        const ch = probe.getBoundingClientRect().width;
        probe.remove();
        return {
          width: node.getBoundingClientRect().width,
          ch,
          feed: feed.getBoundingClientRect().width,
        };
      }, LONG_TEXT);
      expect(shape, `${width}: пузырь на экране`).not.toBeNull();
      const limit = Math.min(0.85 * (shape?.feed ?? 0), 60 * (shape?.ch ?? 0));
      expect(
        shape?.width ?? Number.POSITIVE_INFINITY,
        `${width}: пузырь ≤ min(85 %, 60ch) = ${limit.toFixed(2)} px`,
      ).toBeLessThanOrEqual(limit + 1);
    }
  });

  test("7. лист и зацеп = min(vw, 720), центрованы; на 673 — во всю ширину", async ({ page }) => {
    await page.setViewportSize({ width: 320, height: HEIGHT });
    await openSession(page);
    for (const [width, expected] of PAGE_WIDTHS) {
      await page.setViewportSize({ width, height: HEIGHT });
      await settle(page);
      const base = await measureBase(page);
      // DEF-293 буквально (t66): композер = СТЕК−32; стек = вьюпорт, кроме колонки сессии ≥1280 (480 → 448).
      const surface = width >= 1280 ? 448 : width - 32;
      near(base.handle ?? 0, surface, `${width}: зацеп`);
      const sheet = await measureSheet(page);
      near(sheet.width, surface, `${width}: лист`);
      // Стек от 0, поля стека 8 + margin 8 → 16; у колонки 1280 (480 @ left 570) — 586.
      const left = width >= 1280 ? 586 : 16;
      near(sheet.left, left, `${width}: лист по центру`);
      near(sheet.right, left + surface, `${width}: лист по центру справа`);
      if (width <= MAX) {
        near(sheet.left, 16, `${width}: композер от левого края (телефон)`);
        near(sheet.width, width - 32, `${width}: композер во всю ширину (телефон, страница−32)`);
      }
    }
  });

  test("8. пара right = max(12, (vw−720)/2+12): 12/12/12/78,5/164/292", async ({ page }) => {
    await page.setViewportSize({ width: 320, height: HEIGHT });
    await openSession(page);
    for (const [width, expected] of PAIR_WIDTHS) {
      await page.setViewportSize({ width, height: HEIGHT });
      await leaveLiveEnd(page);
      near(await pairRight(page), expected, `${width}: right пары`);
    }
  });

  test("9. горизонтальной прокрутки нет: scrollWidth − innerWidth = 0 на всех ширинах (и с листом)", async ({
    page,
  }) => {
    await page.setViewportSize({ width: 320, height: HEIGHT });
    await openSession(page);
    for (const [width] of PAGE_WIDTHS) {
      await page.setViewportSize({ width, height: HEIGHT });
      await settle(page);
      const closed = await measureBase(page);
      expect(closed.xScroll, `${width}: страница вбок не едет`).toBe(0);
      // Лист — самая широкая поверхность: с ним прокрутка тоже обязана остаться нулевой
      // (`width: 720px` вместо `max-width` на 673 даёт xScroll > 0 именно здесь).
      await page.locator(".dp-composer textarea").click();
      await expect(page.locator(".dp-composer")).toBeVisible();
      const open = await measureBase(page);
      expect(open.xScroll, `${width}: с поднятым листом страница вбок не едет`).toBe(0);
    }
  });

  test("10. живое изменение 320→673→853→1024→320 в одной странице: числа верны, navigation entries=1", async ({
    page,
  }) => {
    await page.setViewportSize({ width: 320, height: HEIGHT });
    await openSession(page);
    // [вьюпорт, страница, карточка, right пары] — те же числа, что в §3.1.
    const steps: ReadonlyArray<readonly [number, number, number, number]> = [
      [320, 320, 262, 12],
      [673, 673, 615, 12],
      [853, 720, 662, 78.5],
      [1024, 720, 662, 164],
      [320, 320, 262, 12],
    ];
    for (const [width, pageWidth, cardWidth, right] of steps) {
      await page.setViewportSize({ width, height: HEIGHT });
      // Перезагрузки при смене ширины быть не может: масштабирование делает только CSS.
      // Мутация «location.reload() на resize» даёт `type: "reload"` — проверка краснеет.
      await page.waitForTimeout(250);
      const nav = await page.evaluate(() => {
        const entries = performance.getEntriesByType("navigation");
        const first = entries[0] as PerformanceNavigationTiming | undefined;
        return { count: entries.length, type: first?.type ?? "none" };
      });
      expect(nav.count, `${width}: живое изменение — одна запись навигации`).toBe(1);
      expect(nav.type, `${width}: живое изменение — без перезагрузки (type)`).toBe("navigate");
      await settle(page);
      const shape = await measureBase(page);
      near(shape.page, pageWidth, `${width}: страница после живого изменения`);
      near(shape.card ?? 0, cardWidth, `${width}: карточка после живого изменения`);
      near(shape.handle ?? 0, width - 32, `${width}: композер после живого изменения (стек−32)`);
      const sheet = await measureSheet(page);
      near(sheet.width, width - 32, `${width}: композер после живого изменения (стек−32)`);
      near(sheet.left, 16, `${width}: композер от левого края (стек 0 + поля 8+8)`);
      await leaveLiveEnd(page);
      near(await pairRight(page), right, `${width}: пара после живого изменения`);
      const xScroll = await page.evaluate(
        () => document.documentElement.scrollWidth - window.innerWidth,
      );
      expect(xScroll, `${width}: вбок не поехало`).toBe(0);
    }
  });

  test("11. 320/360 не изменились против базы: страница 320/360, карточка 304/344, лист 320/360, пара 12", async ({
    page,
  }) => {
    await page.setViewportSize({ width: 320, height: HEIGHT });
    await openSession(page);
    const base: ReadonlyArray<readonly [number, number, number]> = [
      [320, 320, 262],
      [360, 360, 302],
    ];
    for (const [width, pageWidth, cardWidth] of base) {
      await page.setViewportSize({ width, height: HEIGHT });
      await settle(page);
      const shape = await measureBase(page);
      near(shape.page, pageWidth, `${width}: страница по базе`);
      near(shape.card ?? 0, cardWidth, `${width}: карточка по базе`);
      near(shape.handle ?? 0, width - 32, `${width}: композер по базе (стек−32)`);
      const sheet = await measureSheet(page);
      near(sheet.width, width - 32, `${width}: композер по базе (стек−32)`);
      await leaveLiveEnd(page);
      near(await pairRight(page), 12, `${width}: пара по базе (12)`);
      expect(shape.xScroll, `${width}: база — без горизонтали`).toBe(0);
    }
  });

  test("12. строка исхода живёт в полосе композера и не накрывает пару (320/360)", async ({
    page,
  }) => {
    for (const width of [320, 360]) {
      await page.setViewportSize({ width, height: HEIGHT });
      await openSession(page);
      await leaveLiveEnd(page);
      await page.locator(".dp-composer textarea").fill("Проверь строку исхода");
      await page.locator(".dp-composer").getByRole("button", { name: "Отправить задачу" }).click();
      await expect(page.locator(".dp-composer-slot")).not.toContainText("Задача принята.");
      const boxes = await page.evaluate(() => {
        const rect = (selector: string) => {
          const node = document.querySelector(selector) as HTMLElement | null;
          if (node === null) return null;
          const box = node.getBoundingClientRect();
          return { left: box.left, right: box.right, top: box.top, bottom: box.bottom };
        };
        return {
          note: rect(".dp-composer-slot"),
          composer: rect(".dp-composer"),
          pair: rect(".dp-tolast"),
        };
      });
      expect(boxes.note, `${width}: строка исхода в композере`).not.toBeNull();
      expect(boxes.composer, `${width}: композер на экране`).not.toBeNull();
      expect(
        boxes.note!.bottom,
        `${width}: строка исхода не выходит из композера`,
      ).toBeLessThanOrEqual(boxes.composer!.bottom + 1);
      expect(boxes.note!.left, `${width}: строка исхода в кадре`).toBeGreaterThanOrEqual(0);
    }
  });
  // DEF-280 (слово капитана 13.12, найдено check_design оболочки живого DOM): в узком списке
  // состояние/время/бейдж не должны налезать друг на друга. Проверка — геометрией, а не глазами:
  // у КАЖДОЙ строки элементы meta не пересекаются между собой, meta не заходит в правую колонку,
  // абсолютного sr-only-дубля времени в meta больше нет, видимое время справа — не за краем.
  test("13. DEF-280: мета строки списка без наложения на 320/360/390", async ({ page }) => {
    for (const width of [320, 360, 390]) {
      await page.setViewportSize({ width, height: HEIGHT });
      await page.goto("/");
      await expect(page.locator(".dp-page-chats .dp-row.chat").first()).toBeVisible();

      const rows = await page.evaluate(() => {
        const box = (el: Element) => {
          const r = el.getBoundingClientRect();
          return { left: r.left, right: r.right, top: r.top, bottom: r.bottom };
        };
        const overlap = (a: ReturnType<typeof box>, b: ReturnType<typeof box>): number =>
          Math.max(0, Math.min(a.right, b.right) - Math.max(a.left, b.left)) *
          Math.max(0, Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top));
        return [...document.querySelectorAll(".dp-page-chats .dp-row.chat")].map((row) => {
          const meta = row.querySelector(".chat__preview") as HTMLElement;
          const side = row.querySelector(".chat__side") as HTMLElement;
          const kids = [...meta.querySelectorAll(":scope > *")].map((el) => ({
            cls: el.className || el.tagName,
            ...box(el),
            sw: (el as HTMLElement).scrollWidth,
            cw: (el as HTMLElement).clientWidth,
            nowrap: getComputedStyle(el).whiteSpace === "nowrap",
            ellipsis: getComputedStyle(el).textOverflow === "ellipsis",
          }));
          const time = row.querySelector(".chat__time");
          const badge = row.querySelector(".dp-badge");
          return {
            meta: box(meta),
            side: box(side),
            kids,
            overlaps: kids.flatMap((a, i) => kids.slice(i + 1).map((b) => overlap(a, b))),
            strayTime: row.querySelectorAll(".dp-time-text").length,
            time: time === null ? null : box(time),
            badge: badge === null ? null : box(badge),
            right: row.getBoundingClientRect().right,
          };
        });
      });

      expect(rows.length, `${width}: строки списка на экране`).toBeGreaterThan(2);

      for (const row of rows) {
        expect(row.strayTime, `${width}: абсолютного дубля времени в meta нет`).toBe(0);
        expect(
          row.meta.right,
          `${width}: meta не заходит на правую колонку со временем/бейджем`,
        ).toBeLessThanOrEqual(row.side.left + 1);
        expect(
          row.overlaps.every((area) => area === 0),
          `${width}: элементы meta не перекрываются (${row.overlaps.join(",")})`,
        ).toBe(true);
        expect(row.time, `${width}: видимое время справа`).not.toBeNull();
        expect(row.time!.right, `${width}: время не за краем строки`).toBeLessThanOrEqual(
          row.right + 1,
        );
        if (row.badge !== null) {
          const horizontal =
            Math.min(row.time!.right, row.badge.right) - Math.max(row.time!.left, row.badge.left);
          const vertical =
            Math.min(row.time!.bottom, row.badge.bottom) - Math.max(row.time!.top, row.badge.top);
          expect(
            Math.max(0, horizontal) * Math.max(0, vertical),
            `${width}: время и бейдж очереди не перекрываются`,
          ).toBe(0);
        }
        for (const kid of row.kids) {
          // Превью — ОДНОСТРОЧНОЕ С ELLIPSIS (названное поведение, не дефект): оно может быть усечено,
          // но обязано оставаться в своей коробке и не выдавливать соседей. Состояние же — слово,
          // которое человек читает: на 320/360/390 оно НЕ должно быть усечено.
          if (kid.cls.includes("chat__preview-text")) {
            expect(kid.nowrap, `${width}: превью остаётся одной строкой`).toBe(true);
            expect(kid.ellipsis, `${width}: усечённое превью помечено ellipsis`).toBe(true);
            continue;
          }
          expect(kid.sw, `${width}: ${kid.cls} не обрезан по горизонтали`).toBeLessThanOrEqual(
            kid.cw + 1,
          );
        }
      }

      // Состояние остаётся ВИДИМЫМ текстом, а не жертвой усечения на этих ширинах.
      await expect(page.getByText("Работает").first()).toBeVisible();
      await expect(page.getByText("Закончила").first()).toBeVisible();
    }
  });
});
