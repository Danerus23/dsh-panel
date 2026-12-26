// ОФЛАЙН-ОЧЕРЕДЬ: одноразовое ненавязчивое предложение при возврате связи (DEF-309, часть 2;
// вердикт владельца 15.12 №1). НЕ отправляет сама — только после «Отправить». Показывается,
// когда в локальной очереди сессии есть пункты: офлайн — счёт и разбор, ONLINE — ещё и отправка
// (только когда живой поток уже дал свежий снимок — «сверка на фоне свежего состояния»).

import { useMemo, useState } from "react";
import { ApiFailure, sendPrompt } from "../api";
import type { T } from "../words";
import { useOfflineQueue } from "../hooks/useOfflineQueue";
import { reloadForLogin } from "../hooks/visibility";
import { clearOfflineQueueForSession, removeOfflineItems } from "../model/offlineQueue";

export function OfflineQueueNotice({
  t,
  sessionId,
  online,
  ready,
  onSent,
}: {
  t: T;
  sessionId: string;
  /** Панель подтверждена ONLINE (единое состояние соединения). */
  online: boolean;
  /** Живой поток уже дал свежий снимок — можно сверять и предлагать отправку. */
  ready: boolean;
  onSent?: () => void;
}) {
  const all = useOfflineQueue();
  const items = useMemo(
    () => all.filter((item) => item.target.sessionId === sessionId),
    [all, sessionId],
  );
  const [expanded, setExpanded] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  if (items.length === 0) return null;

  const canSend = online && ready && !busy;

  const sendAll = async (): Promise<void> => {
    if (!canSend) return;
    setBusy(true);
    setError("");
    let sent = 0;
    for (const item of [...items]) {
      try {
        await sendPrompt(item.target.sessionId, item.requestId, item.text, item.mode);
        removeOfflineItems([item.requestId]);
        sent += 1;
      } catch (failure) {
        if (failure instanceof ApiFailure && failure.unauthorized) {
          reloadForLogin();
          break;
        }
        const message = failure instanceof ApiFailure ? failure.message : "";
        setError(
          message.trim() !== ""
            ? message
            : t("PhoneTaskNotTakenFormat", t("PhoneTaskReasonNoConnection")),
        );
        break;
      }
    }
    setBusy(false);
    if (sent > 0) onSent?.();
  };

  const dismiss = (): void => {
    clearOfflineQueueForSession(sessionId);
    setExpanded(false);
    setError("");
  };

  return (
    <section className="dp-offline-queue" data-offline-queue={items.length} aria-busy={busy}>
      <p className="dp-offline-queue-line">{t("PhoneWebOfflineQueueCountFormat", items.length)}</p>
      {expanded ? (
        <ul className="dp-offline-queue-list">
          {items.map((item) => (
            <li key={item.requestId} className="dp-offline-queue-item">
              {item.text}
            </li>
          ))}
        </ul>
      ) : null}
      <div className="dp-offline-queue-actions">
        {online && ready ? (
          <button
            type="button"
            className="dp-quiet dp-offline-queue-send"
            disabled={busy}
            onClick={() => void sendAll()}
          >
            {t("PhoneWebOfflineQueueSend")}
          </button>
        ) : null}
        <button
          type="button"
          className="dp-quiet dp-offline-queue-view"
          aria-expanded={expanded}
          onClick={() => setExpanded((was) => !was)}
        >
          {t("PhoneWebOfflineQueueView")}
        </button>
        <button
          type="button"
          className="dp-quiet dp-offline-queue-dismiss"
          disabled={busy}
          onClick={dismiss}
        >
          {t("PhoneWebOfflineQueueDismiss")}
        </button>
      </div>
      {error !== "" ? (
        <p className="dp-offline-queue-error" role="alert">
          {error}
        </p>
      ) : null}
    </section>
  );
}
