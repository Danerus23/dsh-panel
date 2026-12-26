// Волна 8 (5.1): вибро 10 мс — `navigator.vibrate`; rich-haptics в вебе недоступен (PROPOSAL,
// X.3). Вибрация — только в причинный момент (commit): открытие long-press меню и т.п.
// Отказ API (нет метода, запрет автозапуска без жеста) — не ошибка экрана: жест работает без неё.

/** Длительность одного вибро-импульса (слово владельца: 10 мс). */
export const HAPTIC_COMMIT_MS = 10;

export function vibrate(ms: number = HAPTIC_COMMIT_MS): void {
  try {
    if (typeof navigator === "undefined" || typeof navigator.vibrate !== "function") return;
    navigator.vibrate(ms);
  } catch {
    // Вибро — необязательная добавка; её отказ не ломает действие.
  }
}
