import { expect, test } from "@playwright/test";

// t55: карточка вопроса В ЛЕНТЕ не должна уходить под НИЖНИЙ СТЕК. DEF-284 сузил резерв страницы до
// ВИДИМОЙ высоты стека (низ → верх верхнего ребёнка: очередь/композер), поэтому и здесь сравниваем не с
// коробкой `min-height` стека (её верх — прозрачный запас под будущую очередь), а с ВИДИМЫМ верхом:
// карточка не накрывается композером/очередью и стоит над ними с дыханием 12 px (было 16).

test.describe("t55 зазор карточки вопроса", () => {
  for (const [w, h] of [
    [320, 603],
    [390, 844],
  ] as const) {
    test(`card.bottom + 12 ≤ видимый верх стека — ${w}x${h}`, async ({ page, request }) => {
      await request.post("/__mock/scenario", {
        data: { question: "single", questionSession: "session-live" },
      });
      await page.setViewportSize({ width: w, height: h });
      await page.goto("/?session=session-live");
      await expect(page.locator("li.dp-qi-row")).toBeVisible();
      await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
      await page.waitForTimeout(300);
      const m = await page.evaluate(() => {
        const g = (s: string) => document.querySelector(s) as HTMLElement;
        const card = g(".dp-qi").getBoundingClientRect();
        const composer = g(".dp-composer").getBoundingClientRect();
        const queue = document.querySelector(".dp-queue")?.getBoundingClientRect() ?? null;
        const contentTop = Math.round(
          Math.min(composer.top, queue === null ? composer.top : queue.top),
        );
        const rows = [...document.querySelectorAll(".dp-feed > li")];
        const last = rows[rows.length - 1] as HTMLElement;
        const meta = g(".dp-qi__meta");
        const mb = meta.getBoundingClientRect();
        return {
          cardBottom: Math.round(card.bottom),
          contentTop,
          lastGap: Math.round(contentTop - last.getBoundingClientRect().bottom),
          metaVisible:
            meta.innerText.includes("ждёт ещё 10 мин") &&
            getComputedStyle(meta).visibility === "visible",
          metaTop: document.elementFromPoint(mb.left + mb.width / 2, mb.top + mb.height / 2)
            ?.className,
        };
      });
      // DEF-284: дыхание ленты внизу — 12 px, единая норма с зазором last→стек.
      expect(m.cardBottom + 12).toBeLessThanOrEqual(m.contentTop);
      expect(m.lastGap).toBeGreaterThanOrEqual(12);
      expect(m.metaVisible).toBe(true);
      expect(m.metaTop).toBe("dp-qi__meta");
    });
  }

  test("resize 390→320 пересчитывает запас", async ({ page, request }) => {
    await request.post("/__mock/scenario", {
      data: { question: "single", questionSession: "session-live" },
    });
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/?session=session-live");
    await expect(page.locator("li.dp-qi-row")).toBeVisible();
    await page.setViewportSize({ width: 320, height: 603 });
    await page.waitForTimeout(400);
    const m = await page.evaluate(() => {
      const c = document.querySelector(".dp-qi")!.getBoundingClientRect();
      const composer = document.querySelector(".dp-composer")!.getBoundingClientRect();
      const queue = document.querySelector(".dp-queue")?.getBoundingClientRect() ?? null;
      return {
        cardBottom: Math.round(c.bottom),
        contentTop: Math.round(Math.min(composer.top, queue === null ? composer.top : queue.top)),
      };
    });
    expect(m.cardBottom + 12).toBeLessThanOrEqual(m.contentTop);
  });
});
