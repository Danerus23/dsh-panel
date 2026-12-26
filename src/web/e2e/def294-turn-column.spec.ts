import { expect, test, type Page } from "@playwright/test";

// DEF-294 (направление владельца 14.12 ~01:34): ПОЛОСА ХОДА — В КОЛОНКЕ ПУЗЫРЯ агента.
// Раньше `li.dp-turn-block` тянулся на 100% колонки ленты, и плавающая кнопка «наверх» (.dp-toup,
// fixed right: max(8px, …)) перекрывала правую часть шапки хода — таймер «Работает · 0:42».
// Пузырь агента уже ограничен min(85%, 60ch) и оставляет правый жёлоб под FAB; полоса встаёт в ту
// же колонку, отчёт хода (снаружи свёртки, DEF-276) — с тем же правым краем.
//
// Мутация W43 (вернуть полосу на 100% колонки) обязана уронить названную проверку пересечения.

const BASE = {
  authed: true,
  lang: "ru",
  list: "ok",
  pair: "ok",
  queue: "ok",
  question: "none",
  steady: false,
} as const;

const WIDTHS = [360, 390, 720, 904] as const;

async function scenario(request: import("@playwright/test").APIRequestContext): Promise<void> {
  await request.post("/__mock/scenario", { data: { ...BASE } });
}

/** Колонка пузыря: min(85% ширины контента ленты, 60ch) — та же норма, что у пузыря (D16). */
async function expectedColumn(page: Page): Promise<number> {
  return page.evaluate(() => {
    const feed = document.querySelector(".dp-feed") as HTMLElement;
    const style = getComputedStyle(feed);
    const content =
      feed.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight);
    const probe = document.createElement("span");
    probe.style.cssText = "position:absolute;visibility:hidden;width:60ch;height:0;";
    feed.appendChild(probe);
    const sixty = probe.getBoundingClientRect().width;
    probe.remove();
    return Math.min(content * 0.85, sixty);
  });
}

