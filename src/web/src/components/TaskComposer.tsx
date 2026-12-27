// ВВОД ЗАДАЧИ: зацеп шторки снизу + поднятый лист (D11 §2, слово владельца 12.11.2026: «избавиться
// полностью от шарика и перейти на всплывающую шторку снизу вызываемую зацепом и свайпом вверх»).
// ШАРИКА БОЛЬШЕ НЕТ: ни компонента, ни перетаскивания, ни записи позиции, ни клампа пары (DEF-148
// снимается вместе с шаром; DEF-126 «короткий медленный жест» — тоже — чинить нечего).
//
// Почему так, а не «поле в потоке»: лента S1 держится за живой конец (`nearBottom`,
// `scrollTo(0, scrollHeight)`), а человек формулирует задачу именно там. Свёрнутое состояние отвечает
// «я здесь» полосой-зацепом во всю ширину: промахнуться нельзя, и она же читается как край шторки.
//
// Правила, которые держатся здесь:
//   * свёрнутое состояние — `.dp-bottom` (портал в `body`): ручка 40×4 + шеврон ВВЕРХ, высота 44,
//     цель во всю ширину, имя `PhoneWebTaskTitle`, `aria-expanded`/`aria-controls`. Строка исхода —
//     `.dp-handle-note` НАД зацепом (успех и счёт гаснут за 5 с, отказ не гаснет);
//   * лист открывают ТАП и СВАЙП ВВЕРХ ≥ 24 px (порог — наше число, D11 §2.2; жест — ВТОРОЙ путь,
//     первый — видимый зацеп: скрытых жестов не заводим);
//   * лист закрывают «свернуть», свайп ВНИЗ ≥ 64 px по его верхней полосе, `Esc` и «назад»;
//     `prefers-reduced-motion` — без следования за пальцем и без анимации;
//   * высота `--dp-sheet-h` — СВОЯ переменная поднятого листа (иначе страница прыгала бы на его высоту
//     в момент раскрытия); запас же снизу (`.dp-bottom`) измеряет экран сессии — `useBottomReserve`;
//   * поднятый лист берёт `--dp-keyboard-inset` и `100dvh` (DEF-089: `bottom: 0` layout-вьюпорта
//     уводил поле под клавиатуру);
//   * фокус: раскрытие — в поле, закрытие — обратно на зацеп; страница под скримом инертна
//     (`inert` ставит экран сессии через `onSheetOpenChange`);
//   * Enter в поле — ОТПРАВКА черновика (существующим путём `onSend` → очередь), Shift+Enter —
//     перенос строки; ввод иероглифов/диакритики безопасен: во время `composition` Enter НЕ отправляет
//     [B 14.12 ~21:38: один правый слот, а очередь во время хода остаётся через Enter]; черновик и его
//     ключи не меняются.
//
// «Новая задача» (`/?new=1`) — тот же компонент В ПОТОКЕ (`mode="inline"`): там поле и есть страница,
// и прятать его под лист значило бы показать человеку пустой экран.
//
// ── ФОТО (S3b-UI, замороженный вид `00-spec.md` §1 A/C/D) ────────────────────────────────────────
//   * СКРЕПКА — ВНУТРИ поля, без рамки-кнопки, 44×44, по центру по вертикали (при росте поля 2…6
//     строк остаётся в середине). Нажатие — СРАЗУ системный пикер: `<input type=file accept="image/*"
//     multiple>` без `capture`. Своего листа «Откуда фото» НЕТ, камеру и кружки мультивыбора рисует
//     Android (R4, `A-sys-cam`; `Af` = нет);
//   * ЛЕНТА 48 — ВСЕГДА, даже для одного фото (R4, `D1-rail1`): 48×48, крестик 24 НА ФОТО, до 5,
//     плитка «до 5 фото», когда есть место. Строк «Фото · N КБ», «Убрать» и «Фото готово к отправке»
//     НЕТ — они ушли из вида вместе с отдельной строкой вложения;
//   * тап по фото — ПРОСМОТР на весь экран: счётчик, стрелки 44, корзина 44 в шапке; ВНИЗ —
//     УБРАТЬ фото (композер, не закрыть). Подсказок жестов НЕТ (слово владельца R3/R4);
//   * ПОЛЕ — 2 строки по умолчанию (min-height 66 = 2 × 24 line-height + 16 отбивок + 2 рамки),
//     растёт до 6 строк тем же авто-ростом; правило одно на сессию, «Новую задачу» и правку.
//
// Почему корзина в шапке просмотра: жест «вниз» — не единственный путь (WCAG 2.5.1 «Pointer
// Gestures»); стрелки — тот же запас для листания серии (WCAG 2.5.1), свайп остаётся вторым путём.

import {
  useEffect,
  useRef,
  useState,
  type ChangeEvent,
  type KeyboardEvent as ReactKeyboardEvent,
  type PointerEvent as ReactPointerEvent,
  type RefObject,
} from "react";
import { createPortal } from "react-dom";
import {
  IconChevronDown,
  IconChevronRight,
  IconChevronUp,
  IconClose,
  IconPaperclip,
  IconSend,
  IconStop,
} from "./icons";
import { PhotoViewer, usePhotoAttachments, type ViewerPhoto } from "./PhotoViewer";
import { useKeyboardInset } from "../hooks/useKeyboardInset";
import { TASK_COUNTER_RATIO, TASK_TEXT_MAX } from "../config";
import { checkTaskText } from "../model/task";
import { PHOTO_MAX } from "../model/attachment";
import type { DraftApi } from "../hooks/useDraft";
import type { PreparedPhoto, PhotoApi } from "../hooks/usePhoto";
import type { T } from "../words";

export type ComposerStatus = {
  /** Слова строки исхода ("" — строки нет, слот пустой, но своего места не отдаёт). */
  words: string;
  /** `ok` — свершившийся факт; `quiet` — «идёт»/«уже не работает»; `danger` — отказ. */
  tone: "quiet" | "ok" | "danger";
  /** «В очереди: N» — только когда очередь прочитана; иначе строки нет. */
  inbox: number | null;
};

export type StopPanel = {
  label: string;
  busy: boolean;
  onStop: () => void;
};

export type TaskComposerProps = {
  t: T;
  /** Префикс `id` полей — на экране сессии и на «Новой задаче» они разные. */
  idPrefix: string;
  /** Заголовок блока: `h1` на экране «Новая задача» (`PhoneWebTaskNew`), `h2` в сессии. */
  headingLevel: 1 | 2;
  /** Пояснение под заголовком (только экран «Новая задача» — `PhoneWebTaskNewNote`). */
  note: string | null;
  draft: DraftApi;
  sending: boolean;
  status: ComposerStatus;
  /**
   * ОТПРАВКА — ВСЕГДА В ОЧЕРЕДЬ (t4, находка 3 владельца): у композера больше НЕТ выбора режима,
   * и `steer` отсюда не уходит никогда. Вклиниться можно только «отправить» у пункта очереди
   * (`QueueSection`), где у действия есть свой id пункта.
   */
  onSend: () => void;
  /**
   * Ярлык главной кнопки: `PhonePageRepeatButton`, когда текст не менялся после отказа (это ПОВТОР
   * той же попытки с тем же `requestId`), иначе `PhoneWebTaskSend`.
   */
  primaryLabel: "PhoneWebTaskSend" | "PhonePageRepeatButton";
  /** Каким словом назван блок: `PhoneWebTaskTitle` в сессии, `PhoneWebTaskNew` на новом экране. */
  headingKey: "PhoneWebTaskTitle" | "PhoneWebTaskNew";
  /** Строка стопа: только экран сессии и только пока ход идёт и нет карточки вопроса. */
  stop: StopPanel | null;
  /**
   * Соединение НЕ в ONLINE (трек A — единое состояние соединения): ввод и локальная очередь
   * активны, стоп погашен. Само состояние здесь НЕ вычисляется: экран передаёт
   * `offline={!online}` из подписки на store соединения (`useConnection`).
   */
  offline?: boolean;
  /**
   * DEF-314: лента сама держит низ (`SessionScreen`: `stick` — «человек у низа»). Передан — хук
   * ввода не возвращает якорь фокуса: выше низа (`stick.current=false`) ввод/клавиатура не двигают
   * ленту, у низа (`true`) держится низ. Без него («Новая задача») остаётся прежний возврат к якорю.
   */
  stick?: RefObject<boolean>;
  /** Ссылка на секцию в потоке — только для `inline` («Новая задача»); в режиме шторки не нужна. */
  barRef?: RefObject<HTMLElement | null>;
  /** Заголовок блока — точка входа читалки: экран ставит сюда фокус (F-A, L4/R3). */
  headingRef?: RefObject<HTMLHeadingElement | null>;
  /** `sheet` — сессия: зацеп внизу + поднятый лист; `inline` — полоса в потоке. */
  mode?: "sheet" | "inline";
  /** Компактная полоса сессии (вариант A): одна строка «скрепка · поле · стоп/отправить». */
  compact?: boolean;
  /** Открытость поднятого листа: экран делает остальную страницу инертной. */
  onSheetOpenChange?: (open: boolean) => void;
  /**
   * ФОТО (S3b-UI) — только в сессии (дверь D1 принимает вложение, «Новая задача» — нет):
   * `null` означает «вложений здесь нет вовсе», и на экране не появляется ни скрепки, ни ленты.
   */
  photo: PhotoApi | null;
  /**
   * ДОВОД ОСТАЛСЯ РАДИ ВЫЗОВОВ, ОРГАНА НЕТ (t4, находка 3 владельца): стрелка вклинивания из
   * композера убрана, и довод больше не читается. Вклиниться можно только «отправить» у пункта
   * очереди (`QueueSection`); отправка композера всегда идёт в очередь (`mode = queue`).
   */
  canSteer?: boolean;
  /** Отправка принята (D1/D2): лист закрывается сам — человеку больше нечего вводить.
   *  Отказ сюда НЕ приходит: текст и лист остаются на месте (слово владельца 11.11.2026). */
  accepted?: boolean;
  /**
   * РЕЖИМ ПРАВКИ ПУНКТА ОЧЕРЕДИ (S3b-UI, t9): ТОТ ЖЕ лист, другое содержимое и действия.
   * `null`/нет довода — лист работает как композер задачи.
   *
   * Почему тот же лист: замороженный вид (`C-edit-full`) — правка есть ПОЛНЫЙ композер (текст, поле
   * в 2 строки, лента фото, «Отмена/Сохранить»), а не второе окно. ТЕКСТОВЫЙ пункт правит движок
   * `edit` (он берёт только текст); ФОТО-пункт калитка ПЕРЕСОЗДАЁТ заново (вариант B, t3/t4):
   * читает те же кадры, ставит новый пункт и убирает старый — поэтому лист фото только показывает.
   */
  edit?: EditPanel | null;
  /**
   * S6: ОБЯЗАТЕЛЬНЫЙ ВЫБОР ПРОСТРАНСТВА — только на «Новой задаче».
   * `null`/нет довода — композер сессии: пространство у сессии уже есть, и выбирать нечего.
   * Слово владельца 16.11.2026 (опрос r1, F): композер тот же, «добавляется только рабочее
   * пространство» — поэтому не новый композер, а одна строка над полем.
   */
  space?: SpaceBlock | null;
};

