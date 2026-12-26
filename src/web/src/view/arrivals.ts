// ЖИВОСТЬ ЛЕНТЫ (волна 7, трек C): чистые правила появления строк и очереди появления.
//
// Здесь нет DOM и React: их проверяют юнитом, а живой кадр — e2e `w7-liveliness.spec.ts`.
// Правило одно на весь пакет: 150–250 мс, только transform/opacity (сама анимация — в `app.css`).

/** Потолок «лесенки» появления: строки после восьмой ждут столько же, сколько восьмая. */
export const STAGGER_CAP = 8;
/** Шаг лесенки, мс. */
export const STAGGER_STEP_MS = 20;

/**
 * Задержка появления строки по её номеру (0 — первой). Кап 8: длинный список не растёт
 * в задержке до бесконечности (норма PROPOSAL-native-feel §P1a: stagger ≤ 8).
 */
export function staggerDelayMs(index: number): number {
  const bounded = Math.max(0, Math.min(STAGGER_CAP, Math.trunc(index)));
  return bounded * STAGGER_STEP_MS;
}

/**
 * Ключи строк, которых НЕ было в прежнем наборе. Первый набор (загрузка экрана) сравнивать
 * не с чем — это делает вызывающий, а не эта функция: здесь только разность множеств.
 */
export function freshKeys(known: ReadonlySet<string>, keys: readonly string[]): string[] {
  const fresh: string[] = [];
  for (const key of keys) {
    if (!known.has(key)) fresh.push(key);
  }
  return fresh;
}
