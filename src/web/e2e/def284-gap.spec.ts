import { chromium, expect, test, type APIRequestContext, type Page } from "@playwright/test";
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

import { BASE_URL } from "./base";

// DEF-284 (живая приёмка владельца 13.12 ~22:01, кадр его сессии): при прокрутке ленты до низа между
// последней репликой и композером оставался БОЛЬШОЙ пустой зазор — «странный большой отступ всегда
// внизу». Замер капитана 360×800: lastBottom=634, compTop=745 → 111 px.
//
// Причина — ТРОЙНОЙ резерв: `padding-bottom` страницы = высота стека (125 из `min-height`!), плюс
// добавка 16 px «feed → стек», плюс `padding-bottom` ленты 25 px. Пустой верх стека (70 px, запас под
// будущую строку очереди) тоже попадал в резерв.
//
// Норма после правки: резерв = ФАКТИЧЕСКАЯ видимая высота стека (низ → верх верхнего ребёнка:
// очередь/композер), дыхание ленты 12 px, добавки нет. При прокрутке до низа зазор
// last→(строка очереди | композер) ≤ 12 px. Инварианты DEF-270/273/274/278 не ослаблены: композер
// прижат к низу, очередь в потоке (низ = верх композера), safe-area входит в резерв один раз.

type Gap = {
  lastBottom: number;
  queueTop: number | null;
  composerTop: number;
  stackTop: number;
  stackHeight: number;
  reserve: number;
  feedPB: string;
  pagePB: string;
};

/**
 * ПОЛНЫЙ сценарий стенда, а не только нужные поля (t60).
 *
 * Почему: стенд держит сценарий ГЛОБАЛЬНО, а диски разных проверок оставляют в нём свои поля
 * (D16 — `question: "single"`/`queue: "ok"`, t45 — `steady`/вопрос и т.п.). def284 после них
 * получал в `session-long` карточку вопроса и мерил зазор в ЧУЖОМ состоянии (14–15 px вместо 12).
 * Здесь — весь набор умолчаний стенда плюс `steady: false`: замер не зависит от порядка спеков.
 */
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
  queue: "ok",
  remove: "ok",
  w5Running: true,
  liveRunning: true,
  listLive: "ok",
  photoFeed: "none",
  attachment: "ok",
  steer: "ok",
  edit: "ok",
  spaces: "on",
  rename: "ok",
  wrename: "ok",
  steady: false,
} as const;

async function scenario(
  request: APIRequestContext,
  queue: "ok" | "empty",
  extra: Record<string, unknown> = {},
): Promise<void> {
  const response = await request.post("/__mock/scenario", { data: { ...BASE, ...extra, queue } });
  expect(response.ok(), "сценарий стенда применён").toBe(true);
  // Счётчики старших страниц — тоже состояние стенда: без сброса зазор меряется на другой ленте.
  await request.post("/__mock/s3-reset", { data: {} });
}

async function gapAtBottom(page: Page): Promise<Gap> {
  await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
  await page.waitForTimeout(400);

  // Вёрстка устоялась: два одинаковых снимка подряд (высота документа, резерв, верх стека, scrollY).
  // Пины и ResizeObserver после прокрутки до низа досчитывают кадр-два — мерить раньше нельзя.
  let previous = "";
  for (let attempt = 0; attempt < 20; attempt += 1) {
    const current = await page.evaluate(() => {
      const stack = document.querySelector(".dp-bottom")!.getBoundingClientRect();
      return `${document.documentElement.scrollHeight}|${getComputedStyle(document.documentElement).getPropertyValue("--dp-bottom-reserve")}|${Math.round(stack.top)}|${Math.round(window.scrollY)}`;
    });
    if (current === previous) break;
    previous = current;
    await page.waitForTimeout(100);
  }

  return page.evaluate(() => {
    const box = (selector: string): DOMRect | null => {
      const node = document.querySelector(selector);
      return node === null ? null : node.getBoundingClientRect();
    };
    const rows = [...document.querySelectorAll(".dp-feed > li")].filter(
      (row) => row.getBoundingClientRect().height > 0,
    );
    const last = rows[rows.length - 1]!.getBoundingClientRect();
    const queue = box(".dp-queue");
    const composer = box(".dp-composer")!;
    const stack = box(".dp-bottom")!;
    const root = getComputedStyle(document.documentElement);
    return {
      lastBottom: Math.round(last.bottom),
      queueTop: queue === null ? null : Math.round(queue.top),
      composerTop: Math.round(composer.top),
      stackTop: Math.round(stack.top),
      stackHeight: Math.round(stack.height),
      reserve: Number.parseFloat(root.getPropertyValue("--dp-bottom-reserve")),
      feedPB: getComputedStyle(document.querySelector(".dp-feed")!).paddingBottom,
      pagePB: getComputedStyle(document.querySelector(".dp-page-session")!).paddingBottom,
    };
  });
}

