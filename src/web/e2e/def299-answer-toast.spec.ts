import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// DEF-299 (S1/B2, B 14.12 ~21:38): «вопрос уже отвечен на компьютере» — КРАТКИЙ тост ~5 с,
// а НЕ вечная карточка в ленте. Тост живёт в нижнем стеке потоком (не поверх): композер и шапку
// не перекрывает; доступен (role=status + aria-live=polite); сам гаснет и повторным опросом того же
// `taken` (каждые 2 с) не возвращается. DEF-275 (тост стопа) и очередь B не ломаются.
//
// Named-норма для мутации W50 («вернуть вечную карточку»).

const BASE = {
  authed: true,
  lang: "ru",
  list: "ok",
  pair: "ok",
  question: "single",
  questionSession: "session-live",
  answer: "ok",
  cancel: "ok",
  task: "ok",
  newtask: "ok",
  stop: "stopped",
  queue: "ok",
  remove: "ok",
  steady: false,
  liveRunning: true,
} as const;

const TAKEN_TEXT = "Вопрос уже отвечен на компьютере — ничего делать не нужно.";

async function scenario(
  request: APIRequestContext,
  extra: Record<string, unknown> = {},
): Promise<void> {
  const response = await request.post("/__mock/scenario", { data: { ...BASE, ...extra } });
  expect(response.ok(), "сценарий стенда применён").toBe(true);
  await request.post("/__mock/s3-reset", { data: {} });
}

/** Открыть сессию с вопросом и раскрыть свёрнутую карточку (как человек: тап по тексту вопроса). */
async function openQuestion(page: Page, request: APIRequestContext, width: number, height: number) {
  await page.setViewportSize({ width, height });
  await scenario(request);
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-qi__summary"), "вопрос пришёл опросом").toBeVisible({
    timeout: 8_000,
  });
  await page.locator(".dp-qi__text").click();
  await expect(page.locator(".dp-question")).toBeVisible();
}

type Rect = { left: number; right: number; top: number; bottom: number; width: number };
type Shape = {
  toast: Rect | null;
  composer: Rect | null;
  header: Rect | null;
  stack: Rect | null;
  overlapComposer: boolean;
  overlapHeader: boolean;
  cardCount: number;
  feedCardCount: number;
};

async function shape(page: Page): Promise<Shape> {
  return page.evaluate(() => {
    const rect = (selector: string): Rect | null => {
      const node = document.querySelector(selector) as HTMLElement | null;
      if (node === null) return null;
      const r = node.getBoundingClientRect();
      return {
        left: r.left,
        right: r.right,
        top: r.top,
        bottom: r.bottom,
        width: r.width,
      };
    };
    const overlap = (a: Rect | null, b: Rect | null): boolean =>
      a !== null &&
      b !== null &&
      a.left < b.right &&
      b.left < a.right &&
      a.top < b.bottom &&
      b.top < a.bottom;
    const toast = rect(".dp-toast-answer");
    return {
      toast,
      composer: rect(".dp-composer-chat"),
      header: rect(".dp-head-session"),
      stack: rect(".dp-bottom-session"),
      overlapComposer: overlap(toast, rect(".dp-composer-chat")),
      overlapHeader: overlap(toast, rect(".dp-head-session")),
      cardCount: document.querySelectorAll(".dp-question-done").length,
      feedCardCount: document.querySelectorAll(".dp-feed .dp-question-done").length,
    };
  });
}

test.afterEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { question: "none", steady: false, liveRunning: true },
  });
  await request.post("/__mock/s3-reset", { data: {} });
});

