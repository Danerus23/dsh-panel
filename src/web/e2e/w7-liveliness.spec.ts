import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// ВОЛНА 7, трек C — cheap-пакет живости (PROPOSAL-native-feel, этапы 1–3).
//
// Named-проверки по пунктам пакета:
//   1) приход сообщения — fade+slide 8 px (`.dp-arrive`), reduce гасит;
//   2) typing-пульс у ЖИВОГО хода (три точки; фаза снята DEF-300), у завершённого нет;
//   3) pressed/ripple — классы на pointerdown, reduce не ставит;
//   4) stagger списка — кап 8, шаг 20 мс;
//   5) раскрытие группы списка — grid-rows 0fr↔1fr 200 мс; свёртки details — dp-reveal;
//   6) единый тост-контейнер [`data-toast-container`] — один, тост внутри;
//   7) skeleton-шиммер (псевдоэлемент) и бейдж копии `.dp-copy-badge` (cachedAt);
//   8) кроссфейд темы/языка — View Transition 200 мс, reduce не зовёт;
//   9) edge-fade ленты (mask-image) и flash-подсветка перехода 600 мс.
//
// Морфинг стоп↔отправка снят вердиктом владельца №2 (две кнопки всегда, реализация B);
// TaskComposer здесь не трогается.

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
  spaces: "on",
  liveRunning: true,
  steady: false,
  listLive: "ok",
  photoFeed: "none",
  attachment: "ok",
  steer: "ok",
  edit: "ok",
  rename: "ok",
  wrename: "ok",
  health: "ok",
} as const;

async function scenario(
  request: APIRequestContext,
  extra: Record<string, unknown> = {},
): Promise<void> {
  const response = await request.post("/__mock/scenario", { data: { ...BASE, ...extra } });
  expect(response.ok(), "сценарий стенда применён").toBe(true);
  await request.post("/__mock/s3-reset", { data: {} });
}

test.beforeEach(async ({ request }) => {
  await scenario(request);
});

test.afterEach(async ({ request }) => {
  // Сценарий в стенде глобальный: не оставляем следующиму файлу вопрос/особый список.
  await request.post("/__mock/scenario", { data: BASE });
  await request.post("/__mock/s3-reset", { data: {} });
});

type VtSpy = {
  calls: number;
  anims: { name: string; duration: number }[];
};

/** Наблюдатель за View Transition (тот же приём, что в w6-motion). */
async function spyViewTransitions(page: Page): Promise<void> {
  await page.addInitScript(() => {
    const w = window as unknown as { __vt: VtSpy };
    w.__vt = { calls: 0, anims: [] };
    const native = document.startViewTransition?.bind(document);
    if (typeof native !== "function") return;
    Object.defineProperty(document, "startViewTransition", {
      configurable: true,
      value: (callback: () => void) => {
        w.__vt.calls += 1;
        const transition = native(callback);
        const collect = () => {
          const list = document
            .getAnimations()
            .filter((animation) =>
              ((animation.effect as KeyframeEffect | null)?.pseudoElement ?? "").includes(
                "view-transition",
              ),
            );
          if (list.length > 0) {
            w.__vt.anims = list.map((animation) => {
              const timing = animation.effect?.getTiming();
              return {
                name: (animation as unknown as { animationName?: string }).animationName ?? "",
                duration: Number(timing?.duration ?? 0),
              };
            });
            return;
          }
          requestAnimationFrame(collect);
        };
        requestAnimationFrame(collect);
        return transition;
      },
    });
  });
}

async function vt(page: Page): Promise<VtSpy> {
  await expect
    .poll(async () => page.evaluate(() => Boolean((window as unknown as { __vt?: VtSpy }).__vt)))
    .toBe(true);
  return page.evaluate(() => (window as unknown as { __vt: VtSpy }).__vt);
}

async function openSettings(page: Page): Promise<void> {
  await page.locator(".dp-head-menu").click();
  await page.getByRole("button", { name: "Настройки" }).click();
  await expect(page.getByRole("button", { name: "Тёмная" })).toBeVisible();
}

test("W7: приход сообщения — fade+slide 8px; только появившаяся строка получает dp-arrive", async ({
  page,
}) => {
  await page.goto("/?session=session-w7-arrive");
  const fresh = page.locator(".dp-feed > li", { hasText: "Новое сообщение пришло." });
  await expect(fresh).toBeVisible({ timeout: 8_000 });
  await expect(fresh).toHaveClass(/dp-arrive/u);
  const shape = await fresh.evaluate((node) => {
    const style = getComputedStyle(node);
    return {
      name: style.animationName,
      duration: style.animationDuration,
      easing: style.animationTimingFunction,
    };
  });
  expect(shape.name).toBe("dp-arrive");
  expect(shape.duration, "200 мс").toBe("0.2s");
  expect(shape.easing).toContain("cubic-bezier");
});

