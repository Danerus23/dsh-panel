import { expect, test } from "@playwright/test";

// Сессия и живой поток: лента, черновик → готовый ответ ровно один раз, «раньше», возврат
// с фокусом на строку, пустая сессия, неоткрывшаяся сессия.
// Полоса/лист ввода: свёрнутый лист в потоке, поле — в поднятом (S3e, карточка 32a О-3).
function bar(page: import("@playwright/test").Page) {
  return page.locator(".dp-bottom");
}

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
  });
});

test("лента: человек, агент, инструмент; черновик заменяется готовым ответом", async ({ page }) => {
  await page.goto("/");
  await page.getByRole("link", { name: /Починить калитку/ }).click();

  await expect(page).toHaveURL(/session=session-live/);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Починить калитку");
  await expect(page.getByText("Проверь сборку и скажи, что упало.")).toBeVisible();
  // DEF-276: ход — ОДИН блок с шапкой; вызовы — сгруппированная строка ВНУТРИ свёртки.
  await expect(page.locator(".dp-turn-block")).toHaveCount(1);
  await expect(page.locator(".dp-turn-sum")).toContainText("Ход 1");
  await page.locator(".dp-turn-sum").click();
  await expect(page.locator(".dp-tg-name")).toContainText("dotnet test ×1");
  await expect(page.locator(".dp-tg-state")).toHaveText("готово");

  // Черновик — одна строка, дописывается; готовый ответ снимает его (не две копии).
  await expect(page.locator(".dp-draft")).toHaveCount(1);
  await expect(page.locator(".dp-draft")).toContainText("Сейчас проверю");
  await expect(page.locator(".dp-draft")).toHaveCount(0, { timeout: 10_000 });
  await expect(page.getByText("Сейчас проверю логи.")).toHaveCount(1);
});

test("«К списку» возвращает и ставит фокус на ту же строку", async ({ page }) => {
  await page.goto("/");
  const row = page.getByRole("link", { name: /Починить калитку/ });
  await row.click();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Починить калитку");
  // Возврат к списку — кнопка-иконка в липкой шапке (R2), не текстовая строка-ссылка.
  await page.getByRole("button", { name: "К списку сессий" }).click();
  await expect(page.getByRole("heading", { name: "Сессии" })).toBeVisible();
  await expect(row).toBeFocused();
});

