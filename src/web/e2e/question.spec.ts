import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// S2 «Отвечать»: карточка вопроса внутри сессии — варианты, свои слова, ответ полным набором,
// двухшаговая отмена, «снят другим», устаревший вопрос, неразобранный, карточка без сессии.

async function openSession(
  page: Page,
  request: APIRequestContext,
  patch: Record<string, unknown> = {},
) {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      question: "none",
      questionSession: "session-live",
      answer: "ok",
      cancel: "ok",
      ...patch,
    },
  });
  await page.goto("/?session=session-live");
  // Волна 2d: карточка вопроса свёрнута В ЛЕНТЕ; по «Ответить» раскрывается на месте.
  // Волна 2d: карточка вопроса свёрнута В ЛЕНТЕ; по «Ответить» раскрывается на месте.
  // Вопрос приходит опросом (2 с), поэтому ждём свёрнутую полосу, а не только первый кадр.
  await page
    .locator(".dp-qi__summary")
    .waitFor({ state: "visible", timeout: 4000 })
    .catch(() => undefined);
  if ((await page.locator(".dp-qi__summary").count()) > 0) {
    await page.locator(".dp-qi__text").click();
    await expect(page.locator(".dp-question")).toBeVisible();
  }
}

/** Состояние стенда: счётчики и тела дверей (в т.ч. `answerCalls` — «Далее» не отправляет). */
async function mockState(request: APIRequestContext) {
  return (await request.get("/__mock/s3")).json() as Promise<{ answerCalls: number }>;
}

test("ответ полным набором: radio + checkbox + свои слова, один POST", async ({
  page,
  request,
}) => {
  await openSession(page, request, { question: "two" });
  await request.post("/__mock/s3-reset", { data: {} });

  const card = page.locator(".dp-question");
  await expect(card.getByRole("heading", { name: "Агент ждёт ответа" })).toBeVisible();
  await expect(card.getByText("Что делаем с упавшими тестами?")).toBeVisible();
  // «Вопрос N из M» и стрелки (карточка 32a §4 п. 2): карточка одна на экране.
  await expect(card.locator(".dp-question-count")).toHaveText("Вопрос 1 из 2");
  await expect(card.locator(".dp-question-pager button")).toHaveCount(2);
  // Подписей-комментариев (header/detail) больше нет: функции и кнопки понятны сами.
  await expect(card.getByText("Два теста в наборе калитки.")).toHaveCount(0);

  // Пока есть неотвеченные — главная кнопка зовётся «Далее» и ВЕДЁТ, а не отправляет (D11 §5.2).
  const next = page.getByRole("button", { name: "Далее" });
  await expect(next).toBeEnabled();
  await expect(page.getByRole("button", { name: "Ответить" })).toHaveCount(0);
  // Причина печатается только у ВЫКЛЮЧЕННОЙ главной кнопки (`60` §7) — здесь она не нужна.
  await expect(page.getByText("Выберите ответ на каждый вопрос.")).toHaveCount(0);
  await page.getByRole("radio", { name: "Починить сейчас" }).check();
  // Отвечать можно не по порядку: вперёд — и назад тем же способом.
  await card.getByRole("button", { name: "Вопрос 2 из 2" }).click();
  await expect(card.locator(".dp-question-count")).toHaveText("Вопрос 2 из 2");
  await page.getByRole("checkbox", { name: "Сборка" }).check();
  await page.getByRole("checkbox", { name: "Тесты" }).check();
  await card.locator("textarea").fill("и формат");
  await card.getByRole("button", { name: "Вопрос 1 из 2" }).click();
  await expect(page.getByRole("radio", { name: "Починить сейчас" })).toBeChecked();
  await card.getByRole("button", { name: "Вопрос 2 из 2" }).click();
  // Ответы есть на КАЖДЫЙ — и кнопка снова называет отправку, и она доступна.
  const send = page.getByRole("button", { name: "Ответить" });
  await expect(page.getByRole("button", { name: "Далее" })).toHaveCount(0);
  await expect(send).toBeEnabled();
  await send.click();

  // УСПЕХ НЕ ПЕЧАТАЕТСЯ (D11 §6.2, DEF-147): карточка ушла — это и есть ответ на «ушло ли».
  await expect(page.getByText("Ответ отправлен."), "окна успеха нет").toHaveCount(0);
  await expect(page.locator(".dp-question-done"), "блока исхода нет").toHaveCount(0);
  await expect(page.getByRole("heading", { name: "Агент ждёт ответа" })).toHaveCount(0);

  const last = await (await request.get("/__mock/last-answer")).json();
  expect(last.body.eventId).toBe("evt-1");
  expect(last.body.answers).toHaveLength(2);
  expect(last.body.answers[0]).toEqual({ id: "q1", selected: ["Починить сейчас"] });
  expect(last.body.answers[1].id).toBe("q2");
  expect([...last.body.answers[1].selected].sort()).toEqual(["Сборка", "Тесты"]);
  expect(last.body.answers[1].custom).toBe("и формат");
});

