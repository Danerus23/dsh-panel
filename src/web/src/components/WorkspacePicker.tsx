// ВЫБОР ПРОСТРАНСТВА ПРИ СОЗДАНИИ СЕССИИ.
//
// Вид (`_team\s6\design\r1-varianty.md` §2 и слово владельца 16.11.2026 «добавляется только рабочее
// пространство»): обязательный выбор стоит СТРОКОЙ НАД полем «Что сделать», нажатие открывает нашу
// нижнюю шторку со списком СУЩЕСТВУЮЩИХ пространств.
//
// ⚠️ ПУНКТА «НОВОЕ ПРОСТРАНСТВО…» ЗДЕСЬ НЕТ, и это решение объёма, а не забывчивость: дверь
// `workspace/create` отложена в S6b (правка капитана по отчёту безопасности t4, 16.11.2026;
// проект — `t3` ADR-6). Показывать пункт, который не может работать, нельзя — это кнопка-обманка
// (`50-lists-navigation.md` §9). Слова `PhoneWebWorkspaceNew` остаются в списке `t2` без потребителя
// до S6b и в коде не зовутся.
//
// Почему выбор не в меню скрепки: скрепка — орган ВЛОЖЕНИЯ, а обязательный параметр, спрятанный в
// меню вложения, узнаётся только после нажатия (`31-web-.md` §4.3, `30-mobile-web.md` §9).
//
// «Без группы» в списке НЕТ: с телефона сессию без пространства создать нельзя (`t3` ADR-5) —
// «Без группы» осталось только там, где такие сессии уже есть (старые, из DSH).
//
// ПОДПИСЬ «ПО УМОЛЧАНИЮ» (S6, t16): у пространства, которое подставится в строку композера, стоит
// ЧИТАЕМАЯ пометка `PhoneWebWorkspaceDefault` (t15: «по умолчанию» / "default" / 「默认」) — рядом
// с выбранным, но БЕЗ `aria-hidden`: это сведения, а не украшение (в отличие от декоративной ✓).
// Показывается только у одного ряда — того, что вернул `defaultWorkspace` (первое в порядке реестра).

import { useRef } from "react";
import type { WorkspaceItem } from "../model/list";
import type { T } from "../words";
import { Sheet } from "./Sheet";

export type WorkspacePickerProps = {
  t: T;
  workspaces: readonly WorkspaceItem[];
  selectedId: string | null;
  /** Пространство, которое подставится по умолчанию (первое в реестре); `null` — пространств нет. */
  defaultId: string | null;
  from: HTMLElement | null;
  onClose: () => void;
  /** Выбрано пространство: строка композера сразу говорит его имя. */
  onPick: (id: string, title: string) => void;
};

export function WorkspacePicker({
  t,
  workspaces,
  selectedId,
  defaultId,
  from,
  onClose,
  onPick,
}: WorkspacePickerProps) {
  const firstRef = useRef<HTMLButtonElement | null>(null);
  const titleId = "dp-workspaces-title";

  return (
    <Sheet
      titleId={titleId}
      onClose={onClose}
      from={from}
      className="dp-pick-sheet"
      initialFocus={firstRef}
    >
      <h2 className="dp-sheet-title" id={titleId}>
        {t("PhoneWebWorkspacesTitle")}
      </h2>

      {workspaces.length === 0 ? (
        // Пространств нет вовсе — выбор невозможен, и это говорится словами: создать пространство
        // с телефона нельзя, его создают в DSH на компьютере (`t3` ADR-5 п. 4, названный cliff).
        <>
          <p className="dp-note">{t("PhoneWebWorkspacesEmptyTitle")}</p>
          <p className="dp-note">{t("PhoneWebWorkspacesEmpty")}</p>
        </>
      ) : (
        <ul className="dp-pick-list">
          {workspaces.map((space, index) => {
            const current = space.id === selectedId;
            const fallback = defaultId !== null && space.id === defaultId;
            return (
              <li key={space.id}>
                <button
                  type="button"
                  ref={index === 0 ? firstRef : undefined}
                  className={current ? "dp-pick-row dp-pick-row-current" : "dp-pick-row"}
                  aria-current={current}
                  onClick={() => {
                    onPick(space.id, space.title);
                    onClose();
                  }}
                >
                  <span className="dp-pick-name">{space.title}</span>
                  {/* Пометка по умолчанию — ТЕКСТОМ (не `aria-hidden`): читалка обязана сказать,
                      какое пространство подставится само (`t15`, кадр r2b). */}
                  {fallback ? (
                    <span className="dp-pick-default">{t("PhoneWebWorkspaceDefault")}</span>
                  ) : null}
                  {current ? (
                    <span className="dp-pick-mark" aria-hidden="true">
                      ✓
                    </span>
                  ) : null}
                </button>
              </li>
            );
          })}
        </ul>
      )}

      {/* Видимый путь закрыть без выбора: внизу тихая «Отмена» (та же, что у шторки имени). */}
      <div className="dp-actions dp-composer-actions">
        <button type="button" className="dp-quiet" onClick={onClose}>
          {t("PhoneWebRenameCancel")}
        </button>
      </div>
    </Sheet>
  );
}
