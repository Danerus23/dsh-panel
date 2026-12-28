import { useEffect, useState } from "react";
import type { MouseEvent as ReactMouseEvent } from "react";
import { renderMarkup } from "../markup/markdown";
import type { FeedRow } from "../model/records";
import { ReasoningBlock } from "./ReasoningBlock";
import { CopyMenuTarget } from "./CopyMenuTarget";
import type { T } from "../words";

/**
 * DEF-276 (макет A, вердикт владельца 13.12): ХОД как в DSH.
 *
 * Шапка — «Ход N» и время (у живого — «Работает · 0:42»); внутри свёртки промежуточный текст и
 * сгруппированные вызовы («pwsh ×3 · готово», раскрытие до списка); ГОТОВЫЙ ОТЧЁТ — снаружи,
 * внизу, виден всегда. Живой ход открыт и тикает раз в секунду.
 *
 * Волна 8 (7.3, вердикт 14.12, rational-c-feed): отчёт — ПРОДОЛЖЕНИЕ карточки хода одним блоком
 * (общая рамка, без зазора; стили в app.css), но по-прежнему СНАРУЖИ свёртки details — инвариант
 * DEF-276 «отчёт виден при свёрнутом ходе» цел. */

/** «38 с» / «1 м 5 с» — слова шапки хода (×3 языков, ключи в словаре). */
function turnDurationWords(ms: number, t: T): string {
  const total = Math.max(0, Math.round(ms / 1000));
  const minutes = Math.floor(total / 60);
  const seconds = total % 60;
  return minutes > 0
    ? t("PhoneWebTurnMinutesFormat", minutes, seconds)
    : t("PhoneWebTurnSecondsFormat", total);
}

/** Живая шапка: «0:42» — машинное время без слов (пока ход идёт). */
function turnClock(ms: number): string {
  const total = Math.max(0, Math.round(ms / 1000));
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, "0")}`;
}

export function TurnBlock({
  row,
  t,
  onMarkupClick,
  onCopy,
}: {
  row: Extract<FeedRow, { kind: "turn-block" }>;
  t: T;
  onMarkupClick: (event: ReactMouseEvent<HTMLDivElement>) => void;
  /** Волна 8 (5.4): копирование исходного текста отчёта из long-press меню. */
  onCopy: (text: string) => void;
}) {
  const running = row.endedAt === null;
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    if (!running) return;
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, [running]);
  const duration = running
    ? Math.max(0, now - row.startedAt)
    : Math.max(0, (row.endedAt ?? row.startedAt) - row.startedAt);

  return (
    <>
      <details
        className={"dp-turn-details" + (running ? " dp-turn-details--live" : "")}
        open={running || undefined}
      >
        <summary className="dp-turn-sum">
          <span className="dp-turn-chev" aria-hidden="true">
            ›
          </span>
          <span className="dp-turn-name">{row.label}</span>
          {/* DEF-332: синтетическая шапка обрезанного снимка — начало хода не загружено. */}
          {row.partial ? <span className="dp-turn-partial">{t("PhoneWebTurnPartial")}</span> : null}
          <span className={"dp-turn-time" + (running ? " dp-turn-time--live" : "")}>
            {running
              ? `${t("PhoneWebStateRunning")} · ${turnClock(duration)}`
              : turnDurationWords(duration, t)}
          </span>
          {/* Волна 7 (трек C): typing-пульс — три точки у ЖИВОГО хода. Слово «Готовит
              следующий шаг» снято DEF-300, поэтому пульс стоит рядом с «Работает · 0:..»
              и ничего не объявляет (aria-hidden): статус уже сказан словом. */}
          {running ? (
            <span className="dp-typing typing" aria-hidden="true">
              <i />
              <i />
              <i />
            </span>
          ) : null}
        </summary>
        <div className="dp-turn-body">
          {row.items.map((item) => {
            if (item.kind === "text") {
              return (
                <p key={item.key} className="dp-turn-text">
                  {item.text}
                </p>
              );
            }
            // DEF-279: размышление шага — отдельный свёрнутый блок. Он ВСЕГДА закрыт (и в живом
            // ходе тоже): раскрывает человек тапом, а не экран за него.
            if (item.kind === "reasoning") {
              return <ReasoningBlock key={item.key} text={item.text} t={t} />;
            }
            return (
              <details key={item.key} className="dp-tg">
                <summary className="dp-tg-sum">
                  <span className="dp-turn-chev" aria-hidden="true">
                    ›
                  </span>
                  <span className="dp-tg-name">
                    {item.name} ×{item.count}
                  </span>
                  <span className="dp-tg-state">
                    {item.failed
                      ? t("PhoneWebTurnCallsFailed")
                      : item.done
                        ? t("PhoneWebTurnCallsDone")
                        : t("PhoneWebTurnCallsRunning")}
                  </span>
                </summary>
                <div className="dp-tg-list">
                  {item.calls.map((name, index) => (
                    <span key={`${item.key}:${index}`}>{name}</span>
                  ))}
                </div>
              </details>
            );
          })}
        </div>
      </details>
      {row.report !== null ? (
        <CopyMenuTarget
          as="div"
          className="dp-msg dp-agent msg msg--agent dp-turn-report"
          text={row.report.text}
          label={t("PhoneWebMessageActions")}
          t={t}
          onCopy={onCopy}
        >
          <div
            className="dp-md"
            onClick={onMarkupClick}
            dangerouslySetInnerHTML={{
              __html: renderMarkup(row.report.text, t("PhoneWebCopyLabel")),
            }}
          />
        </CopyMenuTarget>
      ) : null}
    </>
  );
}
