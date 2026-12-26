// «Убрать» один пункт очереди (D5): вопрос на месте пункта, безопасный ответ первым.
//
// Контракт §6 и паспорт §3.4: не модальное окно, «раскрывается на месте»; одновременно открыто
// не больше одного подтверждения; «Убрано» и «Уже нет в очереди» — ОДИН спокойный вид, не ошибка
// (пункта нет — человек хотел, чтобы его не было). Отказ `502` оставляет пункт и подтверждение.

import { useCallback, useEffect, useRef, useState } from "react";
/** Сколько живёт слово успеха: 5 с — как у строки исхода (`90` №19). */
const OUTCOME_FADE_MS = 5_000;
import { ApiFailure, editQueueItem, removeQueueItem, steerQueueItem } from "../api";
import type { QueueItem } from "../model/queue";
import { reloadForLogin } from "./visibility";
import type { T } from "../words";

export type RemoveState = {
  /** Пункт, у которого раскрыт вопрос (только один). */
  asking: string | null;
  /** Пункт, который сейчас убирается (обе кнопки погашены). */
  removing: string | null;
  /** Итог последнего удаления — словами; ошибка отличается видом, не словом «ошибка». */
  outcome:
    | { kind: "none" }
    | { kind: "removed"; words: string }
    | { kind: "gone"; words: string }
    | { kind: "failed"; words: string; itemId: string };
};

export type RemoveApi = RemoveState & {
  ask: (itemId: string) => void;
  keep: () => void;
  confirm: (itemId: string) => void;
  retry: () => void;
};

export function useQueueRemove(
  t: T,
  sessionId: string,
  onRemoved: (itemId: string) => void,
): RemoveApi {
  const [asking, setAsking] = useState<string | null>(null);
  const [removing, setRemoving] = useState<string | null>(null);
  const [outcome, setOutcome] = useState<RemoveState["outcome"]>({ kind: "none" });
  const inFlight = useRef(false);
  /** Таймер гашения успеха — один на крючок; снимается при размонтировании и новом итоге. */
  const fadeTimer = useRef<number | null>(null);
  const clearFade = useCallback(() => {
    if (fadeTimer.current !== null) {
      window.clearTimeout(fadeTimer.current);
      fadeTimer.current = null;
    }
  }, []);
  useEffect(() => clearFade, [clearFade]);
  /**
   * Показать итог удаления. УСПЕХ ГАСНЕТ через 5 с (D11 §2.4, `90` №19): факт остаётся в составе
   * очереди (пункт исчез), а слово не висит над панелью вечно (дефект живой приёмки 13.11.2026).
   * Ошибка НЕ гаснет: в ней живёт «Повторить», и человек сам решает, когда её закрыть.
   */
  const showOutcome = useCallback(
    (next: RemoveState["outcome"]) => {
      clearFade();
      setOutcome(next);
      if (next.kind === "removed" || next.kind === "gone") {
        fadeTimer.current = window.setTimeout(() => {
          fadeTimer.current = null;
          setOutcome({ kind: "none" });
        }, OUTCOME_FADE_MS);
      }
    },
    [clearFade],
  );
  /** Вопрос на месте пункта; второй вопрос закрывает первый (паспорт §3.4, п. 4). */
  const ask = useCallback(
    (itemId: string) => {
      clearFade();
      setAsking(itemId);
      setOutcome({ kind: "none" });
    },
    [clearFade],
  );

  const keep = useCallback(() => {
    setAsking(null);
  }, []);

  const remove = useCallback(
    (itemId: string) => {
      if (inFlight.current) return;
      inFlight.current = true;
      setRemoving(itemId);
      void removeQueueItem(sessionId, itemId)
        .then((answer) => {
          setAsking(null);
          const words = answer.message.trim();
          if (answer.state === "gone") {
            showOutcome({ kind: "gone", words: words !== "" ? words : t("PhoneQueueAlreadyGone") });
          } else {
            showOutcome({ kind: "removed", words: words !== "" ? words : t("PhoneQueueRemoved") });
          }
          onRemoved(itemId);
        })
        .catch((failure: unknown) => {
          if (failure instanceof ApiFailure && failure.unauthorized) {
            reloadForLogin();
            return;
          }
          const message = failure instanceof ApiFailure ? failure.message : "";
          showOutcome({
            kind: "failed",
            itemId,
            words:
              message.trim() !== ""
                ? message
                : t("PhoneQueueRemoveFailedFormat", t("PhoneTaskReasonNoConnection")),
          });
        })
        .finally(() => {
          inFlight.current = false;
          setRemoving(null);
        });
    },
    [onRemoved, sessionId, showOutcome, t],
  );

  const retry = useCallback(() => {
    if (outcome.kind === "failed") remove(outcome.itemId);
  }, [outcome, remove]);

  return { asking, removing, outcome, ask, keep, confirm: remove, retry };
}