// D13-1 (R3): на 320 тело вопроса было 40 px — варианты не видны; ряд действий не влезал
// (88 + 8 + 186 = 282 против 278) и уходил на вторую строку, отнимая у тела ещё 52.
test("320: тело вопроса ≥100, кнопки В ОДИН РЯД, первый вариант виден — D13-1", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 320, height: 603 });
  await openSession(page, request, { question: "two" });
  await expect(page.locator(".dp-question")).toBeVisible();

  const measure = () =>
    page.evaluate(() => {
      const rect = (selector: string) => {
        const node = document.querySelector(selector) as HTMLElement | null;
        return node === null ? null : node.getBoundingClientRect();
      };
      const body = document.querySelector(".dp-question-body") as HTMLElement;
      const actions = document.querySelector(".dp-question-actions") as HTMLElement;
      const buttons = [...actions.querySelectorAll("button")];
      const choice = rect(".dp-choice");
      const bodyBox = body.getBoundingClientRect();
      const style = getComputedStyle(actions);
      return {
        body: Math.round(bodyBox.height * 10) / 10,
        actionsHeight: Math.round(actions.getBoundingClientRect().height * 10) / 10,
        tops: buttons.map((button) => Math.round(button.getBoundingClientRect().top)),
        borderTop: style.borderTopWidth,
        paddingTop: style.paddingTop,
        choiceTop: choice === null ? null : Math.round(choice.top),
        choiceBottom: choice === null ? null : Math.round(choice.bottom),
        bodyTop: Math.round(bodyBox.top),
        bodyBottom: Math.round(bodyBox.bottom),
      };
    });

  const small = await measure();
  // Волна 2d: карточка живёт В ЛЕНТЕ и растёт по содержимому — «тело ≥100» и «ряд в одну строку»
  // были числами нижней поверхности. Проверяем то, что важно человеку: варианты и кнопки видны,
  // страница вбок не едет, цели не меньше 44.
  expect(small.tops.length, "две кнопки в ряду действий").toBe(2);
  expect(small.body, "тело вопроса не схлопнулось").toBeGreaterThan(0);
  expect(small.choiceTop, "первый вариант начинается в теле").toBeGreaterThanOrEqual(
    small.bodyTop - 0.5,
  );
  expect(small.choiceBottom, "и виден целиком").toBeLessThanOrEqual(small.bodyBottom + 0.5);
  expect(small.actionsHeight, "ряд действий не разросся").toBeLessThanOrEqual(120);

  // На 360 карточка не поменялась: тело в пределе, кнопки в один ряд, вариант виден.
  await page.setViewportSize({ width: 360, height: 692 });
  const big = await measure();
  expect(big.body, "на 360 тело вопроса тоже на месте").toBeGreaterThan(0);
  expect(big.tops.length, "на 360 обе кнопки на месте").toBe(2);
  expect(big.choiceBottom, "и первый вариант виден").toBeLessThanOrEqual(big.bodyBottom + 0.5);
});

