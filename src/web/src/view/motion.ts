// ДВИЖЕНИЕ МОБИЛЬНОГО СЛОЯ — по правилу D4 (`_team\fixes\d4-vid.md`).
//
// Одна кривая и ДВА числа на весь пульт: смена экрана — 200 мс, проявление/исчезновение
// органа — 150 мс. Три пути браузера и всегда в этом порядке:
//   1) `prefers-reduced-motion: reduce` — мгновенно, API НЕ вызываем;
//   2) `document.startViewTransition` есть — переход через API (экран ОДНОЙ поверхностью,
//      у шапки/зацепа/листа/ленты нет своих `view-transition-name`);
//   3) API нет — запасной CSS: входящий экран проявляется и сдвигается на 8 px, 150 мс.
//
// Чего здесь НЕТ и не будет: ожидания `finished` (фокус и прокрутка встают в том же обновлении
// DOM), движения прокрутки/якоря/зацепа, записей истории (их делает вызывающий код ровно как раньше).
//
// Самоограничение (D4 §5 п. 5): если первый переход измеренно длился больше 400 мс, в этой
// сессии API больше не используем — медленное устройство превращает 200 мс в дёрганый кадр.

import { flushSync } from "react-dom";

/** Кривая набора для появления слоя (`.css:15973`) — одна на весь мобильный слой. */
export const MOTION_EASE = "cubic-bezier(0.215, 0.61, 0.355, 1)";
/** Смена экрана, мс. */
export const SCREEN_MS = 200;
/** Появление/исчезновение органа, мс. */
export const FADE_MS = 150;
/** Сдвиг экрана по иерархии «вперёд/назад», px (API-путь). */
export const SCREEN_SHIFT_PX = 16;
/** Сдвиг входящего экрана в запасном пути, px. */
export const FALLBACK_SHIFT_PX = 8;
/** Потолок: переход длиннее — API в этой сессии больше не используем. */
export const API_BUDGET_MS = 400;

export type NavDirection = "forward" | "back";
export type MotionPath = "reduce" | "api" | "fallback";

type ViewTransitionLike = { finished: Promise<void> };
type DocumentWithTransitions = Document & {
  startViewTransition?: (callback: () => void) => ViewTransitionLike;
};

let apiSpent = false;

/** Путь перехода. `reduce` — всегда первый и единственный ответ на «уменьшить движение». */
export function motionPath(reduce: boolean, hasApi: boolean, spent = apiSpent): MotionPath {
  if (reduce) return "reduce";
  return hasApi && !spent ? "api" : "fallback";
}

/** «Потолок API исчерпан» — чистое правило, отдельно от часов и DOM (его и проверяет юнит). */
export function budgetSpent(measuredMs: number): boolean {
  return measuredMs > API_BUDGET_MS;
}

/** Записать замер перехода: длиннее потолка — API в этой сессии выключается навсегда. */
export function noteTransition(measuredMs: number): void {
  if (budgetSpent(measuredMs)) apiSpent = true;
}

/** Исчерпан ли бюджет (для проверок и для `motionPath`). */
export function apiBudgetSpent(): boolean {
  return apiSpent;
}

/** Сброс памяти — только для тестов: в бою флаг живёт до перезагрузки страницы. */
export function resetApiBudget(): void {
  apiSpent = false;
}

/** Просит ли человек меньше движения. Нет `matchMedia` (старый браузер) — движения не обещаем. */
export function prefersReducedMotion(): boolean {
  if (typeof window === "undefined" || typeof window.matchMedia !== "function") return true;
  return window.matchMedia("(prefers-reduced-motion: reduce)").matches;
}

/**
 * ОТМЕТИТЬ ВХОДЯЩИЙ ЭКРАН для запасного пути: класс `dp-enter` на `main` нового экрана.
 * Ставится ПОСЛЕ синхронного обновления DOM (экран уже новый), снимается по `animationend`.
 */
export function markEnteringScreen(): void {
  const main = document.querySelector("main");
  if (main === null) return;

  main.classList.add("dp-enter");
  main.addEventListener("animationend", () => main.classList.remove("dp-enter"), { once: true });
}

/**
 * СМЕНИТЬ ЭКРАН С ДВИЖЕНИЕМ. `update` — ровно то, что экран делал раньше: `pushState`/
 * `replaceState` и `setRoute` (одна запись истории, как была). Порядок путей — `motionPath`.
 * `finished` НЕ ожидается: навигация уже выполнена в колбэке, фокус и прокрутка встают сразу.
 */
export function navigate(update: () => void, direction: NavDirection): void {
  const root = document.documentElement;
  root.dataset.nav = direction;

  if (prefersReducedMotion()) {
    update();
    return;
  }

  const doc = document as DocumentWithTransitions;
  const path = motionPath(false, typeof doc.startViewTransition === "function");

  if (path === "api") {
    let ran = false;
    const started = performance.now();

    try {
      const transition = doc.startViewTransition!(() => {
        ran = true;
        flushSync(update);
      });

      // Замер — только чтобы решить судьбу API; ошибка перехода навигацию не отменяет.
      transition.finished
        .then(() => noteTransition(performance.now() - started))
        .catch(() => noteTransition(performance.now() - started));

      return;
    } catch {
      // API не смог начать переход: если обновление уже случилось — второй раз не навигируем.
      if (ran) return;
    }
  }

  flushSync(update);
  markEnteringScreen();
}

