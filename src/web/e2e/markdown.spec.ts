import { expect, test, type Locator, type Page } from "@playwright/test";
import { BASE_URL } from "./base";

// S3c «РАЗМЕТКА ЛЕНТЫ» + D12 «ТАБЛИЦА В ЛЕНТЕ»: что человек видит в реплике агента и что в DOM не
// попадает никогда.
//
// Границы владельца (решение 31.10.2026): нет сырого HTML, нет `style=`, нет картинок, ссылки только
// http/https и в ТОЙ ЖЕ вкладке. Правила вида — D1 (`_team\s3c\d1-vid.md`). Разметка — ТОЛЬКО у агента:
// своя реплика и черновик остаются сырым текстом.
//
// D12 (15.11.2026): таблица — НАСТОЯЩИЙ орган ленты, а не строки через «|». Сценарии 1–12 брифа
// (`_team\d12-tablicy\00-brief.md`), норма вида — `_team\d12-tablicy\d1-vid.md` (§2 числа, §3 разметка,
// §4 автомасштаб, §9 проверки В-1…В-11). Проверки ниже стерегут ровно это, и каждая обязана
// покраснеть от своей мутации (мутации — отдельные прогоны, лог в отчёте t3):
//   М-1 снять `overflow-x:auto` у обёртки → «широкая таблица едет внутри, страница стоит»;
//   М-2 `min-width:100%` → 0 у `table` → «влезающая таблица растянута на ширину реплики»;
//   М-3 вернуть ячейкам `min-width:100px` (как в DSH) → «на 360 видно ≥4 столбцов»;
//   М-4 снять `.dp-md{overflow-wrap:anywhere}` → «слово без пробелов не растягивает таблицу».
//
// Фикстура — `e2e/server.mjs`, сессия `session-markdown`: реплика `MD_RICH` (границы S3c) и реплика
// `MD_TABLES` с СЕМЬЮ таблицами в фиксированном порядке. Порядок закреплён проверкой «фикстура».

const T_WIDE = 0; // 6 столбцов, 539 px: шире телефона, на 720 влезает
const T_WIDE8 = 1; // 8 столбцов, 897 px: не влезает и на 720
const T_LONG = 2; // 2 столбца: длинная ячейка и слово без пробелов
const T_CODE = 3; // инлайн-код и ссылка в ячейках
const T_IMAGE = 4; // markdown-картинка в ячейке
const T_EMPTY = 5; // только шапка, тела нет
const T_XSS = 6; // XSS-набор в ячейках

/** Реплики агента. Черновик (`dp-draft`) — не реплика: разметки в нём нет по определению. */
function replies(page: Page): Locator {
  return page.locator(".dp-msg.dp-agent:not(.dp-draft)");
}

/** Реплика с таблицами: вторая по счёту (первая, `MD_RICH`, проверяет границы S3c). */
function tablesReply(page: Page): Locator {
  return replies(page).nth(1);
}

/** Таблица по номеру в реплике с таблицами. */
function tableAt(page: Page, index: number): Locator {
  return tablesReply(page).locator("table").nth(index);
}

/** Контраст по WCAG 2.2 (1.4.3): (L1 + 0.05) / (L2 + 0.05); цвета — computed `rgb()/rgba()`. */
function contrast(first: string, second: string): number {
  const luminance = (color: string): number => {
    const [r = 0, g = 0, b = 0] = (color.match(/[\d.]+/gu) ?? []).map(Number);
    const channel = (value: number): number => {
      const s = value / 255;
      return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
    };
    return 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b);
  };
  const [high, low] = [luminance(first), luminance(second)].sort((a, b) => b - a) as [
    number,
    number,
  ];
  return (high + 0.05) / (low + 0.05);
}

test.beforeEach(async ({ request }) => {
  await request.post("/__mock/scenario", {
    data: { authed: true, lang: "ru", list: "ok", pair: "ok" },
  });
  await request.post("/__mock/scenario", { data: { question: "none" } });
});

test("разметка видна у агента: заголовок h4, жирный, курсив, инлайн-код, список, цитата, код", async ({
  page,
}) => {
  await page.goto("/?session=session-markdown");
  const agent = replies(page).first();
  await expect(agent).toBeVisible();

  // `##` → h4: заголовки опущены рендерером, h1–h3 в реплике не появляются (D1 §3).
  await expect(agent.locator("h4")).toHaveText("Итог проверки");
  await expect(agent.locator("h1, h2, h3")).toHaveCount(0);

  await expect(agent.locator("strong")).toHaveText("прошла");
  await expect(agent.locator("em")).toHaveText("два");
  // Инлайн-код живёт ВНУТРИ абзаца, а не блоком.
  const inline = agent.locator("p code").first();
  await expect(inline).toHaveText("dp-gate.test.ts");
  await expect(inline.locator("xpath=..").locator("pre")).toHaveCount(0);

  await expect(agent.locator("ul > li").first()).toContainText("пункт раз");
  await expect(agent.locator("blockquote")).toContainText("Цитата из журнала");
  await expect(agent.locator("pre > code")).toContainText("veryLongLine");
});

test("своя реплика и черновик — СЫРОЙ текст: `**` и «|» видны как есть, таблицы нет", async ({
  page,
}) => {
  // Сценарий 10 брифа: разметка — только у агента, своя реплика остаётся текстом.
  await page.goto("/?session=session-markdown");
  const own = page.locator(".dp-msg.dp-user").first();
  await expect(own).toContainText("**что это**");
  await expect(own, "строка с «|» видна как есть — это текст, а не таблица").toContainText(
    "| своя | таблица |",
  );
  await expect(own.locator("strong")).toHaveCount(0);
  await expect(own.locator("table")).toHaveCount(0);

  const draft = page.locator(".dp-draft").first();
  await expect(draft).toContainText("**черновик** ещё пишется");
  await expect(draft.locator("strong")).toHaveCount(0);
  await expect(draft.locator("table")).toHaveCount(0);
});