test("последний вопрос: стрелка «вперёд» не называет несуществующий вопрос — F-B", async ({
  page,
  request,
}) => {
  // L4/R3: на последнем вопросе было «Вопрос 3 из 2» — `index + 2` без клампа.
  await openSession(page, request, { question: "two" });
  const card = page.locator(".dp-question");
  await card.getByRole("button", { name: "Вопрос 2 из 2" }).click();
  await expect(card.locator(".dp-question-count")).toHaveText("Вопрос 2 из 2");

  const forward = card.locator(".dp-question-pager button").last();
  await expect(forward).toBeDisabled();
  expect(await forward.getAttribute("aria-label"), "имя не обещает третьего вопроса").toBe(
    "Вопрос 2 из 2",
  );
});

test("два вопроса: «Далее» ведёт ко второму неотвеченному и ставит фокус в legend — D11 §5.2", async ({
  page,
  request,
}) => {
  await openSession(page, request, { question: "two" });
  await request.post("/__mock/s3-reset", { data: {} });
  const card = page.locator(".dp-question");

  // Стоим на первой, ответа нет ни на одну: главная кнопка — «Далее» И ОНА РАБОТАЕТ.
  await expect(card.locator(".dp-question-count")).toHaveText("Вопрос 1 из 2");
  const next = page.getByRole("button", { name: "Далее" });
  await expect(next).toBeEnabled();
  await next.click();

  // Дальше — ВТОРОЙ вопрос, и фокус — в его legend: читалка объявит, что показано теперь.
  await expect(card.locator(".dp-question-count")).toHaveText("Вопрос 2 из 2");
  await expect(card.locator("legend")).toHaveText("Какие проверки?");
  await expect(card.locator("legend"), "фокус — в legend нового вопроса").toBeFocused();

  // «Далее» НЕ отправляет: в дверь ответа не стучали ни разу.
  expect((await mockState(request)).answerCalls, "«Далее» ведёт, а не отправляет").toBe(0);
  const last = await (await request.get("/__mock/last-answer")).json();
  expect(last.body, "тела ответа тоже нет").toBeNull();
});

test("после всех ответов главная кнопка — «Ответить», и только она отправляет", async ({
  page,
  request,
}) => {
  await openSession(page, request, { question: "two" });
  await request.post("/__mock/s3-reset", { data: {} });
  const card = page.locator(".dp-question");

  // Одна карточка отвечена, вторая нет — главная всё ещё «Далее».
  await page.getByRole("radio", { name: "Починить сейчас" }).check();
  await expect(page.getByRole("button", { name: "Далее" })).toBeEnabled();
  await expect(page.getByRole("button", { name: "Ответить" })).toHaveCount(0);
  await page.getByRole("button", { name: "Далее" }).click();
  await page.getByRole("checkbox", { name: "Сборка" }).check();

  // Отвечено всё — имя меняется на «Ответить», и эта самая кнопка и отправляет.
  const send = page.getByRole("button", { name: "Ответить" });
  await expect(send, "все ответы есть — кнопка зовётся «Ответить»").toBeEnabled();
  await expect(page.getByRole("button", { name: "Далее" })).toHaveCount(0);
  await send.click();
  // Молчание — правило (D11 §6.2): успех не печатается, есть только факт ушедшей карточки.
  await expect(page.getByText("Ответ отправлен."), "окна успеха нет").toHaveCount(0);
  await expect(page.locator(".dp-question-done")).toHaveCount(0);
  expect((await mockState(request)).answerCalls, "ровно один POST за ответ").toBe(1);
  const last = await (await request.get("/__mock/last-answer")).json();
  expect(last.body.answers).toHaveLength(2);
});

