import { expect, test } from "@playwright/test";

test.describe("t41 доводка", () => {
  test("340 — мета списка одной строкой без переноса", async ({ page }) => {
    await page.setViewportSize({ width: 340, height: 740 });
    await page.goto("/");
    const meta = page.locator(".dp-page-chats .dp-head .dp-meta");
    await expect(meta).toBeVisible();
    const shape = await meta.evaluate((node) => {
      const style = getComputedStyle(node);
      return { height: node.getBoundingClientRect().height, line: parseFloat(style.lineHeight) };
    });
    expect(shape.height).toBeLessThanOrEqual(shape.line * 1.6);
    expect(await meta.evaluate((node) => getComputedStyle(node).whiteSpace)).toBe("nowrap");
  });

  test("вопрос: «Позже» видно в свёрнутой карточке", async ({ page, request }) => {
    await request.post("/__mock/scenario", {
      data: { question: "single", questionSession: "session-live" },
    });
    await page.goto("/?session=session-live");
    const later = page.locator(".dp-qi__later");
    await expect(later).toBeVisible();
    await later.click();
    await expect(page.locator(".dp-qi__body .dp-question")).toBeHidden();
  });

  test("820 — нижний стек в колонке сессии", async ({ page }) => {
    await page.setViewportSize({ width: 820, height: 1180 });
    await page.goto("/");
    await page.locator(".dp-row.chat").first().click();
    const bottom = page.locator(".dp-bottom.dp-bottom-session");
    await expect(bottom).toBeVisible();
    const box = await bottom.boundingBox();
    expect(box).not.toBeNull();
    expect(Math.round(box!.x)).toBeGreaterThanOrEqual(340);
    expect(Math.round(box!.x + box!.width)).toBeLessThanOrEqual(820);
  });
});
