// Офлайн-копия списка и открытых лент. Хранилище — localStorage (документировано в HANDOFF):
// объём мал (список ≤50 строк, лента ≤100 записей на сессию, ≤20 сессий), фото не кладём —
// только текст/markdown и id вложений без байтов. Ключи с префиксом удаляются одним вызовом.
import type { SessionsPayload } from "../api";
import type { FeedRecord } from "./records";
import type { QueueView } from "./queue";
import { clearOfflineQueue } from "./offlineQueue";
import { clearDrafts } from "./draft";

const PREFIX = "dsh.phone.cache.";
const LIST_KEY = `${PREFIX}list`;
const SESSION_PREFIX = `${PREFIX}session.`;
// DEF-309 (часть 2): последний известный СОСТАВ очереди сессии — офлайн показывается он, а не «не прочиталась».
const QUEUE_PREFIX = `${PREFIX}queue.`;
export const LIST_CACHE_LIMIT = 50;
export const SESSION_CACHE_LIMIT = 20;
export const RECORD_CACHE_LIMIT = 100;

// ── DEF-277 (слово владельца 13.12): лимит кэша и авто-очистка как в Telegram ─────────────
// 512 МБ / 1 ГБ / 2 ГБ, по умолчанию 1 ГБ. При превышении старые сессии (LRU по времени снимка)
// удаляются, пока кэш не станет ≤ лимита; список и сама настройка не удаляются.
const MB = 1024 * 1024;
export const CACHE_LIMIT_CHOICES = [512 * MB, 1024 * MB, 2048 * MB] as const;
export type CacheLimit = (typeof CACHE_LIMIT_CHOICES)[number];
export const CACHE_LIMIT_DEFAULT: CacheLimit = 1024 * MB;
export const CACHE_LIMIT_KEY = `${PREFIX}limit`;
const PRUNE_NOTICE_KEY = `${PREFIX}limit-notice`;

/** Настройка лимита читается/пишется отдельно от контента: её не удаляет ни LRU, ни ручная очистка. */
function isCacheLimit(value: number): value is CacheLimit {
  return (CACHE_LIMIT_CHOICES as readonly number[]).includes(value);
}

function settingKeys(): string[] {
  return [CACHE_LIMIT_KEY, PRUNE_NOTICE_KEY];
}

export type Cached<T> = { at: number; data: T };

function read<T>(key: string): Cached<T> | null {
  try {
    const raw = window.localStorage.getItem(key);
    if (raw === null) return null;
    const value: unknown = JSON.parse(raw);
    if (typeof value !== "object" || value === null) return null;
    const at = (value as { at?: unknown }).at;
    const data = (value as { data?: unknown }).data;
    return typeof at === "number" && data !== undefined ? { at, data: data as T } : null;
  } catch {
    return null;
  }
}

function write<T>(key: string, data: T): number | null {
  const at = Date.now();
  try {
    window.localStorage.setItem(key, JSON.stringify({ at, data }));
    return at;
  } catch {
    return null;
  }
}
/** Действующий лимит кэша: только разрешённые A2 значения, иначе — умолчание 1 ГБ. */
export function readCacheLimit(): CacheLimit {
  try {
    const raw = window.localStorage.getItem(CACHE_LIMIT_KEY);
    const value = raw === null ? Number.NaN : Number(raw);
    return isCacheLimit(value) ? value : CACHE_LIMIT_DEFAULT;
  } catch {
    return CACHE_LIMIT_DEFAULT;
  }
}

/** Сохранить лимит. `false` — значение не из A2 или хранилище недоступно (отказ — словами в UI). */
export function writeCacheLimit(limit: number): boolean {
  if (!isCacheLimit(limit)) return false;
  try {
    window.localStorage.setItem(CACHE_LIMIT_KEY, String(limit));
    return true;
  } catch {
    return false;
  }
}

export type CacheUsage = { sessions: number; messages: number; bytes: number };

export type PruneResult = {
  /** Сколько сессий удалила авто-очистка. */
  sessions: number;
  /** Сколько сообщений ушло вместе с ними. */
  messages: number;
  /** Было/стало/предел — число для состояния «Кэш приведён к лимиту». */
  beforeBytes: number;
  afterBytes: number;
  limit: number;
};