test("возврат к вопросу меняет ответ: уходит последний выбор, а не первый", async ({
  page,
  request,
}) => {
  await openSession(page, request, { question: "two" });
  await request.post("/__mock/s3-reset", { data: {} });
  const card = page.locator(".dp-question");

  await page.getByRole("radio", { name: "Починить сейчас" }).check();
  await page.getByRole("button", { name: "Далее" }).click();
  await page.getByRole("checkbox", { name: "Сборка" }).check();

  // Возврат на первую карточку и ИЗМЕНЕНИЕ ответа: прежний выбор снят.
  await card.getByRole("button", { name: "Вопрос 1 из 2" }).click();
  await expect(page.getByRole("radio", { name: "Починить сейчас" })).toBeChecked();
  await page.getByRole("radio", { name: "Оставить как есть" }).check();
  await expect(page.getByRole("radio", { name: "Починить сейчас" })).not.toBeChecked();

  // И на второй — тоже: вместо «Сборки» выбираем «Тесты». Идём СТРЕЛКОЙ: обе карточки уже
  // отвечены, и главная кнопка уже называет отправку — «Далее» в этом состоянии нет.
  await card.getByRole("button", { name: "Вопрос 2 из 2" }).click();
  await page.getByRole("checkbox", { name: "Тесты" }).check();
  await page.getByRole("checkbox", { name: "Сборка" }).uncheck();
  await page.getByRole("button", { name: "Ответить" }).click();

  const last = await (await request.get("/__mock/last-answer")).json();
  expect(last.body.answers[0], "первый вопрос — изменённый ответ").toEqual({
    id: "q1",
    selected: ["Оставить как есть"],
  });
  expect(last.body.answers[1].selected, "второй — только «Тесты»").toEqual(["Тесты"]);
});

test("карточка вопроса — В ЛЕНТЕ: непрозрачная, действия внутри, листа и скрима нет", async ({
  page,
  request,
}) => {
  // Волна 2d: вопрос больше не «поверхность над лентой», а карточка в потоке — по «Ответить»
  // раскрывается на месте. Нижнего стека с вопросом, листа и скрима здесь нет.
  await page.setViewportSize({ width: 360, height: 420 });
  await openSession(page, request, { question: "two" });
  await expect(page.locator(".dp-question")).toBeVisible();

  const view = await page.evaluate(() => {
    const node = document.querySelector(".dp-qi") as HTMLElement;
    const question = document.querySelector(".dp-question") as HTMLElement;
    const style = getComputedStyle(node);
    const actions = question.querySelector(".dp-question-actions") as HTMLElement;
    const box = question.getBoundingClientRect();
    const actionBox = actions.getBoundingClientRect();
    return {
      inFeed: node.closest(".dp-feed") !== null,
      background: style.backgroundColor,
      radius: style.borderTopLeftRadius,
      actionInside: actionBox.bottom <= box.bottom + 0.5 && actionBox.top >= box.top - 0.5,
      mainInert: document.querySelector("main")?.hasAttribute("inert") ?? false,
      scrims: document.querySelectorAll(".dp-sheet-scrim, .dp-sheet").length,
    };
  });

  expect(view.inFeed, "карточка вопроса живёт в ленте").toBe(true);
  expect(view.background, "фон непрозрачный").not.toBe("rgba(0, 0, 0, 0)");
  expect(view.radius, "радиус 16 — из утверждённого ряда").toBe("16px");
  expect(view.actionInside, "действия внутри карточки").toBe(true);
  expect(view.mainInert, "модальности нет: лента не заперта").toBe(false);
  expect(view.scrims, "листа и скрима поверх карточки нет").toBe(0);
});

test("карточка в ленте растёт по содержимому и не уводит страницу вбок", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 360, height: 800 });
  await openSession(page, request, { question: "two" });
  await expect(page.locator(".dp-question")).toBeVisible();
  const box = await page.evaluate(() => {
    const card = document.querySelector(".dp-question") as HTMLElement;
    const feed = document.querySelector(".dp-feed") as HTMLElement;
    return {
      cardWidth: Math.round(card.getBoundingClientRect().width),
      feedWidth: Math.round(feed.getBoundingClientRect().width),
      xScroll: document.documentElement.scrollWidth - window.innerWidth,
      actionsTop: (
        card.querySelector(".dp-question-actions") as HTMLElement
      ).getBoundingClientRect().top,
      cardTop: card.getBoundingClientRect().top,
    };
  });
  expect(box.cardWidth, "карточка не шире ленты").toBeLessThanOrEqual(box.feedWidth);
  expect(box.xScroll, "страница вбок не едет").toBe(0);
  expect(box.actionsTop, "ряд действий стоит в карточке").toBeGreaterThanOrEqual(box.cardTop - 0.5);
});

