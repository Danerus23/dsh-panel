import { expect, test, type Page } from "@playwright/test";

// ВОЛНА 8, ТРЕК A — жесты/переходы (PROPOSAL §«Волны 15.12» трек A, этап 4):
//   4.1 интерактивная шторка: drag 1:1, rubber-band вверх, закрытие по скорости, spring-возврат;
//   4.3 View Transitions: popstate-реверс (назад из сессии — то же API, обратное направление)
//       и запасной CSS-путь (API нет) с обратным сдвигом;
//   4.4 оптимистичная отправка: сообщение сразу в ленте, поле очищено; отказ возвращает текст
//       (rollback); принятая задача даёт тост «Отмена» (undo через существующий remove очереди);
//   4.5 anchor positioning: bell/значок связи привязаны CSS-якорём, панель в экране; запасной
//       путь (браузер не умеет) — прежний JS-кламп.
//
// Числа норм: порог 64 px (D11 §2.2), spring 240 мс (`linear()`), выезд 150 мс, цели ≥44.

type VtSpy = { calls: number; names: string[] };

async function spyViewTransitions(page: Page, api: boolean): Promise<void> {
  await page.addInitScript((enabled: boolean) => {
    const w = window as unknown as { __vt: VtSpy };
    w.__vt = { calls: 0, names: [] };
    if (!enabled) {
      Object.defineProperty(document, "startViewTransition", {
        configurable: true,
        value: undefined,
      });
      return;
    }
    const native = document.startViewTransition?.bind(document);
    if (typeof native !== "function") return;
    Object.defineProperty(document, "startViewTransition", {
      configurable: true,
      value: (callback: () => void) => {
        w.__vt.calls += 1;
        const transition = native(callback);
        const collect = () => {
          const names = document
            .getAnimations()
            .map(
              (animation) =>
                (animation as unknown as { animationName?: string }).animationName ?? "",
            )
            .filter((name) => name.startsWith("dp-screen-in"));
          if (names.length > 0) w.__vt.names = names;
          else requestAnimationFrame(collect);
        };
        requestAnimationFrame(collect);
        return transition;
      },
    });
  }, api);
}

async function vt(page: Page): Promise<VtSpy> {
  await expect
    .poll(async () => page.evaluate(() => Boolean((window as unknown as { __vt?: VtSpy }).__vt)))
    .toBe(true);
  return page.evaluate(() => (window as unknown as { __vt: VtSpy }).__vt);
}

const OPEN_SETTINGS = "/?settings=1";

async function openSettings(page: Page): Promise<void> {
  await page.goto(OPEN_SETTINGS);
  await expect(page.getByRole("dialog")).toBeVisible();
  // Въезд листа — 200 мс: жест меряем уже по неподвижной шапке (иначе палец попадает по скрайму).
  await page.waitForTimeout(300);
}

async function sheetHead(page: Page): Promise<{ x: number; y: number }> {
  const box = await page.locator(".dp-sheet-head").boundingBox();
  expect(box, "шапка листа измеряется").not.toBeNull();
  return { x: box!.x + box!.width / 2, y: box!.y + box!.height / 2 };
}

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: {
      authed: true,
      lang: "ru",
      list: "ok",
      pair: "ok",
      question: "none",
      queue: "ok",
      task: "ok",
    },
  });
});

