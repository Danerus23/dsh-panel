import { expect, test, type APIRequestContext, type Page } from "@playwright/test";

// DEF-298/296-idle + DEF-310 (вердикт №2 владельца 15.12.2026, макеты composer-idle / composer-running):
//   * композер — плавающая КАРТОЧКА: radius 24, elev-2, border line-soft; ширина = стек−32 (DEF-293);
//   * ОБЕ кнопки всегда рядом: СТОП и ОТПРАВИТЬ (44×44). В ходе стоп активен, после turn-end и в
//     простое — погашен (disabled); отправка не прыгает и в ходе кладёт задачу в очередь;
//   * очередь — лёгкий чип 36 px: «В очереди» + бейдж-число + шеврон; зазор 8 до композера;
//     прежняя полная карточка очереди (DEF-298 до вердикта) не рисуется;
//   * счётчик знаков — ТОЛЬКО при >80% предела (4000 → порог 3200);
//   * скрепка — внутри поля слева;
//   * инвариант DEF-296 (вердикт B 20:5x): очередь во время хода сохранена ЧЕРЕЗ ENTER в поле —
//     enterkeyhint="send", IME-safe (composition не отправляет), путь task.send("queue").
//
// Тест живёт отдельным файлом: это named-норма композера; прежний rational-B (один слот) заменён
// вердиктом №2 — это эволюция, не регресс.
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

async function promptState(page: Page) {
  const response = await page.request.get("/__mock/s3");
  const state = (await response.json()) as {
    promptCalls: number;
    lastPrompt: { mode?: string; text?: string } | null;
  };
  return state;
}

test.afterEach(async ({ request }) => {
  await request.post("/__mock/scenario", { data: { steady: false, liveRunning: true } });
  await request.post("/__mock/s3-reset", { data: {} });
});

test("DEF-298 B: композер — плавающая карточка radius 24, тень elev-2, border line-soft; ширина = стек−32", async ({
  page,
  request,
}) => {
  await scenario(request, { steady: true });
  for (const [width, height] of [
    [360, 800],
    [904, 900],
  ] as Array<[number, number]>) {
    await page.setViewportSize({ width, height });
    await page.goto("/?session=session-live");
    await page.locator(".dp-composer-chat").waitFor();

    const m = await page.evaluate(() => {
      const composer = document.querySelector(".dp-composer-chat") as HTMLElement;
      const stack = document.querySelector(".dp-bottom-session") as HTMLElement;
      const style = getComputedStyle(composer);
      const probe = document.createElement("div");
      probe.style.backgroundColor = "var(--dp-card)";
      probe.style.borderColor = "var(--dp-line-soft)";
      document.body.appendChild(probe);
      const card = getComputedStyle(probe).backgroundColor;
      const lineSoft = getComputedStyle(probe).borderColor;
      probe.remove();
      return {
        composerWidth: Math.round(composer.getBoundingClientRect().width),
        stackWidth: Math.round(stack.getBoundingClientRect().width),
        radius: style.borderTopLeftRadius,
        shadow: style.boxShadow,
        borderWidth: style.borderTopWidth,
        borderStyle: style.borderTopStyle,
        borderColor: style.borderTopColor,
        background: style.backgroundColor,
        card,
        lineSoft,
      };
    });

    expect(m.radius, `${width}: радиус карточки 24`).toBe("24px");
    expect(m.shadow, `${width}: карточка с тенью elev-2 (blur 28)`).toContain("28px");
    expect(m.shadow, `${width}: тень не «none»`).not.toBe("none");
    expect(m.borderWidth, `${width}: border 1px`).toBe("1px");
    expect(m.borderStyle, `${width}: border solid`).toBe("solid");
    expect(m.borderColor, `${width}: border = line-soft`).toBe(m.lineSoft);
    expect(m.background, `${width}: фон = card`).toBe(m.card);
    expect(
      Math.abs(m.composerWidth - (m.stackWidth - 32)),
      `${width}: ширина композера = стек − 32 (${m.composerWidth} при стеке ${m.stackWidth})`,
    ).toBeLessThanOrEqual(2);
  }
});

