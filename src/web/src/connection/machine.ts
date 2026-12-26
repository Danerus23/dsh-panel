// ЕДИНАЯ МАШИНА СОСТОЯНИЯ СОЕДИНЕНИЯ (DEF-309, PROPOSAL §2).
//
// Соединение = L1 (сеть устройства) × L2 (панель отвечает на heartbeat). Это НЕ одно и то же:
// «мобильная сеть вне дома» — сеть есть, панель недоступна, и это PANEL_LOST, а не ONLINE.
// Здесь нет React, сети и таймеров — только чистые переходы: матрица §5 проверяется юнитом.
//
// Гистерезис: до PANEL_LOST нужно 2 последовательных провала (не мигаем на флаке), до ONLINE
// хватает одного успеха. OFFLINE↔PANEL_LOST — по событию сети, без дребезга.

export type ConnectionStatus = "ONLINE" | "PANEL_LOST" | "OFFLINE" | "PROBING";

export type ConnectionSnapshot = {
  status: ConnectionStatus;
  /** L1: последнее известное `navigator.onLine`. */
  network: boolean;
  /** Сколько проб подряд провалилось (для гистерезиса и отступа). */
  failures: number;
  /** Время последней успешной пробы (мс) или null — успеха ещё не было. */
  lastConnectedAt: number | null;
};

export type ConnectionEvent =
  { type: "l1"; online: boolean } | { type: "probe"; ok: boolean; at: number };

/** Сколько последовательных провалов переводит в PANEL_LOST (вердикт 5: 2–3; берём 2). */
export const PANEL_LOST_AFTER_FAILURES = 2;

/** Каденс ONLINE: часто при активном экране (3–5 с) и редко при скрытом (~15 с). */
export const ONLINE_ACTIVE_DELAY_MS = 4_000;
export const ONLINE_HIDDEN_DELAY_MS = 15_000;

/** Отступ потерянной панели 2 → 5 → 10 с; дальше держим 10 с. */
export const LOST_BACKOFF_MS = [2_000, 5_000, 10_000] as const;

/** Пока состояние ещё не определено (PROBING), следующая проба — через 2 с. */
export const PROBING_RETRY_MS = 2_000;

/** Срок одной пробы: 2.5–3 с (PROPOSAL §3). */
export const PROBE_TIMEOUT_MS = 2_700;

/** Ключ последнего успешного соединения в localStorage. */
export const LAST_CONNECTED_KEY = "dsh.phone.lastConnectedAt";

/** Начальное состояние: пока проба не прошла — PROBING (или OFFLINE, если сети нет вовсе). */
export function initialConnectionState(
  online: boolean,
  lastConnectedAt: number | null,
): ConnectionSnapshot {
  return {
    status: online ? "PROBING" : "OFFLINE",
    network: online,
    failures: 0,
    lastConnectedAt,
  };
}

/**
 * Один шаг машины. Чистая функция: тот же вход — тот же выход, без побочных эффектов.
 *
 * Матрица §5:
 *   1/3  L1 есть + проба OK → ONLINE;
 *   2/4  L1 есть + проба FAIL (2 подряд) → PANEL_LOST;
 *   5    L1 нет → OFFLINE (сразу, без проб);
 *   6    ONLINE + провал(ы) → ONLINE→PANEL_LOST; провал = флак, если он один;
 *   7    PANEL_LOST + успех → ONLINE (одного успеха достаточно);
 *   8    OFFLINE + сеть вернулась → PROBING → ONLINE/PANEL_LOST по пробе.
 */
export function reduceConnection(
  state: ConnectionSnapshot,
  event: ConnectionEvent,
): ConnectionSnapshot {
  if (event.type === "l1") {
    if (!event.online) {
      if (state.status === "OFFLINE" && !state.network) return state;
      return { ...state, status: "OFFLINE", network: false, failures: 0 };
    }
    if (state.status === "OFFLINE") {
      // Сеть вернулась — пробуем панель; пока ответа нет, пульсирует PROBING.
      return { ...state, status: "PROBING", network: true, failures: 0 };
    }
    return state.network ? state : { ...state, network: true };
  }

  // Проба панели. Без сети и в OFFLINE её результат ничего не значит (запоздалый ответ).
  if (!state.network || state.status === "OFFLINE") return state;

  if (event.ok) {
    return { ...state, status: "ONLINE", failures: 0, lastConnectedAt: event.at };
  }

  const failures = state.failures + 1;
  if (failures >= PANEL_LOST_AFTER_FAILURES) {
    return { ...state, status: "PANEL_LOST", failures };
  }
  // Один провал — ещё не потеря: ONLINE и PROBING остаются как были.
  return { ...state, failures };
}

/** Через сколько миллисекунд следующая проба; null — таймер не нужен (OFFLINE). */
export function nextProbeDelayMs(state: ConnectionSnapshot, hidden: boolean): number | null {
  switch (state.status) {
    case "OFFLINE":
      return null;
    case "ONLINE":
      return hidden ? ONLINE_HIDDEN_DELAY_MS : ONLINE_ACTIVE_DELAY_MS;
    case "PROBING":
      return PROBING_RETRY_MS;
    case "PANEL_LOST": {
      const step = Math.min(
        Math.max(state.failures - PANEL_LOST_AFTER_FAILURES, 0),
        LOST_BACKOFF_MS.length - 1,
      );
      return LOST_BACKOFF_MS[step] ?? 10_000;
    }
  }
}

/** Запись в ПАНЕЛЬ (не-GET) разрешена только при подтверждённом ONLINE (PROPOSAL §8). */
export function writesAllowed(status: ConnectionStatus): boolean {
  return status === "ONLINE";
}
