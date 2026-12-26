import type { T } from "../words";

/**
 * DEF-279 (слово владельца 13.12, макет `_design-lab/feed-grouping-proposal/feed-a.html`,
 * блок `think`): «Размышления» — свёрнутый блок шага.
 *
 * **Всегда свёрнут, в том числе пока ход идёт.** Это не тот случай, когда живой ход раскрывает
 * механику: шапка хода открыта, пока ход работает, а размышление остаётся закрытым до тапа —
 * человек сам решает, читать ли ему рассуждение. Атрибут `open` здесь не ставится НИКОГДА, поэтому
 * и «раскрыть по умолчанию» неоткуда взяться; раскрытие — только тап по сводке.
 *
 * Текст уже пришёл с калитки замаскированным (пути/имя машины) и обрезанным (`MaxReasoning`);
 * здесь он показывается как есть, без разметки: рассуждение — не отчёт, ссылки и списки в нём
 * не обещаны.
 */
export function ReasoningBlock({ text, t }: { text: string; t: T }) {
  return (
    <details className="dp-think">
      <summary className="dp-think-sum">
        <span className="dp-turn-chev" aria-hidden="true">
          ›
        </span>
        <span className="dp-think-name">{t("PhoneWebReasoning")}</span>
      </summary>
      <p className="dp-think-text">{text}</p>
    </details>
  );
}
