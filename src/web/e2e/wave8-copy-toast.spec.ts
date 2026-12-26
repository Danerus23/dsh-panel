import { expect, test } from "@playwright/test";

// ВОЛНА 8, DEF-B (приёмка вида r1): тост «Скопировано» был 65 px вместо ~40 — сброс полей
// `.dp-toast-text { margin: 0 }` был привязан только к `.dp-toast-answer`; у `.dp-toast-copy`
// текст лежит в `<p>` и получал UA-поля p (1em сверху/снизу). Фикс обобщил сброс на все тосты.
// Мутация: вернуть сброс только под `.dp-toast-answer` — тест обязан упасть по полям/высоте.

test.use({ permissions: ["clipboard-read", "clipboard-write"] });

test("DEF-B: тост «Скопировано» — поля текста сброшены, высота ~40 (не 65)", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok", question: "none", steady: false },
  });
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-feed276");
  await expect(page.getByText("Готовый отчёт: всё зелёное.")).toBeVisible();

  const box = await page.locator(".dp-turn-report").first().boundingBox();
  expect(box).not.toBeNull();
  const x = box!.x + box!.width / 2;
  const y = box!.y + box!.height / 2;
  await page.mouse.move(x, y);
  await page.mouse.down();
  await page.waitForTimeout(650);
  await page.mouse.up();
  const menu = page.getByRole("menu", { name: "Действия с сообщением" });
  await expect(menu).toBeVisible();
  await menu.getByRole("menuitem", { name: "Копировать текст" }).click();

  const toast = page.locator(".dp-toast-copy");
  await expect(toast).toHaveText("Скопировано");
  const shape = await toast.evaluate((node) => {
    const text = node.querySelector(".dp-toast-text") as HTMLElement;
    const style = getComputedStyle(text);
    const box = node.getBoundingClientRect();
    const tbox = text.getBoundingClientRect();
    return {
      margins: [style.marginTop, style.marginRight, style.marginBottom, style.marginLeft],
      height: Math.round(box.height),
      textHeight: Math.round(tbox.height),
    };
  });
  expect(shape.margins, "у текста тоста нет UA-полей").toEqual(["0px", "0px", "0px", "0px"]);
  expect(shape.textHeight, "высота строки — кегль × 1.35").toBeLessThanOrEqual(20);
  expect(shape.height, "тост ~40 px, а не 65").toBeGreaterThanOrEqual(36);
  expect(shape.height, "тост ~40 px, а не 65").toBeLessThanOrEqual(44);
});
