import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// DEF-310 (вердикт №2 владельца 15.12.2026, утверждённые макеты
// `_design-lab/connection-composer/composer-idle.html` и `composer-running.html`):
//   * ОБЕ кнопки всегда рядом — СТОП и ОТПРАВИТЬ (44×44, иконки; имена — скрытые подписи);
//   * в простое стоп серый/disabled, в ходе — красный (danger-wash, рамка danger) и доступен;
//   * отправка активна по содержимому поля; в ходе она кладёт задачу в очередь;
//   * Enter — тот же путь, IME-safe; enterkeyhint=send;
//   * авто-рост: нативный `field-sizing: content`, без него — JS-запасной путь (потолок 132/168);
//   * черновик сохраняется при сгибе/развороте (смена ширины) и перезагрузке (localStorage);
//   * кнопки отвечают уже на pointerdown (масштаб 0.94), погашенный стоп — нет;
//   * вне ONLINE ввод/отправка активны, стоп погашен (источник состояния — стык с треком A).
//
// Прежний rational-B (один слот, DEF-298/296-idle) заменён этим вердиктом — это эволюция, не регресс.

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
  queue: "ok",
  remove: "ok",
  steady: false,
  liveRunning: true,
} as const;

async function scenario(
  request: APIRequestContext,
  extra: Record<string, unknown> = {},
): Promise<void> {
  const response = await request.post("/__mock/scenario", { data: { ...BASE, ...extra } });
  expect(response.ok(), "сценарий стенда применён").toBe(true);
  await request.post("/__mock/s3-reset", { data: {} });
}

test.afterEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { steady: false, liveRunning: true, question: "none", queue: "empty" },
  });
  await request.post("/__mock/s3-reset", { data: {} });
});

/** Одно измерение композера: геометрия, состояния и РАЗРЕШЁННЫЕ цвета токенов. */
async function measure(page: Page) {
  return page.evaluate(() => {
    const composer = document.querySelector(".dp-composer-chat");
    if (!(composer instanceof HTMLElement)) throw new Error("композер не найден");
    const input = composer.querySelector(".dp-composer-input");
    const actions = composer.querySelector(".dp-composer-actions");
    const stop = composer.querySelector(".dp-composer-stop-button");
    const send = composer.querySelector(".dp-composer-send");
    if (
      !(input instanceof HTMLTextAreaElement) ||
      !(actions instanceof HTMLElement) ||
      !(stop instanceof HTMLButtonElement) ||
      !(send instanceof HTMLButtonElement)
    ) {
      throw new Error("органы композера не найдены");
    }
    const rect = (node: Element) => {
      const r = node.getBoundingClientRect();
      return {
        x: Math.round(r.x),
        y: Math.round(r.y),
        w: Math.round(r.width),
        h: Math.round(r.height),
        left: Math.round(r.left),
        right: Math.round(r.right),
      };
    };
    // Chrome отдаёт цвет рамки как `rgba(r, g, b, 1)`, а фон/цвет — `rgb(r, g, b)`: сравниваем в одной форме.
    const norm = (value: string) =>
      value.replace(/^rgba\((\d+), (\d+), (\d+), 1\)$/u, "rgb($1, $2, $3)");
    const look = (node: Element) => {
      const s = getComputedStyle(node);
      return {
        bg: norm(s.backgroundColor),
        color: norm(s.color),
        borderWidth: s.borderTopWidth,
        borderStyle: s.borderTopStyle,
        borderColor: norm(s.borderTopColor),
        transform: s.transform,
      };
    };
    const token = (name: string, property: "color" | "backgroundColor") => {
      const probe = document.createElement("div");
      (probe.style as unknown as Record<string, string>)[property] = `var(${name})`;
      document.body.appendChild(probe);
      const value = getComputedStyle(probe)[property];
      probe.remove();
      return norm(value);
    };
    return {
      composer: rect(composer),
      input: rect(input),
      actions: rect(actions),
      buttons: [...actions.querySelectorAll("button")].map((button) => {
        if (button === stop) return "stop";
        if (button === send) return "send";
        return "other";
      }),
      stop: { ...rect(stop), disabled: stop.disabled, ...look(stop) },
      send: { ...rect(send), disabled: send.disabled, ...look(send) },
      actionsGap: getComputedStyle(actions).gap,
      actionsPadRight: getComputedStyle(actions).paddingRight,
      fieldSizing: input.dataset.fieldSizing ?? null,
      inlineHeight: input.style.height,
      overflowY: getComputedStyle(input).overflowY,
      inputHeight: Math.round(input.getBoundingClientRect().height),
      inputScrollHeight: input.scrollHeight,
      inputClientHeight: input.clientHeight,
      draftRestored: composer.querySelector(".dp-composer-draft") !== null,
      tokens: {
        canvas: token("--dp-canvas", "backgroundColor"),
        accent: token("--dp-accent", "backgroundColor"),
        accentInk: token("--dp-accent-ink", "backgroundColor"),
        dangerWash: token("--dp-danger-wash", "backgroundColor"),
        danger: token("--dp-danger", "backgroundColor"),
        inkSoft: token("--dp-ink-soft", "backgroundColor"),
        lineSoft: token("--dp-line-soft", "backgroundColor"),
      },
    };
  });
}