/**
 * Итог действия очереди (вклинить/править): успех гаснет через 5 с, отказ не гаснет — в нём путь.
 * Общая форма для обоих действий: одного вида достаточно, разница — в словах калитки.
 */
export type QueueActionOutcome =
  { kind: "none" } | { kind: "done"; words: string } | { kind: "failed"; words: string };

export type QueueActionApi = {
  /** Идёт запрос: органы действия погашены. */
  busy: boolean;
  outcome: QueueActionOutcome;
  /** Снять слово итога (новое действие говорит своё). */
  clear: () => void;
};

/** Успех действия гаснет сам (`90` №19); отказ живёт, пока человек не сделает что-то ещё. */
function useActionOutcome() {
  const [outcome, setOutcome] = useState<QueueActionOutcome>({ kind: "none" });
  const timer = useRef<number | null>(null);
  const clearTimer = useCallback(() => {
    if (timer.current !== null) {
      window.clearTimeout(timer.current);
      timer.current = null;
    }
  }, []);
  useEffect(() => clearTimer, [clearTimer]);
  const show = useCallback(
    (next: QueueActionOutcome) => {
      clearTimer();
      setOutcome(next);
      if (next.kind === "done") {
        timer.current = window.setTimeout(() => {
          timer.current = null;
          setOutcome({ kind: "none" });
        }, OUTCOME_FADE_MS);
      }
    },
    [clearTimer],
  );
  const clear = useCallback(() => {
    clearTimer();
    setOutcome({ kind: "none" });
  }, [clearTimer]);
  return { outcome, show, clear };
}

/**
 * «ОТПРАВИТЬ» (`steer`): пункт уходит в текущий ход и СРАЗУ исчезает из очереди (2→1), а очередь
 * перечитывается. Вклиниться можно только в идущий ход — в спящем орган погашен (`aria-disabled`),
 * и причину называет метка места в том же пункте («Ждёт хода»).
 *
 * Наружу отдаётся ВЕСЬ пункт (`QueueItem`), а не только id (t11): после успеха экран ставит
 * вклинившееся сообщение в ленту СРАЗУ — а для этого нужны текст и фото, а не один id.
 */
export type SteerApi = QueueActionApi & {
  steerId: string | null;
  steer: (item: QueueItem) => void;
  retry: () => void;
};