/** Норма «дыхания» ленты у низа — 12 px (DEF-284). Мутация значения ловится проверкой ниже. */
const BREATH_MAX = 12;

function gapOf(shape: Gap): number {
  return (shape.queueTop ?? shape.composerTop) - shape.lastBottom;
}

test.describe("DEF-284: зазор при прокрутке до низа", () => {
  for (const width of [360, 390] as const) {
    test(`без очереди: last → композер ≤12 px — ${width}`, async ({ page, request }) => {
      await scenario(request, "empty");
      await page.setViewportSize({ width, height: 800 });
      await page.goto("/?session=session-long");
      await expect(page.locator(".dp-composer-chat")).toBeVisible();

      const shape = await gapAtBottom(page);

      expect(BREATH_MAX, "норма дыхания не ослаблена (мутация 12→14 обязана падать)").toBe(12);
      expect(shape.queueTop, `${width}: очереди нет — строка очереди не показана`).toBeNull();
      expect(gapOf(shape), `${width}: last → композер — дыхание ≤12`).toBeLessThanOrEqual(
        BREATH_MAX,
      );
      expect(gapOf(shape), `${width}: last не уезжает под композер`).toBeGreaterThanOrEqual(0);

      // Механизм, а не только число: резерв — видимая часть стека, а не коробка `min-height: 125`.
      expect(
        shape.reserve,
        `${width}: резерв меньше коробки стека — пустой min-height не резервируется`,
      ).toBeLessThan(shape.stackHeight);
      expect(shape.feedPB, `${width}: дыхание ленты 12 px`).toBe("12px");
      expect(shape.pagePB, `${width}: padding страницы = резерв без добавки`).toBe(
        `${shape.reserve}px`,
      );
    });

    test(`с очередью: last → строка очереди ≤12 px — ${width}`, async ({ page, request }) => {
      await scenario(request, "ok");
      await page.setViewportSize({ width, height: 800 });
      await page.goto("/?session=session-long");
      await expect(page.locator(".dp-queue")).toBeVisible();
      await expect(page.locator(".dp-composer-chat")).toBeVisible();

      const shape = await gapAtBottom(page);

      expect(shape.queueTop, `${width}: строка очереди на экране`).not.toBeNull();
      expect(gapOf(shape), `${width}: last → строка очереди — дыхание ≤12`).toBeLessThanOrEqual(
        BREATH_MAX,
      );
      expect(gapOf(shape), `${width}: last не уезжает под очередь`).toBeGreaterThanOrEqual(0);
      // Очередь в потоке: её низ = верх композера (DEF-278 не сломан).
      expect(shape.queueTop!, `${width}: композер ниже очереди`).toBeLessThan(shape.composerTop);
    });
  }

  test("standalone с системной полосой 48: зазор ≤12, safe-area учтён один раз", async () => {
    const userDataDir = mkdtempSync(join(tmpdir(), "dsh-def284-standalone-"));
    const context = await chromium.launchPersistentContext(userDataDir, {
      channel: "msedge",
      headless: true,
      viewport: { width: 360, height: 800 },
      args: [`--app=${BASE_URL}/`, "--window-size=360,800"],
    });

    try {
      const page = context.pages()[0] ?? (await context.waitForEvent("page"));
      await scenario(page.request, "empty");
      await page.goto(`${BASE_URL}/?session=session-long`);
      // Стек — портал в `body`, поэтому ищем сам композер, а не «внутри страницы».
      await page.waitForSelector(".dp-composer-chat");

      // WebAPK: системная полоса снизу 48 px — та же эмуляция, что у DEF-265.
      const cdp = await context.newCDPSession(page);
      await cdp.send("Emulation.setSafeAreaInsetsOverride", {
        insets: { top: 0, left: 0, bottom: 48, right: 0 },
      });
      await page.waitForTimeout(500);

      const shape = await gapAtBottom(page);
      const standalone = await page.evaluate(
        () => matchMedia("(display-mode: standalone)").matches,
      );

      expect(standalone, "окно --app = standalone").toBe(true);
      expect(gapOf(shape), "standalone: last → композер — дыхание ≤12").toBeLessThanOrEqual(
        BREATH_MAX,
      );
      expect(gapOf(shape), "standalone: last не уезжает под композер").toBeGreaterThanOrEqual(0);
      // Полоса 48 входит в резерв ОДИН раз: композер стоит на 48+55 от низа окна.
      expect(800 - shape.composerTop, "композер поднят системной полосой").toBeGreaterThanOrEqual(
        48,
      );
      expect(shape.reserve, "резерв включает полосу").toBeGreaterThan(55);
    } finally {
      await context.close();
      rmSync(userDataDir, { recursive: true, force: true });
    }
  });
});
