import { chromium, expect, test } from "@playwright/test";
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { BASE_URL } from "./base";

test.describe("t45 шапка и стек", () => {
  for (const [w, h] of [
    [320, 720],
    [390, 844],
    [673, 841],
    [820, 1180],
  ] as const) {
    test(`шапка в две строки, h1 виден — ${w}`, async ({ page }) => {
      await page.setViewportSize({ width: w, height: h });
      await page.goto("/?session=session-live");
      const h1 = page.locator(".dp-page-session header h1");
      await expect(h1).toBeVisible();
      await expect(h1).toHaveText("Починить калитку");
      const box = await page.evaluate(() => {
        const head = document.querySelector(".dp-page-session header.dp-head") as HTMLElement;
        const title = document.querySelector(".dp-page-session header h1") as HTMLElement;
        const meta = document.querySelector(".dp-page-session header .dp-meta") as HTMLElement;
        const note = document.querySelector(
          ".dp-page-session header .dp-note",
        ) as HTMLElement | null;
        const a = title.getBoundingClientRect();
        const b = meta.getBoundingClientRect();
        return {
          metaPosition: getComputedStyle(meta).position,
          notePosition: note ? getComputedStyle(note).position : "static",
          titleBottom: a.bottom,
          metaTop: b.top,
          right: document.documentElement.scrollWidth,
          width: innerWidth,
          headDisplay: getComputedStyle(head).display,
        };
      });
      expect(box.metaPosition).toBe("static");
      expect(box.notePosition).toBe("static");
      expect(box.headDisplay).toBe("grid");
      expect(box.titleBottom).toBeLessThanOrEqual(box.metaTop + 1);
      expect(box.right).toBeLessThanOrEqual(box.width);
    });
  }

  test("стек 125/140, отправка 44 и не накрыта", async ({ page, request }) => {
    // Стенд (найдено воротами волны 2, t4): карточка очереди приходит кадром живого потока, а её
    // наличие зависит от сценария соседнего спека (t11 оставляет `queue: "empty"`) — в порядке
    // t11 → t45 `.dp-queue` был null. Свой сценарий и ожидание карточки делают проверку независимой.
    await request.post("/__mock/scenario", {
      data: {
        authed: true,
        lang: "ru",
        list: "ok",
        pair: "ok",
        queue: "ok",
        question: "none",
        task: "ok",
      },
    });
    for (const [w, h, want] of [
      [390, 844, 125],
      [320, 720, 140],
    ] as const) {
      await page.setViewportSize({ width: w, height: h });
      await page.goto("/?session=session-live");
      await page.locator(".dp-composer textarea").waitFor();
      // DEF-293: отправка живёт в слоте ПОСЛЕ хода; пока идёт ход, в слоте стоп — ждём отправку.
      await page.locator(".dp-composer-send").waitFor({ timeout: 10_000 });
      await page.locator(".dp-queue").waitFor();
      const m = await page.evaluate(() => {
        const stack = document.querySelector(".dp-bottom-session") as HTMLElement;
        const send = document.querySelector(".dp-composer-send") as HTMLElement;
        const queue = document.querySelector(".dp-queue") as HTMLElement;
        const s = send.getBoundingClientRect();
        const q = queue.getBoundingClientRect();
        return {
          h: Math.round(stack.getBoundingClientRect().height),
          w: Math.round(s.width),
          sendBottom: s.bottom,
          queueBottom: q.bottom,
        };
      });
      expect(m.h).toBe(want);
      expect(m.w).toBe(44);
      expect(m.sendBottom).toBeLessThanOrEqual(h);
      expect(m.queueBottom).toBeLessThanOrEqual(m.sendBottom);
    }
  });

  test("мета шапки обычная, пилюля у статуса хода, «Вопрос агента»", async ({ page, request }) => {
    await request.post("/__mock/scenario", {
      data: { question: "single", questionSession: "session-live" },
    });
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto("/?session=session-live");
    const meta = page.locator(".dp-page-session header .dp-meta");
    await expect(meta).toBeVisible();
    const normal = await meta.evaluate((n) => {
      const s = getComputedStyle(n);
      return {
        bg: s.backgroundColor,
        radius: s.borderRadius,
        border: s.borderTopWidth,
        fs: s.fontSize,
        lh: s.lineHeight,
      };
    });
    expect(normal.bg).toBe("rgba(0, 0, 0, 0)");
    expect(normal.border).toBe("0px");
    expect(normal.fs).toBe("13px");
    expect(normal.lh).toBe("18.85px");
    await expect(page.locator(".dp-qi__label").first()).toContainText("Вопрос агента");
    await page.goto("/?design=1&session=design-live");
    // DEF-276: метка хода — шапка блока; группа вызовов — отдельная строка со своим фоном.
    const turn = page.locator(".dp-page-session .dp-turn-block").first();
    await expect(turn).toBeVisible();
    // Живой ход уже открыт; завершённый — закрыт: раскрываем только если закрыт.
    if ((await turn.locator(".dp-turn-details").getAttribute("open")) === null)
      await turn.locator(".dp-turn-sum").click();
    const group = turn.locator(".dp-tg").first();
    await expect(group).toBeVisible();
    const pill = await group.evaluate((n) => {
      const s = getComputedStyle(n);
      return { bg: s.backgroundColor, radius: s.borderRadius };
    });
    expect(pill.radius).toBe("6px");
    expect(pill.bg).not.toBe("rgba(0, 0, 0, 0)");
  });
  // DEF-265 (приёмка 12.12, кадры own-03/04): в УСТАНОВЛЕННОМ приложении (standalone) над шапкой
  // списка висела чёрная полоса 60 px — t38-й отступ `.dp-page-chats` сверху. Окно WebAPK уже ниже
  // статус-бара, поэтому отступ второй раз не нужен. Настоящий standalone даёт окно `--app=`
  // (matchMedia display-mode: standalone = true), в нём и меряем; браузерный путь проверяют тесты выше.
  test("DEF-265: standalone-список — шапка приклеена, полосы над ней нет", async () => {
    const userDataDir = mkdtempSync(join(tmpdir(), "dsh-standalone-"));
    const context = await chromium.launchPersistentContext(userDataDir, {
      channel: "msedge",
      headless: true,
      viewport: { width: 360, height: 800 },
      args: [`--app=${BASE_URL}/`, "--window-size=360,800"],
    });
    try {
      const page = context.pages()[0] ?? (await context.waitForEvent("page"));
      await page.request.post(`${BASE_URL}/__mock/scenario`, {
        data: { authed: true, lang: "ru" },
      });
      await page.goto(`${BASE_URL}/`);
      await page.waitForSelector(".dp-page.dp-page-chats .dp-head");

      // Standalone-подпись WebAPK: системные полосы сверху/снизу по 48 px.
      const cdp = await context.newCDPSession(page);
      await cdp.send("Emulation.setSafeAreaInsetsOverride", {
        insets: { top: 48, left: 0, bottom: 48, right: 0 },
      });
      await page.waitForTimeout(300);

      const list = await page.evaluate(() => {
        const pageEl = document.querySelector(".dp-page.dp-page-chats") as HTMLElement;
        const head = document.querySelector(".dp-page.dp-page-chats .dp-head") as HTMLElement;
        return {
          standalone: matchMedia("(display-mode: standalone)").matches,
          pagePadTop: getComputedStyle(pageEl).paddingTop,
          headTop: Math.round(head.getBoundingClientRect().top),
        };
      });
      expect(list.standalone, "окно --app = standalone").toBe(true);
      expect(list.pagePadTop, "в standalone повторного отступа сверху нет").toBe("0px");
      expect(list.headTop, "шапка списка приклеена к верху окна").toBeLessThanOrEqual(1);

      // Контроль: шапка сессии в том же standalone не сломана (заголовок и «назад» 44×44).
      await page.goto(`${BASE_URL}/?session=session-live`);
      await page.waitForSelector(".dp-page-session .dp-head");
      const sess = await page.evaluate(() => {
        const head = document.querySelector(".dp-page-session .dp-head") as HTMLElement;
        const h1 = head.querySelector("h1") as HTMLElement;
        const back = head.querySelector(".dp-head-back") as HTMLElement;
        return {
          height: Math.round(head.getBoundingClientRect().height),
          title: h1.textContent?.trim() ?? "",
          back: Math.round(back.getBoundingClientRect().width),
        };
      });
      expect(sess.height).toBeGreaterThan(40);
      expect(sess.title).toBe("Починить калитку");
      expect(sess.back).toBe(44);
    } finally {
      await context.close();
      rmSync(userDataDir, { recursive: true, force: true });
    }
  });
  // DEF-281/DEF-309 (макет icon-states.html): кнопка-индикатор связи в шапке списка — цель
  // 44×44 держится в БАЗОВОМ слое app.css; внутри монитор 26 px и знак состояния 11 px
  // (DEF-281 был про глиф 24 в ::before — форма значка сменилась утверждённым макетом).
  test("DEF-281/DEF-309: значок связи — клик-зона ≥44×44, монитор 26 + знак 11, popover открывается", async ({
    page,
    request,
  }) => {
    await request.post("/__mock/scenario", {
      data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
    });

    for (const [width, height] of [
      [320, 720],
      [360, 800],
    ] as const) {
      await page.setViewportSize({ width, height });
      await page.goto("/");
      const conn = page.locator("button.conn");
      await expect(conn, `${width}: значок связи в шапке`).toBeVisible();

      const box = await conn.boundingBox();
      expect(box, `${width}: кнопка связи измерена`).not.toBeNull();
      expect(box!.width, `${width}: клик-зона по ширине ≥44`).toBeGreaterThanOrEqual(44);
      expect(box!.height, `${width}: клик-зона по высоте ≥44`).toBeGreaterThanOrEqual(44);
      // Механизм, а не только факт: цель держится шириной/высотой И min-размерами в базовом слое
      // (если правило убрать — оболочка без redesign.css снова даёт 12×2, проверка краснеет).
      const size = await conn.evaluate((node) => {
        const style = getComputedStyle(node);
        return {
          width: style.width,
          height: style.height,
          minWidth: style.minWidth,
          minHeight: style.minHeight,
        };
      });
      expect(size.width, `${width}: ширина цели`).toBe("44px");
      expect(size.height, `${width}: высота цели`).toBe("44px");
      expect(size.minWidth, `${width}: min-width цели — 44 (базовый слой)`).toBe("44px");
      expect(size.minHeight, `${width}: min-height цели — 44 (базовый слой)`).toBe("44px");

      const glyph = await conn.evaluate((node) => {
        const monitor = node.querySelector("svg.ic");
        const badge = node.querySelector(".conn-badge svg.ic");
        const sizeOf = (svg: Element | null): { width: string; height: string } | null =>
          svg === null
            ? null
            : {
                width: getComputedStyle(svg).width,
                height: getComputedStyle(svg).height,
              };
        return { monitor: sizeOf(monitor), badge: sizeOf(badge) };
      });
      expect(glyph.monitor?.width, `${width}: монитор 26`).toBe("26px");
      expect(glyph.monitor?.height, `${width}: монитор 26`).toBe("26px");
      expect(glyph.badge?.width, `${width}: знак состояния 11`).toBe("11px");
      expect(glyph.badge?.height, `${width}: знак состояния 11`).toBe("11px");

      await conn.click();
      await expect(page.locator(".conn-pop"), `${width}: popover связи открылся`).toBeVisible();
      await expect(
        page.locator(".dp-connection-sheet"),
        "листа «Связь с ПК» больше нет",
      ).toHaveCount(0);
    }
  });
  // DEF-291 (живая приёмка 13.12 ~22:45): мета резалась посреди слова на 360–390 (nowrap+ellipsis).
  // Теперь — перенос: статус и число ходов не теряются; на 768 всё влезает в одну строку.
  // DEF-300 (вердикт владельца «убери его»): сегмент фазы «Готовит следующий шаг» убран; перенос
  // DEF-291 не ослаблен — проверяется сужением меты (320). Мутация W39 — вернуть nowrap+clip.
  test("DEF-291/DEF-300: мета шапки — статус и ходы без фазы, перенос не ослаблен — 320/360/390, 768 одна строка", async ({
    page,
    request,
  }) => {
    await request.post("/__mock/scenario", {
      data: { authed: true, lang: "ru", list: "meta", pair: "ok", liveRunning: true, steady: true },
    });

    const measure = async () =>
      page.locator(".dp-page-session header .dp-meta").evaluate((node) => {
        const el = node as HTMLElement;
        const rect = el.getBoundingClientRect();
        const spans = Array.from(el.children) as HTMLElement[];
        return {
          text: (el.textContent ?? "").replace(/\s+/gu, " ").trim(),
          clientW: el.clientWidth,
          scrollW: el.scrollWidth,
          height: rect.height,
          lineH: Number.parseFloat(getComputedStyle(el).lineHeight),
          right: rect.right,
          clipped: spans.some((span) => span.scrollWidth > span.clientWidth + 1),
          tops: spans.map((span) => Math.round(span.getBoundingClientRect().top)),
          phase: el.querySelectorAll(".dp-meta-phase").length,
          children: spans.length,
          stateBefore: (() => {
            const state = el.querySelector(".dp-meta-state");
            return state === null ? "" : getComputedStyle(state, "::before").content;
          })(),
          turnsBefore: (() => {
            const turns = el.querySelector(".dp-meta-turns");
            return turns === null ? "" : getComputedStyle(turns, "::before").content;
          })(),
          flexWrap: getComputedStyle(el).flexWrap,
          whiteSpace: getComputedStyle(el).whiteSpace,
          overflow: getComputedStyle(el).overflow,
          textOverflow: getComputedStyle(el).textOverflow,
        };
      });

    for (const width of [320, 360, 390]) {
      await page.setViewportSize({ width, height: 800 });
      await page.goto("/?session=session-meta");
      const meta = page.locator(".dp-page-session header .dp-meta");
      await expect(meta).toBeVisible();
      await expect(meta).toContainText("Ходов: 12");
      const m = await measure();
      expect(m.text, `${width}: полный текст меты`).toContain("Работает");
      expect(m.phase, `${width}: сегмента фазы нет (DEF-300)`).toBe(0);
      expect(m.text, `${width}: фазы «Готовит следующий шаг» нет`).not.toContain(
        "Готовит следующий шаг",
      );
      expect(m.text, `${width}: число ходов на месте`).toContain("Ходов: 12");
      expect(m.children, `${width}: сегментов два — статус и ходы`).toBe(2);
      expect(m.turnsBefore, `${width}: точка-разделитель у ходов`).toBe('"·"');
      expect(m.stateBefore, `${width}: у статуса точки-разделителя нет`).toBe("none");
      expect(m.flexWrap, `${width}: перенос флекс-строки не ослаблен`).toBe("wrap");
      expect(m.whiteSpace, `${width}: слова не режутся nowrap`).toBe("normal");
      expect(m.textOverflow, `${width}: без ellipsis`).toBe("clip");
      expect(m.scrollW, `${width}: мета не вылезает за себя (нет обрезки)`).toBeLessThanOrEqual(
        m.clientW + 1,
      );
      expect(m.clipped, `${width}: ни один сегмент не обрезан`).toBe(false);
      expect(m.right, `${width}: мета внутри экрана`).toBeLessThanOrEqual(width - 8 + 1);
      if (width === 320) {
        // DEF-300: фазы больше нет, при обычной ширине строка помещается; сам ПЕРЕНОС DEF-291 не
        // ослаблен — сужаем мету (узкий экран/длинная локаль) и проверяем, что сегменты переносятся,
        // а не обрезаются и не теряются.
        const wrapped = await meta.evaluate((node) => {
          const el = node as HTMLElement;
          el.style.width = "110px";
          el.style.maxWidth = "110px";
          const spans = Array.from(el.children) as HTMLElement[];
          const rect = el.getBoundingClientRect();
          const result = {
            height: rect.height,
            lineH: Number.parseFloat(getComputedStyle(el).lineHeight),
            clipped: spans.some((span) => span.scrollWidth > span.clientWidth + 1),
            tops: spans.map((span) => Math.round(span.getBoundingClientRect().top)),
            scrollW: el.scrollWidth,
            clientW: el.clientWidth,
            spans: spans.length,
          };
          el.style.removeProperty("width");
          el.style.removeProperty("max-width");
          return result;
        });
        expect(wrapped.spans, "320: оба сегмента на месте").toBe(2);
        expect(wrapped.height, "320: при нехватке ширины сегменты переносятся").toBeGreaterThan(
          wrapped.lineH + 2,
        );
        expect(new Set(wrapped.tops).size, "320: сегменты на разных строках").toBe(2);
        expect(wrapped.clipped, "320: при переносе ни один сегмент не обрезан").toBe(false);
        expect(wrapped.scrollW, "320: мета не вылезает за свою ширину").toBeLessThanOrEqual(
          wrapped.clientW + 1,
        );
      }
    }

    // 768 — всё влезает в одну строку: высота = одна строка, все сегменты на одном уровне.
    await page.setViewportSize({ width: 768, height: 1024 });
    await page.goto("/?session=session-meta");
    const wide = await measure();
    expect(wide.height, "768: одна строка").toBeLessThanOrEqual(wide.lineH + 2);
    expect(new Set(wide.tops).size, "768: сегменты на одной строке").toBe(1);
    expect(wide.text).toContain("Ходов: 12");
    expect(wide.phase, "768: фазы нет").toBe(0);
    expect(wide.text, "768: слов фазы нет").not.toContain("Готовит следующий шаг");
    expect(wide.turnsBefore, "768: разделитель у ходов").toBe('"·"');

    // Чистый сценарий после себя: следующий спек (def284 и др.) не должен наследовать `steady`
    // и вопрос от этой проверки — иначе чужой зазор меряется в чужом состоянии.
    await request.post("/__mock/scenario", {
      data: {
        authed: true,
        lang: "ru",
        list: "ok",
        pair: "ok",
        question: "none",
        queue: "empty",
        steady: false,
        liveRunning: true,
      },
    });
  });
});