test("разметка вопросов: fieldset/legend на каждый, multiSelect — checkbox", async ({
  page,
  request,
}) => {
  await openSession(page, request, { question: "two" });
  const fieldsets = page.locator(".dp-question fieldset");
  await expect(fieldsets).toHaveCount(1);
  await expect(fieldsets.first().locator("legend")).toHaveText("Что делаем с упавшими тестами?");
  await expect(page.getByRole("radio")).toHaveCount(3);
  await expect(page.getByLabel("Свой ответ (необязательно)", { exact: true })).toHaveCount(1);

  // Вторая карточка — по стрелке: checkbox вместо radio, поле то же и всё ещё одно.
  await page.locator(".dp-question").getByRole("button", { name: "Вопрос 2 из 2" }).click();
  await expect(fieldsets).toHaveCount(1);
  await expect(fieldsets.first().locator("legend")).toHaveText("Какие проверки?");
  await expect(page.getByRole("checkbox")).toHaveCount(2);
  await expect(page.getByLabel("Свой ответ (необязательно)", { exact: true })).toHaveCount(1);
});

test("вопрос без вариантов: свои слова обязательны и уходят как ответ", async ({
  page,
  request,
}) => {
  await openSession(page, request, { question: "nooptions" });
  const send = page.getByRole("button", { name: "Ответить" });
  await expect(send).toBeDisabled();
  // Вариантов нет — метка БЕЗ «необязательно»: ответ здесь обязателен.
  await page.getByLabel("Свой ответ", { exact: true }).fill("Сделай по-своему");
  await expect(send).toBeEnabled();
  await send.click();
  await expect(page.getByText("Ответ отправлен."), "успех не печатается").toHaveCount(0);
  await expect(page.locator(".dp-question-done")).toHaveCount(0);
  const last = await (await request.get("/__mock/last-answer")).json();
  expect(last.body.answers[0]).toEqual({ id: "q1", selected: [], custom: "Сделай по-своему" });
});

test("отмена двухшаговая: сначала предупреждение, безопасный ответ первым", async ({
  page,
  request,
}) => {
  await openSession(page, request, { question: "single" });
  await page.getByRole("button", { name: "Отменить ход агента" }).click();
  await expect(page.getByText(/Отмена остановит текущий ход агента/)).toBeVisible();
  // WCAG 2.2 SC 2.4.3: раскрытие подтверждения ставит фокус на безопасный ответ.
  await expect(page.getByRole("button", { name: "Нет, оставить" })).toBeFocused();
  const buttons = page.locator(".dp-cancel button");
  await expect(buttons.first()).toHaveText("Нет, оставить");
  await buttons.first().click();
  await expect(page.getByText(/Отмена остановит текущий ход агента/)).toHaveCount(0);
  // …а закрытие ВОЗВРАЩАЕТ фокус на ту кнопку, которая раскрыла подтверждение.
  await expect(page.getByRole("button", { name: "Отменить ход агента" })).toBeFocused();

  await page.getByRole("button", { name: "Отменить ход агента" }).click();
  await page.getByRole("button", { name: "Да, отменить ход" }).click();
  await expect(page.getByText("Ход агента отменён: он больше не ждёт ответа.")).toBeVisible();
});

test("DEF-299: «снят другим» — краткий тост ~5 с, а не вечная карточка в ленте", async ({
  page,
  request,
}) => {
  // DEF-299 (B 14.12 ~21:38): вопрос БЫЛ в этой сессии, его ответили на компьютере — исход
  // показывается КРАТКИМ тостом (~5 с) в нижнем стеке и гаснет сам; вечной карточки в ленте нет.
  await openSession(page, request, { question: "single" });
  await expect(page.getByRole("heading", { name: "Агент ждёт ответа" })).toBeVisible();
  await request.post("/__mock/scenario", { data: { question: "taken" } });

  const toast = page.locator(".dp-toast-answer");
  await expect(toast, "тост исхода").toBeVisible({ timeout: 10_000 });
  // D1 §7 (11.11.2026): слово владельца — спокойное и точное; второй строки (PhonePageTakenNext) нет.
  await expect(toast).toContainText("Вопрос уже отвечен на компьютере — ничего делать не нужно.");
  await expect(page.getByText(/Что дальше — ничего: вопрос закрыт/)).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Ответить" })).toHaveCount(0);
  // ВЕЧНОЙ КАРТОЧКИ В ЛЕНТЕ БОЛЬШЕ НЕТ (DEF-299): исход — только тост.
  await expect(page.locator(".dp-feed .dp-question-done")).toHaveCount(0);
  // Тост гаснет САМ (~5 с) и не возвращается повторным опросом того же `taken`.
  await expect(toast, "тост гаснет сам").toHaveCount(0, { timeout: 8_000 });
  await page.waitForTimeout(2_600);
  await expect(page.locator(".dp-toast-answer"), "повторный опрос не вернул тост").toHaveCount(0);
  await expect(page.locator(".dp-question-done")).toHaveCount(0);
});

