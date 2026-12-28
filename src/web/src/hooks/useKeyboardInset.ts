// Клавиатура телефона и липкая полоса задачи: почему страница ездит при наборе и как это снять.
//
// ЗАМЕР 31.10.2026 (живая проверка владельца, 360×800, Edge, сессия с лентой):
//   старт                     scrollY 152, последняя запись top 498, полоса 196, окно 800
//   поле в фокусе             scrollY 152   — фокус сам по себе НИЧЕГО не двигает
//   окно 800 → 500 («клавиатура») scrollY 152 — и уменьшение окна само по себе тоже
//   после первого нажатия клавиши  scrollY 452, последняя запись top 198  ← сдвиг +300
//   300 px — ровно высота «клавиатуры» (800−500).
// Причина названа: браузер прокручивает страницу к каретке, когда визуальный вьюпорт (то, что видно
// над клавиатурой) становится ниже, а поле — липкое `bottom: 0` от LAYOUT-вьюпорта, то есть уезжает
// под клавиатуру. Автоскролл S1 тут не при чём (набор не меняет ни ленту, ни её длину), и поле не
// растёт (textarea фиксированной высоты, текст скроллится внутри).
//
// ЧТО ДЕЛАЕМ: (1) поднимаем полосу на величину клавиатуры (`--dp-keyboard-inset`) — поле остаётся
// видимым над ней; (2) если браузер всё равно дёрнул прокрутку из-за ввода, возвращаем её на место
// (якорь — позиция до ввода). Второе ограничено 200 мс после ввода, чтобы не спорить с человеком,
// который сам листает ленту.
//
// DEF-311 (15.12): якорь — позиция до ввода ПРИ ТОЙ ЖЕ клавиатуре. Смена врезки после фокуса
// (клавиатура открылась/закрылась) законно двигает страницу через DEF-297; возврат к старому
// якорю на первом символе давал дрейф ленты без роста композера. Тогда якорь перебазируется.
//
// DEF-314 (15.12, живая находка владельца): фокус/клавиатура при чтении ВЫШЕ низа тоже двигали
// ленту. Нативный scroll-into-view телефона (кадр: +185 px плавно при подъёме клавиатуры) никто не
// возвращал, а возврат к якорю фокуса на вводе, наоборот, уводил к низу после того, как человек сам
// прокрутил вверх при открытой клавиатуре. Теперь с лентой (`stick`): ввод не скроллит вовсе; выше
// низа — сторож позиции чтения на фокусе/клавиатуре (отменяется своим touchmove/wheel), у низа —
// прежнее поведение DEF-311 (якорь фокуса). Без ленты («Новая задача») — тот же якорь.

import { useEffect, type RefObject } from "react";
import { bottomReservePx } from "../config";
import { bottomInset } from "./useVisualViewportInset";

/** Насколько сдвиг считается «дёрганьем», а не намеренной прокруткой. */
const JUMP_PX = 4;

/** Сколько ждём прокрутку браузера после ввода, прежде чем вернуть своё место. */
const RESTORE_MS = 200;

/** Досев сторожа позиции чтения после фокуса/подъёма клавиатуры (DEF-314): нативный
 *  scroll-into-view на телефоне идёт ~84 мс, клавиатура — сотни мс; за этот срок сторож успевает. */
const HOLD_DELAYS = [80, 160, 240, 320, 480, 700] as const;

/** Сдвиг пальца, с которого касание считается прокруткой, а не дребезгом тапа (DEF-314). */
const TOUCH_SCROLL_PX = 8;

/**
 * DEF-329: цель возврата якоря фокуса у низа, когда композер вырос. Запас снизу
 * (`--dp-bottom-reserve`) — часть высоты страницы: его рост на `delta` уводит низ вниз на ту же
 * величину, и возврат к СТАРОМУ якорю отменял бы пин растущей ленты (замер: перекрытие 76 px).
 * Уменьшение запаса цель не двигает: страница сама укорачивается, браузер подтягивает прокрутку.
 */
export function anchorWithGrowth(
  anchor: number,
  reserveAtAnchor: number,
  reserveNow: number,
): number {
  return anchor + Math.max(0, reserveNow - reserveAtAnchor);
}

/**
 * Держит полосу над клавиатурой и не даёт браузеру увести ленту при наборе.
 * `fieldRef` — поле задачи: якорь прокрутки ставится на фокус, проверяется после ввода.
 */
