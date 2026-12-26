import { expect, test } from "@playwright/test";

// ВОЛНА 8 (трек C), хвост:
//   6.2 PTR — СНАЧАЛА замер нативного пути: Chrome pull-to-refresh погашен НАМЕРЕННО
//       (`overscroll-behavior-y: contain` на html/body, DEF-285: иначе жест «вниз» по шторке
//       перезагружал страницу). Значит нативного PTR нет → свой pull-to-reveal (индикатор у
//       верхней кромки, отпустили за порогом → список перечитывается). Замер — в этом же тесте.
//   6.3 content-visibility длинных лент — замер с reserve: высота с запасом (contain-intrinsic-size)
//       сверяется с полной раскладкой (content-visibility: visible) и не должна «схлопываться».

type ScenarioRequest = {
  post: (url: string, options: { data: Record<string, unknown> }) => Promise<unknown>;
};

async function scenario(
  request: ScenarioRequest,
  overrides: Record<string, unknown> = {},
): Promise<void> {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      health: "ok",
      panel: "ok",
      spaces: "on",
      question: "none",
      ...overrides,
    },
  });
  await request.post("/__mock/s3-reset", { data: {} });
}

test.beforeEach(async ({ request }) => {
  await scenario(request);
});

test("Волна 8 C: нативный PTR погашен contain (замер) → свой pull-to-reveal обновляет список", async ({
  page,
  request,
}) => {
  // Задержка ВТОРОГО чтения списка: индикатор «Обновление…» успевает быть видимым для проверки.
  let delay = false;
  await page.route("**/api/phone/sessions", async (route) => {
    if (delay) await new Promise((resolve) => setTimeout(resolve, 600));
    await route.continue();
  });

  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  await expect(page.locator("button.conn")).toHaveClass(/conn--on/);

  // ЗАМЕР нативного пути: собственный CSS гасит pull-to-refresh — нативного PTR нет.
  const overscroll = await page.evaluate(() => ({
    html: getComputedStyle(document.documentElement).overscrollBehaviorY,
    body: getComputedStyle(document.body).overscrollBehaviorY,
  }));
  expect(overscroll.html, "html: нативный pull-to-refresh погашен (DEF-285)").toBe("contain");
  expect(overscroll.body, "body: то же").toBe("contain");

  const before = (await (await request.get("/__mock/s3")).json()) as { listCalls: number };
  delay = true;

  // Тянем от верхней кромки (касание + два touchmove), индикатор раскрывается.
  await page.evaluate(() => {
    const node = document.querySelector("main.dp-page-chats");
    if (!(node instanceof HTMLElement)) throw new Error("нет main");
    const fire = (type: string, y: number, active: boolean) => {
      const touch = new Touch({
        identifier: 1,
        target: node,
        clientX: 140,
        clientY: y,
        pageX: 140,
        pageY: y,
      });
      node.dispatchEvent(
        new TouchEvent(type, {
          bubbles: true,
          cancelable: true,
          touches: active ? [touch] : [],
          targetTouches: active ? [touch] : [],
          changedTouches: [touch],
        }),
      );
    };
    fire("touchstart", 100, true);
    fire("touchmove", 180, true);
    fire("touchmove", 300, true);
  });

  const indicator = page.locator(".dp-ptr");
  await expect(indicator).toHaveAttribute("data-ptr", "pulling");
  const height = await indicator.evaluate((node) => node.getBoundingClientRect().height);
  expect(height, "индикатор раскрыт по пальцу (предел 64)").toBeGreaterThan(40);

  // Отпустили за порогом (48) — список перечитывается; индикатор говорит «Обновление…».
  await page.evaluate(() => {
    const node = document.querySelector("main.dp-page-chats");
    if (!(node instanceof HTMLElement)) throw new Error("нет main");
    const touch = new Touch({
      identifier: 1,
      target: node,
      clientX: 140,
      clientY: 300,
      pageX: 140,
      pageY: 300,
    });
    node.dispatchEvent(
      new TouchEvent("touchend", {
        bubbles: true,
        cancelable: true,
        touches: [],
        targetTouches: [],
        changedTouches: [touch],
      }),
    );
  });

  await expect(page.locator(".dp-ptr")).toHaveAttribute("data-ptr", "refreshing");
  await expect(page.locator(".dp-ptr")).toContainText("Обновление…");
  await expect
    .poll(
      async () =>
        ((await (await request.get("/__mock/s3")).json()) as { listCalls: number }).listCalls,
    )
    .toBeGreaterThan(before.listCalls);
  // Индикатор гаснет, список на месте.
  await expect(page.locator(".dp-ptr")).toHaveCount(0);
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
});