test("«раньше» догружается САМО при прокрутке вверх (кнопки нет), лента не прыгает", async ({
  page,
}) => {
  // Окно ЗАВЕДОМО ниже ленты с большим запасом (находка t12 F4): допуск автодописывания
  // 188 px делал «верх» и «низ» неразличимыми — при 640 высоты у снимка в 5 строк оставалось
  // 14 px прокрутки, экран считал себя внизу и пин добавлял 14 к якорю.
  // W10/R3 (D11 §4.2): вопрос НЕ в потоке и высоту страницы не растит; очередь ВЫКЛЮЧЕНА
  // (`queue: "empty"` — карточки нет), поэтому запас снизу = 52 и высота страницы не зависит
  // от того, что оставил предыдущий файл. Окно 140: прокрутка ~200 — выше допуска 152.
  await page.request.post("/__mock/scenario", {
    data: { older: "ok", question: "none", queue: "empty" },
  });
  // Счётчик старших страниц — состояние стенда: без сброса страница может быть уже «разобрана».
  await page.request.post("/__mock/s3-reset", { data: {} });
  await page.setViewportSize({ width: 360, height: 140 });
  await page.goto("/?session=session-many");
  await expect(page.locator(".dp-feed li").last()).toBeVisible();
  // Стек устоялся (первый ответ очереди меняет запас снизу) — иначе замер якоря спорит с пином,
  // который дёргает страницу в тот же миг (R3: в общем прогоне давало сдвиг на 200 px).
  // t49/DEF-284: запас = ВИДИМАЯ высота стека (низ минус верх верхнего НЕПУСТОГО ребёнка), а не
  // offsetHeight: пустой min-height очереди в запас не входит. Старое ожидание «offsetHeight ==
  // reserve» после t49 стало ложным (125px|55px) — правка названа в отчёте t51.
  await expect
    .poll(async () =>
      page.evaluate(() => {
        const stack = document.querySelector(".dp-bottom") as HTMLElement | null;
        if (stack === null) return "";
        const box = stack.getBoundingClientRect();
        const visible = Array.from(stack.children).find(
          (child) => child.getBoundingClientRect().height > 0,
        );
        const top = visible === undefined ? box.top : visible.getBoundingClientRect().top;
        const reserve = getComputedStyle(document.documentElement)
          .getPropertyValue("--dp-bottom-reserve")
          .trim();
        return `${Math.round(box.bottom - top)}px|${reserve}`;
      }),
    )
    .toMatch(/^(\d+)px\|\1px$/u);

  // Лента обязана быть минимум на две сотни px длиннее окна: меньше — и проверка ничего не проверяет.
  const room = await page.evaluate(
    () => document.documentElement.scrollHeight - window.innerHeight,
  );
  expect(room, "лента заведомо длиннее окна и выше допуска 152").toBeGreaterThanOrEqual(190);
  // D1 §4.2 (11.11.2026): догруз считается ОТ ВЕРХА ЛЕНТЫ, а не от верха документа — ставим
  // ПЕРВУЮ ЗАПИСЬ ЛЕНТЫ к верхнему краю окна (это и есть «дошёл до верха ленты»).
  await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
  const feedDocTop = await page.evaluate(() => {
    const feed = document.querySelector(".dp-feed") as HTMLElement;
    return Math.round(feed.getBoundingClientRect().top + window.scrollY);
  });
  // СНИМОК ДО ВСТАВКИ — В ОДНОМ `evaluate` С ПРОКРУТКОЙ (R4): событие `scroll` браузер шлёт ПОСЛЕ
  // текущей задачи, значит всё, снятое здесь, — состояние ДО догруза. Без этого замер гонялся с
  // вставкой (в прогонах видимая строка была уже сдвинута в момент снимка: `-160 → 40`, △0/△0).
  const before = await page.evaluate((top) => {
    const snap = () => ({
      doc: Math.round(document.documentElement.scrollHeight),
      y: Math.round(window.scrollY),
      top: Math.round(
        (document.querySelector(".dp-feed li") as HTMLElement).getBoundingClientRect().top,
      ),
      text: ((document.querySelector(".dp-feed li") as HTMLElement).textContent ?? "").trim(),
    });
    const pre = snap();
    window.scrollTo(0, top - 40);
    return { pre, post: snap() };
  }, feedDocTop);
  const beforeTop = before.post.top;
  const firstText = before.post.text;

  // Догруз идёт сам: прокрутку больше НЕ трогаем, иначе сбросим якорь собственными руками.
  await expect
    .poll(
      async () =>
        page.evaluate(() => document.body.innerText.includes("Самое первое сообщение человека.")),
      {
        message: "прокрутка вверх догрузила старые сообщения",
        timeout: 10000,
      },
    )
    .toBe(true);

  // Вставка старых НЕ сдвинула то, что человек читал: якорь по первой строке (допуск 1 px, D1 §4.2).
  const after = await page.evaluate(() => ({
    doc: Math.round(document.documentElement.scrollHeight),
    y: Math.round(window.scrollY),
  }));
  const anchor = page.locator(".dp-feed li").filter({ hasText: firstText }).first();
  const afterTop = await anchor.evaluate((node) => Math.round(node.getBoundingClientRect().top));
  // R4: два утверждения — (1) документ ВЫРОС, (2) `scrollY` вырос РОВНО на столько же.
  // Вторая без первой молчала бы: если вставка успела до снимка, обе дельты — нули.
  expect(
    after.doc - before.post.doc,
    `догруз вставил старые: документ вырос на ${after.doc - before.post.doc}`,
  ).toBeGreaterThanOrEqual(100);
  expect(
    Math.abs(after.y - before.post.y - (after.doc - before.post.doc)),
    `△scrollY = △высоты документа: △y=${after.y - before.post.y}, △doc=${after.doc - before.post.doc}`,
  ).toBeLessThanOrEqual(1);
  expect(
    Math.abs(afterTop - beforeTop),
    `видимая строка осталась на месте: ${beforeTop} → ${afterTop}`,
  ).toBeLessThanOrEqual(1);
});

