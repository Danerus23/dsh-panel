// ВИДИМАЯ ОБЛАСТЬ (visualViewport) ДЛЯ ОРГАНОВ, ПРИБИТЫХ К НИЗУ: шар и пара «вверх/вниз».
//
// Находка 5 приёмки 11.11.2026: шар был прибит к LAYOUT-вьюпорту, а адресная строка на телефоне
// меняет видимую область — шар «сдвигался» относительно края экрана. R2 до этого убрал дрожание
// тем, что пересчитывал вьюпорт только при смене ширины; здесь механизм другой (D1 §3.2):
//
//   * величина `--dp-vv-inset` — на сколько ПОДНЯТЬ прибитые к низу органы, чтобы они встали у
//     ВИДИМОГО низа: высота клавиатуры МИНУС `vv.offsetTop` (DEF-302). Видимая область может
//     быть сдвинута вниз внутри layout-вьюпорта (offsetTop): тогда её низ — `offsetTop + height`,
//     и `position: fixed` (он считается от layout-вьюпорта) обязан подняться на
//     `layoutHeight − offsetTop − height`, иначе композер отрывается от клавиатуры, а страница
//     резервирует лишнее и под лентой остаётся пустота;
//     ⚠️ DEF-270: `innerHeight` здесь НЕЛЬЗЯ — в установленном приложении (WebAPK, viewport-fit=cover)
//     он включает системную полосу снизу, а visualViewport — нет: разница «полоса» (≈100–130 px)
//     выглядела как клавиатура и стек уезжал вверх, оставляя зазор над системной полосой.
//     `clientHeight` считается от того же layout-вьюпорта, что и vv, поэтому системная полоса
//     в него не входит и подъёма не даёт.
//   * `--dp-vv-kb` — ВЫСОТА клавиатуры (без offsetTop): по ней считаются потолки высоты
//     (`.dp-bottom`, карточка вопроса) — им нужна высота видимой области, а не её сдвиг;
//   * пересчёт по `vv.resize`, фокусу/расфокусу поля (досев DEF-288), `vv.scroll` и повороту;
//   * DEF-297 (вердикт владельца 14.12): подъём/опускание врезки при смене КЛАВИАТУРЫ — своя
//     кривая 250–350 мс (здесь 300 мс, ease-out cubic) от первого события vv. Покадрово следовать
//     за кривой ОС в вебе невозможно: ОС не отдаёт промежуточные кадры клавиатуры, только редкие
//     resize; поэтому ведём rAF-анимацию к цели и прерываем её новым значением (стартуем с текущего
//     показанного, а не с нуля). `prefers-reduced-motion: reduce` — сразу цель;
//   * DEF-302: смена только `vv.offsetTop` (панорамирование видимой области при прокрутке чата с
//     открытой клавиатурой) применяется СРАЗУ, без 300-мс кривой: композер приклеен к клавиатуре
//     кадр в кадр, а не догоняет её;
//   * переменная пишется только если число изменилось хотя бы на 1 px (`Math.round`):
//     подпиксельное «дыхание» не двигает органы;
//   * нет `visualViewport` вовсе — переменная = 0px, поведение прежнее (layout-вьюпорт).

import { useEffect } from "react";

/** Имя переменной — одно на все органы, которые держатся за видимый низ (D1 §3.2). */
export const VV_INSET_VAR = "--dp-vv-inset";
/** DEF-302: высота клавиатуры без сдвига видимой области — для потолков высоты (см. app.css). */
export const VV_KB_VAR = "--dp-vv-kb";
/**
 * DEF-297: событие «врезка изменилась» (detail = целое число px). Шлётся на каждом кадре
 * анимации и на конечной записи — лента держит низ кадр в кадр, не дожидаясь ResizeObserver
 * (его уведомления привязаны к rendering step и под нагрузкой приходят пачками).
 */
