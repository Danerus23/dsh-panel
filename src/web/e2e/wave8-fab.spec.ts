import { expect, test, type APIRequestContext } from "@playwright/test";

// ВОЛНА 8, 7.4 (вердикт владельца 14.12, макет rational-c-feed):
//   * FAB «к последнему» — КРУГЛЫЙ 44×44, справа 12, над композером (`запас + 12`), с бейджем новых;
//   * «к началу» — ТОЛЬКО при прокрутке БОЛЬШЕ двух экранов (>2 × innerHeight), на 8 выше нижней.
// Мутация: вернуть scrollY > 0 / квадратные углы / scrollY=600 — тест обязан упасть.

const BASE = {
  authed: true,
  lang: "ru",
  list: "ok",
  pair: "ok",
  queue: "empty",
  question: "none",
  steady: false,
} as const;

async function scenario(request: APIRequestContext): Promise<void> {
  await request.post("/__mock/scenario", { data: { ...BASE } });
}

test("7.4: FAB «к последнему» круглый 44×44, справа 12, над композером; бейдж новых — счёт и имя", async ({
  page,
  request,
}) => {
  await scenario(request);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-long-scroll");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Длинная лента");
  await expect(page.locator(".dp-feed li").last()).toBeVisible();
  await page.waitForTimeout(300);

  // Ушли от низа (нижняя FAB видна), но НЕ к самому верху.
  await page.evaluate(() => window.scrollTo(0, window.innerHeight * 2 + 100));
  const down = page.locator(".dp-tolast");
  await expect(down).toBeVisible();

  const shape = await down.evaluate((node) => {
    const box = node.getBoundingClientRect();
    const style = getComputedStyle(node);
    return {
      width: Math.round(box.width),
      height: Math.round(box.height),
      right: Math.round(window.innerWidth - box.right),
      bottom: Math.round(window.innerHeight - box.bottom),
      borderRadius: style.borderTopLeftRadius,
      radiusAll: `${style.borderTopLeftRadius} ${style.borderTopRightRadius} ${style.borderBottomLeftRadius} ${style.borderBottomRightRadius}`,
      reserve: Number.parseFloat(
        getComputedStyle(document.documentElement).getPropertyValue("--dp-bottom-reserve"),
      ),
    };
  });

  expect(shape.width, "FAB 44×44").toBe(44);
  expect(shape.height, "FAB 44×44").toBe(44);
  expect(shape.borderRadius, "FAB круглый").toBe("50%");
  expect(shape.radiusAll, "круглый со всех углов").toBe("50% 50% 50% 50%");
  expect(shape.right, "справа 12 (макет)").toBe(12);
  expect(shape.bottom, "над композером: запас снизу + 12").toBe(shape.reserve + 12);

  await expect(down.locator(".dp-tolast-badge"), "новых нет — бейджа нет").toHaveCount(0);

  // Пока человек читает выше, живой поток приносит два новых сообщения — бейдж их считает.
  const pushed = await request.post("/__mock/push", { data: { count: 2 } });
  expect(pushed.ok(), "живой кадр отправлен").toBe(true);
  await expect(down.locator(".dp-tolast-badge")).toHaveText("2");
  await expect(down).toHaveAttribute("aria-label", "К последнему сообщению, новых: 2");
  await expect(down, "человек остался выше низа").toBeVisible();
});

test("7.4: «к началу» только при прокрутке >2 экранов; на 8 выше нижней FAB", async ({
  page,
  request,
}) => {
  await scenario(request);
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-long-scroll");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Длинная лента");
  await expect(page.locator(".dp-feed li").last()).toBeVisible();
  await page.waitForTimeout(300);

  await page.evaluate(() => window.scrollTo(0, 0));
  await page.waitForTimeout(200);
  await expect(page.locator(".dp-toup"), "в начале — кнопки нет").toHaveCount(0);

  await page.evaluate(() => window.scrollTo(0, window.innerHeight * 2));
  // Даём scroll-обработчику и React-состоянию встать: иначе проверка «ещё нет» прошла бы до рендера.
  await page.waitForTimeout(200);
  await expect(page.locator(".dp-toup"), "ровно 2 экрана — ещё нет").toHaveCount(0);

  await page.evaluate(() => window.scrollTo(0, window.innerHeight * 2 + 100));
  const up = page.locator(".dp-toup");
  await expect(up, "больше 2 экранов — верхняя есть").toBeVisible();
  const down = page.locator(".dp-tolast");
  await expect(down, "нижняя видна — проверка геометрии не пустая").toBeVisible();

  const gap = await page.evaluate(() => {
    const upNode = document.querySelector(".dp-toup") as HTMLElement;
    const downNode = document.querySelector(".dp-tolast") as HTMLElement;
    const upBox = upNode.getBoundingClientRect();
    const downBox = downNode.getBoundingClientRect();
    return {
      gap: Math.round(downBox.top - upBox.bottom),
      upBottom: Math.round(window.innerHeight - upBox.bottom),
      reserve: Number.parseFloat(
        getComputedStyle(document.documentElement).getPropertyValue("--dp-bottom-reserve"),
      ),
      upSize: [Math.round(upBox.width), Math.round(upBox.height)],
    };
  });
  expect(gap.upSize, "верхняя — 44×44").toEqual([44, 44]);
  expect(gap.gap, "зазор между FAB — 8").toBe(8);
  expect(gap.upBottom, "верхняя — запас + 64").toBe(gap.reserve + 64);

  await up.click();
  await expect
    .poll(() => page.evaluate(() => Math.round(window.scrollY)), { message: "прыжок к началу" })
    .toBe(0);
  await expect(page.locator(".dp-toup"), "в начале верхняя исчезает").toHaveCount(0);
});
