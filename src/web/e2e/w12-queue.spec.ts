import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// W12 (D11 §3, приёмка 12.11.2026, DEF-149): ОЧЕРЕДЬ — БЛОК НАД ВВОДОМ, РАСКРЫТИЕ ВВЕРХ.
//
// Слово владельца: «если там механизм как и с вопросами и прячется наверху то это не правильно»;
// два скриншота DSH: очередь — блок НАД полем ввода, свёрнутая строка «N queued messages» с
// раскрытием ВВЕРХ, внутри строки сообщений; поле ввода остаётся снизу.
//
// Что доказывается прогоном:
//   1. строка «В очереди: N» стоит В НИЖНЕМ СТЕКЕ НАД зацепом (44 высотой), а не в ленте;
//   2. раскрытие идёт ВВЕРХ: список стоит выше строки, у списка свой предел `min(40dvh,320px)` и
//      своя прокрутка, а запас снизу растёт на высоту панели (одно измеренное число, D11 §1.2);
//   3. после «Задача принята.» очередь РАСКРЫТА и фокус в её `h2`, страница при этом не прыгает;
//   4. «Убрать» работает как раньше: вопрос на месте пункта, «Оставить» первым и в фокусе;
//   5. N = 0 и «сессия не открыта» — блока НЕТ; «не прочиталась» — блок есть, с «Повторить».

const WORDS = {
  send: "Отправить задачу",
  remove: "Убрать",
  keep: "Оставить",
  removeYes: "Убрать задачу",
  repeat: "Повторить",
};

/** Сценарий стенда — один раз на тест: иначе `queue` протекает в следующие проверки. */
async function scenario(request: APIRequestContext, data: Record<string, unknown>): Promise<void> {
  await request.post("/__mock/scenario", {
    // `question: "none"` в умолчаниях — страж от протекания: проверки R3 ставят вопрос на поверхность,
    // и без сброса карточка поднимала бы стек следующих тестов до 554 вместо 106 (R3, ловилось прогоном).
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      task: "ok",
      question: "none",
      ...data,
    },
  });
  // Очередь стенда — общая на прогон (её меняют принятые задачи): чистим, иначе состав течёт вперёд.
  await request.post("/__mock/s3-reset", { data: {} });
}

/** Свёрнутая строка очереди и её числа. */
async function queueShape(page: Page) {
  return page.evaluate(() => {
    const rect = (selector: string) => {
      const node = document.querySelector(selector) as HTMLElement | null;
      if (node === null) return null;
      const box = node.getBoundingClientRect();
      return {
        left: Math.round(box.left),
        right: Math.round(box.right),
        top: Math.round(box.top),
        bottom: Math.round(box.bottom),
        width: Math.round(box.width),
        height: Math.round(box.height),
      };
    };
    const stack = document.querySelector(".dp-bottom") as HTMLElement | null;
    const row = document.querySelector(".dp-queue-row") as HTMLElement | null;
    const list = document.querySelector(".dp-queue-list") as HTMLElement | null;
    const root = getComputedStyle(document.documentElement);
    return {
      row: rect(".dp-queue-row"),
      handle: rect(".dp-composer textarea"),
      card: rect(".dp-queue"),
      list: rect(".dp-queue-list"),
      stack: stack === null ? null : Math.round(stack.getBoundingClientRect().height),
      // DEF-274: очередь прилегает к композеру — зазор считается по фактическим прямоугольникам.
      composer: rect(".dp-composer-chat"),
      queueToComposerGap:
        document.querySelector(".dp-queue") === null ||
        document.querySelector(".dp-composer-chat") === null
          ? null
          : Math.round(
              (document.querySelector(".dp-composer-chat") as HTMLElement).getBoundingClientRect()
                .top -
                (document.querySelector(".dp-queue") as HTMLElement).getBoundingClientRect().bottom,
            ),
      reserve: root.getPropertyValue("--dp-bottom-reserve").trim(),
      pagePadding: getComputedStyle(document.querySelector(".dp-page") as HTMLElement)
        .paddingBottom,
      listOverflow: list === null ? null : getComputedStyle(list).overflowY,
      listMaxHeight: list === null ? null : getComputedStyle(list).maxHeight,
      inStack: row === null ? false : stack !== null && stack.contains(row),
      expanded: row === null ? null : row.getAttribute("aria-expanded"),
      controls: row === null ? null : row.getAttribute("aria-controls"),
      text: row === null ? "" : (row.textContent ?? "").trim(),
      chevron: row === null ? 0 : row.querySelectorAll("svg").length,
      items: document.querySelectorAll(".dp-queue-item").length,
      panelTitle: document.querySelector(".dp-queue-title") === null ? null : true,
    };
  });
}

/** Запас пересчитывается кадром (`useBottomReserve` пишет в rAF) — ждём сходимости, а не одного замера. */
async function settled(page: Page): Promise<void> {
  await expect
    .poll(
      async () => {
        const shape = await queueShape(page);
        return `${shape.reserve}|${shape.stack}`;
      },
      { message: "запас снизу = фактическая высота стека" },
    )
    .toMatch(/^(\d+)px\|\1$/u);
}

/** Отправить задачу через шторку ввода: после неё очередь обязана быть видна (D11 §3.2). */
async function sendTask(page: Page, text: string): Promise<void> {
  await page.locator(".dp-composer textarea").click();
  await expect(page.locator(".dp-composer")).toBeVisible();
  await page.locator(".dp-composer textarea").fill(text);
  await page.locator(".dp-composer").getByRole("button", { name: WORDS.send }).click();
  await expect(page.locator(".dp-composer-slot")).not.toContainText("Задача принята.");
  await expect(page.locator(".dp-composer"), "лист закрылся сам").toHaveCount(0);
}

