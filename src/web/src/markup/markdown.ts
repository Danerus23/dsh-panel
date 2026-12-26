// РАЗМЕТКА РЕПЛИКИ АГЕНТА (S3c): marked 18.2.0 → DOMPurify 3.4.17 с ЯВНЫМ конфигом границ.
//
// Факты A1 (`_team\s3c\a1-parser.md`), на которых стоит этот файл:
//   * у marked 18.2.0 опции `html` НЕТ ВООБЩЕ — сырой HTML гасится только перекрытием рендерера
//     (`use({renderer:{html:()=>""}})`); а `options.renderer` частичным объектом ломает парсер
//     (`this.renderer.heading is not a function`), поэтому перекрытия идут через `use()` —
//     marked сливает их с базовым рендерером сам;
//   * ссылки marked НЕ фильтрует (`javascript:`, `data:`, `//host` выходят в `href` как есть) —
//     схемы режет только санитайзер через `ALLOWED_URI_REGEXP`;
//   * умолчания DOMPurify границы владельца НЕ держат: без конфига проходят `style=`, `<img>`
//     и `<table>` — поэтому конфиг ниже сужает теги и атрибуты явно;
//   * `data:`-картинку CSP пропускает (`img-src 'self' data:`), значит «картинок нет» обязан
//     обеспечить КОД: рендерер отдаёт alt-текст, а `<img>` стоит в `FORBID_TAGS`.
//
// Правила вида — D1 (`_team\s3c\d1-vid.md`) и D12 (`_team\d12-tablicy\d1-vid.md`): заголовки
// опускаются рендерером до h4–h6, таблица — НАСТОЯЩИЙ орган с обёрткой прокрутки (D12 §3),
// у ссылок нет `target` (та же вкладка) и нет `title`. С DEF-202 ОРГАН и блок кода: полоса-шапка
// над кодом с ОДНИМ значком копирования (`renderer.code`), своего `<button>` текст реплики не родит.

import DOMPurify from "dompurify";
import { Marked } from "marked";

/**
 * Теги, которые вообще могут появиться в ленте: ровно то, что перечислено в D1 §2, плюс органы
 * таблицы D12 §3 (`div` — ТОЛЬКО обёртка `.dp-table-wrap`, других `div` рендерер не выдаёт).
 */
export const MARKUP_ALLOWED_TAGS = [
  "p",
  "br",
  "strong",
  "em",
  "del",
  "code",
  "pre",
  "blockquote",
  "ul",
  "ol",
  "li",
  "h4",
  "h5",
  "h6",
  "a",
  "hr",
  "table",
  "thead",
  "tbody",
  "tr",
  "th",
  "td",
  "div",
  // DEF-202: органы, которые ставит САМ рендерер (значок копирования блока кода), а не текст
  // реплики. Сырой `<button>` из текста остаётся текстом: блочный HTML гасит `renderer.html`,
  // инлайн — тоже, и это закреплено тестом (`сырой <button> не орган`).
  "button",
] as const;

/**
 * Атрибуты: `href` (ссылка), `class` (его ставит marked для `language-*`; с D12 на нём держится и
 * выравнивание столбца — `dp-ta-c`/`dp-ta-e`), `scope` (только `th scope="col"`, D12 §3 п. 4) и
 * `tabindex` (только `0` у обёртки таблицы — отступление №39: прокручиваемый блок обязан быть
 * достижим с клавиатуры, WCAG 2.1.1). `title` и `target` не разрешены: на телефоне наведения
 * нет, а ссылка открывается в той же вкладке (D1 §5–§6).
 */
export const MARKUP_ALLOWED_ATTR = [
  "href",
  "class",
  "scope",
  "tabindex",
  "type",
  "aria-label",
] as const;

/**
 * Явный конфиг санитайзера — границы владельца: ни style, ни картинок, ни сырого HTML. Таблица —
 * орган (D12), но только тот, что умеет GFM: `caption`, `tfoot`, `colgroup`, `colspan`/`rowspan` и
 * `scope="row"` в allowlist не значатся, значит из разметки прийти не могут.
 */