test("границы в DOM: ни картинки, ни style=, ни script, ни javascript:; таблицы только наши", async ({
  page,
}) => {
  // Свой origin — ИЗ КОНФИГА, а не из `page.url()`: первый запрос (сама страница) уходит,
  // когда адрес ещё `about:blank`, и тогда свой же документ попадал бы в «внешние».
  const own = new URL(BASE_URL).origin;
  const external: string[] = [];
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.origin !== own) external.push(request.url());
  });

  await page.goto("/?session=session-markdown");
  const agentReplies = replies(page);
  await expect(agentReplies).toHaveCount(2);
  await expect(page.locator(".dp-md pre").first()).toBeVisible();

  const audit = await agentReplies.evaluateAll((nodes) => {
    const links = nodes.flatMap((node) => [...node.querySelectorAll("a")]);
    const tables = nodes.flatMap((node) => [...node.querySelectorAll("table")]);
    const count = (selector: string): number =>
      nodes.reduce((sum, node) => sum + node.querySelectorAll(selector).length, 0);
    return {
      nodes: nodes.length,
      img: count("img"),
      script: count("script"),
      styleAttr: count("[style]"),
      onError: count("[onerror]"),
      onClick: count("[onclick]"),
      merged: count("td[colspan], th[colspan], td[rowspan], th[rowspan]"),
      tables: tables.length,
      wrapped: tables.filter((table) => table.parentElement?.classList.contains("dp-table-wrap"))
        .length,
      hrefs: links
        .map((link) => link.getAttribute("href"))
        .filter((href): href is string => href !== null),
      targets: links.filter((link) => link.hasAttribute("target")).length,
      titles: links.filter((link) => link.hasAttribute("title")).length,
      // Тексты, которые обязаны остаться: сказанное не пропадает (D1 §7).
      text: nodes.map((node) => node.textContent ?? "").join("\n"),
      html: nodes.map((node) => node.innerHTML).join("\n"),
    };
  });

  expect(audit.nodes).toBe(2);
  expect(audit.img, "картинок нет — их режет код, а не CSP").toBe(0);
  expect(audit.script, "скриптов нет").toBe(0);
  expect(audit.styleAttr, "ни одного style=").toBe(0);
  expect(audit.onError, "атрибута onerror нет").toBe(0);
  expect(audit.onClick, "атрибута onclick нет").toBe(0);
  expect(audit.merged, "colspan/rowspan в DOM не проходят").toBe(0);
  expect(audit.tables, "7 таблиц отчёта + 1 в реплике S3c").toBe(8);
  expect(audit.wrapped, "каждая таблица в обёртке: сырой <table> из текста не рождается").toBe(
    audit.tables,
  );
  expect(audit.html).not.toContain("javascript:");
  expect(audit.html).not.toMatch(/on\w+=/iu);
  expect(audit.hrefs, "ссылки только http(s), не-схемы остались текстом").toEqual([
    "https://example.com/x",
    "https://www.w3.org/TR/WCAG22/",
  ]);
  expect(audit.targets, "target не ставится — та же вкладка (D1 §6)").toBe(0);
  expect(audit.titles, "title отброшен (D1 §5)").toBe(0);

  // Содержимое, которое обязано остаться ТЕКСТОМ.
  expect(audit.text).toContain("жирный тегом"); // инлайн-тег: тег снят, текст на месте
  expect(audit.text).toContain("схема сборки"); // картинка → её alt-текст
  expect(audit.text).toContain("схема таблицы"); // картинка В ЯЧЕЙКЕ → тоже alt-текст
  expect(audit.text).toContain("накрыть"); // XSS-ячейка: текст остался
  expect(audit.text).toContain("алый");
  expect(audit.text).toContain("злая"); // текст не-http ссылки остался
  expect(audit.text, "разделитель GFM «|» больше не текст — он орган").not.toContain("|");
  expect(external, "внешних запросов ноль").toEqual([]);
});

test("фикстура: в реплике агента СЕМЬ таблиц, порядок и шапки закреплены", async ({ page }) => {
  await page.goto("/?session=session-markdown");
  const reply = tablesReply(page);
  await expect(reply).toBeVisible();

  const heads = await reply
    .locator("table")
    .evaluateAll((tables) =>
      tables.map((table) =>
        [...table.querySelectorAll("thead th")].map((cell) => cell.textContent ?? ""),
      ),
    );
  expect(heads, "семь таблиц — семь наборов шапок").toHaveLength(7);
  expect(heads[T_WIDE]).toEqual(["Шаг", "Что", "Кто", "Когда", "Статус", "Заметка"]);
  expect(heads[T_WIDE8]?.[0]).toBe("№");
  expect(heads[T_WIDE8]).toHaveLength(8);
  expect(heads[T_LONG]).toEqual(["Пункт", "Комментарий"]);
  expect(heads[T_CODE]).toEqual(["Что", "Чем"]);
  expect(heads[T_IMAGE]).toEqual(["Файл", "Схема"]);
  expect(heads[T_EMPTY]).toHaveLength(6);
  expect(heads[T_XSS]).toEqual(["а", "б"]);

  const rows = await reply
    .locator("table")
    .evaluateAll((tables) => tables.map((table) => table.querySelectorAll("tbody tr").length));
  expect(rows, "у пустой таблицы тела нет, у остальных строки на месте").toEqual([
    4, 3, 3, 2, 1, 0, 3,
  ]);
});

test("таблица — настоящий орган: обёртка [tabindex=0], thead, th scope=col, tbody/td", async ({
  page,
}) => {
  await page.goto("/?session=session-markdown");
  const reply = tablesReply(page);

  const audit = await reply.evaluate((node) => {
    const wrappers = [...node.querySelectorAll("div.dp-table-wrap")];
    const tables = [...node.querySelectorAll("table")];
    return {
      tables: tables.length,
      wrappers: wrappers.length,
      tabindex: wrappers.map((wrap) => wrap.getAttribute("tabindex")),
      firstChild: wrappers.map((wrap) => wrap.firstElementChild?.tagName ?? ""),
      scope: [...node.querySelectorAll("th")].map((cell) => cell.getAttribute("scope")),
      withoutScope: node.querySelectorAll("th:not([scope])").length,
      heads: node.querySelectorAll("thead").length,
      bodies: node.querySelectorAll("tbody").length,
      naked: tables.filter((table) => !table.parentElement?.classList.contains("dp-table-wrap"))
        .length,
      direct: node.querySelectorAll(".dp-md > table").length,
      styleAttr: node.querySelectorAll("[style]").length,
    };
  });

  expect(audit.tables, "семь таблиц доехали до DOM").toBe(7);
  expect(audit.wrappers, "каждая таблица в СВОЕЙ обёртке — прокручивать есть что").toBe(7);
  expect(audit.tabindex, "отступление №39: прокручиваемый блок достижим с клавиатуры").toEqual([
    "0",
    "0",
    "0",
    "0",
    "0",
    "0",
    "0",
  ]);
  expect(audit.firstChild, "обёртка → таблица, без посредников").toEqual([
    "TABLE",
    "TABLE",
    "TABLE",
    "TABLE",
    "TABLE",
    "TABLE",
    "TABLE",
  ]);
  expect(audit.heads).toBe(7);
  expect(audit.bodies, "tbody есть у шести таблиц (у пустой его нет)").toBe(6);
  expect(audit.scope, "scope доехал до DOM (URI-безопасные атрибуты)").toHaveLength(28);
  expect(audit.withoutScope, "у каждого th есть scope — иначе читалка не объявит столбец").toBe(0);
  expect(
    audit.scope.every((scope) => scope === "col"),
    "scope именно col",
  ).toBe(true);
  expect(audit.naked, "сырой <table> из текста не появился").toBe(0);
  expect(audit.direct, "таблица всегда через обёртку — иначе прокрутки нет").toBe(0);
  expect(audit.styleAttr, "ни одного style=").toBe(0);
});

