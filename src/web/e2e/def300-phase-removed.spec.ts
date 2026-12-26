import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// DEF-300 (вердикт владельца «убери его»): фаза «Готовит следующий шаг» УБРАНА из мета-шапки сессии.
// Остаются статус и «Ходов: N». Инварианты DEF-291 целы: статус и ходы не теряются/не обрезаются;
// перенос (white-space normal + flex-wrap) и точки-разделители сегментов корректны БЕЗ фазы.
// Named-норма для мутации W51 («вернуть фазу»).
//
// Сценарий `list: "meta"` + `steady:true` + `liveRunning:true`: ход идёт (`Работает`), черновика
// ответа нет — ровно то состояние, в котором раньше рисовалась фаза.

const BASE = {
  authed: true,
  lang: "ru",
  list: "meta",
  pair: "ok",
  liveRunning: true,
  steady: true,
  question: "none",
  queue: "ok",
  remove: "ok",
  task: "ok",
  stop: "stopped",
} as const;

const PHASE_TEXT = "Готовит следующий шаг";
const STATE_TEXT = "Работает";
const TURNS_TEXT = "Ходов: 12";

async function scenario(
  request: APIRequestContext,
  extra: Record<string, unknown> = {},
): Promise<void> {
  const response = await request.post("/__mock/scenario", { data: { ...BASE, ...extra } });
  expect(response.ok(), "сценарий стенда применён").toBe(true);
  await request.post("/__mock/s3-reset", { data: {} });
}

async function openMeta(page: Page, request: APIRequestContext, width: number, height: number) {
  await page.setViewportSize({ width, height });
  await scenario(request);
  await page.goto("/?session=session-meta");
  await expect(page.locator(".dp-page-session header .dp-meta")).toBeVisible();
  await page.waitForTimeout(300);
}

type MetaShape = {
  text: string;
  bodyText: string;
  stateText: string;
  turnsText: string;
  phaseCount: number;
  classes: string[];
  childCount: number;
  clipped: boolean;
  stateClipped: boolean;
  turnsClipped: boolean;
  scrollW: number;
  clientW: number;
  right: number;
  height: number;
  lineH: number;
  flexWrap: string;
  whiteSpace: string;
  textOverflow: string;
  overflow: string;
  stateWhiteSpace: string;
  turnsWhiteSpace: string;
  stateFlex: string;
  turnsFlex: string;
  turnsBefore: string;
  stateBefore: string;
  turnsBeforeMargin: string;
  lineTops: number;
};

async function shape(page: Page): Promise<MetaShape> {
  return page.evaluate(() => {
    const meta = document.querySelector(".dp-page-session header .dp-meta") as HTMLElement;
    const spans = Array.from(meta.children) as HTMLElement[];
    const rect = meta.getBoundingClientRect();
    const cs = getComputedStyle(meta);
    const state = meta.querySelector(".dp-meta-state") as HTMLElement | null;
    const turns = meta.querySelector(".dp-meta-turns") as HTMLElement | null;
    const stateStyle = state === null ? null : getComputedStyle(state);
    const turnsStyle = turns === null ? null : getComputedStyle(turns);
    return {
      text: (meta.textContent ?? "").replace(/\s+/gu, " ").trim(),
      bodyText: document.body.innerText,
      stateText: (state?.textContent ?? "").trim(),
      turnsText: (turns?.textContent ?? "").trim(),
      phaseCount: meta.querySelectorAll(".dp-meta-phase").length,
      classes: spans.map((span) => span.className),
      childCount: spans.length,
      clipped: spans.some((span) => span.scrollWidth > span.clientWidth + 1),
      stateClipped: state !== null && state.scrollWidth > state.clientWidth + 1,
      turnsClipped: turns !== null && turns.scrollWidth > turns.clientWidth + 1,
      scrollW: meta.scrollWidth,
      clientW: meta.clientWidth,
      right: rect.right,
      height: rect.height,
      lineH: Number.parseFloat(cs.lineHeight),
      flexWrap: cs.flexWrap,
      whiteSpace: cs.whiteSpace,
      textOverflow: cs.textOverflow,
      overflow: cs.overflow,
      stateWhiteSpace: stateStyle?.whiteSpace ?? "",
      turnsWhiteSpace: turnsStyle?.whiteSpace ?? "",
      stateFlex: stateStyle?.flexGrow ?? "",
      turnsFlex: turnsStyle?.flexGrow ?? "",
      turnsBefore: turns === null ? "" : getComputedStyle(turns, "::before").content,
      stateBefore: state === null ? "" : getComputedStyle(state, "::before").content,
      turnsBeforeMargin: turns === null ? "" : getComputedStyle(turns, "::before").marginLeft,
      lineTops: new Set(spans.map((span) => Math.round(span.getBoundingClientRect().top))).size,
    };
  });
}

test.afterEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "none",
      queue: "empty",
      steady: false,
      liveRunning: true,
    },
  });
  await request.post("/__mock/s3-reset", { data: {} });
});