for (const width of WIDTHS) {
  test.describe(`DEF-294: колонка хода — ${width}`, () => {
    test.beforeEach(async ({ request }) => {
      await scenario(request);
    });

    test("FAB не пересекает шапку и таймер хода на всём диапазоне прокрутки", async ({ page }) => {
      await page.setViewportSize({ width, height: 900 });
      await page.request.post("/__mock/scenario", { data: { ...BASE, list: "ok" } });
      await page.goto("/?session=session-long-scroll");
      await expect(page.locator(".dp-turn-block").first()).toBeVisible();
      await page.waitForTimeout(300);

      const seenFab = await page.evaluate(() => {
        const fab = document.querySelector(".dp-toup") as HTMLElement | null;
        if (fab === null) return { visible: false, hits: [] as string[], minGap: -1 };
        const intersects = (a: DOMRect, b: DOMRect) =>
          a.left < b.right && a.right > b.left && a.top < b.bottom && a.bottom > b.top;
        const hits: string[] = [];
        let minGap = Number.POSITIVE_INFINITY;
        const total = document.documentElement.scrollHeight - window.innerHeight;
        // Волна 8 (7.4): «к началу» появляется только при прокрутке >2 экранов (TO_TOP_SCREENS),
        // поэтому пересечение проверяется на участке, где кнопка реально есть. Ниже порога её нет
        // — это отдельно сторожит wave8-fab. Начинаем с участка выше порога, чтобы узел не исчез
        // посреди синхронного цикла (React снял бы его на y ≤ 2 экранов).
        for (let y = Math.min(total, 2 * window.innerHeight + 1); y <= total; y += 40) {
          window.scrollTo(0, y);
          const box = fab.getBoundingClientRect();
          if (box.width === 0) continue;
          for (const node of document.querySelectorAll(
            ".dp-turn-sum, .dp-turn-time, .dp-turn-block",
          )) {
            const rect = node.getBoundingClientRect();
            if (rect.height === 0) continue;
            if (intersects(rect, box)) hits.push(`y=${y}:${(node as HTMLElement).className}`);
            if (node.matches(".dp-turn-sum, .dp-turn-time")) {
              minGap = Math.min(minGap, Math.round(box.left - rect.right));
            }
          }
        }
        return {
          visible: fab.getBoundingClientRect().width > 0,
          hits,
          minGap: Number.isFinite(minGap) ? minGap : -1,
        };
      });
      expect(seenFab.visible, "кнопка «наверх» видна в прокрутке — проверка не пустая").toBe(true);
      expect(seenFab.hits, "FAB ни разу не перекрыл шапку/таймер/полосу хода").toEqual([]);
      expect(
        seenFab.minGap,
        "горизонтальный зазор шапки/таймера до FAB ≥ 4 px",
      ).toBeGreaterThanOrEqual(4);
    });

    test("ширина полосы = колонке пузыря, отчёт хода — с тем же краем", async ({ page }) => {
      await page.setViewportSize({ width, height: 900 });
      await page.goto("/?session=session-long-scroll");
      await expect(page.locator(".dp-turn-block").first()).toBeVisible();
      await page.waitForTimeout(300);

      const expected = await expectedColumn(page);
      const shape = await page.evaluate(() => {
        const block = document.querySelector(".dp-turn-block") as HTMLElement;
        const report = block.querySelector(".dp-turn-report") as HTMLElement | null;
        const details = block.querySelector(".dp-turn-details") as HTMLElement;
        const rect = (node: Element) => {
          const box = node.getBoundingClientRect();
          return {
            left: Math.round(box.left),
            right: Math.round(box.right),
            width: Math.round(box.width),
          };
        };
        return {
          block: rect(block),
          report: report === null ? null : rect(report),
          details: rect(details),
          reportOutsideDetails: report !== null && !details.contains(report),
          reportParent: report?.parentElement?.className ?? null,
        };
      });

      expect(
        Math.abs(shape.block.width - expected),
        "полоса = min(85%, 60ch) ±2",
      ).toBeLessThanOrEqual(2);
      expect(shape.report, "готовый отчёт хода есть").not.toBeNull();
      expect(
        Math.abs(shape.report!.width - shape.block.width),
        "ширина отчёта = ширине полосы ±2",
      ).toBeLessThanOrEqual(2);
      expect(shape.report!.right, "правый край отчёта = правому краю полосы").toBe(
        shape.block.right,
      );
      expect(shape.reportOutsideDetails, "отчёт СНАРУЖИ свёртки (DEF-276 цел)").toBe(true);
      expect(shape.reportParent, "отчёт — прямой ребёнок полосы хода").toContain("dp-turn-block");
    });

    test("свёртка/раскрытие хода работает, отчёт остаётся снаружи", async ({ page }) => {
      await page.setViewportSize({ width, height: 900 });
      await page.goto("/?session=session-long-scroll");
      const block = page.locator(".dp-turn-block").first();
      const details = block.locator(".dp-turn-details");
      const sum = block.locator(".dp-turn-sum");
      const report = block.locator(".dp-turn-report");
      await expect(details).toBeVisible();
      await expect(report).toBeVisible();

      const wasOpen = await details.evaluate((node) => (node as HTMLDetailsElement).open);
      await sum.click();
      await expect
        .poll(() => details.evaluate((node) => (node as HTMLDetailsElement).open))
        .toBe(!wasOpen);
      await expect(sum, "шапка хода на месте").toBeVisible();
      await expect(report, "отчёт не спрятался вместе со свёрткой").toBeVisible();
    });
  });
}

test("DEF-294: живой ход (running) — таймер не под FAB, полоса в колонке", async ({
  page,
  request,
}) => {
  await scenario(request);
  // Окно ниже ленты: короткий живой ход всё равно прокручивается, и FAB «наверх» реально виден.
  await page.setViewportSize({ width: 360, height: 480 });
  await page.goto("/?session=session-live-long");
  await expect(page.locator(".dp-turn-details--live")).toBeVisible();
  await page.waitForTimeout(400);
  await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
  await page.waitForTimeout(300);

  const m = await page.evaluate(() => {
    const block = document.querySelector(".dp-turn-block") as HTMLElement;
    const live = document.querySelector(".dp-turn-details--live") as HTMLElement;
    const time = document.querySelector(".dp-turn-time--live") as HTMLElement;
    const fab = document.querySelector(".dp-toup") as HTMLElement | null;
    const rect = (node: Element | null) => {
      if (node === null) return null;
      const box = node.getBoundingClientRect();
      return {
        left: Math.round(box.left),
        right: Math.round(box.right),
        width: Math.round(box.width),
      };
    };
    return {
      block: rect(block),
      live: rect(live),
      time: rect(time),
      fab: rect(fab),
      blockWidth: Math.round(block.getBoundingClientRect().width),
      running: live.getAttribute("open") !== null,
    };
  });

  expect(m.running, "живой ход раскрыт сам").toBe(true);
  expect(m.fab, "кнопка «наверх» видна — проверка не пустая").not.toBeNull();
  expect(m.fab!.width, "FAB 44 px").toBe(44);
  expect(
    m.fab!.left - m.time!.right,
    "таймер живого хода левее FAB с зазором",
  ).toBeGreaterThanOrEqual(4);
  const expected = await expectedColumn(page);
  expect(Math.abs(m.blockWidth - expected), "полоса живого хода = колонке ±2").toBeLessThanOrEqual(
    2,
  );
});
