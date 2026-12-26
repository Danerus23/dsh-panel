import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// DEF-319 (живая находка владельца 15.12 ~16:16, 320 CSS, тёмная тема): восстановленный черновик
// (localStorage, фича волны 7) выглядел сломанным:
//   1) «Черновик восстановлен» в карточке черновика сжат в столбик ~2 буквы, «Убрать черновик» справа;
//   2) текст черновика в textarea обрезан СВЕРХУ — поле показывало хвост.
// Причина фактом (замер стенда, session-idle + черновик 1142 знака, подставной localStorage):
//   1) карточка `.dp-composer-draft` авто-размещалась в КОЛОНКЕ ПОЛЯ grid-композера (minmax(0,1fr) auto):
//      на 320 ширина карточки 168, кнопка «Убрать черновик» 134 + зазор 8 → подписи оставалось 26 px,
//      она рвалась по 2 буквы (span 26×187, 9 строк); на 720/904 карточка 568/752 — одна строка 21 px;
//   2) React/браузер при присвоении value ставит каретку в КОНЕЦ (selectionEnd 1142). Фокус поля (тап,
//      возврат вкладки) прокручивает textarea к каретке: scrollTop 2410 из 2410 (320; scrollHeight 2542,
//      clientHeight 132) — видно только хвост, верх срезан. Без фокуса scrollTop 0.
// Фикс: (1) карточка — своя строка во всю ширину карточки композера (`grid-column: 1/-1`, ряды сдвигаются
// только при наличии карточки через :has); подпись получает 120/160/190 px на 320/360/390 и переносится
// ПО СЛОВАМ; на 720/904 — одна строка; «Убрать черновик» остаётся 134×44 и работает; (2) после
// восстановления каретка и скролл — В НАЧАЛЕ текста (выбор назван): верх не срезан, фокус не уводит к
// хвосту; длинный текст (выше 132) скроллится ВНУТРИ поля. DEF-293 (композер = стек−32) и DEF-310
// (две кнопки) не тронуты. DEF-314 (ветка w7fix-jump) не меняется: карточки черновика в его сценах нет.

const LONG = Array.from(
  { length: 12 },
  (_, index) =>
    `Строка черновика ${index + 1}: длинный восстановленный текст задачи, который не должен обрезаться сверху.`,
).join("\n");
const LONG_TEXT = LONG;
const KEY = "dsh.phone.draft.session-idle";

const NARROW = [
  [320, 720],
  [360, 800],
  [390, 844],
] as const;
const WIDE = [
  [720, 900],
  [904, 900],
] as const;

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
  queue: "empty",
  remove: "ok",
  steady: false,
  liveRunning: true,
} as const;

async function scenario(request: APIRequestContext): Promise<void> {
  const response = await request.post("/__mock/scenario", { data: BASE });
  expect(response.ok(), "сценарий стенда применён").toBe(true);
}

/** Положить черновик в localStorage ДО скриптов страницы (как после перезапуска/сворачивания). */
async function seedDraft(page: Page, text: string): Promise<void> {
  await page.addInitScript(
    ({ key, value }) => {
      window.localStorage.setItem(key, value);
    },
    {
      key: KEY,
      value: JSON.stringify({
        v: 1,
        text,
        requestId: "req-draft-1",
        savedAt: Date.now(),
      }),
    },
  );
}

type Shape = {
  composer: { x: number; w: number; top: number; bottom: number };
  draft: { x: number; w: number; h: number; top: number; bottom: number } | null;
  span: { w: number; h: number; lineHeight: number } | null;
  label: string;
  lines: string[];
  button: { w: number; h: number } | null;
  buttonText: string;
  meta: { top: number; bottom: number } | null;
  field: {
    x: number;
    w: number;
    h: number;
    scrollTop: number;
    scrollHeight: number;
    clientHeight: number;
    maxScroll: number;
    valueLen: number;
    valueStart: string;
    selectionStart: number;
    active: boolean;
  };
  counterVisible: boolean;
  stored: string | null;
};

