// КАРТОЧКА ВОПРОСА В ЛЕНТЕ (волна 2d, t14): свёрнутая полоса, по «Ответить» раскрывается НА МЕСТЕ.
// Не отдельная поверхность снизу: свёрнутое состояние живёт в потоке ленты, раскрытое — там же.
// Механика ответа прежняя и целиком в `QuestionCard`; здесь только оболочка `<details>`.
import { useRef, useState } from "react";
import type { PendingQuestion } from "../model/question";
import type { ActionResult } from "../hooks/useQuestion";
import type { T } from "../words";
import { QuestionCard } from "./QuestionCard";
import { IconQuestion } from "./icons";
import { flashTarget } from "../view/motion";

export type InlineQuestionProps = {
  t: T;
  question: PendingQuestion;
  onSend: (
    eventId: string,
    answers: import("../model/question").AnswerItem[],
  ) => Promise<ActionResult>;
  onCancel: (eventId: string) => Promise<ActionResult>;
  suspend: () => void;
};

export function InlineQuestion({ t, question, onSend, onCancel, suspend }: InlineQuestionProps) {
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLLIElement | null>(null);
  const first = question.cards[0] ?? null;
  const minutes = Math.max(1, Math.ceil(question.remainingSeconds / 60));

  return (
    <li className="dp-qi-row" ref={root} data-dp-question-row>
      <details
        className="dp-qi"
        open={open}
        onToggle={(event) => {
          const next = event.currentTarget.open;
          setOpen(next);
          // Раскрытая карточка обязана быть в кадре: при нажатии на нижнюю часть ленты её тело
          // уходило бы под композер (scroll-margin-top в CSS).
          if (next) {
            window.requestAnimationFrame(() => {
              const target = root.current;
              if (target === null) return;
              target.scrollIntoView({ block: "nearest" });
              // Волна 7 (трек C): карточка, к которой пришли, подсвечивается 600 мс (reduce — без вспышки).
              flashTarget(target);
            });
          }
        }}
      >
        <summary
          className="dp-qi__summary"
          aria-label={`${t("PhoneWebQuestionAgent")}: ${first?.question ?? ""}. ${t("PhonePageAnswerButton")}`}
        >
          <span className="dp-qi__label">
            <IconQuestion className="ico--sm" />
            {t("PhoneWebQuestionAgent")}
          </span>
          <span className="dp-qi__text">{first?.question ?? ""}</span>
          <span className="dp-qi__row">
            <span className="btn btn--primary">{t("PhonePageAnswerButton")}</span>
            <button
              type="button"
              className="btn dp-qi__later"
              onClick={(event) => {
                event.preventDefault();
                event.stopPropagation();
                suspend();
              }}
            >
              {t("PhoneWebQuestionLater")}
            </button>
            <span className="dp-qi__meta">{t("PhoneWebQuestionWaitFormat", minutes)}</span>
          </span>
        </summary>
        <div className="dp-qi__body">
          <QuestionCard
            key={question.eventId}
            t={t}
            question={question}
            onSend={onSend}
            onCancel={onCancel}
            suspend={suspend}
          />
        </div>
      </details>
    </li>
  );
}
