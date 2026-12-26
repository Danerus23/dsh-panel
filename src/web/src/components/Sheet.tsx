// НИЖНЯЯ ШТОРКА — ОДИН ОБРАЗЕЦ НА ВСЕ ПОВЕРХНОСТИ S6 (переименование, выбор пространства,
// обзор папок), меню/настройки списка, «Связь с ПК».
//
// Почему лист, а не попап и не дропдаун: на телефоне поповер — это лист (`30-mobile-web.md` §9),
// и наш принятый образец О-2 (`32a-look-web.md` §2) уже так выглядит в правке пункта очереди
// (`TaskComposer.QueueEditSheet`). Механику берём ту же, а не второй экземпляр: фокус в первое
// поле при открытии, `Esc` и «назад» закрывают, Tab не уходит за лист, фокус возвращается на
// орган-источник (`90-our-deviations.md` №24 — наш принятый приём).
//
// DEF-285 (приёмка владельца 13.12): лист обязан закрываться ОЧЕВИДНЫМ способом — свайп ВНИЗ по
// шапке/зацепу (порог 64 px, как у листа ввода, D11 §2.2) и системная «назад» закрывают ЛИСТ, а
// не приложение: при открытии кладём одну запись истории и снимаем её при закрытии (тот же приём,
// что в `TaskComposer.openSheet`; маркер `dpSheet`). Содержимое листа (его прокрутка) жест не
// перехватывает: обработчики стоят только на шапке.
//
// DEF-301 (слово владельца 14.12 «убери кнопки закрытия»): видимой кнопки «Закрыть» у листа БОЛЬШЕ
// НЕТ, grabber остаётся. Лист — нативный `<dialog>` в top layer (`showModal()`): Esc гасит его
// нативным `cancel` (умолчание отменяем и идём тем же путём закрытия), клик по фону `::backdrop`
// (light-dismiss) закрывает по координатам вне рамки листа, Tab не уходит за лист, фокус
// возвращается на открывший орган. Это и есть доступный путь после удаления кнопки
// (PROPOSAL-native-feel §4.2): aria-modal, Esc, light-dismiss, системная «назад».
//
// Чего здесь НЕТ: своего `aria-live` (статусы объявляет строка исхода экрана, `60-states.md` §8),
// своих цветов (только `--dp-*` из `tokens.css`), своей анимации (лист — `.dp-sheet` из `app.css`).

import {
  useEffect,
  useRef,
  type MouseEvent as ReactMouseEvent,
  type PointerEvent as ReactPointerEvent,
  type ReactNode,
  type RefObject,
} from "react";
import { createPortal } from "react-dom";
import { SHEET_SETTLE_MS, SHEET_SPRING_EASE, sheetDismiss, sheetDragOffset } from "../view/motion";

/**
 * Вернуть фокус на орган, с которого открыли лист. Пробуем несколько кадров: лист мог снимать
 * `inert` следующим выводом, и фокус в тот же кадр уходит в пустоту (приём `focusBack` из
 * `TaskComposer`, найденный на t29).
 */
export function focusBack(from: HTMLElement | null): void {
  if (from === null) return;
  const attempt = (left: number) => {
    from.focus();
    if (document.activeElement !== from && left > 0) {
      window.setTimeout(() => attempt(left - 1), 20);
    }
  };
  window.requestAnimationFrame(() => attempt(8));
}

/** Что внутри листа можно ловить Tab: те же органы, что у правки пункта очереди. */
export const FOCUSABLE = "button, textarea, input, a[href], [tabindex]:not([tabindex='-1'])";

/**
 * Первый фокус листа — первый орган СОДЕРЖИМОГО (поле, ссылка, кнопка содержимого), а не шапка:
 * человек пришёл работать. Шапка — только зацеп-украшение и ручка свайпа (DEF-301).
 */
const FIRST_FOCUS = "textarea, input, a[href], button, [tabindex]:not([tabindex='-1'])";

