// БЕЙДЖ КОПИИ (волна 7, трек C): свежесть ДАННЫХ, а не время связи.
//
// `at` — момент, когда снимок лёг в офлайн-кэш (`Cached.at` в `model/offlineCache.ts`).
// Слова — существующий ключ `PhoneWebOfflineAtFormat` («Данные на HH:MM»), новый ключ не
// заводится: паритет трёх словарей и C# не трогаем. Один узел на экран (`ListScreen`,
// `SessionScreen`); время форматирует телефон, как и в прежней полосе офлайна.

import type { T } from "../words";

/** «HH:MM» по языку страницы — тот же формат, что у прежней полосы офлайна. */
export function copyClock(at: number): string {
  return new Date(at).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
}

export function CopyBadge({ t, at }: { t: T; at: number }) {
  return (
    <p className="dp-copy-badge" role="status" data-copy-at={at}>
      {t("PhoneWebOfflineAtFormat", copyClock(at))}
    </p>
  );
}