test("отказ догруза «раньше» — тонкая строка и «Повторить», лента не теряется", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", {
    // Карточка вопроса — чтобы страница была заведомо длиннее окна (W12 убрал очередь из потока).
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      older: "fail",
      question: "single",
      questionSession: "session-many",
    },
  });
  await request.post("/__mock/s3-reset", { data: {} });
  await page.goto("/?session=session-many");
  await expect(page.locator(".dp-feed li").last()).toBeVisible();
  const alert = page.getByRole("alert").filter({ hasText: "Раньше показать не удалось" });
  // ВЗВОД подхода: первая строка ленты должна оказаться ниже порога 120 (карточка вопроса держит
  // страницу длинной — на короткой это происходило само). Потом идём к верху ленты.
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.waitForTimeout(250);
  await expect
    .poll(
      async () => {
        await page.evaluate(() => {
          const feed = document.querySelector(".dp-feed") as HTMLElement;
          window.scrollTo(0, feed.getBoundingClientRect().top + window.scrollY - 40);
        });
        return alert.count();
      },
      { message: "отказ догруза показан", timeout: 10000 },
    )
    .toBe(1);
  await expect(alert, "отказ — строкой, а не блоком").toBeVisible();
  const retry = alert.getByRole("button", { name: "Повторить" });
  await expect(retry).toBeVisible();
  const height = await alert.evaluate((node) =>
    Math.round((node as HTMLElement).getBoundingClientRect().height),
  );
  expect(height, "строка тонкая").toBeLessThan(120);
  await expect(page.locator(".dp-feed li").first(), "лента на месте").toBeVisible();

  // Повтор — успех: строка отказа исчезает, старые сообщения пришли.
  await request.post("/__mock/scenario", { data: { older: "ok" } });
  await retry.click();
  await expect(page.getByText("Самое первое сообщение человека.")).toBeVisible();
  await expect(
    page.getByRole("alert").filter({ hasText: "Раньше показать не удалось" }),
  ).toHaveCount(0);
});

test("пустая сессия: поле задачи есть, слов «нельзя» нет", async ({ page }) => {
  await page.goto("/?session=session-empty");
  await expect(page.getByText("Пока пусто")).toBeVisible();
  // S3: у пустой сессии есть путь — поле задачи в полосе (слова `PhoneWebSessionEmpty` правлены t3).
  await expect(page.getByText(/Напишите задачу — ход начнётся с неё/)).toBeVisible();
  await expect(page.getByText(/поставить нельзя/)).toHaveCount(0);
  // Поле задачи — в свёрнутом листе (S3e); кнопка отправки живёт в поднятом и погашена, пока поле пусто.
  await expect(bar(page).locator(".dp-composer textarea")).toBeVisible();
  await bar(page).locator(".dp-composer textarea").click();
  await expect(page.locator(".dp-composer textarea")).toBeVisible();
  await expect(page.getByRole("button", { name: "Отправить задачу" })).toBeDisabled();
});

test("неоткрывшаяся сессия: причина словами и путь назад", async ({ page }) => {
  await page.goto("/?session=session-error");
  await expect(page.getByText("Сессия не открылась")).toBeVisible();
  // Липкая шапка с кнопкой-иконкой есть и у неоткрывшейся сессии (R2).
  await expect(page.getByRole("button", { name: "К списку сессий" })).toBeVisible();
});

