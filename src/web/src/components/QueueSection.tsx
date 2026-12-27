// БЛОК «ОЧЕРЕДЬ» — ДОК НАД ЗАЦЕПОМ ВВОДА (D11 §3, DEF-149, слово владельца 12.11.2026:
// «если там механизм как и с вопросами и прячется наверху то это не правильно» + два скриншота DSH).
//
// Что держится здесь:
//   * это НЕ секция ленты, а карточка НИЖНЕГО СТЕКА (`.dp-bottom`): свёрнутая строка «В очереди: N»
//     высотой 44 стоит над зацепом шторки (D11 §1.1, §3.2); раскрытие — ВВЕРХ (список в разметке ДО
//     строки), поэтому панель поднимает вопрос, а не накрывает его;
//   * N = 0 → блока НЕТ вовсе (ноль — пустая величина, `50` §1); `no-live` → блока нет; `unreadable` →
//     строка отказа + «Повторить» (факт не исчезает, `60` §4);
//   * ПОРЯДОК (R4 `C1f-next`): дверь отдаёт пункты в порядке отправки, экран рендерит ОБРАТНО —
//     первый к отправке ВНИЗУ; его же показывает ЗАКРЕПЛЁННАЯ строка «Следующее» под списком, поэтому
//     он не дублируется в прокручиваемом списке (`queueScreen` из `model/queue.ts`);
//   * ВРЕМЯ пункта — дата и часы:минуты:СЕКУНДЫ (`formatQueueTime`, формат t4); времени нет — строки
//     времени нет вовсе (выдуманное время запрещено);
//   * ДЕЙСТВИЯ слева→справа: удалить · править · отправить (по 44). Удаление — двухшаговое (D5,
//     вопрос на месте пункта, безопасный ответ первым). «Отправить» = steer: активен только при
//     идущем ходе; в спящем `aria-disabled`, а причину называет метка места в том же пункте
//     («Ждёт хода»). После steer пункт уходит из очереди (2→1) и очередь перечитывается;
//   * ПУНКТ С ФОТО: миниатюра 44 слева, тап — просмотр (тот же `PhotoViewer`); текст пункта без слов —
//     подпись «Фото» (кадр `C1p-i-dt`);
//   * ПРАВКА открывается в ТОМ ЖЕ листе, что постановка задачи (`TaskComposer`, режим правки): текст,
//     поле в 2 строки, лента фото, «Отмена/Сохранить». ФОТО-пункт калитка ПЕРЕСОЗДАЁТ (вариант B, t3/t4):
//     читает те же кадры, ставит НОВЫЙ пункт (своё время и место) и убирает старый; лист фото только
//     показывает. Успех и частичный исход говорят строкой исхода под очередью, отказ — в слоте листа.
//
// Слова — существующие и t4/t15: `PhoneWebInboxFormat` в свёрнутой строке, `PhoneWebQueueTitle` в
// заголовке, `PhoneWebQueueNext` в закреплённой строке, `PhoneWebQueuePhoto` у пункта без текста.
// Волна долгов (DEF-188, t5): `PhoneWebQueueSaving` — пока правка ждёт ответа двери, на месте строки
// исхода; ответ встаёт туда же, поэтому пустого места нет. Видимое слово при открытом листе живёт в
// слоте листа (`QueueEditSheet`, TaskComposer): портал z40+scrim закрывает панель очереди.

import { useEffect, useRef, useState, type ReactNode } from "react";
import { IconArrowRight, IconChevronDown, IconChevronUp, IconClose, IconEdit } from "./icons";
import {
  formatQueueTime,
  isAttachment,
  placementKey,
  queueScreen,
  type QueueItem,
  type QueueView,
} from "../model/queue";
import type { Lang } from "../boot";
import type { EditApi, RemoveApi, SteerApi } from "../hooks/useQueueRemove";
import type { QueueApi } from "../hooks/useQueue";
import { PhotoViewer, usePhotoAttachments, type ViewerPhoto } from "./PhotoViewer";
import { CopyMenuTarget } from "./CopyMenuTarget";
import type { T } from "../words";

