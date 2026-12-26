import { expect, test } from "@playwright/test";

test.describe("t49 плавающая кнопка и зазор", () => {
  test("320: «вниз» не поверх карточки вопроса, зазор ≥16", async ({ page, request }) => {
    await request.post("/__mock/scenario", {
      data: { question: "single", questionSession: "session-live" },
    });
    await page.setViewportSize({ width: 320, height: 720 });
    await page.goto("/?session=session-live");
    await expect(page.locator(".dp-qi")).toBeVisible();
    await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
    await page.waitForTimeout(300);
    const m = await page.evaluate(() => {
      const stack = document.querySelector(".dp-bottom-session") as HTMLElement;
      const rows = [...document.querySelectorAll(".dp-feed > li")];
      const last = rows[rows.length - 1] as HTMLElement;
      const tolast = document.querySelector(".dp-tolast") as HTMLElement | null;
      const card = document.querySelector(".dp-qi") as HTMLElement;
      const t = tolast?.getBoundingClientRect();
      const c = card.getBoundingClientRect();
      const overlap =
        t !== undefined &&
        t.right > c.left &&
        t.left < c.right &&
        t.bottom > c.top &&
        t.top < c.bottom;
      return {
        gap: Math.round(stack.getBoundingClientRect().top - last.getBoundingClientRect().bottom),
        tolastDisplay: tolast ? getComputedStyle(tolast).visibility : "hidden",
        overlap,
      };
    });
    expect(m.gap).toBeGreaterThanOrEqual(16);
    expect(m.overlap).toBe(false);
    expect(m.tolastDisplay).toBe("hidden");
  });
});