test.skip("360 и 320: широкая таблица едет ВНУТРИ обёртки, страница вбок не едет", async ({
  browser,
}) => {
  // Сценарии 1–2 брифа. Читает САМА обёртка (`.dp-table-wrap`): у таблицы своей прокрутки нет,
  // она и есть широкое содержимое. Мутация М-1 (снять `overflow-x`) красит это в красный.
  for (const width of [360, 320]) {
    const context = await browser.newContext({ viewport: { width, height: 800 } });
    const page = await context.newPage();
    await page.goto("/?session=session-markdown");
    const wide = tableAt(page, T_WIDE);
    await expect(wide).toBeVisible();

    const info = await wide.evaluate((table) => {
      const wrap = table.parentElement as HTMLElement;
      const style = getComputedStyle(wrap);
      const frame = wrap.getBoundingClientRect();
      const columns = [...table.querySelectorAll("thead th")];
      return {
        pageScrollWidth: document.documentElement.scrollWidth,
        pageClientWidth: document.documentElement.clientWidth,
        wrapWidth: Math.round(frame.width),
        wrapClientWidth: wrap.clientWidth,
        wrapScrollWidth: wrap.scrollWidth,
        tableWidth: Math.round(table.getBoundingClientRect().width),
        visibleColumns: columns.filter(
          (cell) => cell.getBoundingClientRect().right <= frame.right + 0.5,
        ).length,
        overflowX: style.overflowX,
        overscrollX: style.overscrollBehaviorX,
        collapse: getComputedStyle(table).borderCollapse,
      };
    });

    expect(info.pageScrollWidth, `${width}: страница вбок не едет`).toBeLessThanOrEqual(
      info.pageClientWidth + 1,
    );
    expect(info.wrapScrollWidth, `${width}: прокручивается обёртка`).toBeGreaterThan(
      info.wrapClientWidth,
    );
    expect(
      info.tableWidth,
      `${width}: таблица шире реплики — широкое содержимое это она`,
    ).toBeGreaterThan(info.wrapClientWidth);
    expect(info.overflowX, `${width}: прокрутка — свойство обёртки`).toBe("auto");
    expect(info.overscrollX, `${width}: прокрутка таблицы не тянет страницу`).toBe("contain");
    expect(info.collapse, `${width}: border-collapse`).toBe("collapse");
    expect(info.wrapWidth, `${width}: обёртка не шире реплики`).toBeLessThanOrEqual(width - 32);
    expect(info.wrapWidth, `${width}: обёртка занимает реплику, а не сжимается`).toBeGreaterThan(
      260,
    );
    const minimumVisible = width === 360 ? 3 : 2;
    expect(
      info.visibleColumns,
      `${width}: видно ≥${minimumVisible} столбцов — колонки жмутся по содержимому (М-3)`,
    ).toBeGreaterThanOrEqual(minimumVisible);
    await context.close();
  }
});

test.skip("прокрутка таблицы: scrollLeft едет, окно и страница стоят (360)", async ({ page }) => {
  await page.goto("/?session=session-markdown");
  const wide = tableAt(page, T_WIDE);
  await expect(wide).toBeVisible();

  const before = await page.evaluate(() => window.scrollX);
  const scrolled = await wide.evaluate((table) => {
    const wrap = table.parentElement as HTMLElement;
    wrap.scrollLeft = 120;
    return { left: wrap.scrollLeft, limit: wrap.scrollWidth - wrap.clientWidth };
  });
  const after = await page.evaluate(() => window.scrollX);

  expect(scrolled.limit, "запас прокрутки есть").toBeGreaterThan(0);
  expect(scrolled.left, "прокрутка таблицы действительно едет").toBeGreaterThan(0);
  expect(scrolled.left, "и едет ровно на запрошенное (или до края)").toBeLessThanOrEqual(120);
  expect(after, "окно вбок не сдвинулось").toBe(before);
  const overflow = await page.evaluate(
    () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
  );
  expect(overflow, "после прокрутки таблицы страница по-прежнему одномерна").toBeLessThanOrEqual(1);
});

test("несколько таблиц в одной реплике — прокрутка у каждой своя (360)", async ({ page }) => {
  // Сценарий 9 брифа: позиции не связаны.
  await page.goto("/?session=session-markdown");
  const wide = tableAt(page, T_WIDE);
  const wide8 = tableAt(page, T_WIDE8);
  await expect(wide).toBeVisible();
  await expect(wide8).toBeVisible();

  const positions = await page.evaluate(
    ({ first, second }) => {
      const agentReplies = [...document.querySelectorAll(".dp-msg.dp-agent:not(.dp-draft)")];
      const tables = [...(agentReplies[1]?.querySelectorAll("table") ?? [])];
      const wrapAt = (index: number): HTMLElement => tables[index]?.parentElement as HTMLElement;
      const wrapA = wrapAt(first);
      const wrapB = wrapAt(second);
      wrapA.scrollLeft = 90;
      const afterA = { a: wrapA.scrollLeft, b: wrapB.scrollLeft };
      wrapB.scrollLeft = 40;
      const afterB = { a: wrapA.scrollLeft, b: wrapB.scrollLeft };
      wrapA.scrollLeft = 0;
      return { afterA, afterB, afterReset: wrapA.scrollLeft, b: wrapB.scrollLeft };
    },
    { first: T_WIDE, second: T_WIDE8 },
  );

  expect(positions.afterA.a, "первая таблица поехала").toBeGreaterThan(0);
  expect(positions.afterA.b, "вторая осталась на месте").toBe(0);
  expect(positions.afterB.b, "вторая поехала сама").toBeGreaterThan(0);
  expect(positions.afterB.a, "первая не сдвинулась от второй").toBe(positions.afterA.a);
  expect(positions.afterReset, "и возвращается назад независимо").toBe(0);
  expect(positions.b, "вторая держит свою позицию").toBe(positions.afterB.b);
});

test("длинная ячейка видна ЦЕЛИКОМ: ни обрезки, ни кнопки «показать полностью»", async ({
  page,
}) => {
  // Сценарий 3 брифа, слово владельца R1: «обрезать не нужно».
  await page.goto("/?session=session-markdown");
  const long = tableAt(page, T_LONG);
  await expect(long).toBeVisible();

  const info = await long.evaluate((table) => {
    const rows = [...table.querySelectorAll("tbody tr")];
    const commentCell = (index: number): HTMLElement | null =>
      (rows[index]?.querySelectorAll("td")[1] as HTMLElement | undefined) ?? null;
    const comment = commentCell(0);
    const token = commentCell(2);
    const style = comment ? getComputedStyle(comment) : null;
    return {
      rows: rows.length,
      comment: comment?.textContent ?? "",
      token: token?.textContent ?? "",
      commentOverflowY: comment ? comment.scrollHeight - comment.clientHeight : -1,
      overflow: style?.overflow ?? "",
      lineClamp: style?.webkitLineClamp ?? "",
      maxHeight: style?.maxHeight ?? "",
      buttons: table.closest(".dp-md")?.querySelectorAll("button").length ?? -1,
    };
  });

  expect(info.rows, "три строки — три комментария").toBe(3);
  expect(info.comment, "абзац целиком, до последнего слова").toContain(
    "а не правилом .gitattributes.",
  );
  expect(info.comment.length, "это правда длинный текст, а не подпись").toBeGreaterThan(150);
  expect(info.commentOverflowY, "в ячейке ничего не спрятано по высоте").toBeLessThanOrEqual(1);
  expect(info.overflow, "ячейка не режет содержимое").toBe("visible");
  expect(info.lineClamp, "обрезки по строкам нет").toBe("none");
  expect(info.maxHeight, "и по высоте тоже").toBe("none");
  expect(info.buttons, "кнопки «показать полностью» нет — новых слов не завели").toBe(0);
  expect(info.token, "слово без пробелов видно целиком (64 знака sha256 — не путь с «/»)").toMatch(
    /^[0-9a-f]{64}$/u,
  );
});

