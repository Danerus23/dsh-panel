// ТЕКСТ ЗНАЧКА И ПОПОВЕРА ПО СОСТОЯНИЮ (DEF-309, PROPOSAL §6).
//
// Слова — из утверждённого макета `_design-lab/connection-composer/icon-states.html` (владелец
// 15.12.2026); DEF-317 (вердикт владельца 15.12 ~16:13): тело PROBING — простое безличное про
// проверку связи (без техжаргона), в PANEL_LOST первое лицо «Работаю из кэша» заменено на
// «Данные из кэша». Здесь нет React: одна чистая функция, поэтому «текст зависит от состояния»
// проверяется юнитом, а значок только рисует то, что она вернула.

import type { Lang } from "../boot";
import { formatClock, formatTime, type T, type WordKey } from "../words";
import type { ConnectionSnapshot, ConnectionStatus } from "./machine";

export type ConnectionTone = "on" | "lost" | "off" | "probe";

export type ConnectionCopy = {
  tone: ConnectionTone;
  title: WordKey;
  body: WordKey;
  /** Доступное имя кнопки-значка: то же, что заголовок состояния. */
  aria: WordKey;
  metaLabel: WordKey | null;
  meta: string;
};

const TITLE: Record<ConnectionStatus, WordKey> = {
  ONLINE: "PhoneWebConnOnlineTitle",
  PANEL_LOST: "PhoneWebConnLostTitle",
  OFFLINE: "PhoneWebConnOfflineTitle",
  PROBING: "PhoneWebConnProbingTitle",
};

const BODY: Record<ConnectionStatus, WordKey> = {
  ONLINE: "PhoneWebConnOnlineBody",
  PANEL_LOST: "PhoneWebConnLostBody",
  OFFLINE: "PhoneWebConnOfflineBody",
  PROBING: "PhoneWebConnProbingBody",
};

const TONE: Record<ConnectionStatus, ConnectionTone> = {
  ONLINE: "on",
  PANEL_LOST: "lost",
  OFFLINE: "off",
  PROBING: "probe",
};

/** «Только что» — последний отклик моложе минуты (иначе часы:минуты). */
const JUST_NOW_MS = 60_000;

function sameLocalDay(left: number, right: number): boolean {
  const a = new Date(left);
  const b = new Date(right);
  return (
    a.getFullYear() === b.getFullYear() &&
    a.getMonth() === b.getMonth() &&
    a.getDate() === b.getDate()
  );
}

/**
 * Что показать человеку при данном состоянии. `now` — довод, а не `Date.now()` внутри:
 * проверка детерминирована, а «только что» не зависит от момента вызова.
 */
export function connectionCopy(
  snapshot: ConnectionSnapshot,
  t: T,
  lang: Lang,
  now: number = Date.now(),
): ConnectionCopy {
  const status = snapshot.status;
  const last = snapshot.lastConnectedAt;

  if (status === "ONLINE") {
    const fresh = last !== null && now - last < JUST_NOW_MS;
    return {
      tone: TONE[status],
      title: TITLE[status],
      body: BODY[status],
      aria: TITLE[status],
      metaLabel: last === null ? null : "PhoneWebConnLastReply",
      meta: last === null ? "" : fresh ? t("PhoneWebConnJustNow") : formatClock(last, lang),
    };
  }

  if (status === "PROBING") {
    return {
      tone: TONE[status],
      title: TITLE[status],
      body: BODY[status],
      aria: TITLE[status],
      metaLabel: null,
      meta: "",
    };
  }

  // PANEL_LOST / OFFLINE: «когда было соединение последний раз». Нет ни одного успеха — строки нет.
  return {
    tone: TONE[status],
    title: TITLE[status],
    body: BODY[status],
    aria: TITLE[status],
    metaLabel: last === null ? null : "PhoneWebConnLastConnected",
    meta:
      last === null
        ? ""
        : sameLocalDay(last, now)
          ? `${t("PhoneWebDayToday")} ${formatClock(last, lang)}`
          : formatTime(last, lang),
  };
}