test("лента как в мессенджере: своё — справа пузырём ≤85 %, ответ агента — карточкой слева (360, 320, тёмная)", async ({
  browser,
}) => {
  for (const variant of [
    { width: 360, colorScheme: "light" as const },
    { width: 320, colorScheme: "light" as const },
    { width: 320, colorScheme: "dark" as const },
  ]) {
    const context = await browser.newContext({
      viewport: { width: variant.width, height: 720 },
      colorScheme: variant.colorScheme,
    });
    const page = await context.newPage();
    // DEF-276: ответ агента теперь — ГОТОВЫЙ ОТЧЁТ хода (`.dp-turn-report`), а не сырая строка; берём сессию с завершённым ходом.
    await page.goto("/?session=session-feed276");
    await expect(page.locator(".dp-msg.dp-user").first()).toBeVisible();

    const info = await page.evaluate(() => {
      const user = document.querySelector(".dp-msg.dp-user") as HTMLElement;
      const agent = document.querySelector(".dp-turn-report") as HTMLElement;
      const main = document.querySelector(".dp-page") as HTMLElement;
      const style = getComputedStyle(main);
      const ub = user.getBoundingClientRect();
      const ab = agent.getBoundingClientRect();
      const pb = main.getBoundingClientRect();
      const padLeft = Number.parseFloat(style.paddingLeft);
      const padRight = Number.parseFloat(style.paddingRight);
      return {
        userRight: Math.round(ub.right),
        contentRight: Math.round(pb.right - padRight),
        userLeft: Math.round(ub.left),
        contentLeft: Math.round(pb.left + padLeft),
        widthRatio: ub.width / pb.width,
        agentLeft: Math.round(ab.left),
        agentBg: getComputedStyle(agent).backgroundColor,
        userBg: getComputedStyle(user).backgroundColor,
        pageBg: style.backgroundColor,
        radius: getComputedStyle(user).borderTopLeftRadius,
        scrollWidth: document.documentElement.scrollWidth,
        innerWidth: window.innerWidth,
      };
    });

    expect(info.userRight, `${variant.width}: пузырь прижат к правому краю`).toBeLessThanOrEqual(
      info.contentRight + 2,
    );
    expect(info.userLeft, `${variant.width}: слева от пузыря есть воздух`).toBeGreaterThan(
      info.contentLeft + 8,
    );
    expect(info.widthRatio, `${variant.width}: пузырь ≤ 85 %`).toBeLessThanOrEqual(0.86);
    expect(
      info.agentLeft - info.contentLeft,
      `${variant.width}: у агента свой отступ от края ленты`,
    ).toBeGreaterThanOrEqual(8);
    expect(info.agentBg, `${variant.width}: ответ агента — на карточке, а не прозрачный`).not.toBe(
      "rgba(0, 0, 0, 0)",
    );
    expect(info.radius, `${variant.width}: пузырь скруглён`).not.toBe("0px");
    expect(info.scrollWidth, `${variant.width}: без горизонтали`).toBeLessThanOrEqual(
      info.innerWidth,
    );
    await context.close();
  }
});
// ── t14: НИЖНИЙ СТЕК ПРИКЛЕЕН К НИЗУ (замечание владельца 15.11.2026, скрин 17:33) ───────────────
//
// Было: при прокрутке ленты нижняя панель отрывалась от низа и пристыковывалась обратно, когда палец
// отпущен. Причина: врезка снизу считалась из `visualViewport` без разбора — АДРЕСНАЯ СТРОКА Chrome
// (десятки px) поднимала органы, а `useKeyboardInset` пересчитывал её ещё и на `visualViewport.scroll`,
// то есть прямо во время жеста. Теперь врезку даёт только КЛАВИАТУРА (`bottomInset`, порог 120 px).
//
// Настоящий `visualViewport` — read-only, поэтому здесь он подставной (как в `w16-keyboard`): ровно те
// же события `resize`/`scroll`, что шлёт Chrome на телефоне. Живой жест — в пробе `t14-panel.mjs`
// (AVD, CDP touch): низ стека против низа видимой области на каждом отсчёте.