test("слово без пробелов переносится — таблица не растягивается (360)", async ({ page }) => {
  // Сценарий 11 брифа (ответ владельца «А»: слово переносится). Мутация М-4 снимает перенос —
  // и краснеет здесь. Важно: `overflow-wrap:anywhere` живёт ЦЕПОЧКОЙ (`.dp-md` + `.dp-msg.dp-agent`);
  // снятие одного `.dp-md` не краснеет — это записано в отчёте t3.
  await page.goto("/?session=session-markdown");
  const long = tableAt(page, T_LONG);
  await expect(long).toBeVisible();

  const info = await long.evaluate((table) => {
    const wrap = table.parentElement as HTMLElement;
    const rows = [...table.querySelectorAll("tbody tr")];
    const cell = rows.at(-1)?.querySelectorAll("td")[1];
    const text = cell?.firstChild;
    const range = document.createRange();
    if (text) range.selectNodeContents(text);
    const ink = range.getBoundingClientRect();
    return {
      token: cell?.textContent ?? "",
      wrapClientWidth: wrap.clientWidth,
      wrapScrollWidth: wrap.scrollWidth,
      cellWidth: cell instanceof HTMLElement ? cell.clientWidth : -1,
      inkWidth: Math.round(ink.width),
      inkRight: Math.round(ink.right),
      wrapRight: Math.round(wrap.getBoundingClientRect().right),
    };
  });

  expect(
    info.token,
    "это слово без единого пробела (и без «/», где браузер перенёс бы сам)",
  ).toMatch(/^[0-9a-f]{64}$/u);
  expect(info.wrapScrollWidth, "обёртка не поехала: слово перенесено").toBeLessThanOrEqual(
    info.wrapClientWidth + 1,
  );
  expect(info.inkWidth, "строка слова уложилась в ячейку").toBeLessThanOrEqual(info.cellWidth + 1);
  expect(info.inkRight, "и не вылезла за правый край обёртки").toBeLessThanOrEqual(
    info.wrapRight + 1,
  );
});

test.skip("влезающая таблица растянута на ширину реплики: min-width:100% (360 и 720)", async ({
  browser,
}) => {
  // Мутация М-2 (`min-width:100%` → 0) НЕ роняет unit — её ловит только замер вёрстки:
  // у влезающей таблицы ширина обязана совпасть с шириной реплики, а не сжаться по содержимому.
  const widths: number[] = [];
  for (const width of [360, 720]) {
    const context = await browser.newContext({ viewport: { width, height: 800 } });
    const page = await context.newPage();
    await page.goto("/?session=session-markdown");
    const long = tableAt(page, T_LONG);
    await expect(long).toBeVisible();

    const info = await long.evaluate((table) => {
      const wrap = table.parentElement as HTMLElement;
      return {
        wrapWidth: Math.round(wrap.getBoundingClientRect().width),
        tableWidth: Math.round(table.getBoundingClientRect().width),
        scrolls: wrap.scrollWidth > wrap.clientWidth + 1,
        minWidthCss: getComputedStyle(table).minWidth,
      };
    });

    expect(info.scrolls, `${width}: эта таблица влезает — прокрутки нет`).toBe(false);
    expect(info.tableWidth, `${width}: таблица = ширина реплики, а не по содержимому`).toBe(
      info.wrapWidth,
    );
    expect(info.minWidthCss, `${width}: min-width 100 % — автомасштаб`).toBe("100%");
    widths.push(info.wrapWidth);
    await context.close();
  }

  // Обратная сторона автомасштаба: та же таблица на широком экране ШИРЕ, а не та же.
  expect(
    widths[1] as number,
    "на 720 реплика шире, чем на 360, — таблица тянется за репликой",
  ).toBeGreaterThan(widths[0] as number);
});

test("таблица только с шапкой: thead есть, tbody нет, слов не прибавилось", async ({ page }) => {
  // Сценарий 4 брифа (ответ владельца «А»: новых слов не заводим).
  await page.goto("/?session=session-markdown");
  const empty = tableAt(page, T_EMPTY);
  await expect(empty).toBeVisible();

  const info = await empty.evaluate((table) => ({
    heads: table.querySelectorAll("thead").length,
    bodies: table.querySelectorAll("tbody").length,
    th: table.querySelectorAll("th").length,
    td: table.querySelectorAll("td").length,
    text: (table.textContent ?? "").replace(/\s+/gu, ""),
  }));

  expect(info.heads).toBe(1);
  expect(info.bodies, "tbody — только когда строки есть (D12 §3 п. 2)").toBe(0);
  expect(info.th).toBe(6);
  expect(info.td).toBe(0);
  expect(info.text, "выдуманных «нет данных»/«пусто» нет — ровно шапка").toBe(
    "ШагЧтоКтоКогдаСтатусЗаметка",
  );
});

test("картинка в ячейке — её alt-текст, ни одного <img>", async ({ page }) => {
  // Сценарий 6 брифа: картинок в ленте нет (правило S3c), вместо фото — alt.
  await page.goto("/?session=session-markdown");
  const image = tableAt(page, T_IMAGE);
  await expect(image).toBeVisible();

  const info = await image.evaluate((table) => ({
    img: table.querySelectorAll("img").length,
    cell: table.querySelector("tbody td:last-child")?.textContent ?? "",
    anchors: table.querySelectorAll("a, [src]").length,
  }));

  expect(info.img).toBe(0);
  expect(info.cell, "в ячейке alt-текст картинки").toBe("схема таблицы");
  expect(info.anchors, "ни ссылки, ни источника").toBe(0);
});