/** Длительность мягкой смены темы/языка, мс (волна 7). */
export const SOFTEN_MS = 200;
/** Длительность подсветки перехода, мс (волна 7). */
export const FLASH_MS = 600;

/**
 * СМЯГЧИТЬ СМЕНУ ЦВЕТА/ЯЗЫКА: тот же View Transition, что у перехода экрана (200 мс, одна
 * поверхность), но БЕЗ сдвига — только кроссфейд старых и новых кадров. `data-dp-soft` на
 * `:root` переключает имена кадров на `dp-soften-in/out` (app.css). Путь reduce — первым:
 * обновление сразу, API не зовём, класс `.dp-soften` не ставим.
 *
 * Запасной путь (API нет): само обновление + `.dp-soften` на `:root` — то же проявление
 * прозрачности 200 мс (без движения). `finished` не ждём: тема/язык встают в том же кадре.
 */
export function soften(update: () => void): void {
  if (prefersReducedMotion()) {
    update();
    return;
  }

  const root = document.documentElement;
  const doc = document as DocumentWithTransitions;

  if (typeof doc.startViewTransition === "function") {
    let ran = false;
    try {
      root.dataset["dpSoft"] = "on";
      const transition = doc.startViewTransition(() => {
        ran = true;
        flushSync(update);
      });
      const done = () => {
        delete root.dataset["dpSoft"];
      };
      transition.finished.then(done).catch(done);
      return;
    } catch {
      delete root.dataset["dpSoft"];
      if (ran) return;
    }
  }

  update();
  root.classList.remove("dp-soften");
  void root.offsetWidth;
  root.classList.add("dp-soften");
  root.addEventListener("animationend", () => root.classList.remove("dp-soften"), { once: true });
}

/**
 * ПОДСВЕТИТЬ ЦЕЛЬ ПЕРЕХОДА: вспышка подложки 600 мс (только opacity псевдоэлемента, app.css
 * `.dp-flash`) и плавная прокрутка к ней. Reduce — ни класса, ни плавной прокрутки: цель просто
 * оказывается в кадре. Повторный вызов перезапускает вспышку (снятие + кадр + класс).
 */
export function flashTarget(element: HTMLElement, options: { scroll?: boolean } = {}): void {
  const reduce = prefersReducedMotion();
  if (options.scroll === true) {
    element.scrollIntoView({ block: "center", behavior: reduce ? "auto" : "smooth" });
  }
  if (reduce) return;
  element.classList.remove("dp-flash");
  void element.offsetWidth;
  element.classList.add("dp-flash");
  element.addEventListener("animationend", () => element.classList.remove("dp-flash"), {
    once: true,
  });
}

// ── ШТОРКА: физика жеста (волна 8, трек A; PROPOSAL §4.1, Apple-fluid «motion.md») ──────────────
// Чистые правила отдельно от DOM: их и проверяет юнит. Сама шторка (`Sheet.tsx`) только зовёт их.

/** Порог свайпа вниз, px (прежний D11 §2.2 — 64; не ослаблен). */
export const SHEET_DISMISS_PX = 64;
/** Скорость, при которой лист закрывается, даже не дойдя до порога, px/мс (velocity handoff). */
export const SHEET_DISMISS_VELOCITY = 0.5;
/** Возврат листа после отпускания — spring 240 мс (в диапазоне 150–250). */
export const SHEET_SETTLE_MS = 240;
/**
 * Spring-кривая возврата (`linear()`): затухающие колебания, лёгкий overshoot в конце — только у
 * возврата после жеста (Apple-fluid: overshoot ТОЛЬКО если жест нёс моментум). 240 мс — отклик.
 */
export const SHEET_SPRING_EASE =
  "linear(0, 0.197 14%, 0.66 28%, 0.93 42%, 1.05 56%, 1.04 72%, 1.01 86%, 1)";

/**
 * Rubber-band по формуле Apple-fluid: `(overshoot · dim · 0.55) / (dim + 0.55 · |overshoot|)`.
 * Малое перетягивание идёт с коэффициентом ≈0.55, большое — упирается в `dim · 0.55` и не растёт
 * бесконечно.
 */
export function rubberBand(overshoot: number, dimension: number): number {
  const distance = Math.max(0, dimension);
  const pull = Math.max(0, overshoot);
  if (pull === 0 || distance === 0) return 0;
  return (pull * distance * 0.55) / (distance + 0.55 * pull);
}

/**
 * Смещение листа за пальцем: ВНИЗ — ровно 1:1 (лист идёт за пальцем), ВВЕРХ (за верхнюю границу
 * покоя) — rubber-band, а не свободный уход вверх. `dy` — сдвиг пальца от точки захвата.
 */
export function sheetDragOffset(dy: number, dimension: number): number {
  if (dy >= 0) return dy;
  return -rubberBand(-dy, dimension);
}

/** Отпустил: закрыть по порогу ВНИЗ или по скорости вниз (жест короткий, но быстрый). */
export function sheetDismiss(dy: number, velocity: number): boolean {
  if (dy >= SHEET_DISMISS_PX) return true;
  return velocity >= SHEET_DISMISS_VELOCITY && dy > 0;
}