/**
 * Строка «Пространство» над полем задачи. Значение — имя пространства или слова «Выберите
 * пространство»; причина, почему отправить нельзя, стоит и здесь, и в строке исхода (одна правда).
 */
export type SpaceBlock = {
  /** Подпись строки (`PhoneWebTaskSpaceLabel`). */
  label: string;
  /** Видимое значение: имя пространства или слово обязательности. */
  value: string;
  /** Выбор есть: без него кнопка отправки НЕ работает. */
  selected: boolean;
  /** Пояснение под строкой (пространств нет вовсе) — пустая строка, когда пояснять нечего. */
  note: string;
  /** Открыть лист выбора; орган-источник нужен, чтобы вернуть в него фокус. */
  open: (from: HTMLElement | null) => void;
};
/** Всё, что нужно листу правки от экрана: пункт, его фото, итог и два действия. */
export type EditPanel = {
  /** Сессия пункта: ею читаются миниатюры фото (дверь вложения, t5). */
  sessionId: string;
  itemId: string;
  /** Текст пункта на момент открытия — по нему видно, менял ли человек что-нибудь. */
  text: string;
  /** Фото пункта: id и тип (байты читает тот же `PhotoViewer`). */
  photos: readonly { id: string; mediaType: string }[];
  /**
   * ОТКАЗ СЛОВАМИ (t2, t4): фото-пункт калитка пересоздаёт заново (вариант B), и отказ поставить
   * новый живёт ЗДЕСЬ, в слоте листа, — лист открыт, текст не затёрт, старый пункт на месте.
   * Успех и частичный исход («оба в очереди») лист не держат: они говорят строкой исхода под очередью.
   */
  refusal: string;
  saving: boolean;
  onSave: (text: string) => void;
  onCancel: () => void;
};

/** Тело ввода без обвязки — одно и то же в полосе «Новой задачи» и в поднятом листе. */
type ComposerBodyProps = Omit<
  TaskComposerProps,
  "barRef" | "mode" | "onSheetOpenChange" | "edit"
> & {
  /** Открыт просмотр фото (`null` — закрыт): состояние живёт выше, чтобы лист стал инертным. */
  viewer: number | null;
  /** Открыть/закрыть просмотр; элемент-источник нужен, чтобы вернуть в него фокус. */
  onViewer: (index: number | null, from?: HTMLElement | null) => void;
  /** Орган, которым открыли просмотр: передаётся в `PhotoViewer` (F-04a, лист уже инертен). */
  viewerFrom: HTMLElement | null;
};

/**
 * ВЕРНУТЬ ФОКУС НА ОРГАН, С КОТОРОГО ОТКРЫЛИ ПРОСМОТР, — ПОСЛЕ снятия `inert` (t29).
 *
 * Лист (сессии и правки) на время просмотра инертен, и снимается это СЛЕДУЮЩИМ выводом: попытка
 * фокуса в тот же кадр уходит в пустоту, и человек остаётся в `body`. Поэтому пробуем несколько
 * кадров — тем же приёмом, что `focusHandle` у зацепа.
 */
function focusBack(from: HTMLElement | null): void {
  if (from === null) return;
  const attempt = (left: number) => {
    from.focus();
    if (document.activeElement !== from && left > 0) {
      window.setTimeout(() => attempt(left - 1), 20);
    }
  };
  window.requestAnimationFrame(() => attempt(8));
}

/** Порог свайпа ВВЕРХ по зацепу (D11 §2.2 — нормы нет, число наше). */
const SWIPE_UP_PX = 24;
/** |dx| больше этого — жест горизонтальный (строка ленты, карусель): лист он не открывает. */
const SWIPE_AXIS_PX = 24;
/** Порог свайпа ВНИЗ по верхней полосе листа (D11 §2.2 — тоже наше число). */
const SWIPE_DOWN_PX = 64;
/** Выезд/возврат листа — одно число D4 («90» №31: орган 150 мс). */
const SHEET_MOTION_MS = 150;
/** Сколько строк поле растёт само (R2, слово владельца 11.11.2026). */
const MAX_INPUT_ROWS = 6;

/** `prefers-reduced-motion: reduce` — лист не следует за пальцем и не анимируется (D11 §2.2, `80` Ш-40). */
function reducedMotion(): boolean {
  return window.matchMedia("(prefers-reduced-motion: reduce)").matches;
}

/** Готовое фото — в `src` картинки: байты уже наши (data:-префикс несёт только просмотр). */
function photoSrc(item: PreparedPhoto): string {
  return `data:${item.mediaType};base64,${item.data}`;
}

