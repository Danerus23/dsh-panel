// Отправка задачи: одна дверь на экран, одно нажатие — одна попытка.
//
// Контракт §7.1–§7.2: защёлка «одна отправка в полёте» у калитки (вторая → `403 PhoneTaskBusy`),
// а экран обязан не посылать второй POST сам: кнопка гаснет на всё время запроса, повтор безопасен
// тем же `requestId`. Отказ НЕ стирает текст (GOV.UK «never clear entered fields», `40-forms.md` §7).

import { useCallback, useRef, useState } from "react";
import { ApiFailure, sendNewTask, sendPrompt, type PromptMode, type TaskAnswer } from "../api";
import {
  acceptedOutcome,
  attemptProblem,
  checkTaskText,
  failedOutcome,
  problemWordKey,
  type TaskOutcome,
} from "../model/task";
import type { DraftApi } from "./useDraft";
import type { PreparedPhoto } from "./usePhoto";
import { reloadForLogin } from "./visibility";
import { getConnectionSnapshot } from "../connection/connectionState";
import { enqueueOfflineTask } from "../model/offlineQueue";
import type { T } from "../words";
export type TaskTarget =
  | { kind: "session"; sessionId: string }
  /** S6: у нового разговора ОБЯЗАТЕЛЬНО есть пространство (`t3` ADR-5): без него дверь откажет. */
  | { kind: "new"; workspaceId: string };

export type TaskApi = {
  sending: boolean;
  /** Текст отправляемой оптимистичной строки (волна 8, 4.4); `null` — ничего не в полёте. */
  optimistic: string | null;
  outcome: TaskOutcome;
  /**
   * Отправить набранное. `mode` — каким из двух действий: `queue` — очередная задача,
   * `steer` — «вклиниться в ход» (только пока ход идёт; решает экран). Второе нажатие в
   * полёте ничего не делает.
   */
  send: (mode?: PromptMode) => void;
  /** Снять прошлую строку исхода: новое действие (стоп) говорит своё, а не старое. */
  reset: () => void;
  /** «Повторить» после отказа: тот же текст, тот же `requestId` — второй задачи не будет. */
  retry: (mode?: PromptMode) => void;
};

export function useTask(
  t: T,
  draft: DraftApi,
  /**
   * Фото текущей попытки — СЕРИЯ до 5: уезжают ТОЙ ЖЕ дверью, полем `images[]` (вид S3b-UI).
   * Пустой список — дверь получает только текст; одно фото — массив из одного.
   */
  photos: readonly PreparedPhoto[],
  target: TaskTarget,
  onAccepted: (answer: TaskAnswer) => void,
): TaskApi {
  const [sending, setSending] = useState(false);
  const [outcome, setOutcome] = useState<TaskOutcome>({ kind: "none" });
  const [optimistic, setOptimistic] = useState<string | null>(null);
  const inFlight = useRef(false);

  const accept = useCallback(
    (answer: TaskAnswer) => {
      setOptimistic(null);
      draft.clearOnAccepted(answer.requestId);
      onAccepted(answer);
    },
    [draft, onAccepted],
  );

  const send = useCallback(
    (mode: PromptMode = "queue") => {
      if (inFlight.current) return;
      const attempt = draft.takeAttempt();
      const check = checkTaskText(attempt.text, false, photos.length > 0);
      const problem = attemptProblem(check, attempt.requestId);
      if (problem !== null) {
        // Пусто/сверх предела — причина уже стоит у кнопки, молчим. А «нечем» (нет `crypto.randomUUID`
        // и `getRandomValues`: телефон по http — небезопасный контекст) — это НЕ тишина: живая проверка
        // 31.10.2026 показала, что молчащее нажатие человек читает как «кнопка не работает». Говорим
        // словами существующего ключа (`PhoneTaskBadRequest`), нового ключа не заводим.
        if (problem === "no-id") {
          setOutcome(
            failedOutcome(t(problemWordKey(problem)), attempt.text, true, attempt.requestId),
          );
        } else {
          setOutcome({ kind: "none" });
        }
        return;
      }
      // DEF-309 (часть 2): панель не подтверждена ONLINE — задача НЕ уходит в сеть, а встаёт в
      // ЛОКАЛЬНУЮ очередь (вердикт владельца 15.12 №1). Фото в локальную очередь не кладём (байты
      // не в localStorage): без фото — очередь, с фото — честный отказ, повторить при связи.
      if (getConnectionSnapshot().status !== "ONLINE") {
        if (
          target.kind === "session" &&
          photos.length === 0 &&
          enqueueOfflineTask({
            requestId: attempt.requestId,
            text: check.text,
            sessionId: target.sessionId,
          })
        ) {
          draft.clearOnAccepted(attempt.requestId);
          setOutcome({ kind: "none" });
          return;
        }
        setOutcome(
          failedOutcome(
            t("PhoneTaskNotTakenFormat", t("PhoneTaskReasonNoConnection")),
            check.text,
            true,
            attempt.requestId,
          ),
        );
        return;
      }
      inFlight.current = true;
      setSending(true);
      setOutcome({ kind: "sending" });
      // ОПТИМИСТИЧНО (волна 8, 4.4): поле очищается СРАЗУ, сообщение видно в ленте; отказ вернёт
      // текст в пустое поле (rollback), принятие — снимёт сохранённый черновик по `200`.
      draft.holdAttempt();
      setOptimistic(check.text);

      // ФОТО ИДУТ ТОЙ ЖЕ ДВЕРЬЮ (слово владельца 31.10.2026): поле `images[]` + `mode`. У «Новой
      // задачи» (D2) фото не бывает — там только текст.
      const request =
        target.kind === "session"
          ? sendPrompt(
              target.sessionId,
              attempt.requestId,
              check.text,
              mode,
              photos.length === 0 ? null : photos.map((item) => item.data),
            )
          : sendNewTask(
              attempt.requestId,
              check.text,
              target.workspaceId,
              photos.length === 0 ? null : photos.map((item) => item.data),
            );

      void request
        .then((answer) => {
          setOutcome(acceptedOutcome(answer.message, target.kind === "new"));
          accept(answer);
        })
        .catch((failure: unknown) => {
          // Откат оптимистичной отправки: сообщение-строка снимается, текст возвращается в поле
          // (только если человек не начал печатать новое — тогда его текст важнее).
          setOptimistic(null);
          draft.restoreAttempt(check.text);
          if (failure instanceof ApiFailure && failure.unauthorized) {
            reloadForLogin();
            return;
          }
          const message = failure instanceof ApiFailure ? failure.message : "";
          // Причина — словами, без кода: свои слова двери, иначе «связи нет» (это правда обрыва).
          const words =
            message.trim() !== ""
              ? message
              : t("PhoneTaskNotTakenFormat", t("PhoneTaskReasonNoConnection"));
          // 400/413 — отказ про САМУ посылку (битое, сверх потолка): повтор теми же байтами — тупик,
          // кнопка остаётся «Отправить задачу» (t2 §6.3). Всё остальное повторяется тем же `requestId`.
          const status = failure instanceof ApiFailure ? failure.status : 0;
          setOutcome(
            failedOutcome(words, check.text, status !== 400 && status !== 413, attempt.requestId),
          );
        })
        .finally(() => {
          inFlight.current = false;
          setSending(false);
        });
    },
    [accept, draft, photos, t, target],
  );

  const reset = useCallback(() => setOutcome({ kind: "none" }), []);

  return { sending, optimistic, outcome, send, retry: send, reset };
}
