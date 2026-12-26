import { expect, test, type APIRequestContext } from "@playwright/test";

/**
 * ПОЛНЫЙ сценарий стенда (t60): стенд держит его ГЛОБАЛЬНО, и поля, оставленные соседними спеками
 * (D16 — `question`/`queue`, t45 — `steady` и т.п.), меняли геометрию стека/карточки вопроса.
 * «Свой ответ» падал только в полном батче — теперь проверка не зависит от порядка спеков.
 */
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
  w5Running: true,
  liveRunning: true,
  listLive: "ok",
  photoFeed: "none",
  attachment: "ok",
  steer: "ok",
  edit: "ok",
  spaces: "on",
  rename: "ok",
  wrename: "ok",
  steady: false,
} as const;

async function scenario(
  request: APIRequestContext,
  extra: Record<string, unknown> = {},
): Promise<void> {
  const response = await request.post("/__mock/scenario", { data: { ...BASE, ...extra } });
  expect(response.ok(), "сценарий стенда применён").toBe(true);
  await request.post("/__mock/s3-reset", { data: {} });
}

test.describe("t60 планшет и клавиатура", () => {
  for (const w of [820, 1280] as const) {
    test(`две колонки 340+480 — ${w}`, async ({ page, request }) => {
      await scenario(request);
      await page.setViewportSize({ width: w, height: 900 });
      await page.goto("/");
      await page.locator(".dp-row.chat").first().click();
      await expect(page.locator(".dp-page-session h1")).toBeVisible();
      const m = await page.evaluate(() => {
        const r = (s: string) => {
          const b = (document.querySelector(s) as HTMLElement).getBoundingClientRect();
          return { x: Math.round(b.x), w: Math.round(b.width) };
        };
        return {
          list: r(".dp-wide-list"),
          session: r(".dp-page-session"),
          stack: r(".dp-bottom-session"),
          sw: document.documentElement.scrollWidth,
        };
      });
      expect(m.list.w).toBe(340);
      expect(m.session.w).toBe(480);
      expect(m.list.x + m.session.x).toBeGreaterThan(0);
      expect(m.stack.w).toBe(480);
      expect(m.sw).toBe(w);
    });
  }

  for (const [w, h] of [
    [320, 603],
    [390, 844],
    [673, 841],
    [820, 900],
  ] as const) {
    test(`«Свой ответ» виден над стеком — ${w}`, async ({ page, request }) => {
      // Вопрос — единственное, что этой проверке нужно; остальное — полный baseline без чужих мутаций.
      await scenario(request, { question: "single", questionSession: "session-live" });
      await page.setViewportSize({ width: w, height: h });
      await page.goto("/?session=session-live");
      await page.locator("li.dp-qi-row").waitFor();
      await page.locator(".dp-qi__text").first().click();
      const field = page.locator(".dp-qi__body textarea").first();
      await field.scrollIntoViewIfNeeded();
      await field.focus();
      await page.waitForTimeout(250);
      const m = await page.evaluate(() => {
        const f = document.querySelector(".dp-qi__body textarea") as HTMLElement;
        const s = document.querySelector(".dp-bottom-session") as HTMLElement;
        return {
          fieldBottom: Math.round(f.getBoundingClientRect().bottom),
          stackTop: Math.round(s.getBoundingClientRect().top),
        };
      });
      expect(m.fieldBottom).toBeLessThanOrEqual(m.stackTop);
    });
  }
});