test("DEF-310/298: две кнопки всегда — в ходе стоп активен, после хода погашен; отправка на месте (44×44)", async ({
  page,
  request,
}) => {
  await page.setViewportSize({ width: 390, height: 844 });

  const boxes = async () =>
    page.evaluate(() => {
      const box = (selector: string) => {
        const node = document.querySelector(selector);
        if (!(node instanceof HTMLElement)) return null;
        const r = node.getBoundingClientRect();
        return {
          x: Math.round(r.x),
          y: Math.round(r.y),
          w: Math.round(r.width),
          h: Math.round(r.height),
        };
      };
      return {
        stop: box(".dp-composer-stop-button"),
        send: box(".dp-composer-send"),
        organs: document.querySelectorAll(".dp-composer-actions button").length,
      };
    });

  // Ход идёт: обе кнопки на месте, стоп активен.
  await scenario(request, { steady: true });
  await page.goto("/?session=session-live");
  await page.locator(".dp-composer-stop-button").waitFor({ timeout: 10_000 });
  await expect(page.locator(".dp-composer-stop-button"), "ход идёт — стоп активен").toBeEnabled();
  const running = await boxes();
  expect(running.organs, "обе кнопки всегда").toBe(2);
  expect(running.stop, "стоп есть").not.toBeNull();
  expect(running.send, "отправка есть и в ходе").not.toBeNull();
  expect(running.stop!.w, "стоп 44 в ширину").toBe(44);
  expect(running.stop!.h, "стоп 44 в высоту").toBe(44);
  expect(running.send!.w, "отправка 44 в ширину").toBe(44);
  expect(running.send!.h, "отправка 44 в высоту").toBe(44);
  expect(running.send!.x - (running.stop!.x + running.stop!.w), "зазор кнопок 8").toBe(8);

  // Ход закончился: стоп остаётся, но погашен; отправка не сдвигается (слот не прыгает).
  await scenario(request, { steady: false });
  await page.goto("/?session=session-live");
  await expect(page.locator(".dp-composer-stop-button"), "после хода стоп погашен").toBeDisabled({
    timeout: 10_000,
  });
  await expect(page.locator(".dp-composer-send")).toBeVisible();
  const idle = await boxes();
  expect(idle.organs, "обе кнопки всегда").toBe(2);
  expect(idle.send, "отправка на месте").toEqual(running.send);
  expect(idle.stop, "стоп на месте (не исчезает)").toEqual(running.stop);
});

