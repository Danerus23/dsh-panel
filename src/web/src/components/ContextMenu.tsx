// Волна 8 (5.4, вид утверждён владельцем 15.12 ~19:16 — вариант A, без скрима):
// КОНТЕКСТ-МЕНЮ У МЕСТА НАЖАТИЯ. Долгое нажатие (500 мс) или клавиша контекстного меню на
// сфокусированном сообщении/задаче открывает всплывающее меню; тап мимо / Esc / прокрутка — закрывают.
// Меню живёт порталом в body (position: fixed): панель очереди и нижний стек обрезают по overflow,
// а меню не должно резаться их краями. Анимация 150 мс только opacity/transform, reduce гасит общий `*`.
// Клавиатурный путь (WCAG 2.1.1): цель фокусируема (tabIndex=0), contextmenu / Shift+F10 / ContextMenu
// диспатчат событие `contextmenu`, а `useContextMenuTarget` его перехватывает; первый пункт — в фокус.

import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";
import type {
  MouseEvent as ReactMouseEvent,
  PointerEvent as ReactPointerEvent,
  ReactNode,
} from "react";
import { createPortal } from "react-dom";
import { LONG_PRESS_MS, LONG_PRESS_SLOP_PX } from "../config";
import { vibrate } from "../view/haptics";
import { focusBack } from "./Sheet";
export type ContextMenuAction = {
  key: string;
  label: string;
  icon?: ReactNode;
  onSelect: () => void;
};

/** Зазор от цели/края экрана (макет: 8 px) и минимальный отступ от кромки. */
const MENU_GAP = 8;

type MenuProps = {
  /** Элемент, у которого открыто меню; `null` — меню нет. */
  anchor: HTMLElement | null;
  label: string;
  actions: readonly ContextMenuAction[];
  onClose: () => void;
};

type Placement = { left: number; top: number; above: boolean };

/**
 * Всплывающее меню действий (одно или несколько). Без скрима: лента остаётся видимой.
 * У верхней кромки открывается ПОД целью, иначе — НАД ней; по горизонтали не выходит за экран.
 */
export function ContextMenu({ anchor, label, actions, onClose }: MenuProps): ReactNode {
  const menuRef = useRef<HTMLDivElement | null>(null);
  const [place, setPlace] = useState<Placement | null>(null);

  // Позиция — не ОДИН раз: CVI (`content-visibility: auto` длинной ленты, трек C) может досчитать
  // раскладку цели уже после открытия и сдвинуть её на десятки px (F2 r1: зазор 92 вместо 8).
  // Пока меню открыто, перемеряем в rAF; setPlace — только при реальном изменении (без лишних рендеров).
  useLayoutEffect(() => {
    if (anchor === null) {
      setPlace(null);
      return;
    }
    const menu = menuRef.current;
    if (menu === null) return;
    const measure = (): void => {
      const rect = anchor.getBoundingClientRect();
      // Размер — ЛЕЙАУТНЫЙ (offset*), а не getBoundingClientRect: на входе идёт анимация scale(0.96),
      // и трансформированный bbox дал бы зазор на 2 px меньше после её окончания.
      const width = menu.offsetWidth;
      const height = menu.offsetHeight;
      const above = rect.top - height - MENU_GAP >= MENU_GAP;
      const top = above
        ? rect.top - height - MENU_GAP
        : Math.min(rect.bottom + MENU_GAP, window.innerHeight - MENU_GAP - height);
      const left = Math.min(
        Math.max(MENU_GAP, rect.left),
        Math.max(MENU_GAP, window.innerWidth - MENU_GAP - width),
      );
      const next: Placement = {
        left: Math.round(left),
        top: Math.round(Math.max(MENU_GAP, top)),
        above,
      };
      setPlace((previous) =>
        previous !== null &&
        previous.left === next.left &&
        previous.top === next.top &&
        previous.above === next.above
          ? previous
          : next,
      );
    };
    measure();
    let frame = window.requestAnimationFrame(function tick() {
      measure();
      frame = window.requestAnimationFrame(tick);
    });
    return () => window.cancelAnimationFrame(frame);
  }, [anchor]);

  // Закрытие: тап/клик мимо меню, Esc, прокрутка/смена размера (меню привязано к месту цели).
  useEffect(() => {
    if (anchor === null) return;
    const onPointerDown = (event: PointerEvent) => {
      const menu = menuRef.current;
      if (menu !== null && event.target instanceof Node && menu.contains(event.target)) return;
      // DEF-327: меню закрыто — фокус возвращается на цель (а не падает в `body`); образец —
      // `focusBack` из Sheet.tsx (повторяет попытки, пока фокус не встанет).
      focusBack(anchor);
      onClose();
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      event.preventDefault();
      focusBack(anchor);
      onClose();
    };
    const onViewportChange = (): void => onClose();
    document.addEventListener("pointerdown", onPointerDown, true);
    document.addEventListener("keydown", onKeyDown);
    window.addEventListener("scroll", onViewportChange, { passive: true });
    window.addEventListener("resize", onViewportChange);
    return () => {
      document.removeEventListener("pointerdown", onPointerDown, true);
      document.removeEventListener("keydown", onKeyDown);
      window.removeEventListener("scroll", onViewportChange);
      window.removeEventListener("resize", onViewportChange);
    };
  }, [anchor, onClose]);

  // Фокус — на первый пункт (клавиатурный путь): меню сразу управляется стрелками/Tab/Enter.
  useEffect(() => {
    if (anchor === null || place === null) return;
    const menu = menuRef.current;
    if (menu === null || menu.contains(document.activeElement)) return;
    menu.querySelector<HTMLElement>('[role="menuitem"]')?.focus({ preventScroll: true });
  }, [anchor, place]);

  if (anchor === null || typeof document === "undefined") return null;

  return createPortal(
    <div
      ref={menuRef}
      className="dp-context-menu"
      role="menu"
      aria-label={label}
      data-placement={place !== null && !place.above ? "below" : "above"}
      style={{
        left: place?.left ?? 0,
        top: place?.top ?? 0,
        visibility: place === null ? "hidden" : "visible",
      }}
    >
      {actions.map((action) => (
        <button
          key={action.key}
          type="button"
          role="menuitem"
          className="dp-context-menu-item"
          onClick={() => {
            // DEF-327: выбор пункта закрывает меню и возвращает фокус цели (после копирования
            // человек остаётся на том же сообщении; archive-меню строки ведёт себя так же).
            if (anchor !== null) focusBack(anchor);
            onClose();
            action.onSelect();
          }}
        >
          {action.icon !== undefined ? (
            <span className="dp-context-menu-icon" aria-hidden="true">
              {action.icon}
            </span>
          ) : null}
          <span className="dp-context-menu-label">{action.label}</span>
        </button>
      ))}
    </div>,
    document.body,
  );
}

