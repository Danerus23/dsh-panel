// ЗНАЧОК СОСТОЯНИЯ — цвет и значок ВМЕСТЕ со словом (карточка 32a О-3; `10-foundations.md` §3.1).
//
// Почему так, а не «просто цветная точка»: цвет не смеет быть единственным носителем состояния
// (WCAG 1.4.1) — слово остаётся в мете рядом, а значок даёт узнавание до чтения. Четыре тона
// закреплены за состояниями и совпадают с порядком слов (`model\list.ts` — `stateWordKey`/`stateTone`).
//
// Значок — ЧАСТЬ меты, а не отдельный орган: он `aria-hidden` (слово и так читается), размеров
// ряда не меняет (`10-foundations.md` §1.11), цели нажатия не создаёт.
//
// ⚠️ КРУЖОК РАБОТЫ — НАШ, И ОН ОДИН НА ВЕСЬ ПУЛЬТ (слово владельца 16.11.2026 по опросу r1, пункт C:
// «вращающийся кружок в сессии другой… мне кружок нравится твой, тогда надо будет в сессии тоже
// исправить»). Поэтому тон `accent` рисуется НЕ значком набора, а кольцом из макета вида S6
// (`_team\s6\design\index.html`: `circle r=9` + дуга `M21 12a9 9 0 0 0-9-9`) — то есть одинаково
// в строке списка, в сводке группы и в шапке открытой сессии. Вращение — 600 мс linear infinite,
// повторяет принятое число набора, но теперь оно наше: `app.css` → `.dp-ring-spin`.
//
// `prefers-reduced-motion` гасит вращение общим сторожем `app.css` (`* { animation: none }`),
// и это проверено в `w6-motion.spec.ts`.

import { IconAlert, IconRadio, IconTick } from "./icons";
import type { StateTone } from "../model/list";

const ICONS = {
  good: IconTick,
  warn: IconAlert,
  neutral: IconRadio,
} as const;

/** Кружок работы: кольцо с просветом — ровно как в макете вида S6 (16.11.2026). */
function Ring({ spin }: { spin: boolean }) {
  return (
    // Коробка обрезает поворот svg (DEF-280/d16: повёрнутый svg расширял scrollWidth меты на 1–2 px).
    // Кольцо целиком в коробке 1em (r=9 из 24 — внешний радиус 7 px < 8); классы `.dp-ring` и
    // `.dp-ring-spin` остаются НА САМОМ svg (их требуют s6-groups / w4-live / def315).
    <span className="dp-ring-box">
      <svg
        className={spin ? "dp-ring dp-ring-spin" : "dp-ring"}
        viewBox="0 0 24 24"
        width="1em"
        height="1em"
        aria-hidden="true"
        focusable="false"
      >
        <circle
          cx="12"
          cy="12"
          r="9"
          fill="none"
          stroke="currentColor"
          strokeOpacity="0.28"
          strokeWidth="3"
        />
        <path
          d="M21 12a9 9 0 0 0-9-9"
          fill="none"
          stroke="currentColor"
          strokeWidth="3"
          strokeLinecap="round"
        />
      </svg>
    </span>
  );
}

/** `spin` — «сейчас правда идёт работа»: принимается только тоном `accent` (остальные стоят). */
export function StateMark({ tone, spin = false }: { tone: StateTone; spin?: boolean }) {
  const Icon = ICONS[tone === "accent" ? "neutral" : tone];

  return (
    <span className={`dp-state-mark dp-state-${tone}`} aria-hidden="true">
      {tone === "accent" ? <Ring spin={spin} /> : <Icon size="small" />}
    </span>
  );
}