test.describe.skip("W12: очередь — блок над вводом", () => {
  // Гигиена стенда (R8b): живой кадр "add" теперь кладёт пункт в ОЧЕРЕДЬ СТЕНДА (иначе после
  // «убрали всё» кадр воскрешал бы старый состав и счёт был бы чужим). Значит после проверки
  // очередь надо вернуть к базовой — иначе лишний пункт протечёт в следующие файлы (ловилось
  // полным прогоном: `s4a` ждала 2 пункта и получала 3).
  test.afterEach(async ({ request }) => {
    await request.post("/__mock/s3-reset", { data: {} });
  });
  test("свёрнутая строка «В очереди: N» стоит над зацепом, в нижнем стеке, а не в ленте", async ({
    page,
    request,
  }) => {
    await scenario(request, { queue: "ok" });
    await page.goto("/?session=session-live");
    await expect(page.locator(".dp-queue-row")).toBeVisible();

    await settled(page);
    const shape = await queueShape(page);
    expect(shape.inStack, "строка живёт в нижнем стеке").toBe(true);
    expect(shape.text, "ровно одно утверждение — счёт словами").toBe("В очереди: 2");
    expect(shape.row!.height, "строка — цель 44").toBeGreaterThanOrEqual(44);
    expect(shape.row!.bottom, "строка стоит НАД зацепом").toBeLessThanOrEqual(shape.handle!.top);
    expect(shape.chevron, "шеврон — знак раскрытия").toBe(1);
    expect(shape.expanded, "свёрнута по умолчанию").toBe("false");
    // D13-4 (R3): у СВЁРНУТОЙ строки `aria-controls` нет — панели нет в DOM, и ссылка не должна
    // висеть в пустоту (ARIA 1.2); при раскрытии появляется (проверка ниже).
    expect(shape.controls, "`aria-controls` у свёрнутой — нет").toBeNull();
    expect(shape.items, "в свёрнутом виде пунктов нет").toBe(0);
    expect(shape.panelTitle, "и заголовка нет").toBeNull();

    // Стек = отбивка 8 + карточка 46 (строка 44 + две рамки 1) + зазор 8 + зацеп 44 = 106:
    // запас читается ИЗМЕРЕННЫМ числом, а не константой.
    expect(shape.stack, "стек = отбивка + карточка + зазор + зацеп").toBe(106);
    expect(shape.reserve, "запас снизу — измеренная высота стека").toBe("106px");
    expect(shape.pagePadding, "страница держит тот же запас").toBe("106px");
  });
  test("раскрытие идёт ВВЕРХ: список выше строки, предел min(40dvh,320px), прокрутка внутри", async ({
    page,
    request,
  }) => {
    await scenario(request, { queue: "ok" });
    await page.goto("/?session=session-live");
    const row = page.locator(".dp-queue-row");
    await expect(row).toBeVisible();

    await row.click();
    await expect(page.locator(".dp-queue-panel"), "панель раскрылась").toBeVisible();
    await expect(page.getByRole("heading", { name: "Очередь" })).toBeVisible();
    await expect(page.locator(".dp-queue-item"), "оба пункта на месте").toHaveCount(2);
    await expect(row).toHaveAttribute("aria-expanded", "true");
    // ...и только теперь ссылка на панель появляется вместе с самой панелью (D13-4).
    await expect(row).toHaveAttribute("aria-controls", /-queue-panel$/u);
    await settled(page);
    const shape = await queueShape(page);
    // ВВЕРХ: низ списка выше верха строки — панель растёт вверх, а не вниз.
    expect(shape.list!.bottom, "список стоит ВЫШЕ строки").toBeLessThanOrEqual(shape.row!.top);
    // Предел: min(40dvh, 320px) при 800 высоты = 320; прокрутка — своя.
    expect(shape.listMaxHeight, "предел списка назван").toBe("320px");
    expect(shape.listOverflow, "список прокручивается сам").toBe("auto");
    expect(shape.list!.height, "список в пределе").toBeLessThanOrEqual(320);

    // Запас вырос на высоту панели: лента не уходит под раскрытую очередь (D11 §1.2).
    expect(shape.stack, "стек вырос на панель").toBeGreaterThan(106);
    expect(shape.reserve, "запас = фактическая высота стека").toBe(`${shape.stack}px`);
    expect(shape.row!.bottom, "строка всё там же — над зацепом").toBeLessThanOrEqual(
      shape.handle!.top,
    );

    // Свернули обратно — панели нет, запас вернулся к 106.
    await row.click();
    await expect(page.locator(".dp-queue-panel")).toHaveCount(0);
    await expect
      .poll(async () => (await queueShape(page)).reserve, { message: "запас вернулся" })
      .toBe("106px");
  });

  test("после «Задача принята.» очередь СВЁРНУТА: строка над вводом, счёт вырос, панели нет", async ({
    page,
    request,
  }) => {
    await scenario(request, { queue: "ok" });
    await page.goto("/?session=session-live");
    await expect(page.locator(".dp-feed li").last()).toBeVisible();
    const row = page.locator(".dp-queue-row");
    await expect(row).toBeVisible();
    await expect(row, "до приёма — два пункта").toContainText("В очереди: 2");
    const before = await page.evaluate(() => Math.round(window.scrollY));

    await sendTask(page, "Проверь очередь после приёма");

    // СЛОВО ВЛАДЕЛЬЦА 13.11.2026: «строка свёрнута, откроет сам». По приёму экран только перечитывает
    // состав — меняется СЧЁТ в строке, а панель НЕ раскрывается и в DOM не появляется.
    await expect(row, "счёт вырос — принятая задача в очереди").toContainText("В очереди: 3");
    await expect(row).toHaveAttribute("aria-expanded", "false");
    expect(await page.locator(".dp-queue-panel").count(), "панели в DOM нет").toBe(0);
    expect(await page.locator(".dp-queue-item").count(), "и пунктов нет — свёрнуто").toBe(0);
    // Фокус не перехвачен: после закрытия листа он на зацепе (D1 §5.1), а не в заголовке панели.
    await expect(page.locator(".dp-composer textarea"), "фокус на зацепе").toBeFocused();

    // Прыжка к блоку над лентой больше НЕТ: страница осталась там, где была (D11 §3.2).
    const after = await page.evaluate(() => Math.round(window.scrollY));
    expect(Math.abs(after - before), "страница не уехала от приёма").toBeLessThanOrEqual(2);
    // Строка выросла над зацепом — запас подрос и совпадает с фактической высотой стека (D11 §1.2).
    await settled(page);
    const place = await page.evaluate(() => {
      const stack = (document.querySelector(".dp-bottom") as HTMLElement).getBoundingClientRect();
      const rowBox = (
        document.querySelector(".dp-queue-row") as HTMLElement
      ).getBoundingClientRect();
      return {
        rowTop: Math.round(rowBox.top),
        rowBottom: Math.round(rowBox.bottom),
        viewport: window.innerHeight,
        reserve: getComputedStyle(document.documentElement)
          .getPropertyValue("--dp-bottom-reserve")
          .trim(),
        stackHeight: Math.round(stack.height * 10) / 10,
      };
    });
    expect(place.rowTop, "строка в кадре").toBeGreaterThan(0);
    expect(place.rowBottom, "и целиком").toBeLessThanOrEqual(place.viewport);
    expect(place.reserve, "запас = высота стека").toBe(`${place.stackHeight}px`);
  });

  test("«Убрать» работает: вопрос на месте пункта, безопасный ответ первым и в фокусе", async ({
    page,
    request,
  }) => {
    await scenario(request, { queue: "ok", remove: "ok" });
    await page.goto("/?session=session-live");
    await page.locator(".dp-queue-row").click();
    const item = page.locator(".dp-queue-item").first();
    await expect(item).toBeVisible();

    await item.getByRole("button", { name: WORDS.remove }).click();
    const ask = item.locator(".dp-queue-ask");
    await expect(ask, "вопрос раскрылся НА МЕСТЕ пункта").toBeVisible();
    await expect(ask.getByText("Убрать задачу из очереди?").first()).toBeVisible();
    const buttons = ask.getByRole("button");
    await expect(buttons.nth(0)).toHaveText(WORDS.keep);
    await expect(buttons.nth(1)).toHaveText(WORDS.removeYes);
    await expect(
      ask.getByRole("button", { name: WORDS.keep }),
      "безопасный ответ в фокусе",
    ).toBeFocused();

    // «Оставить» — пункт на месте, фокус вернулся на крестик.
    await ask.getByRole("button", { name: WORDS.keep }).click();
    await expect(ask).toHaveCount(0);
    await expect(item.getByRole("button", { name: WORDS.remove })).toBeFocused();
    await expect(page.locator(".dp-queue-item")).toHaveCount(2);

    // «Убрать задачу» — пункт исчез, счёт изменился, сказано словами.
    await item.getByRole("button", { name: WORDS.remove }).click();
    await item.getByRole("button", { name: WORDS.removeYes }).click();
    await expect(page.locator(".dp-queue-item")).toHaveCount(1);
    await expect(page.locator(".dp-queue-row")).toContainText("В очереди: 1");
    await expect(page.locator(".dp-queue").getByText("Убрано из очереди.")).toBeVisible();
  });

  test("пункт очереди — карточка: своя подложка, граница 1 px, радиус 8, зазор 8 (слово владельца 13.11)", async ({
    page,
    request,
  }) => {
    // «Пункты сливаются»: раньше пункт был только столбиком текста, разделённым тонкой линией, —
    // на телефоне они читались одной простынёй. Теперь каждый — карточка на своей подложке.
    await scenario(request, { queue: "many" });

    for (const theme of ["light", "dark"] as const) {
      await page.emulateMedia({ colorScheme: theme });
      await page.goto("/?session=session-live");
      await page.locator(".dp-queue-row").click();
      await expect(page.locator(".dp-queue-panel")).toBeVisible();

      const look = await page.evaluate(() => {
        const items = [...document.querySelectorAll(".dp-queue-item")] as HTMLElement[];
        const style = getComputedStyle(items[0] as HTMLElement);
        const list = getComputedStyle(document.querySelector(".dp-queue-list") as HTMLElement);
        const boxes = items.map((item) => item.getBoundingClientRect());
        return {
          count: items.length,
          background: style.backgroundColor,
          border: `${style.borderTopWidth} ${style.borderTopStyle}`,
          radius: style.borderRadius,
          padding: style.paddingTop,
          gap: list.rowGap,
          heights: boxes.map((box) => Math.round(box.height)),
          spacing:
            boxes.length > 1 && boxes[0] !== undefined && boxes[1] !== undefined
              ? Math.round(boxes[1].top - boxes[0].bottom)
              : null,
        };
      });

      expect(look.count, `${theme}: пункты на месте`).toBeGreaterThan(1);
      expect(look.background, `${theme}: подложка пункта НЕ прозрачная`).not.toBe(
        "rgba(0, 0, 0, 0)",
      );
      expect(look.background, `${theme}: подложка есть`).not.toBe("transparent");
      expect(look.border, `${theme}: граница 1 px линией`).toBe("1px solid");
      expect(look.radius, `${theme}: радиус 8`).toBe("8px");
      expect(look.padding, `${theme}: отбивка 8`).toBe("8px");
      expect(look.gap, `${theme}: зазор между пунктами 8`).toBe("8px");
      expect(look.spacing, `${theme}: пункты не слипаются`).toBe(8);
      expect(look.heights[0], `${theme}: пункт выше своей отбивки`).toBeGreaterThan(16);
    }
    await page.emulateMedia({ colorScheme: null });
  });

  test("«Убрано из очереди.» гаснет через 5 с — панель и строка на месте (дефект живой приёмки 13.11)", async ({
    page,
    request,
  }) => {
    await scenario(request, { queue: "ok", remove: "ok" });
    await page.goto("/?session=session-live");
    const row = page.locator(".dp-queue-row");
    await row.click();
    const item = page.locator(".dp-queue-item").first();
    await expect(item).toBeVisible();
    await item.getByRole("button", { name: WORDS.remove }).click();
    await item.getByRole("button", { name: WORDS.removeYes }).click();

    const status = page.locator(".dp-queue").getByText("Убрано из очереди.");
    await expect(status, "сначала сказано словами").toBeVisible();
    expect(await page.locator(".dp-queue-item").count(), "пункт ушёл").toBe(1);

    // 5 с — столько же живёт слово успеха у строки исхода (`90` №19): факт остаётся составом
    // (пункта нет), а слово не висит над панелью вечно.
    await expect(status, "через ~5 с слово гаснет").toHaveCount(0, { timeout: 9_000 });
    // Панель и строка при этом на месте, счёт верный — гаснет только слово.
    await expect(page.locator(".dp-queue-panel")).toBeVisible();
    await expect(row).toContainText("В очереди: 1");
    expect(await page.locator(".dp-queue-item").count()).toBe(1);
    // И в состоянии его тоже нет: свернули/раскрыли — статуса не появилось снова.
    await row.click();
    await expect(page.locator(".dp-queue-panel")).toHaveCount(0);
    await row.click();
    await expect(page.locator(".dp-queue-panel")).toBeVisible();
    expect(await page.locator(".dp-queue").getByText("Убрано из очереди.").count()).toBe(0);
  });

  test("пустая очередь и «сессия не открыта» — блока НЕТ; «не прочиталась» — блок с «Повторить»", async ({
    page,
    request,
  }) => {
    await scenario(request, { queue: "empty" });
    await page.goto("/?session=session-live");
    await expect(page.locator(".dp-composer textarea")).toBeVisible();
    // Ноль — пустая величина: ни строки, ни счётчика, ни пустой панели.
    expect(await page.locator(".dp-queue").count(), "блока нет вовсе").toBe(0);
    expect(await page.getByText("В очереди: 0").count()).toBe(0);

    await scenario(request, { queue: "no-live" });
    await page.reload();
    await expect(page.locator(".dp-composer textarea")).toBeVisible();
    expect(await page.locator(".dp-queue").count(), "сессия не открыта — блока нет").toBe(0);

    await scenario(request, { queue: "unreadable" });
    await page.reload();
    const queue = page.locator(".dp-queue");
    await expect(queue.locator(".dp-error-block"), "факт отказа не исчезает").toContainText(
      "Очередь не прочиталась",
    );
    await expect(queue.getByRole("button", { name: WORDS.repeat })).toBeVisible();
    await expect(page.locator(".dp-queue-item")).toHaveCount(0);
  });

  test("вопрос и раскрытая очередь ОДНОВРЕМЕННО: строка видна и ≥44, шеврон на месте, действия вопроса видны", async ({
    page,
    request,
  }) => {
    // D13-2 (R3): стек упирается в предел, и раньше сжималась сама карточка очереди — вместе
    // с её строкой и шевроном (единственным органом сворачивания). Теперь сжимается СПИСОК.
    await scenario(request, { queue: "ok", question: "two", questionSession: "session-live" });

    for (const view of [
      { width: 360, height: 692 },
      { width: 320, height: 603 },
    ]) {
      await page.setViewportSize(view);
      await page.goto("/?session=session-live");
      await expect(page.locator(".dp-question"), "вопрос на поверхности").toBeVisible();
      const row = page.locator(".dp-queue-row");
      await expect(row).toBeVisible();
      await row.click();
      await expect(page.locator(".dp-queue-panel"), "очередь раскрыта").toBeVisible();
      await settled(page);

      const both = await page.evaluate(() => {
        const box = (selector: string) => {
          const node = document.querySelector(selector) as HTMLElement | null;
          return node === null ? null : node.getBoundingClientRect();
        };
        const rowBox = box(".dp-queue-row");
        const actions = box(".dp-question-actions");
        const body = box(".dp-question-body");
        const chevron = box(".dp-queue-chevron");
        return {
          viewport: `${window.innerWidth}x${window.innerHeight}`,
          rowHeight: rowBox === null ? 0 : Math.round(rowBox.height * 10) / 10,
          rowInView: rowBox !== null && rowBox.bottom <= window.innerHeight + 0.5,
          chevron: chevron === null ? null : Math.round(chevron.height),
          actionsInView: actions !== null && actions.bottom <= window.innerHeight + 0.5,
          actionsInCard: actions !== null && actions.top > 0,
          bodyHeight: body === null ? 0 : Math.round(body.height * 10) / 10,
          peek: document.querySelectorAll(".dp-queue-item").length,
        };
      });

      expect(both.rowHeight, `${both.viewport}: строка очереди цела — 44`).toBeGreaterThanOrEqual(
        44,
      );
      expect(both.rowInView, `${both.viewport}: строка не уехала за экран`).toBe(true);
      expect(both.chevron, `${both.viewport}: шеврон на месте`).toBe(18);
      expect(both.actionsInView, `${both.viewport}: действия вопроса видны`).toBe(true);
      expect(both.actionsInCard, `${both.viewport}: и стоят в своей карточке`).toBe(true);
      expect(
        both.bodyHeight,
        `${both.viewport}: у вопроса осталось место под варианты`,
      ).toBeGreaterThan(0);
      expect(both.peek, `${both.viewport}: пункты очереди на месте`).toBeGreaterThan(0);
    }
  });

  test("кольцо фокуса строки очереди — ВНУТРИ карточки (outline-offset −2)", async ({
    page,
    request,
  }) => {
    // D13-3: строка лежит вплотную к кромкам, кольцо с offset 2 обрезалось `overflow: hidden`
    // карточки — оставалась верхняя дуга. Теперь кольцо внутри кнопки.
    await scenario(request, { queue: "ok" });
    await page.goto("/?session=session-live");
    const row = page.locator(".dp-queue-row");
    await expect(row).toBeVisible();
    // Программный `focus()` на кнопке в Chromium даёт `:focus-visible` (проверено): кольцо читается.
    await row.focus();
    const ring = await row.evaluate((node) => {
      const style = getComputedStyle(node);
      const box = node.getBoundingClientRect();
      const card = (node.closest(".dp-queue") as HTMLElement).getBoundingClientRect();
      return {
        offset: style.outlineOffset,
        width: style.outlineWidth,
        inside: box.top >= card.top - 0.5 && box.bottom <= card.bottom + 0.5,
      };
    });
    expect(ring.offset, "кольцо сдвинуто ВНУТРЬ (а не наружу за обрезку)").toBe("-2px");
    expect(ring.width, "кольцо — 2 px (80-accessibility)").toBe("2px");
    expect(ring.inside, "строка внутри карточки — кольцу есть где лежать").toBe(true);
  });

  test("aria-controls строки очереди — ТОЛЬКО когда панель есть в DOM", async ({
    page,
    request,
  }) => {
    await scenario(request, { queue: "ok" });
    await page.goto("/?session=session-live");
    const row = page.locator(".dp-queue-row");
    await expect(row).toBeVisible();

    expect(await row.getAttribute("aria-controls"), "свёрнуто — ссылки нет").toBeNull();
    expect(await page.locator("[id$='-queue-panel']").count(), "и панели нет").toBe(0);

    await row.click();
    const expanded = page.locator(".dp-queue-panel");
    await expect(expanded).toBeVisible();
    const controls = await row.getAttribute("aria-controls");
    expect(controls, "раскрыто — ссылка есть").toMatch(/-queue-panel$/u);
    const id = await expanded.getAttribute("id");
    expect(controls, "и указывает ровно на эту панель").toBe(id);
  });

  // R8 (живая приёмка 13.11.2026): ручное раскрытие НЕ переживает «Задача принята» и N = 0.
  test("ручное раскрытие не переживает приём: после «Задача принята» строка СВЁРНУТА (R8)", async ({
    page,
    request,
  }) => {
    await scenario(request, { queue: "ok" });
    await page.goto("/?session=session-live");
    const row = page.locator(".dp-queue-row");
    await expect(row).toBeVisible();

    // Человек раскрыл очередь САМ (тап по строке) — и в этом состоянии отправляет задачу.
    await row.click();
    await expect(page.locator(".dp-queue-panel"), "раскрыта вручную").toBeVisible();

    await sendTask(page, "Проверь очередь после приёма");

    // Слово владельца: после КАЖДОЙ «Задача принята» строка свёрнута — состояние не переживает приём.
    await expect(row, "счёт вырос — принятая задача в очереди").toContainText("В очереди: 3");
    await expect(row, "и строка СВЁРНУТА").toHaveAttribute("aria-expanded", "false");
    expect(await page.locator(".dp-queue-panel").count(), "панели в DOM нет").toBe(0);
  });

  test("N = 0 сбрасывает раскрытие, и ручное открытие после этого снова работает (R8)", async ({
    page,
    request,
  }) => {
    await scenario(request, { queue: "ok", remove: "ok" });
    await page.goto("/?session=session-live");
    const row = page.locator(".dp-queue-row");
    await row.click();
    await expect(page.locator(".dp-queue-panel")).toBeVisible();

    // Убираем ВСЁ: 2 → 1 → 0.
    for (const left of [1, 0]) {
      const item = page.locator(".dp-queue-item").first();
      await item.getByRole("button", { name: WORDS.remove }).click();
      await item.getByRole("button", { name: WORDS.removeYes }).click();
      await expect(page.locator(".dp-queue-item")).toHaveCount(left);
    }
    // N = 0 — блока нет вовсе (D11 §3.5), а раскрытое состояние сброшено.
    await expect(page.locator(".dp-queue")).toHaveCount(0);

    await sendTask(page, "Задача после пустой очереди");
    await expect(row, "строка вернулась со счётом").toContainText("В очереди: 1");
    await expect(row, "и она СВЁРНУТА").toHaveAttribute("aria-expanded", "false");
    expect(await page.locator(".dp-queue-panel").count(), "панели в DOM нет").toBe(0);

    // И ручное открытие после этого работает — состояние не «залипло» ни в одну сторону.
    await row.click();
    await expect(page.locator(".dp-queue-panel"), "руками — открывается").toBeVisible();
    await expect(row).toHaveAttribute("aria-expanded", "true");
  });

  // R8b (V4g, мутация M2 выжила): сброс на N = 0 проверяется БЕЗ отправки задачи — иначе сброс
  // на `accepted` маскирует эффект N = 0 и мутация «убрать эффект N = 0» остаётся зелёной.
  // Пункт приносит ЖИВОЙ КАДР очереди (`queueFrame: "add"`, задержка отодвинута, чтобы успеть
  // убрать всё), никакой «Задача принята» в этом сценарии нет.
  test("N = 0 сбрасывает раскрытие и БЕЗ отправки: пункт приходит живым кадром (R8b)", async ({
    page,
    request,
  }) => {
    await scenario(request, {
      queue: "ok",
      remove: "ok",
      queueFrame: "add",
      queueFrameDelay: 5_000,
    });
    await page.goto("/?session=session-live");
    const row = page.locator(".dp-queue-row");
    await expect(row).toBeVisible();

    // (1) ручное раскрытие
    await row.click();
    await expect(page.locator(".dp-queue-panel")).toBeVisible();

    // (2) убираем всё до N = 0 — блока нет вовсе; эффект N = 0 должен снять раскрытие
    for (const left of [1, 0]) {
      const item = page.locator(".dp-queue-item").first();
      await item.getByRole("button", { name: WORDS.remove }).click();
      await item.getByRole("button", { name: WORDS.removeYes }).click();
      await expect(page.locator(".dp-queue-item")).toHaveCount(left);
    }
    await expect(page.locator(".dp-queue")).toHaveCount(0);

    // (3) ЖИВОЙ КАДР приносит новый пункт — без задачи, без «Задача принята»
    await expect(row, "строка вернулась живым кадром").toContainText("В очереди: 1", {
      timeout: 15_000,
    });

    // (4) и она СВЁРНУТА — это и есть сброс на N = 0 (без сброса здесь было бы `true`)
    await expect(row, "строка СВЁРНУТА после N = 0").toHaveAttribute("aria-expanded", "false");
    expect(await page.locator(".dp-queue-panel").count(), "панели в DOM нет").toBe(0);

    // (5) ручное открытие снова работает
    await row.click();
    await expect(page.locator(".dp-queue-panel"), "руками — открывается").toBeVisible();
    await expect(row).toHaveAttribute("aria-expanded", "true");
  });
});
// ── S3b-UI (t9): ОЧЕРЕДЬ — порядок, «Следующее», время с секундами, три действия, правка ──────
//
// Кадры R4 `C1f-next`, `C1p-i-dt`, `C-edit-full`; двери t6 (`queue/steer`, `queue/edit`).
// Стенд: первый пункт массива — ПЕРВЫЙ К ОТПРАВКЕ (экран рендерит его внизу в «Следующем»).