async function shape(page: Page): Promise<Shape> {
  return page.evaluate((key) => {
    const composer = document.querySelector(".dp-composer-chat") as HTMLElement;
    const draft = document.querySelector(".dp-composer-draft") as HTMLElement | null;
    const span = (draft?.querySelector("span") ?? null) as HTMLElement | null;
    const button = (draft?.querySelector("button") ?? null) as HTMLButtonElement | null;
    const meta = document.querySelector(".dp-composer-meta") as HTMLElement | null;
    const counter = document.querySelector(".dp-composer-counter") as HTMLElement | null;
    const field = document.querySelector(
      ".dp-composer-chat .dp-composer-input",
    ) as HTMLTextAreaElement;
    const rect = (node: Element | null) => {
      if (node === null) return null;
      const r = node.getBoundingClientRect();
      return {
        x: Math.round(r.x),
        y: Math.round(r.y),
        w: Math.round(r.width),
        h: Math.round(r.height),
        top: Math.round(r.top),
        bottom: Math.round(r.bottom),
      };
    };
    const composerRect = composer.getBoundingClientRect();
    const draftRect = rect(draft);
    const spanRect = rect(span);
    const buttonRect = rect(button);
    const metaRect = meta !== null && getComputedStyle(meta).display !== "none" ? rect(meta) : null;

    // Строки подписи: по прямоугольнику КАЖДОГО символа (Range), а не по высоте — так видно,
    // что слово не разорвано на «Че/рн/ов…».
    const lines: string[] = [];
    if (span !== null && span.firstChild !== null) {
      const node = span.firstChild;
      const text = node.textContent ?? "";
      const range = document.createRange();
      let lastTop: number | null = null;
      for (let index = 0; index < text.length; index += 1) {
        range.setStart(node, index);
        range.setEnd(node, index + 1);
        const top = Math.round(range.getBoundingClientRect().top);
        if (top !== lastTop) {
          lines.push(text[index] ?? "");
          lastTop = top;
        } else {
          lines[lines.length - 1] += text[index] ?? "";
        }
      }
    }

    return {
      composer: {
        x: Math.round(composerRect.x),
        w: Math.round(composerRect.width),
        top: Math.round(composerRect.top),
        bottom: Math.round(composerRect.bottom),
      },
      draft: draftRect,
      span:
        span === null || spanRect === null
          ? null
          : {
              w: spanRect.w,
              h: spanRect.h,
              lineHeight: Number.parseFloat(getComputedStyle(span).lineHeight),
            },
      label: span?.textContent ?? "",
      lines,
      button: buttonRect === null ? null : { w: buttonRect.w, h: buttonRect.h },
      buttonText: button?.textContent ?? "",
      meta: metaRect,
      field: {
        x: Math.round(field.getBoundingClientRect().x),
        w: Math.round(field.getBoundingClientRect().width),
        h: Math.round(field.getBoundingClientRect().height),
        scrollTop: field.scrollTop,
        scrollHeight: field.scrollHeight,
        clientHeight: field.clientHeight,
        maxScroll: field.scrollHeight - field.clientHeight,
        valueLen: field.value.length,
        valueStart: field.value.slice(0, 24),
        selectionStart: field.selectionStart,
        active: document.activeElement === field,
      },
      counterVisible: counter !== null && getComputedStyle(counter).display !== "none",
      stored: window.localStorage.getItem(key),
    };
  }, KEY);
}

async function openSeeded(page: Page, text: string): Promise<void> {
  await seedDraft(page, text);
  await page.goto("/?session=session-idle");
  await page.locator(".dp-composer-chat").waitFor();
  await page.locator(".dp-composer-draft").waitFor();
  await page.waitForTimeout(250);
}

test("DEF-319: черновик на 320/360/390 — подпись НЕ рвётся по 2 буквы, текст поля не срезан сверху, «Убрать черновик» работает", async ({
  page,
  request,
}) => {
  await scenario(request);

  for (const [width, height] of NARROW) {
    await page.setViewportSize({ width, height });
    await openSeeded(page, LONG_TEXT);

    const s = await shape(page);
    expect(s.composer.w, `DEF-293: композер = стек−32 на ${width}`).toBe(width - 32);
    expect(s.draft, `карточка черновика есть на ${width}`).not.toBeNull();
    if (s.draft === null || s.span === null || s.button === null) {
      throw new Error(`нет карточки/подписи/кнопки на ${width}`);
    }
    expect(s.draft.x, `карточка внутри карточки композера (${width})`).toBeGreaterThanOrEqual(
      s.composer.x,
    );
    expect(s.draft.x + s.draft.w, `карточка не выходит за композер (${width})`).toBeLessThanOrEqual(
      s.composer.x + s.composer.w,
    );
    expect(s.label, "подпись восстановления").toBe("Черновик восстановлен");
    // ПРИЧИНА (1): до фикса на 320 span был 26 px и 9 строк по 2 буквы (187 px высоты).
    expect(s.span.w, `колонка подписи не сжата до 2 букв (${width})`).toBeGreaterThanOrEqual(100);
    const minLine = Math.min(...s.lines.map((line) => line.trim().length));
    expect(
      minLine,
      `ни одна строка подписи не короче 5 знаков (${width}): ${JSON.stringify(s.lines)}`,
    ).toBeGreaterThanOrEqual(5);
    expect(s.lines.length, `подпись — нормальные строки (${width})`).toBeLessThanOrEqual(3);
    expect(s.draft.h, `карточка в одну строку-ряд (≤60), ${width}`).toBeLessThanOrEqual(60);
    expect(s.button.w, "цель «Убрать черновик» ≥44").toBeGreaterThanOrEqual(44);
    expect(s.button.h, "цель «Убрать черновик» ≥44").toBeGreaterThanOrEqual(44);
    expect(s.buttonText, "слово кнопки").toBe("Убрать черновик");

    // ПРИЧИНА (2): восстановленный текст виден с НАЧАЛА, а не с хвоста.
    expect(s.field.valueLen, "весь черновик в поле").toBe(LONG_TEXT.length);
    expect(s.field.valueStart, "первая строка черновика — в поле").toBe("Строка черновика 1: длин");
    expect(s.field.scrollTop, `верх не срезан: scrollTop 0 (${width})`).toBe(0);
    expect(s.field.h, `авто-рост держит потолок 132 (${width})`).toBe(132);
    expect(s.field.maxScroll, `длинный текст скроллится ВНУТРИ поля (${width})`).toBeGreaterThan(0);
    expect(s.field.selectionStart, "каретка — в начале (выбор фикса)").toBe(0);

    // Фокус (тап/возврат вкладки) не уводит поле к каретке-в-конце.
    await page.locator(".dp-composer-chat .dp-composer-input").focus();
    await page.waitForTimeout(200);
    const focused = await shape(page);
    expect(focused.field.active, "поле в фокусе").toBe(true);
    expect(focused.field.scrollTop, `фокус не прокручивает к хвосту (${width})`).toBe(0);
    expect(focused.field.selectionStart, "каретка осталась в начале").toBe(0);

    // «Убрать черновик»: цель работает, поле пусто, карточки нет, ключ снят.
    await page.locator(".dp-composer-draft .dp-link-button").click();
    await expect(page.locator(".dp-composer-draft")).toHaveCount(0);
    const discarded = await shape(page);
    expect(discarded.field.valueLen, "поле очищено").toBe(0);
    expect(discarded.stored, "черновик снят из localStorage").toBeNull();
    expect(discarded.field.active, "фокус вернулся в поле").toBe(true);
  }
});