export const VV_INSET_EVENT = "dp:vv-inset";
/**
 * Признак «клавиатура поднята» на корне документа (R6). Порог, а не «больше нуля»: адресная строка
 * тоже даёт врезку, но маленькую (десятки px), а клавиатура — сотни. По этому признаку карточка
 * вопроса уступает шапку телу, чтобы поле своего ответа было видно ЦЕЛИКОМ (см. `app.css`).
 */
export const KEYBOARD_ATTR = "data-keyboard";
// DEF-270: порог поднят с 120 до 200 px: системная полоса снизу на телефонах бывает 107–130 px,
// а настоящая клавиатура — 250–350 px. Прежние 120 принимали полосу за клавиатуру и поднимали стек.
const KEYBOARD_MIN_PX = 200;

/**
 * DEF-297: длительность своей кривой подъёма/спуска врезки. Норма — 250–350 мс (Material 3
 * medium-диапазон); 300 мс — середина. Кривая — ease-out cubic `1 − (1 − t)³`: быстрый отклик
 * на первом кадре и мягкая посадка в цель (по духу standard/emphasized, но своя, не ОС).
 */
export const VV_LIFT_MS = 300;

/**
 * Через сколько ещё раз пересчитать врезку после фокуса/расфокуса поля (DEF-288).
 * Клавиатура в WebAPK поднимается не одним событием: сначала меняется видимая/ layout-высота,
 * потом дописываются системные вставки. Один пересчёт на кадр может попасть в промежуток между
 * ними; три досева покрывают крайние замеры (50/250/600 мс) — число — только если оно изменилось.
 */
const SETTLE_DELAYS_MS = [50, 250, 600] as const;

/** Величина «низа под видимой областью» = ВЫСОТА клавиатуры (без offsetTop), px; 0 без vv. */
export function visualViewportInset(): number {
  const viewport = window.visualViewport;
  if (viewport === null || viewport === undefined) return 0;
  // DEF-270: clientHeight (layout-вьюпорт), а не innerHeight: в standalone innerHeight включает
  // системную полосу снизу, а visualViewport — нет, и разница выглядела как клавиатура.
  // В jsdom clientHeight = 0 — там высота берётся из innerHeight (так идут юнит-тесты).
  const layoutHeight = document.documentElement.clientHeight || window.innerHeight;
  // DEF-270/273: только ВЫСОТА видимой области. Сдвиг (`offsetTop`) учитывается отдельно — в
  // `useVisualViewportInset` (DEF-302), а не в этой «высоте клавиатуры»: порог, досев и потолки
  // высоты должны видеть именно клавиатуру, а не панорамирование.
  return Math.max(0, Math.round(layoutHeight - viewport.height));
}

/**
 * ВРЕЗКА СНИЗУ ДЛЯ ОРГАНОВ = ТОЛЬКО КЛАВИАТУРА (t14: замечание владельца 15.11.2026 — «нижняя
 * панель отрывается от низа при прокрутке ленты»).
 *
 * `visualViewportInset()` отдаёт и АДРЕСНУЮ СТРОКУ (десятки px): при прокрутке ленты Chrome
 * прячет/показывает её и шлёт `resize`/`scroll` с ПРОМЕЖУТОЧНЫМИ высотами. Отдай такую врезку
 * органам — и фиксированный низ уезжает вверх на её величину, а когда палец отпущен (переход
 * кончился) — возвращается: ровно жалоба владельца. `position: fixed` и так прижат к видимому низу:
 * браузер учитывает свою панель сам, а JS поднимает органы только под КЛАВИАТУРУ.
 * Порог — тот же, что у признака клавиатуры (`KEYBOARD_MIN_PX`): адресная строка в него не влезает.
 */
export function bottomInset(): number {
  const inset = visualViewportInset();
  return inset >= KEYBOARD_MIN_PX ? inset : 0;
}

/**
 * Держит `--dp-vv-inset` на корне документа, пока экран смонтирован; за собой убирает.
 * Вызывать на экране, где живут пара и шар (`SessionScreen`).
 */