function ComposerBody({
  t,
  idPrefix,
  headingLevel,
  headingKey,
  headingRef,
  note,
  draft,
  sending,
  status,
  onSend,
  primaryLabel,
  stop,
  photo,
  viewer,
  onViewer,
  viewerFrom,
  space = null,
  offline = false,
  stick,
}: ComposerBodyProps) {
  // ФОТО ВЗЯТО — пустой текст больше не «пусто»: фото без текста законно (контракт §2.1).
  // ФОТО НЕ ГОТОВО (идёт готовка или файл отказан) — отправка погашена: иначе ушёл бы текст без
  // фото (F-05) или старое фото под новым отказом (F-04). Причина — в слоте исхода.
  const hasPhoto = photo !== null && photo.photos.length > 0;
  const photoBusy = photo !== null && (photo.preparing || photo.problem !== "");
  const blocked = space !== null && !space.selected;
  const check = checkTaskText(draft.text, sending, hasPhoto, photoBusy, blocked);
  // СЧЁТЧИК ЗНАКОВ — ТОЛЬКО ПРИ >80% ЛИМИТА (вердикт B 14.12 ~21:38): до порога он молчит
  // и не занимает ни строки, ни внимания; предел при этом остаётся виден числом, когда близок.
  const showCounter = check.length > TASK_TEXT_MAX * TASK_COUNTER_RATIO;
  const Heading = headingLevel === 1 ? "h1" : "h2";
  const inputId = `${idPrefix}-task`;
  const counterId = `${idPrefix}-task-counter`;
  const statusId = `${idPrefix}-task-status`;
  const reason = blocked
    ? t("PhoneTaskWorkspaceRequired")
    : check.empty
      ? t("PhoneTaskEmpty")
      : check.tooLong
        ? t("PhoneTaskTooLongFormat", TASK_TEXT_MAX)
        : sending
          ? t("PhoneTaskBusy")
          : "";

  // Клавиатура телефона: лист над ней и возврат прокрутки, если браузер дёрнул её при наборе.
  // Хук живёт здесь, а не в листе: он монтируется вместе с полем и снимает переменную за собой.
  const fieldRef = useRef<HTMLTextAreaElement | null>(null);
  useKeyboardInset(fieldRef, stick);

  // ENTER = ОТПРАВКА (существующий путь `onSend`, всегда очередь); Shift+Enter — перенос строки.
  // IME-SAFE (MWG ime-safe-enter-submit): во время состава Enter принадлежит вводу и НЕ отправляет.
  // Chrome/Android отдают `isComposing` и keyCode 229; Safari присылает Enter-подтверждение состава
  // уже ПОСЛЕ `compositionend` — поэтому короткая пауза после конца состава тоже не отправляет.
  const composing = useRef(false);
  const composeEnded = useRef<number | null>(null);

  const onCompositionStart = () => {
    composing.current = true;
    if (composeEnded.current !== null) {
      window.clearTimeout(composeEnded.current);
      composeEnded.current = null;
    }
  };

  const onCompositionEnd = () => {
    composing.current = false;
    composeEnded.current = window.setTimeout(() => {
      composeEnded.current = null;
    }, 100);
  };

  const onKeyDown = (event: ReactKeyboardEvent<HTMLTextAreaElement>) => {
    if (event.key !== "Enter" || event.shiftKey || event.ctrlKey || event.altKey || event.metaKey) {
      return;
    }
    if (
      event.nativeEvent.isComposing ||
      composing.current ||
      composeEnded.current !== null ||
      event.keyCode === 229
    ) {
      return;
    }
    // Пустое/слишком длинное/занятое поле: Enter не вставляет перенос — причину говорит слот.
    event.preventDefault();
    if (check.canSend) onSend();
  };

  // ПОЛЕ РАСТЁТ ПО СОДЕРЖИМОМУ до потолка в 6 строк (R2, слово владельца 11.11.2026: «поле узкое при
  // длинном тексте»). Потолок считается из НАСТОЯЩИХ line-height и отбивок поля, а не из магии;
  // выше потолка поле скроллится само, а лист (flex + max-height:100dvh) растёт вместе с полем,
  // и `--dp-sheet-h` пересчитывается тем же ResizeObserver, что и раньше.
  // ПОЛ ПО УМОЛЧАНИЮ — 2 СТРОКИ (R4 `Field-2-session`/`Field-2-new`): это `min-height: 66px` в CSS
  // (2 × 24 line-height + 16 отбивок + 2 рамки), а не `rows`, — иначе браузерный `rows` спорил бы
  // с авто-ростом и с этим же числом в правке (t8/t9).
  // АВТО-РОСТ: НАТИВНЫЙ `field-sizing: content` (Chrome 123+), когда браузер умеет, — высоту считает
  // он сам (CSS держит min-height 44/66 и потолок 132/168), а JS не пишет inline-высоту. Иначе —
  // прежний запасной путь: line-height × 6 + отбивки/рамки; потолок и скролл ставит скрипт.
  // Флаг `data-field-sizing="content"` ставит ЭТОТ КОД, поэтому CSS-правило не спорит с fallback
  // (в проверке подменой `CSS.supports` запасной путь воспроизводится).
  useEffect(() => {
    const field = fieldRef.current;
    if (field === null) return;
    const native =
      typeof CSS !== "undefined" &&
      typeof CSS.supports === "function" &&
      CSS.supports("field-sizing", "content");
    if (native) {
      field.dataset.fieldSizing = "content";
      field.style.removeProperty("height");
      field.style.removeProperty("overflow-y");
      return;
    }
    delete field.dataset.fieldSizing;
    const grow = () => {
      const style = window.getComputedStyle(field);
      const line = Number.parseFloat(style.lineHeight) || 22;
      const padding =
        (Number.parseFloat(style.paddingTop) || 0) + (Number.parseFloat(style.paddingBottom) || 0);
      const border =
        (Number.parseFloat(style.borderTopWidth) || 0) +
        (Number.parseFloat(style.borderBottomWidth) || 0);
      const max = Math.round(line * MAX_INPUT_ROWS + padding + border);
      field.style.height = "auto";
      const content = field.scrollHeight + border;
      field.style.height = `${Math.min(content, max)}px`;
      field.style.overflowY = content > max ? "auto" : "hidden";
    };
    grow();
    // Сгиб/поворот меняет ШИРИНУ поля, а с ней — переносы и высоту; нативный путь делает это сам,
    // запасной пересчитывает. Наблюдаем высоту тоже (её меняет наш `grow`), поэтому реагируем только
    // на смену ширины — иначе был бы цикл ResizeObserver.
    let width = field.clientWidth;
    const observer = new ResizeObserver(() => {
      if (field.clientWidth === width) return;
      width = field.clientWidth;
      grow();
    });
    observer.observe(field);
    return () => observer.disconnect();
  }, [draft.text]);

  // DEF-319 (живая находка 15.12 ~16:16): восстановленный черновик читается С НАЧАЛА. Присвоение
  // value (React/браузер) ставит каретку в КОНЕЦ; фокус/тап прокручивает поле к каретке — верх
  // текста срезан (замер 320: scrollTop 2410 из 2410, scrollHeight 2542 при clientHeight 132).
  // Ставим каретку и скролл в начало: поле показывает первые строки, дальше — скролл внутри (авто-рост
  // держит потолок 132). Выбор назван: курсор и скролл — В НАЧАЛЕ восстановленного текста.
  useEffect(() => {
    if (!draft.restored) return;
    const field = fieldRef.current;
    if (field === null) return;
    field.setSelectionRange(0, 0);
    field.scrollTop = 0;
  }, [draft.restored]);

  // ── ФОТО (S3b-UI) ───────────────────────────────────────────────────────────────────────────
  // ОДНО системное поле выбора: сетку, камеру первой и кружки мультивыбора рисует Android
  // (`accept` — только картинки, `multiple` — до пяти за раз, `capture` НЕТ: иначе система открыла бы
  // камеру вместо пикера, а слово владельца — «системный пикер с камерой ПЕРВОЙ в сетке»).
  const fileRef = useRef<HTMLInputElement | null>(null);
  const attachRef = useRef<HTMLButtonElement | null>(null);

  /** «Убрать» одно фото: фокус — на скрепку (одно правило с выбором файла, F-06). */
  const removePhoto = (id: string) => {
    photo?.remove(id);
    window.requestAnimationFrame(() => attachRef.current?.focus());
  };

  /**
   * Файлы выбрала СИСТЕМА (пикер, камера — его первая плитка). Значение поля сбрасываем сразу:
   * без этого выбор ТОГО ЖЕ файла второй раз не дал бы `change`.
   */
  const onFiles = (event: ChangeEvent<HTMLInputElement>) => {
    const files = Array.from(event.target.files ?? []);
    event.target.value = "";
    if (files.length === 0 || photo === null) return;
    photo.choose(files);
    // F-06: фокус не теряется в `body`, он уходит на скрепку (то же правило, что после «Убрать»).
    window.requestAnimationFrame(() => attachRef.current?.focus());
  };

  /**
   * ОДИН глашатай (90 №21). Порядок — от важного к пустому (F-07 ревью t8):
   * отказ фото → отправка → готовка → слова задачи → ЦЕНА СТОПА → причина кнопки → предел ленты.
   * Предел стоит последним: он не «готово», а причина рядом с погашенной скрепкой, и цена стопа
   * обязана стоять до органа (`60-states.md` §6).
   */
  const slot: { words: string; tone: "quiet" | "ok" | "danger"; className?: string } =
    photo !== null && photo.problem !== ""
      ? { words: photo.problem, tone: "danger" }
      : sending && hasPhoto
        ? { words: t("PhoneWebPhotoSending"), tone: "quiet" }
        : photo !== null && photo.preparing
          ? { words: t("PhoneWebPhotoPreparing"), tone: "quiet" }
          : status.words !== ""
            ? { words: status.words, tone: status.tone }
            : reason !== ""
              ? { words: reason, tone: "quiet", className: "dp-composer-reason" }
              : photo !== null && photo.full
                ? {
                    words: t("PhoneWebPhotoLimitFormat", photo.photos.length, PHOTO_MAX),
                    tone: "quiet",
                  }
                : { words: "", tone: "quiet" };

  // Заголовок блока вынесен в переменную: он нужен и как имя листа, и в обычном виде.
  // В сессии (h2) он СКРЫТ визуально: блок назван подписью поля «Что сделать», а лишняя строка
  // стоит бюджета. На «Новой задаче» (h1) он ВИДИМ — это имя страницы.
  const heading = (
    <Heading
      className={headingLevel === 2 ? "dp-visually-hidden" : undefined}
      id={`${idPrefix}-task-title`}
      ref={headingRef}
      // F-A (L4/R3): заголовок получает фокус программно — без `tabIndex={-1}` `focus()` на нём
      // ничего не делает (нефокусируемый элемент), и на «Новой задаче» фокус оставался в `body`.
      tabIndex={-1}
    >
      {t(headingKey)}
    </Heading>
  );

  /** Скрепка погашена: идёт готовка/отправка или лента уже полна (5 из 5). */
  const attachOff = sending || (photo !== null && (photo.preparing || photo.full));

  // ── ДВЕ КНОПКИ ВСЕГДА (вердикт №2 владельца 15.12, макеты composer-idle/running) ──────────────────
  // СТОП и ОТПРАВИТЬ рядом, обе 44×44; стоп серым/disabled, когда останавливать нечего (простой,
  // вопрос, нет ONLINE), и красным в ходе. Отправка активна, когда есть что отправить, и всегда
  // идёт в очередь (`onSend` → `task.send("queue")`); Enter делает то же и IME-safe.
  const stopLabel = stop === null ? t("PhoneWebStop") : stop.label;
  const stopOff = stop === null || stop.busy || offline;
  /** Нажатие видно уже на pointerdown (не ждём click): `:active` плюс этот флаг для касания. */
  const [pressed, setPressed] = useState<"stop" | "send" | null>(null);
  const pressStart = (which: "stop" | "send") => (event: ReactPointerEvent<HTMLButtonElement>) => {
    if (event.currentTarget.disabled) return;
    setPressed(which);
  };
  const pressEnd = () => setPressed(null);

  return (
    <>
      {heading}

      {note !== null ? <p className="dp-note">{note}</p> : null}

      {/* S6: СТРОКА «ПРОСТРАНСТВО» — над полем, до подписи поля и счётчика (`31` §4.3: подпись
          над полем). Обязательный выбор стоит ЗДЕСЬ, а не в меню скрепки: его видно ДО того,
          как человек начал писать (`60` §1). Нажатие — наша нижняя шторка со списком. */}
      {space !== null ? (
        <div className="dp-space">
          <button
            type="button"
            className="dp-space-row"
            aria-label={`${space.label}: ${space.value}`}
            onClick={(event) => space.open(event.currentTarget)}
          >
            <span className="dp-space-label">{space.label}</span>
            <span
              className={space.selected ? "dp-space-value" : "dp-space-value dp-space-value-empty"}
            >
              {space.value}
            </span>
            <IconChevronRight className="dp-space-chevron" aria-hidden="true" />
          </button>
          {space.note !== "" ? <p className="dp-note">{space.note}</p> : null}
        </div>
      ) : null}

      {/* Подпись поля и счётчик — одной строкой: обе нужны ДО набора. Скрепки здесь больше нет:
          она ВНУТРИ поля (R4, `A-sys-cam`), по центру по вертикали — так поле и орган читаются
          одной поверхностью, а при росте до 6 строк скрепка остаётся в середине. */}
      <p className="dp-composer-meta">
        <label className="dp-composer-label" htmlFor={inputId}>
          {t("PhoneWebTaskLabel")}
        </label>
        {showCounter ? (
          <span className="dp-composer-counter" id={counterId}>
            {t("PhoneWebTaskCounterFormat", check.length)}
          </span>
        ) : null}
        {/* СТРЕЛКИ ВКЛИНИВАНИЯ В КОМПОЗЕРЕ НЕТ (t4, находка 3 владельца): отправка всегда в ОЧЕРЕДЬ
            (`queue`, кнопка ниже), а вклиниться можно только «отправить» у пункта очереди (QueueSection).
            При идущем ходе текст и фото тем более не уходят в steer — тот же путь, что в спящем. */}
      </p>

      {draft.restored ? (
        <p className="dp-composer-draft">
          <span>{t("PhoneWebDraftRestored")}</span>
          <button
            type="button"
            className="dp-link-button"
            onClick={() => {
              draft.discard();
              fieldRef.current?.focus();
            }}
          >
            {t("PhoneWebDraftDiscard")}
          </button>
        </p>
      ) : null}

      {/* СКРЕПКА ВНУТРИ ПОЛЯ: без рамки-кнопки, обычная иконка, цель 44×44, по центру по
          вертикали (`top: 50%` + `translateY(-50%)`). Поле справа отдаёт ей 56 px отбивки, чтобы
          текст не уезжал под значок. `aria-disabled` — когда влезать некуда или идёт готовка:
          причина в этом случае стоит словами в слоте. */}
      <div className="dp-composer-field">
        <textarea
          id={inputId}
          className="dp-textarea dp-composer-input"
          ref={fieldRef}
          rows={1}
          value={draft.text}
          aria-describedby={showCounter ? `${counterId} ${statusId}` : statusId}
          enterKeyHint="send"
          onKeyDown={onKeyDown}
          onCompositionStart={onCompositionStart}
          onCompositionEnd={onCompositionEnd}
          onChange={(event) => draft.setText(event.target.value)}
        />
        {photo !== null ? (
          <>
            <button
              type="button"
              ref={attachRef}
              className="dp-composer-attach"
              aria-label={t("PhoneWebPhotoAttach")}
              aria-disabled={attachOff}
              onClick={attachOff ? undefined : () => fileRef.current?.click()}
            >
              <IconPaperclip aria-hidden="true" />
            </button>
            {/* ОДНО поле выбора: `multiple` — системный мультивыбор, `capture` НЕТ — открывается
                пикер (камера в нём первая, рисует система). `tabIndex={-1}`: поле скрыто и не
                должно попадать в ловушку Tab листа. */}
            <input
              ref={fileRef}
              type="file"
              accept="image/*"
              multiple
              tabIndex={-1}
              hidden
              onChange={onFiles}
            />
          </>
        ) : null}
      </div>

      {/* ЛЕНТА 48 — ВСЕГДА, даже для одного фото (R4, `D1-rail1`). Крестик 24 стоит НА фото; цель
          органа 32 (визуал 24): это решение капитана 14.11.2026 — 44 здесь не влезает и было бы
          новым видом. Плитка «до 5 фото» — ёмкость ленты, а не подсказка жеста (t4 §2). */}
      {photo !== null && photo.photos.length > 0 ? (
        <div className="dp-composer-rail">
          {photo.photos.map((item, index) => (
            <span className="dp-composer-photo" key={item.id}>
              <button
                type="button"
                className="dp-composer-open"
                onClick={(event) => onViewer(index, event.currentTarget)}
              >
                {/* Имя органа — счёт серии: «1 из 3» без нового ключа и без видимого текста. */}
                <img
                  src={photoSrc(item)}
                  alt={t("PhoneWebPhotoCounterFormat", index + 1, photo.photos.length)}
                />
              </button>
              <button
                type="button"
                className="dp-composer-remove"
                aria-label={t("PhoneWebPhotoRemove")}
                onClick={() => removePhoto(item.id)}
              >
                <span className="dp-composer-remove-dot" aria-hidden="true">
                  <IconClose aria-hidden="true" />
                </span>
              </button>
            </span>
          ))}
          {photo.photos.length < PHOTO_MAX ? (
            <span className="dp-composer-more">{t("PhoneWebPhotoUpToFormat", PHOTO_MAX)}</span>
          ) : null}
        </div>
      ) : null}

      {/* Просмотр живёт выше листа (портал в `body`): лист под ним инертен, `Esc` закрывает
          просмотр, а не лист. Здесь только место в разметке — открывает его тело листа. */}

      {/* Подписи-комментария «Текст уйдёт на компьютер» НЕТ: слово владельца 10.11.2026 —
          пояснение лишнее, карточка 32a (05a/05b) требует «строки нет». Функции понятны сами. */}

      {/* СТРОКА ЦЕНЫ И ИСХОДА — перед рядом кнопок (ремонт t14, F-1): цену стопа человек читает ДО
          нажатия (`60-states.md` §4а). Высота фиксирована, содержимое меняется. */}
      {/* Строка исхода — только когда есть что сказать: пустая не занимает высоту. */}
      {slot.words !== "" ? (
        <p
          className={
            slot.tone === "danger" ? "dp-composer-slot dp-composer-slot-danger" : "dp-composer-slot"
          }
          id={statusId}
          role="status"
        >
          {slot.words !== "" ? <span className={slot.className}>{slot.words}</span> : null}
          {status.inbox !== null ? (
            <>
              {" "}
              <span className="dp-composer-inbox">{t("PhoneWebInboxFormat", status.inbox)}</span>
            </>
          ) : null}
        </p>
      ) : null}

      {/* ВЕРДИКТ №2 ВЛАДЕЛЬЦА 15.12 (утверждённые макеты composer-idle.html / composer-running.html):
          ОБЕ кнопки рядом и ВСЕГДА — СТОП и ОТПРАВИТЬ (44×44, иконки). Стоп погашен (disabled),
          когда останавливать нечего: простой, карточка вопроса, нет ONLINE; во время хода он
          красный и доступен. Отправка активна, когда есть что отправить, и всегда идёт в очередь
          (`onSend` → `task.send("queue")`); в ходе она тоже доступна. Enter в поле (enterkeyhint="send",
          IME-safe) уходит тем же путём. Так клавиатурная отправка согласована с видимой кнопкой.
          Прежний rational-B (один слот, DEF-298/296-idle) этим вердиктом заменён. */}
      <div className="dp-actions dp-composer-actions">
        <button
          type="button"
          className="dp-quiet dp-composer-stop-button"
          data-pressed={pressed === "stop" ? "true" : undefined}
          title={stopLabel}
          disabled={stopOff}
          onPointerDown={pressStart("stop")}
          onPointerUp={pressEnd}
          onPointerCancel={pressEnd}
          onPointerLeave={pressEnd}
          onClick={() => {
            pressEnd();
            if (!stopOff) stop?.onStop();
          }}
        >
          <IconStop className="dp-stop-icon" />
          <span className="dp-stop-label">{stopLabel}</span>
        </button>
        <button
          type="button"
          className="dp-primary dp-composer-send"
          data-pressed={pressed === "send" ? "true" : undefined}
          disabled={!check.canSend}
          onPointerDown={pressStart("send")}
          onPointerUp={pressEnd}
          onPointerCancel={pressEnd}
          onPointerLeave={pressEnd}
          onClick={() => {
            pressEnd();
            if (check.canSend) onSend();
          }}
        >
          <IconSend className="dp-send-icon" />
          <span className="dp-send-label">{t(primaryLabel)}</span>
        </button>
      </div>

      {draft.unavailable ? <p className="dp-note">{t("PhoneWebDraftUnavailable")}</p> : null}

      {/* Просмотр нарисован здесь же, но ПОРТАЛОМ в `body`: он выше листа по z, и лист под ним
          становится инертным (см. `TaskComposer`). Список фото — тот же, что в ленте; байты УЖЕ
          наши (data:), поэтому `status: "ready"` у всех — дверь чтения композеру не нужна.
          Стрелки ←/→ В ШАПКЕ ЕСТЬ И ЗДЕСЬ (t4, Ж-14 и отступление №36): листание серии не может
          быть только жестом (WCAG 2.5.1). Вниз в 1× — ЗАКРЫТЬ просмотр, а НЕ убрать фото
          (t4, Ж-9 / находка 5 владельца): удаление — только ✕ на плитке и корзина. */}
      {photo !== null && viewer !== null && photo.photos.length > 0 ? (
        <PhotoViewer
          t={t}
          photos={photo.photos.map((item) => ({
            id: item.id,
            src: photoSrc(item),
            status: "ready" as const,
          }))}
          index={viewer}
          onIndex={(next) => onViewer(next)}
          onRemove={(id) => photo.remove(id)}
          onClose={() => onViewer(null)}
          // Стрелки есть и в композере (Ж-14): жест — второй путь, а не единственный.
          arrows
          // ОРГАН ИЗ ОБРАБОТЧИКА (F-04a): лист под просмотром уже `inert`, и `document.activeElement`
          // к моменту эффекта пуст — передаём плитку, которой открыли, прямо сюда.
          from={viewerFrom}
          // Вниз = ЗАКРЫТЬ (Ж-8): фото остаётся в ленте, его убирает только кнопка.
          onSwipeDown={() => onViewer(null)}
        />
      ) : null}
    </>
  );
}