test("DEF-319: на 720/904 карточка черновика помещается одной строкой и текст поля тоже не срезан (контроль «на широкой всё ок»)", async ({
  page,
  request,
}) => {
  await scenario(request);

  for (const [width, height] of WIDE) {
    await page.setViewportSize({ width, height });
    await openSeeded(page, LONG_TEXT);

    const s = await shape(page);
    expect(s.composer.w, `DEF-293: композер = стек−32 на ${width}`).toBe(width - 32);
    if (s.draft === null || s.span === null || s.button === null) {
      throw new Error(`нет карточки/подписи/кнопки на ${width}`);
    }
    expect(s.draft.x).toBeGreaterThanOrEqual(s.composer.x);
    expect(s.draft.x + s.draft.w).toBeLessThanOrEqual(s.composer.x + s.composer.w);
    expect(s.label).toBe("Черновик восстановлен");
    expect(s.lines.length, `подпись в одну строку на ${width}`).toBe(1);
    expect(s.span.w, `колонке подписи просторно на ${width}`).toBeGreaterThanOrEqual(400);
    expect(s.draft.h, `карточка не выше 60 на ${width}`).toBeLessThanOrEqual(60);
    expect(s.button.w).toBeGreaterThanOrEqual(44);
    expect(s.button.h).toBeGreaterThanOrEqual(44);
    expect(s.buttonText).toBe("Убрать черновик");

    expect(s.field.valueLen).toBe(LONG_TEXT.length);
    expect(s.field.scrollTop, `верх не срезан на ${width}`).toBe(0);
    expect(s.field.h).toBe(132);

    await page.locator(".dp-composer-chat .dp-composer-input").focus();
    await page.waitForTimeout(200);
    const focused = await shape(page);
    expect(focused.field.active).toBe(true);
    expect(focused.field.scrollTop, `фокус не уводит к хвосту на ${width}`).toBe(0);
    expect(focused.field.selectionStart).toBe(0);
  }
});

test("DEF-319: длинный черновик (счётчик знаков) + карточка — строки не накладываются", async ({
  page,
  request,
}) => {
  await scenario(request);
  await page.setViewportSize({ width: 320, height: 720 });
  // >80 % лимита (3200 из 4000): строка счётчика появляется и должна стоять ОТДЕЛЬНОЙ строкой.
  const veryLong = "Слово ".repeat(400) + "\n" + LONG_TEXT;
  await openSeeded(page, veryLong);
  const s = await shape(page);
  expect(s.counterVisible, "счётчик знаков виден (>80 % лимита)").toBe(true);
  expect(s.meta, "строка меты есть").not.toBeNull();
  if (s.meta === null || s.draft === null || s.span === null) {
    throw new Error("нет меты/карточки/подписи");
  }
  expect(s.meta.top, "мета НЕ накладывается на карточку черновика").toBeGreaterThanOrEqual(
    s.draft.bottom,
  );
  expect(s.span.w, "колонка подписи не сжата и со счётчиком").toBeGreaterThanOrEqual(100);
  expect(s.lines.length).toBeLessThanOrEqual(3);
  expect(s.field.scrollTop).toBe(0);
  expect(s.field.valueLen).toBe(veryLong.length);
});
