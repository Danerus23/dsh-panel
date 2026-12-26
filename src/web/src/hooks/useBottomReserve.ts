// НИЖНИЙ СТЕК И ОДНО ИЗМЕРЕННОЕ ЧИСЛО (D11 §1.1–§1.2, DEF-145/148/149).
//
// Внизу экрана теперь стоит зацеп шторки ввода, а над ним — вопрос и очередь (W10/W12). Все трое
// живут в ОДНОМ `fixed`-стеке `.dp-bottom` (портал в `body`), и страница обязана знать, сколько
// этот стек занимает: иначе последняя реплика ленты уходит под него, а `scroll-padding` не спасает
// фокус. Отсюда одно число на все состояния — `--dp-bottom-reserve` на `:root`.
//
// Правила, которые держатся здесь:
//   * пишет ФАКТИЧЕСКУЮ ВИДИМУЮ высоту стека — от его низа до верха самого верхнего непустого
//     ребёнка (очередь → композер), DEF-284: `min-height: 125px` стека — запас под будущую строку
//     очереди, и его ПУСТОЙ верх не должен резервировать страницу (иначе последняя реплика стоит
//     за 111 px от композера — живой кадр владельца 13.12). Пишет целыми пикселями и только когда
//     число изменилось хотя бы на 1 px — иначе переменная дёргала бы пересчёт на каждом кадре;
//   * пересчёт — ТОЛЬКО по `ResizeObserver` и по появлению/исчезновению самого стека. Слушателей
//     прокрутки нет: R2 (дрожание шара) был ровно про них, и `90` №19 это подтверждает;
//   * `MutationObserver` смотрит ТОЛЬКО прямых детей `body` — стек живёт порталом там же, а лента
//     меняется внутри `main` и наблюдателя не будит (иначе каждый пузырь стоил бы `querySelector`);
//   * при снятии стека (лист ввода поднят — зацепа на экране нет) переменная НЕ обнуляется: пока
//     лист открыт, `:root.dp-sheet-open` считает `scroll-padding` как запас + высота листа, и
//     просевший до нуля запас уронил бы поле под лист (D11 §1.2);
//   * запасной путь на случай, когда наблюдатель ещё не ответил, — 52 px в CSS (`:root`).

import { useEffect, useState } from "react";

import { BOTTOM_RESERVE_PX } from "../config";

/** Селектор нижнего стека — ОДНО имя на весь слой (его же читают проверки). */
export const BOTTOM_STACK_SELECTOR = ".dp-bottom";

/**
 * Держит `--dp-bottom-reserve` равным высоте нижнего стека и возвращает это число в React
 * (по нему экран обновляет допуск автоскролла: запас — часть одного числа).
 */
export function useBottomReserve(): number {
  const [reserve, setReserve] = useState(BOTTOM_RESERVE_PX);

  useEffect(() => {
    const root = document.documentElement;
    let node: HTMLElement | null = null;
    let applied = -1;
    /** Кадр, в котором записывается переменная (см. ниже, почему не сразу). */
    let frame = 0;

    const apply = (): void => {
      if (node === null) return;

      // DEF-284: РЕЗЕРВ — ФАКТИЧЕСКАЯ ВИДИМАЯ ВЫСОТА СТЕКА, а не offsetHeight.
      // У `.dp-bottom-session` есть `min-height: 125px` (t45) — запас под будущую строку очереди;
      // пока очереди нет, 70 px этого min-height — ПУСТОЙ верх стека, и если считать по нему,
      // страница резервирует лишнее, а последняя реплика стоит за 111 px от композера.
      // Поэтому берём от НИЗА стека до ВЕРХА самого верхнего его непустого ребёнка
      // (очередь → композер). Пустой верх остаётся прозрачным фоном: лента прокручивается ПОД него,
      // а не заканчивается над ним. Safe-area низа входит в число само (низ стека ниже композера
      // на padding-bottom), клавиатура/inset — тоже: они меняют геометрию детей, ResizeObserver сработает.
      const bottom = node.getBoundingClientRect().bottom;
      let top = bottom;

      for (const child of Array.from(node.children)) {
        if (!(child instanceof HTMLElement)) continue;
        const box = child.getBoundingClientRect();
        if (box.height <= 0) continue;
        if (box.top < top) top = box.top;
      }

      const height = Math.round(bottom - top);
      if (height <= 0) return;
      if (Math.abs(height - applied) < 1) return;
      applied = height;

      // ⚠️ ЗАПИСЬ — КАДРОМ, А НЕ ИЗ КОЛБЭКА ResizeObserver: переменная меняет `padding-bottom` страницы,
      // то есть размер `body`, а `body` тоже наблюдается (пин ленты) — браузер на такую цепочку отвечает
      // глобальной ошибкой «ResizeObserver loop completed with undelivered notifications», а пульт на
      // любую глобальную ошибку показывает аварийный экран (`main.tsx`, `window.addEventListener`).
      // Один кадр задержки — и запись одна на пачку изменений.
      if (frame !== 0) window.cancelAnimationFrame(frame);
      frame = window.requestAnimationFrame(() => {
        frame = 0;
        root.style.setProperty("--dp-bottom-reserve", `${height}px`);
        setReserve(height);
      });
    };

    const observer = new ResizeObserver(apply);

    // DEF-284: САМ СТЕК НЕ МЕНЯЕТ ВЫСОТУ при появлении очереди — её скрывает `min-height: 125px`.
    // Поэтому наблюдаем И ДЕТЕЙ: очереди появилась/ушла, композер вырос от текста или inset —
    // резерв обязан пересчитаться, даже если коробка стека осталась те же 125 px.
    const children = new ResizeObserver(apply);
    const nodeMutations = new MutationObserver(() => watchChildren());
    let watched: Element[] = [];

    const watchChildren = (): void => {
      if (node === null) return;

      const current = Array.from(node.children);

      for (const element of watched) if (!current.includes(element)) children.unobserve(element);

      watched = current;

      for (const element of current) children.observe(element);

      apply();
    };

    const attach = (): void => {
      const found = document.body.querySelector<HTMLElement>(BOTTOM_STACK_SELECTOR);
      if (found === node) return;
      observer.disconnect();
      children.disconnect();
      nodeMutations.disconnect();
      watched = [];
      node = found;
      if (node === null) return;
      observer.observe(node);
      nodeMutations.observe(node, { childList: true });
      watchChildren();
    };

    attach();
    // Стек — прямой ребёнок `body` (портал); лист ввода снимает его с экрана и возвращает обратно.
    const mutations = new MutationObserver(attach);
    mutations.observe(document.body, { childList: true });

    return () => {
      mutations.disconnect();
      nodeMutations.disconnect();
      children.disconnect();
      observer.disconnect();
      if (frame !== 0) window.cancelAnimationFrame(frame);
    };
  }, []);

  return reserve;
}