export const MARKUP_PURIFY = {
  ALLOWED_TAGS: [...MARKUP_ALLOWED_TAGS],
  ALLOWED_ATTR: [...MARKUP_ALLOWED_ATTR],
  ALLOW_DATA_ATTR: false,
  // ⚠️ ЛОВУШКА (поймана тестом, а не глазами): `scope` и `tabindex` — НЕ URI-атрибуты, а DOMPurify
  // пускает атрибут, только если его значение проходит `ALLOWED_URI_REGEXP` (или атрибут объявлен
  // URI-безопасным). С нашим строгим `^https?://` значения «col» и «0» не проходят — и санитайзер
  // МОЛЧА вырезает `scope="col"` и `tabindex="0"`. Поэтому оба объявлены URI-безопасными явно.
  // `type` — по той же причине: значение «button» не URL, и без этой строки санитайзер снимает
  // `type` у органа (проверено тестом). `aria-label` держится сам: DOMPurify пускает ARIA-атрибуты
  // (ALLOW_ARIA_ATTR) ДО проверки значения по URI-шаблону, поэтому имя органа не режется.
  ADD_URI_SAFE_ATTR: ["scope", "tabindex", "type"],
  // Ссылки — только http/https. `javascript:`, `data:`, `ftp:`, `//host` и относительные
  // остаются `<a>` без `href`, то есть обычным текстом (D1 §5).
  ALLOWED_URI_REGEXP: /^https?:\/\//iu,
  FORBID_TAGS: [
    "img",
    // `table` здесь больше НЕТ (D12, 15.11.2026): таблица — орган ленты. Сырой `<table>` из текста
    // не придёт всё равно: блочный HTML гасит перекрытый `renderer.html`, инлайн — тоже.
    "style",
    "script",
    "svg",
    "math",
    "iframe",
    "object",
    "embed",
    "form",
    "input",
    "template",
    "noscript",
    "h1",
    "h2",
    "h3",
  ],
  FORBID_ATTR: ["style", "target", "title"],
};

/**
 * Выравнивание столбца GFM (`:---:` / `:--:` / `---:`) — КЛАССОМ, не `style=`: `style` в ленте
 * запрещён санитайзером (D12 §3 п. 6, §6 п. 8). `left`/`null` — умолчание `start`, класса нет.
 */
function alignAttr(align: "center" | "left" | "right" | null | undefined): string {
  if (align === "center") return ' class="dp-ta-c"';
  if (align === "right") return ' class="dp-ta-e"';
  return "";
}

/** Экранирование текста, который рендерер отдаёт как ТЕКСТ (alt картинки, аварийный путь). */
function escapeText(text: string): string {
  return text
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
}

/**
 * Парсер с перекрытиями. `use()` (а не `options.renderer`) — потому что частичный рендерер
 * в опциях marked 18.2.0 роняет парсер.
 */
// Слот имени органа на время ОДНОГО синхронного разбора: перекрытие `code` видит только токен, а
// имя («Копировать» / «Copy» / «复制») приходит из словаря — параметром `renderMarkup`. Сброс — в
// `finally` разбора, поэтому метка не живёт дольше своего вызова и в кэш с чужим словом не попадает.

let copyLabel = "";

const parser = new Marked({ gfm: true, breaks: false });

