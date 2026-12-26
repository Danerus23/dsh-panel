import { expect, test } from "@playwright/test";

test.describe("t43 остаток t42", () => {
  test("день — «Сегодня» по центру с линиями; статус — пилюля", async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/?session=session-live");
    const day = page.locator(".dp-day-start").first();
    await expect(day).toHaveAttribute("data-day", "Сегодня");
    const line = await day.evaluate((node) => ({
      before: getComputedStyle(node, "::before").textTransform,
      after: getComputedStyle(node, "::after").borderTopWidth,
    }));
    expect(line.before).toBe("uppercase");
    expect(line.after).not.toBe("0px");
    const meta = page.locator(".dp-page-session .dp-head .dp-meta");
    await expect(meta).toContainText(/Работает|Ждёт ответа/);
    expect(await meta.evaluate((node) => getComputedStyle(node).borderRadius)).toBe("0px");
    await page.goto("/?design=1&session=design-live");
    const turn = page.locator(".dp-page-session .dp-turn-block").first();
    await expect(turn).toBeVisible();
    // Живой ход уже открыт; завершённый — закрыт: раскрываем только если закрыт.
    if ((await turn.locator(".dp-turn-details").getAttribute("open")) === null)
      await turn.locator(".dp-turn-sum").click();
    expect(
      await turn
        .locator(".dp-tg")
        .first()
        .evaluate((node) => getComputedStyle(node).borderRadius),
    ).toBe("6px");
  });

  test("820 — мета списка 340 одной строкой; меню с хинтами", async ({ page }) => {
    await page.setViewportSize({ width: 820, height: 1180 });
    await page.goto("/");
    await page.locator(".dp-row.chat").first().click();
    const meta = page.locator(".dp-wide-list .dp-head .dp-meta");
    await expect(meta).toBeVisible();
    const h = await meta.evaluate((node) => node.getBoundingClientRect().height);
    expect(h).toBeLessThanOrEqual(26);
    await page.getByRole("button", { name: "Приложение" }).click();
    await expect(page.locator(".dp-pick-hint").first()).toBeVisible();
    await page.keyboard.press("Escape");
  });
});