/** Прочитанный низ стека против низа видимой области (Δ = 0 у приклеенного). */
async function stackBottomDelta(page: import("@playwright/test").Page) {
  return page.evaluate(() => {
    const stack = document.querySelector(".dp-bottom");
    if (stack === null) return null;
    const vv = window.visualViewport;
    const visibleBottom = vv ? vv.offsetTop + vv.height : window.innerHeight;
    const rect = stack.getBoundingClientRect();
    const root = getComputedStyle(document.documentElement);
    return {
      stackBottom: Math.round(rect.bottom * 10) / 10,
      visibleBottom: Math.round(visibleBottom * 10) / 10,
      delta: Math.round((visibleBottom - rect.bottom) * 10) / 10,
      innerH: window.innerHeight,
      vvInset: root.getPropertyValue("--dp-vv-inset").trim(),
      kbInset: root.getPropertyValue("--dp-keyboard-inset").trim(),
      keyboard: document.documentElement.getAttribute("data-keyboard"),
    };
  });
}

test("t14 нижний стек приклеен: адресная строка и прокрутка его не двигают, клавиатура — поднимает", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok", question: "none", queue: "ok" },
  });
  // Подставной visualViewport: настоящий read-only, поэтому подменяем свойство окна целиком.
  await page.addInitScript(() => {
    const fake = new EventTarget() as EventTarget & {
      height: number;
      offsetTop: number;
      scale: number;
    };
    fake.height = window.innerHeight;
    fake.offsetTop = 0;
    fake.scale = 1;
    Object.defineProperty(window, "visualViewport", { configurable: true, get: () => fake });
    (window as unknown as { __vv: typeof fake }).__vv = fake;
  });
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-bottom")).toBeVisible();
  await page.waitForTimeout(300);

  const setViewport = async (
    type: "resize" | "scroll",
    patch: { height?: number; offsetTop?: number },
  ) => {
    await page.evaluate(
      ({ kind, data }) => {
        const fake = (
          window as unknown as {
            __vv: { height: number; offsetTop: number; dispatchEvent: (e: Event) => void };
          }
        ).__vv;
        if (data.height !== undefined) fake.height = window.innerHeight - data.height;
        if (data.offsetTop !== undefined) fake.offsetTop = data.offsetTop;
        fake.dispatchEvent(new Event(kind));
      },
      { kind: type, data: patch },
    );
    // DEF-297: своя кривая врезки — 300 мс (клавиатура); адресная строка/scroll — без анимации.
    // Ждём с запасом 400, чтобы и конец кривой, и мгновенные случаи были устоявшимися.
    await page.waitForTimeout(400);
  };

  // Базовая линия: стек приклеен (Δ = 0).
  const base = await stackBottomDelta(page);
  expect(base!.delta, "старт: стек внизу").toBeLessThanOrEqual(1);

  // 1) АДРЕСНАЯ СТРОКА Chrome прячется на прокрутке: `resize` с высотой минус панель (56 px).
  //    ДО ПРАВКИ здесь было Δ = 56 px — панель «отрывалась»; после — стек не двигается.
  await setViewport("resize", { height: 56 });
  const toolbar = await stackBottomDelta(page);
  expect(toolbar!.delta, "адресная строка: стек приклеен").toBeLessThanOrEqual(1);
  expect(toolbar!.vvInset, "врезка адресной строки не уходит в органы").toBe("0px");

  // 2) Прокрутка: те же сдвиги кадром `scroll` (раньше `useKeyboardInset` его слушал) — ни движения.
  await setViewport("scroll", { height: 40 });
  expect((await stackBottomDelta(page))!.delta, "кадр scroll: стек приклеен").toBeLessThanOrEqual(
    1,
  );

  // 3) ЖИВОЙ ЖЕСТ: колесо/жест по ленте (документные события прокрутки) — стек стоит на месте.
  await page.mouse.wheel(0, 400);
  await page.waitForTimeout(200);
  expect(
    (await stackBottomDelta(page))!.delta,
    "после прокрутки колесом: стек приклеен",
  ).toBeLessThanOrEqual(1);

  // 4) КЛАВИАТУРА (сотни px) — стек ОБЯЗАН подняться над ней, как раньше.
  await setViewport("resize", { height: 300 });
  const keyboard = await stackBottomDelta(page);
  expect(keyboard!.keyboard, "признак клавиатуры на корне").toBe("on");
  expect(keyboard!.vvInset, "стек поднят ровно на клавиатуру").toBe("300px");
  expect(keyboard!.stackBottom, "низ стека = верх клавиатуры").toBeCloseTo(
    keyboard!.innerH - 300,
    0,
  );

  // 4б) Поле в листе — тоже над клавиатурой (`--dp-keyboard-inset` живёт, пока лист смонтирован).
  await page.locator(".dp-composer textarea").click();
  await expect(page.locator(".dp-composer")).toBeVisible();
  await page.waitForTimeout(500);
  const composer = await page.evaluate(() => {
    const node = document.querySelector(".dp-composer");
    const root = getComputedStyle(document.documentElement);
    return {
      inset: root.getPropertyValue("--dp-keyboard-inset").trim(),
      bottom: node === null ? null : Math.round(node.getBoundingClientRect().bottom),
      keyboardTop: window.innerHeight - 300,
    };
  });
  expect(composer.inset, "поле поднято ровно на клавиатуру").toBe("300px");
  expect(composer.bottom, "низ поля выше клавиатуры").toBeLessThanOrEqual(
    composer.keyboardTop! + 1,
  );
  await page.locator(".dp-composer textarea").blur();
  // Композер стоит внизу ВСЕГДА (вариант A): Esc его не снимает, он не лист.
  await expect(page.locator(".dp-composer")).toHaveCount(1);

  // 5) Клавиатура закрыта — снова вниз, без «прыжка» и без остатка.
  await setViewport("resize", { height: 0, offsetTop: 0 });
  const back = await stackBottomDelta(page);
  expect(back!.delta, "после клавиатуры: стек снова внизу").toBeLessThanOrEqual(1);
  expect(back!.vvInset, "врезка вернулась к 0").toBe("0px");
  expect(back!.keyboard, "признак клавиатуры снят").toBe("off");
});

