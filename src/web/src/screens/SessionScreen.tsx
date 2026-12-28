// Экран «Сессия и живой поток» (`/?session=<id>`). Вопрос — СОСТОЯНИЕ этого экрана (S2),
// отдельного экрана вопроса в новом пульте нет.
//
// Состояния (контракт §3.2): пусто · идёт (подключаюсь) · ошибка (сессия не открылась) · успех ·
// занято («Показать раньше» гаснет) · частичный (hasMore → кнопка, не бесконечная лента) ·
// «не прочиталось» · нет связи (строка «связь оборвалась», лента НЕ стирается).
//
// S2: карточка вопроса стоит НАД лентой (после «Показать раньше» — порядок обхода Tab по контракту
// §3.2), вопрос чужой сессии — строкой со ссылкой, итог ответа — на месте карточки.
//
// S3 (вердикт t10 §1.3 — ГЛАВНЕЕ паспорта там, где расходится). Порядок блоков потока:
// шапка → «Показать раньше» → карточка вопроса (итог) → «Очередь» → лента → ПОЛОСА ЗАДАЧИ.
// Полоса — последний ребёнок `.dp-page`, `position: sticky; bottom: 0` ВНУТРИ потока: лента S1
// держится за живой конец, и главное действие S3 обязано быть там же, вне прокрутки (`40-forms.md` §7).
// «Остановить» живёт в той же полосе, отдельного блока «Текущий ход» нет, и дверь стопа одна:
// пока видна карточка вопроса S2, строки стопа нет целиком (у вопроса своя дверь отмены хода).

import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import type { MouseEvent as ReactMouseEvent } from "react";
import { IconArrowDown, IconArrowUp } from "../components/icons";
import { sendSessionRename } from "../api";
import { RenameSheet } from "../components/RenameSheet";
import { useHiddenLong, useVisible } from "../hooks/visibility";
import { useVisualViewportInset, VV_INSET_EVENT } from "../hooks/useVisualViewportInset";
import { useSessions } from "../hooks/useSessions";
import { liveFailureWords, useLive } from "../hooks/useLive";
import { useDraft } from "../hooks/useDraft";
import { usePhoto } from "../hooks/usePhoto";
import { useQueue } from "../hooks/useQueue";
import { useQueueEdit, useQueueRemove, useQueueSteer } from "../hooks/useQueueRemove";
import { useStop, type StopOutcome } from "../hooks/useStop";
import { useTask } from "../hooks/useTask";
import { useBottomReserve } from "../hooks/useBottomReserve";
import { useAppBadge } from "../hooks/useAppBadge";
import type { QuestionApi } from "../hooks/useQuestion";
import { QuestionOutcomeBlock, QuestionTakenToast } from "../components/QuestionCard";
import { CopyBadge } from "../components/CopyBadge";
import { Toast, ToastStack } from "../components/Toast";
import { ConnectionBadge } from "../components/ConnectionBadge";
import { InlineQuestion } from "../components/InlineQuestion";
import { OfflineQueueNotice } from "../components/OfflineQueueNotice";
import { useConnection } from "../connection/useConnection";
import { IconBack, IconEdit } from "../components/icons";
import {
  TaskComposer,
  type ComposerStatus,
  type EditPanel,
  type StopPanel,
} from "../components/TaskComposer";
import { BottomStack } from "../components/BottomStack";
import { QueueSection } from "../components/QueueSection";
import { StateMark } from "../components/StateMark";
import { PhotoGroup } from "../components/PhotoViewer";
import { TurnBlock } from "../components/TurnBlock";
import { CopyMenuTarget } from "../components/CopyMenuTarget";
import { ReasoningBlock } from "../components/ReasoningBlock";
import {
  loadSteered,
  pendingSteered,
  saveSteered,
  steeredRows,
  toFeedRows,
} from "../model/records";
import type { FeedRow, SteeredMessage } from "../model/records";
import type { QueueItem } from "../model/queue";
import { renderMarkup } from "../markup/markdown";
import { isRunActive, sessionState, turnEvents } from "../model/run";
import { stateForConnection, stateTone, stateWordKey } from "../model/list";
import type { TaskOutcome } from "../model/task";
import { joinReason, type T } from "../words";
import { clockTime, dayKey, dayLabel } from "../view/format";
import type { Lang } from "../boot";
import {
  BOTTOM_RESERVE_PX,
  DRAFT_PREFIX,
  LEGACY_BALL_KEY,
  OLDER_TRIGGER_PX,
  autoscrollSlackPx,
  COPY_TOAST_MS,
  TO_TOP_SCREENS,
} from "../config";

/**
 * `seq` строки ленты из её ключа: `user:12` → 12; у черновика (`draft:<attemptId>`) `seq` нет — `null`.
 *
 * Нужен, чтобы «новые» считались по НОМЕРУ записи, а не по числу строк: догруз старой страницы
 * прибавляет строки СВЕРХУ и новых сообщений не приносит (находка t4 F1).
 */
function rowSeq(key: string): number | null {
  const tail = key.split(":")[1] ?? "";
  return /^\d+$/u.test(tail) ? Number.parseInt(tail, 10) : null;
}

/** DEF-276: у блока хода «seq» — номер его последней записи (`endSeq`), иначе новые внутри хода не считались бы. */
function feedRowSeq(row: FeedRow): number | null {
  return row.kind === "turn-block" ? row.endSeq : rowSeq(row.key);
}

/** Волна 8 (7.4, rational-c-feed): «к началу» — только при прокрутке БОЛЬШЕ двух экранов. */
function farFromTop(): boolean {
  return window.scrollY > TO_TOP_SCREENS * window.innerHeight;
}

// ── DEF-353: «следуем за низом» против воли человека ─────────────────────────────────────────
//
// Живая находка владельца 27.12 ~23:39: после паузы ленту тянуло в самый низ, вверх не пролистать,
// «потом отпускало». При догоне/переподключении кадры роста идут пачкой, каждый пин открывал окно
// тишины `ownScrollUntil` и взводил `stick`, а событие прокрутки в этом окне ИГНОРИРОВАЛОСЬ — жест
// человека не снимал `stick`, и следующий кадр роста снова тянул вниз. Здесь — чистые решения,
// которые зовёт экран; их же гоняет named-тест без браузера (`SessionScreen.scroll.test.tsx`).

/** Окно тишины ПОСЛЕ СВОЕЙ прокрутки (мс). Глушит только собственную прокрутку, не жест человека. */
export const OWN_SCROLL_QUIET_MS = 150;

export type ScrollSteer = {
  /** Следуем за живым концом (DEF-286). */
  stick: boolean;
  /** Человек явно ушёл вверх жестом — пин не взводит `stick` против его воли. */
  userUp: boolean;
};

/** Жест человека: вверх — немедленно снимает `stick` и запоминает намерение; вниз — без перемен. */
export function scrollSteerAfterGesture(state: ScrollSteer, up: boolean): ScrollSteer {
  return up ? { stick: false, userUp: true } : state;
}

/** Пин разрешён, пока человек не ушёл вверх жестом. */
export function scrollSteerCanPin(state: ScrollSteer): boolean {
  return !state.userUp;
}

/**
 * Решение «держать ли низ» по росту ленты: при росте записей/черновика — только если следуем;
 * рост блока над лентой — только у самого низа (как было, DEF-297). Намерение «вверх» блокирует.
 */
export function scrollSteerGrowthPins(
  state: ScrollSteer,
  input: { grew: boolean; atVeryBottom: boolean },
): boolean {
  if (!scrollSteerCanPin(state)) return false;
  return input.grew ? state.stick : input.atVeryBottom;
}

/**
 * Событие прокрутки → новое состояние (`null` — событие в окне тишины СВОЕЙ прокрутки, не меняем).
 * Окно тишины не глушит человека: при `userUp` событие обрабатывается, а допуск `nearBottom`
 * (slack) не возвращает `stick`, пока человек не вернулся к самому низу.
 */
export function scrollSteerAfterScroll(
  state: ScrollSteer,
  input: { ownQuiet: boolean; nearBottom: boolean; atRealBottom: boolean },
): ScrollSteer | null {
  if (input.ownQuiet && !state.userUp) return null;
  if (state.userUp && !input.atRealBottom) return { stick: false, userUp: true };
  return { stick: input.nearBottom, userUp: false };
}

/** Ход рисуется компонентом `TurnBlock` (DEF-276): здесь только карта строк и счёт «новых».
/** Окно подтверждения копирования: значок на 1,5 с меняется на галочку и возвращается (DEF-202,
 *  слово владельца 18.11.2026: «1,5–2 с»). Окно считается от ПОСЛЕДНЕГО нажатия. */
const COPY_CONFIRM_MS = 1500;

/**
 * Запись в буфер обмена — ДВА пути, без новых зависимостей (DEF-202):
 *  1. `navigator.clipboard.writeText` — когда он есть (https или localhost, то есть `isSecureContext`);
 *  2. временное поле + `document.execCommand("copy")` — путь ТЕЛЕФОНА по `http://<адрес>:<порт>`:
 *     в небезопасном контексте браузер не даёт `navigator.clipboard` вовсе, и без запасного пути
 *     значок молчал бы именно там, где он и нужен.
 * `true` — только когда буфер ДЕЙСТВИТЕЛЬНО записан: отказ не выдаётся за успех.
 */
async function writeClipboard(text: string): Promise<boolean> {
  try {
    if (navigator.clipboard?.writeText !== undefined) {
      await navigator.clipboard.writeText(text);
      return true;
    }
  } catch {
    // Буфер запрещён (нет разрешения, документ без фокуса) — пробуем запасной путь ниже.
  }
  try {
    const area = document.createElement("textarea");
    area.value = text;
    area.setAttribute("readonly", "");
    // За пределами экрана, но НЕ `display:none`: у невидимого поля выделение не работает.
    area.style.position = "fixed";
    area.style.top = "-1000px";
    area.style.left = "0";
    document.body.append(area);
    area.select();
    const copied = document.execCommand("copy");
    area.remove();
    return copied;
  } catch {
    return false;
  }
}

export type SessionScreenProps = {
  t: T;
  /** Язык страницы: им печатаются даты/время и размеры (`Intl`, не словарь). */
  lang: Lang;
  sessionId: string;
  onBack: () => void;
  question: QuestionApi;
  onOpenSession: (sessionId: string) => void;
};