export function useQueueSteer(
  t: T,
  sessionId: string,
  onSteered: (item: QueueItem) => void,
): SteerApi {
  const { outcome, show, clear } = useActionOutcome();
  const [steerId, setSteerId] = useState<string | null>(null);
  const inFlight = useRef(false);
  const lastItem = useRef<QueueItem | null>(null);

  const steer = useCallback(
    (item: QueueItem) => {
      if (inFlight.current) return;
      inFlight.current = true;
      lastItem.current = item;
      setSteerId(item.id);
      void steerQueueItem(sessionId, item.id)
        .then(() => {
          // DEF-274: статуса «Задача принята.» больше нет нигде в UI — успех виден по счёту очереди (N→N−1).
          show({
            kind: "done",
            words: "",
          });
          // Только успех: при отказе (409/сеть) в ленту ничего не попадает (t11).
          onSteered(item);
        })
        .catch((failure: unknown) => {
          if (failure instanceof ApiFailure && failure.unauthorized) {
            reloadForLogin();
            return;
          }
          const message = failure instanceof ApiFailure ? failure.message : "";
          show({
            kind: "failed",
            words:
              message.trim() !== ""
                ? message
                : t("PhoneTaskNotTakenFormat", t("PhoneTaskReasonNoConnection")),
          });
        })
        .finally(() => {
          inFlight.current = false;
          setSteerId(null);
        });
    },
    [onSteered, sessionId, show, t],
  );

  const retry = useCallback(() => {
    const item = lastItem.current;
    if (item !== null) steer(item);
  }, [steer]);

  return { busy: steerId !== null, steerId, outcome, clear, steer, retry };
}

/**
 * «ПРАВИТЬ» (`edit`) — два исхода и два места для слов (t2, t4):
 *
 *  * ТЕКСТОВЫЙ пункт правится на месте (движок `edit` берёт только текст, дата не меняется);
 *  * ФОТО-пункт калитка ПЕРЕСОЗДАЁТ (вариант B, t3): читает те же кадры, ставит НОВЫЙ пункт (своё
 *    время и место) и убирает старый. «Отказ» больше не про фото — он про то, что поставить новый
 *    не удалось: тогда старый остаётся, лист открыт, текст цел.
 *
 * Успех и частичный исход («оба в очереди») говорят СТРОКОЙ ИСХОДА под очередью (`outcome`);
 * отказ — в СЛОТ ЛИСТА (`onRefused`), потому что лист не закрывается и исход под ним не виден.
 */
export type EditApi = QueueActionApi & {
  savingId: string | null;
  save: (itemId: string, text: string) => void;
  retry: () => void;
};

export function useQueueEdit(
  t: T,
  sessionId: string,
  onSaved: (itemId: string, text: string) => void,
  /** Отказ словами — в слот листа правки (t2: `PhoneQueueEditPhotoFailedFormat`/`Unreadable`). */
  onRefused: (words: string) => void,
): EditApi {
  const { outcome, show, clear } = useActionOutcome();
  const [savingId, setSavingId] = useState<string | null>(null);
  const inFlight = useRef(false);
  const last = useRef<{ itemId: string; text: string } | null>(null);

  const save = useCallback(
    (itemId: string, text: string) => {
      if (inFlight.current) return;
      inFlight.current = true;
      last.current = { itemId, text };
      setSavingId(itemId);
      void editQueueItem(sessionId, itemId, text)
        .then((answer) => {
          const words = answer.message.trim();
          show({ kind: "done", words: words !== "" ? words : t("PhoneQueueSaved") });
          onSaved(itemId, text);
        })
        .catch((failure: unknown) => {
          if (failure instanceof ApiFailure && failure.unauthorized) {
            reloadForLogin();
            return;
          }
          const message = failure instanceof ApiFailure ? failure.message : "";
          // ОТКАЗ НЕ ВИСИТ ПОД ОЧЕРЕДЬЮ: он ждёт в листе, который остаётся открытым (t2).
          onRefused(
            message.trim() !== ""
              ? message
              : t("PhoneQueueEditFailedFormat", t("PhoneTaskReasonNoConnection")),
          );
        })
        .finally(() => {
          inFlight.current = false;
          setSavingId(null);
        });
    },
    [onRefused, onSaved, sessionId, show, t],
  );

  const retry = useCallback(() => {
    const job = last.current;
    if (job !== null) save(job.itemId, job.text);
  }, [save]);

  return { busy: savingId !== null, savingId, outcome, clear, save, retry };
}