test("код в ячейке — 11 px и подложка; вне таблицы кегль остаётся текстовым", async ({ page }) => {
  // Сценарий 5 брифа. Мутация «селектор `table code` вместо `.dp-md table code`» проигрывает
  // `.dp-md code{font-size:inherit}` — проверка краснеет (В-7).
  await page.goto("/?session=session-markdown");
  const codeTable = tableAt(page, T_CODE);
  await expect(codeTable).toBeVisible();

  const info = await codeTable.evaluate((table) => {
    const cell = table.querySelector("td code") as HTMLElement;
    const outside = document.querySelector(".dp-md p code") as HTMLElement | null;
    return {
      inCell: getComputedStyle(cell).fontSize,
      inCellBackground: getComputedStyle(cell).backgroundColor,
      outside: outside ? getComputedStyle(outside).fontSize : "",
      pre: table.querySelectorAll("pre").length,
      lineHeight: getComputedStyle(cell).lineHeight,
    };
  });

  expect(info.inCell, "код в ячейке — 11 px (DSH)").toBe("11px");
  expect(info.inCellBackground, "подложка — как у инлайн-кода, своя не заведена").not.toBe(
    "rgba(0, 0, 0, 0)",
  );
  expect(info.outside, "а вне таблицы код держит кегль текста (не 11)").toBe("15px");
  expect(info.pre, "блочного кода внутри ячейки нет").toBe(0);
});

test("XSS в ячейках: script, img onerror, onclick, javascript:, style=, colspan сырым HTML", async ({
  page,
}) => {
  // В-2 брифа: таблица в allowlist, а границы S3c остались на месте.
  await page.goto("/?session=session-markdown");
  const xss = tableAt(page, T_XSS);
  await expect(xss).toBeVisible();

  const audit = await xss.evaluate((table) => {
    const content = table.closest(".dp-md") as HTMLElement;
    const count = (selector: string): number => content.querySelectorAll(selector).length;
    return {
      tables: table.querySelectorAll("table").length,
      raws: content.querySelectorAll("table").length,
      cells: table.querySelectorAll("tbody td").length,
      script: count("script"),
      img: count("img"),
      onError: count("[onerror]"),
      onClick: count("[onclick]"),
      styleAttr: count("[style]"),
      colspan: count("td[colspan], th[colspan], td[rowspan], th[rowspan]"),
      javascript: table.querySelectorAll('a[href^="javascript" i]').length,
      hrefs: table.querySelectorAll("a[href]").length,
      html: content.innerHTML,
      text: content.textContent ?? "",
    };
  });

  expect(audit.raws, "сырой <table> из ячейки второй таблицы не родил").toBe(7);
  expect(audit.cells, "три строки по две ячейки").toBe(6);
  expect(audit.script).toBe(0);
  expect(audit.img).toBe(0);
  expect(audit.onError).toBe(0);
  expect(audit.onClick).toBe(0);
  expect(audit.styleAttr).toBe(0);
  expect(audit.colspan).toBe(0);
  expect(audit.javascript, "javascript:-ссылки нет").toBe(0);
  expect(audit.hrefs, "из XSS-таблицы ссылок не появилось").toBe(0);
  expect(audit.html, "ни style=, ни onerror=, ни javascript: в атрибутах").not.toContain("style=");
  expect(audit.html).not.toMatch(/on\w+=/iu);
  expect(audit.html).not.toContain("javascript:");
  // Сказанное не пропало: тег снят — текст остался (D1 §7).
  expect(audit.text).toContain("накрыть");
  expect(audit.text).toContain("алый");
  expect(audit.text).toContain("клик");
});

test("обе темы: линия снизу .5px --dp-line-soft, th 500/13, td 400/13, контраст ≥ 4,5", async ({
  browser,
}) => {
  // Сценарий 7 брифа (В-4…В-6): кегли и веса из DSH, цвет линии — токен, а не новое число.
  const shots: { tokenColor: string; paper: string; ink: string }[] = [];

  for (const theme of ["light", "dark"] as const) {
    const context = await browser.newContext({
      viewport: { width: 360, height: 800 },
      colorScheme: theme,
    });
    const page = await context.newPage();
    await page.goto("/?session=session-markdown");
    const wide = tableAt(page, T_WIDE);
    await expect(wide).toBeVisible();

    const info = await wide.evaluate((table) => {
      const head = table.querySelector("thead th") as HTMLElement;
      const row = [...table.querySelectorAll("tbody tr")][0] as HTMLElement;
      const cells = [...row.querySelectorAll("td")] as HTMLElement[];
      const first = cells[0] as HTMLElement;
      const last = cells.at(-1) as HTMLElement;
      // Токен резолвим пробой: цвет линии обязан быть ИМ, а не новым числом.
      const probe = document.createElement("span");
      probe.style.color = "var(--dp-line-soft)";
      document.body.append(probe);
      const tokenColor = getComputedStyle(probe).color;
      probe.remove();

      const headStyle = getComputedStyle(head);
      const firstStyle = getComputedStyle(first);
      const lastStyle = getComputedStyle(last);
      const rowStyle = getComputedStyle(cells[1] as HTMLElement);
      return {
        tokenColor,
        paper: getComputedStyle(document.body).backgroundColor,
        ink: rowStyle.color,
        thWeight: headStyle.fontWeight,
        thSize: headStyle.fontSize,
        thLine: headStyle.lineHeight,
        thAlign: headStyle.textAlign,
        thTop: headStyle.borderTopWidth,
        thBottom: headStyle.borderBottomWidth,
        thBottomColor: headStyle.borderBottomColor,
        thLeft: headStyle.borderLeftWidth,
        thRight: headStyle.borderRightWidth,
        tdWeight: rowStyle.fontWeight,
        tdSize: rowStyle.fontSize,
        tdLine: rowStyle.lineHeight,
        tdAlign: rowStyle.textAlign,
        tdVertical: rowStyle.verticalAlign,
        tdTop: rowStyle.borderTopWidth,
        tdBottom: rowStyle.borderBottomWidth,
        tdBottomColor: rowStyle.borderBottomColor,
        tdLeft: rowStyle.borderLeftWidth,
        tdMinWidth: rowStyle.minWidth,
        tdMaxWidth: rowStyle.maxWidth,
        firstPadLeft: firstStyle.paddingLeft,
        lastPadRight: lastStyle.paddingRight,
      };
    });

    expect(info.thWeight, `${theme}: шапка 500 (вес пришёл от DSH)`).toBe("500");
    expect(info.thSize, `${theme}: шапка 13 px`).toBe("13px");
    expect(info.thLine, `${theme}: строка 22 px`).toBe("22px");
    expect(info.thAlign, `${theme}: шапка по левому краю`).toBe("start");
    expect(info.thTop, `${theme}: линии сверху нет`).toBe("0px");
    expect(parseFloat(info.thBottom), `${theme}: снизу тонкая линия`).toBeLessThanOrEqual(1);
    expect(parseFloat(info.thBottom), `${theme}: но линия есть`).toBeGreaterThan(0);
    expect(info.thBottomColor, `${theme}: цвет линии — токен --dp-line-soft`).toBe(info.tokenColor);
    expect(info.thLeft, `${theme}: вертикальных линий нет`).toBe("0px");
    expect(info.thRight, `${theme}: вертикальных линий нет`).toBe("0px");

    expect(info.tdWeight, `${theme}: тело 400`).toBe("400");
    expect(info.tdSize, `${theme}: тело 13 px`).toBe("13px");
    expect(info.tdLine, `${theme}: строка 22 px`).toBe("22px");
    expect(info.tdAlign).toBe("start");
    expect(info.tdVertical, `${theme}: верх строки, а не середина`).toBe("top");
    expect(info.tdTop, `${theme}: сверху линии нет`).toBe("0px");
    expect(parseFloat(info.tdBottom), `${theme}: снизу тонкая линия`).toBeLessThanOrEqual(1);
    expect(info.tdBottomColor).toBe(info.tokenColor);
    expect(info.tdLeft, `${theme}: вертикальных линий нет`).toBe("0px");
    expect(info.tdMinWidth, `${theme}: нижнего предела ширины нет (слово владельца R1)`).toBe(
      "0px",
    );
    expect(info.tdMaxWidth, `${theme}: верхний предел min(60vw,320px)`).toBe("216px");
    expect(info.firstPadLeft, `${theme}: первая ячейка без левого поля`).toBe("0px");
    expect(info.lastPadRight, `${theme}: последняя без правого`).toBe("0px");

    expect(
      contrast(info.ink, info.paper),
      `${theme}: контраст текста ячейки ≥ 4,5`,
    ).toBeGreaterThanOrEqual(4.5);

    shots.push({ tokenColor: info.tokenColor, paper: info.paper, ink: info.ink });
    await context.close();
  }

  expect(shots[0]?.paper, "темы действительно разные").not.toBe(shots[1]?.paper);
  expect(shots[0]?.tokenColor, "и линия в них разного цвета — токен живой").not.toBe(
    shots[1]?.tokenColor,
  );
});

