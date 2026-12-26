import { expect, test, type Page } from "@playwright/test";

// DEF-301 (слово владельца 14.12 «убери кнопки закрытия»): кнопок «Закрыть» нет ни в одной шторке.
// Grabber остаётся; закрытие — свайп вниз, системная «назад», Esc и light-dismiss (клик по фону).
// Доступный путь после удаления кнопки — шторки в нативном `<dialog>` в top layer (`showModal()`,
// PROPOSAL-native-feel §4.2): Esc приходит нативным `cancel`, фон — `::backdrop`, фокус возвращается
// на открывший орган. Pull-to-refresh off (DEF-285) проверяется в def285-sheet-close.spec.ts.

type DragTarget = { x: number; y: number };

async function drag(page: Page, from: DragTarget, dy: number): Promise<void> {
  await page.mouse.move(from.x, from.y);
  await page.mouse.down();
  await page.mouse.move(from.x, from.y + dy, { steps: 8 });
  await page.mouse.up();
}

async function scenario(request: {
  post: (url: string, options: { data: Record<string, unknown> }) => Promise<unknown>;
}): Promise<void> {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "none",
      queue: "ok",
    },
  });
}

test.beforeEach(async ({ request }) => {
  await scenario(request);
});

test("DEF-301: ни в одной шторке нет «Закрыть»; лист — <dialog> в top layer, grabber на месте", async ({
  page,
}) => {
  const surfaces: Array<{ name: string; open: () => Promise<void> }> = [
    {
      name: "настройки",
      open: async () => {
        await page.goto("/?settings=1");
      },
    },
    {
      name: "меню",
      open: async () => {
        await page.goto("/?sheet=menu");
      },
    },
    {
      name: "выбор пространства",
      open: async () => {
        await page.goto("/?new=1");
        await page.locator(".dp-space-row").click();
      },
    },
    {
      name: "переименование",
      open: async () => {
        await page.goto("/?session=session-live");
        await page.locator(".dp-head-rename").click();
      },
    },
  ];

  for (const surface of surfaces) {
    await surface.open();
    const dialog = page.getByRole("dialog");
    await expect(dialog, `${surface.name}: шторка открыта`).toBeVisible();

    await expect(
      dialog.getByRole("button", { name: "Закрыть", exact: true }),
      `${surface.name}: кнопки «Закрыть» нет`,
    ).toHaveCount(0);
    await expect(
      dialog.locator(".dp-sheet-close"),
      `${surface.name}: .dp-sheet-close удалён`,
    ).toHaveCount(0);
    await expect(
      dialog.locator(".dp-sheet-grabber span"),
      `${surface.name}: grabber на месте`,
    ).toBeVisible();

    const info = await dialog.evaluate((node) => {
      const el = node as HTMLElement;
      const grab = el.querySelector(".dp-sheet-grabber span");
      const box = el.getBoundingClientRect();
      const grabBox = grab === null ? null : grab.getBoundingClientRect();
      return {
        tag: el.tagName,
        modal: el.matches(":modal"),
        open: (el as HTMLDialogElement).open === true,
        width: Math.round(box.width),
        left: Math.round(box.left),
        right: Math.round(box.right),
        innerWidth: window.innerWidth,
        grabWidth: grabBox === null ? null : Math.round(grabBox.width),
        grabHeight: grabBox === null ? null : Math.round(grabBox.height),
      };
    });
    expect(info.tag, `${surface.name}: нативный <dialog>`).toBe("DIALOG");
    expect(info.modal, `${surface.name}: top layer (showModal)`).toBe(true);
    expect(info.open, `${surface.name}: диалог открыт`).toBe(true);
    expect(info.grabWidth, `${surface.name}: ширина зацепа 40`).toBe(40);
    expect(info.grabHeight, `${surface.name}: высота зацепа 4`).toBe(4);
    // Геометрия листа не поехала: ширина = min(vw, 720), лист по центру.
    const width = Math.min(info.innerWidth, 720);
    expect(info.width, `${surface.name}: ширина листа`).toBe(width);
    expect(info.left, `${surface.name}: левый край`).toBe(
      Math.round((info.innerWidth - width) / 2),
    );
    expect(info.right, `${surface.name}: правый край`).toBe(
      Math.round((info.innerWidth + width) / 2),
    );

    await page.keyboard.press("Escape");
    await expect(page.getByRole("dialog"), `${surface.name}: Esc закрывает`).toHaveCount(0);
    // Закрытие снимает запись истории отложенно (`history.back`): дожидаемся её, чтобы следующий
    // `goto` не оборвался этим переходом.
    await expect
      .poll(() =>
        page.evaluate(() => (window.history.state as { dpSheet?: unknown } | null)?.dpSheet),
      )
      .toBeUndefined();
    await page.waitForTimeout(80);
  }
});