export function useKeyboardInset(
  fieldRef: RefObject<HTMLTextAreaElement | null>,
  /** Экран с лентой (`SessionScreen`): прокруткой владеет лента, только пока `stick.current`.
   *  Не передан («Новая задача») — хук возвращает якорь фокуса на вводе, как раньше. */
  stick?: RefObject<boolean>,
): void {
  // (1) Величина клавиатуры → CSS-переменная. Нет `visualViewport` — нет и клавиатуры в расчёте.
  useEffect(() => {
    const viewport = window.visualViewport;
    if (viewport === null || viewport === undefined) return;

    // ВРЕЗКА — ТОЛЬКО КЛАВИАТУРА (t14): `bottomInset()` отдаёт 0 на адресную строку, иначе при
    // каждой прокрутке ленты (`visualViewport.scroll`/`resize` с промежуточными высотами) поле
    // отрывалось бы от низа и пристыковывалось обратно после отпускания пальца.
    const root = document.documentElement;
    const apply = () => {
      root.style.setProperty("--dp-keyboard-inset", `${bottomInset()}px`);
    };

    /**
     * DEF-324: верх ВИДИМОЙ области. Клавиатура панорамирует visualViewport внутрь layout-вьюпорта
     * (`offsetTop`), и липкая шапка с `top: 0` остаётся у layout-верха — выше видимого. Шапка читает
     * `--dp-vv-top` (см. `.dp-head-session` в app.css); значение — offsetTop, целое, не меньше нуля.
     *
     * DEF-358 (находка владельца 28.12): при отмотке к самому верху rubber-band на миг сдвигает
     * видимую область (`offsetTop` > 0), клавиатуры нет — шапка уезжала вниз, над ней чёрный зазор.
     * Поэтому offsetTop — ТОЛЬКО подлинная панорама: настоящая клавиатура (та же мера и порог
     * 200 px, что у врезки t14, — `bottomInset()`) либо щипок (`scale` > 1), где сдвиг видимой
     * области — намеренная панорама. Без них — 0px: шапка у верха страницы.
     */
    const applyTop = () => {
      const panned = bottomInset() > 0 || viewport.scale > 1;
      const top = panned ? Math.max(0, Math.round(viewport.offsetTop ?? 0)) : 0;
      const value = `${top}px`;
      if (root.style.getPropertyValue("--dp-vv-top") !== value) {
        root.style.setProperty("--dp-vv-top", value);
      }
    };

    apply();
    applyTop();
    // Врезку клавиатуры слушаем ТОЛЬКО по `resize` (t14: `scroll` вьюпорта — это прокрутка ленты).
    // Верх видимой области (`offsetTop`) меняет и `scroll` (панорама DEF-302): его слушаем тоже,
    // но он пишет ТОЛЬКО `--dp-vv-top`, врезку не трогает.
    viewport.addEventListener("resize", apply);
    viewport.addEventListener("resize", applyTop);
    viewport.addEventListener("scroll", applyTop);
    return () => {
      viewport.removeEventListener("resize", apply);
      viewport.removeEventListener("resize", applyTop);
      viewport.removeEventListener("scroll", applyTop);
      root.style.removeProperty("--dp-keyboard-inset");
      root.style.removeProperty("--dp-vv-top");
    };
  }, []);

  // (2a) БЕЗ ЛЕНТЫ («Новая задача» и прочие формы): прежний возврат к якорю фокуса на вводе.
  // С экраном, который сам держит низ (`stick`), эта ветка не работает — см. (2b).
  useEffect(() => {
    if (stick !== undefined) return;
    const field = fieldRef.current;
    if (field === null) return;

    let anchor: number | null = null;
    /** Врезка клавиатуры в миг якоря: если она сменилась, якорь уже не «место до ввода» (DEF-311). */
    let anchorInset = 0;
    let timer = 0;

    const remember = () => {
      anchor = window.scrollY;
      anchorInset = bottomInset();
    };

    const restore = (target: number) => {
      if (Math.abs(window.scrollY - target) > JUMP_PX) window.scrollTo(0, target);
    };

    const onInput = () => {
      // DEF-311 (замечание №3 владельца 15.12): клавиатура открылась/закрылась ПОСЛЕ фокуса —
      // страница законно сдвинулась вместе с врезкой (DEF-297 держит живой конец). Старый якорь
      // уже не «место до ввода»: возврат к нему на первом же символе уводил ленту вниз даже без
      // роста композера. Перебазируемся на текущую позицию и дальше стережём уже её.
      const inset = bottomInset();
      if (anchor === null || inset !== anchorInset) {
        anchor = window.scrollY;
        anchorInset = inset;
        return;
      }
      const target = anchor;
      // Браузер прокручивает и синхронно, и кадром позже — проверяем оба раза.
      requestAnimationFrame(() => restore(target));
      window.clearTimeout(timer);
      timer = window.setTimeout(() => restore(target), RESTORE_MS);
    };

    field.addEventListener("focus", remember);
    field.addEventListener("input", onInput);
    return () => {
      field.removeEventListener("focus", remember);
      field.removeEventListener("input", onInput);
      window.clearTimeout(timer);
    };
  }, [fieldRef, stick]);

  // (2b) ЭКРАН С ЛЕНТОЙ (DEF-314): прокруткой владеет лента (`SessionScreen`, `stick` — «человек у низа»).
  //   • ВЫШЕ низа (stick=false): фокус/клавиатура/ввод не двигают страницу. Нативный scroll-into-view
  //     фокуса на телефоне (замер владельца: +185 px плавно при подъёме клавиатуры) возвращается к
  //     позиции, снятой на фокусе; ввод сам по себе не скроллит.
  //   • У низа (stick=true): прежнее поведение DEF-311 (якорь фокуса, перебазирование при смене врезки).
  //   • Своя прокрутка человека (touchmove/wheel) отменяет сторож — не спорим с чтением.
  useEffect(() => {
    if (stick === undefined) return;
    const field = fieldRef.current;
    if (field === null) return;

    let anchor: number | null = null;
    /** Врезка клавиатуры в миг якоря (DEF-311) — для ветки «у низа, прежнее поведение» */
    let anchorInset = 0;
    /** DEF-329: запас снизу в миг якоря — по его росту видно, что композер вырос и низ уехал. */
    let anchorReserve = 0;
    let holding = false;
    let userMoved = false;
    let holdTimers: number[] = [];
    let bottomTimer = 0;

    const clearHold = () => {
      for (const item of holdTimers) window.clearTimeout(item);
      holdTimers = [];
    };
    const stopHold = () => {
      clearHold();
      holding = false;
      anchor = null;
    };
    // Своя прокрутка человека: тап (даже с дребезгом < 8 px) сторож не отменяет; жест прокрутки — да.
    let touchStart: { x: number; y: number } | null = null;
    const markUser = () => {
      userMoved = true;
      stopHold();
    };
    const onTouchStart = (event: TouchEvent) => {
      const point = event.touches[0];
      touchStart = point === undefined ? null : { x: point.clientX, y: point.clientY };
    };
    const onTouchMove = (event: TouchEvent) => {
      const point = event.touches[0];
      if (point === undefined || touchStart === null) return;
      if (
        Math.hypot(point.clientX - touchStart.x, point.clientY - touchStart.y) > TOUCH_SCROLL_PX
      ) {
        markUser();
      }
    };
    const onTouchEnd = () => {
      touchStart = null;
    };
    const restore = (target: number) => {
      if (Math.abs(window.scrollY - target) > JUMP_PX) window.scrollTo(0, target);
    };
    const holdRestore = () => {
      if (!holding || userMoved || anchor === null) return;
      restore(anchor);
    };
    const scheduleHold = () => {
      if (!holding) return;
      clearHold();
      holdRestore();
      for (const delay of HOLD_DELAYS) holdTimers.push(window.setTimeout(holdRestore, delay));
    };
    const onFocus = () => {
      userMoved = false;
      stopHold();
      anchor = window.scrollY;
      anchorInset = bottomInset();
      anchorReserve = bottomReservePx();
      // Читает выше низа — стережём позицию, пока поднимается клавиатура: нативный
      // scroll-into-view фокуса на телефоне уводил ленту вниз (DEF-314, замер +185 px).
      if (!stick.current) {
        holding = true;
        scheduleHold();
      }
    };
    const onInput = () => {
      // Выше низа ввод НЕ двигает ленту (DEF-314): ни к якорю фокуса, ни к низу.
      if (!stick.current) return;
      // У низа — прежнее поведение DEF-311 (якорь фокуса; смена врезки — перебазирование).
      const inset = bottomInset();
      if (anchor === null || inset !== anchorInset) {
        anchor = window.scrollY;
        anchorInset = inset;
        anchorReserve = bottomReservePx();
        return;
      }
      // DEF-329: цель считается В МИГ ПРОВЕРКИ (а не ввода): рост композера пишется кадром через
      // `useBottomReserve` уже после `input`. Возврат к старому якорю отменял бы пин растущей ленты
      // и оставлял последнее сообщение под композером (замер владельца — 76 px перекрытия).
      const restoreNow = () => {
        if (anchor === null) return;
        restore(anchorWithGrowth(anchor, anchorReserve, bottomReservePx()));
      };
      window.requestAnimationFrame(restoreNow);
      window.clearTimeout(bottomTimer);
      bottomTimer = window.setTimeout(restoreNow, RESTORE_MS);
    };
    const onViewportResize = () => {
      // Клавиатура поднимается уже после фокуса — продлеваем сторож позиции чтения.
      if (holding) scheduleHold();
    };
    const onBlur = () => stopHold();

    field.addEventListener("focus", onFocus);
    field.addEventListener("input", onInput);
    field.addEventListener("blur", onBlur);
    window.visualViewport?.addEventListener("resize", onViewportResize);
    window.addEventListener("touchstart", onTouchStart, { passive: true });
    window.addEventListener("touchmove", onTouchMove, { passive: true });
    window.addEventListener("touchend", onTouchEnd, { passive: true });
    window.addEventListener("touchcancel", onTouchEnd, { passive: true });
    window.addEventListener("wheel", markUser, { passive: true });
    return () => {
      field.removeEventListener("focus", onFocus);
      field.removeEventListener("input", onInput);
      field.removeEventListener("blur", onBlur);
      window.visualViewport?.removeEventListener("resize", onViewportResize);
      window.removeEventListener("touchstart", onTouchStart);
      window.removeEventListener("touchmove", onTouchMove);
      window.removeEventListener("touchend", onTouchEnd);
      window.removeEventListener("touchcancel", onTouchEnd);
      window.removeEventListener("wheel", markUser);
      clearHold();
      window.clearTimeout(bottomTimer);
    };
  }, [fieldRef, stick]);
}