test("W7: reduce — приход сообщения без анимации", async ({ browser }) => {
  const context = await browser.newContext({
    viewport: { width: 360, height: 800 },
    reducedMotion: "reduce",
  });
  const page = await context.newPage();
  await page.goto("/?session=session-w7-arrive");
  const fresh = page.locator(".dp-feed > li", { hasText: "Новое сообщение пришло." });
  await expect(fresh).toBeVisible({ timeout: 8_000 });
  expect(await fresh.evaluate((node) => getComputedStyle(node).animationName)).toBe("none");
  await context.close();
});

test("W7: typing-пульс — три точки у живого хода, у завершённого нет; reduce гасит", async ({
  page,
  browser,
}) => {
  await page.goto("/?session=session-feed276-live");
  await expect(page.locator(".dp-turn-details--live")).toBeVisible();
  const dots = page.locator(".dp-typing.typing i");
  await expect(dots).toHaveCount(3);
  expect(await dots.first().evaluate((node) => getComputedStyle(node).animationName)).toBe("dots");
  await expect(page.locator(".dp-typing")).toHaveAttribute("aria-hidden", "true");

  await page.goto("/?session=session-feed276");
  await expect(page.locator(".dp-turn-details")).toBeVisible();
  await expect(page.locator(".dp-typing")).toHaveCount(0);

  const context = await browser.newContext({
    viewport: { width: 360, height: 800 },
    reducedMotion: "reduce",
  });
  const reducedPage = await context.newPage();
  await reducedPage.goto("/?session=session-feed276-live");
  const pulse = reducedPage.locator(".dp-typing.typing i").first();
  await expect(pulse).toHaveCount(1);
  expect(await pulse.evaluate((node) => getComputedStyle(node).animationName)).toBe("none");
  await context.close();
});

test("W7: pressed/ripple — pointerdown ставит слой, pointerup снимает; reduce не ставит", async ({
  page,
  browser,
}) => {
  await page.goto("/");
  const button = page.locator(".dp-head-menu");
  await expect(button).toBeVisible();
  const box = (await button.boundingBox())!;
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  await page.mouse.down();
  await expect(button).toHaveClass(/is-pressed/u);
  await expect(button).toHaveClass(/dp-ripple/u);
  expect(await button.evaluate((node) => getComputedStyle(node).transform), "scale 0.97").not.toBe(
    "none",
  );
  await page.mouse.up();
  await expect(button).not.toHaveClass(/is-pressed/u);

  const context = await browser.newContext({
    viewport: { width: 360, height: 800 },
    reducedMotion: "reduce",
  });
  const reducedPage = await context.newPage();
  await reducedPage.goto("/");
  const reducedButton = reducedPage.locator(".dp-head-menu");
  const reducedBox = (await reducedButton.boundingBox())!;
  await reducedPage.mouse.move(
    reducedBox.x + reducedBox.width / 2,
    reducedBox.y + reducedBox.height / 2,
  );
  await reducedPage.mouse.down();
  await expect(reducedButton).not.toHaveClass(/is-pressed/u);
  await expect(reducedButton).not.toHaveClass(/dp-ripple/u);
  await reducedPage.mouse.up();
  await context.close();
});

test("W7: stagger списка — кап 8 (после восьмой задержка та же), шаг 20 мс", async ({
  page,
  browser,
}) => {
  await scenario(page.request, { list: "many", spaces: "on" });
  await page.goto("/");
  await expect(page.locator(".dp-list-row").first()).toBeVisible();
  const rows = await page.locator(".dp-list-row").evaluateAll((nodes) =>
    nodes.slice(0, 12).map((node) => {
      const style = getComputedStyle(node);
      return {
        stagger: node.getAttribute("data-stagger"),
        name: style.animationName,
        duration: style.animationDuration,
        delay: style.animationDelay,
      };
    }),
  );
  expect(rows.length).toBeGreaterThanOrEqual(10);
  expect(rows[0]!.delay).toBe("0s");
  expect(rows[0]!.name).toBe("dp-list-in");
  expect(rows[0]!.duration).toBe("0.2s");
  expect(rows[7]!.delay, "восьмая строка — 7×20 мс").toBe("0.14s");
  expect(rows[8]!.delay, "девятая — кап 8 (160 мс), не 160+").toBe("0.16s");
  expect(rows[9]!.delay, "десятая — тот же кап").toBe("0.16s");
  expect(rows[8]!.stagger).toBe("8");
  expect(rows[9]!.stagger).toBe("8");

  const context = await browser.newContext({
    viewport: { width: 360, height: 800 },
    reducedMotion: "reduce",
  });
  const reducedPage = await context.newPage();
  await reducedPage.goto("/");
  await expect(reducedPage.locator(".dp-list-row").first()).toBeVisible();
  expect(
    await reducedPage
      .locator(".dp-list-row")
      .first()
      .evaluate((node) => getComputedStyle(node).animationName),
  ).toBe("none");
  await context.close();
});

