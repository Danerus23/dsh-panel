// ЕДИНЫЙ ИСТОЧНИК ПРАВДЫ О СОЕДИНЕНИИ (DEF-309, PROPOSAL §2–§3).
//
// Здесь живёт ОДИН монитор: L1 (`navigator.onLine` + события online/offline) × L2 (heartbeat
// `GET /health`, успех = 2xx) → одно состояние. Смена состояния рассылается подписчикам и
// одним событием `connection:change`; значок, композер и экраны читают ТОЛЬКО его, своих
// «плашек связи» и своих таймеров у них нет.
//
// Каденс (вердикт 5): ONLINE — 4 с при активном экране / 15 с при скрытом; PANEL_LOST —
// отступ 2 → 5 → 10 с; OFFLINE — таймера нет, ждём сеть. Мгновенная проба — по событиям
// online/offline, visibilitychange→visible, focus и смене сети.
//
// lastConnectedAt — время последней успешной пробы; переживает перезагрузку (localStorage).

import {
  LAST_CONNECTED_KEY,
  PROBE_TIMEOUT_MS,
  initialConnectionState,
  nextProbeDelayMs,
  reduceConnection,
  type ConnectionSnapshot,
} from "./machine";

/** Единственное событие смены состояния для не-React потребителей. */
export const CONNECTION_CHANGE_EVENT = "connection:change";

/** Адрес пробы панели (публичный, без входа, только `{ok:true}`). */
export const HEALTH_PATH = "/health";

function readLastConnected(): number | null {
  if (typeof window === "undefined") return null;
  try {
    const raw = window.localStorage.getItem(LAST_CONNECTED_KEY);
    if (raw === null) return null;
    const value = Number(raw);
    return Number.isFinite(value) && value > 0 ? value : null;
  } catch {
    // Хранилище недоступно (приватный режим/квота) — просто нет «последнего соединения».
    return null;
  }
}

function rememberLastConnected(at: number | null): void {
  if (at === null || typeof window === "undefined") return;
  try {
    window.localStorage.setItem(LAST_CONNECTED_KEY, String(at));
  } catch {
    // Не записалось — время живёт до перезагрузки; это не поломка экрана.
  }
}

/** Тип `navigator.connection` есть не во всех браузерах; нам нужен только факт смены сети. */
type NetworkInformationLike = EventTarget & { addEventListener?: EventTarget["addEventListener"] };

function networkInformation(): NetworkInformationLike | null {
  if (typeof navigator === "undefined") return null;
  const value = (navigator as Navigator & { connection?: NetworkInformationLike }).connection;
  return value !== undefined && typeof value.addEventListener === "function" ? value : null;
}

export class ConnectionMonitor {
  private state: ConnectionSnapshot;
  private readonly listeners = new Set<() => void>();
  private timer: number | null = null;
  private abort: AbortController | null = null;
  private probing = false;
  private generation = 0;
  private started = false;

  constructor() {
    const online = typeof navigator === "undefined" ? true : navigator.onLine !== false;
    this.state = initialConnectionState(online, readLastConnected());
  }

  /** Стабильный снимок: React не перерисовывается, пока объект не сменился. */
  readonly getSnapshot = (): ConnectionSnapshot => this.state;

  readonly subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  start(): void {
    if (this.started || typeof window === "undefined") return;
    this.started = true;
    window.addEventListener("online", this.onOnline);
    window.addEventListener("offline", this.onOffline);
    window.addEventListener("focus", this.onFocus);
    document.addEventListener("visibilitychange", this.onVisibility);
    const connection = networkInformation();
    connection?.addEventListener("change", this.onNetworkChange);
    if (this.state.status === "OFFLINE" || !this.state.network) {
      this.clearTimer();
      return;
    }
    this.probeNow(true);
  }

  stop(): void {
    if (!this.started) return;
    this.started = false;
    if (typeof window !== "undefined") {
      window.removeEventListener("online", this.onOnline);
      window.removeEventListener("offline", this.onOffline);
      window.removeEventListener("focus", this.onFocus);
      document.removeEventListener("visibilitychange", this.onVisibility);
      const connection = networkInformation();
      connection?.removeEventListener("change", this.onNetworkChange);
    }
    this.cancelProbe();
    this.clearTimer();
  }

