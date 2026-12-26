import { expect, test } from "@playwright/test";

// DEF-274 (слово владельца 12.12: «совсем излишняя»): статус «Задача принята.» в композере
// больше НЕ печатается. Зазор очереди → композер с B 14.12 ~21:38 — 8 px (DEF-298: чип отделён
// от карточки-композера; прежнее «прилегает без зазора» отменено вердиктом B).
//
// Тест живёт ОТДЕЛЬНЫМ файлом нарочно: старый набор W12 выключен через `describe.skip`,
// а эта проверка обязана гоняться (ею ловится мутация «вернуть статус/зазор»).

test.afterEach(async ({ request }) => {
  await request.post("/__mock/s3-reset", { data: {} });
});

test("DEF-274/B: чип очереди отделён от композера зазором 8, статуса «Задача принята.» нет", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      task: "ok",
      question: "none",
      queue: "ok",
    },
  });
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-queue-row")).toBeVisible();
  await page.waitForTimeout(400);

  const shape = await page.evaluate(() => {
    const card = document.querySelector(".dp-queue") as HTMLElement | null;
    const composer = document.querySelector(".dp-composer-chat") as HTMLElement | null;
    if (card === null || composer === null) throw new Error("очередь/композер не найдены");
    const cardBox = card.getBoundingClientRect();
    const composerBox = composer.getBoundingClientRect();
    return {
      gap: Math.round(composerBox.top - cardBox.bottom),
      cardBottom: Math.round(cardBox.bottom),
      composerTop: Math.round(composerBox.top),
    };
  });

  // B 14.12 ~21:38 (DEF-298): очередь — чип, зазор до композера 8 (раньше было 0).
  expect(shape.gap, "зазор чип → композер = 8").toBe(8);
  expect(shape.cardBottom, "очередь не перекрывает композер").toBeLessThanOrEqual(
    shape.composerTop,
  );

  const body = await page.locator("body").innerText();
  expect(body, "статуса «Задача принята.» в UI нет").not.toContain("Задача принята");

  // Отправка задачи — тот самый момент, когда статус печатался раньше (исход `accepted`).
  // Ход должен закончиться: в ходе слот занимает стоп, отправки в нём нет (B).
  await page.locator(".dp-composer-send").waitFor({ timeout: 10_000 });
  await page.locator(".dp-composer textarea").fill("проверка DEF-274");
  await page.getByRole("button", { name: /Отправить задачу/ }).click();
  await page.waitForTimeout(900);
  const afterSend = await page.locator("body").innerText();
  expect(afterSend, "после приёма статуса тоже нет").not.toContain("Задача принята");
  const afterGap = await page.evaluate(() => {
    const card = document.querySelector(".dp-queue") as HTMLElement | null;
    const composer = document.querySelector(".dp-composer-chat") as HTMLElement | null;
    return card === null || composer === null
      ? null
      : Math.round(composer.getBoundingClientRect().top - card.getBoundingClientRect().bottom);
  });
  expect(afterGap, "после приёма зазор чип → композер всё тот же — 8").toBe(8);
});