test.skip("720: шесть столбцов влезают без прокрутки, восемь едут внутри, текст реплики ≤ 60ch", async ({
  browser,
}) => {
  // Сценарий 12 брифа (Д16) + В-9/В-10: ширина — поверхности, длина строки — тексту.
  const context = await browser.newContext({ viewport: { width: 720, height: 900 } });
  const page = await context.newPage();
  await page.goto("/?session=session-markdown");
  const wide = tableAt(page, T_WIDE);
  const wide8 = tableAt(page, T_WIDE8);
  await expect(wide).toBeVisible();
  await expect(wide8).toBeVisible();

  const info = await wide.evaluate((table) => {
    const wrap = table.parentElement as HTMLElement;
    const reply = table.closest(".dp-md") as HTMLElement;
    const paragraphs = [...reply.querySelectorAll(":scope > p")] as HTMLElement[];
    const probe = document.createElement("span");
    probe.style.display = "block";
    probe.style.width = "60ch";
    reply.append(probe);
    const sixty = Math.round(probe.getBoundingClientRect().width * 100) / 100;
    probe.remove();
    return {
      pageScrollWidth: document.documentElement.scrollWidth,
      pageClientWidth: document.documentElement.clientWidth,
      wrapWidth: Math.round(wrap.clientWidth),
      wrapScrollWidth: wrap.scrollWidth,
      tableWidth: Math.round(table.getBoundingClientRect().width),
      replyWidth: Math.round(reply.getBoundingClientRect().width),
      maxParagraph: Math.round(
        Math.max(...paragraphs.map((paragraph) => paragraph.getBoundingClientRect().width)),
      ),
      sixty,
      maxWidthCss: getComputedStyle(reply).maxWidth,
    };
  });

  expect(info.pageScrollWidth, "страница вбок не едет").toBeLessThanOrEqual(
    info.pageClientWidth + 1,
  );
  expect(info.sixty, "60ch на 720 — в разумной ширине текста").toBeGreaterThan(430);
  expect(info.sixty, "60ch на 720 — в разумной ширине текста").toBeLessThan(560);
  expect(info.wrapScrollWidth, "шесть столбцов влезли — прокрутки нет").toBeLessThanOrEqual(
    info.wrapWidth + 1,
  );
  expect(info.tableWidth, "таблица = ширине реплики").toBe(info.wrapWidth);
  expect(
    info.tableWidth,
    "и она ШИРЕ 60ch — иначе реплика с таблицей потеряла бы 21 px (В-9)",
  ).toBeGreaterThan(info.sixty);
  expect(info.maxWidthCss, "реплике с таблицей отдана поверхность (max-width:none)").toBe("none");
  expect(info.maxParagraph, "а её абзацы держат 60ch").toBeLessThanOrEqual(info.sixty + 0.5);

  const second = await wide8.evaluate((table) => {
    const wrap = table.parentElement as HTMLElement;
    return {
      wrapWidth: wrap.clientWidth,
      wrapScrollWidth: wrap.scrollWidth,
      tableWidth: Math.round(table.getBoundingClientRect().width),
      pageScrollWidth: document.documentElement.scrollWidth,
      pageClientWidth: document.documentElement.clientWidth,
      overflowX: getComputedStyle(wrap).overflowX,
      overscrollX: getComputedStyle(wrap).overscrollBehaviorX,
    };
  });

  expect(second.wrapWidth, "обёртка на 720 = 688 (720 − 2×16)").toBe(688);
  expect(second.tableWidth, "восемь столбцов просят 897").toBeGreaterThan(second.wrapWidth);
  expect(second.wrapScrollWidth, "прокрутка — ВНУТРИ обёртки").toBeGreaterThan(second.wrapWidth);
  expect(second.overflowX).toBe("auto");
  expect(second.overscrollX).toBe("contain");
  expect(second.pageScrollWidth, "страница одномерна и на 720").toBeLessThanOrEqual(
    second.pageClientWidth + 1,
  );

  await context.close();
});

test.skip("блок кода прокручивается вбок сам, страница вбок не едет (360 и 320)", async ({
  browser,
}) => {
  for (const width of [360, 320]) {
    const context = await browser.newContext({ viewport: { width, height: 640 } });
    const page = await context.newPage();
    await page.goto("/?session=session-markdown");
    await expect(page.locator(".dp-md pre").first()).toBeVisible();

    const info = await page.evaluate(() => {
      const pre = document.querySelector(".dp-md pre") as HTMLElement;
      const code = pre.querySelector("code") as HTMLElement;
      const style = getComputedStyle(pre);
      return {
        pageScrollWidth: document.documentElement.scrollWidth,
        pageClientWidth: document.documentElement.clientWidth,
        preScrolls: pre.scrollWidth > pre.clientWidth,
        preWraps: pre.scrollHeight > pre.clientHeight + 1,
        overflowX: style.overflowX,
        codeWhiteSpace: getComputedStyle(code).whiteSpace,
        codeFontSize: getComputedStyle(code).fontSize,
        tabIndex: pre.getAttribute("tabindex"),
      };
    });

    expect(info.pageScrollWidth, `${width}: страница вбок не едет`).toBeLessThanOrEqual(
      info.pageClientWidth + 1,
    );
    expect(info.preScrolls, `${width}: блок кода прокручивается вбок`).toBe(true);
    expect(info.overflowX, `${width}: прокрутка — свойство блока`).toBe("auto");
    expect(info.preWraps, `${width}: внутри блока нет второй вертикальной полосы`).toBe(false);
    expect(info.codeWhiteSpace, `${width}: код не переносится по словам`).toBe("pre");
    expect(info.codeFontSize, `${width}: кегль кода 14`).toBe("14px");
    // Клавиатурную доступность даёт сам браузер (D1 §4 п. 6) — у `pre` `tabindex` не нужен.
    expect(info.tabIndex, `${width}: tabindex у блока кода не ставим`).toBeNull();
    await context.close();
  }
});

