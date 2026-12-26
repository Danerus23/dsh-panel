import { expect, test, type Page } from "@playwright/test";

// ВОЛНА 8, 5.5: splash из оболочки — подпись загрузки, пока грузится скрипт. После первого
// рендера main.tsx ставит класс `dp-splash--out` (fade 200 мс, только opacity) и снимает узел;
// при prefers-reduced-motion — сразу, без перехода. Если скрипт не загрузился, splash остаётся
// со словами загрузки и путём (fallback.spec). Внешних ресурсов splash не тянет.
// Мутация: убрать dismissSplash / не снимать узел — тест обязан упасть.

type SplashState = { seen: boolean; out: boolean; removed: boolean };

async function probe(page: Page): Promise<void> {
  await page.addInitScript(() => {
    const state: SplashState = { seen: false, out: false, removed: false };
    let el: HTMLElement | null = null;
    const attach = (): void => {
      if (el !== null) return;
      el = document.getElementById("splash");
      if (el === null) return;
      state.seen = true;
      new MutationObserver(() => {
        if (el !== null && el.classList.contains("dp-splash--out")) state.out = true;
        if (el !== null && !el.isConnected) state.removed = true;
      }).observe(el, { attributes: true, attributeFilter: ["class"] });
    };
    new MutationObserver(() => {
      attach();
      if (el !== null && !el.isConnected) state.removed = true;
    }).observe(document, { childList: true, subtree: true });
    (window as unknown as { wave8SplashState: SplashState }).wave8SplashState = state;
    attach();
  });
}

async function state(page: Page): Promise<SplashState> {
  return page.evaluate(
    () => (window as unknown as { wave8SplashState: SplashState }).wave8SplashState,
  );
}

test("5.5: splash видна до скрипта, после рендера гаснет (класс fade) и снимается", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok", question: "none", steady: false },
  });
  await probe(page);
  // Скрипт приходит с задержкой — успеваем увидеть splash до рендера.
  await page.route("**/assets/*.js", async (route) => {
    await new Promise((done) => setTimeout(done, 700));
    await route.continue();
  });
  await page.goto("/?session=session-feed276", { waitUntil: "commit" });

  const splash = page.locator(".dp-splash");
  await expect(splash, "splash видна, пока скрипт не загрузился").toBeVisible({
    timeout: 3_000,
  });
  await expect(page.locator(".dp-splash-loading")).toHaveText("Загружаю пульт…");

  await expect(splash, "после рендера splash снят").toHaveCount(0, { timeout: 8_000 });
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();

  const seen = await state(page);
  expect(seen.seen, "splash была в документе").toBe(true);
  expect(seen.out, "уход — классом затухания (200 мс)").toBe(true);
  expect(seen.removed, "узел снят, а не спрятан навсегда").toBe(true);
});

test("5.5: prefers-reduced-motion — splash снимается сразу, без класса затухания", async ({
  browser,
  request,
}) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok", question: "none", steady: false },
  });
  const context = await browser.newContext({
    viewport: { width: 360, height: 800 },
    reducedMotion: "reduce",
  });
  const page = await context.newPage();
  await probe(page);
  await page.route("**/assets/*.js", async (route) => {
    await new Promise((done) => setTimeout(done, 400));
    await route.continue();
  });
  await page.goto("/?session=session-feed276", { waitUntil: "commit" });
  await expect(page.locator(".dp-splash")).toBeVisible({ timeout: 3_000 });
  await expect(page.locator(".dp-splash")).toHaveCount(0, { timeout: 8_000 });

  const seen = await state(page);
  expect(seen.seen).toBe(true);
  expect(seen.out, "без перехода reduce не ставит класс затухания").toBe(false);
  expect(seen.removed).toBe(true);
  await context.close();
});

test("5.5: скрипт не загрузился — splash остаётся со словами загрузки и путём", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: { authed: true, lang: "ru", list: "ok" } });
  await page.route("**/assets/*.js", (route) => route.fulfill({ status: 404, body: "" }));
  await page.goto("/");
  await expect(page.locator(".dp-splash")).toBeVisible();
  await expect(page.getByText("Загружаю пульт…")).toBeVisible();
  await expect(page.getByText(/Если это сообщение не исчезло/u)).toBeVisible();
});
