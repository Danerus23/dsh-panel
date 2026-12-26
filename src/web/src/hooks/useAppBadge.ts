// Волна 8 (5.2): значок приложения следует числу новых сообщений текущей сессии.
// Ноль — значок снимается; уход с экрана — тоже (иначе на чужой сессии висело бы чужое число).

import { useEffect } from "react";
import { applyAppBadge } from "../view/appBadge";

export function useAppBadge(count: number): void {
  useEffect(() => {
    applyAppBadge(count);
  }, [count]);
  useEffect(
    () => () => {
      applyAppBadge(0);
    },
    [],
  );
}