test("W7: раскрытие — группа списка grid-rows 200 мс (сворачивается/раскрывается), свёртка details — dp-reveal", async ({
  page,
  request,
}) => {
  await scenario(request, { spaces: "two" });
  await page.goto("/");
  const group = page.locator(".dp-group").filter({ hasText: "Harness" }).first();
  const body = group.locator(".dp-group-body");
  await expect(body).toHaveAttribute("data-open", "true");
  expect(await body.evaluate((node) => getComputedStyle(node).transitionProperty)).toBe(
    "grid-template-rows",
  );
  expect(await body.evaluate((node) => getComputedStyle(node).transitionDuration)).toBe("0.2s");
  await group.locator(".dp-group-toggle").click();
  await expect(body).toHaveAttribute("data-open", "false");
  await expect(body).toHaveAttribute("inert", "");
  await expect
    .poll(() => body.evaluate((node) => Math.round(node.getBoundingClientRect().height)))
    .toBeLessThanOrEqual(1);
  await group.locator(".dp-group-toggle").click();
  await expect(body).toHaveAttribute("data-open", "true");
  await expect(group.locator(".dp-row").first()).toBeVisible();

  await page.goto("/?session=session-feed276");
  await expect(page.locator(".dp-turn-details")).toBeVisible();
  await page.locator(".dp-turn-sum").click();
  const revealed = page.locator(".dp-turn-body");
  await expect(revealed).toBeVisible();
  expect(await revealed.evaluate((node) => getComputedStyle(node).animationName)).toBe("dp-reveal");
  expect(await revealed.evaluate((node) => getComputedStyle(node).animationDuration)).toBe("0.18s");
});

test("W7: единый тост-контейнер — один .dp-toasts[data-toast-container], тост вопроса внутри", async ({
  page,
  request,
}) => {
  await scenario(request, {
    question: "single",
    questionSession: "session-live",
    answer: "ok",
  });
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-qi__summary")).toBeVisible({ timeout: 8_000 });
  await page.locator(".dp-qi__text").click();
  await expect(page.locator(".dp-question")).toBeVisible();

  // Пустой контейнер уже один и живёт в нижнем стеке (гасится CSS :empty).
  await expect(page.locator(".dp-bottom-session [data-toast-container]")).toHaveCount(1);

  await request.post("/__mock/scenario", { data: { question: "taken" } });
  const toast = page.locator(".dp-toast-answer");
  await expect(toast).toBeVisible({ timeout: 10_000 });
  await expect(page.locator(".dp-toasts[data-toast-container]")).toHaveCount(1);
  await expect(
    page.locator(".dp-bottom-session [data-toast-container] .dp-toast.dp-toast-answer"),
  ).toHaveCount(1);
  const outside = await page
    .locator(".dp-toast")
    .evaluateAll(
      (nodes) => nodes.filter((node) => node.closest("[data-toast-container]") === null).length,
    );
  expect(outside, "ни одного тоста вне единого контейнера").toBe(0);
});

test("W7: skeleton-шиммер (псевдоэлемент) — анимация идёт; reduce гасит", async ({
  page,
  browser,
}) => {
  await page.route("**/api/phone/sessions**", async (route) => {
    await new Promise((resolve) => setTimeout(resolve, 1_500));
    await route.continue();
  });
  await page.goto("/");
  const skeleton = page.locator(".dp-skeleton li").first();
  await expect(skeleton).toBeVisible();
  const shimmer = await skeleton.evaluate((node) => {
    const style = getComputedStyle(node, "::after");
    return { name: style.animationName, duration: style.animationDuration };
  });
  expect(shimmer.name).toBe("dp-skeleton-shimmer");
  expect(shimmer.duration).toBe("1.2s");
  await expect(page.locator(".dp-list-row").first()).toBeVisible({ timeout: 10_000 });

  const context = await browser.newContext({
    viewport: { width: 360, height: 800 },
    reducedMotion: "reduce",
  });
  const reducedPage = await context.newPage();
  await reducedPage.route("**/api/phone/sessions**", async (route) => {
    await new Promise((resolve) => setTimeout(resolve, 1_500));
    await route.continue();
  });
  await reducedPage.goto("/");
  const reducedSkeleton = reducedPage.locator(".dp-skeleton li").first();
  await expect(reducedSkeleton).toBeVisible();
  expect(
    await reducedSkeleton.evaluate((node) => getComputedStyle(node, "::after").animationName),
  ).toBe("none");
  await context.close();
});

