// Подписка на локальную офлайн-очередь (DEF-309, часть 2). Один источник — model/offlineQueue.

import { useSyncExternalStore } from "react";
import {
  getOfflineQueueSnapshot,
  subscribeOfflineQueue,
  type OfflineQueueItem,
} from "../model/offlineQueue";

export function useOfflineQueue(): readonly OfflineQueueItem[] {
  return useSyncExternalStore(
    subscribeOfflineQueue,
    getOfflineQueueSnapshot,
    getOfflineQueueSnapshot,
  );
}
