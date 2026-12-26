// Ранний перехват beforeinstallprompt (DEF-255, причина 1): Chrome присылает событие
// одним разом на load, часто ДО монтирования React (живой замер 11.12.2026: 274–310 мс
// от navigationStart, раньше сопряжения). Слушатель живёт на уровне модуля и вешается
// при импорте — раньше createRoot и любого эффекта; компонент берёт уже пойманное.
// Без события мастер не притворяется: честная инструкция Chrome (причина 3).

/** Chrome не типизирует это событие в lib.dom — держим форму локально. */
export type InstallEvent = Event & {
  prompt?: () => Promise<void>;
  userChoice?: Promise<{ outcome: "accepted" | "dismissed" }>;
};

let captured: InstallEvent | null = null;
let spent = false;

/** Пойманное событие, если оно ещё живо (не потрачено установкой/отказом). */
export function capturedInstall(): InstallEvent | null {
  return spent ? null : captured;
}

/** Событие потрачено: установка принята или prompt() отказал — повторно не зовём. */
export function markInstallSpent(): void {
  spent = true;
}

/** Есть ли живое событие установки (для честного имени действия шага 2). */
export function installAvailable(): boolean {
  return captured !== null && !spent;
}

if (typeof window !== "undefined") {
  window.addEventListener("beforeinstallprompt", (event) => {
    event.preventDefault();
    captured = event as InstallEvent;
    window.dispatchEvent(new Event("dsh-install-available"));
  });
}
