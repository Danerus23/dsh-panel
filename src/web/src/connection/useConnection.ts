// React-подписка на ЕДИНОЕ состояние соединения (DEF-309). Своих слушателей и таймеров у
// экранов нет: все читают этот снимок; смена приходит одним путём из `connectionState`.

import { useSyncExternalStore } from "react";
import { connectionMonitor } from "./connectionState";
import type { ConnectionSnapshot, ConnectionStatus } from "./machine";

const subscribe = (listener: () => void): (() => void) => connectionMonitor.subscribe(listener);
const snapshot = (): ConnectionSnapshot => connectionMonitor.getSnapshot();
const statusSnapshot = (): ConnectionStatus => connectionMonitor.getSnapshot().status;

export function useConnection(): ConnectionSnapshot {
  return useSyncExternalStore(subscribe, snapshot, snapshot);
}

/** Только статус (ONLINE/не ONLINE): экран не перерисовывается на каждый успешный heartbeat. */
export function useConnectionStatus(): ConnectionStatus {
  return useSyncExternalStore(subscribe, statusSnapshot, statusSnapshot);
}