// ── DEF-286: вход в АКТИВНУЮ сессию и stick-to-bottom живого потока ──────────────
// Находка живой приёмки 13.12 ~22:3x: при входе в сессию, где агент РАБОТАЕТ, лента
// открывалась на последней реплике владельца, а свежий вывод агента стоял ниже окна;
// в завершённых сессиях всегда открывалась внизу. Замер ДО: вход feed276-live — остаток
// 49 px; push в завершённую session-long при видимом низе — остаток 215 px (лента не
// следовала). Мутация W34 («убрать начальную прокрутку/прилипание») обязана уронить
// named ниже; «прокрутку вверх» она не трогает — это отдельное обещание (его стережёт
// третий тест).

/** Остаток до низа страницы: 0 — лента у последней записи. */
function restToBottom(page: import("@playwright/test").Page) {
  return page.evaluate(() =>
    Math.round(document.documentElement.scrollHeight - window.scrollY - window.innerHeight),
  );
}

/** Низ ПОСЛЕДНЕЙ строки ленты минус низ окна: ≤1 — строка целиком в окне. */
function lastRowBelowViewport(page: import("@playwright/test").Page) {
  return page.evaluate(() => {
    const rows = document.querySelectorAll(".dp-feed li");
    const last = rows[rows.length - 1] as HTMLElement | undefined;
    return last === undefined
      ? null
      : Math.round(last.getBoundingClientRect().bottom - window.innerHeight);
  });
}

test("DEF-286: вход в АКТИВНУЮ сессию открывает у последней записи (360, 140)", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: { liveRunning: true, queue: "empty" } });
  await page.setViewportSize({ width: 360, height: 140 });
  await page.goto("/?session=session-feed276-live");

  await expect(page.locator(".dp-feed li").last(), "лента доехала").toBeVisible();
  await expect
    .poll(() => restToBottom(page), { message: "вход в активную — у последней записи" })
    .toBeLessThanOrEqual(2);
  expect(await lastRowBelowViewport(page), "низ последней строки не ниже окна").toBeLessThanOrEqual(
    1,
  );
  await expect(page.locator(".dp-tolast"), "орган «к последнему» не нужен").toHaveCount(0);
});

