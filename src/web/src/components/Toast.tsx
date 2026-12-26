// ЕДИНЫЙ ТОСТ (волна 7, трек C): одна очередь снизу и одна разметка на все краткие сообщения.
//
// До волны 7 у каждого краткого сообщения была своя разметка и свои правила. Здесь одна:
//   1) `ToastStack` — ОДИН контейнер в нижнем стеке (`.dp-toasts`, `data-toast-container`);
//   2) `Toast` — сам тост `role="status"` + `aria-live="polite"` + `aria-atomic` (читалка
//      объявляет исход, не прерывая ввод);
//   3) `className` оставлен для прежних имён (`.dp-toast-answer`), чтобы старые проверки и
//      слова остались честными, а вид держался одним базовым правилом.
//
// Тосты живут В ПОТОКЕ нижнего стека (`BottomStack`), не поверх композера и шапки: высоту
// прибавка занимает сама, запас снизу пересчитывает `useBottomReserve`. Время жизни — не здесь.

import type { ReactNode } from "react";

export function ToastStack({ children }: { children: ReactNode }) {
  return (
    <div className="dp-toasts" data-toast-container="true">
      {children}
    </div>
  );
}

export function Toast({
  children,
  className = "",
}: {
  children: ReactNode;
  /** Прежнее имя вида тоста (например, `dp-toast-answer`) — необязательное. */
  className?: string;
}) {
  return (
    <div
      className={"dp-toast" + (className === "" ? "" : ` ${className}`)}
      role="status"
      aria-live="polite"
      aria-atomic="true"
    >
      {children}
    </div>
  );
}
