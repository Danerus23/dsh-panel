// Очередь сессии: живые кадры `queue` из ТОГО ЖЕ SSE и первое чтение двери D4.
//
// S4a (R1 §2.1, §8): очередь приезжает кадром `queue` в уже открытом `/api/phone/live` — состав
// обновляется БЕЗ нажатия и без опроса. D4 (`GET /api/phone/queue`) остаётся первым чтением и
// путём повторения после отказа.
//
// 429 (`PhoneQueueBusy`) человеку НЕ показывается (D1 §4): это «слишком часто», а не беда.
// Состав остаётся последним известным, повтор — тихий и с отступом. Отказ (502 и пр.) —
// наоборот, словами и с «Повторить»: там человеку есть что повторить.

import { useCallback, useEffect, useRef, useState } from "react";
import { ApiFailure, loadQueue } from "../api";
import {
  parseQueue,
  parseQueueFrame,
  restoreQueueView,
  withText,
  withoutItem,
  type QueueView,
} from "../model/queue";
import { QUEUE_BUSY_RETRY_MAX_MS, QUEUE_BUSY_RETRY_MS } from "../config";
import { reloadForLogin } from "./visibility";
import type { QueueFrame } from "./useLive";
import { getConnectionSnapshot, subscribeConnection } from "../connection/connectionState";
import { loadQueue as loadQueueSnapshot, saveQueue } from "../model/offlineCache";
export type QueueApi = {
  view: QueueView;
  /** Перечитать дверью D4 (после `200` D1/D2/D3/D5 и по кнопке «Повторить»). */
  refresh: () => void;
  /** Пункт убран: убрать его сразу, не дожидаясь ответа D4. */
  drop: (itemId: string) => void;
  /** Текст пункта после правки: меняем ТОЛЬКО текст, дата/время не меняются. */
  replaceText: (itemId: string, text: string) => void;
};

/** Снапшот очереди читается ДО сети (DEF-309, часть 2): офлайн показывается последний известный состав. */
function cachedQueue(sessionId: string | null): QueueView {
  if (sessionId === null) return { status: "loading" };
  const cached = loadQueueSnapshot(sessionId);
  if (cached === null) return { status: "loading" };
  return restoreQueueView(cached.data) ?? { status: "loading" };
}

export function useQueue(sessionId: string | null, frame: QueueFrame | null): QueueApi {
  const [view, setView] = useState<QueueView>(() => cachedQueue(sessionId));
  const busy = useRef(false);
  /** Чтение уже начато для текущей сессии — сторож от дубля на гонке PROBING→ONLINE. */
  const started = useRef(false);
  const retry = useRef<ReturnType<typeof setTimeout> | null>(null);
  const attempts = useRef(0);

  const read = useCallback(async () => {
    if (sessionId === null || busy.current) return;
    // DEF-309: пока панель не подтверждена ONLINE, дверь D4 не стучится — офлайн НЕ показываем
    // «Очередь не прочиталась» (её заменит снапшот части 2), а ждём ONLINE и читаем сами.
    if (getConnectionSnapshot().status !== "ONLINE") return;
    started.current = true;
    try {
      const body = await loadQueue(sessionId);
      attempts.current = 0;
      const parsed = parseQueue(body);
      setView(parsed);
      saveQueue(sessionId, parsed);
    } catch (failure) {
      if (failure instanceof ApiFailure && failure.unauthorized) {
        reloadForLogin();
        return;
      }
      if (failure instanceof ApiFailure && failure.status === 429) {
        // «Слишком часто» — человеку ни слова: вид не меняем, повтор тихий и с отступом.
        const delay = Math.min(
          QUEUE_BUSY_RETRY_MS * 2 ** attempts.current,
          QUEUE_BUSY_RETRY_MAX_MS,
        );
        attempts.current += 1;
        if (retry.current === null) {
          retry.current = setTimeout(() => {
            retry.current = null;
            void read();
          }, delay);
        }
        return;
      }
      // Отказ двери при потерянной панели — не «не прочиталась», а тишина до возврата ONLINE.
      if (getConnectionSnapshot().status !== "ONLINE") return;
      const message = failure instanceof ApiFailure ? failure.message : "";
      setView({ status: "unreadable", message });
    } finally {
      busy.current = false;
    }
  }, [sessionId]);

  // Открыли сессию — одно чтение двери; смена сессии сбрасывает и вид, и тихий повтор.
  useEffect(() => {
    setView(cachedQueue(sessionId));
    attempts.current = 0;
    if (retry.current !== null) {
      clearTimeout(retry.current);
      retry.current = null;
    }
    started.current = false;
    if (getConnectionSnapshot().status === "ONLINE") void read();
    return () => {
      if (retry.current !== null) {
        clearTimeout(retry.current);
        retry.current = null;
      }
    };
  }, [read]);

  // Живой кадр `queue`: чужая/непонятная форма не стирает показанный состав.
  useEffect(() => {
    if (frame === null) return;
    const next = parseQueueFrame(frame.payload);
    if (next === null) return;
    attempts.current = 0;
    setView(next);
    if (sessionId !== null) saveQueue(sessionId, next);
  }, [frame]);
  // Пока панели нет (PANEL_LOST/OFFLINE/PROBING), состав остаётся последним известным;
  // вернулся ONLINE — читаем дверь D4 сами (без кнопки «Повторить»).
  useEffect(() => {
    const current = getConnectionSnapshot().status;
    let wasOnline = current === "ONLINE";
    // Проба могла завершиться между выводом и этой подпиской (PROBING→ONLINE) — тогда читаем сразу.
    if (current === "ONLINE" && !started.current) void read();
    return subscribeConnection(() => {
      const online = getConnectionSnapshot().status === "ONLINE";
      if (online && !wasOnline) void read();
      wasOnline = online;
    });
  }, [read]);

  const refresh = useCallback(() => {
    void read();
  }, [read]);

  const replaceText = useCallback((itemId: string, text: string) => {
    setView((current) => withText(current, itemId, text));
  }, []);
  const drop = useCallback((itemId: string) => {
    setView((current) => withoutItem(current, itemId));
  }, []);

  return { view, refresh, drop, replaceText };
}