export type QueueSectionProps = {
  t: T;
  /** Язык телефона: им печатается дата/время пункта (`Intl`, не словарь). */
  lang: Lang;
  /** Сессия ленты — ею читаются миниатюры пунктов (дверь вложения, t5). */
  sessionId: string;
  queue: QueueApi;
  remove: RemoveApi;
  /** «Отправить в текущий ход» (steer, t6). */
  steer: SteerApi;
  /** Итог правки (слова калитки) — показывается в панели вместе с остальными. */
  edit: EditApi;
  /** Ход идёт: только тогда «отправить» живой (в спящем `aria-disabled`). */
  canSteer: boolean;
  /** Открыть лист правки пункта (его держит экран — правка это ТОТ ЖЕ композер). */
  onEditRequest: (item: QueueItem) => void;
  idPrefix: string;
  /** Раскрыта ли панель. Состоянием владеет экран; открывает и закрывает её только человек. */
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** Волна 8 (5.4): копирование исходного текста пункта из long-press меню (тост — у экрана). */
  onCopy: (text: string) => void;
};

function QueueNote({ children }: { children: ReactNode }) {
  return <p className="dp-note">{children}</p>;
}

/** ФОТО ПУНКТА: миниатюра 44 слева (кадр `C1p-i-dt`), тап — просмотр серии того же пункта. */
function QueuePhotos({ t, sessionId, item }: { t: T; sessionId: string; item: QueueItem }) {
  const ids = item.attachments.map((photo) => photo.id);
  const states = usePhotoAttachments(sessionId, ids);
  const [open, setOpen] = useState<number | null>(null);
  const first = ids[0];
  if (first === undefined) return null;
  const state = states[first] ?? { status: "loading" as const, src: "" };

  const photos: ViewerPhoto[] = ids.map((id) => {
    const each = states[id] ?? { status: "loading", src: "" };
    return { id, src: each.src, status: each.status };
  });

  return (
    <>
      <button
        type="button"
        className="dp-queue-thumb"
        aria-label={t("PhoneWebPhotoCounterFormat", 1, ids.length)}
        onClick={() => setOpen(0)}
      >
        {state.status === "ready" ? (
          <img src={state.src} alt="" draggable={false} />
        ) : state.status === "loading" ? (
          <span className="dp-photo-loading" aria-busy="true" aria-hidden="true" />
        ) : (
          <span className="dp-photo-failed">
            {t(
              state.status === "gone" ? "PhoneTaskAttachmentGone" : "PhoneTaskAttachmentUnreadable",
            )}
          </span>
        )}
      </button>
      {open !== null ? (
        <PhotoViewer
          t={t}
          photos={photos}
          index={open}
          onIndex={setOpen}
          onClose={() => setOpen(null)}
          sessionId={sessionId}
          // СТРЕЛКИ ←/→ В ШАПКЕ (t22): листание серии не может быть ТОЛЬКО жестом (WCAG 2.5.1,
          // `30` §2: «жест — второй путь»). ← на первом кадре скрыта, но место занимает; → на
          // последнем так же; корзины НЕТ — правка фото не меняет, убирать из истории нечего.
          arrows
          onSwipeDown={() => setOpen(null)}
        />
      ) : null}
    </>
  );
}

