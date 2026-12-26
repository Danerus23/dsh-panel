// PRESSED/RIPPLE STATE LAYER (волна 7, трек C): отклик на pointer-DOWN, а не на release.
//
// Один делегированный слушатель на документ; разметку кнопок не трогаем (TaskComposer — трек B).
// Нажатый орган получает:
//   * `.is-pressed` — масштаб 0.97 (transform; 100 мс, прерываемо);
//   * `.dp-ripple` — круг 8–12 % текущего цвета, растёт и гаснет (transform + opacity, 220 мс).
// Ни один из классов не остаётся на органе: `is-pressed` снимается на pointerup, `dp-ripple` —
// через RIPPLE_MS. `prefers-reduced-motion: reduce` — классов НЕТ вовсе (движение не обещаем);
// общий CSS-сторож тоже гасит анимации, если класс всё же пришёл из другой руки.
//
// Цели нажатия не меняются: ни размеров, ни подмены разметки. Фокус/клавиатура не задеты:
// слушатель passive и только на pointerdown.

import { prefersReducedMotion } from "./motion";

/** Длительность жизни ripple-слоя, мс. */
export const RIPPLE_MS = 220;

/** Селектор органов, которым отклик положен. Заголовок/текст сюда не попадают. */
const PRESSABLE =
  "button, [role='button'], a.dp-row, summary.dp-turn-sum, summary.dp-think-sum, summary.dp-qi__summary, summary.dp-tg-sum";

/**
 * Ближайший нажимаемый орган от цели события. `null` — нажимать нечего (текст, поле, выключенный
 * или инертный орган). Вынесено отдельно, чтобы юнит проверял правило без слушателей.
 */
export function pressTarget(target: EventTarget | null): HTMLElement | null {
  if (target === null || typeof target !== "object") return null;
  if (typeof (target as Element).closest !== "function") return null;
  const found = (target as Element).closest(PRESSABLE);
  if (found === null || !(found instanceof HTMLElement)) return null;
  if (found.hasAttribute("disabled")) return null;
  if (found.getAttribute("aria-disabled") === "true") return null;
  if (found.closest("[inert]") !== null) return null;
  if (found.hasAttribute("data-no-press")) return null;
  return found;
}

type PressPointer = { clientX?: number; clientY?: number; button?: number; pointerType?: string };

/**
 * Поставить слушатели отклика. Возвращает функцию снятия (тесты зовут её; в бою живёт до
 * перезагрузки страницы). Уже нажимаемое имя снимается при повторном pointerdown — двойной
 * тап не оставляет висящих классов.
 */
export function installPressLayer(doc: Document = document): () => void {
  const view = doc.defaultView;
  if (view === null) return () => undefined;
  let active: HTMLElement | null = null;
  const timers = new Map<HTMLElement, number>();

  const clearTimer = (element: HTMLElement) => {
    const timer = timers.get(element);
    if (timer !== undefined) {
      view.clearTimeout(timer);
      timers.delete(element);
    }
  };

  const release = (element: HTMLElement) => {
    element.classList.remove("is-pressed");
    clearTimer(element);
    // Ripple доигрывает 220 мс уже после отпускания: это затухание, а не зажатое состояние.
    const timer = view.setTimeout(() => {
      element.classList.remove("dp-ripple", "dp-ripple-anchor");
      timers.delete(element);
    }, RIPPLE_MS);
    timers.set(element, timer);
  };

  const down = (event: Event) => {
    const pointer = event as unknown as PressPointer;
    if (pointer.pointerType === "mouse" && pointer.button !== undefined && pointer.button !== 0) {
      return;
    }
    const element = pressTarget(event.target);
    if (element === null) return;
    // Reduce — ни класса, ни анимации (CSS-сторож — вторая линия, а не единственная).
    if (prefersReducedMotion()) return;
    if (active !== null && active !== element) {
      active.classList.remove("is-pressed", "dp-ripple", "dp-ripple-anchor");
      clearTimer(active);
    }
    clearTimer(element);
    const rect = element.getBoundingClientRect();
    const x = pointer.clientX ?? rect.left + rect.width / 2;
    const y = pointer.clientY ?? rect.top + rect.height / 2;
    element.style.setProperty("--dp-press-x", `${Math.round(x - rect.left)}px`);
    element.style.setProperty("--dp-press-y", `${Math.round(y - rect.top)}px`);
    // Перезапуск анимации при повторном нажатии: снять класс, форсировать кадр, поставить снова.
    // Слой растёт из точки нажатия: ему нужен позиционированный предок. НО `position: relative`
    // НЕЛЬЗЯ ставить безусловно: у fixed-органов (.dp-toup/.dp-tolast) он перебивает `position:
    // fixed`, кнопка уезжает из вьюпорта на pointerdown и click не доходит (регресс R1: tolast:345,
    // w2-pair:221). Поэтому якорь — отдельный класс и ТОЛЬКО для статичного органа; fixed/
    // absolute/sticky/relative уже позиционированы сами.
    const position = view.getComputedStyle(element).position;
    if (
      position !== "fixed" &&
      position !== "absolute" &&
      position !== "sticky" &&
      position !== "relative"
    ) {
      element.classList.add("dp-ripple-anchor");
    }
    // Перезапуск анимации при повторном нажатии: снять класс, форсировать кадр, поставить снова.
    element.classList.remove("dp-ripple");
    void element.offsetWidth;
    element.classList.add("is-pressed", "dp-ripple");
    active = element;
  };

  const up = () => {
    if (active === null) return;
    const element = active;
    active = null;
    release(element);
  };

  doc.addEventListener("pointerdown", down, { passive: true });
  doc.addEventListener("pointerup", up, { passive: true });
  doc.addEventListener("pointercancel", up, { passive: true });
  view.addEventListener("blur", up);

  return () => {
    doc.removeEventListener("pointerdown", down);
    doc.removeEventListener("pointerup", up);
    doc.removeEventListener("pointercancel", up);
    view.removeEventListener("blur", up);
    for (const [element, timer] of timers) {
      view.clearTimeout(timer);
      element.classList.remove("is-pressed", "dp-ripple", "dp-ripple-anchor");
    }
    timers.clear();
    active = null;
  };
}
