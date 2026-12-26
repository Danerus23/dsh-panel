import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// DEF-293 (вердикт владельца 14.12 ~01:3x, вариант A + уточнение ~01:4x «строка ввода
// подстраивается под разрешение»): композер тянется под ширину стека на ВСЕХ разрешениях
// (стек−32), отправка — ВНУТРИ справа. Вердикт №2 (15.12): ОБЕ кнопки всегда — стоп (погашен в
// простое, активен в ходе) и отправка; их геометрия между состояниями не прыгает. Раньше:
// max-width:704 + отправка/стоп по краю стека рядом.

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

type Box = { left: number; right: number; width: number; height: number };

async function boxes(page: Page) {
  return page.evaluate(() => {
    const box = (selector: string): Box | null => {
      const node = document.querySelector(selector) as HTMLElement | null;
      if (node === null) return null;
      const r = node.getBoundingClientRect();
      return { left: r.left, right: r.right, width: r.width, height: r.height };
    };
    const stack = (
      document.querySelector(".dp-bottom-session") as HTMLElement
    ).getBoundingClientRect();
    const actions = document.querySelector(
      ".dp-composer-chat .dp-composer-actions",
    ) as HTMLElement | null;
    const style = actions === null ? null : getComputedStyle(actions);
    return {
      stack: { left: stack.left, right: stack.right, width: stack.width } as Box,
      composer: box(".dp-composer-chat"),
      field: box(".dp-composer-chat .dp-composer-field"),
      input: box(".dp-composer-chat .dp-composer-input"),
      send: box(".dp-composer-chat .dp-composer-send"),
      stop: box(".dp-composer-chat .dp-composer-stop-button"),
      sends: document.querySelectorAll(".dp-composer-chat .dp-composer-send").length,
      stops: document.querySelectorAll(".dp-composer-chat .dp-composer-stop-button").length,
      actionPosition: style?.position ?? "",
      actionColumn: style?.gridColumnStart ?? "",
    };
  });
}

test("DEF-293: композер во всю ширину стека — 360/390/720/904", async ({ page, request }) => {
  await scenario(request, { steady: true });
  for (const [width, height] of [
    [360, 800],
    [390, 844],
    [720, 900],
    [904, 900],
  ] as Array<[number, number]>) {
    await page.setViewportSize({ width, height });
    await page.goto("/?session=session-live");
    await page.locator(".dp-composer-chat").waitFor();
    const b = await boxes(page);
    expect(b.composer, `${width}: композер есть`).not.toBeNull();
    const composer = b.composer!;
    // DEF-293 буквально (t66): композер = ШИРИНА СТЕКА − 32 (±2) на всех ширинах:
    // 360→328, 390→358, 720→688, 904→872, Fold 673→641. Потолка 688 больше нет.
    const surface = b.stack.width;
    expect(
      Math.abs(composer.width - (surface - 32)),
      `${width}: композер = стек − 32 (${Math.round(composer.width)} при стеке ${Math.round(surface)})`,
    ).toBeLessThanOrEqual(2);
    expect(composer.left, `${width}: композер внутри стека слева`).toBeGreaterThanOrEqual(
      b.stack.left + 1,
    );
    expect(composer.right, `${width}: композер внутри стека справа`).toBeLessThanOrEqual(
      b.stack.right - 1,
    );
    // Вердикт №2 (15.12, макет composer-idle/running): карточка с полями 6+6, рамкой 1+1, зазором
    // сетки 8 и блоком из ДВУХ кнопок 44+44 (зазор 8, правый отступ 2 = 98) — поле = композер − 120.
    // Ширина композера (стек−32) не менялась.
    expect(b.input, `${width}: поле есть`).not.toBeNull();
    expect(
      Math.abs(b.input!.width - (composer.width - 120)),
      `${width}: поле = композер − 120 (поля 12 + рамка 2 + зазор 8 + две кнопки 96 + отступ 2)`,
    ).toBeLessThanOrEqual(2);
  }
});

