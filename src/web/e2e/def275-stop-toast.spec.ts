import { expect, test } from "@playwright/test";

// DEF-275 (слово владельца 12.12, кадр own-10): постоянная подсказка над композером
// «Текущий ход остановится. Задачи в очереди останутся и пойдут дальше по порядку.» избыточна.
// Теперь: постоянного текста НЕТ; после нажатия «Остановить» — краткий тост с исходом стопа,
// который гаснет сам (5 с).

test("DEF-275: постоянной подсказки стопа нет, а исход stop — краткий исчезающий тост", async ({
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
      stop: "stopped",
    },
  });
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-live");

  const stopButton = page.getByRole("button", { name: "Остановить" });
  await expect(stopButton).toBeVisible();

  // 1. Постоянного текста нет ни в разметке, ни в видимом тексте.
  await expect(
    page.locator(".dp-composer-warning"),
    "слова-предупреждения в полосе нет",
  ).toHaveCount(0);
  const body = await page.locator("body").innerText();
  expect(body, "постоянной подсказки стопа в UI нет").not.toContain("Текущий ход остановится");

  // 2. Нажали stop — появился краткий тост с исходом (слова калитки/PhoneStopDone).
  await stopButton.click();
  const slot = page.locator(".dp-composer-slot");
  await expect(slot, "после stop — слова исхода").toContainText("Ход остановлен", {
    timeout: 5_000,
  });

  // 3. Тост гаснет сам: через 5 с его нет (ожидание с запасом — 8 с).
  await expect(slot, "тост гаснет сам, а не висит").not.toContainText("Ход остановлен", {
    timeout: 8_000,
  });
});