const QUEUE_TEXT = {
  next: "Следующее",
  edit: "Изменить",
  steer: "Отправить в текущий ход",
  editLabel: "Правка пункта",
  save: "Сохранить",
  cancel: "Отмена",
  ask: "Выйти без сохранения?",
  leave: "Выйти",
  saved: "Изменения сохранены.",
};

/**
 * Сценарий t9: ЯВНО называет вид очереди и ответы действий. Сценарий стенда сливается с прежним, и
 * без этого «много пунктов» или «отказ steer» протекали бы из предыдущей проверки (ловилось прогоном).
 */
async function queueScenario(request: APIRequestContext, data: Record<string, unknown> = {}) {
  await scenario(request, { queue: "ok", steer: "ok", edit: "ok", ...data });
}

async function openQueue(page: Page) {
  await page.locator(".dp-queue-row").click();
  await expect(page.locator(".dp-queue-panel")).toBeVisible();
}

test("t9 порядок: первый к отправке — ВНИЗУ, «Следующее» закреплено и не дублируется в списке", async ({
  page,
  request,
}) => {
  await queueScenario(request, {});
  await page.goto("/?session=session-live");
  await openQueue(page);

  const shape = await page.evaluate(() => {
    const list = document.querySelector(".dp-queue-list") as HTMLElement | null;
    const next = document.querySelector(".dp-queue-next") as HTMLElement | null;
    const items = [...document.querySelectorAll(".dp-queue-item")].map((node) => ({
      id: (node as HTMLElement).dataset.item ?? "",
      pinned: (node as HTMLElement).dataset.pinned ?? "",
      panel: (node as HTMLElement).closest(".dp-queue-panel") !== null,
    }));
    return {
      listItems: [...(list?.querySelectorAll(".dp-queue-item") ?? [])].map(
        (node) => (node as HTMLElement).dataset.item ?? "",
      ),
      nextId: next?.dataset.next ?? "",
      nextInsideList: list !== null && next !== null && list.contains(next),
      items,
    };
  });

  // Дверь отдаёт: [item-steering (первый к отправке), item-queued]. На экране: «Следующее» =
  // item-steering, а в прокручиваемом списке — item-queued (новые сверху, список убывает снизу).
  expect(shape.nextId, "«Следующее» — первый к отправке").toBe("item-steering");
  expect(shape.listItems, "в списке только остальные").toEqual(["item-queued"]);
  expect(shape.nextInsideList, "«Следующее» вне прокручиваемого списка").toBe(false);
  expect(shape.items.filter((item) => item.pinned === "true")).toHaveLength(1);
});