test("DEF-293/310: две кнопки всегда — в ходе стоп активен, после хода погашен, геометрия не прыгает", async ({
  page,
  request,
}) => {
  await scenario(request, { steady: true });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/?session=session-live");

  // Ход идёт: оба органа 44×44 в композере, стоп активен.
  await expect
    .poll(async () => (await boxes(page)).stops, { message: "ход идёт — стоп в композере" })
    .toBe(1);
  await expect
    .poll(async () => (await boxes(page)).sends, { message: "отправка рядом всегда" })
    .toBe(1);
  await expect(page.locator(".dp-composer-stop-button"), "стоп активен в ходе").toBeEnabled();
  const running = await boxes(page);
  const stop = running.stop!;
  const send = running.send!;
  const composer = running.composer!;
  expect(stop, "стоп виден").not.toBeNull();
  expect(send, "отправка видна").not.toBeNull();
  expect(Math.round(stop.width), "ширина стопа 44").toBe(44);
  expect(Math.round(stop.height), "высота стопа 44").toBe(44);
  expect(Math.round(send.width), "ширина отправки 44").toBe(44);
  expect(Math.round(send.height), "высота отправки 44").toBe(44);
  expect(Math.round(send.left - stop.right), "зазор стоп → отправка 8").toBe(8);
  expect(
    composer.right - send.right,
    "отправка у правого края карточки (внутри, ≤16)",
  ).toBeLessThanOrEqual(16);
  expect(composer.right - send.right, "отправка внутри карточки").toBeGreaterThanOrEqual(0);
  expect(running.actionPosition, "действия в потоке композера (не пузырь поверх)").toBe("static");

  // Ход закончился (turn-end от стенда) — стоп остаётся, но погашен; органы не сдвигаются.
  await scenario(request, { steady: false });
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-composer-stop-button"), "после хода стоп погашен").toBeDisabled({
    timeout: 10_000,
  });
  const idle = await boxes(page);
  expect(idle.sends, "отправка одна").toBe(1);
  expect(idle.stops, "стоп на месте (не исчезает)").toBe(1);
  expect(idle.send, "отправка не прыгнула").toEqual(running.send);
  expect(idle.stop, "стоп не прыгнул").toEqual(running.stop);
});
test("DEF-293: на широком экране отправка тоже внутри справа (720/904)", async ({
  page,
  request,
}) => {
  await scenario(request, { steady: false });
  for (const width of [720, 904]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/?session=session-live");
    // Ход закончился (turn-end): стоп остаётся, но погашен; отправка внутри справа.
    await expect(page.locator(".dp-composer-stop-button"), {
      message: `${width}: после хода стоп погашен`,
    }).toBeDisabled({ timeout: 10_000 });
    const b = await boxes(page);
    expect(b.sends, `${width}: отправка одна`).toBe(1);
    expect(b.stops, `${width}: стоп на месте`).toBe(1);
    const composer = b.composer!;
    const send = b.send!;
    expect(send.left, `${width}: отправка правее поля`).toBeGreaterThan(b.input!.right - 1);
    expect(
      composer.right - send.right,
      `${width}: отправка внутри композера (отступ ≤16)`,
    ).toBeLessThanOrEqual(16);
    expect(
      composer.right - send.right,
      `${width}: отправка не оторвана от правого края`,
    ).toBeGreaterThanOrEqual(0);
  }
});

test("DEF-293: авто-рост поля 44→132 и перенос по заполнению", async ({ page, request }) => {
  await scenario(request, { steady: false });
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-live");
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.waitFor();
  const initial = await field.evaluate((node) => {
    const el = node as HTMLTextAreaElement;
    return { h: el.getBoundingClientRect().height, sw: el.scrollWidth, cw: el.clientWidth };
  });
  expect(Math.round(initial.h), "свёрнутое поле — одна строка 44").toBe(44);

  // Длинная строка с пробелами: переносится по словам, а не выпирает по горизонтали.
  const text =
    "В развёрнутом режиме строка ввода длинная и тянется под ширину стека, " +
    "текст доходит до правого края и переносится только когда строка заполнена целиком. ".repeat(6);
  await field.fill(text);
  const grown = await field.evaluate((node) => {
    const el = node as HTMLTextAreaElement;
    return { h: el.getBoundingClientRect().height, sw: el.scrollWidth, cw: el.clientWidth };
  });
  expect(Math.round(grown.h), "поле выросло по содержимому").toBeGreaterThan(44);
  expect(Math.round(grown.h), "потолок авто-роста 132").toBeLessThanOrEqual(132);
  expect(grown.sw, "перенос по словам: поле не шире себя").toBeLessThanOrEqual(grown.cw + 1);
});