/**
 * ЗАЦЕП ШТОРКИ (D11 §2.2, DEF-148): нижняя полоса во всю ширину — ПОСЛЕДНИЙ орган нижнего стека.
 *
 * Сам стек (`.dp-bottom`) — не его: его держит экран (`BottomStack`), чтобы над зацепом вставали
 * очередь (W12) и вопрос (W10) ОДНИМ контейнером и в порядке разметки. Зацеп отвечает только за себя.
 *
 * 44 высотой, ручка 40×4 и `IconChevronUp` 18 — «кусочек со стрелкой, что это тянется» (слово
 * владельца 12.11.2026). Видимого слова нет: имя несёт `aria-label` существующего ключа.
 * Тап и свайп ВВЕРХ ≥ 24 px открывают лист; строка исхода живёт НАД зацепом абсолютно, поэтому
 * не меняет высоту стека (запас снизу — одно измеренное число, D11 §1.2).
 *
 * Координат здесь больше нет вовсе: полоса прибита к низу (`fixed` + `--dp-vv-inset`), поэтому
 * адресная строка и клавиатура не могут увести её за край, а прокрутка не может её сдвинуть —
 * пересчитывать нечего (R2: шарик дрожал именно на пересчётах).
 */
function Handle({
  t,
  note,
  noteTone,
  controls,
  handleRef,
  onOpen,
}: {
  t: T;
  note: string;
  noteTone: string;
  /** `id` листа, который зацеп раскрывает — для `aria-controls`. */
  controls: string;
  handleRef: RefObject<HTMLButtonElement | null>;
  onOpen: () => void;
}) {
  const from = useRef<{ x: number; y: number } | null>(null);
  /** Свайп уже открыл лист: следующий за ним `click` — не второе нажатие. */
  const swiped = useRef(false);

  const down = (event: ReactPointerEvent<HTMLButtonElement>) => {
    from.current = { x: event.clientX, y: event.clientY };
    swiped.current = false;
    // Захват указателя — удобство, а не условие жеста: синтетическое событие (проверка) приходит с
    // неактивным `pointerId`, и браузер вправе отказаться — жест от этого не ломается.
    try {
      event.currentTarget.setPointerCapture(event.pointerId);
    } catch {
      // Захвата нет — pointerup всё равно придёт на тот же орган.
    }
  };

  const up = (event: ReactPointerEvent<HTMLButtonElement>) => {
    const start = from.current;
    from.current = null;
    if (start === null) return;
    const dy = event.clientY - start.y;
    const dx = event.clientX - start.x;
    // Горизонтальный жест — не наш: лист открывает только движение вверх.
    if (dy <= -SWIPE_UP_PX && Math.abs(dx) <= SWIPE_AXIS_PX) {
      swiped.current = true;
      onOpen();
    }
  };

  return (
    <>
      {note !== "" ? (
        <p
          // Строка исхода — НАД зацепом, вне потока: она не двигает ленту и не меняет запас снизу.
          className={`dp-handle-note dp-handle-note-${noteTone}`}
          role="status"
        >
          {note}
        </p>
      ) : null}
      <button
        type="button"
        className="dp-handle"
        ref={handleRef}
        aria-label={t("PhoneWebTaskTitle")}
        aria-expanded={false}
        aria-controls={controls}
        onPointerDown={down}
        onPointerUp={up}
        onPointerCancel={() => {
          from.current = null;
        }}
        onClick={() => {
          // Свайп вверх — не нажатие: лист уже открыт, второй раз его не раскрываем.
          if (swiped.current) {
            swiped.current = false;
            return;
          }
          onOpen();
        }}
      >
        <span className="dp-handle-grip" aria-hidden="true" />
        <IconChevronUp className="dp-handle-chevron" aria-hidden="true" />
      </button>
    </>
  );
}