test("DEF-301: свайп вниз по шапке закрывает и возвращает фокус на открывший орган", async ({
  page,
}) => {
  await page.goto("/");
  const opener = page.getByRole("button", { name: "Приложение" });
  await opener.click();
  await expect(page.getByRole("dialog")).toBeVisible();
  await page.waitForTimeout(300);

  const head = await page.locator(".dp-sheet-head").boundingBox();
  expect(head, "шапка листа измерена").not.toBeNull();
  await drag(page, { x: head!.x + 20, y: head!.y + head!.height / 2 }, 120);

  await expect(page.getByRole("dialog"), "лист закрыт свайпом").toHaveCount(0);
  await expect
    .poll(() => page.evaluate(() => document.activeElement?.getAttribute("aria-label")))
    .toBe("Приложение");
});

test("DEF-301: системная «назад» закрывает лист, приложение остаётся, фокус возвращается", async ({
  page,
}) => {
  await page.goto("/");
  const opener = page.getByRole("button", { name: "Приложение" });
  await opener.click();
  await expect(page.getByRole("dialog")).toBeVisible();

  await page.evaluate(() => window.history.back());
  await expect(page.getByRole("dialog"), "лист закрыт «назад»").toHaveCount(0);
  await expect(
    page.getByRole("button", { name: "Приложение" }),
    "приложение на месте",
  ).toBeVisible();
  expect(new URL(page.url()).pathname, "остались на списке").toBe("/");
  await expect
    .poll(() => page.evaluate(() => document.activeElement?.getAttribute("aria-label")))
    .toBe("Приложение");
});

test("DEF-309: Esc закрывает popover связи и возвращает фокус на значок (не лист top layer)", async ({
  page,
}) => {
  await page.goto("/");
  const conn = page.locator("button.conn");
  await expect(conn).toHaveClass(/conn--on/);
  await conn.click();
  await expect(page.locator(".conn-pop")).toBeVisible();

  await page.keyboard.press("Escape");
  await expect(page.locator(".conn-pop"), "Esc закрывает").toHaveCount(0);
  await expect(conn, "значок связи получил фокус").toBeFocused();
});

test("DEF-301: light-dismiss — клик по фону закрывает, клик внутри листа — нет", async ({
  page,
}) => {
  await page.goto("/");
  await page.getByRole("button", { name: "Приложение" }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toBeVisible();
  await page.waitForTimeout(300);
  const box = await dialog.boundingBox();
  expect(box, "рамка листа измерена").not.toBeNull();

  // Клик по видимой области листа (угол рамки, не орган) лист НЕ закрывает.
  await page.mouse.click(box!.x + 4, box!.y + box!.height - 4);
  await expect(dialog, "клик внутри листа не закрывает").toBeVisible();

  // Клик по фону выше листа — light-dismiss.
  await page.mouse.click(8, Math.max(8, box!.y - 40));
  await expect(page.getByRole("dialog"), "клик по фону закрывает").toHaveCount(0);
  await expect
    .poll(() => page.evaluate(() => document.activeElement?.getAttribute("aria-label")))
    .toBe("Приложение");
});

test("DEF-301: меню → настройки → Esc — фокус возвращается на «Приложение»", async ({ page }) => {
  await page.goto("/");
  const opener = page.getByRole("button", { name: "Приложение" });
  await opener.click();
  await expect(page.getByRole("dialog")).toBeVisible();
  await page.getByRole("button", { name: "Настройки", exact: true }).click();
  await expect(page.getByRole("dialog")).toContainText("Настройки");

  await page.keyboard.press("Escape");
  await expect(page.getByRole("dialog"), "Esc закрывает настройки").toHaveCount(0);
  await expect
    .poll(() => page.evaluate(() => document.activeElement?.getAttribute("aria-label")))
    .toBe("Приложение");
});
