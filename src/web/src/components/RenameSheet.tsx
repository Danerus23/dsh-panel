// ПЕРЕИМЕНОВАНИЕ: ОДНА ШТОРКА НА СЕССИЮ И ПРОСТРАНСТВО (`_team\s6\design\r1-varianty.md` §2).
//
// Поле «Название», счётчик «N / 40», подсказка предела, «Отмена» тихо слева и «Сохранить» главным
// справа (`90-our-deviations.md` №22 — главное действие справа). Отказы стоят ПОД полем и введённое
// НЕ стирают (GOV.UK; `40-forms.md` §9): пустое и пробельное имя ловит сам телефон до отправки, а
// `400`/`409`/`404` приходят СЛОВАМИ калитки и печатаются как есть (`t2` С4 — одного ключа на отказ
// хватает, экран слов не переписывает).
//
// ⚠️ Предел 40 — ЧИСЛО ИЗ КОДА (`RENAME_TITLE_MAX`), а не из слов: подсказка и счётчик берут его
// подстановкой `{0}`/`{1}` (`t2` С3), поэтому слова не могут разойтись с константой.

import { useRef, useState } from "react";
import { ApiFailure, type RenameAnswer } from "../api";
import { RENAME_TITLE_MAX } from "../config";
import type { T } from "../words";
import { Sheet } from "./Sheet";

export type RenameSheetProps = {
  t: T;
  /** `session` — имя сессии, `workspace` — имя пространства: различаются только заголовком. */
  kind: "session" | "workspace";
  /** Текущее имя (то, что человек видит в шапке или в заголовке группы). */
  initial: string;
  /** Орган-источник: в него вернётся фокус после закрытия листа. */
  from: HTMLElement | null;
  onClose: () => void;
  /** Сохранено: экран подставляет принятое имя (калитка могла укоротить — тогда `cut`). */
  onSaved: (answer: RenameAnswer) => void;
  /** Дверь записи (сессия или пространство) — её зовёт лист, а не экран: у листа один путь. */
  save: (title: string) => Promise<RenameAnswer>;
};

export function RenameSheet({ t, kind, initial, from, onClose, onSaved, save }: RenameSheetProps) {
  const [text, setText] = useState(initial);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  /** Принятое имя, когда движок укоротил его сам (`cut:true`): лист остаётся и говорит об этом. */
  const [cut, setCut] = useState("");
  const fieldRef = useRef<HTMLInputElement | null>(null);

  const titleId = `dp-rename-${kind}-title`;
  const hintId = `dp-rename-${kind}-hint`;
  const errorId = `dp-rename-${kind}-error`;
  const fieldId = `dp-rename-${kind}-field`;

  const trimmed = text.trim();
  const empty = trimmed === "";
  const tooLong = trimmed.length > RENAME_TITLE_MAX;
  const unchanged = cut === "" && trimmed === initial.trim();
  const canSave = !busy && !empty && !tooLong && !unchanged;

  /** Почему кнопка погашена — словами рядом с полем, а не молчанием. */
  const problem = empty
    ? t("PhoneRenameEmpty")
    : tooLong
      ? t("PhoneRenameTooLongFormat", RENAME_TITLE_MAX)
      : "";

  const commit = () => {
    if (!canSave) return;
    setBusy(true);
    setError("");
    setCut("");
    void save(trimmed)
      .then((answer) => {
        setBusy(false);
        if (answer.cut) {
          // Движок укоротил имя сам: показываем ПРИНЯТОЕ и говорим об этом — молчаливая обрезка
          // оставила бы человека с чужим именем в шапке и без объяснения.
          setText(answer.title);
          setCut(answer.title);
          onSaved(answer);
          return;
        }
        onSaved(answer);
        onClose();
      })
      .catch((failure: unknown) => {
        setBusy(false);
        const words = failure instanceof ApiFailure ? failure.message : "";
        setError(
          words.trim() !== ""
            ? words
            : t("PhoneRenameFailedFormat", t("PhoneTaskReasonNoConnection")),
        );
      });
  };

  return (
    <Sheet
      titleId={titleId}
      onClose={onClose}
      from={from}
      className="dp-rename-sheet"
      initialFocus={fieldRef}
    >
      <p className="dp-composer-meta">
        <label className="dp-composer-label" htmlFor={fieldId}>
          {t("PhoneWebRenameLabel")}
        </label>
        <span className="dp-composer-counter">
          {t("PhoneWebRenameCounterFormat", text.length, RENAME_TITLE_MAX)}
        </span>
      </p>

      {/* Заголовок листа — ИМЯ ОРГАНА, а `aria-labelledby` называет лист его подписью. */}
      <h2 className="dp-visually-hidden" id={titleId}>
        {kind === "session" ? t("PhoneWebRenameSession") : t("PhoneWebRenameWorkspace")}
      </h2>

      <div className="dp-composer-field">
        <input
          id={fieldId}
          className="dp-textarea dp-rename-input"
          ref={fieldRef}
          type="text"
          value={text}
          aria-describedby={`${hintId} ${errorId}`}
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            // Enter — сохранить (одно поле, одно действие): это не отправка формы в сеть.
            if (event.key !== "Enter") return;
            event.preventDefault();
            commit();
          }}
        />
      </div>

      <p className="dp-note" id={hintId}>
        {t("PhoneWebRenameLimitHintFormat", RENAME_TITLE_MAX)}
      </p>

      {/* Строка исхода: отказ или честное «сохранилось короче». Пустая — место не отдаёт. */}
      <p
        className={error !== "" ? "dp-composer-slot dp-composer-slot-danger" : "dp-composer-slot"}
        id={errorId}
        role="status"
      >
        {error !== "" ? error : cut !== "" ? t("PhoneWebRenameCutFormat", cut) : problem}
      </p>

      <div className="dp-actions dp-composer-actions">
        <button type="button" className="dp-quiet" onClick={onClose}>
          {t("PhoneWebRenameCancel")}
        </button>
        <button
          type="button"
          className="dp-primary dp-composer-send"
          disabled={!canSave}
          onClick={canSave ? commit : undefined}
        >
          {t("PhoneWebRenameSave")}
        </button>
      </div>
    </Sheet>
  );
}

/**
 * Состояние одной шторки переименования на экран: `open` — что переименовываем, `from` — куда
 * вернуть фокус. Отдельным хуком, чтобы список и шапка сессии не держали по копии этих трёх полей.
 */
export type RenameTarget = { id: string; title: string; from: HTMLElement | null } | null;