test("W7: бейдж копии — один узел на экран, cachedAt числом, слова существующим ключом (вне ONLINE)", async ({
  page,
  request,
}) => {
  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  await expect
    .poll(async () => page.evaluate(() => localStorage.getItem("dsh.phone.cache.list") !== null))
    .toBe(true);
  // DEF-318: бейдж копии — только вне ONLINE. Панель недоступна (health down), снимок есть →
  // cachedAt остаётся, состояние PANEL_LOST; сеть браузера при этом «есть».
  await scenario(request, { health: "down" });
  await page.context().route("**/api/phone/sessions**", (route) => route.abort());
  await page.reload();
  await expect(page.locator(".dp-row.chat").first()).toBeVisible({ timeout: 8_000 });
  await expect(page.locator(".conn--lost")).toBeVisible({ timeout: 20_000 });
  const badge = page.locator(".dp-copy-badge");
  await expect(badge).toHaveCount(1);
  await expect(badge).toContainText(/Данные на \d{2}:\d{2}/u);
  expect(await badge.getAttribute("data-copy-at")).toMatch(/^\d+$/u);
  await expect(page.locator(".dp-copy-badge").first()).toHaveAttribute("role", "status");
});

test("W7: кроссфейд темы — View Transition 200 мс, reduce не зовёт API", async ({
  page,
  browser,
}) => {
  await spyViewTransitions(page);
  await page.goto("/");
  await expect(page.locator(".dp-row.chat").first()).toBeVisible();
  await openSettings(page);
  expect((await vt(page)).calls, "до смены темы переходов нет").toBe(0);

  await page.getByRole("button", { name: "Тёмная" }).click();
  await expect.poll(async () => (await vt(page)).calls).toBe(1);
  await expect.poll(async () => (await vt(page)).anims.length).toBeGreaterThan(0);
  const anims = (await vt(page)).anims;
  expect(anims.some((item) => item.name === "dp-soften-in")).toBe(true);
  expect(anims.some((item) => item.name === "dp-soften-out")).toBe(true);
  expect(anims.every((item) => item.duration === 200)).toBe(true);
  await expect
    .poll(() => page.evaluate(() => document.documentElement.dataset["dpTheme"]))
    .toBe("dark");

  const context = await browser.newContext({
    viewport: { width: 360, height: 800 },
    reducedMotion: "reduce",
  });
  const reducedPage = await context.newPage();
  await spyViewTransitions(reducedPage);
  await reducedPage.goto("/");
  await expect(reducedPage.locator(".dp-row.chat").first()).toBeVisible();
  await openSettings(reducedPage);
  await reducedPage.getByRole("button", { name: "Тёмная" }).click();
  await expect
    .poll(() => reducedPage.evaluate(() => document.documentElement.dataset["dpTheme"]))
    .toBe("dark");
  expect((await vt(reducedPage)).calls, "reduce — API не зван").toBe(0);
  expect(
    await reducedPage.evaluate(() => document.documentElement.classList.contains("dp-soften")),
  ).toBe(false);
  expect(
    await reducedPage.evaluate(() => document.documentElement.hasAttribute("data-dp-soft")),
  ).toBe(false);
  await context.close();
});