test("DEF-299: «уже отвечен на компьютере» — тост ~5 с, не карточка в ленте; композер/шапка не перекрыты; role=status", async ({
  page,
  request,
}) => {
  await openQuestion(page, request, 360, 800);

  const started = Date.now();
  await request.post("/__mock/scenario", { data: { question: "taken" } });
  const toast = page.locator(".dp-toast-answer");
  await expect(toast, "тост исхода появился").toBeVisible({ timeout: 10_000 });

  // Слово владельца D1 §7: спокойное и точное; второй строки (PhonePageTakenNext) нет.
  await expect(toast).toContainText(TAKEN_TEXT);
  await expect(page.getByText(/Что дальше — ничего: вопрос закрыт/)).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Ответить" })).toHaveCount(0);

  // Доступность: роль статуса и вежливое живое объявление (читалка не прерывает ввод).
  await expect(toast).toHaveAttribute("role", "status");
  await expect(toast).toHaveAttribute("aria-live", "polite");

  // Вечной карточки в ленте НЕТ (ни в ленте, ни где-либо ещё).
  await expect(
    page.locator(".dp-feed .dp-question-done"),
    "вечной карточки в ленте нет",
  ).toHaveCount(0);
  await expect(page.locator(".dp-question-done"), "карточки исхода в DOM нет").toHaveCount(0);

  // Геометрия: тост в потоке нижнего стека, НЕ поверх композера и не поверх шапки.
  const g = await shape(page);
  expect(g.toast, "тост в DOM").not.toBeNull();
  expect(g.overlapComposer, "тост не перекрывает композер").toBe(false);
  expect(g.overlapHeader, "тост не перекрывает шапку").toBe(false);
  expect(g.toast!.bottom, "тост выше композера (зазор ≥ 8)").toBeLessThanOrEqual(
    g.composer!.top - 8,
  );
  expect(g.toast!.top, "тост ниже шапки").toBeGreaterThan(g.header!.bottom);
  expect(
    Math.abs(g.toast!.width - g.composer!.width),
    "тост той же ширины, что карточка-композер (стек−32)",
  ).toBeLessThanOrEqual(2);

  // Очередь B и композер на месте: тост их не сломал.
  await expect(page.locator(".dp-queue-row"), "чип очереди B на месте").toBeVisible();
  await expect(page.locator(".dp-composer-chat"), "композер на месте").toBeVisible();

  // Не мгновенный: через секунду ещё на месте.
  await page.waitForTimeout(1_000);
  await expect(toast, "тост не исчезает мгновенно").toBeVisible();

  // Гаснет САМ ~5 с (не вечная карточка).
  await expect(toast, "тост гаснет сам").toHaveCount(0, { timeout: 8_000 });
  const gone = Date.now();
  const life = gone - started;
  expect(life, `тост жил ~5 с (${life} мс от смены состояния)`).toBeGreaterThanOrEqual(4_500);
  expect(life, `тост не вечный (${life} мс)`).toBeLessThanOrEqual(9_500);

  // Повторный опрос того же `taken` (каждые 2 с) тост НЕ возвращает; карточки тоже нет.
  await page.waitForTimeout(2_600);
  await expect(page.locator(".dp-toast-answer"), "повторный опрос не вернул тост").toHaveCount(0);
  expect((await shape(page)).cardCount, "карточки исхода нет и после").toBe(0);
  expect((await shape(page)).feedCardCount, "в ленте пусто").toBe(0);
  await expect(page.getByText(TAKEN_TEXT), "слов исхода на экране больше нет").toHaveCount(0);
});

test("DEF-299: на широком экране 904 тост тоже не перекрывает композер/шапку и не становится карточкой", async ({
  page,
  request,
}) => {
  await openQuestion(page, request, 904, 900);
  await request.post("/__mock/scenario", { data: { question: "taken" } });

  const toast = page.locator(".dp-toast-answer");
  await expect(toast).toBeVisible({ timeout: 10_000 });
  await expect(toast).toContainText(TAKEN_TEXT);
  await expect(toast).toHaveAttribute("role", "status");

  const g = await shape(page);
  expect(g.overlapComposer, "904: тост не перекрывает композер").toBe(false);
  expect(g.overlapHeader, "904: тост не перекрывает шапку").toBe(false);
  expect(g.toast!.bottom, "904: тост выше композера").toBeLessThanOrEqual(g.composer!.top - 8);
  expect(
    Math.abs(g.toast!.width - g.composer!.width),
    "904: ширина как у композера",
  ).toBeLessThanOrEqual(2);
  expect(g.cardCount, "904: карточки исхода в ленте нет").toBe(0);
  await expect(page.locator(".dp-composer-chat")).toBeVisible();
});
