import { expect, test } from "@playwright/test";

test.describe("t35 планшет/Fold3", () => {
  test("820 — две колонки 340+480, список и сессия одновременно", async ({ page }) => {
    await page.setViewportSize({ width: 820, height: 1180 });
    await page.goto("/");
    await page.locator(".dp-row.chat").first().click();
    await expect(page.locator(".dp-wide")).toBeVisible();
    const cols = await page
      .locator(".dp-wide")
      .evaluate((node) => getComputedStyle(node).gridTemplateColumns);
    expect(cols).toBe("340px 480px");
    await expect(page.locator(".dp-wide-list")).toBeVisible();
    await expect(page.locator(".dp-wide-session")).toBeVisible();
    expect(await page.locator(".dp-wide-list .dp-page-chats").count()).toBe(1);
  });

  test("673 — один столбец, без двухколоночной обёртки", async ({ page }) => {
    await page.setViewportSize({ width: 673, height: 841 });
    await page.goto("/");
    await page.locator(".dp-row.chat").first().click();
    await expect(page.locator(".dp-wide")).toHaveCount(0);
    const width = await page
      .locator(".dp-page")
      .evaluate((node) => node.getBoundingClientRect().width);
    expect(width).toBeLessThanOrEqual(673);
  });
});
