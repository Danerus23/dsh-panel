// Волна 8 (5.2): Badging API — число новых сообщений на значке установленного приложения.
// `setAppBadge(n)` для n > 0, `clearAppBadge()` для 0. API есть не везде (и требует установленного
// приложения): его отсутствие или отказ — не ошибка экрана, молча живём без значка.
// Push при закрытом приложении вырезан (PROPOSAL X.6), поэтому число = то, что экран уже знает
// (новые сообщения в открытой сессии); при возврате к живому концу значок гаснет.

type BadgeNavigator = Navigator & {
  setAppBadge?: (contents?: number) => Promise<void>;
  clearAppBadge?: () => Promise<void>;
};

export function applyAppBadge(count: number): void {
  try {
    if (typeof navigator === "undefined") return;
    const nav = navigator as BadgeNavigator;
    if (count > 0) {
      const set = nav.setAppBadge;
      if (typeof set !== "function") return;
      void Promise.resolve(set.call(nav, count)).catch(() => undefined);
      return;
    }
    const clear = nav.clearAppBadge;
    if (typeof clear !== "function") return;
    void Promise.resolve(clear.call(nav)).catch(() => undefined);
  } catch {
    // Значок — необязательная добавка: его отказ не ломает экран.
  }
}