/** |dx| больше этого — жест горизонтальный (карусель/строка), лист он не закрывает. */
const SWIPE_AXIS_PX = 24;
/** Выезд листа при закрытии жестом — то же число D4 (орган 150 мс). */
const SHEET_OUT_MS = 150;

/** `prefers-reduced-motion: reduce` — лист не следует за пальцем (D11 §2.2, `80` Ш-40). */
function reducedMotion(): boolean {
  return window.matchMedia("(prefers-reduced-motion: reduce)").matches;
}

/**
 * История: ОДНА запись на все открытые листы (DEF-285). Почему не запись на каждый лист:
 * меню → настройки меняются одним выводом (старый лист снимается, новый встаёт), и «снять запись»
 * у старого листа могло бы снять запись НОВОГО — гонка, из-за которой «назад» ломался бы.
 * Поэтому запись кладёт первый лист, снимает последний, и снятие отложено на задачу: за один
 * вывод его перекроет следующий лист.
 */
let sheetCount = 0;
let historyPushed = false;
let releaseTimer = 0;

function isOurEntry(): boolean {
  const state = window.history.state as { dpSheet?: unknown } | null;
  return state !== null && typeof state === "object" && state.dpSheet === 1;
}

function pushEntry(): void {
  if (historyPushed) return;
  historyPushed = true;
  const base =
    typeof window.history.state === "object" && window.history.state !== null
      ? window.history.state
      : {};
  window.history.pushState({ ...base, dpSheet: 1 }, "");
}

function releaseEntry(): void {
  if (releaseTimer !== 0) window.clearTimeout(releaseTimer);
  releaseTimer = window.setTimeout(() => {
    releaseTimer = 0;
    if (sheetCount > 0 || !historyPushed) return;
    // Запись могла быть перекрыта переходом экрана: снимаем ТОЛЬКО свою (иначе «назад» снял бы
    // чужую страницу истории).
    if (!isOurEntry()) {
      historyPushed = false;
      return;
    }
    historyPushed = false;
    window.history.back();
  }, 0);
}

export type SheetProps = {
  /** Идентификатор заголовка внутри листа: `aria-labelledby` называет лист его именем. */
  titleId: string;
  onClose: () => void;
  /** Орган-источник: в него вернётся фокус после закрытия. */
  from: HTMLElement | null;
  children: ReactNode;
  className?: string;
  /** Первый фокус листа: `heading` — когда полей нет вовсе (лист выбора). */
  initialFocus?: RefObject<HTMLElement | null>;
};