test("DEF-310: обе кнопки всегда; idle — стоп серый/disabled, running — красный; отправка не прыгает", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await scenario(request, { steady: false });
  await page.goto("/?session=session-idle");
  await page.locator(".dp-composer-chat").waitFor();

  const idle = await measure(page);
  expect(idle.buttons, "idle: стоп и отправка рядом, обе в DOM").toEqual(["stop", "send"]);
  expect(idle.stop.disabled, "idle: стоп погашен (disabled)").toBe(true);
  expect(idle.send.disabled, "idle: пустое поле — отправка погашена").toBe(true);
  expect(idle.stop.w, "стоп 44 в ширину").toBe(44);
  expect(idle.stop.h, "стоп 44 в высоту").toBe(44);
  expect(idle.send.w, "отправка 44 в ширину").toBe(44);
  expect(idle.send.h, "отправка 44 в высоту").toBe(44);
  expect(idle.actionsGap, "зазор между кнопками 8").toBe("8px");
  expect(idle.actionsPadRight, "правый отступ блока кнопок 2").toBe("2px");
  expect(idle.send.left - idle.stop.right, "кнопки стоят вплотную через 8").toBe(8);
  expect(idle.stop.bg, "idle: фон стопа — canvas").toBe(idle.tokens.canvas);
  expect(idle.stop.color, "idle: значок стопа — ink-soft").toBe(idle.tokens.inkSoft);
  expect(idle.stop.borderColor, "idle: рамка стопа — line-soft").toBe(idle.tokens.lineSoft);
  expect(idle.send.bg, "idle: фон отправки — canvas").toBe(idle.tokens.canvas);
  expect(idle.send.color, "idle: значок отправки — ink-soft").toBe(idle.tokens.inkSoft);

  await page.locator(".dp-composer-chat .dp-composer-input").fill("abc");
  await expect
    .poll(async () => (await measure(page)).send.disabled, { message: "текст — отправка активна" })
    .toBe(false);
  await expect
    .poll(async () => (await measure(page)).send.bg, { message: "активная отправка — accent" })
    .toBe(idle.tokens.accent);
  const filled = await measure(page);
  expect(filled.send.color, "активная отправка — accent-ink").toBe(idle.tokens.accentInk);
  expect(filled.stop.disabled, "idle: стоп так и остался погашенным").toBe(true);

  // Ход идёт: стоп красный и доступен, отправка остаётся рядом.
  await scenario(request, { steady: true });
  await page.goto("/?session=session-live");
  await expect
    .poll(async () => (await measure(page)).stop.disabled, {
      message: "running: стоп активен",
      timeout: 10_000,
    })
    .toBe(false);
  await expect
    .poll(async () => (await measure(page)).stop.bg, { message: "running: стоп красный" })
    .toBe(idle.tokens.dangerWash);
  // Плавный переход 150 мс: цвет значка и рамки тоже должен доехать до danger.
  await expect
    .poll(async () => (await measure(page)).stop.color, { message: "running: значок красный" })
    .toBe(idle.tokens.danger);
  await expect
    .poll(async () => (await measure(page)).stop.borderColor, { message: "running: рамка красная" })
    .toBe(idle.tokens.danger);
  const running = await measure(page);
  expect(running.buttons, "running: обе кнопки на месте").toEqual(["stop", "send"]);
  expect(running.stop.color, "running: значок стопа — danger").toBe(idle.tokens.danger);
  expect(running.stop.borderColor, "running: рамка стопа — danger").toBe(idle.tokens.danger);
  expect(running.stop.borderStyle, "running: рамка сплошная").toBe("solid");
  expect(
    Number.parseFloat(running.stop.borderWidth),
    "running: рамка стопа есть (макет 1.5 px; браузер округляет до пикселя)",
  ).toBeGreaterThanOrEqual(1);
  expect(running.send.disabled, "running: пустое поле — отправка погашена").toBe(true);
  expect(running.stop.w).toBe(44);
  expect(running.stop.h).toBe(44);

  await page.locator(".dp-composer-chat .dp-composer-input").fill("x");
  await expect
    .poll(async () => (await measure(page)).send.disabled, { message: "в ходе отправка активна" })
    .toBe(false);
  expect(await page.locator(".dp-composer-actions button").count(), "органов ровно два").toBe(2);

  const run2 = await measure(page);
  expect(run2.send.x, "отправка не прыгнула между состояниями").toBe(idle.send.x);
  expect(run2.send.y, "отправка не прыгнула по высоте").toBe(idle.send.y);
  expect(run2.stop.x, "стоп не прыгнул").toBe(idle.stop.x);
  expect(run2.stop.y, "стоп не прыгнул по высоте").toBe(idle.stop.y);
});