test("DEF-286: пока человек внизу, новые записи живого потока держат низ", async ({
  page,
  request,
}) => {
  await request.post("/__mock/scenario", { data: { liveRunning: true, queue: "empty" } });
  await page.setViewportSize({ width: 360, height: 140 });
  await page.goto("/?session=session-long");
  await expect.poll(() => restToBottom(page), { message: "вход внизу" }).toBeLessThanOrEqual(2);

  const pushed = await request.post("/__mock/push", { data: { count: 2 } });
  const { last } = (await pushed.json()) as { last: number };
  await expect(page.getByText(`Новое сообщение ${last}.`), "живое доехало").toBeVisible();

  await expect
    .poll(() => restToBottom(page), { message: "новые записи держат низ" })
    .toBeLessThanOrEqual(2);
  await expect(page.locator(".dp-tolast"), "у живого конца органа нет").toHaveCount(0);
});

test("DEF-286: человек прокрутил вверх — новые записи не тянут вниз", async ({ page, request }) => {
  await request.post("/__mock/scenario", { data: { liveRunning: true, queue: "empty" } });
  await page.setViewportSize({ width: 360, height: 140 });
  await page.goto("/?session=session-long");
  await expect.poll(() => restToBottom(page), { message: "вход внизу" }).toBeLessThanOrEqual(2);

  // Своя прокрутка к низу держит окно 150 мс (`ownScrollUntil`), в котором ручная прокрутка
  // не пересчитывает «мы внизу». Поэтому — как `leaveLiveEnd` в tolast: выжидаем окно и
  // повторяем, сдвигая позицию хоть на пиксель (scrollTo в ту же точку события не рождает).
  await page.waitForTimeout(250);
  for (let attempt = 0; attempt < 6; attempt += 1) {
    await page.evaluate((offset) => window.scrollTo(0, offset), attempt);
    if ((await page.locator(".dp-tolast").count()) > 0) break;
    await page.waitForTimeout(150);
  }
  await expect(page.locator(".dp-tolast"), "человек ушёл от живого конца").toBeVisible();
  const before = await page.evaluate(() => Math.round(window.scrollY));

  const pushed = await request.post("/__mock/push", { data: { count: 2 } });
  const { last } = (await pushed.json()) as { last: number };
  await expect(page.getByText(`Новое сообщение ${last}.`)).toBeVisible();

  expect(
    await page.evaluate(() => Math.round(window.scrollY)),
    "позиция человека не сдвинута вниз",
  ).toBe(before);
  await expect(page.locator(".dp-tolast"), "орган «к последнему» на месте").toBeVisible();
});

test("DEF-286: завершённая сессия по-прежнему открывается внизу", async ({ page, request }) => {
  await request.post("/__mock/scenario", { data: { liveRunning: true, queue: "empty" } });
  await page.setViewportSize({ width: 360, height: 140 });
  await page.goto("/?session=session-long");

  await expect(page.locator(".dp-feed li").last(), "лента доехала").toBeVisible();
  await expect
    .poll(() => restToBottom(page), { message: "завершённая — внизу" })
    .toBeLessThanOrEqual(2);
  await expect(page.locator(".dp-tolast"), "органа нет").toHaveCount(0);
});

test("DEF-286: крупный кусок живого потока после входа тоже держит низ", async ({
  page,
  request,
}) => {
  // Самый близкий к живому случаю путь: человек входит, когда ход УЖЕ идёт, и текст приезжает
  // кадром `assistant` большим куском (а не записью и не мелкой дельтой). На HEAD текст уезжал
  // ниже окна: пин снимка сработал, а рост потока больше допуска 24 px — уже нет.
  await request.post("/__mock/scenario", { data: { liveRunning: true, queue: "empty" } });
  await page.setViewportSize({ width: 360, height: 640 });
  await page.goto("/?session=session-streaming");

  await expect(page.getByText("Пиши длинно, я смотрю."), "реплика человека").toBeVisible();
  await expect(page.getByText("Хвост потока."), "живой текст доехал").toBeVisible({
    timeout: 10_000,
  });
  await expect
    .poll(() => restToBottom(page), { message: "поток держит низ до последней строки" })
    .toBeLessThanOrEqual(2);
  await expect(page.locator(".dp-tolast"), "у живого конца органа нет").toHaveCount(0);
});