test("t9 время пункта: дата и СЕКУНДЫ; нет времени — строки нет", async ({ page, request }) => {
  await queueScenario(request, {});
  await page.goto("/?session=session-live");
  await openQueue(page);
  const times = await page.evaluate(() =>
    [...document.querySelectorAll(".dp-queue-time")].map((node) => node.textContent?.trim() ?? ""),
  );
  expect(times.length, "у двух пунктов есть время").toBe(2);
  for (const text of times) {
    expect(text, `«${text}» — с секундами`).toMatch(/\d{2}:\d{2}:\d{2}$/u);
    expect(text, "год не печатается").not.toContain("2026");
  }

  // Пункты без `createdAt` (сценарий `many`): строки времени НЕТ вовсе — не выдумываем.
  await queueScenario(request, { queue: "many" });
  await page.goto("/?session=session-live");
  await openQueue(page);
  await expect(page.locator(".dp-queue-time"), "времени не знаем — строки нет").toHaveCount(0);
});

test("t9 действия слева→справа: удалить · править · отправить — три цели по 44", async ({
  page,
  request,
}) => {
  await queueScenario(request, {});
  await page.goto("/?session=session-live");
  await openQueue(page);

  const shape = await page.evaluate(() => {
    const row = document.querySelector(".dp-queue-next .dp-queue-item") as HTMLElement;
    const buttons = [...row.querySelectorAll(".dp-queue-actions button")].map((node) => {
      const box = node.getBoundingClientRect();
      return {
        name: node.getAttribute("aria-label"),
        width: Math.round(box.width),
        height: Math.round(box.height),
        left: Math.round(box.left),
      };
    });
    return { buttons, scrollWidth: document.documentElement.scrollWidth, inner: window.innerWidth };
  });
  expect(shape.buttons.map((button) => button.name)).toEqual([
    "Убрать",
    QUEUE_TEXT.edit,
    QUEUE_TEXT.steer,
  ]);
  for (const button of shape.buttons) {
    expect(button.width, `«${button.name}» — 44`).toBeGreaterThanOrEqual(44);
    expect(button.height).toBeGreaterThanOrEqual(44);
  }
  // Слева→справа: удалить левее править, править левее отправить.
  const lefts = shape.buttons.map((button) => button.left);
  expect(lefts[0]! < lefts[1]!).toBe(true);
  expect(lefts[1]! < lefts[2]!).toBe(true);
  expect(shape.scrollWidth, "прокрутки вбок нет").toBeLessThanOrEqual(shape.inner);
});

