// Время и дни для списка/ленты: `Intl` на языке телефона, без своей вёрстки числа.
// Отдельный файл — чтобы список (короткое «12:41») и лента (разделитель дня) считали одним кодом.

import type { Lang } from "../boot";
import type { T } from "../words";

const LOCALES: Record<Lang, string> = { ru: "ru-RU", en: "en-GB", zh: "zh-CN" };

/** Часы:минуты — время справа в строке списка и под пузырём (`12:41`). */
export function clockTime(ms: number, lang: Lang): string {
  if (!Number.isFinite(ms) || ms <= 0) return "";
  try {
    return new Intl.DateTimeFormat(LOCALES[lang], {
      hour: "2-digit",
      minute: "2-digit",
    }).format(new Date(ms));
  } catch {
    return "";
  }
}

/** Ключ дня в ЛОКАЛЬНОЙ зоне: по нему лента решает, где ставить разделитель. */
export function dayKey(ms: number): string {
  if (!Number.isFinite(ms) || ms <= 0) return "";
  const date = new Date(ms);
  return `${date.getFullYear()}-${date.getMonth() + 1}-${date.getDate()}`;
}

/** Подпись разделителя: «Сегодня», «Вчера» или дата без года (год — только если он не текущий). */
export function dayLabel(ms: number, lang: Lang, t: T, now: number = Date.now()): string {
  if (!Number.isFinite(ms) || ms <= 0) return "";
  const date = new Date(ms);
  const today = new Date(now);
  const key = dayKey(ms);
  if (key === dayKey(now)) return t("PhoneWebDayToday");
  const yesterday = new Date(today.getFullYear(), today.getMonth(), today.getDate() - 1).getTime();
  if (key === dayKey(yesterday)) return t("PhoneWebDayYesterday");
  try {
    return new Intl.DateTimeFormat(LOCALES[lang], {
      day: "numeric",
      month: "long",
      ...(date.getFullYear() === today.getFullYear() ? {} : { year: "numeric" }),
    }).format(date);
  } catch {
    return "";
  }
}