/** Свойства цели контекст-меню: фокус, клавиатура (contextmenu-событие) и длинное нажатие. */
export type ContextTargetProps = {
  tabIndex: number;
  "aria-haspopup": "menu";
  "aria-expanded": boolean;
  onContextMenu: (event: ReactMouseEvent<HTMLElement>) => void;
  onPointerDown: (event: ReactPointerEvent<HTMLElement>) => void;
  onPointerMove: (event: ReactPointerEvent<HTMLElement>) => void;
  onPointerUp: (event: ReactPointerEvent<HTMLElement>) => void;
  onPointerCancel: (event: ReactPointerEvent<HTMLElement>) => void;
};

/** Действие внутри цели (кнопка/ссылка/поле) — его не превращаем в долгое нажатие. */
function isInteractive(target: EventTarget | null): boolean {
  return (
    target instanceof Element &&
    target.closest("button, a, input, textarea, select, summary, [role='button']") !== null
  );
}

export type ContextMenuTarget = {
  /** Открытое меню держит этот элемент (или `null`). */
  anchor: HTMLElement | null;
  close: () => void;
  targetProps: ContextTargetProps;
};

/**
 * Цель контекст-меню: pointer-долгое нажатие (500 мс, сдвиг >10 px — прокрутка) и событие
 * `contextmenu` (правая кнопка мыши, ContextMenu/Shift+F10 на фокусе). При открытии — вибро 10 мс
 * (5.1, причинный момент commit).
 */
export function useContextMenuTarget(): ContextMenuTarget {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const timer = useRef<number | null>(null);
  const press = useRef<{ x: number; y: number } | null>(null);

  /** Снять ТОЛЬКО недозрелое удержание (жест/прокрутка/отпускание). Меню не закрывает. */
  const clearPending = useCallback((): void => {
    if (timer.current !== null) window.clearTimeout(timer.current);
    timer.current = null;
    press.current = null;
  }, []);
  useEffect(() => clearPending, [clearPending]);

  const open = useCallback(
    (element: HTMLElement): void => {
      clearPending();
      setAnchor(element);
    },
    [clearPending],
  );

  const close = useCallback((): void => {
    clearPending();
    setAnchor(null);
  }, [clearPending]);
  const targetProps: ContextTargetProps = {
    tabIndex: 0,
    "aria-haspopup": "menu",
    "aria-expanded": anchor !== null,
    onContextMenu: (event) => {
      if (isInteractive(event.target)) return;
      event.preventDefault();
      open(event.currentTarget);
    },
    onPointerDown: (event) => {
      if (isInteractive(event.target)) return;
      // Правая кнопка мыши приходит событием contextmenu, а не таймером.
      if (event.pointerType === "mouse" && event.button !== 0) return;
      if (timer.current !== null) window.clearTimeout(timer.current);
      press.current = { x: event.clientX, y: event.clientY };
      const element = event.currentTarget;
      timer.current = window.setTimeout(() => {
        timer.current = null;
        press.current = null;
        vibrate();
        setAnchor(element);
      }, LONG_PRESS_MS);
    },
    onPointerMove: (event) => {
      const start = press.current;
      if (start === null) return;
      if (Math.hypot(event.clientX - start.x, event.clientY - start.y) > LONG_PRESS_SLOP_PX) {
        clearPending();
      }
    },
    onPointerUp: () => clearPending(),
    onPointerCancel: () => clearPending(),
  };

  return { anchor, close, targetProps };
}