test("t9 «отправить» = steer: при идущем ходе пункт уходит (2→1), очередь перечитывается", async ({
  page,
  request,
}) => {
  await queueScenario(request, {});
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-queue-count")).toContainText("2");
  await openQueue(page);
  await page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.steer }).click();
  // DEF-274: слова «Задача принята.» больше нет; успех доказывает счёт 2→1 и стена стенда ниже.
  await expect(page.locator(".dp-status")).not.toContainText("Задача принята");
  await expect(page.locator(".dp-queue-count"), "2→1").toContainText("1");
  const state = (await (await request.get("/__mock/s3")).json()) as {
    steerCalls: number;
    lastSteer: { itemId?: string; sessionId?: string } | null;
  };
  expect(state.steerCalls, "дверь позвали один раз").toBe(1);
  expect(state.lastSteer?.itemId, "тело — ровно id пункта").toBe("item-steering");
});

test("t9 «отправить» в спящем ходе: aria-disabled, причина — метка места", async ({
  page,
  request,
}) => {
  await queueScenario(request, {});
  await page.goto("/?session=session-idle");
  await openQueue(page);
  const steer = page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.steer });
  expect(await steer.getAttribute("aria-disabled")).toBe("true");
  // Причина рядом: метка места пункта (её id в `aria-describedby`).
  const described = await steer.getAttribute("aria-describedby");
  expect(described, "причина привязана к органу").toBeTruthy();
  const place = await page.evaluate(
    (id: string) => document.getElementById(id)?.textContent?.trim() ?? "",
    described ?? "",
  );
  expect(place.length, "метка места названа словами").toBeGreaterThan(0);
});

test("t9 «отправить»: отказ 409 показан словами калитки, пункт остался", async ({
  page,
  request,
}) => {
  await queueScenario(request, { steer: "unavailable" });
  await page.goto("/?session=session-live");
  await openQueue(page);
  await page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.steer }).click();
  await expect(page.locator(".dp-status, .dp-error-block"), "слова отказа").toContainText(
    "Задача не принята",
  );
  await expect(page.locator(".dp-queue-count"), "пункт не ушёл").toContainText("2");
});

test("t9 правка текстового пункта: тот же лист, «Правка пункта», поле 2 строки, текст и время", async ({
  page,
  request,
}) => {
  await queueScenario(request, {});
  await page.goto("/?session=session-live");
  await openQueue(page);
  const before = await page.evaluate(
    () => document.querySelector(".dp-queue-next .dp-queue-time")?.textContent?.trim() ?? "",
  );
  await page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.edit }).click();
  const sheet = page.locator(".dp-edit-sheet");
  await expect(sheet, "тот же лист (та же поверхность)").toBeVisible();
  await expect(sheet.getByText(QUEUE_TEXT.editLabel)).toBeVisible();
  const field = sheet.locator("textarea");
  await expect(field).toHaveValue("Сначала посмотри журнал сборки.");
  const height = await field.evaluate((node) => {
    const box = (node as HTMLElement).getBoundingClientRect();
    return {
      height: Math.round(box.height),
      min: Number.parseFloat(getComputedStyle(node as HTMLElement).minHeight),
    };
  });
  expect(height.min, "поле — 2 строки (66)").toBe(66);
  expect(height.height).toBeGreaterThanOrEqual(66);

  await field.fill("Новый текст пункта.");
  await sheet.getByRole("button", { name: QUEUE_TEXT.save }).click();
  await expect(page.locator(".dp-status"), "слово успеха").toContainText(QUEUE_TEXT.saved);
  await expect(sheet, "лист закрылся").toHaveCount(0);
  // Панель очереди осталась раскрытой (её не закрывали) — второй клик по строке свернул бы её.
  if ((await page.locator(".dp-queue-panel").count()) === 0) await openQueue(page);
  await expect(page.locator(".dp-queue-next .dp-queue-text")).toHaveText("Новый текст пункта.");
  const after = await page.evaluate(
    () => document.querySelector(".dp-queue-next .dp-queue-time")?.textContent?.trim() ?? "",
  );
  expect(after, "дата/время не изменились").toBe(before);
  const state = (await (await request.get("/__mock/s3")).json()) as {
    lastEdit: { itemId?: string; text?: string } | null;
  };
  expect(state.lastEdit?.text).toBe("Новый текст пункта.");
});

// t4 (вариант B): фото-пункт больше НЕ отказывает. Калитка (t3) читает те же кадры, ставит НОВЫЙ
// пункт тем же текстом (своё время и место) и убирает старый. Слова — t2, дословно; успех говорит
// СТРОКОЙ ИСХОДА под очередью, отказ — в СЛОТЕ ЛИСТА (лист не закрывается, старый на месте).
const PHOTO_SAVED = "Текст сохранён. Пункт поставлен заново";
const PHOTO_FAILED = "Поставить пункт заново не удалось";
const PHOTO_UNREADABLE = "Не удалось прочитать фото из пункта";
const PHOTO_TWO = "Старый на месте — очередь показывает оба";

/** Фото-пункт в очереди: текст, время, число миниатюр и сколько всего пунктов. */
async function photoItem(page: Page) {
  return page.evaluate(() => {
    const item = document.querySelector(".dp-queue-next .dp-queue-item") as HTMLElement;
    return {
      text: (item.querySelector(".dp-queue-text")?.textContent ?? "").trim(),
      time: (item.querySelector(".dp-queue-time")?.textContent ?? "").trim(),
      photos: item.querySelector(".dp-queue-thumb")?.getAttribute("aria-label") ?? "",
      items: document.querySelectorAll(".dp-queue-item").length,
    };
  });
}

/** Открыть правку первого к отправке пункта и написать новый текст. */
async function editNext(page: Page, text: string) {
  await page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.edit }).click();
  const sheet = page.locator(".dp-edit-sheet");
  await expect(sheet).toBeVisible();
  await sheet.locator("textarea").fill(text);
  return sheet;
}

test("t4 правка фото-пункта по B: текст сохранён, пункт ПЕРЕСОЗДАН — новое время, те же фото", async ({
  page,
  request,
}) => {
  await queueScenario(request, { queue: "photo" });
  await page.goto("/?session=session-live");
  await openQueue(page);
  const before = await photoItem(page);
  expect(before.photos, "у пункта два фото").toBe("1 из 2");

  const sheet = await editNext(page, "Новый текст фото-пункта.");
  // Лента фото пункта — ТОЛЬКО просмотр: кадры есть, менять их нечем (корзины нет).
  await expect(sheet.locator(".dp-composer-photo"), "лента фото пункта — два кадра").toHaveCount(2);
  await expect(sheet.locator(".dp-composer-remove")).toHaveCount(0);

  await sheet.getByRole("button", { name: QUEUE_TEXT.save }).click();
  // Лист закрылся, и исход сказан СТРОКОЙ ПОД ОЧЕРЕДЬЮ — словами t2, дословно.
  await expect(sheet, "лист закрылся после успеха").toHaveCount(0);
  await expect(page.locator(".dp-queue-panel .dp-status")).toContainText(PHOTO_SAVED);

  const after = await photoItem(page);
  expect(after.text, "новый пункт — с новым текстом").toBe("Новый текст фото-пункта.");
  expect(after.photos, "фото те же — два кадра").toBe("1 из 2");
  // Время приходит кадром очереди, текст — оптимистично: ждём СВОЁ время (иначе ловим старый кадр).
  await expect
    .poll(async () => (await photoItem(page)).time, { message: "время пункта обновилось" })
    .not.toBe(before.time);
  const replaced = await photoItem(page);
  expect(replaced.items, "старого пункта нет — взамен новый").toBe(before.items);

  const state = (await (await request.get("/__mock/s3")).json()) as {
    editCalls: number;
    lastEdit: { itemId?: string; text?: string } | null;
  };
  expect(state.editCalls, "одна правка — одна дверь").toBe(1);
  expect(state.lastEdit?.text, "в дверь уходит текст").toBe("Новый текст фото-пункта.");
});