/**
 * Сколько сейчас лежит в офлайн-кэше: сессии, сообщения, объём.
 * Объём — в UTF-16 байтах (как считает браузер), сама настройка/уведомление не считаются контентом.
 */
export function cacheUsage(): CacheUsage {
  const usage: CacheUsage = { sessions: 0, messages: 0, bytes: 0 };
  const settings = new Set(settingKeys());
  try {
    for (let index = 0; index < window.localStorage.length; index += 1) {
      const key = window.localStorage.key(index);
      if (key === null || !key.startsWith(PREFIX) || settings.has(key)) continue;
      const raw = window.localStorage.getItem(key) ?? "";
      usage.bytes += (key.length + raw.length) * 2;
      if (!key.startsWith(SESSION_PREFIX)) continue;
      usage.sessions += 1;
      try {
        const payload = JSON.parse(raw) as { data?: unknown };
        if (Array.isArray(payload.data)) usage.messages += payload.data.length;
      } catch {
        // Битая запись: считаем только объём.
      }
    }
  } catch {
    // Хранилище недоступно (приватный режим): считаем пустым, очистка скажет причину.
  }
  return usage;
}

function keySize(key: string): number {
  try {
    return (key.length + (window.localStorage.getItem(key) ?? "").length) * 2;
  } catch {
    return 0;
  }
}

/**
 * DEF-277: привести кэш к лимиту LRU-удалением СТАРЫХ сессий.
 * `limitOverride` нужен только тестам (512 МБ в браузере не набрать); в продукте — настройка.
 * Возвращает итог для состояния «Кэш приведён к лимиту» или `null`, если чистить нечего/не вышло.
 */
export function pruneByLimit(limitOverride?: number): PruneResult | null {
  const limit = limitOverride !== undefined && limitOverride > 0 ? limitOverride : readCacheLimit();
  const before = cacheUsage();
  if (before.bytes <= limit) return null;

  // LRU: старые по времени снимка уходят первыми; список (LIST_KEY) не трогаем никогда.
  const candidates = sessionKeys()
    .map((key) => ({ key, at: read<unknown>(key)?.at ?? 0 }))
    .sort((left, right) => left.at - right.at);

  let bytes = before.bytes;
  let removedSessions = 0;
  let removedMessages = 0;
  for (const candidate of candidates) {
    if (bytes <= limit) break;
    const raw = window.localStorage.getItem(candidate.key) ?? "";
    let messages = 0;
    try {
      const payload = JSON.parse(raw) as { data?: unknown };
      if (Array.isArray(payload.data)) messages = payload.data.length;
    } catch {
      messages = 0;
    }
    const size = keySize(candidate.key);
    try {
      window.localStorage.removeItem(candidate.key);
      removeQueueOf(candidate.key);
    } catch {
      return null; // хранилище отказало — не врём, что очистили
    }
    bytes -= size;
    removedSessions += 1;
    removedMessages += messages;
  }
  if (removedSessions === 0) return null;

  const after = cacheUsage();
  const result: PruneResult = {
    sessions: removedSessions,
    messages: removedMessages,
    beforeBytes: before.bytes,
    afterBytes: after.bytes,
    limit,
  };
  // Уведомление — в той же обёртке `{at,data}`, что и остальные записи (его читает takePruneNotice).
  write(PRUNE_NOTICE_KEY, result);
  return result;
}

/** Забрать уведомление авто-очистки (одноразовое) — для строки «Кэш приведён к лимиту». */
export function takePruneNotice(): PruneResult | null {
  const value = read<PruneResult>(PRUNE_NOTICE_KEY);
  if (value === null) return null;
  try {
    window.localStorage.removeItem(PRUNE_NOTICE_KEY);
  } catch {
    // Ничего не поделать — прочитаем ещё раз в другой раз.
  }
  return value.data;
}
/** Список: храним только первые 50 строк — ровно то, что видно без «показать все». */
export function saveList(payload: SessionsPayload): number | null {
  const items = Array.isArray(payload.items) ? payload.items.slice(0, LIST_CACHE_LIMIT) : [];
  return write(LIST_KEY, { ...payload, items, shown: items.length });
}

export function loadList(): Cached<SessionsPayload> | null {
  return read<SessionsPayload>(LIST_KEY);
}

