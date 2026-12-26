// ЖИВОЙ ЗНАЧОК СОЕДИНЕНИЯ (DEF-309, макет владельца 15.12.2026 `icon-states.html`).
//
// Один значок в шапке (список и сессия). Четыре состояния: зелёная галочка / янтарный «!» /
// красный слэш / пульс PROBING. Тап — лёгкий popover БЕЗ grabber: текст по состоянию и
// время последнего соединения. Никаких кнопок «Повторить» — переподключение делает heartbeat.
//
// Состояние читается ТОЛЬКО из единого `useConnection()`: своих onLine-слушателей и таймеров
// у значка нет. Вид и слова — ровно из утверждённого макета, не «по вкусу».

import { useCallback, useEffect, useId, useRef, useState } from "react";
import type { Lang } from "../boot";
import type { T } from "../words";
import { connectionCopy } from "../connection/connectionCopy";
import { useConnection } from "../connection/useConnection";
import { anchorUsable } from "../view/anchor";
import { IconConnAlert, IconConnCheck, IconConnMonitor, IconConnSlash } from "./icons";

type PopoverPosition = { left: number; top: number };

export function ConnectionBadge({ t, lang }: { t: T; lang: Lang }) {
  const snapshot = useConnection();
  const copy = connectionCopy(snapshot, t, lang);
  const [open, setOpen] = useState(false);
  const [position, setPosition] = useState<PopoverPosition | null>(null);
  const wrap = useRef<HTMLDivElement | null>(null);
  const button = useRef<HTMLButtonElement | null>(null);
  const popId = useId();

  // Лёгкий popover: не лист и не шторка. Ставим его под кнопкой, но так, чтобы он не вылез
  // за экран (в шапке списка значок стоит не у самого края — правое выравнивание дало бы минус).
  // Лёгкий popover: не лист и не шторка. Где браузер умеет anchor positioning — панель
  // привязана к значку CSS-якорём (`anchor-on`, app.css) и JS-кламп не нужен. Запасной путь —
  // прежний: под кнопкой, но не за экраном (в шапке списка значок стоит не у самого края).
  const anchored = anchorUsable();
  const place = useCallback(() => {
    if (anchored) return;
    const node = button.current;
    if (node === null) return;
    const rect = node.getBoundingClientRect();
    const width = Math.min(300, Math.max(0, window.innerWidth - 32));
    const left = Math.max(16, Math.min(rect.right - width, window.innerWidth - width - 16));
    setPosition({ left, top: rect.bottom + 4 });
  }, [anchored]);

  useEffect(() => {
    if (!open) return;
    const onKey = (event: KeyboardEvent): void => {
      if (event.key !== "Escape") return;
      setOpen(false);
      button.current?.focus();
    };
    const onPointer = (event: PointerEvent): void => {
      if (wrap.current === null) return;
      if (event.target instanceof Node && !wrap.current.contains(event.target)) setOpen(false);
    };
    const onResize = (): void => place();
    const onScroll = (): void => place();
    window.addEventListener("keydown", onKey);
    document.addEventListener("pointerdown", onPointer);
    window.addEventListener("resize", onResize);
    window.addEventListener("scroll", onScroll, true);
    return () => {
      window.removeEventListener("keydown", onKey);
      document.removeEventListener("pointerdown", onPointer);
      window.removeEventListener("resize", onResize);
      window.removeEventListener("scroll", onScroll, true);
    };
  }, [open, place]);

  const toggle = (): void => {
    if (open) {
      setOpen(false);
      return;
    }
    if (!anchored) place();
    setOpen(true);
  };

  const badge =
    copy.tone === "on" ? (
      <IconConnCheck />
    ) : copy.tone === "lost" ? (
      <IconConnAlert />
    ) : copy.tone === "off" ? (
      <IconConnSlash />
    ) : null;

  return (
    <div className="conn-wrap" ref={wrap}>
      <button
        type="button"
        ref={button}
        className={`conn conn--${copy.tone}${anchored ? " anchor-on" : ""}`}
        aria-label={t(copy.aria)}
        aria-haspopup="dialog"
        aria-expanded={open}
        aria-controls={open ? popId : undefined}
        onClick={toggle}
      >
        <IconConnMonitor />
        {badge !== null ? (
          <span className="conn-badge" aria-hidden="true">
            {badge}
          </span>
        ) : null}
      </button>
      {open && (anchored || position !== null) ? (
        <div
          id={popId}
          className={`conn-pop pop-${copy.tone}${anchored ? " anchor-on" : ""}`}
          role="dialog"
          aria-label={t(copy.aria)}
          style={
            anchored
              ? undefined
              : { left: `${position?.left ?? 0}px`, top: `${position?.top ?? 0}px` }
          }
        >
          <div className="conn-pop-head">
            {copy.tone === "on" ? (
              <IconConnCheck />
            ) : copy.tone === "lost" ? (
              <IconConnAlert />
            ) : copy.tone === "off" ? (
              <IconConnSlash />
            ) : (
              <IconConnMonitor />
            )}
            <span className="conn-pop-title">{t(copy.title)}</span>
          </div>
          <div className="conn-pop-body">{t(copy.body)}</div>
          {copy.metaLabel !== null ? (
            <div className="conn-pop-meta">
              <span>{t(copy.metaLabel)}</span>
              <b>{copy.meta}</b>
            </div>
          ) : null}
        </div>
      ) : null}
    </div>
  );
}