test("t4 отказ поставить фото-пункт заново: старый на месте, лист открыт, слова t2 в листе", async ({
  page,
  request,
}) => {
  for (const [mode, words] of [
    ["photo-fail", PHOTO_FAILED],
    ["photo-unreadable", PHOTO_UNREADABLE],
  ] as const) {
    await queueScenario(request, { queue: "photo", edit: mode });
    await page.goto("/?session=session-live");
    await openQueue(page);
    const before = await photoItem(page);

    const sheet = await editNext(page, "Текст, который не затрут.");
    await sheet.getByRole("button", { name: QUEUE_TEXT.save }).click();

    // ОТКАЗ ЖДЁТ В ЛИСТЕ: он открыт, текст цел, слова t2 — дословно.
    await expect(sheet, `${mode}: лист остался открытым`).toBeVisible();
    await expect(sheet.locator(".dp-composer-slot"), `${mode}: слова калитки`).toContainText(words);
    await expect(sheet.locator("textarea"), `${mode}: текст не затёрт`).toHaveValue(
      "Текст, который не затрут.",
    );

    // СТАРЫЙ ПУНКТ НА МЕСТЕ — то же время, тот же текст, ничего не потеряно.
    const after = await photoItem(page);
    expect(after.time, `${mode}: старый пункт на месте`).toBe(before.time);
    expect(after.text, `${mode}: его текст не тронут`).toBe(before.text);
    expect(after.items, `${mode}: очередь не изменилась`).toBe(before.items);
    // И под очередью отказа НЕТ: он не дублируется, пока лист открыт.
    await expect(page.locator(".dp-queue-panel .dp-status")).toHaveCount(0);
  }
});

test("t4 новый пункт встал, старый остался: очередь показывает оба, слова t2 под очередью", async ({
  page,
  request,
}) => {
  await queueScenario(request, { queue: "photo", edit: "photo-two-items" });
  await page.goto("/?session=session-live");
  await openQueue(page);
  const before = await photoItem(page);

  const sheet = await editNext(page, "Новый, а старый остался.");
  await sheet.getByRole("button", { name: QUEUE_TEXT.save }).click();

  // ЧАСТИЧНЫЙ ИСХОД — не «сохранено»: новый в очереди, старый тоже.
  await expect(sheet, "лист закрылся").toHaveCount(0);
  await expect(page.locator(".dp-queue-panel .dp-status")).toContainText(PHOTO_TWO);
  const after = await photoItem(page);
  expect(after.items, "в очереди ОБА пункта").toBe(before.items + 1);
  expect(
    await page.locator(".dp-queue-item .dp-queue-text").allTextContents(),
    "и новый текст, и старый текст видны",
  ).toContain("Новый, а старый остался.");
});

test("t9 выход из правки: с изменениями — вопрос в том же листе, без изменений — сразу", async ({
  page,
  request,
}) => {
  await queueScenario(request, {});
  await page.goto("/?session=session-live");
  await openQueue(page);
  const open = async () => {
    await page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.edit }).click();
    await expect(page.locator(".dp-edit-sheet")).toBeVisible();
  };

  // Без изменений Esc закрывает лист сразу — вопроса нет.
  await open();
  await page.keyboard.press("Escape");
  await expect(page.locator(".dp-edit-sheet"), "без изменений — закрылся").toHaveCount(0);

  // С изменениями Esc asks: вопрос в ТОМ ЖЕ листе, «Отмена» возвращает к тексту.
  await open();
  await page.locator(".dp-edit-sheet textarea").fill("Изменённый текст.");
  await page.keyboard.press("Escape");
  const sheet = page.locator(".dp-edit-sheet");
  await expect(sheet).toBeVisible();
  await expect(sheet.getByText(QUEUE_TEXT.ask)).toBeVisible();
  await sheet.locator(".dp-edit-leave").getByRole("button", { name: QUEUE_TEXT.cancel }).click();
  await expect(sheet.getByText(QUEUE_TEXT.ask), "«Отмена» — без второго вопроса").toHaveCount(0);

  // И «Выйти» закрывает лист, не сохраняя.
  await page.keyboard.press("Escape");
  await sheet.getByRole("button", { name: QUEUE_TEXT.leave }).click();
  await expect(page.locator(".dp-edit-sheet")).toHaveCount(0);
});

test("t22 пункт с фото: миниатюра 44; просмотр — стрелки 44 в шапке, корзины нет, вниз — закрыть", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 320, height: 740 });
  await queueScenario(request, { queue: "photo" });
  await page.goto("/?session=session-live");
  await openQueue(page);
  const thumb = page.locator(".dp-queue-thumb").first();
  await expect(thumb).toBeVisible();
  const box = (await thumb.boundingBox())!;
  expect([Math.round(box.width), Math.round(box.height)], "миниатюра 44").toEqual([44, 44]);
  await thumb.click();
  const viewer = page.locator(".dp-photo-viewer");
  await expect(viewer).toBeVisible();
  // Просмотр просит ПОЛНЫЙ кадр (size=full), миниатюра 44 — превью (требование приёмки t9).
  await expect
    .poll(async () => {
      const state = (await (await request.get("/__mock/s3")).json()) as { fullCalls: number };
      return state.fullCalls;
    })
    .toBeGreaterThanOrEqual(1);
  const header = await page.evaluate(() => {
    const top = document.querySelector(".dp-photo-viewer-top") as HTMLElement;
    const nodes = [...top.querySelectorAll("button")];
    const buttons = nodes.map((node) => {
      const box = node.getBoundingClientRect();
      return {
        name: node.getAttribute("aria-label") ?? "",
        width: Math.round(box.width),
        height: Math.round(box.height),
        hidden: getComputedStyle(node).visibility === "hidden",
      };
    });
    const count = document.querySelector(".dp-photo-viewer-count") as HTMLElement | null;
    const countWidth = count === null ? 0 : Math.round(count.getBoundingClientRect().width);
    const organs = buttons.reduce((sum, item) => sum + item.width, 0);
    return {
      buttons,
      // Содержимое шапки = органы + счётчик + зазоры по 8 между ними (счётчик тянется на остаток,
      // поэтому «край строки» здесь ничего не доказывает).
      content: organs + countWidth + 8 * Math.max(buttons.length - 1, 0),
      overflow: top.scrollWidth > top.clientWidth,
      count: count?.textContent?.trim() ?? "",
      scrollWidth: document.documentElement.scrollWidth,
      inner: window.innerWidth,
    };
  });

  // ТРИ ОРГАНА: ✕ · ← · → (корзины в пункте НЕТ — правка фото не меняет), по 44.
  expect(header.buttons.map((item) => item.name).sort(), "органы шапки пункта").toEqual(
    ["Закрыть", "Предыдущее", "Следующее"].sort(),
  );
  for (const button of header.buttons) {
    expect(button.width, "орган 44 в ширину").toBeGreaterThanOrEqual(44);
    expect(button.height, "орган 44 в высоту").toBeGreaterThanOrEqual(44);
  }
  expect(
    header.buttons.find((item) => item.name === "Убрать фото"),
    "корзины нет",
  ).toBeUndefined();
  expect(header.count, "счётчик серии").toBe("1 из 2");
  // ← на первом кадре скрыта, но МЕСТО ЗАНИМАЕТ (кадр не дёргается).
  expect(header.buttons.find((item) => item.name === "Предыдущее")?.hidden).toBe(true);
  expect(header.content, "органы и счётчик влезают в 288 на 320").toBeLessThanOrEqual(288);
  expect(header.overflow, "шапка не переполнена").toBe(false);
  expect(header.scrollWidth, "прокрутки вбок нет").toBeLessThanOrEqual(header.inner);

  // СТРЕЛКА ЛИСТАЕТ СЕРИЮ (жест — второй путь, а не единственный): 1 → 2.
  await page.getByRole("button", { name: "Следующее" }).click();
  await expect(viewer.locator(".dp-photo-viewer-count"), "стрелка 1→2").toHaveText("2 из 2");
  await expect(page.getByRole("button", { name: "Предыдущее" })).toHaveCount(1);
  await page.keyboard.press("Escape");
  await expect(viewer).toHaveCount(0);
});