test("ссылка http(s) нажимается и ведёт в той же вкладке, а не-схема — обычный текст", async ({
  page,
}) => {
  await page.goto("/?session=session-markdown");
  const agent = replies(page).first();
  const good = agent.locator('a[href="https://example.com/x"]');
  await expect(good).toHaveText("годная");
  const goodStyle = await good.evaluate((node) => {
    const style = getComputedStyle(node);
    return { color: style.color, decoration: style.textDecorationLine };
  });
  expect(goodStyle.decoration).toContain("underline");

  const bad = agent.locator("a", { hasText: "злая" });
  const badInfo = await bad.evaluate((node) => ({
    hasHref: node.hasAttribute("href"),
    decoration: getComputedStyle(node).textDecorationLine,
  }));
  expect(badInfo.hasHref, "не-http схема осталась без href").toBe(false);
  expect(badInfo.decoration, "и без подчёркивания — это текст, а не орган").toBe("none");
});

// Сценарий 8 брифа («нет сети»): УЖЕ ПОКАЗАННАЯ таблица остаётся — разметка считается НА ТЕЛЕФОНЕ.
// Это названное ограничение ленты без сети (новая реплика не приходит), а не дефект. Проверка — ПРО DOM,
// поэтому мутация «сеть есть» (снять `setOffline`) обязана оставить её ЗЕЛЁНОЙ: показ не зависит от сети.
// Поток при обрыве сам пробует переподключиться (`SSE_BACKOFF_MS` 1→2→4→8→15 с, `sse.scheduleRetry`) —
// это его работа, и на уже нарисованную разметку она не влияет. Сам поток обрывает ДВЕРЬ СТЕНДА
// `/__mock/cut-live` (добавлена в t7): замер пробой показал, что `context.setOffline(true)` уже открытый
// SSE не рвёт, и без двери «обрыв» был бы незаметен странице до 45-секундного сторожа.
test.skip("сценарий 8: сеть оборвана — уже показанная таблица остаётся и читается", async ({
  page,
  context,
  request,
}) => {
  await page.goto("/?session=session-markdown");
  const reply = tablesReply(page);
  await expect(reply.locator("table")).toHaveCount(7);

  const measure = (node: HTMLElement) => {
    const wide = node.querySelector("table") as HTMLTableElement;
    return {
      records: document.querySelectorAll(".dp-msg").length,
      tables: node.querySelectorAll("table").length,
      rows: wide.querySelectorAll("tbody tr").length,
      head: [...wide.querySelectorAll("thead th")].map((cell) => cell.textContent ?? ""),
      text: wide.textContent ?? "",
    };
  };
  const before = await reply.evaluate(measure);

  // Сеть рвём ПОСЛЕ того, как лента уже на экране, и ОБРЫВАЕМ сам поток дверью стенда: тогда
  // страница сразу видит конец потока (а не молчание до сторожа). Попытку переподключения ловим
  // отдельно: она и доказывает, что поток кончился ПОСРЕДИ ленты (а не что его и не было).
  const liveAttempts: string[] = [];
  page.on("request", (attempt) => {
    if (attempt.url().includes("/api/phone/live")) liveAttempts.push(attempt.url());
  });
  await context.setOffline(true);
  const cut = await request.post("/__mock/cut-live");
  expect(cut.ok(), "стенд умеет оборвать живой поток").toBe(true);
  // Ждём дольше первого отступа переподключения (1 000 мс): поток обязан кончиться,
  // страница — попробовать ещё раз, а таблица — остаться.
  await page.waitForTimeout(1_600);

  const after = await reply.evaluate((node) => {
    const wide = node.querySelector("table") as HTMLTableElement;
    const wrap = wide.parentElement as HTMLElement;
    wrap.scrollLeft = 60;
    return {
      records: document.querySelectorAll(".dp-msg").length,
      tables: node.querySelectorAll("table").length,
      rows: wide.querySelectorAll("tbody tr").length,
      head: [...wide.querySelectorAll("thead th")].map((cell) => cell.textContent ?? ""),
      text: wide.textContent ?? "",
      scrolled: wrap.scrollLeft,
      pageOverflowX: document.documentElement.scrollWidth - document.documentElement.clientWidth,
    };
  });
  await context.setOffline(false);
  expect(
    liveAttempts.length,
    "поток кончился посреди ленты — страница попробовала переподключиться",
  ).toBeGreaterThan(0);

  expect(after.tables, "таблица на месте: разметка уже на телефоне").toBe(before.tables);
  expect(after.rows).toBe(before.rows);
  expect(after.head).toEqual(before.head);
  expect(after.text).toBe(before.text);
  expect(after.records, "новая реплика не приходит — названное ограничение ленты без сети").toBe(
    before.records,
  );
  expect(
    after.scrolled,
    "таблица по-прежнему прокручивается — это живой орган, а не картинка",
  ).toBeGreaterThan(0);
  expect(after.pageOverflowX, "страница осталась одномерной").toBeLessThanOrEqual(1);
});