test("DEF-310: в ходе ОТПРАВИТЬ кладёт задачу в очередь; обе кнопки остаются", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 360, height: 800 });
  await scenario(request, { steady: true, queue: "ok" });
  await page.goto("/?session=session-live");
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.waitFor();
  await expect
    .poll(async () => (await measure(page)).stop.disabled, {
      message: "ход идёт — стоп активен",
      timeout: 10_000,
    })
    .toBe(false);
  await expect(page.locator(".dp-composer-actions button"), "обе кнопки в ходе").toHaveCount(2);
  const badge = page.locator(".dp-queue-badge");
  await expect(badge).toHaveText("2");

  await field.fill("В очередь из хода");
  await page.locator(".dp-composer-send").click();
  await expect
    .poll(
      async () => {
        const state = (await (await request.get("/__mock/s3")).json()) as {
          promptCalls: number;
          lastPrompt: { mode?: string; text?: string } | null;
        };
        return {
          calls: state.promptCalls,
          mode: state.lastPrompt?.mode,
          text: state.lastPrompt?.text,
        };
      },
      { message: "кнопка в ходе ушла в очередь" },
    )
    .toEqual({ calls: 1, mode: "queue", text: "В очередь из хода" });
  await expect.poll(async () => (await badge.innerText()).trim(), "бейдж вырос").toBe("3");
  expect(await field.inputValue(), "поле очищено после отправки в очередь").toBe("");
  await expect(page.locator(".dp-composer-stop-button"), "стоп остался").toBeEnabled();
  const after = await measure(page);
  expect(after.buttons, "обе кнопки на месте и после отправки").toEqual(["stop", "send"]);
  expect(after.send.disabled, "пустое поле — отправка снова погашена").toBe(true);
});

test("DEF-310: Enter IME-safe — состав не отправляет, подтверждение состава тоже; обычный Enter — очередь", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 360, height: 800 });
  await scenario(request, { steady: true, queue: "ok" });
  await page.goto("/?session=session-live");
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.waitFor();
  await expect
    .poll(async () => (await measure(page)).stop.disabled, {
      message: "ход идёт",
      timeout: 10_000,
    })
    .toBe(false);
  expect(await field.getAttribute("enterkeyhint"), "enterkeyhint=send").toBe("send");

  const calls = async () => {
    const state = (await (await request.get("/__mock/s3")).json()) as { promptCalls: number };
    return state.promptCalls;
  };

  await field.fill("состав");
  await field.evaluate((node) => {
    node.dispatchEvent(new CompositionEvent("compositionstart", { bubbles: true, data: "" }));
  });
  await field.press("Enter");
  await page.waitForTimeout(300);
  expect(await calls(), "Enter во время composition НЕ отправляет").toBe(0);

  // Safari: compositionend и Enter-подтверждение приходят подряд — короткая пауза не пускает.
  await field.evaluate((node) => {
    node.dispatchEvent(new CompositionEvent("compositionend", { bubbles: true, data: "состав" }));
  });
  await field.press("Enter");
  await page.waitForTimeout(200);
  expect(await calls(), "Enter сразу после compositionend НЕ отправляет").toBe(0);

  // Chrome/Android: nativeEvent.isComposing=true.
  await field.evaluate((node) => {
    node.dispatchEvent(
      new KeyboardEvent("keydown", {
        key: "Enter",
        isComposing: true,
        bubbles: true,
        cancelable: true,
      }),
    );
  });
  await page.waitForTimeout(200);
  expect(await calls(), "keydown с isComposing НЕ отправляет").toBe(0);

  await field.press("Enter");
  await expect
    .poll(async () => {
      const state = (await (await request.get("/__mock/s3")).json()) as {
        promptCalls: number;
        lastPrompt: { mode?: string; text?: string } | null;
      };
      return {
        calls: state.promptCalls,
        mode: state.lastPrompt?.mode,
        text: (state.lastPrompt?.text ?? "").trim(),
      };
    })
    .toEqual({ calls: 1, mode: "queue", text: "состав" });
});