test("DEF-298 B: очередь — чип 36 px с бейджем и шевроном, зазор 8 до композера, без полной карточки", async ({
  page,
  request,
}) => {
  await scenario(request, { queue: "ok" });
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-live");
  const row = page.locator(".dp-queue-row");
  await expect(row).toBeVisible();

  const m = await page.evaluate(() => {
    const row = document.querySelector(".dp-queue-row") as HTMLElement;
    const chip = document.querySelector(".dp-queue-chip") as HTMLElement;
    const badge = document.querySelector(".dp-queue-badge") as HTMLElement;
    const label = document.querySelector(".dp-queue-label") as HTMLElement;
    const chevron = document.querySelector(".dp-queue-chevron") as HTMLElement;
    const container = document.querySelector(".dp-queue") as HTMLElement;
    const composer = document.querySelector(".dp-composer-chat") as HTMLElement;
    const style = getComputedStyle(row);
    const containerStyle = getComputedStyle(container);
    const box = row.getBoundingClientRect();
    const probe = document.createElement("div");
    probe.style.backgroundColor = "var(--dp-card)";
    document.body.appendChild(probe);
    const card = getComputedStyle(probe).backgroundColor;
    probe.remove();
    const above = document.elementFromPoint(
      Math.round(box.left + box.width / 2),
      Math.round(box.top - 3),
    );
    return {
      height: Math.round(box.height * 10) / 10,
      radius: style.borderTopLeftRadius,
      borderWidth: style.borderTopWidth,
      background: style.backgroundColor,
      card,
      label: label.textContent?.trim() ?? "",
      badge: badge.textContent?.trim() ?? "",
      badgeVisible: badge.getBoundingClientRect().width > 0,
      chevron: chevron.getBoundingClientRect().width,
      rowWidth: Math.round(box.width),
      chipWidth: Math.round(chip.getBoundingClientRect().width),
      composerWidth: Math.round(composer.getBoundingClientRect().width),
      gap: Math.round(
        composer.getBoundingClientRect().top - container.getBoundingClientRect().bottom,
      ),
      containerBackground: containerStyle.backgroundColor,
      containerBorder: containerStyle.borderTopWidth,
      containerShadow: containerStyle.boxShadow,
      // Невидимое расширение чипа до цели 44 по высоте (визуал 36 — решение владельца).
      hitAbove: above?.closest(".dp-queue-row") !== null,
    };
  });

  expect(m.height, "чип 36 px высотой").toBe(36);
  expect(m.radius, "чип — пилюля radius 18").toBe("18px");
  expect(m.borderWidth, "рамка чипа 1px").toBe("1px");
  expect(m.background, "фон чипа = card").toBe(m.card);
  expect(m.label, "подпись чипа").toBe("В очереди");
  expect(m.badge, "бейдж — число очереди").toBe("2");
  expect(m.badgeVisible, "бейдж виден").toBe(true);
  expect(m.chevron, "шеврон 18 px").toBe(18);
  expect(m.rowWidth, "чип той же ширины, что карточка-композер (стек−32)").toBe(m.composerWidth);
  expect(m.gap, "зазор чип → композер = 8").toBe(8);
  expect(m.containerBackground, "полной карточки очереди нет: контейнер прозрачен").toBe(
    "rgba(0, 0, 0, 0)",
  );
  expect(m.containerBorder, "у контейнера нет рамки").toBe("0px");
  expect(m.containerShadow, "у контейнера нет тени").toBe("none");
  expect(m.hitAbove, "цель по высоте расширена невидимо до 44 (тап на 3 px выше чипа)").toBe(true);
  // Читалке — одна связная фраза (визуальный чип aria-hidden, sr-only текст — имя органа).
  await expect(page.getByRole("button", { name: "В очереди: 2" })).toBeVisible();
});

test("DEF-298 B: счётчик знаков — только при >80% предела (4000 → 3201), скрепка внутри слева", async ({
  page,
  request,
}) => {
  await scenario(request, {});
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-live");
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.waitFor();

  // Скрепка — ВНУТРИ карточки слева.
  const attach = await page.evaluate(() => {
    const composer = document.querySelector(".dp-composer-chat") as HTMLElement;
    const area = document.querySelector(".dp-composer-chat .dp-composer-field") as HTMLElement;
    const button = document.querySelector(
      ".dp-composer-chat .dp-composer-attach",
    ) as HTMLElement | null;
    if (button === null) return null;
    const c = composer.getBoundingClientRect();
    const a = area.getBoundingClientRect();
    const b = button.getBoundingClientRect();
    return {
      insideField: area.contains(button),
      leftOfField: b.left >= a.left - 1 && b.left + b.width <= a.left + 48,
      leftOfComposer: b.left >= c.left,
      w: Math.round(b.width),
      h: Math.round(b.height),
    };
  });
  expect(attach, "скрепка есть в сессии (фото-дверь)").not.toBeNull();
  expect(attach!.insideField, "скрепка внутри поля").toBe(true);
  expect(attach!.leftOfField, "скрепка слева внутри поля").toBe(true);
  expect(attach!.leftOfComposer, "скрепка внутри карточки").toBe(true);
  expect(attach!.w, "цель скрепки 44 в ширину").toBe(44);
  expect(attach!.h, "цель скрепки 44 в высоту").toBe(44);

  // До 80% счётчика нет вовсе; ровно 3200 — ещё нет; 3201 — появился.
  await field.fill("а".repeat(3200));
  await expect(page.locator(".dp-composer-counter"), "ровно 80% — счётчика ещё нет").toHaveCount(0);
  await field.fill("а".repeat(3201));
  await expect(page.locator(".dp-composer-counter"), ">80% — счётчик появился").toBeVisible();
  await expect(page.locator(".dp-composer-counter")).toHaveText("3201 / 4000");
  await field.fill("а".repeat(100));
  await expect(
    page.locator(".dp-composer-counter"),
    "снова далеко от предела — счётчика нет",
  ).toHaveCount(0);
});