  /** L1: сеть пропала — OFFLINE сразу, без гистерезиса; проба больше не нужна. */
  private readonly onOffline = (): void => {
    this.apply({ type: "l1", online: false });
    this.cancelProbe();
    this.clearTimer();
  };

  /** L1: сеть вернулась — сразу пробуем панель (сеть ≠ панель: OFFLINE → PROBING → …). */
  private readonly onOnline = (): void => {
    this.apply({ type: "l1", online: true });
    this.probeNow(true);
  };

  /** Фокус и возврат приложения — мгновенная проба, не дожидаясь таймера. */
  private readonly onFocus = (): void => {
    this.probeNow();
  };

  private readonly onVisibility = (): void => {
    if (document.visibilityState === "visible") this.probeNow();
    else this.reschedule();
  };

  private readonly onNetworkChange = (): void => {
    const online = typeof navigator === "undefined" ? true : navigator.onLine !== false;
    this.apply({ type: "l1", online });
    if (online) this.probeNow(true);
    else this.clearTimer();
  };

  private apply(event: Parameters<typeof reduceConnection>[1]): void {
    const next = reduceConnection(this.state, event);
    if (next === this.state) return;
    this.state = next;
    if (event.type === "probe" && event.ok) rememberLastConnected(next.lastConnectedAt);
    for (const listener of [...this.listeners]) listener();
    if (typeof window !== "undefined") {
      window.dispatchEvent(new CustomEvent(CONNECTION_CHANGE_EVENT, { detail: next }));
    }
  }

  private probeNow(restart = false): void {
    if (!this.started || !this.state.network || this.state.status === "OFFLINE") return;
    if (this.probing) {
      if (!restart) return;
      this.cancelProbe();
    }
    this.clearTimer();
    void this.probe();
  }

  /**
   * Одна проба панели. Успех = 2xx; таймаут/обрыв/не-2xx — провал. Срок короткий (2.7 с),
   * чтобы пропавшая панель не висела полминуты. Проба не блокирует UI и не бросает наружу.
   */
  private async probe(): Promise<void> {
    if (!this.started || this.probing) return;
    this.probing = true;
    const generation = ++this.generation;
    const controller = new AbortController();
    this.abort = controller;
    const timeout = window.setTimeout(() => controller.abort(), PROBE_TIMEOUT_MS);
    let ok = false;
    try {
      const response = await fetch(HEALTH_PATH, {
        method: "GET",
        cache: "no-store",
        credentials: "same-origin",
        headers: { Accept: "application/json" },
        signal: controller.signal,
      });
      ok = response.ok;
      // Тело пробы не нужно: отпускаем поток, чтобы не держать соединение.
      void response.body?.cancel().catch(() => undefined);
    } catch {
      ok = false;
    } finally {
      window.clearTimeout(timeout);
      if (generation === this.generation) {
        this.probing = false;
        this.abort = null;
      }
    }
    if (!this.started || generation !== this.generation) return;
    this.apply({ type: "probe", ok, at: Date.now() });
    this.reschedule();
  }

  private reschedule(): void {
    this.clearTimer();
    if (!this.started) return;
    const hidden = typeof document !== "undefined" && document.visibilityState === "hidden";
    const delay = nextProbeDelayMs(this.state, hidden);
    if (delay === null) return;
    this.timer = window.setTimeout(() => {
      this.timer = null;
      void this.probe();
    }, delay);
  }

  private cancelProbe(): void {
    this.generation += 1;
    this.abort?.abort();
    this.abort = null;
    this.probing = false;
  }

  private clearTimer(): void {
    if (this.timer !== null) {
      window.clearTimeout(this.timer);
      this.timer = null;
    }
  }
}

export const connectionMonitor = new ConnectionMonitor();

/** Запуск монитора один раз при загрузке пульта (main.tsx). */
export function startConnectionMonitor(): void {
  connectionMonitor.start();
}

/** Текущее состояние — для api-сторожа и не-React кода. */
export function getConnectionSnapshot(): ConnectionSnapshot {
  return connectionMonitor.getSnapshot();
}

/** Подписка на единственное событие смены состояния. */
export function subscribeConnection(listener: () => void): () => void {
  return connectionMonitor.subscribe(listener);
}