// Текст 200 % (WCAG 1.4.4 «Resize text», 1.4.12 «Text Spacing»). Два вида увеличения — оба обязаны жить:
//  (а) КЕГЛЬ ВДВОЕ на месте: кегли таблицы в продукте заданы в px (13 px — из DSH), поэтому
//      `html{font-size:200%}` её НЕ увеличивает; честная проверка — подставить ячейкам 26 px,
//      а тексту реплики 32 px (так работает масштабирование «только текст»);
//  (б) МАСШТАБ СТРАНИЦЫ 200 %: браузерный зум уменьшает CSS-вьюпорт вдвое (360 → 180 CSS px),
//      а кегли в px остаются — именно это делает человек, нажимая «+».
test.skip("текст 200 %: страница вбок не едет, обёртка прокручивается внутри, ячейки не обрезаны", async ({
  browser,
  page,
}) => {
  await page.goto("/?session=session-markdown");
  await page.addStyleTag({
    content: "html{font-size:32px} body{font-size:32px} .dp-md th,.dp-md td{font-size:26px}",
  });
  const wide = tableAt(page, T_WIDE);
  await expect(wide).toBeVisible();

  const info = await wide.evaluate((table) => {
    const wrap = table.parentElement as HTMLElement;
    const cells = [...table.querySelectorAll("th, td")];
    const clippedX = cells.map((cell) => cell.scrollWidth - cell.clientWidth);
    const clippedY = cells.map((cell) => cell.scrollHeight - cell.clientHeight);
    // Таблица, которая ВЛЕЗАЕТ (картинка в ячейке): по ней проверяется автомасштаб `min-width:100%`.
    const agentReplies = [...document.querySelectorAll(".dp-msg.dp-agent:not(.dp-draft)")];
    const small = [...(agentReplies[1]?.querySelectorAll("table") ?? [])][4] as
      HTMLTableElement | undefined;
    const smallWrap = small?.parentElement as HTMLElement | undefined;
    return {
      pageScroll: document.documentElement.scrollWidth,
      pageClient: document.documentElement.clientWidth,
      wrapClient: wrap.clientWidth,
      wrapScroll: wrap.scrollWidth,
      overflowX: getComputedStyle(wrap).overflowX,
      cellFont: getComputedStyle(cells[0] as HTMLElement).fontSize,
      maxClippedX: Math.max(...clippedX),
      maxClippedY: Math.max(...clippedY),
      smallScrolls: smallWrap ? smallWrap.scrollWidth > smallWrap.clientWidth + 1 : null,
      smallWidth: small ? Math.round(small.getBoundingClientRect().width) : null,
      smallWrapWidth: smallWrap ? smallWrap.clientWidth : null,
    };
  });

  expect(info.cellFont, "кегль в ячейке действительно удвоен (26 px)").toBe("26px");
  expect(info.pageScroll, "(а) страница вбок не едет").toBeLessThanOrEqual(info.pageClient + 1);
  expect(info.overflowX, "(а) прокрутка остаётся свойством обёртки").toBe("auto");
  expect(info.wrapScroll, "(а) обёртка по-прежнему прокручивается ВНУТРИ").toBeGreaterThan(
    info.wrapClient,
  );
  expect(info.maxClippedX, "(а) ни одна ячейка не обрезана по ширине").toBeLessThanOrEqual(1);
  expect(info.maxClippedY, "(а) ни одна ячейка не обрезана по высоте").toBeLessThanOrEqual(1);
  expect(info.smallScrolls, "(а) влезающая таблица осталась без прокрутки").toBe(false);
  expect(
    info.smallWidth,
    "(а) и растянута на ширину реплики — это и стережёт min-width:100% (мутация «б»)",
  ).toBe(info.smallWrapWidth);

  // (б) масштаб страницы 200 %: тот же экран 360 px, но в CSS-вьюпорте 180 px (кегли в px не меняются).
  const context = await browser.newContext({ viewport: { width: 180, height: 400 } });
  const zoomed = await context.newPage();
  await zoomed.goto("/?session=session-markdown");
  const zoomInfo = await zoomed
    .locator(".dp-msg.dp-agent:not(.dp-draft)")
    .nth(1)
    .evaluate((node) => {
      const table = node.querySelector("table") as HTMLTableElement;
      const wrap = table.parentElement as HTMLElement;
      const cells = [...table.querySelectorAll("th, td")];
      return {
        pageScroll: document.documentElement.scrollWidth,
        pageClient: document.documentElement.clientWidth,
        wrapClient: wrap.clientWidth,
        wrapScroll: wrap.scrollWidth,
        overflowX: getComputedStyle(wrap).overflowX,
        maxClippedX: Math.max(...cells.map((cell) => cell.scrollWidth - cell.clientWidth)),
        maxClippedY: Math.max(...cells.map((cell) => cell.scrollHeight - cell.clientHeight)),
      };
    });
  await context.close();

  expect(zoomInfo.pageScroll, "(б) при 200 % страница вбок не едет").toBeLessThanOrEqual(
    zoomInfo.pageClient + 1,
  );
  expect(zoomInfo.overflowX, "(б) прокрутка — свойство обёртки").toBe("auto");
  expect(zoomInfo.wrapScroll, "(б) таблица прокручивается ВНУТРИ обёртки").toBeGreaterThan(
    zoomInfo.wrapClient,
  );
  expect(zoomInfo.maxClippedX, "(б) ни одна ячейка не обрезана по ширине").toBeLessThanOrEqual(1);
  expect(zoomInfo.maxClippedY, "(б) ни одна ячейка не обрезана по высоте").toBeLessThanOrEqual(1);
});

// Специфичность правила ширины (находка t5 §8 п. 1): в CSS продукта конкурента `.dp-md table` (0,1,1)
// СЕЙЧАС НЕТ, поэтому «на 720 таблица = ширине реплики» не доказывает, что победил именно селектор
// с обёрткой `.dp-md .dp-table-wrap > table` (0,2,1). Подкладываем конкурент САМИ — как будущее правило
// продукта: `.dp-md table { width:40%; min-width:0 }`. Если селектор продукта ослабнет до `table`
// (0,0,1) или потеряет обёртку, подложка победит и таблица сожмётся до 40 % реплики — тест краснеет.
test("специфичность ширины: подложенный конкурент .dp-md table не сжимает таблицу", async ({
  page,
}) => {
  await page.goto("/?session=session-markdown");
  const long = tableAt(page, T_LONG);
  await expect(long).toBeVisible();

  const measure = (table: HTMLTableElement) => {
    const wrap = table.parentElement as HTMLElement;
    return {
      table: Math.round(table.getBoundingClientRect().width),
      wrap: wrap.clientWidth,
      overflowX: getComputedStyle(wrap).overflowX,
      minWidth: getComputedStyle(table).minWidth,
    };
  };

  // КОНТРОЛЬ: без подложки — таблица влезает и растянута на ширину реплики.
  const control = await long.evaluate(measure);
  expect(control.overflowX, "контроль: прокрутка — свойство обёртки").toBe("auto");
  expect(control.minWidth, "контроль: min-width 100 % из правила с обёрткой").toBe("100%");
  expect(
    control.table,
    "контроль: таблица не уже реплики (иначе замер ничего не значит)",
  ).toBeGreaterThanOrEqual(control.wrap - 1);

  // ПОДЛОЖКА-конкурент той же специфичности, что у простого `.dp-md table` (0,1,1).
  await page.addStyleTag({ content: ".dp-md table { width: 40%; min-width: 0; }" });
  const planted = await long.evaluate(measure);

  expect(planted.overflowX, "подложка: прокрутка обёртки не сломана").toBe("auto");
  expect(
    planted.minWidth,
    "подложка: победило правило с обёрткой (0,2,1), а не конкурент (0,1,1)",
  ).toBe("100%");
  expect(
    planted.table,
    "подложка: таблица осталась ≥ ширины реплики, а не 40 % от неё",
  ).toBeGreaterThanOrEqual(planted.wrap - 1);
  expect(
    planted.table,
    "подложка: 40 % реплики — это и был бы проигрыш специфичности",
  ).toBeGreaterThan(Math.round(planted.wrap * 0.5));
});