export function TaskComposer({
  t,
  idPrefix,
  headingLevel,
  headingKey,
  headingRef,
  note,
  draft,
  sending,
  status,
  onSend,
  primaryLabel,
  stop,
  photo,
  barRef,
  mode = "inline",
  compact = false,
  offline = false,
  stick,
  onSheetOpenChange,
  accepted = false,
  edit = null,
  space = null,
}: TaskComposerProps) {
  const sheetId = `${idPrefix}-sheet`;
  const [open, setOpen] = useState(false);
  /** Лист уезжает 150 мс (D4): DOM снимаем после анимации, а не мгновенно. */
  const [closing, setClosing] = useState(false);
  const closingRef = useRef(false);
  const closeTimer = useRef<number | null>(null);
  const handleRef = useRef<HTMLButtonElement | null>(null);
  const sheetRef = useRef<HTMLDivElement | null>(null);
  const pushed = useRef(false);
  /** Открыт ли лист — для СТАБИЛЬНЫХ слушателей: подписка не должна зависеть от рендера. */
  const openRef = useRef(false);
  /** Текущий колбэк экрана — в ref, чтобы слушатель не перевешивался на каждом рендере. */
  const notifyRef = useRef(onSheetOpenChange);
  /** Открытый просмотр фото: индекс в ленте (`null` — закрыт). Живёт ЗДЕСЬ: лист под ним инертен. */
  const [viewer, setViewer] = useState<number | null>(null);
  /**
   * `inert` на листе включается СЛЕДУЮЩИМ выводом после открытия просмотра (а не тем же).
   *
   * Почему: браузер снимает фокус с органа, оказавшегося под `inert`, и делает это ПОСЛЕ кадра — то
   * есть уже после того, как просмотр забрал фокус себе, и читалка оставалась в `body`. Эффекты идут
   * от дитя к родителю, поэтому ход детерминирован: просмотр фокусирует «Закрыть», и только
   * следующим выводом лист становится инертным — снимать уже нечего.
   */
  const [viewerInert, setViewerInert] = useState(false);
  /** Орган, из которого открыли просмотр: сюда вернётся фокус (F-06 — то же правило фокуса). */
  const viewerFrom = useRef<HTMLElement | null>(null);

  /** Открыть/закрыть просмотр. Фокус возвращает ЭФФЕКТ ниже — после снятия `inert` (см. там). */
  const openViewer = (index: number | null, from?: HTMLElement | null) => {
    if (index === null) {
      setViewer(null);
      return;
    }
    if (from !== undefined && from !== null) viewerFrom.current = from;
    setViewer(index);
  };

  /** Просмотр жив только пока есть фото: убрали последнее — закрываем просмотр. */
  useEffect(() => {
    if (photo === null) {
      setViewer(null);
      return;
    }
    if (viewer !== null && viewer >= photo.photos.length) {
      setViewer(photo.photos.length === 0 ? null : photo.photos.length - 1);
    }
  }, [photo, viewer]);

  // `inert` листа — СЛЕДУЮЩИМ выводом после появления/исчезновения просмотра (объяснение — у
  // `viewerInert`): просмотр успевает забрать фокус до того, как лист станет инертным.
  useEffect(() => {
    setViewerInert(viewer !== null);
  }, [viewer]);

  /**
   * ВОЗВРАТ ФОКУСА — В РОДИТЕЛЕ И ПОСЛЕ СНЯТИЯ `inert` (F-04a, t29): пока лист инертен, фокус в него
   * не встанет, а очистка просмотра бежит РАНЬШЕ снятия. Условие ниже истинно ровно в тот вывод,
   * когда просмотр уже закрыт и лист уже живой; `wasViewer` отличает закрытие от первого рендера.
   */
  const wasViewer = useRef(false);
  useEffect(() => {
    if (viewer !== null) {
      wasViewer.current = true;
      return;
    }
    if (wasViewer.current && !viewerInert) {
      wasViewer.current = false;
      focusBack(viewerFrom.current);
    }
  }, [viewer, viewerInert]);

  const body = (
    <ComposerBody
      t={t}
      idPrefix={idPrefix}
      headingLevel={headingLevel}
      headingKey={headingKey}
      headingRef={headingRef}
      note={note}
      draft={draft}
      sending={sending}
      status={status}
      onSend={onSend}
      primaryLabel={primaryLabel}
      stop={stop}
      offline={offline}
      stick={stick}
      photo={photo}
      viewer={viewer}
      onViewer={openViewer}
      // Орган открытия — доводом: в листе он уже инертен, искать его в эффекте нечем (F-04a).
      viewerFrom={viewerFrom.current}
      // S6: строка «Пространство» — общая часть тела, поэтому идёт одним и тем же путём в обоих режимах.
      space={space}
    />
  );

  /** Вернуть фокус на зацеп: он появляется только после снятия листа — пробуем несколько кадров. */
  const focusHandle = (attempt = 0) => {
    const node = handleRef.current;

    if (node !== null) {
      node.focus();
      if (document.activeElement === node) return;
    }

    if (attempt < 10) window.setTimeout(() => focusHandle(attempt + 1), 20);
  };

  // ── СВАЙП ВНИЗ ПО ВЕРХНЕЙ ПОЛОСЕ ЛИСТА (D11 §2.2): тянем за «свернуть» — лист идёт за пальцем —
  // отпустили ниже порога — возврат 150 мс, выше — тот же выезд, что у кнопки (`closeSheet(false)`).
  // Двигается `translate` (отдельное свойство от `transform`), а не `transform`: въезд листа
  // анимирует `transform`, и общая у них одна дорога — жест спорил бы с анимацией.
  const sheetDrag = useRef<{ y: number } | null>(null);
  /** Палец сдвинулся: значит это свайп, а не нажатие «свернуть» — `click` закрывать не должен. */
  const sheetMoved = useRef(false);

  const sheetDown = (event: ReactPointerEvent<HTMLButtonElement>) => {
    sheetDrag.current = { y: event.clientY };
    sheetMoved.current = false;
    try {
      event.currentTarget.setPointerCapture(event.pointerId);
    } catch {
      // Захвата нет — движение и отпускание придут на тот же орган.
    }
  };

  const sheetMove = (event: ReactPointerEvent<HTMLButtonElement>) => {
    const start = sheetDrag.current;
    const node = sheetRef.current;
    if (start === null || node === null) return;
    const dy = Math.max(0, event.clientY - start.y);
    if (dy > 2) sheetMoved.current = true;
    // При `reduce` лист за пальцем НЕ следует (D11 §2.2, `80` Ш-40): жест закрывает сразу.
    if (reducedMotion()) return;
    node.style.transition = "none";
    node.style.translate = `0 ${dy}px`;
  };

  const sheetUp = (event: ReactPointerEvent<HTMLButtonElement>) => {
    const start = sheetDrag.current;
    sheetDrag.current = null;
    const node = sheetRef.current;
    if (start === null) return;
    const dy = Math.max(0, event.clientY - start.y);
    if (node !== null) node.style.translate = "";

    if (dy >= SWIPE_DOWN_PX) {
      closeSheet(false);
      return;
    }
    if (node === null || reducedMotion()) {
      node?.style.removeProperty("transition");
      return;
    }
    // Возврат тем же 150 мс — через `translate`, чтобы не спорить с анимацией въезда.
    node.style.transition = `translate ${SHEET_MOTION_MS}ms var(--dp-ease)`;
    node.style.translate = "0 0px";
    window.setTimeout(() => {
      if (!node.isConnected) return;
      node.style.removeProperty("transition");
      node.style.removeProperty("translate");
    }, SHEET_MOTION_MS);
  };

  const hideSheet = () => {
    if (closingRef.current) return;

    closingRef.current = true;
    openRef.current = false;
    setClosing(true);
    setViewer(null);
    notifyRef.current?.(false);
    // Страница сразу возвращает свою геометрию: лист уже уезжает, но место в раскладке и
    // `scroll-padding` больше не его — иначе замеры после закрытия ловили бы полпути анимации.
    document.documentElement.classList.remove("dp-sheet-open");
    document.documentElement.style.removeProperty("--dp-sheet-h");

    // Фокус возвращаем только если он был в листе: если экран уже увёл его (очередь после
    // приёма задачи), фокус не отбираем. Зацеп появляется только после снятия листа — ждём кадр.
    closeTimer.current = window.setTimeout(() => {
      const active = document.activeElement;
      const restore =
        active === null ||
        active === document.body ||
        (sheetRef.current !== null && sheetRef.current.contains(active));

      closeTimer.current = null;
      closingRef.current = false;
      setClosing(false);
      setOpen(false);
      if (restore) window.setTimeout(focusHandle, 0);
    }, 150);
  };

  const closeSheet = (viaHistory: boolean) => {
    if (!viaHistory && pushed.current) {
      pushed.current = false;
      // Наша запись в истории снимается: «назад» после закрытия ведёт туда, куда вело раньше.
      window.history.back();
    }
    hideSheet();
  };
  const openSheet = () => {
    // Повторное открытие в момент выезда: анимацию отменяем, лист остаётся на месте.
    if (closeTimer.current !== null) {
      window.clearTimeout(closeTimer.current);
      closeTimer.current = null;
    }
    closingRef.current = false;
    setClosing(false);
    // Открыли лист — строку исхода прячем (её причина уже не важна, человек действует).
    setNoteVisible(false);
    openRef.current = true;
    setOpen(true);
    onSheetOpenChange?.(true);
    pushed.current = true;
    window.history.pushState({ dpSheet: 1 }, "");
    window.requestAnimationFrame(() => {
      sheetRef.current?.querySelector<HTMLTextAreaElement>("textarea")?.focus();
    });
  };

  // Сам колбэк экрана обновляем после каждого рендера — слушатель читает его из ref-а.
  useEffect(() => {
    notifyRef.current = onSheetOpenChange;
  }, [onSheetOpenChange]);

  // Таймер выезда листа снимается при уходе экрана: иначе `setState` после размонтирования.
  useEffect(
    () => () => {
      if (closeTimer.current !== null) window.clearTimeout(closeTimer.current);
    },
    [],
  );

  // ПРИНЯТАЯ ОТПРАВКА ЗАКРЫВАЕТ ЛИСТ САМА (слово владельца 11.11.2026: «задача ушла, а лист остался
  // открыт»). Черновик к этому моменту уже очищен (`clearOnAccepted`), человеку вводить нечего;
  // фокус уходит на шеврон. Отказ сюда НЕ приходит — лист и текст остаются на месте.
  useEffect(() => {
    if (!accepted || !openRef.current) return;
    // closeSheet читает только ref-ы и setState — старая замыканием безопасна.
    closeSheet(false);
  }, [accepted]);
  // «Назад» системы/браузера закрывает лист; Esc — тоже. Свёрнутый лист Esc не слушает.
  //⚠️ Подписка СТАБИЛЬНАЯ (пустые зависимости): App тоже слушает popstate и своим ре-рендером снимал
  // наш слушатель до того, как его вызывал браузер (L1, F-L1-1: «назад» не закрывал лист).
  useEffect(() => {
    const onPop = () => {
      if (!pushed.current) return;
      pushed.current = false;
      hideSheet();
    };
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Escape" || !openRef.current) return;
      // Просмотр фото перехватывает Esc раньше (capture) и гасит событие — сюда оно не придёт.
      event.preventDefault();
      closeSheet(false);
    };
    window.addEventListener("popstate", onPop);
    window.addEventListener("keydown", onKey);
    return () => {
      window.removeEventListener("popstate", onPop);
      window.removeEventListener("keydown", onKey);
    };
    // hideSheet/closeSheet читают только ref-ы и setState — им можно жить со старой замыканием.
  }, []);

  // Высота поднятого листа — СВОЯ переменная (`--dp-sheet-h`); запас снизу меряет экран сессии.
  useEffect(() => {
    if (!open) return;
    const node = sheetRef.current;
    const root = document.documentElement;
    root.classList.add("dp-sheet-open");
    const apply = () => {
      if (node === null) return;
      root.style.setProperty("--dp-sheet-h", `${node.offsetHeight}px`);
    };
    apply();
    const observer = new ResizeObserver(apply);
    if (node !== null) observer.observe(node);
    return () => {
      observer.disconnect();
      root.classList.remove("dp-sheet-open");
      root.style.removeProperty("--dp-sheet-h");
    };
  }, [open]);

  // Фокус не должен уехать за лист: Tab идёт по кругу внутри поверхности (страница под скримом инертна).
  useEffect(() => {
    if (!open) return;
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Tab") return;
      const node = sheetRef.current;
      if (node === null) return;
      const items = [
        ...node.querySelectorAll<HTMLElement>("button, textarea, a[href], input"),
      ].filter((item) => !item.hasAttribute("disabled") && item.tabIndex !== -1);
      if (items.length === 0) return;
      const first = items[0]!;
      const last = items[items.length - 1]!;
      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [open]);

  // Что сказано в СТРОКЕ ИСХОДА (живёт над зацепом): слово исхода, иначе счёт очереди — одной строкой.
  const summary =
    status.words !== ""
      ? status.words
      : status.inbox !== null
        ? t("PhoneWebInboxFormat", status.inbox)
        : "";

  // Строка исхода: УСПЕХ и счёт гаснут сами (~5 с) или при следующем действии; ОТКАЗ — не гаснет, пока
  // человек не откроет лист или не нажмёт что-то (`05-triggers` H-14: исчезающий отказ = человек без
  // причины). Открытие листа прячет любую строку — человек уже делает дело.
  const [noteVisible, setNoteVisible] = useState(false);
  useEffect(() => {
    if (summary === "") {
      setNoteVisible(false);
      return;
    }
    setNoteVisible(true);
    if (status.tone !== "ok" && status.tone !== "quiet") return;
    const timer = window.setTimeout(() => setNoteVisible(false), 5000);
    return () => window.clearTimeout(timer);
  }, [summary, status.tone]);
  // «Новая задача»: поле и есть страница — лист не поднимается, зацепа нет.
  // ЛИСТ ПРАВКИ ПУНКТА ОЧЕРЕДИ (t9): ТОТ ЖЕ лист, но своё содержимое и свои действия. Он живёт
  // рядом с композером и не зависит от того, поднят ли лист задачи (человек может править очередь,
  // не открывая задачу).
  if (edit !== null) return <QueueEditSheet t={t} panel={edit} />;

  if (mode === "inline") {
    return (
      <section
        className={compact ? "dp-composer dp-composer-chat" : "dp-composer"}
        aria-labelledby={`${idPrefix}-task-title`}
        ref={barRef}
      >
        {body}
      </section>
    );
  }

  return (
    <>
      {/* СВЁРНУТОЕ СОСТОЯНИЕ — ЗАЦЕП ШТОРКИ (D11 §2.2, слово владельца 12.11.2026): полоса во всю
          ширину с ручкой и шевроном ВВЕРХ. Имя — существующий ключ «Задача агенту» (имя поля — другое
          слово); `aria-controls` указывает на лист, который зацеп раскрывает; `aria-expanded` — ложь,
          пока листа нет. Пока лист поднят, зацепа на экране нет вовсе. */}
      {!open ? (
        <Handle
          t={t}
          note={noteVisible ? summary : ""}
          noteTone={status.tone}
          controls={sheetId}
          handleRef={handleRef}
          onOpen={openSheet}
        />
      ) : null}

      {open
        ? createPortal(
            <div className="dp-sheet-root">
              <div
                className="dp-sheet-scrim"
                aria-hidden="true"
                onClick={() => closeSheet(false)}
              />
              <div
                className={`dp-sheet${closing ? " dp-sheet-closing" : ""}`}
                id={sheetId}
                role="dialog"
                aria-modal="true"
                // Имя диалога — заголовок блока: шага «Откуда фото» больше нет (R4), поэтому имя
                // не переключается (F-09 ревью t8 остаётся выполненным по существу).
                aria-labelledby={`${idPrefix}-task-title`}
                // Просмотр фото выше листа: пока он открыт, лист инертен — Tab и палец не уходят
                // в поле под кадром (страница под скримом уже инертна силами экрана). Задержка на
                // один вывод — ради фокуса, см. `viewerInert`.
                inert={viewerInert}
                ref={sheetRef}
              >
                {/*
                 * ВЕРХНЯЯ ПОЛОСА ЛИСТА (F-12): «свернуть» — единственная ручка свайпа вниз
                 * (D11 §2.2): отпустили выше 64 px — лист закрыт, ниже — вернулся за 150 мс.
                 */}
                <div className="dp-actions dp-sheet-top">
                  <button
                    type="button"
                    className="dp-quiet dp-icon-button dp-sheet-collapse"
                    aria-label={t("PhoneWebTaskTitle")}
                    aria-expanded={true}
                    aria-controls={sheetId}
                    onPointerDown={sheetDown}
                    onPointerMove={sheetMove}
                    onPointerUp={sheetUp}
                    onPointerCancel={() => {
                      sheetDrag.current = null;
                      const node = sheetRef.current;
                      if (node !== null) node.style.translate = "";
                    }}
                    onClick={() => {
                      // Свайп — не нажатие: если палец ехал, закрытие уже решено порогом (`sheetUp`).
                      if (sheetMoved.current) {
                        sheetMoved.current = false;
                        return;
                      }
                      closeSheet(false);
                    }}
                  >
                    <IconChevronDown aria-hidden="true" />
                  </button>
                </div>
                {body}
              </div>
            </div>,
            document.body,
          )
        : null}
    </>
  );
}