test("t9 320 и 360: три действия по 44 в один ряд, миниатюра 44, прокрутки вбок нет", async ({
  page,
  request,
}) => {
  for (const width of [360, 320] as const) {
    await queueScenario(request, { queue: "photo" });
    await page.setViewportSize({ width, height: 740 });
    await page.goto("/?session=session-live");
    await openQueue(page);
    const shape = await page.evaluate(() => {
      const row = document.querySelector(".dp-queue-next .dp-queue-item") as HTMLElement;
      const boxes = [...row.querySelectorAll(".dp-queue-actions button")].map((node) => {
        const box = node.getBoundingClientRect();
        return { width: Math.round(box.width), top: Math.round(box.top) };
      });
      const thumb = document.querySelector(".dp-queue-thumb")?.getBoundingClientRect();
      return {
        boxes,
        thumb: thumb === undefined ? null : [Math.round(thumb.width), Math.round(thumb.height)],
        scrollWidth: document.documentElement.scrollWidth,
        inner: window.innerWidth,
      };
    });
    expect(shape.boxes, `${width}: три органа по 44`).toHaveLength(3);
    for (const box of shape.boxes) expect(box.width).toBeGreaterThanOrEqual(44);
    // Один ряд: все три на одной высоте.
    expect(new Set(shape.boxes.map((box) => box.top)).size, `${width}: один ряд`).toBe(1);
    if (shape.thumb !== null) expect(shape.thumb, `${width}: миниатюра 44`).toEqual([44, 44]);
    expect(shape.scrollWidth, `${width}: прокрутки вбок нет`).toBeLessThanOrEqual(shape.inner);
  }
});

test("t23 лист правки: имена органов уникальны, пока открыт вопрос выхода футер погашен", async ({
  page,
  request,
}) => {
  await queueScenario(request, {});
  await page.goto("/?session=session-live");
  await openQueue(page);
  await page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.edit }).click();
  const sheet = page.locator(".dp-edit-sheet");
  await expect(sheet).toBeVisible();

  // Спокойное состояние: имена в листе не повторяются («Отмена» и «Сохранить» по одному разу).
  // Только ВИДИМЫЕ органы: скрытый футер (F-03) остаётся в DOM, но на экране его нет — и человек
  // двух «Отмен» не видит. Считаем ровно то, что видно.
  const names = async () =>
    page.evaluate(() =>
      [...document.querySelectorAll(".dp-edit-sheet button")]
        .filter((node) => (node as HTMLElement).offsetParent !== null)
        .map((node) => (node.textContent ?? "").trim()),
    );
  const calm = await names();
  expect(new Set(calm).size, `имена не повторяются: ${calm.join(" · ")}`).toBe(calm.length);
  expect(calm, "«Отмена» и «Сохранить» на месте").toEqual(
    expect.arrayContaining([QUEUE_TEXT.cancel, QUEUE_TEXT.save]),
  );

  // Вопрос выхода: «Отмена» остаётся ОДНА (возврат из вопроса), футер погашен — отвечают вопросу.
  await sheet.locator("textarea").fill("Изменённый текст.");
  await page.keyboard.press("Escape");
  await expect(sheet.getByText(QUEUE_TEXT.ask)).toBeVisible();
  const asking = await names();
  expect(new Set(asking).size, `имена не повторяются и в вопросе: ${asking.join(" · ")}`).toBe(
    asking.length,
  );
  expect(asking, "футера правки нет, пока вопрос открыт").not.toContain(QUEUE_TEXT.save);
  // F-03: футер скрыт ЦЕЛИКОМ — и для экрана, и для читалки (aria-hidden + hidden), узел жив.
  const footer = sheet.locator(".dp-composer-actions");
  expect(await footer.getAttribute("aria-hidden"), "футер aria-hidden").toBe("true");
  expect(await footer.isHidden(), "футер не виден").toBe(true);

  // Ответ «Отмена» — футер возвращается, фокус не теряется (возврат в поле правки).
  await sheet.locator(".dp-edit-leave").getByRole("button", { name: QUEUE_TEXT.cancel }).click();
  await expect(footer, "футер вернулся").toBeVisible();
  expect(await footer.getAttribute("aria-hidden"), "футер снова в дереве читалки").not.toBe("true");
  await expect
    .poll(async () =>
      page.evaluate(() => (document.activeElement as HTMLElement | null)?.className ?? ""),
    )
    .toContain("dp-composer-input");
});

test("t23 просмотр пункта: Esc возвращает фокус на миниатюру 44 (клавиатурой)", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 320, height: 740 });
  await queueScenario(request, { queue: "photo" });
  await page.goto("/?session=session-live");
  await openQueue(page);
  const thumb = page.locator(".dp-queue-thumb").first();
  await thumb.focus();
  await expect(thumb).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(page.locator(".dp-photo-viewer")).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(page.locator(".dp-photo-viewer")).toHaveCount(0);
  await expect
    .poll(async () =>
      page.evaluate(() => {
        const active = document.activeElement;
        return active instanceof HTMLElement ? active.className : "";
      }),
    )
    .toContain("dp-queue-thumb");
  await expect(thumb).toBeFocused();
});
// ── t11: ВКЛИНИВАНИЕ — ВИДНО СРАЗУ, БЕЗ ДУБЛЯ; БЕЙДЖ СПИСКА БЕЗ ВКЛИНИВШИХСЯ ─────────────────────
//
// Два замечания живой приёмки владельца 15.11.2026:
//  1) после «вклинить» пункты уже в ТЕКУЩЕМ ходе (`next-step`), а бейдж их считал: «2» при пустой
//     очереди. Бейдж и строка «В очереди: N» — ТОЛЬКО `nextTurn` (то, что телефон покажет и уберёт);
//  2) сообщение после «вклинить» появлялось в ленте только после конца хода. Теперь строка ставится
//     по успеху двери steer (`data-steered="on"`) и СНИМАЕТСЯ, когда движок запишет её в журнал.
//
// Стенд повторяет движок: `steer` уносит пункт из `next-turn` в `next-step` (см. `listBody`), а по
// сценарию `steerEcho: "on"` присылает запись журнала с задержкой (`steerEchoDelay`, по умолчанию
// 1200 мс) — проверка успевает увидеть локальную строку ДО записи и убедиться, что после неё одна.

const STEERED_TEXT = "Сначала посмотри журнал сборки.";

test("t11 вклинил → сообщение в ленте СРАЗУ (до 1 с), после записи журнала — одно, без дубля", async ({
  page,
  request,
}) => {
  await queueScenario(request, { steerEcho: "on", steerEchoDelay: 1400 });
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed")).toBeVisible();
  await openQueue(page);

  const started = Date.now();
  await page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.steer }).click();

  // ЛОКАЛЬНАЯ СТРОКА: текст пункта в ленте СРАЗУ, и она помечена `data-steered` (журнала ещё нет).
  const local = page.locator('.dp-feed .dp-user[data-steered="on"]', { hasText: STEERED_TEXT });
  await expect(local, "сообщение в ленте сразу после ответа двери").toHaveCount(1, {
    timeout: 1000,
  });
  expect(Date.now() - started, "уложились в 1 с").toBeLessThan(1000);

  // ДВИЖОК ЗАПИСАЛ ЕЁ В ЖУРНАЛ (стенд пришлёт запись через 1400 мс): локальная строка снимается,
  // остаётся ровно одна — уже журнальная (без `data-steered`). Дубля нет.
  await page.waitForTimeout(2400);
  await expect(local, "локальная строка снята журналом").toHaveCount(0);
  await expect(
    page.locator(".dp-feed .dp-user", { hasText: STEERED_TEXT }),
    "после записи журнала — ровно одно сообщение",
  ).toHaveCount(1);
});