parser.use({
  renderer: {
    /** Сырой HTML — НЕ орган: инлайн-теги гасятся, текст между ними остаётся (D1 §7). */
    html() {
      return "";
    },

    /** Картинка — её alt-текст обычным текстом; пустой alt — ничего (D1 §7). */
    image({ text }) {
      return escapeText(text ?? "");
    },

    /**
     * Блок кода — ОРГАН (DEF-202, слово владельца 18.11.2026; вид — `_team\def-202\r3-itog.md`):
     * пустая ПОЛОСА-ШАПКА над кодом, а в её правой части — ОДИН значок копирования без подписи.
     * Копирует только код СВОЕГО блока: полосы и языка в буфер не попадает (`textContent` самого
     * `<pre>`). Сырой `<button>` из текста реплики сюда не доходит никогда: HTML гасит `renderer.html`,
     * поэтому орган рождается ТОЛЬКО здесь — и это закреплено тестом.
     */
    code({ text, lang, escaped }) {
      // Язык — как у marked: первое слово после ``` и только оно (\`js title\` → `js`).
      const langName = (lang ?? "").match(/^\S*/u)?.[0] ?? "";
      // `text` у marked кончается переводом строки; хвостовой не копим дважды (база — та же логика).
      const body = text === "" ? "" : `${text.replace(/\n$/u, "")}\n`;
      const langClass = langName === "" ? "" : ` class="language-${escapeText(langName)}"`;
      return (
        `<div class="dp-code">` +
        `<div class="dp-code-bar">` +
        `<button type="button" class="dp-code-copy" aria-label="${escapeText(copyLabel)}"></button>` +
        `</div>` +
        `<pre><code${langClass}>${escaped ? body : escapeText(body)}</code></pre>` +
        `</div>\n`
      );
    },

    /**
     * Заголовок опускается РЕНДЕРЕРОМ, а не CSS: на экране уже есть `h1` сессии и `h2` разделов,
     * и `h1` внутри реплики читалка объявила бы новой страницей (D1 §3, база `03` п. 9).
     */
    heading({ tokens, depth }) {
      const level = depth <= 2 ? 4 : depth <= 4 ? 5 : 6;
      return `<h${level}>${this.parser.parseInline(tokens)}</h${level}>\n`;
    },

    /**
     * Таблица — НАСТОЯЩИЙ орган (D12, `_team\d12-tablicy\d1-vid.md` §3): обёртка для прокрутки
     * ВНУТРИ себя, шапка `th scope="col"`, тело — только если строки есть. Содержимое ячейки —
     * тот же инлайн-разбор, что у абзаца: картинка остаётся alt-текстом, сырой HTML — текстом.
     */
    table({ header, rows, align }) {
      const head = header
        .map(
          (cell, index) =>
            `<th scope="col"${alignAttr(align[index])}>${this.parser.parseInline(cell.tokens).trim()}</th>`,
        )
        .join("");
      const body = rows
        .map(
          (row) =>
            `<tr>${row
              .map(
                (cell, index) =>
                  `<td${alignAttr(align[index])}>${this.parser.parseInline(cell.tokens).trim()}</td>`,
              )
              .join("")}</tr>`,
        )
        .join("");
      // `<tbody>` — только когда строки есть (как у DSH): таблица «только с шапкой» показывает
      // одну строку шапки и не выдумывает слов (D12 §3 п. 2). `tabindex="0"` — всегда: у нас нет
      // замера ширины в разметке, а прокручиваемый блок обязан быть достижим (отступление №39).
      return (
        `<div class="dp-table-wrap" tabindex="0">` +
        `<table><thead><tr>${head}</tr></thead>` +
        (rows.length > 0 ? `<tbody>${body}</tbody>` : "") +
        `</table></div>\n`
      );
    },
  },
});

/**
 * Кэш по ТЕКСТУ записи (A1 §6, п. 2): санитайз дороже разбора примерно в десять раз и линеен
 * по размеру, а лента перерисовывается на каждом событии потока. Значит разметка считается
 * ОДИН раз на запись, а не на отрисовку. Ключ — сам текст: одинаковый текст даёт одинаковый HTML.
 */
const CACHE = new Map<string, string>();
/** Потолок кэша: лента длинная, а память телефона не бесконечная — старые записи вытесняются. */
export const MARKUP_CACHE_MAX = 200;

/** Сброс кэша — для замеров «первая отрисовка / повторная» и для тестов. */
export function resetMarkupCache(): void {
  CACHE.clear();
}

/** Сколько записей сейчас в кэше (для проверки «кэш работает»). */
export function markupCacheSize(): number {
  return CACHE.size;
}

function parse(text: string, label: string): string {
  copyLabel = label;
  try {
    return parser.parse(text, { async: false });
  } catch {
    // Разбор не удался — реплика не пропадает: показываем её текстом (названная деградация).
    return `<p>${escapeText(text)}</p>`;
  } finally {
    copyLabel = "";
  }
}

function sanitize(html: string): string {
  return DOMPurify.sanitize(html, MARKUP_PURIFY);
}

/**
 * HTML реплики агента: `render → sanitize → set`. Сырая строка парсера в DOM не попадает никогда —
 * `dangerouslySetInnerHTML` получает только результат этой функции. `copyLabel` — доступное имя
 * органа копирования из словаря (`t("PhoneWebCopyLabel")`): оно входит в ключ кэша вместе с текстом.
 */
export function renderMarkup(text: string, label: string): string {
  if (text.trim() === "") return "";
  // Ключ — текст ВМЕСТЕ с именем органа: одинаковый текст на другом языке — другая разметка.
  const key = `${label}\u0000${text}`;
  const cached = CACHE.get(key);
  if (cached !== undefined) return cached;
  const html = sanitize(parse(text, label));
  CACHE.set(key, html);
  if (CACHE.size > MARKUP_CACHE_MAX) {
    const oldest = CACHE.keys().next().value;
    if (oldest !== undefined) CACHE.delete(oldest);
  }
  return html;
}