test("DEF-310: авто-рост — нативный field-sizing: content, без inline-высоты, потолок 132", async ({
  page,
  request,
}) => {
  await scenario(request, { steady: false });
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-idle");
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.waitFor();

  const initial = await measure(page);
  expect(initial.fieldSizing, "нативный путь включён").toBe("content");
  expect(initial.inlineHeight, "JS не пишет inline-высоту при нативном field-sizing").toBe("");
  expect(initial.inputHeight, "одна строка — min-height 44").toBe(44);

  await field.fill(
    "В развёрнутом режиме строка ввода длинная и тянется под ширину стека, текст переносится по словам, и поле растёт. ".repeat(
      4,
    ),
  );
  const grown = await measure(page);
  expect(grown.inputHeight, "поле выросло по содержимому").toBeGreaterThan(44);
  expect(grown.inputHeight, "потолок 132").toBeLessThanOrEqual(132);
  expect(grown.inlineHeight, "нативный путь — без inline-высоты").toBe("");
  expect(grown.overflowY, "выше потолка — своя прокрутка").toBe("auto");
  expect(await field.getAttribute("data-field-sizing")).toBe("content");
});

test("DEF-310: авто-рост — запасной путь (JS) без field-sizing, пересчёт при сгибе", async ({
  page,
  request,
}) => {
  // Подменяем только пробу field-sizing: CSS-правило висит на data-атрибуте, который ставит JS,
  // поэтому запасной путь воспроизводится целиком.
  await page.addInitScript(() => {
    const original = CSS.supports.bind(CSS);
    CSS.supports = ((...args: string[]) => {
      if (args.some((arg) => arg.includes("field-sizing"))) return false;
      return (original as unknown as (...a: string[]) => boolean)(...args);
    }) as unknown as typeof CSS.supports;
  });
  await scenario(request, { steady: false });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/?session=session-idle");
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.waitFor();
  expect(await field.getAttribute("data-field-sizing"), "нативный путь выключен").toBeNull();

  const text = "один два три четыре пять шесть семь восемь";
  await field.fill(text);
  const wide = await measure(page);
  expect(wide.inlineHeight, "JS-высота задана").not.toBe("");
  expect(wide.inputHeight, "широкое поле — текст переносится").toBeGreaterThan(44);

  // Сгиб/разворот меняет ширину — высота обязана пересчитаться (ResizeObserver запасного пути).
  await page.setViewportSize({ width: 320, height: 720 });
  await expect
    .poll(async () => (await measure(page)).inputHeight, { message: "сгиб пересчитал высоту" })
    .toBeGreaterThan(wide.inputHeight);
  const narrow = await measure(page);
  expect(narrow.inputHeight, "потолок 132").toBeLessThanOrEqual(132);
  expect(narrow.inputScrollHeight, "текст не обрезан собственной прокруткой").toBeLessThanOrEqual(
    narrow.inputClientHeight + 1,
  );

  await field.fill(text.repeat(8));
  const capped = await measure(page);
  expect(capped.inputHeight, "выше потолка поле не растёт").toBeLessThanOrEqual(132);
  expect(capped.overflowY, "выше потолка — своя прокрутка").toBe("auto");
});

