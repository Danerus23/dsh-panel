import { expect, test } from "@playwright/test";

// ВОЛНА 8, 7.3 (вердикт владельца 14.12: «УТВЕРЖДЕНЫ B и C», макет rational-c-feed.html):
// ход и его готовый отчёт — ОДИН блок: отчёт продолжает карточку хода (общая рамка, без зазора,
// низ карточки — 16 px), но остаётся СНАРУЖИ свёртки details — инвариант DEF-276 цел.
// Мутация: вернуть зазор 8 px / border-top у отчёта / скругление 8 у details — тест обязан упасть.

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
  });
});

test("7.3: ход + отчёт одним блоком — общая рамка, без зазора, отчёт снаружи свёртки", async ({
  page,
}) => {
  await page.goto("/?session=session-feed276");
  const block = page.locator(".dp-turn-block").first();
  await expect(block).toHaveCount(1);
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();

  const shape = await page.evaluate(() => {
    const b = document.querySelector(".dp-turn-block") as HTMLElement;
    const d = b.querySelector(".dp-turn-details") as HTMLElement;
    const r = b.querySelector(".dp-turn-report") as HTMLElement;
    const csD = getComputedStyle(d);
    const csR = getComputedStyle(r);
    const csB = getComputedStyle(b);
    const dB = d.getBoundingClientRect();
    const rB = r.getBoundingClientRect();
    const bB = b.getBoundingClientRect();
    return {
      rowGap: csB.rowGap,
      detailsBottom: Math.round(dB.bottom * 10) / 10,
      reportTop: Math.round(rB.top * 10) / 10,
      blockWidth: Math.round(bB.width * 10) / 10,
      reportWidth: Math.round(rB.width * 10) / 10,
      blockRight: Math.round(bB.right),
      reportRight: Math.round(rB.right),
      detailsBorderBottom: csD.borderBottomWidth,
      detailsRadiusTop: csD.borderTopLeftRadius,
      detailsRadiusBottom: csD.borderBottomLeftRadius,
      reportBorderTop: csR.borderTopWidth,
      reportRadiusTop: csR.borderTopLeftRadius,
      reportRadiusBottom: csR.borderBottomRightRadius,
      reportPadding: `${csR.paddingTop} ${csR.paddingRight}`,
      reportBg: csR.backgroundColor,
      detailsBg: csD.backgroundColor,
      reportOutsideDetails: !d.contains(r),
      reportParent: r.parentElement?.className ?? "",
      reportInsideBlock: b.contains(r),
    };
  });

  expect(shape.rowGap, "между ходом и отчётом нет зазора").toBe("0px");
  expect(shape.reportTop, "отчёт примыкает к ходу").toBe(shape.detailsBottom);
  expect(shape.detailsBorderBottom, "низ свёртки не рисует вторую рамку").toBe("0px");
  expect(shape.reportBorderTop, "верх отчёта не рисует вторую рамку").toBe("0px");
  expect(shape.detailsRadiusTop, "верх карточки хода — 16px").toBe("16px");
  expect(shape.detailsRadiusBottom, "низ свёртки скруглён под отчёт").toBe("0px");
  expect(shape.reportRadiusTop, "верх отчёта не скруглён").toBe("0px");
  expect(shape.reportRadiusBottom, "низ общей карточки — 16px").toBe("16px");
  expect(shape.reportPadding, "отчёт — продолжение карточки (9 12)").toBe("9px 12px");
  expect(shape.reportBg, "фон отчёта — фон карточки").toBe(shape.detailsBg);
  expect(shape.reportOutsideDetails, "отчёт СНАРУЖИ свёртки (DEF-276)").toBe(true);
  expect(shape.reportInsideBlock, "отчёт внутри одного блока хода").toBe(true);
  expect(shape.reportParent, "отчёт — прямой ребёнок полосы хода").toContain("dp-turn-block");
  expect(
    Math.abs(shape.reportWidth - shape.blockWidth),
    "ширина отчёта = ширине блока ≤2",
  ).toBeLessThanOrEqual(2);
  expect(shape.reportRight, "правый край отчёта = правому краю блока").toBe(shape.blockRight);
});

test("7.3: DEF-276 цел — отчёт виден и при свёрнутом, и при раскрытом ходе", async ({ page }) => {
  await page.goto("/?session=session-feed276");
  const details = page.locator(".dp-turn-details");
  const report = page.locator(".dp-turn-report");
  const sum = page.locator(".dp-turn-sum");

  await expect(details).not.toHaveAttribute("open", "");
  await expect(report, "свёрнутый ход — отчёт виден").toBeVisible();
  await expect(page.getByText("Промежуточный текст хода.")).toBeHidden();

  await sum.click();
  await expect(details).toHaveAttribute("open", "");
  await expect(report, "раскрытый ход — отчёт по-прежнему виден").toBeVisible();
  await expect(page.getByText("Промежуточный текст хода.")).toBeVisible();

  await sum.click();
  await expect(details).not.toHaveAttribute("open", "");
  await expect(report, "свёрнули — отчёт остался").toBeVisible();
});