test.describe("4.1 шторка: жест", () => {
  test("drag 1:1 за пальцем; медленный недобор — spring-возврат linear() 240 мс", async ({
    page,
  }) => {
    await openSettings(page);
    const dialog = page.getByRole("dialog");
    const head = await sheetHead(page);

    await page.mouse.move(head.x, head.y);
    await page.mouse.down();
    await page.mouse.move(head.x, head.y + 40, { steps: 4 });
    // Пока держим — лист стоит ровно там, где палец (1:1), без transition.
    await expect
      .poll(async () => dialog.evaluate((node) => (node as HTMLElement).style.translate))
      .toBe("0px 40px");

    // Медленно добираем до 48 px (< 64) — скорость мала, порог не достигнут.
    for (let step = 1; step <= 4; step += 1) {
      await page.mouse.move(head.x, head.y + 40 + step * 2);
      await page.waitForTimeout(40);
    }
    await page.mouse.up();

    const shape = await dialog.evaluate((node) => {
      const style = (node as HTMLElement).style;
      return { transition: style.transition, translate: style.translate };
    });
    expect(shape.transition, "возврат — spring-кривая linear()").toContain("linear(");
    expect(shape.transition).toContain("240ms");
    await expect(dialog, "недобор порога лист не закрывает").toBeVisible();
    // После возврата инлайн-стили сняты: лист снова в своей позиции.
    await expect
      .poll(async () => dialog.evaluate((node) => (node as HTMLElement).style.translate))
      .toBe("");
  });

  test("вверх — rubber-band: лист идёт меньше пальца и не уходит за верх", async ({ page }) => {
    await page.goto("/");
    await page.getByRole("button", { name: "Приложение" }).click();
    const dialog = page.getByRole("dialog");
    await expect(dialog).toBeVisible();
    await page.waitForTimeout(300);
    const head = await sheetHead(page);
    const height = await dialog.evaluate((node) => node.getBoundingClientRect().height);

    await page.mouse.move(head.x, head.y);
    await page.mouse.down();
    await page.mouse.move(head.x, head.y - 100, { steps: 8 });
    const translate = await dialog.evaluate((node) => (node as HTMLElement).style.translate);
    const match = /^0px (-?[\d.]+)px$/u.exec(translate);
    expect(match, `translate вверх: ${translate}`).not.toBeNull();
    const offset = Number.parseFloat(match![1]!);
    expect(offset, "вверх — отрицательное смещение").toBeLessThan(0);
    expect(Math.abs(offset), "rubber-band: меньше сдвига пальца (100)").toBeLessThan(100);
    expect(Math.abs(offset), "rubber-band не сильнее 0.55·высоты").toBeLessThan(height * 0.55);
    await page.mouse.up();
    await expect(dialog).toBeVisible();
  });

  test("быстрый короткий свайп вниз закрывает по скорости (меньше порога 64)", async ({ page }) => {
    await openSettings(page);
    const dialog = page.getByRole("dialog");
    const head = await sheetHead(page);

    // Ставим порог: 20 px (< 64) за 15 мс → ≈1.3 px/мс, выше порога скорости 0.5.
    await page.mouse.move(head.x, head.y);
    await page.mouse.down();
    // Короткий быстрый рывок: два отрезка подряд без паузы → скорость ≫ 0.5 px/мс.
    await page.mouse.move(head.x, head.y + 10);
    await page.mouse.move(head.x, head.y + 20);
    await page.mouse.up();

    await expect(dialog).toHaveCount(0, { timeout: 2_000 });
  });

  test("reduce: лист за пальцем не идёт; порог тем же путём закрывает", async ({ browser }) => {
    const context = await browser.newContext({
      viewport: { width: 360, height: 800 },
      reducedMotion: "reduce",
    });
    const page = await context.newPage();
    await openSettings(page);
    const dialog = page.getByRole("dialog");
    const head = await sheetHead(page);

    await page.mouse.move(head.x, head.y);
    await page.mouse.down();
    // Медленно (скорость мала): reduce-путь не закрывает недобор, порог 64 — закрывает.
    for (let step = 1; step <= 4; step += 1) {
      await page.mouse.move(head.x, head.y + step * 10);
      await page.waitForTimeout(40);
    }
    expect(
      await dialog.evaluate((node) => (node as HTMLElement).style.translate),
      "reduce: без следования за пальцем",
    ).toBe("");
    await page.mouse.up();
    await expect(dialog).toBeVisible();

    await page.mouse.move(head.x, head.y);
    await page.mouse.down();
    await page.mouse.move(head.x, head.y + 100, { steps: 8 });
    await page.mouse.up();
    await expect(dialog).toHaveCount(0, { timeout: 2_000 });
    await context.close();
  });
});

test.describe("4.3 View Transitions: popstate-реверс и запасной путь", () => {
  test("назад браузером из сессии — то же API, обратное направление", async ({ page }) => {
    await spyViewTransitions(page, true);
    await page.goto("/");
    await page.getByRole("link", { name: /Починить калитку/u }).click();
    await expect(page).toHaveURL(/session=session-live/u);
    await expect.poll(async () => (await vt(page)).calls).toBe(1);

    await page.goBack();
    await expect(page).toHaveURL(/\/$/u);
    await expect.poll(async () => (await vt(page)).calls).toBe(2);
    await expect.poll(async () => (await vt(page)).names).toContain("dp-screen-in-back");
  });

  test("API нет — назад это запасной CSS с обратным сдвигом 8 px", async ({ page }) => {
    await spyViewTransitions(page, false);
    await page.goto("/");
    await page.getByRole("link", { name: /Починить калитку/u }).click();
    await expect(page).toHaveURL(/session=session-live/u);

    await page.goBack();
    await expect(page).toHaveURL(/\/$/u);
    const main = page.locator("main");
    await expect(main).toHaveClass(/dp-enter/u, { timeout: 2_000 });
    const shape = await main.evaluate((node) => {
      const style = getComputedStyle(node);
      return {
        name: style.animationName,
        duration: style.animationDuration,
        nav: document.documentElement.dataset.nav,
        shift: style.getPropertyValue("--dp-enter-x").trim(),
      };
    });
    expect(shape.nav).toBe("back");
    expect(shape.shift).toBe("-8px");
    expect(shape.name).toBe("dp-enter");
    expect(shape.duration).toBe("0.15s");
    expect((await vt(page)).calls, "API не звали").toBe(0);
  });
});

