import { expect, test } from "@playwright/test";

// DEF-353 (живая находка владельца 27.12 ~23:39, релиз 2.6.1, НЕ наша волна): после паузы ленту
// тянуло в самый низ, вверх не пролистать, «потом отпускало». При догоне/переподключении кадры
// роста идут пачкой; каждый пин открывал окно тишины собственной прокрутки (150 мс) и взводил
// `stick`, а событие прокрутки в этом окне ИГНОРИРОВАЛОСЬ — жест человека вверх не снимал
// следование, и следующий кадр пачки снова тянул вниз.
//
// Проверка живым путём (настоящий SessionScreen + живой поток SSE + пачка догона): собственная
// прокрутка к низу открывает окно тишины, в ТОМ ЖЕ кадре — жест колесом вверх и вызванная им
// прокрутка; затем приходит догон пачкой. После жеста лента остаётся там, где читает человек.
// DEF-286 (вход в сессию ставит низ) и DEF-297 (клавиатура/очередь держат низ у низа) своими
// спеками не тронуты.

/** Остаток до низа страницы: 0 — лента у последней записи. */
function restToBottom(page: import("@playwright/test").Page) {
  return page.evaluate(() =>
    Math.round(document.documentElement.scrollHeight - window.scrollY - window.innerHeight),
  );
}

function scrollY(page: import("@playwright/test").Page) {
  return page.evaluate(() => Math.round(window.scrollY));
}

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "none",
      queue: "empty",
      liveRunning: true,
    },
  });
  await request.post("/__mock/s3-reset", { data: {} });
});

test("DEF-353: догон пачкой + жест вверх в окне тишины — лента не тянется вниз", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 360, height: 140 });
  await page.goto("/?session=session-long");
  // Сначала ждём САМУ ленту: пустой экран до данных тоже «у низа» (rest = 0), и проверка ниже
  // прошла бы до прихода записей.
  await expect(page.getByText("Сейчас смотрю журнал.").last(), "лента доехала").toBeVisible();
  await expect
    .poll(() => restToBottom(page), { message: "вход внизу (DEF-286)" })
    .toBeLessThanOrEqual(2);

  const before = await scrollY(page);

  // Своя прокрутка к низу (пин по событию врезки DEF-297) ставит stick=true и окно тишины 150 мс.
  // В ТОМ ЖЕ кадре человек ведёт колесом вверх: жест + прокрутка, которую он вызывает. Старый
  // код событие прокрутки в окне тишины ИГНОРИРОВАЛ — stick оставался true.
  await page.evaluate(() => {
    window.dispatchEvent(new CustomEvent("dp:vv-inset", { detail: 0 }));
    window.dispatchEvent(
      new WheelEvent("wheel", { deltaY: -600, bubbles: true, cancelable: true }),
    );
    window.scrollBy(0, -600);
  });
  await expect.poll(() => scrollY(page), { message: "жест применён" }).toBeLessThan(before);
  await expect(page.locator(".dp-tolast"), "человек читает выше низа").toBeVisible();
  await page.waitForTimeout(300);
  const reading = await scrollY(page);

  // Догон пачкой после жеста: много живых записей подряд (каждая — кадр роста и кандидат на пин).
  const batch = request.post("/__mock/push", { data: { count: 60 } });
  const batchResponse = await batch;
  expect(batchResponse.ok(), "пачка отправлена").toBe(true);
  const { last } = (await batchResponse.json()) as { last: number };
  await expect(page.getByText(`Новое сообщение ${last}.`), "пачка доехала").toBeVisible({
    timeout: 20_000,
  });

  // Лента осталась там, где читает человек: не у низа, позиция не сдвинута.
  await expect(page.locator(".dp-tolast"), "человек читает выше низа").toBeVisible();
  expect(await restToBottom(page), "догон не утащил ленту в низ").toBeGreaterThan(100);
  expect(await scrollY(page), "позиция чтения не сдвинута кадрами пачки").toBe(reading);
});