test("Волна 8 C: PTR коротким потягиванием (< порога) — без перечитывания, индикатор закрыт", async ({
  page,
  request,
}) => {
  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  await expect(page.locator("button.conn")).toHaveClass(/conn--on/);
  const before = (await (await request.get("/__mock/s3")).json()) as { listCalls: number };

  await page.evaluate(() => {
    const node = document.querySelector("main.dp-page-chats");
    if (!(node instanceof HTMLElement)) throw new Error("нет main");
    const fire = (type: string, y: number, active: boolean) => {
      const touch = new Touch({
        identifier: 1,
        target: node,
        clientX: 140,
        clientY: y,
        pageX: 140,
        pageY: y,
      });
      node.dispatchEvent(
        new TouchEvent(type, {
          bubbles: true,
          cancelable: true,
          touches: active ? [touch] : [],
          targetTouches: active ? [touch] : [],
          changedTouches: [touch],
        }),
      );
    };
    fire("touchstart", 100, true);
    fire("touchmove", 130, true);
    fire("touchend", 130, false);
  });

  await page.waitForTimeout(400);
  const after = (await (await request.get("/__mock/s3")).json()) as { listCalls: number };
  expect(after.listCalls, "короткое потягивание список не перечитывает").toBe(before.listCalls);
  await expect(page.locator(".dp-ptr")).toHaveCount(0);
});

test("Волна 8 C: content-visibility — только ДЛИННАЯ лента; короткая и список остаются обычными", async ({
  page,
}) => {
  // Короткая лента: правило не включается — интерактивность не ждёт первой раскладки.
  await page.goto("/?session=session-done");
  await expect(page.locator(".dp-feed > li").first()).toBeVisible();
  expect(
    await page
      .locator(".dp-feed > li")
      .first()
      .evaluate((node) => getComputedStyle(node).contentVisibility),
  ).toBe("visible");

  // Строки списка — тоже обычные: их строки — цели, а не содержимое длинной ленты.
  await page.goto("/");
  await expect(page.locator(".dp-list-row").first()).toBeVisible();
  expect(
    await page
      .locator(".dp-list-row")
      .first()
      .evaluate((node) => getComputedStyle(node).contentVisibility),
  ).toBe("visible");
});

test("Волна 8 C: content-visibility длинной ленты — запас 88 px держит высоту (замер)", async ({
  page,
}) => {
  await page.goto("/?session=session-long");
  await expect(page.locator(".dp-feed > li").first()).toBeVisible();
  expect(await page.locator(".dp-feed > li").count()).toBeGreaterThan(8);

  const first = page.locator(".dp-feed > li").first();
  expect(await first.evaluate((node) => getComputedStyle(node).contentVisibility)).toBe("auto");
  expect(await first.evaluate((node) => getComputedStyle(node).containIntrinsicSize)).toContain(
    "88px",
  );

  const sizes = await page.evaluate(() => {
    const items = [...document.querySelectorAll<HTMLElement>(".dp-feed > li")];
    const feed = document.querySelector<HTMLElement>(".dp-feed");
    if (feed === null) throw new Error("нет ленты");
    const measure = () => feed.getBoundingClientRect().height;
    const reserved = measure();
    items.forEach((item) => {
      item.style.contentVisibility = "visible";
    });
    const laid = measure();
    items.forEach((item) => {
      item.style.contentVisibility = "";
    });
    return { reserved, laid, rows: items.length };
  });

  expect(sizes.rows).toBeGreaterThan(8);
  expect(Math.abs(sizes.reserved - sizes.laid) / sizes.laid).toBeLessThanOrEqual(0.05);
});