export function SessionScreen({
  t,
  lang,
  sessionId,
  onBack,
  question,
  onOpenSession,
}: SessionScreenProps) {
  const visible = useVisible();
  const hiddenLong = useHiddenLong();
  const sessions = useSessions(visible);
  const live = useLive(sessionId, visible, hiddenLong);
  // DEF-309 (часть 2): ONLINE — единственный источник для гейта записи (стоп, live, очередь).
  const connection = useConnection();
  const online = connection.status === "ONLINE";
  // `--dp-vv-inset` — один «низ» для зацепа и пары «вверх/вниз» (D1 §3.2): `bottom` кнопок считается
  // от ВИДИМОЙ области, а не от layout-вьюпорта. Пересчёт — без слушателей прокрутки.
  useVisualViewportInset();
  // Запас снизу — ИЗМЕРЕННОЕ число (D11 §1.2): высота нижнего стека `.dp-bottom` (вопрос → очередь →
  // зацеп) вместе с его отбивкой. По нему живут `scroll-padding`, `padding-bottom` страницы, пара и
  // допуск автоскролла; без него лента уезжала бы под зацеп, а вопрос закрывал бы последнюю реплику.
  const reserve = useBottomReserve();
  const heading = useRef<HTMLHeadingElement>(null);
  /** DEF-297: корень СТРАНИЦЫ (`main`) — его высота растёт, когда едет `--dp-vv-inset` в
   *  `padding-bottom`; `body` с `height: 100%` (redesign.css) этого роста НЕ видит. */
  const pageRef = useRef<HTMLElement | null>(null);
  const stick = useRef(true);
  /** DEF-286: первый батч записей после ВХОДА в сессию ставит ленту к последней записи — даже если
   *  случайная прокрутка (фокус шапки, восстановление позиции) до данных успела выключить `stick`. */
  const initialPin = useRef(true);
  /** Длина текста черновика: рост потока — тоже рост ленты (stick-to-bottom, DEF-286). */
  const draftLen = useRef("");
  /** Допуск автоскролла: запас снизу + хвост — одно число, пересчитывается вместе с запасом. */
  const slack = useRef(autoscrollSlackPx());
  useEffect(() => {
    slack.current = autoscrollSlackPx();
  }, [reserve]);
  // ШАРИК УБРАН (D11 §2.3, DEF-148): ключ его позиции больше не читается и снимается при монтировании
  // экрана — иначе запись жила бы в хранилище вечно. Отказ хранилища (приватный режим, квота) — молча:
  // снимать нечего, а читать этот ключ всё равно никто не будет.
  useEffect(() => {
    try {
      window.localStorage.removeItem(LEGACY_BALL_KEY);
    } catch {
      // Хранилище недоступно — не поломка: позиции шарика больше нет.
    }
  }, []);
  /** Поднятый лист ввода: страница под скримом инертна (фокус и читалка — только в листе). */
  const [sheetOpen, setSheetOpen] = useState(false);
  /** Лист поднят: лента не читается, и её «мы внизу» не пересчитывается прокруткой листа. */
  const sheetUp = useRef(false);
  /**
   * Успех отправки показан ОДИН раз: строка «Задача принята.» живёт над зацепом ~5 с, а открытие
   * листа «тратит» его — после закрытия та же строка не возвращается (живая находка 14.11.2026:
   * в повторно открытом листе висели и успех, и «В очереди: 0»).
   */
  const acceptedSpent = useRef(false);
  /** Исход отправки для СТАБИЛЬНОГО обработчика листа: подписка не зависит от рендера. */
  const taskOutcomeRef = useRef<TaskOutcome>({ kind: "none" });

  // ── DEF-202: копирование блока кода (слово владельца 18.11.2026; вид — `_team\def-202\r3-itog.md`)
  /** Номер показа объявления: `null` — объявления нет; рост — новое нажатие (новый узел, `key`). */
  const [copiedVoice, setCopiedVoice] = useState<number | null>(null);
  /** Таймеры галочки — ПО КНОПКЕ: два блока подряд живут каждый своим окном. */
  const copyTimers = useRef(new Map<HTMLButtonElement, number>());
  /** Таймер объявления — один: «Скопировано» звучит на нажатие, а не хором. */
  const copyVoiceTimer = useRef<number | null>(null);
  /** Снятие таймеров при уходе с экрана — иначе они трогали бы DOM снятой ленты. */
  useEffect(
    () => () => {
      for (const timer of copyTimers.current.values()) window.clearTimeout(timer);
      copyTimers.current.clear();
      if (copyVoiceTimer.current !== null) window.clearTimeout(copyVoiceTimer.current);
    },
    [],
  );
  /** Подтверждение: галочка на самой кнопке (1,5 с) и ОДНО объявление читалке. */
  const showCopied = useCallback((button: HTMLButtonElement) => {
    button.classList.add("dp-code-copied");
    const previous = copyTimers.current.get(button);
    if (previous !== undefined) window.clearTimeout(previous);
    copyTimers.current.set(
      button,
      window.setTimeout(() => {
        button.classList.remove("dp-code-copied");
        copyTimers.current.delete(button);
      }, COPY_CONFIRM_MS),
    );
    // Новый узел (`key` в разметке) — повторное нажатие объявляется заново, а не молчит.
    setCopiedVoice((shown) => (shown === null ? 1 : shown + 1));
    if (copyVoiceTimer.current !== null) window.clearTimeout(copyVoiceTimer.current);
    copyVoiceTimer.current = window.setTimeout(() => {
      setCopiedVoice(null);
      copyVoiceTimer.current = null;
    }, COPY_CONFIRM_MS);
  }, []);
  // Волна 8 (5.4): тост long-press копирования — «Скопировано» или отказ буфера, 5 с; единый
  // ToastStack нижнего стека. Сам Clipboard-путь — прежний `writeClipboard` (DEF-202).
  const [copyToast, setCopyToast] = useState<{ id: number; message: string } | null>(null);
  const copyToastTimer = useRef<number | null>(null);
  const copyToastSeq = useRef(0);
  useEffect(
    () => () => {
      if (copyToastTimer.current !== null) window.clearTimeout(copyToastTimer.current);
    },
    [],
  );
  const copyText = useCallback(
    (text: string) => {
      void writeClipboard(text).then((ok) => {
        copyToastSeq.current += 1;
        setCopyToast({
          id: copyToastSeq.current,
          message: ok ? t("PhoneWebCopied") : t("PhoneWebCopyFailed"),
        });
        if (copyToastTimer.current !== null) window.clearTimeout(copyToastTimer.current);
        copyToastTimer.current = window.setTimeout(() => {
          setCopyToast(null);
          copyToastTimer.current = null;
        }, COPY_TOAST_MS);
      });
    },
    [t],
  );
  /**
   * ОДИН делегированный обработчик на разметку реплики: органы приезжают готовым HTML (рендерер +
   * санитайзер), поэтому React их не видит и `onClick` на каждый не поставить.
   */
  const onMarkupClick = useCallback(
    (event: ReactMouseEvent<HTMLDivElement>) => {
      const target = event.target;
      if (!(target instanceof Element)) return;
      const button = target.closest<HTMLButtonElement>("button.dp-code-copy");
      // Кнопка обязана быть ВНУТРИ этой разметки — чужие нажатия не наши.
      if (button === null || !event.currentTarget.contains(button)) return;
      const code = button.closest(".dp-code")?.querySelector("pre");
      // Копируем ТОЛЬКО код: ни шапка, ни язык в буфер не идут; хвостовой перевод строки срезаем.
      const text = (code?.textContent ?? "").replace(/\r?\n$/u, "");
      if (text === "") return;
      void writeClipboard(text).then((done) => {
        // ОТКАЗ БУФЕРА не объявляется успехом: ни галочки, ни «Скопировано» — это названное
        // ограничение (в приватном режиме и при запрете буфера подтверждения не будет).
        if (done) showCopied(button);
      });
    },
    [showCopied],
  );

  // ── хвост S4a: орган «к последнему сообщению» (P2 §3) ─────────────────────────────────────
  /** Лента не внизу — только тогда орган виден (порог = допуск автоскролла, P2 §3.3). */
  const [away, setAway] = useState(false);
  /** «Начало разговора» ушло за верх: только тогда видна ВЕРХНЯЯ кнопка пары (D1 §1.2, порог 0). */
  const [scrolled, setScrolled] = useState(false);
  /** Сколько сообщений пришло, пока человек был выше живого конца; 0 — значка нет. */
  const [newCount, setNewCount] = useState(0);
  // Волна 8 (5.2): тот же счёт — на значке приложения (Badging API); 0 — значок снят.
  useAppBadge(newCount);
  /** Одно объявление читалке за отъезд: рост счёта молчит (P2 §3.5, SC 4.1.3). */
  const [announced, setAnnounced] = useState("");
  /** Текущее «мы не внизу» без ожидания рендера: решение принимает обработчик прокрутки. */
  const awayRef = useRef(false);
  /** Самый новый `seq` в миг отъезда — от него считается «новых» (а не от числа строк). */
  const awaySeq = useRef(0);
  /** Черновик, который уже был при отъезде: он не «новый» — он был на экране. */
  const awayDraftKey = useRef<string | null>(null);
  /** Снимок «самый новый seq» и ключ черновика на каждый рендер — читаются в обработчике прокрутки. */
  const newestSeq = useRef(0);
  const draftKey = useRef<string | null>(null);
  const announcedOnce = useRef(false);

  // Закрыли лист — вернулись к живому концу, если человек и был внизу (лист его не сдвигал).
  // ⚠️ `useCallback` без зависимостей: стабильная ссылка нужна, чтобы подписки в TaskComposer не
  // перевешивались на каждом рендере (L1, F-L1-1: из-за этого «назад» не закрывал лист).
  const sheetChanged = useCallback((open: boolean) => {
    sheetUp.current = open;
    if (open && taskOutcomeRef.current.kind === "accepted") acceptedSpent.current = true;
    setSheetOpen(open);
    if (!open && stick.current) {
      window.requestAnimationFrame(() => {
        // Решение «были внизу» принято ДО кадра; если за этот кадр человек ушёл из ленты (прыжок
        // к «Очереди» после приёма), пин не имеет права тащить его назад вниз (D1 §5.1).
        if (!stick.current) return;
        window.scrollTo(0, document.documentElement.scrollHeight);
      });
    }
  }, []);

  const row = sessions.list?.items.find((item) => item.sessionId === sessionId) ?? null;
  const title = live.title ?? row?.title ?? null;
  /**
   * ВКЛИНИВШИЕСЯ сообщения (t11): поставлены в ленту по успеху двери steer и СНИМАЮТСЯ, как только
   * движок запишет их в журнал (`pendingSteered` — сверка текст + фото, один-к-одному). Итог: видно
   * сразу, а дубля после перечитывания нет.
   */
  // Строки читаются ИЗ ХРАНИЛИЩА сессии (t17): уход в список и возврат больше не теряют строку.
  const [steered, setSteered] = useState<SteeredMessage[]>(() => loadSteered(sessionId));
  /** Сессия, чьи строки СЕЙЧАС в состоянии: под ключ другой сессии они не пишутся (t17). */
  const steeredFor = useRef(sessionId);
  // ЛЕНТА: записи журнала + ВКЛИНИВШИЕСЯ сообщения, которых в журнале ещё нет (t11). Владелец
  // 15.11.2026: после «вклинить» сообщение должно быть видно СРАЗУ, а не после конца хода. Когда
  // движок запишет его в журнал, локальная строка снимется `pendingSteered` — дубля не будет.
  const rows = useMemo(
    () => [...toFeedRows(live.records, live.draft, t), ...steeredRows(live.records, steered)],
    [live.records, live.draft, t, steered],
  );

  // ВОЛНА 7 (трек C): приход новой строки — fade+slide (`.dp-arrive`). Первый набор ключей
  // (загрузка/снимок) запоминаем без анимации; новые ключи после него получают класс. Класс
  // остаётся у строки (анимация одноразовая) — повторный рендер её не запускает.
  const [arrivedKeys, setArrivedKeys] = useState<ReadonlySet<string>>(() => new Set());
  const seenFeed = useRef<Map<string, string> | null>(null);
  const arrivalsSession = useRef(sessionId);
  /** Первый НЕПУСТОЙ набор — базовый: снимок/вход в сессию не анимируется (session.spec: якорь). */
  const arrivalsPrimed = useRef(false);
  // Подпись строки для прихода: ключ + ключ готового отчёта хода (0→N — это и есть приход
  // сообщения в живой ход). Текст черновика сюда НЕ входит: поток не анимируется на токен.
  const feedSignature = JSON.stringify(
    rows.map((row) => [row.key, row.kind === "turn-block" ? (row.report?.key ?? "") : ""]),
  );
  useEffect(() => {
    const entries = JSON.parse(feedSignature) as [string, string][];
    const keys = entries.map((entry) => entry[0]);
    if (arrivalsSession.current !== sessionId || seenFeed.current === null) {
      arrivalsSession.current = sessionId;
      seenFeed.current = new Map(entries);
      arrivalsPrimed.current = keys.length > 0;
      setArrivedKeys(new Set());
      return;
    }
    if (!arrivalsPrimed.current) {
      // Пустая сессия дождалась первой записи: это база, а не «приход» (иначе первый
      // снимок/вход дёргал бы якорь прокрутки).
      seenFeed.current = new Map(entries);
      arrivalsPrimed.current = keys.length > 0;
      return;
    }
    // Анимируем ТОЛЬКО приход В ХВОСТЕ ленты. Догруз старых сверху тоже даёт новые ключи,
    // но они встают ВЫШЕ уже видимых: сдвиг на 8 px увёл бы якорь прокрутки (session.spec).
    const known = seenFeed.current;
    let lastKnown = -1;
    keys.forEach((key, index) => {
      if (known.has(key)) lastKnown = index;
    });
    const fresh: string[] = [];
    entries.forEach(([key, report], index) => {
      if (!known.has(key)) {
        if (index > lastKnown) fresh.push(key);
        return;
      }
      // Строка уже была, но живой ход получил готовый отчёт — тот же ключ хода, новый отчёт.
      if (report !== (known.get(key) ?? "") && index >= lastKnown) fresh.push(key);
    });
    // Запоминаем ВЕСЬ текущий набор: старая страница сверху больше не «новая».
    seenFeed.current = new Map(entries);
    if (fresh.length === 0) return;
    setArrivedKeys((was) => {
      const next = new Set(was);
      for (const key of fresh) next.add(key);
      return next;
    });
  }, [feedSignature, sessionId]);
  const arriveClass = (key: string): string => (arrivedKeys.has(key) ? " dp-arrive" : "");

  /** Время строки: у реплики оно своё, у остальных — из записи журнала по `seq` (для разделителя дня). */
  const stamps = useMemo(() => {
    const times = new Map<number, number>();
    for (const record of live.records) {
      if (record.time > 0) times.set(record.seq, record.time);
    }
    const at = (row: FeedRow): number => {
      if (row.kind === "user") return row.time;
      // Шапка хода (DEF-276) — время начала хода, а не `seq` строки.
      if (row.kind === "turn-block") return row.startedAt;
      const tail = Number.parseInt(row.key.split(":")[1] ?? "", 10);
      return Number.isFinite(tail) ? (times.get(tail) ?? 0) : 0;
    };
    return rows.map(at);
  }, [rows, live.records]);

  /** Начало нового дня: разделитель стоит ПЕРЕД первой строкой дня (класс + `data-day`). */
  const dayStart = useMemo(() => {
    let previous = "";
    return stamps.map((time) => {
      if (time <= 0) return false;
      const key = dayKey(time);
      const first = key !== "" && key !== previous;
      previous = key;
      return first;
    });
  }, [stamps]);

  // Сверка локальной строки с журналом: пришла запись — снимаем ровно одну (её же). Чистим и состояние,
  // чтобы оно не росло: между приходом записи и этим эффектом дубля тоже нет — `steeredRows` молчит.
  useEffect(() => {
    if (steered.length === 0) return;
    const left = pendingSteered(live.records, steered);
    if (left.length === steered.length) return;
    setSteered(left);
    // Журнал принёс запись — черновик сессии снимается и в хранилище, сразу (t17).
    saveSteered(sessionId, left);
  }, [live.records, steered, sessionId]);

  // ХРАНЕНИЕ ЗА СЕССИЕЙ (t17): строки вклинивания переживают размонтирование экрана — уход в список
  // сессий и возврат в ту же сессию. Пишем после каждого изменения; строки ЧУЖОЙ сессии сюда не
  // попадают: `steeredFor` отсекает запись, пока строки новой сессии ещё не перечитаны.
  useEffect(() => {
    if (steeredFor.current !== sessionId) return;
    saveSteered(sessionId, steered);
  }, [sessionId, steered]);
  const empty = live.status === "live" && rows.length === 0;
  // Снимок базы «новых» на каждый рендер: обработчик прокрутки читает его в миг отъезда (ниже).
  // Самое новое — последняя запись: лента отсортирована по `seq` (`sortUnique`).
  newestSeq.current =
    live.records.length > 0 ? (live.records[live.records.length - 1]?.seq ?? 0) : 0;
  draftKey.current = live.draft === null ? null : `draft:${live.draft.attemptId}`;

  // Вопрос этой сессии; вопрос чужой — строкой со ссылкой (отдельного экрана вопроса нет).
  const pending = question.pending;
  const pendingHere = pending !== null && pending.sessionId === sessionId;
  const pendingElsewhere = pending !== null && pending.sessionId !== "" && !pendingHere;

  const outcomeHere =
    !pendingHere &&
    question.outcome !== null &&
    question.outcome.kind !== "none" &&
    question.context !== null &&
    question.context.sessionId === sessionId
      ? question.outcome
      : null;

  /**
   * DEF-299: «вопрос уже отвечен на компьютере» — КРАТКИЙ тост (~5 с), не вечная карточка в ленте.
   * Только про ЭТУ сессию; время жизни ведёт `useQuestion` (`QUESTION_TOAST_MS`), повторный
   * опрос того же `taken` тост не возвращает.
   */
  const noticeHere =
    !pendingHere && question.notice !== null && question.notice.sessionId === sessionId
      ? question.notice
      : null;

  // ── S3: задача, стоп, очередь ────────────────────────────────────────────────────────────────
  const draft = useDraft(`${DRAFT_PREFIX}${sessionId}`);
  // ФОТО живёт рядом с черновиком: отказ его не стирает, успех — снимает (вместе с черновиком).
  // ЛЕНТА (0…5) уезжает в дверь массивом `images` — той же дверью `prompt` (S3b-UI, серия).
  const photo = usePhoto(t, draft);
  const queue = useQueue(sessionId, live.queueFrame);
  const refreshQueue = useRef(queue.refresh);
  refreshQueue.current = queue.refresh;

  const task = useTask(t, draft, photo.photos, { kind: "session", sessionId }, () =>
    refreshQueue.current(),
  );
  const remove = useQueueRemove(t, sessionId, (itemId) => {
    queue.drop(itemId);
    refreshQueue.current();
  });

  // ВОЛНА 8 (трек A, 4.4): UNDO отправки — тост с «Отменой», пока задача ещё в очереди.
  // Снимок id очереди ДО отправки берётся в onSend; после `accepted` и перечитки очереди ищем
  // НОВЫЙ пункт с тем же текстом (своего id в ответе двери нет) и даём его убрать существующим
  // путём `remove.confirm` (двухшаговый remove хука — тот же, что у пункта очереди).
  const [undo, setUndo] = useState<{ itemId: string; text: string } | null>(null);
  const undoBase = useRef<{ text: string; ids: Set<string> } | null>(null);
  useEffect(() => {
    if (task.outcome.kind === "failed" || task.outcome.kind === "none") {
      undoBase.current = null;
      return;
    }
    if (task.outcome.kind !== "accepted") return;
    const base = undoBase.current;
    if (base === null || queue.view.status !== "ok") return;
    const fresh = queue.view.items.find(
      (item) =>
        !base.ids.has(item.id) &&
        item.text !== "" &&
        (item.text === base.text || base.text.startsWith(item.text)),
    );
    if (fresh === undefined) return;
    undoBase.current = null;
    setUndo({ itemId: fresh.id, text: base.text });
  }, [task.outcome.kind, queue.view]);
  useEffect(() => {
    if (undo === null) return;
    const timer = window.setTimeout(() => setUndo(null), 8000);
    return () => window.clearTimeout(timer);
  }, [undo]);
  // S3b-UI (t9): ДЕЙСТВИЯ ПУНКТА — «отправить в текущий ход» и «править текст». Успех обоих
  // гаснет сам, отказ не гаснет (в нём путь); слова приходят от калитки, экран их не пересказывает.
  // ВКЛИНИВАНИЕ (t11): по УСПЕХУ двери steer сообщение ставится в ленту сразу — со своим текстом,
  // фото и временем; отказ (409/сеть) до сюда не доходит — в ленте ничего (см. `useQueueSteer`).
  const steer = useQueueSteer(t, sessionId, (item) => {
    queue.drop(item.id);
    setSteered((previous) => [
      ...previous.filter((entry) => entry.id !== item.id),
      {
        id: item.id,
        text: item.text,
        photos: item.attachments.map((photo) => photo.id),
        time: Date.now(),
      },
    ]);
    refreshQueue.current();
  });
  const editAction = useQueueEdit(
    t,
    sessionId,
    (itemId, text) => {
      // ТЕКСТОВЫЙ пункт: правка на месте, дата и время пункта не меняются (это время добавления).
      // ФОТО-пункт пересоздан калиткой (t3, вариант B) — старого id в очереди уже нет, и `replaceText`
      // молча ничего не находит; покажет новый пункт перечитывание очереди.
      queue.replaceText(itemId, text);
      setEditing(null);
      setEditRefusal("");
      refreshQueue.current();
    },
    (words) => {
      // ОТКАЗ ЖДЁТ В ЛИСТЕ (t2): лист открыт, текст не затёрт, старый пункт на месте — его слова.
      setEditRefusal(words);
    },
  );
  /**
   * ЛИСТ ПРАВКИ ПУНКТА (t9): тот же лист, что композер. Пункт С ФОТО калитка ПЕРЕСОЗДАЁТ
   * (вариант B, слово владельца 15.11.2026): читает те же кадры, ставит новый пункт тем же текстом и
   * фото и убирает старый. Экран лишнего не решает — исход словами приходит от калитки.
   */
  const [editing, setEditing] = useState<QueueItem | null>(null);
  // Слот отказа ЛИСТА правки (t2): успех и частичный исход говорят строкой исхода под очередью
  // (`editAction.outcome`), а отказ поставить пункт заново — здесь, в самом листе.
  const [editRefusal, setEditRefusal] = useState("");
  const editPanel: EditPanel | null =
    editing === null
      ? null
      : {
          sessionId,
          itemId: editing.id,
          text: editing.text,
          photos: editing.attachments,
          refusal: editRefusal,
          saving: editAction.busy,
          onSave: (text: string) => {
            // ФОТО-ПУНКТ УХОДИТ В КАЛИТКУ ТЕМ ЖЕ ПУТЁМ (вариант B): она читает те же кадры,
            // ставит НОВЫЙ пункт (новое время и место) и убирает старый; исход — словами калитки.
            setEditRefusal("");
            editAction.save(editing.id, text);
          },
          onCancel: () => {
            setEditing(null);
            setEditRefusal("");
          },
        };
  const stop = useStop(t, sessionId, () => refreshQueue.current());

  // ИСХОД ПРОШЛОЙ СЕССИИ не печатается в новой (живая находка 14.11.2026). `task.reset()` в эффекте
  // [sessionId] ниже гасит исход отправки; у `useStop` своего reset нет вовсе, поэтому оба исхода
  // привязаны к сессии ещё и сравнением по ссылке: объект, живший в миг смены, в новой сессии не
  // показывается ни кадра, а новый исход в текущей сессии — новый объект — показывается как обычно.
  const seenOutcome = useRef({ sessionId, task: task.outcome, stop: stop.outcome });
  if (seenOutcome.current.sessionId !== sessionId) {
    seenOutcome.current = { sessionId, task: task.outcome, stop: stop.outcome };
  }
  const taskOutcome: TaskOutcome =
    task.outcome === seenOutcome.current.task ? { kind: "none" } : task.outcome;
  const stopOutcome: StopOutcome =
    stop.outcome === seenOutcome.current.stop ? { kind: "none" } : stop.outcome;
  /** Для СТАБИЛЬНОГО обработчика листа: открытие листа читает уже привязанный к сессии исход. */
  taskOutcomeRef.current = taskOutcome;

  // Новый исход — новый показ: «трата» успеха относится только к прошлому приёму.
  useEffect(() => {
    if (task.outcome.kind !== "accepted") acceptedSpent.current = false;
  }, [task.outcome.kind]);
  /**
   * УСПЕХ ОТПРАВКИ СНИМАЕТ ФОТО: оно ушло (лист закрывается сам, черновик снят). Отказ сюда не
   * доходит — фото и текст остаются на месте (`40-forms.md` §7).
   */
  useEffect(() => {
    if (task.outcome.kind !== "accepted") return;
    photo.clear();
  }, [task.outcome.kind, photo.clear]);
  // «Есть что останавливать»: ход идёт по событиям ленты; запасной признак — список (до 10 с).
  const runActive = isRunActive(live.records, live.draft, row?.running === true);
  const stopVisible = runActive && !pendingHere;

  // СОСТОЯНИЕ ШАПКИ — ИЗ ЖИВЫХ ДАННЫХ (D3 §1, слово владельца 11.11.2026: «состояние не живое»).
  // Строка списка — только последнее известное и только пока поток не живой; `runActive` — ТОТ ЖЕ
  // вызов `isRunActive`, что у кнопки «Остановить»: предикат не дублируется.
  // DEF-309 (часть 2): офлайн мета — ПОСЛЕДНЕЕ ИЗВЕСТНОЕ из строки списка; DEF-315: если это
  // «Работает», оно не факт о текущем ходе — показываем статичное «Состояние неизвестно»
  // (stateForConnection ниже). Завершённое и вопрос не меняем; в ONLINE — как раньше.
  const liveState = sessionState({
    row,
    streamLive: live.status === "live",
    pendingHere,
    runActive,
    // DEF-150: строка списка знает про работающую ПОДЧИНЕННУЮ (агрегат W3: «свой флаг ИЛИ
    // подчинённая»), а лента — только про свой ход. Без этого шапка говорила «Закончила»,
    // пока работа шла. «Остановить» (stopVisible выше) по-прежнему смотрит только на свой ход.
    rootRunning: row?.running === true,
    hasFeed: live.records.length > 0 || live.draft !== null,
  });
  const knownState =
    !online && row !== null ? { key: stateWordKey(row), tone: stateTone(row) } : null;
  const baseState = liveState ?? knownState;
  const state = baseState === null ? null : stateForConnection(baseState.key, online);

  // Очередь перечитывается по событиям, БЕЗ таймера (контракт §5.8): `turn/start` и `turn/end`.
  const turns = useMemo(() => turnEvents(live.records), [live.records]);
  useEffect(() => {
    if (turns === 0) return;
    refreshQueue.current();
  }, [turns]);

  function nearBottom(): boolean {
    const doc = document.documentElement;
    return doc.scrollHeight - window.scrollY - window.innerHeight <= slack.current;
  }

  // Своя прокрутка к живому концу не должна пересчитывать «человек внизу»: иначе рост страницы
  // в тот же кадр даёт «мы не внизу» и лента застревает под полосой (плавало в прогонах).
  const ownScrollUntil = useRef(0);
  /** DEF-353: человек ушёл вверх жестом — пин не взводит `stick` и не тянет вниз, пока он не вернётся. */
  const userUp = useRef(false);
  /**
   * Старшие страницы в полёте: пин НЕ тянет страницу вниз, пока идёт вставка (R4, V4c §6).
   *
   * Почему: `stick` («следуй за живым концом») — флаг, а не факт, и его обновляет только обработчик
   * прокрутки. Пока действует окно `ownScrollUntil` (150 мс после нашей же прокрутки), чужая
   * прокрутка не учитывается — и `stick` остаётся старым. Тогда отложенный кадр пина
   * (`requestAnimationFrame` из эффекта роста) срабатывает УЖЕ после вставки старших, уводит
   * страницу к низу новой высоты — и компенсация якоря (наш `scrollBy`) тонет: человек, читавший
   * верх, оказывается внизу (V4c: △y 382 при △doc 200).
   */
  const olderInFlight = useRef(false);
  const pinToBottom = () => {
    if (olderInFlight.current) return;
    // DEF-353: пин не взводит `stick` против явного намерения человека (жест вверх).
    if (!scrollSteerCanPin({ stick: stick.current, userUp: userUp.current })) return;
    ownScrollUntil.current = performance.now() + OWN_SCROLL_QUIET_MS;
    window.scrollTo(0, document.documentElement.scrollHeight);
    // DEF-286: кадр «мы внизу» — ФАКТ, а не догадка: ранняя прокрутка (фокус шапки, восстановление
    // позиции) могла выключить stick до данных; после собственной прокрутки к низу он снова включён.
    stick.current = true;
    if (awayRef.current) atEdge(false);
  };

  /**
   * Лента уехала от живого конца (или вернулась к нему) — ОДНО состояние на два действия:
   * видимость органа и счёт новых. Порог — тот же, что у автодописывания (`autoscrollSlackPx`),
   * иначе экран говорил бы два разных «низ» (P2 §3.3).
   */
  function atEdge(next: boolean) {
    if (awayRef.current === next) return;
    awayRef.current = next;
    // База — САМЫЙ НОВЫЙ seq в миг отъезда (P2 §3.4), а не число строк: иначе догруз старой
    // страницы сверху читался бы как приход новых (находка t4 F1).
    awaySeq.current = newestSeq.current;
    awayDraftKey.current = draftKey.current;
    announcedOnce.current = false;
    setAnnounced("");
    setNewCount(0);
    setAway(next);
  }

  /**
   * Прыжок к живому концу (P2 §3.5): мгновенно и без анимации, автодописывание снова включено.
   * Фокус уходит на `h1`: он `tabIndex={-1}` и липкий, поэтому человек не остаётся без фокуса,
   * когда орган исчезает вместе с нажатой кнопкой (`60` §7).
   */
  const jumpToLast = () => {
    userUp.current = false;
    stick.current = true;
    atEdge(false);
    pinToBottom();
    heading.current?.focus({ preventScroll: true });
  };

  /**
   * Прыжок в НАЧАЛО разговора (D1 §1.2, слово владельца 11.11.2026): шапка + карточка вопроса/итог +
   * очередь + первая запись. Мгновенно (`scrollTo`), без smooth; старых НЕ догружает (это правило
   * ленты, §4). Фокус — в `h1`: нажатая кнопка исчезает, человек не остаётся без фокуса (`60` §7).
   */
  const jumpToTop = () => {
    // DEF-353: человек сам ушёл в начало — пин не должен вернуть его к низу против воли.
    stick.current = false;
    userUp.current = true;
    window.scrollTo(0, 0);
    setScrolled(false);
    heading.current?.focus({ preventScroll: true });
  };

  // ── «Задача принята» → ОЧЕРЕДЬ РАСКРЫТА (D11 §3.2, слово владельца 12.11.2026) ────────────────
  // Слово владельца: «после „Задача принята“ очередь видна» (п.1 предыдущего захода). Но прыжка к блоку
  // над лентой больше НЕТ — блок сам стоит внизу, над зацепом (D11 §1.1): страница не двигается,
  // блок просто РАСКРЫВАЕТСЯ и фокус идёт в его заголовок.
  /** Раскрыта ли панель очереди: открывает и закрывает ТОЛЬКО человек (слово владельца 13.11). */
  const [queueOpen, setQueueOpen] = useState(false);
  /** Когда очередь ответила и когда пришло «принято»: раскрываем только по СВЕЖЕМУ составу. */
  const queueAnsweredAt = useRef(0);
  const acceptedAt = useRef(0);
  const queueRevealed = useRef(false);
  /** Окно тишины для прокрутки: старшие страницы сверху (иначе якорь спорит с пином). */
  const quietUntil = useRef(0);

  // Каждый НОВЫЙ вид очереди — ответ: объект `view` новый на каждый ответ (чтение D4 или кадр).
  useEffect(() => {
    if (queue.view.status === "ok") queueAnsweredAt.current = Date.now();
  }, [queue.view]);

  useEffect(() => {
    if (taskOutcome.kind !== "accepted") {
      acceptedAt.current = 0;
      queueRevealed.current = false;
      return;
    }
    if (acceptedAt.current === 0) acceptedAt.current = Date.now();
  }, [taskOutcome.kind]);

  // R8: N = 0 — панели нет вовсе (D11 §3.5), и раскрытое состояние не должно «ждать» следующего пункта:
  // иначе после новой задачи строка появилась бы уже раскрытой. Сбрасываем только сам факт раскрытия —
  // ручное раскрытие на ЖИВОЙ очереди не трогаем (эффект реагирует только на total = 0).
  useEffect(() => {
    if (queue.view.status === "ok" && queue.view.total === 0) setQueueOpen(false);
  }, [queue.view]);
  useEffect(() => {
    // Очередь ещё не ответила — сравнивать нечего: раскрылось бы старым составом. Ждём НОВЫЙ ответ
    // на перечитывание, которое экран сделал по `accepted` (`refreshQueue` в `useTask`).
    if (acceptedAt.current === 0 || queueRevealed.current) return;
    if (queue.view.status !== "ok" || queueAnsweredAt.current < acceptedAt.current) return;
    queueRevealed.current = true;
    // R8 (живая приёмка 13.11.2026): после КАЖДОЙ «Задача принята» строка СВЁРНУТА, даже если
    // человек раскрыл её вручную перед отправкой. Слово владельца: «откроет сам». Иначе состояние
    // `queueOpen` переживало приём (и N=0), и панель появлялась раскрытой уже после следующей задачи.
    setQueueOpen(false);

    // СЛОВО ВЛАДЕЛЬЦА 13.11.2026: очередь после «Задача принята» НЕ раскрывается — «строка свёрнута,
    // откроет сам». Поэтому здесь только держим живой конец: строка «В очереди: N» встала над зацепом,
    // запас низа вырос, и без пина последняя реплика ушла бы под стек (D11 §1.2). Фокус не
    // перехватываем: после закрытия листа его вернул зацеп (D1 §5.1).
    // N = 0 — расти нечему: строки нет, слов «Задача принята.» хватает (они уже сказаны исходом).
    if (queue.view.total === 0) return;
    const keepTail = () => {
      if (stick.current && !sheetUp.current) pinToBottom();
    };
    // Три попытки — запас пишется кадром (`useBottomReserve`).
    for (const delay of [0, 80, 240]) window.setTimeout(keepTail, delay);
  }, [queue.view]);
  // Вставка старых сообщений сверху — ОКНО ТИШИНЫ для прокрутки: её поправит якорь, а не пин.
  // Без этого человек, читающий ВЕРХ короткой страницы, уезжал вниз без своего действия
  // (находка прогона t4: страница всего на 43 px выше окна — «верх» и «низ» неразличимы).
  /** «Совсем внизу» — для роста блока НАД лентой: допуск автоскролла (запас + 100) здесь не годится. */
  function atVeryBottom(): boolean {
    const doc = document.documentElement;
    return doc.scrollHeight - window.scrollY - window.innerHeight <= 24;
  }
  /** DEF-353: «самый низ» без допуска — им меряется возврат после явного жеста вверх. */
  function atRealBottom(): boolean {
    const doc = document.documentElement;
    return doc.scrollHeight - window.scrollY - window.innerHeight <= 2;
  }
  // РАНЬШЕ — вариант B (R4, слово владельца 11.11.2026): кнопки нет, старые сообщения догружаются
  // САМИ, когда человек долистал до верха. Пока запрос идёт — второй не уходит; после отказа ждём
  // человека («Повторить»), иначе каждое касание верха зацикливало бы сеть. Прокрутку не слушаем,
  // пока лист поднят: там страница инертна и строка исхода не должна дёргать историю.
  /**
   * ЯКОРЬ ВСТАВКИ СТАРШИХ (R4, V4c §6): высота ленты ДО запроса и (запасной путь) первая строка.
   *
   * Почему высота, а не только строка: прежний путь сравнивал `rect.top` того же УЗЛА, и если React
   * пересоздавал строки при вставке (`row.isConnected === false`), эффект молча выходил — документ
   * вырастал на 200, а `scrollY` нет: видимая строка уезжала ровно на высоту батча. Ворота V4c
   * воспроизвели это 1 раз из 105 и доказали числами (`docH 404→604`, `scrollY 82→282` в норме).
   */
  const olderAnchor = useRef<{ row: HTMLElement; top: number; feedHeight: number } | null>(null);
  /** Один подход к верху ленты — одна страница: взвод снимается, пока первая запись не уйдёт ниже порога. */
  const olderArmed = useRef(true);
  /** Сама лента: её ВЕРХ — точка догруза, а не верх документа (D1 §4.2, 11.11.2026). */
  const feedRef = useRef<HTMLOListElement | null>(null);
  const feedFirst = (): HTMLElement | null => {
    const feed = feedRef.current;
    return feed === null ? null : ((feed.firstElementChild as HTMLElement | null) ?? null);
  };
  /** Верх ленты `null`, если строк нет: тогда условие верха неприменимо (работает правило по высоте). */
  const feedTopNow = (): { top: number; height: number } | null => {
    const first = feedFirst();
    if (first === null) return null;
    const rect = first.getBoundingClientRect();
    return { top: rect.top, height: rect.height };
  };

  useEffect(() => {
    /**
     * Одна страница старых. Якорь — ПЕРВАЯ СТРОКА (её ключ-узел и `rect.top`), а не высота документа:
     * высота не гарантирует неподвижности, когда над лентой в тот же миг выросла очередь (D1 §4.2).
     * Окно тишины закрывает пин и наблюдатель роста, чтобы вставка не дёрнула страницу.
     */
    const startOlder = (): boolean => {
      if (!live.hasMore || live.earlierLoading || live.earlierError !== "") return false;
      const first = feedFirst();
      if (first !== null) {
        olderAnchor.current = {
          row: first,
          top: first.getBoundingClientRect().top,
          feedHeight: feedRef.current?.getBoundingClientRect().height ?? 0,
        };
      }
      olderArmed.current = false;
      olderInFlight.current = true;
      quietUntil.current = performance.now() + 1_500;
      live.showEarlier();
      return true;
    };
    /**
     * Триггер — верх ЛЕНТЫ: грузим, только когда первая запись стоит у верхнего края окна, и ровно
     * одну страницу за подход. Пока карточка вопроса и очередь в поле зрения, `feedTop` заведомо
     * больше порога — верх читают спокойно, вниз страницу не отбрасывает (D1 §4.2–§4.3).
     */
    const onScroll = () => {
      if (sheetUp.current) return;
      const first = feedTopNow();
      if (first === null) return;
      if (first.top > OLDER_TRIGGER_PX) {
        olderArmed.current = true;
        return;
      }
      // Первая запись должна быть У ВЕРХНЕГО КРАЯ, а не «где-то выше окна»: иначе прыжок в конец
      // длинной ленты (top сильно отрицательный) грузил бы старые на каждом касании низа (D1 §4.2).
      if (first.top + first.height <= 0) return;
      if (!olderArmed.current) return;
      startOlder();
    };
    window.addEventListener("scroll", onScroll, { passive: true });
    // Страница короче окна: «дойти до верха ленты» нельзя — добираем сами, кадр за кадром,
    // пока страница не станет прокручиваемой или старые не кончатся (D1 §4.2). Если строк нет
    // вовсе, условие верха неприменимо — работает только это правило по высоте документа.
    const fill = () => {
      if (document.documentElement.scrollHeight > window.innerHeight + 1) return;
      startOlder();
    };
    const frame = window.requestAnimationFrame(fill);
    return () => {
      window.removeEventListener("scroll", onScroll);
      window.cancelAnimationFrame(frame);
    };
  }, [live.hasMore, live.earlierLoading, live.earlierError, live.showEarlier]);
  // Вставка старых НЕ двигает то, что человек читает (D1 §4.2). R4: компенсируем ФАКТИЧЕСКУЮ дельту
  // высоты ЛЕНТЫ — она и есть высота вставленного батча (старые приезжают только СВЕРХУ).
  // Строка — запасной путь: если высота не изменилась, а видимая строка сдвинулась (вставка той же
  // высоты), или если узел строки пересоздан и его `rect` больше ничего не значит.
  // Авто-привязка браузера выключена (`.dp-feed { overflow-anchor: none }`), поэтому компенсация
  // ровно одна: своей нет — нет и чужой (V4c §6: чужая молча пропадала).
  useLayoutEffect(() => {
    const before = olderAnchor.current;
    if (before === null) return;
    const feed = feedRef.current;
    const height = feed === null ? before.feedHeight : feed.getBoundingClientRect().height;
    const growth = height - before.feedHeight;

    // ПЕРВИЧНЫЙ признак — сама видимая строка: она и есть обещание D1 §4.2. Компенсация по ней
    // ИДЕМПОТЕНТНА: после сдвига её `top` возвращается к прежнему, и повторный запуск ничего не
    // делает (а двойная компенсация по высоте давала −200 в прогонах).
    let compensated = false;
    if (before.row.isConnected && feed !== null && feed.firstElementChild !== before.row) {
      const delta = before.row.getBoundingClientRect().top - before.top;
      if (Math.abs(delta) > 1) {
        window.scrollBy(0, delta);
        quietUntil.current = performance.now() + 1_500;
        compensated = true;
      }
    } else if (!before.row.isConnected && Math.abs(growth) > 1) {
      // ЗАПАСНОЙ путь — только когда узла строки уже нет (React пересоздал строки, V4c §6):
      // тогда единственный измеримый след вставки — высота самой ленты.
      window.scrollBy(0, growth);
      quietUntil.current = performance.now() + 1_500;
      compensated = true;
    }
    if (compensated) before.feedHeight = height;

    // Якорь живёт до конца запроса: пока грузим — ждём следующих кусков, после — снимаем.
    // И только теперь снова разрешаем пину тянуть вниз (`olderInFlight`).
    if (!live.earlierLoading) {
      olderInFlight.current = false;
      olderAnchor.current = null;
    }
  }, [rows.length, live.earlierLoading]);

  useEffect(() => {
    olderArmed.current = true;
    olderInFlight.current = false;
    olderAnchor.current = null;
    setScrolled(farFromTop());
    // Новая сессия — новый исход: успех/отказ отправки прошлой сессии не переезжает сюда
    // (живая находка 14.11.2026); у `useStop` своего reset нет — его гасит `seenOutcome` выше.
    task.reset();
    // Новая сессия — новая лента: локальные вклинившиеся строки прошлой сессии сюда не переезжают.
    // Новая сессия — её собственные строки вклинивания из хранилища (t17): строки прошлой сессии
    // сюда не переезжают, а свои восстанавливаются (уход в список и возврат).
    steeredFor.current = sessionId;
    setSteered(loadSteered(sessionId));
    // DEF-286: вход в сессию — первый батч записей поставит ленту к последней записи (`initialPin`).
    // Фокус шапки — БЕЗ прокрутки: ранний сдвиг страницы гасил `stick` до прихода снимка.
    userUp.current = false;
    stick.current = true;
    initialPin.current = true;
    tailSeq.current = 0;
    draftLen.current = "";
    heading.current?.focus({ preventScroll: true });
  }, [sessionId]);

  // Автоскролл — только если человек был внизу; иначе позиция не меняется.
  // Здесь же живёт орган «к последнему»: «не внизу» — то же состояние, что «лента перестала следовать».
  useEffect(() => {
    const onScroll = () => {
      // Верхняя кнопка пары живёт по своему порогу (scrollY > 0); считаем ДО раннего выхода, чтобы
      // своя прокрутка (пин к живому концу) тоже её показывала/убирала.
      setScrolled(farFromTop());
      if (sheetUp.current) return;
      if (performance.now() < quietUntil.current) return;
      // DEF-353: окно тишины глушит ТОЛЬКО собственную прокрутку — жест человека (`userUp`)
      // его перебивает; допуск nearBottom не возвращает `stick`, пока человек не у самого низа.
      const now = performance.now();
      const next = scrollSteerAfterScroll(
        { stick: stick.current, userUp: userUp.current },
        {
          ownQuiet: now < ownScrollUntil.current,
          nearBottom: nearBottom(),
          atRealBottom: atRealBottom(),
        },
      );
      if (next === null) return;
      stick.current = next.stick;
      userUp.current = next.userUp;
      atEdge(!next.stick);
    };
    window.addEventListener("scroll", onScroll, { passive: true });
    return () => window.removeEventListener("scroll", onScroll);
  }, []);

  // DEF-353: намерение человека видно РАНЬШЕ события прокрутки — по самому жесту. Жест вверх
  // немедленно снимает `stick` независимо от окна тишины собственной прокрутки; следующий пин
  // не взводит его обратно.
  useEffect(() => {
    const touch = { y: 0, active: false };
    const gestureUp = () => {
      if (sheetUp.current) return;
      // Короткая лента не прокручивается: колесо/клавиша «вверх» не делает её «уехавшей».
      if (document.documentElement.scrollHeight <= window.innerHeight + 1) return;
      const next = scrollSteerAfterGesture({ stick: stick.current, userUp: userUp.current }, true);
      stick.current = next.stick;
      userUp.current = next.userUp;
      atEdge(true);
    };
    const onTouchStart = (event: TouchEvent) => {
      if (sheetUp.current || event.touches.length !== 1) return;
      touch.y = event.touches[0]?.clientY ?? 0;
      touch.active = true;
    };
    const onTouchMove = (event: TouchEvent) => {
      if (!touch.active || sheetUp.current) return;
      const y = event.touches[0]?.clientY ?? touch.y;
      // Палец едет ВНИЗ — содержимое под ним едет вверх: человек читает выше.
      if (y > touch.y + 2) gestureUp();
      touch.y = y;
    };
    const onTouchEnd = () => {
      touch.active = false;
    };
    const onWheel = (event: WheelEvent) => {
      if (event.deltaY < 0) gestureUp();
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (sheetUp.current || event.altKey || event.ctrlKey || event.metaKey) return;
      const target = event.target as HTMLElement | null;
      if (target !== null) {
        const tag = target.tagName;
        if (target.isContentEditable || tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT")
          return;
      }
      if (event.key === "ArrowUp" || event.key === "PageUp" || event.key === "Home") gestureUp();
    };
    window.addEventListener("touchstart", onTouchStart, { passive: true });
    window.addEventListener("touchmove", onTouchMove, { passive: true });
    window.addEventListener("touchend", onTouchEnd, { passive: true });
    window.addEventListener("touchcancel", onTouchEnd, { passive: true });
    window.addEventListener("wheel", onWheel, { passive: true });
    window.addEventListener("keydown", onKeyDown);
    return () => {
      window.removeEventListener("touchstart", onTouchStart);
      window.removeEventListener("touchmove", onTouchMove);
      window.removeEventListener("touchend", onTouchEnd);
      window.removeEventListener("touchcancel", onTouchEnd);
      window.removeEventListener("wheel", onWheel);
      window.removeEventListener("keydown", onKeyDown);
    };
  }, []);

  // «Новое» — запись НОВЕЕ того, что было у человека в миг отъезда от живого конца (P2 §3.4).
  // Считаем по `seq`, а не по числу строк: догруженная сверху старая страница прибавляет строки,
  // но счётчик обязан молчать (находка t4 F1). Слова о счёте — один раз за отъезд (`60` §9).
  useEffect(() => {
    if (!away) return;
    // DEF-276: считаем НЕ строки, а сообщения ВНУТРИ ходов (текст хода и готовый отчёт) —
    // две реплики, приехавшие в один ход, дают «2», а не «1» (счёт у кнопки «к последнему»).
    const freshCount = (row: FeedRow): number => {
      if (row.kind === "turn-block") {
        let fresh = 0;
        for (const item of row.items) {
          if (item.kind !== "text") continue;
          const seq = rowSeq(item.key);
          if (seq !== null && seq > awaySeq.current) fresh += 1;
        }
        if (row.report !== null) {
          const seq = rowSeq(row.report.key);
          if (seq !== null && seq > awaySeq.current) fresh += 1;
        }
        return fresh;
      }
      if (row.kind === "draft") return row.key !== awayDraftKey.current ? 1 : 0;
      if (row.kind === "user" || row.kind === "assistant") {
        const seq = feedRowSeq(row);
        return seq !== null && seq > awaySeq.current ? 1 : 0;
      }
      return 0;
    };
    const count = rows.reduce((total, row) => total + freshCount(row), 0);
    setNewCount(count);
    if (count > 0 && !announcedOnce.current) {
      announcedOnce.current = true;
      setAnnounced(t("PhoneWebToLastCountFormat", count));
    }
  }, [away, rows, t]);

  // Живой конец держится за низ и тогда, когда вырос блок НАД лентой (очередь: приняли задачу,
  // убрали пункт, перечитали после стопа), иначе последняя строка уезжает под полосу.
  // Но рост блока НАД лентой держит низ только у САМОГО низа: иначе человек, читающий верх,
  // уезжает вниз от того, что приехала очередь (находка прогона t4).
  const queueTotal = queue.view.status === "ok" ? queue.view.total : -1;
  const tailSeq = useRef(0);
  useEffect(() => {
    if (performance.now() < quietUntil.current) return;

    const tail = live.records.length > 0 ? (live.records[live.records.length - 1]?.seq ?? 0) : 0;
    const draft = live.draft?.text ?? "";
    const grewRecords = tail !== tailSeq.current;
    const grewDraft = draft !== draftLen.current;

    tailSeq.current = tail;
    draftLen.current = draft;

    // DEF-286: вход в сессию — первый батч записей/черновика СТАВИТ низ, а не оставляет там, где
    // оказалась страница до данных. Снимок и поток — один батч для человека; кадр — после вёрстки.
    if (initialPin.current && (live.records.length > 0 || live.draft !== null)) {
      initialPin.current = false;
      userUp.current = false;
      stick.current = true;
      pinToBottom();

      const settle = window.requestAnimationFrame(() => {
        if (stick.current) pinToBottom();
      });

      return () => window.cancelAnimationFrame(settle);
    }

    // DEF-286: рост ЖИВОГО ПОТОКА (черновик шага) — тоже рост ленты; раньше пин ждал записи
    // и терял низ, когда текст приходил крупными кусками (>допуска 24 px).
    const grew = grewRecords || grewDraft;

    // DEF-353: намерение «вверх» блокирует пин — рост пачки догона не возвращает ленту вниз.
    if (
      !scrollSteerGrowthPins(
        { stick: stick.current, userUp: userUp.current },
        { grew, atVeryBottom: atVeryBottom() },
      )
    )
      return;
    // В кадре, а не в том же проходе: очередь и лента успевают встать, и цель прокрутки — НОВАЯ высота.
    const frame = window.requestAnimationFrame(pinToBottom);
    return () => window.cancelAnimationFrame(frame);
  }, [rows.length, live.draft?.text, queueTotal, live.records]);

  // Пока человек внизу, любой рост страницы (очередь пришла позже, кадр встал выше, нижний стек
  // вырос) держит его внизу: иначе последняя строка уезжает под стек без единого события прокрутки.
  // Следим И за фактическим размером страницы/тела (RO), И за ИЗМЕРЕННЫМ запасом (D11 §1.2): запас
  // пишется кадром, и одного RO на теле может не хватить, если стек вырос в тот же миг.
  // ⚠️ DEF-297: `html, body { height: 100% }` (redesign.css) — высота `body` равна ОКНУ и не растёт
  // вместе с содержимым; поэтому наблюдаем ЕЩЁ И `main.dp-page` — при открытии клавиатуры его
  // `padding-bottom` едет вместе с анимируемой врезкой, и именно его рост (кадр за кадром) должен
  // держать живой конец ленты. Без этого лента оставалась там, где была, и пряталась под клавиатуру.
  useEffect(() => {
    const observer = new ResizeObserver(() => {
      if (!stick.current || sheetUp.current) return;
      // В окне тишины (только что вставили старые сверху) прокрутку не трогаем.
      if (performance.now() < quietUntil.current) return;
      pinToBottom();
    });
    observer.observe(document.body);
    if (pageRef.current !== null) observer.observe(pageRef.current);
    return () => observer.disconnect();
  }, []);

  // DEF-297: врезка клавиатуры едет rAF-кривой — низ ленты обязан ехать С НЕЙ кадр в кадр.
  // ResizeObserver привязан к rendering step (под нагрузкой его уведомления приходят пачками;
  // в headless замер: кадры 123/131/143 → 400 мс), а собственное событие хука приходит сразу
  // после записи `--dp-vv-inset`: читаем новую высоту и держим низ, если человек был внизу.
  // `body` тут не помощник: `html, body { height: 100% }` (redesign.css) держит его в размере окна.
  useEffect(() => {
    const follow = () => {
      if (!stick.current || sheetUp.current) return;
      // В окне тишины (только что вставили старые сверху) прокрутку не трогаем.
      if (performance.now() < quietUntil.current) return;
      pinToBottom();
    };
    window.addEventListener(VV_INSET_EVENT, follow);
    return () => window.removeEventListener(VV_INSET_EVENT, follow);
  }, []);

  // Рост НИЖНЕГО СТЕКА (раскрылась очередь) — тоже рост страницы: если человек у живого конца,
  // держим его там же. `sheetUp` — пока лист поднят, страница инертна и прокрутка не наша.
  useEffect(() => {
    if (!stick.current || sheetUp.current) return;
    if (performance.now() < quietUntil.current) return;
    const frame = window.requestAnimationFrame(pinToBottom);
    return () => window.cancelAnimationFrame(frame);
  }, [reserve]);

  // Строка исхода в полосе: сначала «идёт/принято/отказ» отправки, потом стоп.
  const status: ComposerStatus = (() => {
    // D11 §3.5: ноль — пустая величина, «В очереди: 0» не печатается (живая находка 14.11.2026).
    const inbox = queue.view.status === "ok" && queue.view.total > 0 ? queue.view.total : null;
    if (taskOutcome.kind === "sending")
      return { words: t("PhoneTaskBusy"), tone: "quiet", inbox: null };
    // DEF-274 (слово владельца 12.12: «совсем излишняя»): строки «Задача принята.» больше НЕТ.
    // Исход `accepted` остаётся (по нему обновляется очередь и лист закрывается), но слов не несёт.
    if (taskOutcome.kind === "accepted") return { words: "", tone: "ok", inbox };
    if (taskOutcome.kind === "failed")
      return { words: taskOutcome.words, tone: "danger", inbox: null };
    if (stopOutcome.kind === "stopped") return { words: stopOutcome.words, tone: "ok", inbox };
    if (stopOutcome.kind === "idle") return { words: stopOutcome.words, tone: "quiet", inbox };
    if (stopOutcome.kind === "failed")
      return { words: stopOutcome.words, tone: "danger", inbox: null };
    return { words: "", tone: "quiet", inbox: null };
  })();

  // «Повторить» вместо «Отправить задачу» — только если текст НЕ менялся после отказа
  // (та же попытка с тем же requestId, контракт §7.1) И отказ ПОВТОРЯЕМЫЙ (t2 §6.3):
  // «фото большое / не тот формат / не прочиталось» повтором не лечатся — там снова «Отправить».
  const primaryLabel =
    taskOutcome.kind === "failed" &&
    taskOutcome.repeatable &&
    taskOutcome.requestId !== "" &&
    taskOutcome.requestId === draft.requestId
      ? ("PhonePageRepeatButton" as const)
      : ("PhoneWebTaskSend" as const);

  const stopPanel: StopPanel | null = stopVisible
    ? {
        // DEF-275: постоянной подсказки «Текущий ход остановится…» больше НЕТ — слова стопа
        // показываются кратким тостом ПОСЛЕ нажатия и гаснут сами (эффект ниже).
        label: t("PhoneWebStop"),
        busy: stop.stopping,
        onStop: () => {
          task.reset();
          stop.stop();
        },
      }
    : null;

  // DEF-275 (слово владельца 12.12): исход стопа — краткий тост, а не постоянный текст.
  // Гасим сами через 5 с: «Ход остановлен» / «Уже не работает» / отказ не висят над вводом.
  useEffect(() => {
    if (stop.outcome.kind === "none" || stop.outcome.kind === "stopping") return;
    const timer = window.setTimeout(() => stop.clear(), 5000);
    return () => window.clearTimeout(timer);
  }, [stop.outcome.kind, stop.clear]);

  const failure = live.failure;
  const failureKind = failure === null ? "none" : liveFailureWords(failure.code);
  /**
   * ФИНАЛЬНЫЙ отказ: лента сама не откроется (постоянный «too-many», сессия не открылась,
   * подчинённая сессия). Его блок и есть ЕДИНСТВЕННЫЙ ответ экрана (D2 F-04).
   */
  const finalFailure =
    failureKind === "too-many" || failureKind === "missing" || failureKind === "subagent";
  /**
   * Одно состояние — один ответ (60 §0, §7; D2 F-04):
   * при финальном отказе строки обрыва НЕТ (её место занял блок), а «Подключаюсь…» печатается
   * только пока это правда.
   */
  /** Лента из офлайн-снапшота (localStorage): она уже открыта — «обрыв» в шапке её не отменяет. */
  const fromSnapshot = live.cachedAt !== null;
  const connectionLost =
    !finalFailure && !fromSnapshot && (live.status === "error" || live.status === "lost");
  const showConnecting =
    live.status === "connecting" && !connectionLost && !finalFailure && !fromSnapshot;
  /**
   * F-07: ЗАГОЛОВОК ЭКРАНА НАЗЫВАЕТ ТО, ЧТО СЛУЧИЛОСЬ (P2 §4). Лестница из четырёх ступеней:
   * имя → «Сессия не открылась» (финальный отказ и обрыв: имени нет и лента не открылась) →
   * «Подключаюсь к сессии…» (имени ещё нет, связь не потеряна) → «Без названия» — и только
   * тогда, когда сессия ОТКРЫТА и имени у неё правда нет: в списке это слово честно, в беде — нет.
   */
  /**
   * S6: КАРАНДАШ В ШАПКЕ ОТКРЫТОЙ СЕССИИ (слово владельца; `t1` §2 — из списка переименования нет).
   * Принятое дверью имя показываем СРАЗУ: список перечтётся сам, а шапка не должна ждать.
   */
  const [renamedTitle, setRenamedTitle] = useState<string | null>(null);
  /** Орган-источник шторки переименования: в него вернётся фокус после закрытия. */
  const [renameFrom, setRenameFrom] = useState<HTMLElement | null>(null);
  const shownTitle = renamedTitle ?? title;
  const headingText =
    shownTitle !== null
      ? shownTitle
      : finalFailure || connectionLost
        ? t("PhoneWebSessionMissingTitle")
        : fromSnapshot || live.status === "live"
          ? t("PhoneWebUntitled")
          : t("PhoneWebLiveConnecting");
  /** Имя органа «к последнему»: при счёте > 0 — со словами о новых, при 0 — просто имя (P2 §3.5). */
  const toLastLabel = newCount > 0 ? t("PhoneWebToLastCountFormat", newCount) : t("PhoneWebToLast");
  return (
    <main
      ref={pageRef}
      className="dp-page dp-page-composer dp-page-session"
      // Поднятый лист ввода делает страницу инертной: скрим и лист живут в портале, фокус — только в листе.
      inert={sheetOpen || renameFrom !== null}
      data-bottom-reserve={BOTTOM_RESERVE_PX}
    >
      {/* ЛИПКАЯ ШАПКА сессии (R2, слово владельца 11.11.2026): возврат к списку — иконка-кнопка 44×44,
          видна ВСЕГДА, текстовая строка-ссылка убрана. */}
      <header className="hdr dp-head dp-head-session">
        <div className="hdr__title-block dp-head-session-row">
          <button
            type="button"
            className="dp-quiet dp-icon-button dp-head-back"
            aria-label={t("PhoneWebBackToList")}
            onClick={onBack}
          >
            <IconBack />
          </button>
          <h1 ref={heading} className="hdr__title" tabIndex={-1}>
            {headingText}
          </h1>
        </div>
        <div className="hdr__actions dp-head-actions">
          <ConnectionBadge t={t} lang={lang} />
          {!finalFailure ? (
            <button
              type="button"
              className="dp-quiet dp-icon-button dp-head-rename"
              aria-label={t("PhoneWebRenameSession")}
              onClick={(event) => setRenameFrom(event.currentTarget)}
            >
              <IconEdit />
            </button>
          ) : null}
        </div>
        {/* Метёка — только когда строка сессии ИЗВЕСТНА: при row === null «Подключаюсь…» и строка
            обрыва стояли рядом — два ответа на один вопрос (D2 F-04). */}
        {/* Мета — только когда состояние ЕСТЬ: пока поток не живой и строки нет, молчим (D3 §1.2). */}
        {state !== null ? (
          <p className="dp-meta">
            {/* DEF-291: сегменты — ОТДЕЛЬНЫЕ spans, статус и число ходов — `nowrap` и не теряются
                обрезкой (раньше — одна nowrap-строка с ellipsis). DEF-300 (вердикт владельца «убери
                его»): СЕГМЕНТА ФАЗЫ «Готовит следующий шаг» здесь больше НЕТ — остаются статус и ходы. */}
            <span className="dp-meta-state">
              <StateMark tone={state.tone} spin={state.key === "PhoneWebStateRunning"} />
              {t(state.key)}
            </span>
            {row !== null && row.turns > 0 ? (
              <span className="dp-meta-turns">{t("PhoneWebStatsFormat", row.turns)}</span>
            ) : null}
          </p>
        ) : null}
        {/* Строка «Подключаюсь…» нужна только там, где h1 несёт ИМЯ: когда это слово уже в h1,
            вторая такая же строка была бы вторым ответом на один вопрос (P2 §4, `60` §9). */}
        {showConnecting && title !== null ? (
          <p className="dp-note">{t("PhoneWebLiveConnecting")}</p>
        ) : null}
        {showConnecting && row !== null && row.outline !== "" ? (
          <p className="dp-note">{row.outline}</p>
        ) : null}
        {/* Путь повторения — СРАЗУ под словами обрыва, в липкой шапке (D2 F-05): на длинной ленте
            он виден без прокрутки, а в конце страницы его нет вовсе. */}
      </header>

      {/* Волна 7 (трек C): бейдж копии — свежесть ДАННЫХ (cachedAt), один узел на экран.
          Время связи показывает попап значка (трек A); это другое число и другой вопрос. */}
      {/* DEF-318: ТОЛЬКО вне ONLINE — online cache-first вход в сессию иначе мигал бейджем. */}
      {!online && live.cachedAt !== null ? <CopyBadge t={t} at={live.cachedAt} /> : null}
      {/* Финальный отказ — ОДИН ответ: его блок, его слова и единственный путь (D2 F-04, F-05). */}
      {failureKind === "too-many" ? (
        <div className="dp-error-block" role="alert">
          <p>{t("PhoneWebTooManyScreens")}</p>
          <div className="dp-actions">
            <button type="button" className="dp-quiet dp-reconnect" onClick={live.retry}>
              {t("PhoneWebReconnect")}
            </button>
          </div>
        </div>
      ) : null}

      {failureKind === "subagent" || failureKind === "missing" ? (
        // Первая строка — ОБЪЯСНЕНИЕ, а не повтор заголовка: слово «Сессия не открылась» уже стоит
        // в h1, и вторая такая же строка была бы двумя ответами на один вопрос (P2 §4, `60` §9).
        <div className="dp-error-block" role="alert">
          <p>
            {failureKind === "subagent"
              ? t("PhoneWebSubagentRefused")
              : t("PhoneWebSessionMissing")}
          </p>
          <div className="dp-actions">
            <button type="button" className="dp-quiet dp-reconnect" onClick={live.retry}>
              {t("PhoneWebReconnect")}
            </button>
          </div>
        </div>
      ) : null}

      {/* Кнопки «Показать раньше» больше нет (R4, вариант B): старые сообщения догружаются сами
          при прокрутке вверх — эффект ниже. */}

      {/* Вопрос больше не секция ленты (D11 §4.2, DEF-145): он — ПОВЕРХНОСТЬ над лентой в нижнем
          стеке, первым сверху (над очередью и зацепом). Здесь его нет вовсе — иначе человек снова
          искал бы его в тексте ленты. */}

      {pendingElsewhere && pending !== null ? (
        <p className="dp-status" role="status">
          {t("PhoneWebQuestionElsewhere")}{" "}
          <a
            className="dp-link"
            href={`/?session=${encodeURIComponent(pending.sessionId)}`}
            onClick={(event) => {
              event.preventDefault();
              onOpenSession(pending.sessionId);
            }}
          >
            {t("PhoneWebOpen")}
          </a>
        </p>
      ) : null}

      {failureKind === "other" && failure !== null && failure.message !== "" ? (
        <p className="dp-note">{joinReason(t("PhoneWebSessionMissing"), failure.message)}</p>
      ) : null}
      {/* Отказ догона — ТОНКАЯ строка + «Повторить» (R4): слова из существующих ключей
          (`PhoneWebOlderFailed` + `PhonePageRepeatButton`), новых слов нет. */}
      {live.earlierError !== "" ? (
        <p className="dp-note dp-earlier-error" role="alert">
          <span>{joinReason(t("PhoneWebOlderFailed"), live.earlierError)}</span>{" "}
          <button type="button" className="dp-link-button" onClick={live.showEarlier}>
            {t("PhonePageRepeatButton")}
          </button>
        </p>
      ) : null}

      {live.records.length === 0 && live.status === "connecting" ? (
        <ul className="dp-skeleton" aria-hidden="true">
          <li />
          <li />
        </ul>
      ) : null}

      {empty ? (
        <div className="dp-empty">
          <h2>{t("PhoneWebSessionEmptyTitle")}</h2>
          <p>{t("PhoneWebSessionEmpty")}</p>
        </div>
      ) : null}

      {/* Очередь больше НЕ секция ленты (D11 §3.3): её место — нижний стек, между вопросом и зацепом.
          Здесь, в потоке, её нет вовсе — иначе человек снова искал бы её «где-то наверху». */}
      {rows.length > 0 || task.optimistic !== null ? (
        <ol className="dp-feed" ref={feedRef}>
          {rows.map((rowItem, index) => {
            const stamp = stamps[index] ?? 0;
            const day = dayStart[index] && stamp > 0 ? dayLabel(stamp, lang, t) : undefined;
            const dayClass = day === undefined ? "" : " dp-day-start";
            const timeWords =
              rowItem.kind === "user" ? clockTime(rowItem.time, lang) : clockTime(stamp, lang);

            switch (rowItem.kind) {
              case "turn-block":
                return (
                  <li
                    key={rowItem.key}
                    className={"dp-turn-block" + dayClass + arriveClass(rowItem.key)}
                    data-day={day}
                  >
                    <TurnBlock
                      row={rowItem}
                      t={t}
                      onMarkupClick={onMarkupClick}
                      onCopy={copyText}
                    />
                  </li>
                );
              case "user": {
                return (
                  <li
                    key={rowItem.key}
                    className={"dp-msg-row" + dayClass + arriveClass(rowItem.key)}
                    data-day={day}
                  >
                    <CopyMenuTarget
                      as="div"
                      className="dp-msg dp-user msg msg--user"
                      data-steered={rowItem.key.startsWith("user:steered:") ? "on" : undefined}
                      text={rowItem.text}
                      label={t("PhoneWebMessageActions")}
                      t={t}
                      onCopy={copyText}
                    >
                      {rowItem.text}
                      {rowItem.photos.length > 0 ? (
                        <PhotoGroup t={t} sessionId={sessionId} ids={rowItem.photos} />
                      ) : null}
                      {rowItem.attachment !== null ? (
                        <p className="dp-attachment">{rowItem.attachment}</p>
                      ) : null}
                      {timeWords !== "" ? <span className="dp-msg-time">{timeWords}</span> : null}
                    </CopyMenuTarget>
                  </li>
                );
              }
              case "assistant":
                // РАЗМЕТКА — только здесь (S3c): renderMarkup = render → sanitize → set.
                return (
                  <CopyMenuTarget
                    as="li"
                    key={rowItem.key}
                    className={
                      "dp-msg dp-agent msg msg--agent" + dayClass + arriveClass(rowItem.key)
                    }
                    data-day={day}
                    text={rowItem.text}
                    label={t("PhoneWebMessageActions")}
                    t={t}
                    onCopy={copyText}
                  >
                    <div
                      className="dp-md"
                      onClick={onMarkupClick}
                      dangerouslySetInnerHTML={{
                        __html: renderMarkup(rowItem.text, t("PhoneWebCopyLabel")),
                      }}
                    />
                    {timeWords !== "" ? <span className="dp-msg-time">{timeWords}</span> : null}
                  </CopyMenuTarget>
                );
              case "draft":
                return (
                  <li
                    key={rowItem.key}
                    className={
                      "dp-msg dp-agent dp-draft msg msg--agent" +
                      dayClass +
                      arriveClass(rowItem.key)
                    }
                    data-day={day}
                  >
                    {rowItem.text}
                  </li>
                );
              case "reasoning":
                // DEF-279: размышление вне хода (обрезанная/чужая лента) — одиночный свёрнутый блок:
                // ничего не теряем и ничего не раскрываем за человека.
                return (
                  <li
                    key={rowItem.key}
                    className={"dp-msg-row" + dayClass + arriveClass(rowItem.key)}
                    data-day={day}
                  >
                    <ReasoningBlock text={rowItem.text} t={t} />
                  </li>
                );
              case "tool":
                return (
                  <li
                    key={rowItem.key}
                    className={"dp-tool turn turn--quiet" + dayClass + arriveClass(rowItem.key)}
                    data-day={day}
                  >
                    {rowItem.text}
                  </li>
                );
              case "error":
                return (
                  <li
                    key={rowItem.key}
                    className={"dp-error turn turn--err" + dayClass + arriveClass(rowItem.key)}
                    data-day={day}
                    role="alert"
                  >
                    {rowItem.label}
                  </li>
                );
              default:
                return null;
            }
          })}
          {/* ВОЛНА 8 (трек A, 4.4): сообщение сразу в ленте, пока дверь думает; снимается
              ответом (`accepted` — очередь, `failed` — текст вернулся в поле). */}
          {task.optimistic !== null ? (
            <li className="dp-msg-row dp-optimistic" data-optimistic="on">
              <div className="dp-msg dp-user msg msg--user">{task.optimistic}</div>
            </li>
          ) : null}
          {/* Вопрос — В ЛЕНТЕ (волна 2d): свёрнутая карточка, по «Ответить» раскрывается на месте. */}
          {pendingHere && pending !== null ? (
            <InlineQuestion
              t={t}
              question={pending}
              onSend={question.send}
              onCancel={question.cancel}
              suspend={question.suspend}
            />
          ) : null}
          {outcomeHere !== null ? <QuestionOutcomeBlock t={t} state={outcomeHere} /> : null}
        </ol>
      ) : null}

      {/* «К последнему сообщению» (хвост S4a, P2 §3): орган виден только когда лента не внизу,
          и исчезает у живого конца — поэтому последнее сообщение под ним не оказывается никогда.
          Видимого слова на кнопке нет: имя несёт иконка, счёт — знак и слова в имени.
          В разметке — после ленты и перед полосой задачи: порядок обхода совпадает с видимым. */}
      {/* Пара «вверх/вниз» (D1 §1.2, слово владельца 11.11.2026): НИЖНЯЯ не сдвинута (96/8,
          прежнее место), ВЕРХНЯЯ — над ней (148/8, +60). Обе после ленты и перед полосой задачи,
          порядок разметки = видимому: верхняя → нижняя. Видимого слова нет, счёта у верхней нет,
          порядок разметки = видимому: верхняя → нижняя. Волна 8 (7.4): верхняя — только при
          прокрутке >2 экранов (`TO_TOP_SCREENS`), поэтому `scrollTo(0, 600)` её больше не показывает. */}
      {scrolled ? (
        <button
          type="button"
          className="dp-toup"
          aria-label={t("PhoneWebToTop")}
          onClick={jumpToTop}
        >
          <IconArrowUp aria-hidden="true" />
        </button>
      ) : null}
      {away ? (
        <button type="button" className="dp-tolast" aria-label={toLastLabel} onClick={jumpToLast}>
          <IconArrowDown aria-hidden="true" />
          {newCount > 0 ? (
            <span className="dp-badge dp-tolast-badge" aria-hidden="true">
              {newCount > 99 ? "99+" : newCount}
            </span>
          ) : null}
        </button>
      ) : null}
      {/* Счёт словами — один раз за отъезд: цифра в значке `aria-hidden`, без этих слов читалка
          сказала бы только имя кнопки и человек не узнал бы, что там что-то новое (SC 4.1.3). */}
      <span className="dp-visually-hidden" role="status">
        {announced}
      </span>
      {/* «Скопировано» (DEF-202): ОДИН `role="status"` без видимого текста (`60` §8). Узел
          ПОЯВЛЯЕТСЯ на время подтверждения и СНИМАЕТСЯ (1,5 с), а `key` даёт новый узел на каждое
          нажатие — иначе повторное копирование не объявилось бы. */}
      {copiedVoice !== null ? (
        <span key={copiedVoice} className="dp-visually-hidden" role="status">
          {t("PhoneWebCopied")}
        </span>
      ) : null}

      {/* Кнопки в конце страницы НЕТ (D2 F-05): путь повторения живёт только рядом со словами
          обрыва (липкая шапка) и в блоке финального отказа. */}

      {/* ── S3: НИЖНИЙ СТЕК (D11 §1.1): вопрос → очередь → зацеп шторки. ─────────────────────────────
          Портал в `body` (`BottomStack`), `fixed` у низа, z 10 — между парой (2) и листом (40).
          Порядок задаёт РАЗМЕТКА, а не z-index: раскрытие очереди ПОДНИМАЕТ то, что выше, а не
          накрывает — поэтому очередь стоит между вопросом (W10) и зацепом (W11).
          Пока лист ввода поднят, стек лежит ПОД ним (z 40 > 10), `main` инертен — и САМ СТЕК тоже
          (`inert={sheetOpen}`): он портал в `body`, `inert` на `main` его не накрывает, а внутри с W10
          живёт форма вопроса. Иначе читалка читала бы под скримом то, чего человек не видит. */}
      <BottomStack inert={sheetOpen} className="dp-bottom-session">
        {/* Вопрос — В ЛЕНТЕ; «уже отвечен на компьютере» (DEF-299) — краткий тост в стеке,
            очередь и композер здесь же. */}
        {/* DEF-309 (часть 2): офлайн-очередь — счёт и действия; «Отправить» только на фоне
            свежего live-снимка и лишь по нажатию человека (никакой авто-отправки). */}
        <OfflineQueueNotice
          t={t}
          sessionId={sessionId}
          online={online}
          ready={live.status === "live"}
          onSent={() => refreshQueue.current()}
        />
        <QueueSection
          t={t}
          lang={lang}
          sessionId={sessionId}
          queue={queue}
          remove={remove}
          steer={steer}
          edit={editAction}
          // «Отправить в текущий ход» живёт по ТОЙ ЖЕ величине, что «Остановить» (F-13): при висящем
          // вопросе хода нет — и вклиниться некуда, орган погашен, а причину говорит метка места.
          canSteer={stopVisible && online}
          onEditRequest={(item) => {
            setEditRefusal("");
            setEditing(item);
          }}
          idPrefix={sessionId}
          open={queueOpen}
          onOpenChange={setQueueOpen}
          onCopy={copyText}
        />
        {/* DEF-299: «вопрос уже отвечен на компьютере» — краткий тост (~5 с) В ПОТОКЕ нижнего
            стека: не перекрывает ни композер, ни шапку; сам гаснет (`useQuestion`), повторный
            опрос того же `taken` его не возвращает. */}
        <ToastStack>
          {noticeHere !== null ? <QuestionTakenToast t={t} message={noticeHere.message} /> : null}
          {undo !== null ? (
            <Toast className="dp-toast-undo">
              <span className="dp-toast-text">{t("PhoneWebQueueChip")}</span>
              <button
                type="button"
                className="dp-toast-action"
                onClick={() => {
                  setUndo(null);
                  remove.confirm(undo.itemId);
                }}
              >
                {t("PhoneWebQueueCancel")}
              </button>
            </Toast>
          ) : null}
          {copyToast !== null ? (
            <Toast key={copyToast.id} className="dp-toast-copy">
              <p className="dp-toast-text">{copyToast.message}</p>
            </Toast>
          ) : null}
        </ToastStack>
        <TaskComposer
          t={t}
          idPrefix="dp-session"
          headingLevel={2}
          headingKey="PhoneWebTaskTitle"
          note={null}
          draft={draft}
          sending={task.sending}
          status={status}
          // ОТПРАВКА КОМПОЗЕРА — ВСЕГДА В ОЧЕРЕДЬ (t4, находка 3): стрелки вклинивания в композере
          // нет, `steer` доступен только «отправить» у пункта очереди. Отправка при идущем ходе
          // не уходит в steer: это тот же путь.
          onSend={() => {
            undoBase.current = {
              text: draft.text.trim(),
              ids: new Set(
                queue.view.status === "ok" ? queue.view.items.map((item) => item.id) : [],
              ),
            };
            photo.dismiss();
            task.send("queue");
          }}
          primaryLabel={primaryLabel}
          stop={stopPanel}
          offline={!online}
          // DEF-314: лента сама держит низ, только пока stick=true (DEF-286); выше низа
          // фокус/клавиатура/ввод не двигают прокрутку (хук ввода получает этот же ref).
          stick={stick}
          // ФОТО — только в сессии (дверь D1). «Вклиниться» в композере больше нет — довод
          // `canSteer` остался ради сигнатуры и не читается.
          photo={photo}
          mode="inline"
          compact
          onSheetOpenChange={sheetChanged}
          accepted={taskOutcome.kind === "accepted"}
          edit={editPanel}
        />
      </BottomStack>

      {/* ШТОРКА ПЕРЕИМЕНОВАНИЯ — та же, что у пространства (`RenameSheet`): одно правило на два
          имени. Дверь зовёт лист, экран только принимает имя. */}
      {renameFrom !== null ? (
        <RenameSheet
          t={t}
          kind="session"
          initial={shownTitle ?? ""}
          from={renameFrom}
          onClose={() => setRenameFrom(null)}
          onSaved={(answer) => setRenamedTitle(answer.title)}
          save={(title) => sendSessionRename(sessionId, title)}
        />
      ) : null}
    </main>
  );
}