/** Лента: последние 100 записей, без байтов фото. */
export function saveSession(sessionId: string, records: FeedRecord[]): number | null {
  const slim = records.slice(-RECORD_CACHE_LIMIT).map((record) => ({ ...record }));
  const at = write(`${SESSION_PREFIX}${sessionId}`, slim);
  pruneSessions();
  // DEF-277: после каждой записи — авто-очистка по лимиту (LRU), без спроса.
  pruneByLimit();
  return at;
}

export function loadSession(sessionId: string): Cached<FeedRecord[]> | null {
  return read<FeedRecord[]>(`${SESSION_PREFIX}${sessionId}`);
}

/** Снапшот очереди: только успешный состав (не `unreadable`) — его и показываем офлайн. */
export function saveQueue(sessionId: string, view: QueueView): number | null {
  if (view.status !== "ok") return null;
  const at = write(`${QUEUE_PREFIX}${sessionId}`, view);
  pruneByLimit();
  return at;
}

export function loadQueue(sessionId: string): Cached<unknown> | null {
  return read<unknown>(`${QUEUE_PREFIX}${sessionId}`);
}

function sessionKeys(): string[] {
  const keys: string[] = [];
  try {
    for (let index = 0; index < window.localStorage.length; index += 1) {
      const key = window.localStorage.key(index);
      if (key !== null && key.startsWith(SESSION_PREFIX)) keys.push(key);
    }
  } catch {
    return [];
  }
  return keys;
}

function queueKeys(): string[] {
  const keys: string[] = [];
  try {
    for (let index = 0; index < window.localStorage.length; index += 1) {
      const key = window.localStorage.key(index);
      if (key !== null && key.startsWith(QUEUE_PREFIX)) keys.push(key);
    }
  } catch {
    return [];
  }
  return keys;
}

/** Снимок сессии ушёл — его очередь уходит вместе с ним (не сиротеет и не ест лимит). */
function removeQueueOf(sessionKey: string): void {
  window.localStorage.removeItem(QUEUE_PREFIX + sessionKey.slice(SESSION_PREFIX.length));
}

/** Держим не больше 20 ОТКРЫТЫХ сессий: старые по времени снимка уходят первыми. */
export function pruneSessions(): void {
  const items = sessionKeys()
    .map((key) => ({ key, at: read<unknown>(key)?.at ?? 0 }))
    .sort((left, right) => right.at - left.at);
  for (const item of items.slice(SESSION_CACHE_LIMIT)) {
    try {
      window.localStorage.removeItem(item.key);
      removeQueueOf(item.key);
    } catch {
      // Приватный режим: чистка не критична.
    }
  }
}

/**
 * Очистка при отвязке/401 и из меню. Настройка лимита — ПРЕДПОЧТЕНИЕ, она остаётся.
 *
 * DEF-313 (F1 аудита волны 7): КЭШ — не единственные локальные данные телефона. Неотправленные
 * задачи лежат в `dsh.phone.offlineQueue`, и раньше они переживали и 401/отвязку, и «Очистить кэш».
 * Теперь ключ очереди снимается вместе с кэшем — и в памяти (`clearOfflineQueue` сбрасывает
 * снимок), чтобы после повторного входа экран не показал задачу, которой в хранилище уже нет.
 * Секретов в очереди нет; ключ origin-scoped, как и кэш; просмотр — только после повторной
 * авторизации (экран входа вместо списка/сессии).
 */
export function clearOfflineCache(): void {
  try {
    const keys = sessionKeys();
    keys.push(LIST_KEY);
    keys.push(PRUNE_NOTICE_KEY);
    keys.push(...queueKeys());
    for (const key of keys) window.localStorage.removeItem(key);
  } catch {
    // Нет localStorage — чистить нечего.
  }
  // Очередь — ПОСЛЕ своего try: даже если обход ключей упал, задача не должна пережить очистку.
  clearOfflineQueue();
  // DEF-325: черновики — тот же локальный текст человека, что и очередь; снимаем их здесь, на общем
  // пути 401/отвязки (`reloadForLogin`) и кнопки «Очистить кэш». Доступ к хранилищу мог быть утерян —
  // `clearDrafts` молчит, путь входа не роняем.
  try {
    clearDrafts(window.localStorage);
  } catch {
    // нет доступа к хранилищу — и черновиков для чистки нет
  }
}