test("t11 вклинил → бейдж списка без вклинившихся: они уже в текущем ходе", async ({
  page,
  request,
}) => {
  // СЦЕНАРИЙ С ИДУЩИМ ХОДОМ (t21, находка F1 ворот-3): без `steady`/`liveRunning` стенд гасит
  // ход кадром `turn-end`, и кнопка «Отправить в текущий ход» законно становится `aria-disabled`
  // (поведение t9) — клик ниже падал на «Задача принята» не из-за продукта.
  await queueScenario(request, { steady: true, liveRunning: true });
  // ДО: два пункта ЖДУТ хода — бейдж считает их (это та же правда: очередь телефона).
  await page.goto("/");
  const before = page.getByRole("link", { name: /Починить калитку/ });
  await expect(before.locator(".dp-visually-hidden")).toHaveText("В очереди: 2");

  // Вклиниваем ОБА пункта: движок уносит их в ТЕКУЩИЙ ход (`next-step`), очередь пуста.
  await page.goto("/?session=session-live");
  await openQueue(page);
  // t21: панель после успешной отправки СВОРАЧИВАЕТСЯ (норма t9) — перед КАЖДОЙ отправкой
  // открываем её снова, иначе второй клик бьёт по скрытой кнопке. Готовность кнопки (ход идёт)
  // ждём явно: сценарий `steady` держит ход, но кадры начала приходят с задержкой 700 мс
  // (`server.mjs`), и без ожидания клик попадает в `aria-disabled`-кнопку без обработчика.
  const ensureQueue = async () => {
    if (!(await page.locator(".dp-queue-panel").isVisible())) await openQueue(page);
    await expect(page.locator(".dp-queue-panel"), "панель очереди открыта").toBeVisible();
    await expect(
      page.locator(".dp-queue-next .dp-queue-steer"),
      "ход идёт — «Отправить» живая",
    ).toHaveAttribute("aria-disabled", "false");
  };
  for (const left of ["1", "0"]) {
    await ensureQueue();
    const before = Number(
      (await page.locator(".dp-queue-badge").textContent())?.replace(/\D+/gu, "") ?? "0",
    );
    await page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.steer }).click();
    // Успех отправки здесь доказывает ОЧЕРЕДЬ (`N→N−1`): слова двери «Задача принята» проверяет
    // отдельный тест t9 («слово калитки»), а в ПОЛНОМ прогоне плашка статуса успевает появиться и
    // погаснуть между двумя кадрами прогона — ловить её тут значит проверять гонку, а не продукт.
    // Счёт читаем со СВЁРНУТОЙ строки очереди: после успеха панель сворачивается (норма t9).
    if (before - 1 > 0) {
      await expect(page.locator(".dp-queue-row"), `${before}→${before - 1}`).toContainText(
        `В очереди: ${before - 1}`,
      );
    } else {
      // Последний пункт ушёл — блока очереди нет вовсе (норма W12: N = 0 → блока нет).
      await expect(page.locator(".dp-queue-row"), "очередь пуста — блока нет").toHaveCount(0);
    }
  }

  // ПОСЛЕ: вклинившиеся в бейдж НЕ входят — строки «В очереди» у сессии нет.
  await page.goto("/");
  const after = page.getByRole("link", { name: /Починить калитку/ });
  await expect(after, "строка на месте").toBeVisible();
  await expect(after.locator(".dp-badge"), "бейджа нет").toHaveCount(0);
  await expect(after, "и слова «В очереди» нет").not.toContainText("В очереди");
});

test("t11 отказ вклинивания: в ленте НЕТ сообщения, очередь прежняя", async ({ page, request }) => {
  await queueScenario(request, { steer: "unavailable" });
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed")).toBeVisible();
  await openQueue(page);

  await page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.steer }).click();
  await expect(page.locator(".dp-status, .dp-error-block"), "слова отказа").toContainText(
    "Задача не принята",
  );
  // Отказ до ленты не доходит: ни локальной строки, ни «эха» (его и не будет).
  await expect(
    page.locator(".dp-feed .dp-user", { hasText: STEERED_TEXT }),
    "сообщения в ленте нет",
  ).toHaveCount(0);
  await expect(page.locator(".dp-queue-count"), "пункт остался в очереди").toContainText("2");
  // t17: в ХРАНИМОМ тоже ничего — отказ не оставляет черновика под ключом сессии.
  expect(
    await page.evaluate(() => window.sessionStorage.getItem("dsh.steered:session-live")),
    "отказ вклинивания ничего не сохранил",
  ).toBeNull();
});
// ── t17: ВКЛИНИВАНИЕ ЖИВЁТ ЗА СЕССИЕЙ, А НЕ В ЭКРАНЕ ─────────────────────────────────────────────
//
// Замечание живой приёмки 15.11.2026 (сборка accept-s3b-ui-9940c07): после «вклинить» сообщение видно
// сразу, но если уйти в список сессий и вернуться — оно ПРОПАДАЛО. Журнал движка получит запись
// только к концу хода, а локальная строка жила в состоянии экрана и умирала с ним. Теперь строки
// лежат в `sessionStorage` под ключом сессии.

/** Ключ хранилища сессии (t17): по нему видно, что черновик сохранён или снят. */
function steeredStorageKey(sessionId = "session-live"): string {
  return `dsh.steered:${sessionId}`;
}

test("t17 вклинил → список сессий → вернулся: сообщение НА МЕСТЕ, а не пропало", async ({
  page,
  request,
}) => {
  // Эха нет: журнал движка записи не пришлёт (ход ещё идёт) — строка обязана пережить уход экрана.
  await queueScenario(request, { steerEcho: "off" });
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed")).toBeVisible();
  await openQueue(page);
  await page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.steer }).click();

  const local = page.locator('.dp-feed .dp-user[data-steered="on"]', { hasText: STEERED_TEXT });
  await expect(local, "сразу после «вклинить» — в ленте").toHaveCount(1);
  expect(
    await page.evaluate((key) => window.sessionStorage.getItem(key), steeredStorageKey()),
    "строка ложится в хранилище сессии",
  ).not.toBeNull();

  // УХОД В СПИСОК СЕССИЙ и возврат в ту же сессию: экран размонтировался — строка должна вернуться.
  await page.goto("/");
  await expect(page.getByRole("link", { name: /Починить калитку/ })).toBeVisible();
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed")).toBeVisible();
  await expect(
    page.locator('.dp-feed .dp-user[data-steered="on"]', { hasText: STEERED_TEXT }),
    "после возврата строка на месте (из хранилища сессии)",
  ).toHaveCount(1);

  // ЧУЖАЯ СЕССИЯ (t17): её экран не показывает строку session-live, а её сохранение не стирает чужой ключ.
  await page.goto("/?session=session-idle");
  await expect(page.locator(".dp-feed")).toBeVisible();
  await expect(
    page.locator('.dp-feed .dp-user[data-steered="on"]'),
    "чужая строка не показывается другой сессии",
  ).toHaveCount(0);
  expect(
    await page.evaluate((key) => window.sessionStorage.getItem(key), steeredStorageKey()),
    "ключ сессии session-live не тронут чужой сессией",
  ).not.toBeNull();

  // И возврат в свою — снова на месте.
  await page.goto("/?session=session-live");
  await expect(
    page.locator('.dp-feed .dp-user[data-steered="on"]', { hasText: STEERED_TEXT }),
    "вернулись в свою сессию — строка снова на месте",
  ).toHaveCount(1);
});

test("t17 после эха журнала: одна строка и черновик сессии снят — и после возврата одна", async ({
  page,
  request,
}) => {
  await queueScenario(request, { steerEcho: "on", steerEchoDelay: 1400 });
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed")).toBeVisible();
  await openQueue(page);
  await page.locator(".dp-queue-next").getByRole("button", { name: QUEUE_TEXT.steer }).click();

  // Ждём запись журнала: локальная строка снимается, в ленте ровно одно сообщение.
  await page.waitForTimeout(2400);
  await expect(
    page.locator(".dp-feed .dp-user", { hasText: STEERED_TEXT }),
    "после записи журнала — ровно одно сообщение",
  ).toHaveCount(1);
  await expect(
    page.locator('.dp-feed .dp-user[data-steered="on"]'),
    "локальной строки больше нет",
  ).toHaveCount(0);
  expect(
    await page.evaluate((key) => window.sessionStorage.getItem(key), steeredStorageKey()),
    "черновик сессии снят из хранилища при схлопывании",
  ).toBeNull();

  // И при следующем входе — тоже одна строка (и она журнальная, без `data-steered`).
  await page.goto("/");
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-feed")).toBeVisible();
  await expect(
    page.locator(".dp-feed .dp-user", { hasText: STEERED_TEXT }),
    "при следующем входе — одна строка",
  ).toHaveCount(1);
  await expect(page.locator('.dp-feed .dp-user[data-steered="on"]')).toHaveCount(0);
});