export function useVisualViewportInset(): void {
  useEffect(() => {
    const viewport = window.visualViewport;
    const root = document.documentElement;

    // ── DEF-297/302: показ врезки — rAF-анимация смены КЛАВИАТУРЫ, сдвиг видимой области — сразу ──
    /** Что сейчас реально стоит в `--dp-vv-inset` (эффективный подъём от layout-низа, px). */
    let shown = 0;
    /** Куда идёт анимация (или где она уже остановилась) — эффективный подъём, px. */
    let target = 0;
    /** Откуда стартовал текущий отрезок кривой. */
    let from = 0;
    let startedAt = 0;
    let frame = 0;
    /** Страховка конца: доводит до цели в срок, даже если кадры rAF замерли (фон/нагрузка). */
    let timer = 0;
    /** Прежняя ВЫСОТА клавиатуры: по её смене отличаем «клавиатура» от «сдвиг видимой области». */
    let lastRaw = -1;

    const writeKeyboard = (raw: number): void => {
      const keyboard = raw >= KEYBOARD_MIN_PX ? "on" : "off";
      if (root.getAttribute(KEYBOARD_ATTR) !== keyboard) {
        root.setAttribute(KEYBOARD_ATTR, keyboard);
      }
      // Потолки высоты (стек, карточка вопроса) считаются от ВЫСОТЫ видимой области, а не от
      // её сдвига: им нужен --dp-vv-kb = высота клавиатуры (DEF-302).
      const kb = `${raw >= KEYBOARD_MIN_PX ? raw : 0}px`;
      if (root.style.getPropertyValue(VV_KB_VAR) !== kb) root.style.setProperty(VV_KB_VAR, kb);
    };
    const writeInset = (value: number): void => {
      const next = `${value}px`;
      if (root.style.getPropertyValue(VV_INSET_VAR) !== next) {
        root.style.setProperty(VV_INSET_VAR, next);
        window.dispatchEvent(new CustomEvent<number>(VV_INSET_EVENT, { detail: value }));
      }
    };
    const clearAnimation = (): void => {
      if (frame !== 0) {
        window.cancelAnimationFrame(frame);
        frame = 0;
      }
      if (timer !== 0) {
        window.clearTimeout(timer);
        timer = 0;
      }
    };
    const finish = (): void => {
      clearAnimation();
      shown = target;
      writeInset(shown);
    };
    const reducedMotion = (): boolean =>
      typeof window.matchMedia === "function" &&
      window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    /**
     * Кадр кривой: `from → target` за VV_LIFT_MS, ease-out cubic. Значение округляется до px;
     * как только округление совпало с целью — кривая заканчивается досрочно (визуально цель уже
     * достигнута; на 300 px это ~264 мс из номинальных 300 — внутри нормы 250–350).
     */
    const step = (): void => {
      frame = 0;
      const t = Math.min(1, (performance.now() - startedAt) / VV_LIFT_MS);
      if (t >= 1) {
        finish();
        return;
      }
      const eased = 1 - Math.pow(1 - t, 3);
      const next = Math.round(from + (target - from) * eased);
      if (next === target) {
        finish();
        return;
      }
      shown = next;
      writeInset(shown);
      frame = window.requestAnimationFrame(step);
    };
    /**
     * Новая цель при СМЕНЕ КЛАВИАТУРЫ: число врезки едет своей кривой. Новое событие в полёте —
     * её прерывает: старт от ТЕКУЩЕГО показанного значения (без скачка к старой/новой цели).
     */
    const animateTo = (next: number): void => {
      target = next;
      clearAnimation();
      if (shown === target || reducedMotion()) {
        shown = target;
        writeInset(shown);
        return;
      }
      from = shown;
      startedAt = performance.now();
      frame = window.requestAnimationFrame(step);
      timer = window.setTimeout(finish, VV_LIFT_MS);
    };
    /** Сдвиг видимой области (offsetTop) в layout-пикселях: только при поднятой клавиатуре. */
    const panPx = (raw: number): number => {
      if (raw < KEYBOARD_MIN_PX || viewport === null || viewport === undefined) return 0;
      const pan = Math.round(viewport.offsetTop);
      return Math.max(0, Math.min(raw, Number.isFinite(pan) ? pan : 0));
    };
    /**
     * Пересчёт: `--dp-vv-inset` = высота клавиатуры − сдвиг видимой области (DEF-302).
     * Смена высоты (клавиатура) → кривая DEF-297; смена только сдвига (прокрутка чата) → СРАЗУ,
     * иначе композер отставал бы от клавиатуры на время кривой.
     */
    const schedule = (): void => {
      const raw = visualViewportInset();
      const kb = raw >= KEYBOARD_MIN_PX ? raw : 0;
      const next = Math.max(0, kb - panPx(raw));
      writeKeyboard(raw);
      const keyboardChanged = raw !== lastRaw;
      lastRaw = raw;
      // Та же цель: идущую кривую не трогаем (досев 50/250/600 и повторный resize — не повод
      // начинать заново); остановленную — тоже, если число уже совпало.
      if (next === target && (frame !== 0 || timer !== 0 || shown === next)) return;
      if (!keyboardChanged) {
        // Высота клавиатуры та же, изменился только offsetTop (панорамирование при прокрутке):
        // приклеиваем композер к видимому низу немедленно.
        target = next;
        clearAnimation();
        shown = target;
        writeInset(shown);
        return;
      }
      animateTo(next);
    };

    // DEF-288 (живая приёмка 13.12 ~22:39): в WebAPK клавиатура может подняться БЕЗ события
    // `visualViewport.resize` — или событие приходит раньше, чем layout-вьюпорт досчитал новую
    // высоту, и застывшая врезка оставляет стек там, где начался ввод (середина экрана), с
    // зазором до клавиатуры. Пересчитываем и по фокусу/расфокусу поля, и «досеиваем» несколько раз
    // после него; формула не меняется (только высота, DEF-273), поэтому "дребезга" R2 нет.
    const settleTimers: number[] = [];
    const settle = (): void => {
      for (const settleTimer of settleTimers) window.clearTimeout(settleTimer);
      settleTimers.length = 0;

      for (const delay of SETTLE_DELAYS_MS) {
        settleTimers.push(window.setTimeout(schedule, delay));
      }
    };

    // Старт — БЕЗ анимации: экран монтируется уже в текущей геометрии (клавиатура могла быть
    // поднята до входа в сессию); кривая — только на изменение.
    const initialRaw = visualViewportInset();
    const initialKb = initialRaw >= KEYBOARD_MIN_PX ? initialRaw : 0;
    shown = Math.max(0, initialKb - panPx(initialRaw));
    target = shown;
    lastRaw = initialRaw;
    writeKeyboard(initialRaw);
    writeInset(shown);

    viewport?.addEventListener("resize", schedule);
    // Панорамирование видимой области (DEF-302): offsetTop меняется при прокрутке чата с открытой
    // клавиатурой — пересчёт по scroll приклеивает композер к видимому низу (сразу, без кривой).
    viewport?.addEventListener("scroll", schedule);
    window.addEventListener("orientationchange", schedule);
    window.addEventListener("resize", schedule);
    window.addEventListener("focusin", settle, true);
    window.addEventListener("focusout", settle, true);
    return () => {
      viewport?.removeEventListener("resize", schedule);
      viewport?.removeEventListener("scroll", schedule);
      window.removeEventListener("orientationchange", schedule);
      window.removeEventListener("resize", schedule);
      window.removeEventListener("focusin", settle, true);
      window.removeEventListener("focusout", settle, true);
      for (const settleTimer of settleTimers) window.clearTimeout(settleTimer);
      clearAnimation();
      root.style.removeProperty(VV_INSET_VAR);
      root.style.removeProperty(VV_KB_VAR);
      root.removeAttribute(KEYBOARD_ATTR);
    };
  }, []);
}