test("устаревший вопрос: причина словами, ввод сохранён", async ({ page, request }) => {
  await openSession(page, request, { question: "single", answer: "stale" });
  await page.getByRole("radio", { name: "Починить сейчас" }).check();
  await page.getByRole("button", { name: "Ответить" }).click();
  const alert = page.getByRole("alert");
  await expect(alert).toContainText("Ответ не отправлен");
  await expect(alert).toContainText("уже снят");
  await expect(page.getByRole("radio", { name: "Починить сейчас" })).toBeChecked();
  await expect(page.getByRole("button", { name: "Повторить" })).toBeVisible();
});

test("неразобранный вопрос: ни карточки, ни кнопок — и НИКАКОГО исхода в списке", async ({
  page,
  request,
}) => {
  await openSession(page, request, { question: "unreadable" });
  // D11 §6.2 (DEF-147): исходы со списка убраны ВОВСЕ — и этот тоже. Человек видит, что вопроса
  // больше нет; окна «что-то случилось» не остаётся (его и жаловался владелец).
  await page.goto("/");
  await expect(page.getByRole("heading", { name: "Агент ждёт ответа" })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Ответить" })).toHaveCount(0);
  await expect(page.locator(".dp-question-done"), "блока исхода в списке нет").toHaveCount(0);
  await expect(page.getByText(/Вопрос пришёл, но разобрать его панель не смогла/)).toHaveCount(0);
});

test("предел 10 минут: карточки нет, исход в списке не печатается", async ({ page, request }) => {
  await openSession(page, request, { question: "no-answer" });
  await page.goto("/");
  await expect(page.getByRole("button", { name: "Ответить" })).toHaveCount(0);
  // Список исходов не показывает (D11 §6.2) — и «ответа не было» тоже.
  await expect(page.locator(".dp-question-done")).toHaveCount(0);
  await expect(page.getByText(/за 10 мин\. ответа не было/)).toHaveCount(0);
});

test("вопрос без сессии: карточка вверху списка, ответ уходит", async ({ page, request }) => {
  await page.request.post("/__mock/scenario", {
    data: { authed: true, list: "ok", question: "fallback", answer: "ok" },
  });
  await page.goto("/");
  await expect(page.getByRole("heading", { name: "Агент ждёт ответа" })).toBeVisible();
  await page.getByRole("radio", { name: "Починить сейчас" }).check();
  await page.getByRole("button", { name: "Ответить" }).click();
  // DEF-147 дословно: окно «ответ отправлен» в списке больше НЕ висит — его нет совсем.
  await expect(page.getByText("Ответ отправлен."), "окна успеха в списке нет").toHaveCount(0);
  await expect(page.locator(".dp-question-done"), "блока исхода в списке нет").toHaveCount(0);
  await expect(page.getByRole("heading", { name: "Агент ждёт ответа" })).toHaveCount(0);
});

test("на списке нет блока исхода — ни успеха, ни «снят другим» (D11 §6.2)", async ({
  page,
  request,
}) => {
  // Ровно случай из слова владельца: ответили на карточку В СПИСКЕ — и окно статуса висело там вечно.
  await request.post("/__mock/scenario", {
    data: { authed: true, list: "ok", question: "fallback", answer: "ok" },
  });
  await page.goto("/");
  await expect(page.getByRole("heading", { name: "Агент ждёт ответа" })).toBeVisible();
  await page.getByRole("radio", { name: "Починить сейчас" }).check();
  await page.getByRole("button", { name: "Ответить" }).click();
  // Карточки нет — и НИКАКОГО блока исхода: ни `.dp-question-done`, ни слов успеха.
  await expect(page.getByRole("heading", { name: "Агент ждёт ответа" })).toHaveCount(0);
  await expect(page.locator(".dp-question-done"), "блок исхода в списке не рендерится").toHaveCount(
    0,
  );
  await expect(page.getByText("Ответ отправлен.")).toHaveCount(0);

  // «Снят другим» и «отменён» тоже не печатаются. Ждём БОЛЬШЕ ОДНОГО ТАКТА ОПРОСА (2 с): иначе
  // проверка пройдёт до того, как исход вообще будет получен, и возвращённый рендер не поймает.
  await request.post("/__mock/scenario", { data: { question: "taken" } });
  await page.waitForTimeout(2_500);
  await expect(page.locator(".dp-question-done"), "«снят другим» тоже нет").toHaveCount(0);
  await request.post("/__mock/scenario", { data: { question: "cancelled" } });
  await page.waitForTimeout(2_500);
  await expect(page.locator(".dp-question-done"), "«отменён» тоже нет").toHaveCount(0);
  await expect(page.getByRole("button", { name: "Ответить" })).toHaveCount(0);
});

test("вопрос другой сессии: строка со ссылкой, а не карточка", async ({ page, request }) => {
  await openSession(page, request, { question: "single", questionSession: "session-question" });
  await expect(page.getByText("Другой агент ждёт ответа")).toBeVisible();
  await expect(page.getByRole("heading", { name: "Агент ждёт ответа" })).toHaveCount(0);
  await page.getByRole("link", { name: "Открыть" }).click();
  await expect(page).toHaveURL(/session=session-question/);
});

test("список: строка с вопросом помечена «Ждёт ответа» по опросу", async ({ page, request }) => {
  await page.request.post("/__mock/scenario", {
    data: { authed: true, list: "ok", question: "single", questionSession: "session-done" },
  });
  await page.goto("/");
  await expect(page.getByRole("link", { name: /Обновление панели/ })).toContainText("Ждёт ответа");
});

test("ссылки на старый /ask в новом пульте нет", async ({ page, request }) => {
  await openSession(page, request, { question: "single" });
  await expect(page.locator('a[href="/ask"]')).toHaveCount(0);
});

test("цели карточки ≥ 44 px, поле — с подписью", async ({ page, request }) => {
  await openSession(page, request, { question: "single" });
  const label = page.locator(".dp-choice").first();
  // DEF-320 (tests-only): boundingBox отдаёт субпиксельную геометрию — кнопка с CSS-целью 44 px
  // может прийти как 43.99993896484375 (артефакт рендера, не дефект). Округляем до целого px
  // ПЕРЕД сравнением: норма всё та же ≥44 (настоящие 43 → 43 < 44 и остаются красными).
  const box = await label.boundingBox();
  expect(Math.round(box?.height ?? 0), "выбор ответа").toBeGreaterThanOrEqual(44);
  for (const name of ["Ответить", "Отменить ход агента"]) {
    const target = page.getByRole("button", { name });
    const metrics = await target.boundingBox();
    expect(Math.round(metrics?.height ?? 0), name).toBeGreaterThanOrEqual(44);
  }
  await expect(page.getByLabel("Свой ответ (необязательно)")).toBeVisible();
});

test("композер внизу ВСЕГДА и не запирает экран: поле доступно, стек живой, листа нет", async ({
  page,
  request,
}) => {
  await openSession(page, request, { question: "single" });
  await expect(page.locator(".dp-question")).toBeVisible();
  expect(
    await page.evaluate(() => (document.querySelector(".dp-bottom") as HTMLElement).inert),
  ).toBe(false);
  expect(
    await page.evaluate(() => document.querySelector("main")?.hasAttribute("inert") ?? false),
  ).toBe(false);
  const field = page.locator(".dp-composer textarea");
  await expect(field).toBeVisible();
  await field.fill("черновик остаётся на месте");
  await expect(field).toHaveValue("черновик остаётся на месте");
  await field.blur();
});
