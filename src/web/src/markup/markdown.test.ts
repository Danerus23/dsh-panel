// Разметка реплики агента (S3c): что показываем, что гасим и чем это проверяется.
//
// Набор — прямой перечень границ владельца (решение 31.10.2026) и правил D1:
// ни сырого HTML, ни картинок, ни `style=`, ссылки только http/https и в той же вкладке. С D12 таблица —
// НАСТОЯЩИЙ орган (обёртка прокрутки, `th scope="col"`), а не текст строкой через « | ».
// Санитайзер обязателен: его умолчания эти границы НЕ держат (A1 §4.2), поэтому проверяем результат,
// а не «мы аккуратно написали».

import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { MARKUP_PURIFY, markupCacheSize, renderMarkup, resetMarkupCache } from "./markdown";

/** Имя органа копирования — как его отдаёт словарь (`PhoneWebCopyLabel`). */
const COPY_LABEL = "Копировать";

/** HTML разметки → DOM, как его получит браузер. */
function dom(text: string, label = COPY_LABEL): HTMLElement {
  const host = document.createElement("div");
  host.innerHTML = renderMarkup(text, label);
  return host;
}

describe("разметка реплики агента", () => {
  it("абзац, жирный, курсив, зачёркнутое, инлайн-код и цитата", () => {
    const host = dom("Абзац **жирный** *курсив* ~~старое~~ `код` и хвост\n\n> цитата");
    expect(host.querySelectorAll("p")).toHaveLength(2);
    expect(host.querySelector("strong")?.textContent).toBe("жирный");
    expect(host.querySelector("em")?.textContent).toBe("курсив");
    expect(host.querySelector("del")?.textContent).toBe("старое");
    expect(host.querySelector("blockquote")?.textContent).toContain("цитата");
    // Инлайн-код — ВНУТРИ абзаца, а не блоком (D1 В-1): иначе он ломает строку.
    const inline = host.querySelector("p code");
    expect(inline?.textContent).toBe("код");
    expect(inline?.closest("pre")).toBeNull();
  });

  it("заголовки разметки опущены рендерером до h4–h6, h1–h3 не появляются", () => {
    const host = dom("# раз\n\n## два\n\n### три\n\n#### четыре\n\n##### пять\n\n###### шесть");
    expect(host.querySelectorAll("h1")).toHaveLength(0);
    expect(host.querySelectorAll("h2")).toHaveLength(0);
    expect(host.querySelectorAll("h3")).toHaveLength(0);
    expect([...host.querySelectorAll("h4,h5,h6")].map((node) => node.tagName)).toEqual([
      "H4",
      "H4",
      "H5",
      "H5",
      "H6",
      "H6",
    ]);
  });

  it("списки и блок кода с классом языка", () => {
    const host = dom("- раз\n- два\n  - вложенный\n\n```js\nconst a = 1;\n```");
    expect(host.querySelectorAll("ul > li").length).toBeGreaterThanOrEqual(3);
    const code = host.querySelector("pre > code");
    expect(code?.textContent).toContain("const a = 1;");
    // `class` разрешён (его ставит marked), но вид на нём не держится — только тег.
    expect(code?.getAttribute("class")).toBe("language-js");
  });

  it("DEF-202: у КАЖДОГО блока кода — полоса-шапка и РОВНО ОДИН значок копирования", () => {
    const host = dom("```js\nconst a = 1;\n```\n\nмежду\n\n```\nвторой блок\n```");
    const blocks = [...host.querySelectorAll("div.dp-code")];
    expect(host.querySelectorAll("pre"), "два блока кода — два pre").toHaveLength(2);
    expect(blocks, "каждый блок обёрнут: иначе шапке неоткуда взяться").toHaveLength(2);
    for (const block of blocks) {
      const bar = block.querySelector(":scope > div.dp-code-bar");
      const pre = block.querySelector(":scope > pre");
      expect(bar, "полоса-шапка — прямой ребёнок блока").not.toBeNull();
      expect(pre, "код — прямой ребёнок блока").not.toBeNull();
      // Шапка идёт ПЕРЕД кодом (полоса над кодом), а не поверх него.
      expect(bar?.nextElementSibling?.tagName).toBe("PRE");
      expect(bar?.querySelectorAll("button"), "в шапке один значок").toHaveLength(1);
      expect(block.querySelectorAll("button"), "в блоке всего один значок").toHaveLength(1);
      expect(
        pre?.querySelectorAll("button"),
        "внутри pre органа НЕТ — только в шапке",
      ).toHaveLength(0);
      const button = bar?.querySelector("button");
      expect(button?.getAttribute("type"), "кнопка не отправит форму").toBe("button");
      expect(button?.getAttribute("class")).toBe("dp-code-copy");
      // Имя — из словаря, и это ЕДИНСТВЕННОЕ, что орудие говорит.
      expect(button?.getAttribute("aria-label")).toBe(COPY_LABEL);
      expect(button?.textContent, "видимой подписи нет").toBe("");
    }
    // Копирование берёт текст `pre`, а не шапки: язык тоже в буфер не попадает.
    expect(blocks[0]?.querySelector("pre")?.textContent).toBe("const a = 1;\n");
    expect(blocks[0]?.querySelector("pre code")?.textContent).not.toContain("js");
  });

  it("DEF-202: имя органа берётся из словаря и не застревает в кэше между языками", () => {
    resetMarkupCache();
    const text = "```\nкод\n```";
    expect(dom(text, "Copy").querySelector("button")?.getAttribute("aria-label")).toBe("Copy");
    expect(dom(text, "复制").querySelector("button")?.getAttribute("aria-label")).toBe("复制");
    expect(dom(text, "Copy").querySelector("button")?.getAttribute("aria-label")).toBe("Copy");
    // Ключ кэша — текст ПЛЮС имя: у двух языков разные ключи, а повторный "Copy" — попадание.
    expect(markupCacheSize(), "два ключа: два разных имени у одного текста").toBe(2);
    resetMarkupCache();
  });

  it("DEF-202: сырой `<button>` из текста реплики — НЕ орган", () => {
    const host = dom(
      [
        '<button type="button" class="dp-code-copy" aria-label="Копировать">ловушка</button>',
        "",
        "```\nнастоящий код\n```",
      ].join("\n"),
    );
    // Блочный сырой HTML гасится, инлайн-тег — тоже, но ТЕКСТ между ними остаётся (D1 §7): значит
    // кнопка в разметке РОВНО одна — наша, из `renderer.code`.
    expect(host.querySelectorAll("button"), "второй кнопки текст не родил").toHaveLength(1);
    expect(host.querySelector("button")?.closest(".dp-code-bar")).not.toBeNull();
    expect(host.textContent, "сказанное не пропало").toContain("ловушка");
  });

  it("сырой HTML — текстом, а не органом: <b> теряет тег, <script>/<style> исчезают", () => {
    const host = dom(
      "до <b>привет</b> после\n\n<script>alert(1)</script>\n\n<style>body{color:red}</style>",
    );
    expect(host.querySelector("b")).toBeNull();
    expect(host.querySelector("script")).toBeNull();
    expect(host.querySelector("style")).toBeNull();
    expect(host.textContent).toContain("привет");
    expect(host.textContent).toContain("до");
    expect(host.textContent).toContain("после");
    expect(host.innerHTML).not.toContain("<script");
    expect(host.innerHTML).not.toContain("style=");
  });

  it("картинка — её alt-текстом; в DOM нет ни одного <img> и ни одного data:-источника", () => {
    const host = dom("![alt текст](https://example.com/x.png)\n\n![](data:image/png;base64,AAAA)");
    expect(host.querySelector("img")).toBeNull();
    expect(host.innerHTML).not.toContain("data:image");
    expect(host.textContent).toContain("alt текст");
  });

  it("таблица — настоящая: обёртка прокрутки, thead с th scope=col, tbody с td", () => {
    const host = dom("| имя | итог |\n| --- | --- |\n| сборка | зелёная |");
    const wrap = host.querySelector("div.dp-table-wrap");
    expect(wrap, "обёртка — всегда, иначе прокручивать нечего").not.toBeNull();
    expect(wrap?.getAttribute("tabindex"), "прокручиваемый блок достижим с клавиатуры").toBe("0");

    const table = wrap?.querySelector(":scope > table");
    expect(table, "таблица — ребёнок обёртки").not.toBeNull();

    const th = [...(table?.querySelectorAll("thead > tr > th") ?? [])];
    expect(th.map((node) => node.textContent)).toEqual(["имя", "итог"]);
    for (const cell of th) {
      expect(cell.getAttribute("scope"), "th без scope — не шапка для читалки").toBe("col");
    }

    const td = [...(table?.querySelectorAll("tbody > tr > td") ?? [])];
    expect(td.map((node) => node.textContent)).toEqual(["сборка", "зелёная"]);
    for (const cell of td) {
      expect(cell.getAttribute("scope"), "scope — только у th").toBeNull();
    }

    // Разделитель GFM больше не показывается текстом: слова те же, но органом.
    expect(host.textContent).not.toContain("|");
  });

  it("XSS в ячейках: script, img onerror, onclick, javascript:, style=, colspan/rowspan", () => {
    const host = dom(
      [
        "| а | б |",
        "| --- | --- |",
        "| <script>alert(1)</script> | <img src=x onerror=alert(2)> |",
        '| <div onclick="alert(3)">накрыть</div> | [клик](javascript:alert(4)) |',
        '| <span style="color:red">алый</span> | <table><tr><td colspan="2" rowspan="2">свой</td></tr></table> |',
      ].join("\n"),
    );

    // Наша таблица одна: сырой `<table>` из текста второй не рожает.
    expect(host.querySelectorAll("table")).toHaveLength(1);
    expect(host.querySelectorAll("th")).toHaveLength(2);
    expect(host.querySelectorAll("td")).toHaveLength(6);

    for (const selector of [
      "script",
      "img",
      "[onclick]",
      "[style]",
      "td[colspan]",
      "td[rowspan]",
    ]) {
      expect(host.querySelector(selector), `${selector} не должен появляться`).toBeNull();
    }
    expect(host.querySelector("a[href]"), "javascript: остаётся текстом, а не ссылкой").toBeNull();
    expect(host.innerHTML).not.toMatch(/on\w+=/iu);
    expect(host.innerHTML).not.toContain("style=");
    expect(host.innerHTML).not.toContain("javascript:");
    // Инлайн-тег гасится, а сказанное остаётся: текст ячейки не пропадает (D1 §7).
    expect(host.textContent).toContain("алый");
  });

  it("пустая таблица (только шапка): один thead, тела нет, слов не прибавилось", () => {
    const host = dom("| только | шапка |\n| --- | --- |");
    expect(host.querySelector("table")).not.toBeNull();
    expect(host.querySelector("thead"), "шапка на месте").not.toBeNull();
    expect(
      host.querySelector("tbody"),
      "tbody — только когда строки есть (D12 §3 п. 2)",
    ).toBeNull();
    expect(host.querySelectorAll("th")).toHaveLength(2);
    expect(host.querySelectorAll("td")).toHaveLength(0);
    // Ни «нет данных», ни «пусто»: слов не выдумываем (--lang-selftest не растёт). Новую строку
    // в конце даёт сам блок рендерера (`</table></div>\n`) — она не слово.
    expect(host.textContent.trim()).toBe("толькошапка");
  });

  it("две таблицы в одной реплике — две обёртки, каждая со своей таблицей", () => {
    const host = dom(
      "| а | б |\n| --- | --- |\n| 1 | 2 |\n\nмежду ними текст\n\n| в | г |\n| --- | --- |\n| 3 | 4 |",
    );
    const wraps = [...host.querySelectorAll("div.dp-table-wrap")];
    expect(wraps).toHaveLength(2);
    for (const wrap of wraps) {
      expect(wrap.querySelectorAll("table"), "одна обёртка — одна таблица").toHaveLength(1);
    }
    expect(wraps[0]?.textContent).toContain("а");
    expect(wraps[1]?.textContent).toContain("в");
  });

  it("картинка в ячейке — только её alt-текст", () => {
    const host = dom("| файл |\n| --- |\n| ![схема](https://example.com/x.png) |");
    expect(host.querySelector("img")).toBeNull();
    expect(host.querySelector("td")?.textContent).toBe("схема");
  });

  it("выравнивание GFM — классом, а не style=", () => {
    const host = dom("| слева | центр | справа |\n| :--- | :---: | ---: |\n| a | b | c |");
    const th = [...host.querySelectorAll("th")];
    const td = [...host.querySelectorAll("td")];
    // `start` — умолчание: класса нет, иначе в разметке шум.
    expect(th[0]?.className).toBe("");
    expect(th[1]?.className).toBe("dp-ta-c");
    expect(th[2]?.className).toBe("dp-ta-e");
    expect(td[1]?.className).toBe("dp-ta-c");
    expect(td[2]?.className).toBe("dp-ta-e");
    // `style=` в ленте запрещён санитайзером (D12 §3 п. 6): выравнивание только классом.
    expect(host.innerHTML).not.toContain("style=");
    expect(host.innerHTML).not.toContain("text-align");
  });

  it("кэш не ломается: таблица считается один раз, повтор — из кэша", () => {
    resetMarkupCache();
    const text = "| а | б |\n| --- | --- |\n| 1 | 2 |";
    const first = renderMarkup(text, COPY_LABEL);
    expect(first).toContain("dp-table-wrap");
    expect(markupCacheSize()).toBe(1);
    expect(renderMarkup(text, COPY_LABEL)).toBe(first);
    expect(markupCacheSize()).toBe(1);
    resetMarkupCache();
  });

  it("ссылки: http/https остаются ссылкой в той же вкладке, прочие схемы — текстом", () => {
    const host = dom(
      [
        "[годная](https://example.com/x)",
        "[secure](http://example.com/y)",
        "[зло](javascript:alert(1))",
        "[данные](data:text/html,x)",
        "[фтп](ftp://example.com/z)",
        "[хост](//evil.example/z)",
        "[рядом](/session/1)",
      ].join(" и "),
    );
    const links = [...host.querySelectorAll("a")];
    const withHref = links.filter((node) => node.hasAttribute("href"));
    expect(withHref.map((node) => node.getAttribute("href"))).toEqual([
      "https://example.com/x",
      "http://example.com/y",
    ]);
    // Не-http схемы: элемент остаётся, но перехода нет — это обычный текст (D1 §5).
    expect(links.length).toBe(7);
    for (const link of links) {
      expect(link.hasAttribute("target"), "target не ставится — та же вкладка").toBe(false);
      expect(link.hasAttribute("title"), "title отброшен").toBe(false);
    }
  });

  it("XSS-набор: ни скриптов, ни обработчиков, ни style, ни встроенных фреймов", () => {
    const attacks = [
      '<img src=x onerror="alert(1)">',
      "<script>alert(2)</script>",
      '<svg><style><img src=x onerror="alert(3)"></style></svg>',
      '<math><mtext><table><mglyph><style><img src=x onerror="alert(4)">',
      '<iframe src="https://evil.example"></iframe>',
      '<object data="https://evil.example"></object>',
      '<embed src="https://evil.example">',
      '<form action="https://evil.example"><input name="x"></form>',
      "<template><img src=x onerror=alert(5)></template>",
      '<noscript><p title="</noscript><img src=x onerror=alert(6)>">',
      // Инлайн-сырой HTML: тег гасится, ТЕКСТ остаётся (D1 §7).
      '<span style="position:fixed;inset:0">накрыть</span>',
      '<a href="javascript:alert(7)">клик</a>',
      "# [x](javascript:alert(8))",
      "<h1>чужой заголовок</h1>",
    ];
    const host = dom(attacks.join("\n\n"));
    for (const selector of [
      "script",
      "img",
      "svg",
      "iframe",
      "object",
      "embed",
      "form",
      "input",
      "template",
      "noscript",
      "style",
      "h1",
    ]) {
      expect(host.querySelector(selector), `${selector} не должен появляться`).toBeNull();
    }
    expect(host.innerHTML).not.toMatch(/on\w+=/iu);
    expect(host.innerHTML).not.toContain("style=");
    expect(host.innerHTML).not.toContain("javascript:");
    expect(host.innerHTML).not.toContain("data:image");
    // «Накрыть» — текст инлайн-тега остаётся: сказанное не пропадает, теряется только тег/style.
    expect(host.textContent).toContain("накрыть");

    // НАЗВАННАЯ ЦЕНА (D1 §7): БЛОЧНЫЙ сырой HTML исчезает вместе с содержимым — это правило
    // владельца «нет сырого HTML», а не дефект вида; инлайн-тег текст оставляет (проверено выше).
    expect(dom('<div style="color:red">блок</div>').innerHTML.trim()).toBe("");
    expect(dom("<div>блок</div>").textContent).toBe("");
  });

  it("конфиг санитайзера назван явно: теги, атрибуты и схема ссылок", () => {
    expect(MARKUP_PURIFY.ALLOWED_TAGS).toContain("pre");
    expect(MARKUP_PURIFY.ALLOWED_TAGS).not.toContain("img");
    // D12: органы таблицы в allowlist, `scope` и `tabindex` в атрибутах (без них санитайзер
    // вырежет `th scope="col"` и сделает обёртку недостижимой с клавиатуры).
    for (const tag of ["table", "thead", "tbody", "tr", "th", "td", "div"]) {
      expect(MARKUP_PURIFY.ALLOWED_TAGS, `${tag} — орган D12`).toContain(tag);
    }
    expect(MARKUP_PURIFY.ALLOWED_ATTR).toEqual([
      "href",
      "class",
      "scope",
      "tabindex",
      "type",
      "aria-label",
    ]);
    // Без этого значения «col» и «0» не проходят строгий `ALLOWED_URI_REGEXP` (`^https?://`) и
    // атрибуты вырезаются молча — таблица теряет `scope="col"`, а обёртка — `tabindex="0"`.
    expect(MARKUP_PURIFY.ADD_URI_SAFE_ATTR).toEqual(["scope", "tabindex", "type"]);
    // `table` обязан УЙТИ из запретов: иначе санитайзер вырежет таблицу, и в ленте — пустота.
    expect(MARKUP_PURIFY.FORBID_TAGS ?? [], "table больше не запрещена").not.toContain("table");
    expect(MARKUP_PURIFY.FORBID_TAGS ?? []).toContain("img");
    expect(MARKUP_PURIFY.FORBID_ATTR).toContain("style");
    expect(MARKUP_PURIFY.ALLOWED_URI_REGEXP.test("https://example.com/x")).toBe(true);
    expect(MARKUP_PURIFY.ALLOWED_URI_REGEXP.test("http://example.com/x")).toBe(true);
    expect(MARKUP_PURIFY.ALLOWED_URI_REGEXP.test("javascript:alert(1)")).toBe(false);
    expect(MARKUP_PURIFY.ALLOWED_URI_REGEXP.test("//evil.example/x")).toBe(false);
    expect(MARKUP_PURIFY.ALLOWED_URI_REGEXP.test("/session/1")).toBe(false);
  });

  it("кэш по тексту записи: разметка считается один раз, повторы берутся из кэша", () => {
    resetMarkupCache();
    const text = "**одинаковый** текст";
    const first = renderMarkup(text, COPY_LABEL);
    expect(markupCacheSize()).toBe(1);
    const second = renderMarkup(text, COPY_LABEL);
    expect(second).toBe(first);
    expect(markupCacheSize()).toBe(1);
    renderMarkup("другой текст", COPY_LABEL);
    expect(markupCacheSize()).toBe(2);
    resetMarkupCache();
    expect(markupCacheSize()).toBe(0);
  });

  it("пустая реплика — пустая строка, а не «пустой абзац»", () => {
    expect(renderMarkup("", COPY_LABEL)).toBe("");
    expect(renderMarkup("   \n  ", COPY_LABEL)).toBe("");
  });

  it("dangerouslySetInnerHTML — две точки (ответ агента и отчёт хода), обе через renderMarkup", () => {
    // DEF-276: отчёт хода рисуется своим компонентом `TurnBlock` — это вторая (и последняя) точка
    // вставки HTML. Любая третья — красный тест.
    const files = ["../screens/SessionScreen.tsx", "../components/TurnBlock.tsx"];
    const all: string[] = [];
    for (const relative of files) {
      const source = readFileSync(join(import.meta.dirname, relative), "utf8");
      for (const hit of source.matchAll(/dangerouslySetInnerHTML/gu)) {
        expect(hit.index, "индекс вставки известен").toBeTypeOf("number");
        all.push(source.slice(Math.max(0, hit.index! - 200), hit.index! + 200));
      }
    }
    expect(all, "вставка HTML — две точки").toHaveLength(2);
    for (const around of all)
      expect(around, "вставляется результат renderMarkup").toContain("renderMarkup(");
  });
});