export function Sheet({ titleId, onClose, from, children, className, initialFocus }: SheetProps) {
  const dialogRef = useRef<HTMLDialogElement | null>(null);
  const drag = useRef<{
    x: number;
    y: number;
    lastY: number;
    lastT: number;
    velocity: number;
  } | null>(null);
  const moved = useRef(false);
  /** Колбэк закрытия всегда свежий: слушатель истории подписан один раз. */
  const closeRef = useRef(onClose);
  closeRef.current = onClose;
  /** Куда вернуть фокус: явный `from` сильнее органа, активного в момент открытия. */
  const openerRef = useRef<HTMLElement | null>(
    from ?? (document.activeElement instanceof HTMLElement ? document.activeElement : null),
  );
  if (from !== null) openerRef.current = from;

  // Лист — нативный `<dialog>` в top layer. `showModal()` даёт модальность (остальная страница
  // инертна), Esc приходит нативным `cancel` (умолчание отменяем — закрываем тем же путём), клик по
  // фону `::backdrop` ловит обработчик ниже. Первичный фокус — в первое поле содержимого.
  useEffect(() => {
    const node = dialogRef.current;
    if (node !== null && !node.open) {
      if (typeof node.showModal === "function") node.showModal();
      else node.setAttribute("open", "");
    }
    const onCancel = (event: Event) => {
      event.preventDefault();
      closeRef.current();
    };
    const onNativeClose = () => {
      if (node?.isConnected === true) closeRef.current();
    };
    node?.addEventListener("cancel", onCancel);
    node?.addEventListener("close", onNativeClose);
    window.requestAnimationFrame(() => {
      const field =
        initialFocus?.current ?? dialogRef.current?.querySelector<HTMLElement>(FIRST_FOCUS);
      field?.focus();
    });
    return () => {
      node?.removeEventListener("cancel", onCancel);
      node?.removeEventListener("close", onNativeClose);
      focusBack(openerRef.current);
    };
  }, [initialFocus]);

  // `Esc` закрывает лист; Tab не уходит за него (ловушка — как в правке пункта очереди).
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        event.preventDefault();
        event.stopPropagation();
        onClose();
        return;
      }
      if (event.key !== "Tab") return;
      const node = dialogRef.current;
      if (node === null) return;
      const items = [...node.querySelectorAll<HTMLElement>(FOCUSABLE)].filter(
        (item) => !item.hasAttribute("disabled") && item.tabIndex !== -1,
      );
      if (items.length === 0) return;
      const first = items[0]!;
      const last = items[items.length - 1]!;
      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    };
    window.addEventListener("keydown", onKey, true);
    return () => window.removeEventListener("keydown", onKey, true);
  }, [onClose]);

  // DEF-285: системная «назад» закрывает ЛИСТ, а не приложение. Запись истории — на все листы
  // одна (см. `pushEntry`); `popstate` закрывает лист и НЕ возвращает запись обратно.
  useEffect(() => {
    sheetCount += 1;
    pushEntry();

    const onPop = () => {
      // Нашу запись снял браузер: лист закрывается, повторный `back` не нужен.
      historyPushed = false;
      closeRef.current();
    };

    window.addEventListener("popstate", onPop);

    return () => {
      window.removeEventListener("popstate", onPop);
      sheetCount = Math.max(0, sheetCount - 1);
      if (sheetCount === 0) releaseEntry();
    };
  }, []);

  /**
   * Свайп вниз по шапке (волна 8, трек A): лист идёт за пальцем 1:1, вверх — rubber-band;
   * отпустили — закрытие по порогу/скорости вниз ИЛИ spring-возврат (`linear()`), 240 мс.
   * Захват пишет скорость последних движений (px/мс): короткий быстрый жест тоже закрывает.
   */
  const onDragDown = (event: ReactPointerEvent<HTMLDivElement>) => {
    // Органы внутри шапки (если появятся) — не ручка свайпа: их нажатие не должно тащить лист.
    const target = event.target as HTMLElement;
    if (target.closest("button, a, input, textarea, select")) return;
    drag.current = {
      x: event.clientX,
      y: event.clientY,
      lastY: event.clientY,
      lastT: event.timeStamp,
      velocity: 0,
    };
    moved.current = false;
    try {
      event.currentTarget.setPointerCapture(event.pointerId);
    } catch {
      // Захвата нет — движение и отпускание всё равно придут на ту же шапку.
    }
  };

  const onDragMove = (event: ReactPointerEvent<HTMLDivElement>) => {
    const start = drag.current;
    const node = dialogRef.current;
    if (start === null || node === null) return;

    const dy = event.clientY - start.y;
    const dx = Math.abs(event.clientX - start.x);
    if (dy > 2) moved.current = true;
    // Горизонтальный жест — не наш: лист закрывает только движение ВНИЗ.
    if (dx > SWIPE_AXIS_PX && dx > Math.abs(dy)) return;
    if (reducedMotion()) return;

    // Скорость последнего отрезка, px/мс (velocity handoff): короткий быстрый жест тоже закрывает.
    const dt = event.timeStamp - start.lastT;
    if (dt > 0) {
      start.velocity = (event.clientY - start.lastY) / dt;
      start.lastY = event.clientY;
      start.lastT = event.timeStamp;
    }

    node.style.transition = "none";
    node.style.translate = `0 ${sheetDragOffset(dy, node.offsetHeight || window.innerHeight)}px`;
  };

  const onDragUp = (event: ReactPointerEvent<HTMLDivElement>) => {
    const start = drag.current;
    drag.current = null;
    const node = dialogRef.current;
    if (start === null) return;

    const dy = event.clientY - start.y;
    const dx = Math.abs(event.clientX - start.x);
    // Последний отрезок до отпускания тоже идёт в скорость (иначе медленное движение в конце
    // выглядело бы как рывок, а рывок — как медленное).
    const dt = event.timeStamp - start.lastT;
    // Отпускание без нового сдвига (то же место) — скорость последнего движения, а не 0/dt.
    const velocity =
      dt > 0 && event.clientY !== start.lastY ? (event.clientY - start.lastY) / dt : start.velocity;

    const dismiss = sheetDismiss(dy, velocity) && dx <= SWIPE_AXIS_PX;

    if (node === null) {
      if (dismiss) closeRef.current();
      return;
    }
    if (reducedMotion()) {
      node.style.removeProperty("transition");
      node.style.removeProperty("translate");
      if (dismiss) closeRef.current();
      return;
    }
    if (!moved.current) {
      node.style.removeProperty("transition");
      node.style.removeProperty("translate");
      return;
    }

    if (dismiss) {
      // Выезд вниз тем же путём, каким пришёл: transform 150 мс, затем закрытие.
      const down = node.offsetHeight || window.innerHeight;
      node.style.transition = `translate ${SHEET_OUT_MS}ms var(--dp-ease)`;
      node.style.translate = `0 ${down}px`;
      window.setTimeout(() => {
        if (node.isConnected) closeRef.current();
      }, SHEET_OUT_MS);
      return;
    }

    // Возврат spring-кривой (`linear()` с лёгким overshoot) — не линейный «доезд».
    node.style.transition = `translate ${SHEET_SETTLE_MS}ms ${SHEET_SPRING_EASE}`;
    node.style.translate = "0 0px";
    window.setTimeout(() => {
      if (!node.isConnected) return;
      node.style.removeProperty("transition");
      node.style.removeProperty("translate");
    }, SHEET_SETTLE_MS);
  };
  /** Light-dismiss: клик по `::backdrop` приходит на сам `<dialog>`; внутри рамки листа — нет. */
  const onBackdropClick = (event: ReactMouseEvent<HTMLDialogElement>) => {
    if (event.target !== event.currentTarget) return;
    const node = dialogRef.current;
    if (node === null) return;
    const box = node.getBoundingClientRect();
    const outside =
      event.clientX < box.left ||
      event.clientX > box.right ||
      event.clientY < box.top ||
      event.clientY > box.bottom;
    if (outside) closeRef.current();
  };

  return createPortal(
    <dialog
      className={className === undefined ? "dp-sheet" : `dp-sheet ${className}`}
      role="dialog"
      aria-modal="true"
      aria-labelledby={titleId}
      ref={dialogRef}
      onClick={onBackdropClick}
    >
      {/* ШАПКА ЛИСТА: зацеп-украшение и единственная ручка свайпа вниз. Кнопки «Закрыть» нет
          (DEF-301, слово владельца 14.12): доступный путь — Esc, light-dismiss, системная «назад». */}
      <div
        className="dp-sheet-head"
        onPointerDown={onDragDown}
        onPointerMove={onDragMove}
        onPointerUp={onDragUp}
        onPointerCancel={() => {
          drag.current = null;
          dialogRef.current?.style.removeProperty("translate");
          dialogRef.current?.style.removeProperty("transition");
        }}
      >
        <div className="dp-sheet-grabber" aria-hidden="true">
          <span />
        </div>
      </div>
      {children}
    </dialog>,
    document.body,
  );
}