// ── ЛИСТ ПРАВКИ ПУНКТА ОЧЕРЕДИ (S3b-UI, t9) ─────────────────────────────────────────────────────
//
// ТОТ ЖЕ лист, что постановка задачи (`.dp-sheet`, `.dp-composer-*`): подпись «Правка пункта», поле
// в ДВЕ строки (то же правило 66 px и рост до 6), лента фото 48, «Отмена» и «Сохранить». Второго
// окна нет — правка есть ПОЛНЫЙ композер (кадр `C-edit-full`).
//
// ЧЕГО здесь НЕТ и почему:
//   * скрепки и выбора файлов — фото пункта только ПОКАЗЫВАЮТСЯ: «Сохранить» пересоздаёт пункт
//     калиткой из ТЕХ ЖЕ кадров (вариант B, t3/t4), но добавить новое фото в пункт нечем;
//   * корзины у фото — по той же причине: убирать фото из пункта нельзя, можно только убрать пункт;
//   * пересоздание пункта делает КАЛИТКА, а не лист (t3, вариант B): она читает кадры, ставит новый
//     пункт тем же текстом (своё время и место) и убирает старый; лист показывает её исход словами.
//
// ВЫХОД С ИЗМЕНЕНИЯМИ (t15): неявное закрытие (свернуть, свайп, Esc, «назад») спрашивает в ТОМ ЖЕ
// листе: «Выйти без сохранения?» + «Отмена» / «Выйти». Явные «Отмена» и «Сохранить» вопрос не
// задают (второй вопрос обесценил бы первый). Без изменений лист закрывается сразу.

