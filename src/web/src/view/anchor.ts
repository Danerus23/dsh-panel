// ANCHOR POSITIONING (волна 8, трек A, 4.5): bell/tooltip привязаны к своему органу средствами
// браузера — `anchor-name`/`position-anchor`/`anchor()`, без ручной clamp-математики.
//
// Правило то же, что у движения: сначала — возможно ли; путь дешёвый и обратимый.
//   1) браузер понимает CSS anchor positioning (`CSS.supports("anchor-name: …")`) — компонент
//      помечает орган и панель классом `anchor-on`, позицию считает CSS (`position-try-fallbacks`
//      держит панель в экране), JS-кламп НЕ запускается;
//   2) браузер не понимает — остаётся прежний JS-кламп по `visualViewport` (connectionState не
//      трогаем): та же панель, то же место, тот же вид.
//
// Проверка читает именно этот вход (`anchorSupported`), поэтому e2e-подмена `CSS.supports`
// проверяет запасной путь, а не копию правила.

/** Поддерживает ли браузер CSS anchor positioning (проверяется по свойству-якорю). */
export function anchorSupported(): boolean {
  if (typeof CSS === "undefined" || typeof CSS.supports !== "function") return false;
  try {
    return CSS.supports("anchor-name: --dp-anchor");
  } catch {
    return false;
  }
}

/**
 * Визуальное окно совпадает с layout-вьюпортом (нет зума/WebAPK-клампа)? Тогда CSS-якорь
 * кладёт панель туда же, куда прежний JS-кламп. При зуме/сжатом визуальном окне (DEF-289)
 * кламп по `visualViewport` обязан работать — CSS-якорь о нём не знает: идём запасным путём.
 */
export function layoutViewportMatches(): boolean {
  if (typeof window === "undefined") return true;
  const view = window.visualViewport;
  if (view === null || view === undefined) return true;
  return Math.abs(view.offsetLeft) < 0.5 && Math.abs(view.width - window.innerWidth) < 0.5;
}

/** Можно ли сегодня ставить `anchor-on`: браузер умеет И окно не сжато/не сдвинуто. */
export function anchorUsable(): boolean {
  return anchorSupported() && layoutViewportMatches();
}