test.describe("4.4 оптимистичная отправка", () => {
  test("сообщение сразу в ленте, поле очищено; принято — тост «Отмена» убирает новый пункт очереди", async ({
    page,
    request,
  }) => {
    await request.post("/__mock/scenario", { data: { task: "slow", queue: "ok" } });
    await request.post("/__mock/s3-reset");
    await page.goto("/?session=session-live");
    const field = page.locator(".dp-composer-chat .dp-composer-input");
    const text = "Оптимистичная задача в очередь";
    await field.fill(text);
    await page.getByRole("button", { name: "Отправить задачу" }).click();

    // СРАЗУ: сообщение в ленте оптимистичной строкой, поле пустое (пока дверь думает 1,2 с).
    const optimistic = page.locator('[data-optimistic="on"]');
    await expect(optimistic).toBeVisible();
    await expect(optimistic).toContainText(text);
    await expect(field).toHaveValue("");

    // Ответ `accepted` + перечитка очереди: строка снята, тост с «Отменой» на месте.
    await expect(optimistic).toHaveCount(0, { timeout: 5_000 });
    const toast = page.locator(".dp-toast-undo");
    await expect(toast).toBeVisible();
    await expect(toast.getByRole("button", { name: "Отмена" })).toBeVisible();

    // Undo — существующий remove очереди: новый пункт ушёл, исходные два на месте.
    await toast.getByRole("button", { name: "Отмена" }).click();
    await expect(toast).toHaveCount(0);
    await expect
      .poll(async () => {
        const answer = await request.get("/__mock/s3");
        const body = (await answer.json()) as { queue: { text: string }[] };
        return body.queue.map((item) => item.text);
      })
      .toEqual(["Сначала посмотри журнал сборки.", "Потом почини два упавших теста."]);
  });

  test("отказ — rollback: строка снята, текст вернулся в пустое поле (новый набор не тронут)", async ({
    page,
    request,
  }) => {
    await request.post("/__mock/scenario", { data: { task: "not-taken" } });
    await request.post("/__mock/s3-reset");
    // Отказ приходит через 500 мс: оптимистичная строка видна, затем снимается.
    await page.route("**/api/phone/prompt", async (route) => {
      await new Promise((resolve) => setTimeout(resolve, 500));
      await route.continue();
    });
    await page.goto("/?session=session-live");
    const field = page.locator(".dp-composer-chat .dp-composer-input");
    const text = "Текст, который обязан вернуться";
    await field.fill(text);
    await page.getByRole("button", { name: "Отправить задачу" }).click();

    const optimistic = page.locator('[data-optimistic="on"]');
    await expect(optimistic).toContainText(text);
    await expect(field).toHaveValue("");

    await expect(optimistic).toHaveCount(0, { timeout: 5_000 });
    await expect(field, "rollback: текст вернулся").toHaveValue(text);
    await expect(field, "фокус/текст не потеряны").toBeEditable();
  });
});

test.describe("4.5 anchor positioning: bell и значок связи", () => {
  test("bell: CSS-якорь (где умеет) держит панель в экране; запасной путь — кламп", async ({
    page,
    request,
  }) => {
    await request.post("/__mock/scenario", { data: { question: "single" } });
    await page.setViewportSize({ width: 320, height: 700 });
    await page.goto("/");
    const capable = await page.evaluate(() => CSS.supports("anchor-name: --dp-anchor-check"));
    const bell = page.getByRole("button", { name: "Ждут ответа: 1" });
    await expect(bell).toBeVisible();
    await bell.click();
    const panel = page.locator("#dp-waiting-panel");
    await expect(panel).toBeVisible();
    if (capable) {
      await expect(bell).toHaveClass(/anchor-on/u);
      await expect(panel).toHaveClass(/anchor-on/u);
      expect(
        await panel.evaluate((node) => getComputedStyle(node).positionAnchor),
        "панель привязана к колокольчику CSS-якорём",
      ).toBe("--dp-waiting-bell");
    } else {
      await expect(panel).not.toHaveClass(/anchor-on/u);
    }
    const box = await panel.boundingBox();
    expect(box, "панель измеряется").not.toBeNull();
    expect(box!.x, "левый край не за экраном").toBeGreaterThanOrEqual(0);
    expect(box!.x + box!.width, "правый край не за экраном").toBeLessThanOrEqual(321);
  });

  test("значок связи: popover в экране на 320 px и на запасном пути (CSS.supports=false)", async ({
    page,
    request,
  }) => {
    await page.addInitScript(() => {
      const original = CSS.supports.bind(CSS);
      CSS.supports = ((property: string, value?: string) => {
        const name = String(property);
        if (name.includes("anchor")) return false;
        return value === undefined ? original(property) : original(property, value);
      }) as typeof CSS.supports;
    });
    await request.post("/__mock/scenario", { data: { question: "none" } });
    await page.setViewportSize({ width: 320, height: 700 });
    await page.goto("/");
    await page.locator(".conn").first().click();
    const pop = page.locator(".conn-pop");
    await expect(pop).toBeVisible();
    await expect(pop, "запасной путь: JS-кламп, класса anchor-on нет").not.toHaveClass(
      /anchor-on/u,
    );
    await expect(pop, "запасной путь выставил inline-позицию").toHaveAttribute(
      "style",
      /left:\s*\d+px/u,
    );
    const box = await pop.boundingBox();
    expect(box).not.toBeNull();
    expect(box!.x).toBeGreaterThanOrEqual(0);
    expect(box!.x + box!.width).toBeLessThanOrEqual(321);
  });
});