function QueueEditSheet({ t, panel }: { t: T; panel: EditPanel }) {
  const [text, setText] = useState(panel.text);
  const [askLeave, setAskLeave] = useState(false);
  const fieldRef = useRef<HTMLTextAreaElement | null>(null);
  const dialogRef = useRef<HTMLDivElement | null>(null);
  const states = usePhotoAttachments(
    panel.sessionId,
    panel.photos.map((photo) => photo.id),
  );
  const [viewer, setViewer] = useState<number | null>(null);
  /** Плитка, которой открыли просмотр в правке: фокус вернётся на неё (F-04a). */
  const [viewerFrom, setViewerFrom] = useState<HTMLElement | null>(null);
  /**
   * `inert` ЛИСТА ПРАВКИ на время просмотра (t29, находка t28) — ТАК ЖЕ, как у листа сессии:
   * пока кадр открыт, Tab и палец не уходят в поле под ним. Ставится СЛЕДУЮЩИМ выводом (как
   * `viewerInert` у сессии): просмотр успевает забрать фокус до того, как лист станет инертным.
   */
  const [viewerInert, setViewerInert] = useState(false);
  useEffect(() => {
    setViewerInert(viewer !== null);
  }, [viewer]);

  /** Закрыть просмотр правки: фокус вернёт ЭФФЕКТ после снятия inert (см. ниже). */
  const closeViewer = () => {
    setViewer(null);
  };

  // ВОЗВРАТ ФОКУСА — В РОДИТЕЛЕ И ПОСЛЕ СНЯТИЯ `inert` (F-04a, t29): тот же приём, что у листа
  // сессии — очистка просмотра бежит раньше снятия `inert`, а в инертный лист фокус не встанет.
  const wasViewer = useRef(false);
  useEffect(() => {
    if (viewer !== null) {
      wasViewer.current = true;
      return;
    }
    if (wasViewer.current && !viewerInert) {
      wasViewer.current = false;
      focusBack(viewerFrom);
    }
  }, [viewer, viewerInert, viewerFrom]);
  const titleId = `queue-edit-${panel.itemId}-title`;
  const fieldId = `queue-edit-${panel.itemId}-text`;

  const dirty = text !== panel.text;
  const choose = () => {
    if (dirty) {
      setAskLeave(true);
      return;
    }
    panel.onCancel();
  };

  // Поле растёт по содержимому до 6 строк — ТО ЖЕ правило, что у композера задачи (R4 `Field-2`).
  useEffect(() => {
    const field = fieldRef.current;
    if (field === null) return;
    const style = window.getComputedStyle(field);
    const line = Number.parseFloat(style.lineHeight) || 22;
    const padding =
      (Number.parseFloat(style.paddingTop) || 0) + (Number.parseFloat(style.paddingBottom) || 0);
    const border =
      (Number.parseFloat(style.borderTopWidth) || 0) +
      (Number.parseFloat(style.borderBottomWidth) || 0);
    const max = Math.round(line * 6 + padding + border);
    field.style.height = "auto";
    const content = field.scrollHeight + border;
    field.style.height = `${Math.min(content, max)}px`;
    field.style.overflowY = content > max ? "auto" : "hidden";
  }, [text]);

  // Фокус — в поле (человек пришёл править текст), и он не уезжает за лист.
  useEffect(() => {
    window.requestAnimationFrame(() => fieldRef.current?.focus());
  }, []);

  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        event.preventDefault();
        event.stopPropagation();
        choose();
        return;
      }
      if (event.key !== "Tab") return;
      const node = dialogRef.current;
      if (node === null) return;
      const items = [...node.querySelectorAll<HTMLElement>("button, textarea")].filter(
        (item) => !item.hasAttribute("disabled") && item.tabIndex !== -1,
      );
      if (items.length === 0) return;
      const first = items[0]!;
      const last = items[items.length - 1]!;
      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    };
    window.addEventListener("keydown", onKey, true);
    return () => window.removeEventListener("keydown", onKey, true);
  });

  const photos: ViewerPhoto[] = panel.photos.map((photo) => {
    const state = states[photo.id] ?? { status: "loading" as const, src: "" };
    return { id: photo.id, src: state.src, status: state.status };
  });

  return createPortal(
    <div className="dp-sheet-root">
      <div className="dp-sheet-scrim" aria-hidden="true" onClick={choose} />
      <div
        className="dp-sheet dp-edit-sheet"
        // Просмотр фото выше листа: пока он открыт, лист инертен — Tab и палец не уходят в поле
        // под кадром (t29). Задержка на один вывод — ради фокуса, см. `viewerInert`.
        inert={viewerInert}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        ref={dialogRef}
      >
        <div className="dp-actions dp-sheet-top">
          <button
            type="button"
            className="dp-quiet dp-icon-button dp-sheet-collapse"
            aria-label={t("PhoneWebTaskTitle")}
            onClick={choose}
          >
            <IconChevronDown aria-hidden="true" />
          </button>
        </div>

        <p className="dp-composer-meta">
          <label className="dp-composer-label" id={titleId} htmlFor={fieldId}>
            {t("PhoneWebQueueEditLabel")}
          </label>
          <span className="dp-composer-counter">{t("PhoneWebTaskCounterFormat", text.length)}</span>
        </p>

        <div className="dp-composer-field">
          <textarea
            id={fieldId}
            className="dp-textarea dp-composer-input"
            ref={fieldRef}
            rows={2}
            value={text}
            onChange={(event) => setText(event.target.value)}
          />
        </div>

        {/* Лента фото пункта: ТОЛЬКО просмотр (правка фото движком не поддерживается), тап — кадр. */}
        {panel.photos.length > 0 ? (
          <div className="dp-composer-rail">
            {panel.photos.map((photo, index) => {
              const state = states[photo.id] ?? { status: "loading" as const, src: "" };
              return (
                <span className="dp-composer-photo" key={photo.id}>
                  <button
                    type="button"
                    className="dp-composer-open"
                    onClick={(event) => {
                      // Орган берём В ОБРАБОТЧИКЕ: лист к моменту эффекта просмотра уже инертен.
                      setViewerFrom(event.currentTarget);
                      setViewer(index);
                    }}
                  >
                    {state.status === "ready" ? (
                      <img
                        src={state.src}
                        alt={t("PhoneWebPhotoCounterFormat", index + 1, panel.photos.length)}
                      />
                    ) : state.status === "loading" ? (
                      <span className="dp-photo-loading" aria-busy="true" aria-hidden="true" />
                    ) : (
                      <span className="dp-photo-failed">
                        {t(
                          state.status === "gone"
                            ? "PhoneTaskAttachmentGone"
                            : "PhoneTaskAttachmentUnreadable",
                        )}
                      </span>
                    )}
                  </button>
                </span>
              );
            })}
          </div>
        ) : null}

        <p
          className={
            panel.refusal !== "" ? "dp-composer-slot dp-composer-slot-danger" : "dp-composer-slot"
          }
          role="status"
        >
          {/* DEF-188 (волна долгов, t5): ПОКА дверь не ответила на «Сохранить», лист — видимая
              поверхность ожидания (портал z40+scrim закрывает панель очереди): в том же слоте,
              где потом встанет отказ, стоит слово t2. Отказ приоритетнее — он важнее ожидания. */}
          {panel.refusal !== "" ? panel.refusal : panel.saving ? t("PhoneWebQueueSaving") : null}
        </p>

        {/* Вопрос выхода — В ТОМ ЖЕ листе, в строке исхода (t15): причина и два прямых ответа. */}
        {askLeave ? (
          <div className="dp-edit-leave">
            <p className="dp-edit-leave-ask">{t("PhoneWebEditDiscardAsk")}</p>
            <div className="dp-actions">
              <button
                type="button"
                className="dp-quiet"
                onClick={() => {
                  setAskLeave(false);
                  window.requestAnimationFrame(() => fieldRef.current?.focus());
                }}
              >
                {t("PhoneWebQueueCancel")}
              </button>
              <button type="button" className="dp-danger-action" onClick={panel.onCancel}>
                {t("PhoneWebEditDiscardYes")}
              </button>
            </div>
          </div>
        ) : null}
        {/* ФУТЕР СКРЫТ, пока вопрос открыт (F-03 ревью t12): иначе в листе ДВЕ «Отмены» — возврат
            из вопроса и отказ от правки, — и человек (и читалка) не знают, какая что делает. Скрыт
            целиком (`aria-hidden` + `hidden`), но НЕ пересоздан: ответ дан — футер возвращается. */}
        <div className="dp-actions dp-composer-actions" aria-hidden={askLeave} hidden={askLeave}>
          <button type="button" className="dp-quiet" onClick={panel.onCancel}>
            {t("PhoneWebQueueCancel")}
          </button>
          <button
            type="button"
            className="dp-primary dp-composer-send"
            aria-disabled={panel.saving}
            onClick={panel.saving ? undefined : () => panel.onSave(text)}
          >
            {t("PhoneWebQueueSave")}
          </button>
        </div>
      </div>

      {viewer !== null && photos.length > 0 ? (
        <PhotoViewer
          t={t}
          photos={photos}
          index={viewer}
          onIndex={setViewer}
          onClose={closeViewer}
          // Стрелки ←/→ и в правке пункта (t4, Ж-14 / отступление №36): листание не только жестом.
          arrows
          sessionId={panel.sessionId}
          // ОРГАН ИЗ ОБРАБОТЧИКА (F-04a): в правке лист тоже инертен — ищем не в эффекте.
          from={viewerFrom}
          onSwipeDown={closeViewer}
        />
      ) : null}
    </div>,
    document.body,
  );
}