test("W7: edge-fade ленты (mask-image) и flash-подсветка перехода 600 мс", async ({
  page,
  browser,
  request,
}) => {
  await page.goto("/?session=session-feed276");
  await expect(page.locator(".dp-feed")).toBeVisible();
  const mask = await page.locator(".dp-feed").evaluate((node) => {
    const style = getComputedStyle(node);
    return { standard: style.maskImage, webkit: style.webkitMaskImage };
  });
  expect(`${mask.standard} ${mask.webkit}`).toContain("linear-gradient");

  // Вопрос без сессии на списке: «колокольчик» ведёт к карточке — smooth scroll + вспышка.
  await page.addInitScript(() => {
    const proto = Element.prototype;
    const original = proto.scrollIntoView;
    (window as unknown as { __scrolls: unknown[] }).__scrolls = [];
    proto.scrollIntoView = function (options?: boolean | ScrollIntoViewOptions) {
      (
        window as unknown as { __scrolls: { behavior?: string; question: boolean }[] }
      ).__scrolls.push({
        behavior: typeof options === "object" ? options?.behavior : undefined,
        question: this.hasAttribute?.("data-dp-question") === true,
      });
      return original?.call(this, options);
    };
  });
  await scenario(request, { question: "fallback", questionSession: "" });
  await page.goto("/");
  const card = page.locator("[data-dp-question]");
  await expect(card).toBeVisible({ timeout: 8_000 });
  await page.locator(".dp-waiting-button").click();
  await expect(page.locator(".dp-waiting-row")).toBeVisible();
  await page.locator(".dp-waiting-row").click();
  await expect(card).toHaveClass(/dp-flash/u);
  const flash = await card.evaluate((node) => {
    const style = getComputedStyle(node, "::after");
    return { name: style.animationName, duration: style.animationDuration };
  });
  expect(flash.name).toBe("dp-flash");
  expect(flash.duration).toBe("0.6s");
  await expect
    .poll(async () =>
      page.evaluate(() =>
        (
          window as unknown as { __scrolls: { behavior?: string; question: boolean }[] }
        ).__scrolls.some((item) => item.question && item.behavior === "smooth"),
      ),
    )
    .toBe(true);

  const context = await browser.newContext({
    viewport: { width: 360, height: 800 },
    reducedMotion: "reduce",
  });
  const reducedPage = await context.newPage();
  await reducedPage.route("**/*", (route) => route.continue());
  await reducedPage.goto("/?session=session-feed276");
  await expect(reducedPage.locator(".dp-feed")).toBeVisible();
  expect(
    await reducedPage.locator(".dp-feed").evaluate((node) => getComputedStyle(node).maskImage),
  ).toBe("none");
  await context.close();
});

// R1 (ремонт после ворон): pressed/ripple не имеет права менять `position` у fixed-органов.
// До фикса `.dp-ripple { position: relative }` перебивал `.dp-toup/.dp-tolast { position: fixed }`
// на pointerdown: кнопка уезжала из кадра, click не доходил — tolast:345 и w2-pair:221 красные.
test("W7/R1: press-layer не меняет position fixed у пары — клик .dp-toup/.dp-tolast доходит", async ({
  page,
}) => {
  await scenario(page.request, { queue: "empty", question: "none" });
  await page.goto("/?session=session-long-scroll");
  await expect(page.locator(".dp-feed li").last()).toBeVisible();
  await expect
    .poll(() =>
      page.evaluate(() =>
        Math.round(document.documentElement.scrollHeight - window.scrollY - window.innerHeight),
      ),
    )
    .toBeLessThanOrEqual(2);
  await page.waitForTimeout(250);

  // «Вверх»: нажимаем и держим — орган обязан остаться fixed, а клик — довести до начала.
  await page.evaluate(() => window.scrollTo(0, window.innerHeight * 2 + 100));
  const up = page.locator(".dp-toup");
  await expect(up).toBeVisible();
  expect(await up.evaluate((node) => getComputedStyle(node).position)).toBe("fixed");
  const upBox = (await up.boundingBox())!;
  await page.mouse.move(upBox.x + upBox.width / 2, upBox.y + upBox.height / 2);
  await page.mouse.down();
  await expect(up).toHaveClass(/dp-ripple/u);
  expect(
    await up.evaluate((node) => getComputedStyle(node).position),
    "на pointerdown fixed не сменяется на relative",
  ).toBe("fixed");
  await page.mouse.up();
  await expect.poll(() => page.evaluate(() => Math.round(window.scrollY))).toBe(0);
  await expect(page.locator(".dp-toup")).toHaveCount(0);

  // «Вниз»: тот же fixed-орган и тот же отклик — клик возвращает живой конец.
  await page.evaluate(() => window.scrollTo(0, 600));
  const last = page.locator(".dp-tolast");
  await expect(last).toBeVisible();
  expect(await last.evaluate((node) => getComputedStyle(node).position)).toBe("fixed");
  const lastBox = (await last.boundingBox())!;
  await page.mouse.move(lastBox.x + lastBox.width / 2, lastBox.y + lastBox.height / 2);
  await page.mouse.down();
  await expect(last).toHaveClass(/dp-ripple/u);
  expect(await last.evaluate((node) => getComputedStyle(node).position)).toBe("fixed");
  await page.mouse.up();
  await expect(page.locator(".dp-tolast")).toHaveCount(0);
  await expect
    .poll(() =>
      page.evaluate(() =>
        Math.round(document.documentElement.scrollHeight - window.scrollY - window.innerHeight),
      ),
    )
    .toBeLessThanOrEqual(2);
});
