// Тема: светлая/тёмная ПО СИСТЕМЕ (`prefers-color-scheme`), без своей кнопки.
//
// Цвета — наши смысловые переменные `--dp-*` (значения в `styles/tokens.css`); тёмную тему
// получает <body> через data-атрибут. Значения токенов в CSS — единственный источник: их же читает
// проверка контраста (`contrast.test.ts`), поэтому «поменяли цвет и забыли про контраст» падает прогоном.

export type Theme = "light" | "dark";

export function preferredTheme(): Theme {
  if (typeof window.matchMedia !== "function") return "light";
  return window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
}

/** Цвет системной полосы под тему (D2, DEF-264): светлая — #f4f5f7, тёмная — #16161a. */
const THEME_COLOR: Record<Theme, string> = { light: "#f4f5f7", dark: "#16161a" };

/** Динамический <meta name="theme-color">: браузер красит полосу цветом темы, а не статичным синим. */
function applyThemeColor(value: Theme): void {
  let meta = document.querySelector<HTMLMetaElement>('meta[name="theme-color"]');
  if (meta === null) {
    meta = document.createElement("meta");
    meta.name = "theme-color";
    document.head.appendChild(meta);
  }
  meta.content = THEME_COLOR[value];
}

/** Ставит тему на <html> и <body>, цвет полосы — на meta. Возвращает функцию снятия подписки. */
export function applyTheme(theme: Theme = preferredTheme()): () => void {
  const root = document.documentElement;
  const body = document.body;
  const set = (value: Theme) => {
    root.dataset["dpTheme"] = value;
    body.setAttribute("theme-mode", value);
    applyThemeColor(value);
  };
  set(theme);
  if (typeof window.matchMedia !== "function") return () => undefined;
  const query = window.matchMedia("(prefers-color-scheme: dark)");
  const onChange = (event: MediaQueryListEvent) => set(event.matches ? "dark" : "light");
  query.addEventListener("change", onChange);
  return () => query.removeEventListener("change", onChange);
}