test("DEF-310: черновик переживает сгиб/разворот (ширина) и перезагрузку из localStorage", async ({
  page,
  request,
}) => {
  await scenario(request, { steady: false });
  await page.setViewportSize({ width: 673, height: 841 });
  await page.goto("/?session=session-idle");
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.waitFor();
  const text = "Черновик переживает сгиб и перезагрузку";
  await field.fill(text);

  await page.setViewportSize({ width: 320, height: 720 });
  await expect(field, "сгиб: текст в поле на месте").toHaveValue(text);
  await page.setViewportSize({ width: 673, height: 841 });
  await expect(field, "разворот: текст в поле на месте").toHaveValue(text);

  await page.waitForTimeout(1_200); // запись не чаще раза в секунду (DRAFT_SAVE_MS)
  const stored = await page.evaluate(() =>
    window.localStorage.getItem("dsh.phone.draft.session-idle"),
  );
  expect(stored, "черновик лежит в localStorage").toContain(text);

  await page.reload();
  const restored = page.locator(".dp-composer-chat .dp-composer-input");
  await expect(restored, "перезагрузка: черновик подставлен").toHaveValue(text);
  await expect(page.locator(".dp-composer-draft")).toContainText("Черновик восстановлен");
  expect((await measure(page)).draftRestored, "строка «Черновик восстановлен» есть").toBe(true);
});

test("DEF-310: кнопки отвечают на pointerdown (масштаб 0.94), погашенный стоп не отвечает", async ({
  page,
  request,
}) => {
  await scenario(request, { steady: false });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/?session=session-idle");
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.fill("Нажми меня");
  const send = page.locator(".dp-composer-send");
  await expect
    .poll(async () => (await measure(page)).send.disabled, { message: "отправка активна" })
    .toBe(false);

  await send.dispatchEvent("pointerdown", {
    pointerId: 1,
    pointerType: "touch",
    isPrimary: true,
    bubbles: true,
  });
  await expect(send, "pointerdown сразу помечает кнопку нажатой").toHaveAttribute(
    "data-pressed",
    "true",
  );
  await expect
    .poll(async () => await send.evaluate((node) => getComputedStyle(node).transform), {
      message: "нажатая кнопка сжата до 0.94",
    })
    .toContain("0.94");
  await send.dispatchEvent("pointerup", { pointerId: 1, pointerType: "touch", bubbles: true });
  await expect(send, "pointerup снимает флаг").not.toHaveAttribute("data-pressed", "true");
  await expect
    .poll(async () => await send.evaluate((node) => getComputedStyle(node).transform))
    .toBe("none");

  const stop = page.locator(".dp-composer-stop-button");
  expect(await stop.isDisabled(), "idle: стоп погашен").toBe(true);
  await stop.dispatchEvent("pointerdown", {
    pointerId: 2,
    pointerType: "touch",
    isPrimary: true,
    bubbles: true,
  });
  await expect(stop, "погашенный стоп не помечается нажатым").not.toHaveAttribute(
    "data-pressed",
    "true",
  );
  expect(
    await stop.evaluate((node) => getComputedStyle(node).transform),
    "погашенный стоп не масштабируется",
  ).toBe("none");
});

test("DEF-310: вне ONLINE ввод и отправка активны, стоп погашен (стык с треком A — состояние соединения)", async ({
  page,
  request,
  context,
}) => {
  await scenario(request, { steady: true });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/?session=session-live");
  await expect
    .poll(async () => (await measure(page)).stop.disabled, {
      message: "онлайн и ход идёт — стоп активен",
      timeout: 10_000,
    })
    .toBe(false);

  await context.setOffline(true);
  // Класс .dp-is-offline снят треком A (guard в JS, мёртвый CSS удалён при мерже) — классов
  // не требуем: проверяем ПОВЕДЕНИЕ — стоп гаснет, ввод и отправка остаются активными.
  await expect
    .poll(async () => (await measure(page)).stop.disabled, { message: "вне ONLINE стоп погашен" })
    .toBe(true);

  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.fill("офлайн-ввод активен");
  await expect(field, "поле принимает текст вне ONLINE").toHaveValue("офлайн-ввод активен");
  expect(
    await field.evaluate((node) => getComputedStyle(node).pointerEvents),
    "поле не погашено pointer-events",
  ).not.toBe("none");
  await expect
    .poll(async () => (await measure(page)).send.disabled, {
      message: "вне ONLINE отправка активна (локальная очередь — трек A)",
    })
    .toBe(false);
  const offline = await measure(page);
  expect(offline.buttons, "обе кнопки на месте вне ONLINE").toEqual(["stop", "send"]);

  await context.setOffline(false);
});