test("DEF-296/B: Enter в ходе кладёт задачу в очередь (enterkeyhint=send, IME-safe), поле очищается", async ({
  page,
  request,
}) => {
  await scenario(request, { steady: true });
  await page.setViewportSize({ width: 360, height: 800 });
  await page.goto("/?session=session-live");
  await page.locator(".dp-composer-stop-button").waitFor({ timeout: 10_000 });
  const field = page.locator(".dp-composer-chat .dp-composer-input");
  await field.waitFor();

  const queueBadge = async () => (await page.locator(".dp-queue-badge").innerText()).trim();
  expect(await queueBadge(), "очередь до отправки").toBe("2");
  expect(await field.getAttribute("enterkeyhint"), "enterkeyhint=send").toBe("send");

  // ENTER В ХОДЕ = ОЧЕРЕДЬ: тот же путь task.send("queue"), ввод не блокируется.
  await field.fill("В очередь из хода");
  await field.press("Enter");
  await expect
    .poll(async () => {
      const state = await promptState(page);
      return {
        calls: state.promptCalls,
        mode: state.lastPrompt?.mode,
        text: state.lastPrompt?.text,
      };
    })
    .toEqual({ calls: 1, mode: "queue", text: "В очередь из хода" });
  await expect.poll(queueBadge, "бейдж вырос на 1").toBe("3");
  expect(await field.inputValue(), "поле очищено после отправки в очередь").toBe("");
  await expect(page.locator(".dp-composer-stop-button"), "стоп остался в слоте").toBeVisible();
  await expect(
    page.locator(".dp-composer-send"),
    "отправка рядом видна и в ходе (вердикт №2: обе кнопки всегда)",
  ).toBeVisible();
  await expect(page.locator(".dp-composer-stop-button"), "стоп остался и доступен").toBeEnabled();
  // IME: во время состава Enter принадлежит вводу и НЕ отправляет.
  await field.fill("состав");
  await field.evaluate((node) => {
    node.dispatchEvent(new CompositionEvent("compositionstart", { bubbles: true, data: "" }));
  });
  await field.press("Enter");
  await page.waitForTimeout(300);
  expect((await promptState(page)).promptCalls, "Enter во время composition НЕ отправляет").toBe(1);

  // Safari-случай: compositionend и Enter-подтверждение приходят подряд — короткая пауза не даёт
  // подтверждению состава уйти в отправку; следующее (человеческое) Enter отправляет.
  await field.evaluate((node) => {
    node.dispatchEvent(new CompositionEvent("compositionend", { bubbles: true, data: "состав" }));
  });
  await field.press("Enter");
  await page.waitForTimeout(200);
  expect(
    (await promptState(page)).promptCalls,
    "Enter сразу после compositionend НЕ отправляет",
  ).toBe(1);

  // Явный isComposing=true тоже не отправляет (Chrome/Android отдают его в nativeEvent).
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
  expect((await promptState(page)).promptCalls, "keydown с isComposing НЕ отправляет").toBe(1);

  // А обычное Enter после состава — отправляет тот же черновик в очередь.
  await field.press("Enter");
  await expect
    .poll(async () => {
      const state = await promptState(page);
      return {
        calls: state.promptCalls,
        mode: state.lastPrompt?.mode,
        text: (state.lastPrompt?.text ?? "").trim(),
      };
    })
    .toEqual({ calls: 2, mode: "queue", text: "состав" });
  await expect.poll(queueBadge, "бейдж вырос ещё на 1").toBe("4");
});
