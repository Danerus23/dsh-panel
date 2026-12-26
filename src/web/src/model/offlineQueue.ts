// ЛОКАЛЬНАЯ ОФЛАЙН-ОЧЕРЕДЬ (DEF-309, часть 2; вердикт владельца 15.12 №1).
//
// Это НЕ outbox с авто-отправкой: человек набрал задачу без панели — она лежит на телефоне до
// сверки и уходит в панель ТОЛЬКО после его подтверждения («отправить»). При возврате связи
// экран показывает предложение по свежему live-состоянию, а не отправляет вслепую.
//
// Хранилище — localStorage, ключ `dsh.phone.offlineQueue`. Только текст задачи, адрес сессии,
// `requestId` (идемпотентность повтора) и время постановки. Ни фото, ни cookie, ни путей.

import { isRequestId } from "./task";

export const OFFLINE_QUEUE_KEY = "dsh.phone.offlineQueue";
/** Предел локальной очереди: дальше не копим — человек видит, что очередь переполнена. */
export const OFFLINE_QUEUE_LIMIT = 50;

export type OfflineQueueTarget = { kind: "session"; sessionId: string };

export type OfflineQueueItem = {
  requestId: string;
  text: string;
  target: OfflineQueueTarget;
  /** Композер всегда ставит в очередь (steer — отдельное действие пункта очереди). */
  mode: "queue";
  queuedAt: number;
};

type Stored = { v: 1; items: OfflineQueueItem[] };

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function validItem(raw: unknown): OfflineQueueItem | null {
  if (!isRecord(raw)) return null;
  const requestId = raw["requestId"];
  const text = raw["text"];
  const target = raw["target"];
  const queuedAt = raw["queuedAt"];
  if (typeof requestId !== "string" || !isRequestId(requestId)) return null;
  if (typeof text !== "string" || text.trim() === "") return null;
  if (!isRecord(target) || target["kind"] !== "session") return null;
  const sessionId = target["sessionId"];
  if (typeof sessionId !== "string" || sessionId === "") return null;
  if (typeof queuedAt !== "number" || !Number.isFinite(queuedAt) || queuedAt <= 0) return null;
  return {
    requestId,
    text,
    target: { kind: "session", sessionId },
    mode: "queue",
    queuedAt,
  };
}

function readStore(): OfflineQueueItem[] {
  if (typeof window === "undefined") return [];
  try {
    const raw = window.localStorage.getItem(OFFLINE_QUEUE_KEY);
    if (raw === null) return [];
    const value: unknown = JSON.parse(raw);
    if (!isRecord(value) || value["v"] !== 1 || !Array.isArray(value["items"])) return [];
    const items: OfflineQueueItem[] = [];
    for (const entry of value["items"]) {
      const item = validItem(entry);
      if (item !== null) items.push(item);
    }
    return items.slice(0, OFFLINE_QUEUE_LIMIT);
  } catch {
    return [];
  }
}

let cache: OfflineQueueItem[] | null = null;
const listeners = new Set<() => void>();

function emit(): void {
  for (const listener of [...listeners]) listener();
}

function writeStore(items: OfflineQueueItem[]): boolean {
  if (typeof window === "undefined") return false;
  try {
    const stored: Stored = { v: 1, items };
    window.localStorage.setItem(OFFLINE_QUEUE_KEY, JSON.stringify(stored));
    return true;
  } catch {
    // Квота/приватный режим: НЕ притворяемся, что задача сохранена (useTask скажет отказом).
    return false;
  }
}

/** Снимок очереди (стабильная ссылка до следующего изменения) — для useSyncExternalStore. */
export function getOfflineQueueSnapshot(): readonly OfflineQueueItem[] {
  if (cache === null) cache = readStore();
  return cache;
}

export function subscribeOfflineQueue(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

/** Поставить задачу в локальную очередь. `false` — хранилище не приняло (говорим отказом). */
export function enqueueOfflineTask(input: {
  requestId: string;
  text: string;
  sessionId: string;
  queuedAt?: number;
}): boolean {
  const item: OfflineQueueItem = {
    requestId: input.requestId,
    text: input.text.trim(),
    target: { kind: "session", sessionId: input.sessionId },
    mode: "queue",
    queuedAt: input.queuedAt ?? Date.now(),
  };
  if (item.text === "" || !isRequestId(item.requestId) || item.target.sessionId === "")
    return false;
  const current = [...getOfflineQueueSnapshot()];
  if (current.some((each) => each.requestId === item.requestId)) return true;
  if (current.length >= OFFLINE_QUEUE_LIMIT) return false;
  const next = [...current, item];
  if (!writeStore(next)) return false;
  cache = next;
  emit();
  return true;
}

/** Убрать отправленные/отклонённые пункты по `requestId`. */
export function removeOfflineItems(requestIds: readonly string[]): boolean {
  const gone = new Set(requestIds);
  const next = getOfflineQueueSnapshot().filter((item) => !gone.has(item.requestId));
  if (next.length === getOfflineQueueSnapshot().length) return true;
  if (!writeStore(next)) return false;
  cache = next;
  emit();
  return true;
}

/** «Отклонить» — очистить только очередь этой сессии (чужие сессии не трогаем). */
export function clearOfflineQueueForSession(sessionId: string): boolean {
  const next = getOfflineQueueSnapshot().filter((item) => item.target.sessionId !== sessionId);
  if (next.length === getOfflineQueueSnapshot().length) return true;
  if (!writeStore(next)) return false;
  cache = next;
  emit();
  return true;
}

/** Полная очистка (проверки/служебное); в продукте — только через «Отклонить». */
export function clearOfflineQueue(): void {
  cache = [];
  if (typeof window !== "undefined") {
    try {
      window.localStorage.removeItem(OFFLINE_QUEUE_KEY);
    } catch {
      // нечего чистить
    }
  }
  emit();
}