test("DEF-300: фазы «Готовит следующий шаг» нет в мета-шапке ни на одной ширине (320/360/390/768); статус и «Ходов: N» на месте и не обрезаны", async ({
  page,
  request,
}) => {
  for (const [width, height] of [
    [320, 800],
    [360, 800],
    [390, 800],
    [768, 1024],
  ] as Array<[number, number]>) {
    await openMeta(page, request, width, height);
    const m = await shape(page);

    // ФАЗЫ НЕТ: ни элемента, ни слов, ни имени ключа.
    expect(m.phaseCount, `${width}: сегмента .dp-meta-phase нет`).toBe(0);
    expect(m.text, `${width}: в мета-шапке слов фазы нет`).not.toContain(PHASE_TEXT);
    expect(m.bodyText, `${width}: слов фазы нет на экране`).not.toContain(PHASE_TEXT);
    expect(m.bodyText, `${width}: имя ключа фазы не показано`).not.toContain(
      "PhoneWebStatePreparing",
    );

    // ОСТАЮТСЯ РОВНО ДВА СЕГМЕНТА: статус и число ходов — оба на месте и не обрезаны.
    expect(m.classes, `${width}: сегменты — статус и ходы`).toEqual([
      "dp-meta-state",
      "dp-meta-turns",
    ]);
    expect(m.childCount, `${width}: детей двое`).toBe(2);
    expect(m.stateText, `${width}: статус на месте`).toBe(STATE_TEXT);
    expect(m.turnsText, `${width}: число ходов на месте`).toBe(TURNS_TEXT);
    expect(m.text, `${width}: текст меты`).toContain(STATE_TEXT);
    expect(m.text, `${width}: текст меты`).toContain(TURNS_TEXT);
    expect(m.scrollW, `${width}: мета не вылезает за себя (нет обрезки)`).toBeLessThanOrEqual(
      m.clientW + 1,
    );
    expect(m.clipped, `${width}: ни один сегмент не обрезан`).toBe(false);
    expect(m.stateClipped, `${width}: статус не обрезан`).toBe(false);
    expect(m.turnsClipped, `${width}: «Ходов: N» не обрезано`).toBe(false);
    expect(m.right, `${width}: мета внутри экрана`).toBeLessThanOrEqual(width - 8 + 1);

    // DEF-291 НЕ ОСЛАБЛЕН: перенос остался, ellipsis/nowrap-обрезки нет; статус и ходы — nowrap.
    expect(m.flexWrap, `${width}: flex-wrap: wrap`).toBe("wrap");
    expect(m.whiteSpace, `${width}: white-space: normal (перенос, не обрезка)`).toBe("normal");
    expect(m.textOverflow, `${width}: text-overflow: clip (без ellipsis)`).toBe("clip");
    expect(m.overflow, `${width}: overflow: visible`).toBe("visible");
    expect(m.stateWhiteSpace, `${width}: статус nowrap`).toBe("nowrap");
    expect(m.turnsWhiteSpace, `${width}: ходы nowrap`).toBe("nowrap");
    expect(m.stateFlex, `${width}: статус не сжимается`).toBe("0");
    expect(m.turnsFlex, `${width}: ходы не сжимаются`).toBe("0");

    // ТОЧКИ-РАЗДЕЛИТЕЛИ БЕЗ ФАЗЫ: одна точка — у «Ходов» (перед ним), у статуса точки нет.
    expect(m.stateBefore, `${width}: у статуса нет точки-разделителя`).toBe("none");
    expect(m.turnsBefore, `${width}: точка-разделитель у ходов`).toBe('"·"');
    expect(m.turnsBeforeMargin, `${width}: отбивка точки как была (6px)`).toBe("6px");

    // На 768 всё влезает в одну строку (как и требовал DEF-291).
    if (width === 768) {
      expect(m.height, "768: одна строка").toBeLessThanOrEqual(m.lineH + 2);
      expect(m.lineTops, "768: оба сегмента на одной строке").toBe(1);
    }
  }
});

test("DEF-300/DEF-291: перенос не ослаблен — при нехватке ширины сегменты переносятся, статус и ходы не теряются", async ({
  page,
  request,
}) => {
  await openMeta(page, request, 360, 800);
  const meta = page.locator(".dp-page-session header .dp-meta");

  // Фазы нет — при обычной ширине строка помещается. Сужаем саму мету (как узкий экран или
  // длинная локаль): сегменты должны перенестись, а не обрезаться/исчезнуть.
  const wrapped = await meta.evaluate((node) => {
    const el = node as HTMLElement;
    el.style.width = "110px";
    el.style.maxWidth = "110px";
    const spans = Array.from(el.children) as HTMLElement[];
    const rect = el.getBoundingClientRect();
    const result = {
      height: rect.height,
      lineH: Number.parseFloat(getComputedStyle(el).lineHeight),
      clipped: spans.some((span) => span.scrollWidth > span.clientWidth + 1),
      scrollW: el.scrollWidth,
      clientW: el.clientWidth,
      lineTops: new Set(spans.map((span) => Math.round(span.getBoundingClientRect().top))).size,
      spans: spans.map((span) => ({
        cls: span.className,
        text: (span.textContent ?? "").trim(),
      })),
      phase: el.querySelectorAll(".dp-meta-phase").length,
    };
    el.style.removeProperty("width");
    el.style.removeProperty("max-width");
    return result;
  });

  expect(wrapped.phase, "сужали мету без фазы").toBe(0);
  expect(wrapped.spans, "оба сегмента на месте").toEqual([
    { cls: "dp-meta-state", text: STATE_TEXT },
    { cls: "dp-meta-turns", text: TURNS_TEXT },
  ]);
  expect(wrapped.height, "при нехватке ширины мета занимает две строки").toBeGreaterThan(
    wrapped.lineH + 2,
  );
  expect(wrapped.lineTops, "сегменты на разных строках (перенос сработал)").toBe(2);
  expect(wrapped.clipped, "при переносе ни один сегмент не обрезан").toBe(false);
  expect(wrapped.scrollW, "мета не вылезает за свою ширину").toBeLessThanOrEqual(
    wrapped.clientW + 1,
  );
});