export function QueueSection({
  t,
  lang,
  sessionId,
  queue,
  remove,
  steer,
  edit,
  canSteer,
  onEditRequest,
  idPrefix,
  open,
  onOpenChange,
  onCopy,
}: QueueSectionProps) {
  const view: QueueView = queue.view;
  const titleId = `${idPrefix}-queue-title`;
  const panelId = `${idPrefix}-queue-panel`;
  const keep = useRef<HTMLButtonElement | null>(null);
  const buttons = useRef(new Map<string, HTMLButtonElement>());
  const opened = remove.asking;

  // Раскрыли вопрос — фокус на безопасном ответе (кнопка, на которой стояли, исчезла).
  useEffect(() => {
    if (opened !== null) keep.current?.focus();
  }, [opened]);

  const keepAndReturn = () => {
    const id = remove.asking;
    remove.keep();
    if (id !== null) buttons.current.get(id)?.focus();
  };

  const count = view.status === "ok" ? view.total : null;
  const items = view.status === "ok" ? view.items : [];
  // Раскрытие — состояние экрана, НО отказ чтения раскрывать нечего: `unreadable` показывает факт и
  // «Повторить» сразу, иначе человек не увидел бы ни строки, ни двери (D11 §3.2).
  const expanded = view.status === "unreadable" ? true : open && count !== null;

  // Ноль — пустая величина: строку «В очереди: 0» не печатаем, блока нет вовсе (`50` §1).
  if (view.status === "no-live") return null;
  if (view.status === "loading") return null;
  if (view.status === "ok" && count === 0) return null;

  const screen = queueScreen(items);
  const clearOutcomes = () => {
    steer.clear();
    edit.clear();
  };

  const row = (item: QueueItem, pinned: boolean) => {
    const placeKey = placementKey(item.placement);
    const busyRemove = remove.removing === item.id;
    const asking = remove.asking === item.id;
    const steerBusy = steer.busy && steer.steerId === item.id;
    const time = formatQueueTime(item.createdAt, lang);
    const describedBy = placeKey !== null ? `queue-place-${item.id}` : undefined;
    return (
      <li
        className={pinned ? "dp-queue-item dp-queue-item-next" : "dp-queue-item"}
        key={item.id}
        data-item={item.id}
        data-pinned={pinned ? "true" : "false"}
      >
        <div className="dp-queue-main">
          {item.attachments.length > 0 ? (
            <QueuePhotos t={t} sessionId={sessionId} item={item} />
          ) : null}
          {isAttachment(item) ? (
            <p className="dp-queue-text">{t("PhoneWebQueuePhoto")}</p>
          ) : (
            <CopyMenuTarget
              as="p"
              className="dp-queue-text"
              text={item.text}
              label={t("PhoneWebTaskActions")}
              t={t}
              onCopy={onCopy}
            >
              {item.text}
            </CopyMenuTarget>
          )}
        </div>

        <div className="dp-queue-meta">
          {placeKey !== null ? (
            <span className="dp-queue-placement" id={describedBy}>
              {t(placeKey)}
            </span>
          ) : null}
          {/* Время пункта — дата и СЕКУНДЫ (`Intl` по языку телефона). Нет времени — строки нет. */}
          {time !== "" ? <span className="dp-queue-time">{time}</span> : null}
        </div>

        {asking ? (
          <div className="dp-queue-ask">
            <p className="dp-queue-ask-title">{t("PhoneWebQueueRemoveAsk")}</p>
            <QueueNote>{t("PhoneWebQueueRemoveCost")}</QueueNote>
            <div className="dp-actions">
              <button
                type="button"
                className="dp-quiet"
                ref={keep}
                onClick={busyRemove ? undefined : keepAndReturn}
              >
                {t("PhoneWebQueueKeep")}
              </button>
              <button
                type="button"
                className="dp-danger-action"
                aria-disabled={busyRemove}
                onClick={busyRemove ? undefined : () => remove.confirm(item.id)}
              >
                {t("PhoneWebQueueRemoveYes")}
              </button>
            </div>
          </div>
        ) : null}

        {/* Действия СЛЕВА→СПРАВА: удалить · править · отправить (кадр `C1f-next`), по 44. */}
        <div className="dp-queue-actions">
          <button
            type="button"
            className="dp-quiet dp-icon-button dp-queue-remove"
            ref={(node) => {
              if (node === null) buttons.current.delete(item.id);
              else buttons.current.set(item.id, node);
            }}
            aria-disabled={busyRemove}
            aria-expanded={asking}
            aria-label={t("PhoneWebQueueRemove")}
            onClick={busyRemove ? undefined : () => remove.ask(item.id)}
          >
            <IconClose aria-hidden="true" />
          </button>
          <button
            type="button"
            className="dp-quiet dp-icon-button dp-queue-edit"
            aria-label={t("PhoneWebQueueEdit")}
            onClick={() => {
              clearOutcomes();
              onEditRequest(item);
            }}
          >
            <IconEdit aria-hidden="true" />
          </button>
          <button
            type="button"
            className="dp-quiet dp-icon-button dp-queue-steer"
            aria-label={t("PhoneWebSteer")}
            // Причина погашенного органа — МЕТКА МЕСТА в том же пункте (`40-forms` §7): в спящем
            // ходе «отправить в текущий ход» некуда, и это сказано словами рядом.
            aria-describedby={describedBy}
            aria-disabled={!canSteer || steerBusy}
            onClick={canSteer && !steerBusy ? () => steer.steer(item) : undefined}
          >
            <IconArrowRight aria-hidden="true" />
          </button>
        </div>
      </li>
    );
  };

  return (
    <section
      className="dp-queue"
      aria-labelledby={expanded ? titleId : undefined}
      data-queue-status={view.status}
      data-queue-open={expanded ? "true" : "false"}
    >
      {expanded ? (
        <div className="dp-queue-panel" id={panelId}>
          <h2 className="dp-queue-title" id={titleId} tabIndex={-1}>
            {t("PhoneWebQueueTitle")}
          </h2>

          {view.status === "unreadable" ? (
            <div className="dp-error-block" role="alert">
              <p>{view.message !== "" ? view.message : t("PhoneQueueUnreadable")}</p>
              <div className="dp-actions">
                <button type="button" className="dp-quiet" onClick={queue.refresh}>
                  {t("PhonePageRepeatButton")}
                </button>
              </div>
            </div>
          ) : null}

          {/* Прокручиваемый список: всё, КРОМЕ первого к отправке — он в закреплённой строке ниже. */}
          {view.status === "ok" && screen.rest.length > 0 ? (
            <ul className="dp-queue-list">{screen.rest.map((item) => row(item, false))}</ul>
          ) : null}

          {/* ЗАКРЕПЛЁННАЯ СТРОКА «Следующее» — ПОД списком и вне его прокрутки: видна без перемотки. */}
          {view.status === "ok" && screen.next !== null ? (
            <div className="dp-queue-next" data-next={screen.next.id}>
              <p className="dp-queue-next-label">{t("PhoneWebQueueNext")}</p>
              <ul className="dp-queue-list dp-queue-list-next">{row(screen.next, true)}</ul>
            </div>
          ) : null}

          {/* Строка «Показаны первые N из M» — ТОЛЬКО когда показано меньше целого (D2 F-06,
              `50` §1: один счёт — одна формулировка; при `shown == total` объявлять частичное нельзя). */}
          {view.status === "ok" && view.shown < view.total ? (
            <QueueNote>{t("PhoneWebQueueMoreFormat", view.shown, view.total)}</QueueNote>
          ) : null}

          {remove.outcome.kind === "removed" || remove.outcome.kind === "gone" ? (
            <p className="dp-status" role="status">
              {remove.outcome.words}
            </p>
          ) : null}
          {remove.outcome.kind === "failed" ? (
            <div className="dp-error-block" role="alert">
              <p>{remove.outcome.words}</p>
              <div className="dp-actions">
                <button type="button" className="dp-quiet" onClick={remove.retry}>
                  {t("PhonePageRepeatButton")}
                </button>
              </div>
            </div>
          ) : null}

          {/* Итог «отправить» и правки — ОДНОЙ строкой: оба действия живут в этом же пункте. */}
          {steer.outcome.kind === "done" || steer.outcome.kind === "failed" ? (
            <p className="dp-status" role="status">
              {steer.outcome.words}
            </p>
          ) : null}
          {steer.outcome.kind === "failed" ? (
            <div className="dp-actions">
              <button type="button" className="dp-quiet" onClick={steer.retry}>
                {t("PhonePageRepeatButton")}
              </button>
            </div>
          ) : null}
          {/* DEF-188 (волна долгов, t5): ПОКА дверь не ответила на «Сохранить», пустоты нет —
              на месте строки исхода стоит слово ожидания из t2. Исход встанет туда же после ответа. */}
          {edit.savingId !== null ? (
            <p className="dp-status" role="status" data-queue-saving={edit.savingId}>
              {t("PhoneWebQueueSaving")}
            </p>
          ) : null}

          {edit.outcome.kind === "done" || edit.outcome.kind === "failed" ? (
            <p className="dp-status" role="status">
              {edit.outcome.words}
            </p>
          ) : null}
          {edit.outcome.kind === "failed" ? (
            <div className="dp-actions">
              <button type="button" className="dp-quiet" onClick={edit.retry}>
                {t("PhonePageRepeatButton")}
              </button>
            </div>
          ) : null}
        </div>
      ) : null}

      {/* СВЁРНУТАЯ СТРОКА — ЧИП 36 px (B 14.12 ~21:38, макет rational-b-composer): «В очереди»,
          бейдж-число и шеврон; зазор 8 до композера даёт `.dp-queue`. Орган 44 по ВЫСОТЕ —
          невидимое расширение `::after` (визуал 36 — решение владельца); текст для читалки —
          одна связная фраза «В очереди: N» (sr-only), визуальный чип `aria-hidden`. */}
      {count !== null ? (
        <button
          type="button"
          className="dp-queue-row"
          aria-expanded={expanded}
          // D13-4 (R3): `aria-controls` — ТОЛЬКО когда панель есть в DOM.
          aria-controls={expanded ? panelId : undefined}
          onClick={() => onOpenChange(!open)}
        >
          <span className="dp-queue-chip" aria-hidden="true">
            <span className="dp-queue-label">{t("PhoneWebQueueChip")}</span>
            <span className="dp-queue-count dp-queue-badge">{count}</span>
            {expanded ? (
              <IconChevronDown className="dp-queue-chevron" aria-hidden="true" />
            ) : (
              <IconChevronUp className="dp-queue-chevron" aria-hidden="true" />
            )}
          </span>
          <span className="dp-visually-hidden">{t("PhoneWebInboxFormat", count)}</span>
        </button>
      ) : null}
    </section>
  );
}
