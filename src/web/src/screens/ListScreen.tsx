// Экран «Список сессий» (`/`) — вид «чаты» из утверждённого макета (`list-chats.html`, 06.12.2026).
//
// Поведение прежнее: строки — ссылки с глубокой ссылкой; группы пространств сворачиваются; «⋮»
// открывает переименование; blank-сессии скрыты, вопрос — не пустота. Меняется ВИД: 72 px,
// превью последнего ответа (`SessionItem.outline`), время справа, счётчик очереди, значок связи.
// Состояние всегда словом — цвет только второй носитель (WCAG 1.4.1).

import {
  useEffect,
  useRef,
  useState,
  type KeyboardEvent as ReactKeyboardEvent,
  type PointerEvent as ReactPointerEvent,
} from "react";
import {
  ApiFailure,
  sendSessionArchive,
  sendSessionUnarchive,
  sendWorkspaceRename,
  type RenameAnswer,
} from "../api";
import { useSessions } from "../hooks/useSessions";
import { useConnectionStatus } from "../connection/useConnection";
import {
  cacheUsage,
  clearOfflineCache,
  CACHE_LIMIT_CHOICES,
  pruneByLimit,
  readCacheLimit,
  takePruneNotice,
  writeCacheLimit,
  type CacheUsage,
  type PruneResult,
} from "../model/offlineCache";
import { useVisible } from "../hooks/visibility";
import { getOfflineQueueSnapshot } from "../model/offlineQueue";
import {
  groupRows,
  toRow,
  visibleCounts,
  visibleItems,
  type ListRow,
  type SessionGroup,
} from "../model/list";
import { ConnectionBadge } from "../components/ConnectionBadge";
import { installHintKey, installRowVisible } from "../components/InstallSheet";
import { IconArchive, IconChevronRight, IconEdit, IconPlus } from "../components/icons";
import { Toast, ToastStack } from "../components/Toast";
import { QuestionCard } from "../components/QuestionCard";
import { RenameSheet } from "../components/RenameSheet";
import "../styles/settings.css";
import { Sheet, focusBack } from "../components/Sheet";
import { StateMark } from "../components/StateMark";
import { WaitingBell } from "../components/WaitingBell";
import type { QuestionApi } from "../hooks/useQuestion";
import { clockTime } from "../view/format";
import { formatTime, joinReason, type T } from "../words";
import type { Lang } from "../boot";
import { setInterfaceLang } from "../i18n";
import { applyTheme, type Theme } from "../theme";
import { CopyBadge } from "../components/CopyBadge";
import { STAGGER_CAP } from "../view/arrivals";
import { flashTarget, soften } from "../view/motion";
export type ListScreenProps = {
  t: T;
  lang: Lang;
  onOpen: (sessionId: string) => void;
  /** S3: «Новая задача» — переход на `/?new=1` (клиентский, сервер не зовётся). */
  onNew: () => void;
  /** Строка, на которую вернуть фокус после «К списку» (контракт §3.1). */
  focusSessionId: string | null;
  question: QuestionApi;
};

/** Три точки вертикально — наш знак «действия», без текста: имя несёт `aria-label`. */
function Dots() {
  return (
    <span className="dp-dots" aria-hidden="true">
      <i />
      <i />
      <i />
    </span>
  );
}

/** Первая буква имени — «аватар» строки-чата; при пустом имени — наш знак сессии. */
function chip(title: string): string {
  const letter = title.trim().slice(0, 1);
  return letter === "" ? "•" : letter.toLocaleUpperCase();
}

/**
 * СТРОКА СЕССИИ — строка-чат: 72 px, имя, превью последнего ответа, время справа, счётчик
 * очереди. `dp-*`-классы оставлены: по ним живут проверки и прежние правила вида.
 */
/** Порог открытия кнопки (96 px — утверждённый макет) и полного свайпа (60 % ширины строки). */
const SWIPE_REVEAL = 96;
const SWIPE_COMMIT_RATIO = 0.6;
/** Долгое нажатие строки — меню «В архив» (путь без жеста, WCAG 2.5.1). */
const LONG_PRESS_MS = 500;
/** После жеста или долгого нажатия браузерный click ещё летит — его не исполняем. */
const CLICK_SUPPRESS_MS = 600;
/** Undo-тост «Сессия в архиве · Вернуть» — 5 с (M3 snackbar). */
const UNDO_MS = 5000;
const ERROR_TOAST_MS = 6000;
/** PTR: предел раскрытия индикатора (px) и порог, после которого отпускание обновляет список. */
const PULL_MAX = 64;
const PULL_TRIGGER = 48;

/** Меню строки: где встать и какую сессию архивировать. */
type RowMenuTarget = { anchor: HTMLElement; sessionId: string };

function SessionRow({
  row,
  lang,
  onOpen,
  index,
  t,
  open,
  otherOpen,
  onReveal,
  onArchive,
  onMenu,
}: {
  row: ListRow;
  lang: Lang;
  onOpen: (id: string) => void;
  /** Номер строки для «лесенки» появления (кап 8 — `view/arrivals.ts`). */
  index: number;
  t: T;
  /** Кнопка «Архив» открыта (только у одной строки списка). */
  open: boolean;
  /** Открыта ДРУГАЯ строка — тап по этой закрывает её, а не открывает сессию. */
  otherOpen: boolean;
  onReveal: (sessionId: string | null) => void;
  onArchive: (sessionId: string) => void;
  onMenu: (target: RowMenuTarget) => void;
}) {
  const preview = row.item.outline !== "" ? row.item.outline : row.state;
  const time = clockTime(row.item.updatedAt, lang);
  const liRef = useRef<HTMLLIElement>(null);
  /** Долгое нажатие: таймер и точка касания. */
  const press = useRef<{ timer: number; x: number; y: number } | null>(null);
  /** Свайп: с какого места и с какой базой (открыта ли строка) начали. */
  const drag = useRef<{
    pointerId: number;
    startX: number;
    startY: number;
    base: number;
    width: number;
    moved: boolean;
  } | null>(null);
  const suppressClick = useRef(0);
  const [offset, setOffset] = useState(0);
  const [dragging, setDragging] = useState(false);

  const cancelPress = () => {
    const current = press.current;
    if (current !== null) window.clearTimeout(current.timer);
    press.current = null;
  };

  useEffect(() => () => cancelPress(), []);

  const openMenu = () => {
    // Фокус возвращается ССЫЛКЕ строки (li сама не фокусируема), а меню встаёт по её рамке.
    const anchor = liRef.current?.querySelector<HTMLElement>("a.dp-row") ?? null;
    if (anchor === null) return;
    suppressClick.current = Date.now() + CLICK_SUPPRESS_MS;
    onMenu({ anchor, sessionId: row.item.sessionId });
  };

  const onPointerDown = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (event.pointerType === "mouse" && event.button !== 0) return;
    if (otherOpen) onReveal(null);
    const li = liRef.current;
    const base = open ? -SWIPE_REVEAL : 0;
    drag.current = {
      pointerId: event.pointerId,
      startX: event.clientX,
      startY: event.clientY,
      base,
      width: li === null ? 0 : li.getBoundingClientRect().width,
      moved: false,
    };
    // Долгое нажатие — только палец/перо (мышь имеет правую кнопку → то же меню).
    if (event.pointerType !== "mouse") {
      const timer = window.setTimeout(() => {
        press.current = null;
        const current = drag.current;
        if (current !== null && current.moved) return;
        openMenu();
      }, LONG_PRESS_MS);
      press.current = { timer, x: event.clientX, y: event.clientY };
    }
  };

  const onPointerMove = (event: ReactPointerEvent<HTMLDivElement>) => {
    const current = drag.current;
    if (current === null || current.pointerId !== event.pointerId) return;
    const dx = event.clientX - current.startX;
    const dy = event.clientY - current.startY;
    if (!current.moved) {
      if (Math.abs(dx) <= 8 || Math.abs(dx) <= Math.abs(dy)) {
        // Вертикальное движение — это прокрутка, не наш жест: долгое нажатие отменяем.
        if (Math.abs(dy) > 8 && Math.abs(dy) > Math.abs(dx)) cancelPress();
        return;
      }
      current.moved = true;
      cancelPress();
      setDragging(true);
      event.currentTarget.setPointerCapture(event.pointerId);
    }
    const reach = current.width * SWIPE_COMMIT_RATIO;
    setOffset(Math.min(0, Math.max(-reach, current.base + dx)));
  };

  const finishDrag = (event: ReactPointerEvent<HTMLDivElement>) => {
    const current = drag.current;
    cancelPress();
    if (current === null || current.pointerId !== event.pointerId) return;
    drag.current = null;
    if (!current.moved) return;
    setDragging(false);
    suppressClick.current = Date.now() + CLICK_SUPPRESS_MS;
    const dx = event.clientX - current.startX;
    const reach = current.width * SWIPE_COMMIT_RATIO;
    const raw = current.base + dx;
    setOffset(0);
    // Полный свайп (дальше 60 % ширины) — архив СРАЗУ после отпускания (вариант A владельца).
    if (event.type === "pointerup" && raw <= -reach) {
      onArchive(row.item.sessionId);
      return;
    }
    onReveal(raw <= -SWIPE_REVEAL / 2 ? row.item.sessionId : null);
  };

  return (
    <li
      className={"dp-list-row w8-swipe" + (open ? " w8-swipe--reveal" : "")}
      data-stagger={Math.min(index, STAGGER_CAP)}
      ref={liRef}
    >
      <button
        type="button"
        className="w8-swipe-action"
        tabIndex={open ? 0 : -1}
        aria-hidden={open ? undefined : true}
        aria-label={t("PhoneWebArchiveLabelFormat", row.title)}
        style={
          offset < -SWIPE_REVEAL
            ? { width: -offset, paddingLeft: Math.max(0, -offset - SWIPE_REVEAL) }
            : undefined
        }
        onClick={() => onArchive(row.item.sessionId)}
      >
        <IconArchive className="w8-swipe-ic" />
        {t("PhoneWebArchiveAction")}
      </button>
      <div
        className={"w8-swipe-front" + (dragging ? " w8-swipe--drag" : "")}
        style={offset !== 0 ? { transform: `translateX(${offset}px)` } : undefined}
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={finishDrag}
        onPointerCancel={finishDrag}
      >
        {/* Ссылка НЕ тащится нативно: иначе браузер начинает drag-and-drop и шлёт pointercancel,
            свайп обрывается на первом же движении (найдено e2e: класс drag не успевал встать). */}
        <a
          className="dp-row chat"
          href={row.href}
          draggable={false}
          onDragStart={(event) => event.preventDefault()}
          data-session={row.item.sessionId}
          onClick={(event) => {
            // Ссылка остаётся ссылкой (глубокая ссылка, «открыть в новой вкладке»),
            // но обычное нажатие ведёт без перезагрузки страницы.
            if (event.metaKey || event.ctrlKey || event.shiftKey) return;
            event.preventDefault();
            if (Date.now() < suppressClick.current) return;
            if (open || otherOpen) {
              onReveal(null);
              return;
            }
            onOpen(row.item.sessionId);
          }}
          onContextMenu={(event) => {
            event.preventDefault();
            openMenu();
          }}
          onKeyDown={(event: ReactKeyboardEvent<HTMLAnchorElement>) => {
            // Клавиатурный путь к меню (WCAG 2.1.1): фокус на строке + клавиша контекстного меню.
            if (event.key !== "ContextMenu" && !(event.shiftKey && event.key === "F10")) return;
            event.preventDefault();
            openMenu();
          }}
        >
          <span className="chat__chip" aria-hidden="true">
            {chip(row.title)}
          </span>
          <span className="dp-row-main chat__main">
            <span className="dp-row-title chat__name">{row.title}</span>
            <span className="dp-row-meta chat__preview">
              <StateMark tone={row.tone} spin={row.tone === "accent"} />
              <span
                className={"chat__state" + (row.tone === "warn" ? " chat__preview-strong" : "")}
              >
                {row.state}
              </span>
              {row.item.outline !== "" && row.state !== "" ? (
                <span className="chat__preview-text"> · {preview}</span>
              ) : null}
              {/* DEF-280: абсолютного дубля времени в мета-строке больше нет — он ложился 1×1 боксом
                  поверх ряда и в узком списке давал ложное «наложение» на состояние/бейдж. Видимое
                  время стоит справа (`chat__time`), полная дата — его `title` (читается и с экрана,
                  и читалкой); превью остаётся однострочным с ellipsis (названное поведение). */}
            </span>
          </span>
          <span className="dp-row-side chat__side">
            {time !== "" ? (
              <span className="chat__time" title={formatTime(row.item.updatedAt, lang)}>
                {time}
              </span>
            ) : null}
            {row.inboxCount !== null ? (
              <>
                <span className="dp-badge badge" aria-hidden="true">
                  {row.inboxCount}
                </span>
                <span className="dp-visually-hidden">{row.inbox}</span>
              </>
            ) : null}
            <IconChevronRight className="dp-row-chevron" />
          </span>
        </a>
      </div>
    </li>
  );
}

/** Что открыла нижняя шторка: действия пространства или его переименование. */
type SheetTarget = { id: string; title: string; from: HTMLElement | null } | null;

function sessionsCountLabel(count: number, lang: string, t: T): string {
  if (lang === "ru") {
    const tail = count % 100;
    const last = count % 10;
    const word =
      last === 1 && tail !== 11
        ? "сессия"
        : last >= 2 && last <= 4 && (tail < 12 || tail > 14)
          ? "сессии"
          : "сессий";
    return `${count} ${word}`;
  }
  return t("PhoneWebListCountFormat", count);
}

// ── DEF-272 (A2) + DEF-277 (лимит и авто-очистка) ────────────────────────────────────────
// Числа кэша, лимит и LRU-очистка живут в `model/offlineCache.ts`; здесь — только вид шторки.
type CacheStats = CacheUsage;

/** Мегабайты для шторки: одно число после запятой, разделитель — по языку телефона. */
function cacheMegabytes(bytes: number, lang: Lang): string {
  const megabytes = Math.round((bytes / (1024 * 1024)) * 10) / 10;
  return new Intl.NumberFormat(lang === "zh" ? "zh-CN" : lang, {
    minimumFractionDigits: 1,
    maximumFractionDigits: 1,
  }).format(megabytes);
}

/** Размер для строк авто-очистки: ≥1 ГБ — в гигабайтах, иначе мегабайты (A2: «0,9 ГБ из 1 ГБ»). */
function cacheSizeWords(bytes: number, t: T, lang: Lang): string {
  const gigabytes = bytes / (1024 * 1024 * 1024);
  if (gigabytes >= 1) {
    const text = new Intl.NumberFormat(lang === "zh" ? "zh-CN" : lang, {
      minimumFractionDigits: 1,
      maximumFractionDigits: 1,
    }).format(gigabytes);
    return t("PhoneWebCacheLimitGb", text);
  }
  return t("PhoneWebCacheSizeMb", cacheMegabytes(bytes, lang));
}

/** Подпись сегмента лимита: 512 МБ / 1 ГБ / 2 ГБ — как в A2. */
function limitLabel(bytes: number, t: T): string {
  return bytes >= 1024 * 1024 * 1024
    ? t("PhoneWebCacheLimitGb", String(bytes / (1024 * 1024 * 1024)))
    : t("PhoneWebCacheLimitMb", String(bytes / (1024 * 1024)));
}

/** «О приложении»: версия/сборка — из `data-boot` (#root), адрес — текущий origin панели. */
function panelInfo(): { version: string; build: string; address: string } {
  let version = "";
  let build = "";
  try {
    const raw = document.getElementById("root")?.dataset["boot"];
    const value = raw ? (JSON.parse(raw) as Record<string, unknown>) : {};
    if (typeof value["version"] === "string") version = value["version"];
    if (typeof value["build"] === "string") build = value["build"];
  } catch {
    // Нет/битый boot — поля покажут «—», шторка не падает.
  }
  return { version, build, address: window.location.host };
}

/** Состояния очистки кэша — ровно те, что в макете A2. */
type CacheOutcome =
  | { kind: "idle" }
  | { kind: "busy" }
  | { kind: "cleared"; sessions: number; messages: number; size: string }
  | { kind: "empty" }
  | { kind: "failed" };

/**
 * DEF-327: после архивации строка исчезает. Куда вернуть фокус — на СЛЕДУЮЩУЮ строку списка
 * (или предыдущую, если архивирована последняя), иначе на заголовок (`null`). Зовётся ДО того,
 * как строка снята локально: после снятия её уже не найти.
 */
function nextFocusAfterArchive(sessionId: string): string | null {
  const links = [...document.querySelectorAll<HTMLElement>(".dp-row.chat[data-session]")];
  const index = links.findIndex((link) => link.dataset["session"] === sessionId);
  if (index < 0) return null;
  const next = links[index + 1] ?? links[index - 1] ?? null;
  return next === null ? null : (next.dataset["session"] ?? null);
}
export function ListScreen({ t, lang, onOpen, onNew, focusSessionId, question }: ListScreenProps) {
  const visible = useVisible();
  const online = useConnectionStatus() === "ONLINE";
  const sessions = useSessions(visible);
  const pending = question.pending;
  const questionSessionId = pending !== null && pending.sessionId !== "" ? pending.sessionId : null;
  // Blank-сессии телефон не показывает, как DSH (D1 §6, 11.11.2026); вопрос — не пустота:
  // строка с висящим вопросом остаётся. Числа ниже считаются по ВИДИМЫМ строкам, а не по total.
  /** ВОЛНА 8 (6.1): строки, ушедшие в архив на этом экране. Снимаются локально СРАЗУ (жест/меню),
   *  дверь подтверждает; отказ возвращает строку и говорит причину. Сервер отдаёт уже отфильтрованный
   *  список (знание архива сбрасывается дверью), так что refresh лишь закрепляет. */
  const [archivedIds, setArchivedIds] = useState<Set<string>>(new Set());
  /** Какая строка открыла кнопку «Архив» — только одна (утверждённый макет). */
  const [openRowId, setOpenRowId] = useState<string | null>(null);
  /** Тост списка: один видимый — undo с «Вернуть» (5 с) или ошибка двери. */
  const [toast, setToast] = useState<
    { kind: "undo"; sessionId: string } | { kind: "error"; message: string } | null
  >(null);
  const toastTimer = useRef<number | null>(null);
  /** DEF-326: «в очереди» — то, что тоже снимает «Очистить кэш» (счётчик в карточке, ×3 языка). */
  const [queuedCount, setQueuedCount] = useState(0);
  /** DEF-328: сессии, чей архив ещё в полёте — «Вернуть» для них погашено (429 в полёте не шлём). */
  const [archiving, setArchiving] = useState<Set<string>>(new Set());
  const archivingRef = useRef(new Set<string>());
  /** Меню строки (долгое нажатие/клавиша/правая кнопка) — у места строки, без скрима. */
  const [rowMenu, setRowMenu] = useState<(RowMenuTarget & { left: number; top: number }) | null>(
    null,
  );
  const menuRef = useRef<HTMLDivElement | null>(null);
  const menuReturn = useRef<HTMLElement | null>(null);
  /** PTR (волна 8, 6.2): тянем список у верхней кромки; нативный PTR погашен contain (DEF-285). */
  const pageRef = useRef<HTMLElement | null>(null);
  const [pull, setPull] = useState(0);
  const [pullRefreshing, setPullRefreshing] = useState(false);
  const pullNow = useRef(0);
  const pullTouch = useRef<{ x: number; y: number; pulling: boolean } | null>(null);

  const goneFromList =
    sessions.list === null
      ? 0
      : sessions.list.items.filter((item) => archivedIds.has(item.sessionId)).length;
  const shownItems =
    sessions.list === null
      ? []
      : sessions.list.items.filter((item) => !archivedIds.has(item.sessionId));
  const shownList =
    sessions.list === null
      ? null
      : {
          ...sessions.list,
          items: shownItems,
          total: Math.max(sessions.list.total - goneFromList, shownItems.length),
        };
  const rows =
    shownList === null
      ? []
      : visibleItems(shownList.items, questionSessionId).map((item) =>
          toRow(item, t, questionSessionId, online),
        );
  const counts = shownList === null ? null : visibleCounts(shownList, questionSessionId);
  const groups = shownList === null ? [] : groupRows(shownList, rows);
  /** Свёрнутые группы: ключ пространства (`""` — «Без группы»). Живёт до ухода с экрана. */
  const [collapsed, setCollapsed] = useState<Set<string>>(new Set());
  /** Имена, принятые дверью: показываем сразу, не дожидаясь перечитывания списка (кэш 30 с). */
  const [renamed, setRenamed] = useState<Record<string, string>>({});
  const [menu, setMenu] = useState<SheetTarget>(null);
  const initialSheet = new URLSearchParams(window.location.search).get("sheet");
  /** Куда вернуть фокус после закрытия шторки (DEF-301): меню и настройки открывает «Приложение». */
  const menuFrom = useRef<HTMLButtonElement | null>(null);
  const settingsFrom = useRef<HTMLElement | null>(null);
  const [globalMenu, setGlobalMenu] = useState(initialSheet === "menu");
  const [settingsOpen, setSettingsOpen] = useState(
    initialSheet === "settings" ||
      new URLSearchParams(window.location.search).get("settings") === "1",
  );
  // DEF-272 (A2): состояние очистки кэша и его числа; «о приложении» живёт в этой же шторке
  // (отдельного листа больше нет — дублей в меню быть не должно).
  const [cacheOutcome, setCacheOutcome] = useState<CacheOutcome>({ kind: "idle" });
  const [cacheStats, setCacheStats] = useState<CacheStats>({ sessions: 0, messages: 0, bytes: 0 });
  // DEF-277: действующий лимит (512МБ/1ГБ/2ГБ), отказ сохранения и одноразовое уведомление
  // авто-очистки «Кэш приведён к лимиту» с числами.
  const [cacheLimit, setCacheLimit] = useState<number>(() => readCacheLimit());
  const [limitRefusal, setLimitRefusal] = useState(false);
  const [autoNotice, setAutoNotice] = useState<PruneResult | null>(null);
  const [themeChoice, setThemeChoice] = useState<string>(() => {
    try {
      return window.localStorage.getItem("dsh.phone.theme") ?? "system";
    } catch {
      return "system";
    }
  });

  const chooseTheme = (value: "system" | Theme) => {
    // Волна 7 (трек C): смена темы — кроссфейд 200 мс (View Transition; reduce — сразу).
    soften(() => {
      setThemeChoice(value);
      try {
        window.localStorage.setItem("dsh.phone.theme", value);
      } catch {
        // без localStorage тема всё равно применяется до перезагрузки
      }
      applyTheme(value === "system" ? undefined : value);
    });
  };

  // Открыли настройки — пересчитали числа кэша, взяли лимит и одноразовое уведомление авто-очистки.
  useEffect(() => {
    if (!settingsOpen) return;
    setCacheStats(cacheUsage());
    setCacheOutcome({ kind: "idle" });
    setCacheLimit(readCacheLimit());
    setAutoNotice(takePruneNotice());
    setLimitRefusal(false);
    setQueuedCount(getOfflineQueueSnapshot().length);
  }, [settingsOpen]);

  /**
   * Очистка кэша с ОБЯЗАТЕЛЬНОЙ обратной связью (A2): идёт → очищен числом → пусто → отказ
   * причиной. Числа берём ДО очистки — это и есть ответ «что именно удалено».
   */
  const clearCache = async () => {
    const before = cacheUsage();
    // «Пусто» — по числам КАРТОЧКИ (сессии/сообщения), как в макете A2: список в кэше есть всегда,
    // но если сессий и сообщений ноль — очищать нечего, и числа это же и говорят.
    // DEF-313: локальная офлайн-очередь — ТОЖЕ то, что снимает эта кнопка, даже когда кэш пуст:
    // иначе «Кэш пуст — очищать нечего» оставляло бы неотправленные задачи на телефоне.
    const queued = getOfflineQueueSnapshot().length;
    if (before.sessions === 0 && before.messages === 0 && queued === 0) {
      setCacheStats(before);
      setQueuedCount(queued);
      setCacheOutcome({ kind: "empty" });
      return;
    }
    setCacheOutcome({ kind: "busy" });
    try {
      if ("caches" in window) {
        const keys = await caches.keys();
        await Promise.all(keys.map((key) => caches.delete(key)));
      }
      clearOfflineCache();
      setCacheStats(cacheUsage());
      setQueuedCount(getOfflineQueueSnapshot().length);
      setCacheOutcome({
        kind: "cleared",
        sessions: before.sessions,
        messages: before.messages,
        size: cacheMegabytes(before.bytes, lang),
      });
    } catch {
      setCacheOutcome({ kind: "failed" });
    }
  };

  /** Лимит: сохранили — сразу привели кэш к нему (LRU) и показали исход числом; отказ — словами. */
  const chooseLimit = (value: number): void => {
    if (!writeCacheLimit(value)) {
      setLimitRefusal(true);
      return;
    }
    setLimitRefusal(false);
    setCacheLimit(value);
    const pruned = pruneByLimit();
    if (pruned !== null) {
      setAutoNotice(pruned);
      setCacheStats(cacheUsage());
    }
  };

  /** Открыть меню строки у её места: над строкой, а у верхней кромки — под ней (флип). */
  const openRowMenu = (target: RowMenuTarget) => {
    const rect = target.anchor.getBoundingClientRect();
    const width = Math.min(280, Math.max(208, window.innerWidth - 32));
    const left = Math.max(8, Math.min(rect.left, window.innerWidth - width - 8));
    const below = rect.top < 64;
    menuReturn.current = target.anchor;
    setRowMenu({
      ...target,
      left,
      // Зазор 8 px — как в макете (`bottom: calc(100% + 8px)`): высота меню 54 px, поэтому −62.
      // С −60 зазор был 6 px (t13: rowmenu dark 3.8% >3%); «под строкой» — те же 8 px.
      top: below ? rect.bottom + 8 : rect.top - 62,
    });
  };

  /** Итог тоста: ошибка живёт 6 с, undo — 5 с (M3 snackbar: один видимый). */
  const showToast = (next: typeof toast, ms: number) => {
    if (toastTimer.current !== null) window.clearTimeout(toastTimer.current);
    setToast(next);
    toastTimer.current = window.setTimeout(() => setToast(null), ms);
  };

  /** Убрать строку в архив — сразу локально, дверь подтверждает; отказ возвращает строку. */
  const archiveNow = (sessionId: string) => {
    // Вибро 10 мс — ровно в причинный момент (архив уже решён), как в утверждённом макете.
    if (typeof navigator.vibrate === "function") navigator.vibrate(10);
    // DEF-327: куда вернуть фокус, когда строка исчезнет (следующая/предыдущая/заголовок).
    const focusTarget = nextFocusAfterArchive(sessionId);
    // DEF-328: «Вернуть» погашено, пока дверь архива не ответила (иначе 429 в полёте).
    archivingRef.current.add(sessionId);
    setArchiving(new Set(archivingRef.current));
    setOpenRowId(null);
    setRowMenu(null);
    setArchivedIds((was) => {
      const next = new Set(was);
      next.add(sessionId);
      return next;
    });
    // DEF-327: строка уходит оптимистично — фокус на следующую или на заголовок (не в `body`).
    window.requestAnimationFrame(() => {
      const next =
        focusTarget === null
          ? null
          : document.querySelector<HTMLElement>(`.dp-row.chat[data-session="${focusTarget}"]`);
      focusBack(next ?? document.querySelector<HTMLElement>(".dp-head h1"));
    });
    showToast({ kind: "undo", sessionId }, UNDO_MS);
    void sendSessionArchive(sessionId)
      .then(() => {
        sessions.refresh();
      })
      .catch((failure: unknown) => {
        setArchivedIds((was) => {
          const next = new Set(was);
          next.delete(sessionId);
          return next;
        });
        const words = failure instanceof ApiFailure ? failure.message : "";
        showToast(
          {
            kind: "error",
            message:
              words.trim() !== ""
                ? words
                : t("PhoneWebArchiveFailedFormat", t("PhoneTaskReasonNoConnection")),
          },
          ERROR_TOAST_MS,
        );
      })
      .finally(() => {
        archivingRef.current.delete(sessionId);
        setArchiving(new Set(archivingRef.current));
      });
  };

  /** «Вернуть»: строка возвращается на прежнее место; дверь снимает архив. */
  const undoArchive = () => {
    if (toast === null || toast.kind !== "undo") return;
    const sessionId = toast.sessionId;
    // DEF-328: пока дверь архива этой сессии не ответила, «Вернуть» недоступно — и кнопка погашена,
    // и здесь гард: 429 в полёте не шлём, строка не остаётся скрытой из-за порядка catch.
    if (archivingRef.current.has(sessionId)) return;
    if (toastTimer.current !== null) {
      window.clearTimeout(toastTimer.current);
      toastTimer.current = null;
    }
    setToast(null);
    setArchivedIds((was) => {
      const next = new Set(was);
      next.delete(sessionId);
      return next;
    });
    void sendSessionUnarchive(sessionId)
      .then(() => {
        sessions.refresh();
      })
      .catch((failure: unknown) => {
        setArchivedIds((was) => {
          const next = new Set(was);
          next.add(sessionId);
          return next;
        });
        const words = failure instanceof ApiFailure ? failure.message : "";
        showToast(
          {
            kind: "error",
            message:
              words.trim() !== ""
                ? words
                : t("PhoneWebUnarchiveFailedFormat", t("PhoneTaskReasonNoConnection")),
          },
          ERROR_TOAST_MS,
        );
      });
  };

  // Меню строки: фокус — на пункте, Esc закрывает и возвращает фокус строке, клик мимо — закрывает.
  useEffect(() => {
    if (rowMenu === null) return;
    menuRef.current?.querySelector<HTMLButtonElement>(".w8-menu-item")?.focus();
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      event.preventDefault();
      const anchor = menuReturn.current;
      menuReturn.current = null;
      setRowMenu(null);
      focusBack(anchor);
    };
    const onDown = (event: PointerEvent) => {
      const node = event.target;
      if (node instanceof Node && menuRef.current?.contains(node) === true) return;
      const anchor = menuReturn.current;
      menuReturn.current = null;
      setRowMenu(null);
      // DEF-327: клик мимо закрывает меню и возвращает фокус строке, а не в `body`.
      focusBack(anchor);
    };
    document.addEventListener("keydown", onKey);
    document.addEventListener("pointerdown", onDown, true);
    return () => {
      document.removeEventListener("keydown", onKey);
      document.removeEventListener("pointerdown", onDown, true);
    };
  }, [rowMenu]);

  // Таймер тоста снимаем при уходе с экрана, чтобы не будить размонтированный компонент.
  useEffect(
    () => () => {
      if (toastTimer.current !== null) window.clearTimeout(toastTimer.current);
    },
    [],
  );

  // PTR: касание у верхней кромки и потягивание вниз раскрывают индикатор; отпустили за порогом —
  // refresh. touchmove НЕ passive: иначе браузер забирает жест себе. Нативный PTR погашен contain (DEF-285).
  useEffect(() => {
    const node = pageRef.current;
    if (node === null) return;
    const onStart = (event: TouchEvent) => {
      if (event.touches.length !== 1 || window.scrollY > 0 || pullRefreshing) return;
      const touch = event.touches[0];
      if (touch === undefined) return;
      pullTouch.current = { x: touch.clientX, y: touch.clientY, pulling: false };
    };
    const onMove = (event: TouchEvent) => {
      const state = pullTouch.current;
      if (state === null) return;
      if (window.scrollY > 0) {
        pullTouch.current = null;
        pullNow.current = 0;
        setPull(0);
        return;
      }
      const touch = event.touches[0];
      if (touch === undefined) return;
      const dy = touch.clientY - state.y;
      const dx = touch.clientX - state.x;
      if (!state.pulling && (dy <= 0 || Math.abs(dx) > dy)) {
        pullTouch.current = null;
        return;
      }
      if (dy <= 6) return;
      state.pulling = true;
      event.preventDefault();
      const next = Math.min(PULL_MAX, (dy - 6) * 0.5);
      pullNow.current = next;
      setPull(next);
    };
    const onEnd = () => {
      const state = pullTouch.current;
      pullTouch.current = null;
      const reached = state !== null && state.pulling && pullNow.current >= PULL_TRIGGER;
      pullNow.current = 0;
      setPull(0);
      if (!reached) return;
      setPullRefreshing(true);
      sessions.refresh();
    };
    node.addEventListener("touchstart", onStart, { passive: true });
    node.addEventListener("touchmove", onMove, { passive: false });
    node.addEventListener("touchend", onEnd, { passive: true });
    node.addEventListener("touchcancel", onEnd, { passive: true });
    return () => {
      node.removeEventListener("touchstart", onStart);
      node.removeEventListener("touchmove", onMove);
      node.removeEventListener("touchend", onEnd);
      node.removeEventListener("touchcancel", onEnd);
    };
  }, [sessions.refresh, pullRefreshing]);

  // Индикатор PTR гаснет, когда чтение списка закончилось (или его не случилось вне ONLINE).
  useEffect(() => {
    if (!pullRefreshing || sessions.refreshing) return;
    const timer = window.setTimeout(() => setPullRefreshing(false), 350);
    return () => window.clearTimeout(timer);
  }, [pullRefreshing, sessions.refreshing]);
  const [rename, setRename] = useState<SheetTarget>(null);

  const toggle = (key: string) => {
    setCollapsed((was) => {
      const next = new Set(was);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });
  };

  // Колокольчик: счёт 0/1 от слота калитки, название строки — из списка, если оно там есть.
  const bell = {
    count: pending === null ? 0 : 1,
    sessionId: questionSessionId,
    sessionTitle:
      questionSessionId === null
        ? null
        : (sessions.list?.items.find((item) => item.sessionId === questionSessionId)?.title ??
          null),
    questionText: pending === null ? "" : (pending.cards[0]?.question ?? ""),
  };

  /** Вопрос без сессии: вести некуда — панель ведёт к карточке вверху списка (D1 §3.3). */
  const locateCard = () => {
    const card = document.querySelector<HTMLElement>("[data-dp-question]");
    if (card === null) return;
    // Волна 7 (трек C): переход по «колокольчику» — плавно и с подсветкой цели (600 мс).
    flashTarget(card, { scroll: true });
    card
      .querySelector<HTMLElement>(
        "input, textarea, button, a[href], [tabindex]:not([tabindex='-1'])",
      )
      ?.focus();
  };

  // Возврат из сессии: фокус на ту же строку (контракт §3.1); строки больше нет — на заголовок.
  useEffect(() => {
    if (focusSessionId === null) return;
    const target = document.querySelector<HTMLElement>(`[data-session="${focusSessionId}"]`);
    (target ?? document.querySelector<HTMLElement>("h1"))?.focus();
  }, [focusSessionId, rows.length]);

  /** Имя пространства: принятое дверью, иначе — из ответа списка. */
  const titleOf = (group: SessionGroup): string =>
    group.ungrouped ? t("PhoneWebGroupUngrouped") : (renamed[group.key] ?? group.title);

  const renameSpace =
    (target: { id: string; title: string }) =>
    async (title: string): Promise<RenameAnswer> =>
      sendWorkspaceRename(target.id, title);
  // DEF-272: «о приложении» показывает те же версию/сборку, что и data-boot (адрес — текущий).
  const info = panelInfo();

  return (
    <main
      className="dp-page dp-page-chats"
      ref={pageRef}
      inert={menu !== null || rename !== null || globalMenu || settingsOpen}
    >
      <header className="hdr hdr--list dp-head">
        <div className="hdr__title-block dp-head-row">
          <h1 className="hdr__h1" tabIndex={-1}>
            {t("PhoneWebListTitle")}
          </h1>
          <p className="hdr__status dp-meta">
            {[
              counts === null ? null : sessionsCountLabel(counts.count, lang, t),
              groups[0] === undefined ? null : titleOf(groups[0]),
              counts !== null && counts.count > 0 && counts.truncated
                ? t("PhoneWebListShownFormat", counts.count, counts.total)
                : null,
            ]
              .filter((part): part is string => part !== null)
              .join(" · ")}
          </p>
        </div>
        <div className="hdr__actions dp-head-actions">
          <ConnectionBadge t={t} lang={lang} />
          <WaitingBell
            t={t}
            count={bell.count}
            sessionId={bell.sessionId}
            sessionTitle={bell.sessionTitle}
            questionText={bell.questionText}
            onOpenSession={onOpen}
            onLocateCard={locateCard}
          />
          <button
            type="button"
            className="dp-quiet dp-icon-button dp-head-menu"
            ref={menuFrom}
            aria-label={t("PhoneWebMenu")}
            aria-haspopup="dialog"
            aria-expanded={globalMenu}
            onClick={() => setGlobalMenu(true)}
          >
            <Dots />
          </button>
        </div>
      </header>

      {/* Волна 7 (трек C): бейдж копии — свежесть ДАННЫХ (cachedAt); один узел на экран.
          DEF-318: ТОЛЬКО вне ONLINE — online cache-first вход в список иначе мигал бейджем
          на каждом возврате (cachedAt≠null на первом кадре → сетевой ответ → cachedAt=null). */}
      {!online && sessions.cachedAt !== null ? <CopyBadge t={t} at={sessions.cachedAt} /> : null}
      <div className="screen__body dp-chats-body">
        {pull > 0 || pullRefreshing ? (
          <div
            className="dp-ptr"
            data-ptr={pullRefreshing ? "refreshing" : "pulling"}
            style={{ height: pullRefreshing ? 44 : pull }}
          >
            <svg
              className={pullRefreshing ? "dp-ring dp-ring-spin" : "dp-ring"}
              viewBox="0 0 24 24"
              width="18"
              height="18"
              aria-hidden="true"
              focusable="false"
              style={
                pullRefreshing
                  ? undefined
                  : { transform: `rotate(${Math.round((pull / PULL_MAX) * 180)}deg)` }
              }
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
            {pullRefreshing ? (
              <span className="dp-ptr-text" role="status">
                {t("PhoneWebRefreshing")}
              </span>
            ) : null}
          </div>
        ) : null}
        {pending !== null && pending.sessionId === "" ? (
          <QuestionCard
            key={pending.eventId}
            t={t}
            question={pending}
            onSend={question.send}
            onCancel={question.cancel}
            suspend={question.suspend}
          />
        ) : null}

        {sessions.error !== "" || (sessions.list === null && !sessions.loading) ? (
          <div className="dp-error-block" role="alert">
            <p>{joinReason(t("PhoneWebListUnreadable"), sessions.error)}</p>
            <div className="dp-actions">
              <button type="button" className="dp-primary" onClick={sessions.refresh}>
                {t("PhonePageRepeatButton")}
              </button>
            </div>
          </div>
        ) : null}

        {sessions.loading && sessions.list === null ? (
          <ul className="dp-skeleton" aria-hidden="true">
            <li />
            <li />
            <li />
          </ul>
        ) : null}

        {/* Пусто — только когда показывать правда нечего: ни строк, ни заголовков пространств. */}
        {sessions.list !== null && rows.length === 0 && groups.length === 0 ? (
          <div className="dp-empty">
            <h2>{t("PhoneWebListEmptyTitle")}</h2>
            <p>{t("PhoneWebListEmpty")}</p>
          </div>
        ) : null}

        {groups.length > 0
          ? groups.map((group) => {
              const open = !collapsed.has(group.key);
              const title = titleOf(group);
              const listId = `dp-group-${group.key === "" ? "ungrouped" : group.key}`;
              const nameId = `${listId}-name`;
              return (
                <section
                  className="dp-group chat-group"
                  key={group.key === "" ? "ungrouped" : group.key}
                  aria-labelledby={nameId}
                >
                  <div className="dp-group-head group-label">
                    <h2 className="dp-group-title" id={nameId}>
                      <button
                        type="button"
                        className="dp-group-toggle group-label"
                        aria-expanded={open}
                        aria-controls={listId}
                        onClick={() => toggle(group.key)}
                      >
                        <span
                          className={
                            open ? "dp-group-chevron dp-group-chevron-open" : "dp-group-chevron"
                          }
                          aria-hidden="true"
                        >
                          <IconChevronRight />
                        </span>
                        <span className="dp-group-name">{title}</span>
                      </button>
                    </h2>
                  </div>

                  <div
                    className="dp-group-body"
                    id={listId}
                    data-open={open ? "true" : "false"}
                    aria-hidden={!open}
                    inert={!open}
                  >
                    <ul className="dp-list chats dp-group-list">
                      {group.rows.map((row, index) => (
                        <SessionRow
                          key={row.item.sessionId}
                          row={row}
                          lang={lang}
                          onOpen={onOpen}
                          index={index}
                          t={t}
                          open={openRowId === row.item.sessionId}
                          otherOpen={openRowId !== null && openRowId !== row.item.sessionId}
                          onReveal={setOpenRowId}
                          onArchive={archiveNow}
                          onMenu={openRowMenu}
                        />
                      ))}
                    </ul>
                  </div>
                </section>
              );
            })
          : null}

        {/* `grouping:"unread"` — прежний ПЛОСКИЙ список (t3 ADR-3 п. 6). */}
        {groups.length === 0 && rows.length > 0 ? (
          <ul className="dp-list chats">
            {rows.map((row, index) => (
              <SessionRow
                key={row.item.sessionId}
                row={row}
                lang={lang}
                onOpen={onOpen}
                index={index}
                t={t}
                open={openRowId === row.item.sessionId}
                otherOpen={openRowId !== null && openRowId !== row.item.sessionId}
                onReveal={setOpenRowId}
                onArchive={archiveNow}
                onMenu={openRowMenu}
              />
            ))}
          </ul>
        ) : null}

        <button type="button" className="new-chat" onClick={onNew}>
          <IconPlus />
          {t("PhoneWebTaskNew")}
        </button>
        <p className="note dp-list-note">{t("PhoneWebListNoteFormat", bell.count)}</p>
      </div>

      {globalMenu ? (
        <Sheet titleId="dp-menu-title" onClose={() => setGlobalMenu(false)} from={menuFrom.current}>
          <h2 className="dp-sheet-title dp-menu-title" id="dp-menu-title">
            {t("PhoneWebMenu")}
          </h2>
          <ul className="dp-pick-list">
            {/* DEF-287: в standalone (WebAPK) и после принятой установки строка установки СКРЫТА —
                предлагать установку уже установленному приложению нечестно. «Настройки» ниже
                остаются всегда. */}
            {installRowVisible() ? (
              <li>
                <button
                  type="button"
                  className="dp-pick-row"
                  onClick={() => {
                    setGlobalMenu(false);
                    window.dispatchEvent(new Event("dsh-install"));
                  }}
                >
                  <span className="dp-pick-name">{t("PhoneWebInstallApp")}</span>
                  <span className="dp-pick-hint" aria-hidden="true">
                    {t(installHintKey())}
                  </span>
                </button>
              </li>
            ) : null}
            <li>
              <button
                type="button"
                className="dp-pick-row"
                onClick={() => {
                  setGlobalMenu(false);
                  settingsFrom.current = menuFrom.current;
                  setSettingsOpen(true);
                }}
              >
                <span className="dp-pick-name">{t("PhoneWebSettings")}</span>
                <span className="dp-pick-hint" aria-hidden="true">
                  {t("PhoneWebMenuHintSettings")}
                </span>
              </button>
            </li>
          </ul>
        </Sheet>
      ) : null}

      {settingsOpen ? (
        <Sheet
          titleId="dp-settings-title"
          onClose={() => setSettingsOpen(false)}
          from={settingsFrom.current}
        >
          <h2 className="dp-sheet-title" id="dp-settings-title">
            {t("PhoneWebSettings")}
          </h2>
          <div className="dp-settings-body">
            <p className="dp-settings-label">{t("PhoneWebTheme")}</p>
            <div className="dp-seg" role="group" aria-label={t("PhoneWebTheme")}>
              {(["system", "light", "dark"] as const).map((value) => (
                <button
                  key={value}
                  type="button"
                  className={"dp-seg-btn" + (themeChoice === value ? " dp-seg-btn--on" : "")}
                  onClick={() => chooseTheme(value)}
                >
                  {t(
                    value === "system"
                      ? "PhoneWebThemeSystem"
                      : value === "light"
                        ? "PhoneWebThemeLight"
                        : "PhoneWebThemeDark",
                  )}
                </button>
              ))}
            </div>

            <p className="dp-settings-label">{t("PhoneWebLanguage")}</p>
            <div className="dp-seg" role="group" aria-label={t("PhoneWebLanguage")}>
              {(["ru", "en", "zh"] as const).map((value) => (
                <button
                  key={value}
                  type="button"
                  className={"dp-seg-btn" + (lang === value ? " dp-seg-btn--on" : "")}
                  // Волна 7 (трек C): смена языка — тот же кроссфейд 200 мс.
                  onClick={() => soften(() => setInterfaceLang(value))}
                  aria-pressed={lang === value}
                >
                  {t(
                    value === "ru"
                      ? "PhoneWebLangRu"
                      : value === "en"
                        ? "PhoneWebLangEnglish"
                        : "PhoneWebLangChinese",
                  )}
                </button>
              ))}
            </div>
            <p className="dp-settings-hint">{t("PhoneWebLangHint")}</p>

            <p className="dp-settings-label">{t("PhoneWebOfflineCache")}</p>
            <section className="dp-card">
              <div className="dp-kv">
                <span>{t("PhoneWebCacheSessions")}</span>
                <span className="dp-kv__v">{cacheStats.sessions}</span>
              </div>
              <div className="dp-kv">
                <span>{t("PhoneWebCacheMessages")}</span>
                <span className="dp-kv__v">{cacheStats.messages}</span>
              </div>
              <div className="dp-kv">
                <span>{t("PhoneWebCacheSize")}</span>
                <span className="dp-kv__v">
                  {t("PhoneWebCacheSizeMb", cacheMegabytes(cacheStats.bytes, lang))}
                </span>
              </div>
              {/* DEF-326: счётчик очереди — «Очистить кэш» снимает и неотправленные задачи; слово
                  одно на три языка (`PhoneWebQueueChip`), число — как у сессий/сообщений. */}
              <div className="dp-kv">
                <span>{t("PhoneWebQueueChip")}</span>
                <span className="dp-kv__v">{queuedCount}</span>
              </div>
              <div className="dp-cache-actions">
                <button
                  type="button"
                  className="dp-primary dp-cache-clear"
                  disabled={cacheOutcome.kind === "busy"}
                  onClick={() => void clearCache()}
                >
                  {cacheOutcome.kind === "busy"
                    ? t("PhoneWebCacheClearing")
                    : t("PhoneWebClearCache")}
                </button>
              </div>
              {cacheOutcome.kind === "cleared" ? (
                <p className="dp-cache-note" role="status">
                  {t(
                    "PhoneWebCacheClearedFormat",
                    cacheOutcome.sessions,
                    cacheOutcome.messages,
                    t("PhoneWebCacheSizeMb", cacheOutcome.size),
                  )}
                </p>
              ) : null}
              {cacheOutcome.kind === "empty" ? (
                <p className="dp-cache-note" role="status">
                  {t("PhoneWebCacheEmpty")}
                </p>
              ) : null}
              {cacheOutcome.kind === "failed" ? (
                <div className="dp-cache-fail" role="alert">
                  <b>{t("PhoneWebCacheFailedTitle")}</b>
                  <span>{t("PhoneWebCacheFailedBody")}</span>
                </div>
              ) : null}
            </section>

            <p className="dp-settings-label">{t("PhoneWebCacheLimit")}</p>
            <div className="dp-seg" role="group" aria-label={t("PhoneWebCacheLimit")}>
              {CACHE_LIMIT_CHOICES.map((value) => (
                <button
                  key={value}
                  type="button"
                  className={"dp-seg-btn" + (cacheLimit === value ? " dp-seg-btn--on" : "")}
                  onClick={() => chooseLimit(value)}
                >
                  {limitLabel(value, t)}
                </button>
              ))}
            </div>
            <p className="dp-settings-hint">{t("PhoneWebCacheLimitNote")}</p>
            {limitRefusal ? (
              <p className="dp-cache-fail" role="alert">
                {t("PhoneWebCacheLimitFailed")}
              </p>
            ) : null}
            {autoNotice !== null ? (
              <div className="dp-cache-auto" role="status">
                <b>{t("PhoneWebCacheAutoTitle")}</b>
                <span>
                  {t(
                    "PhoneWebCacheAutoFormat",
                    autoNotice.sessions,
                    autoNotice.messages,
                    cacheSizeWords(autoNotice.beforeBytes - autoNotice.afterBytes, t, lang),
                    cacheSizeWords(autoNotice.afterBytes, t, lang),
                    limitLabel(autoNotice.limit, t),
                  )}
                </span>
              </div>
            ) : null}

            <p className="dp-settings-label">{t("PhoneWebAbout")}</p>
            <section className="dp-card">
              <div className="dp-kv">
                <span>{t("PhoneWebAboutApp")}</span>
                <span className="dp-kv__v">{t("PhoneWebAppName")}</span>
              </div>
              <div className="dp-kv">
                <span>{t("PhoneWebAboutVersion")}</span>
                <span className="dp-kv__v">{info.version === "" ? "—" : info.version}</span>
              </div>
              <div className="dp-kv">
                <span>{t("PhoneWebAboutBuild")}</span>
                <span className="dp-kv__v">{info.build === "" ? "—" : info.build}</span>
              </div>
              <div className="dp-kv">
                <span>{t("PhoneWebAboutAddress")}</span>
                <span className="dp-kv__v">{info.address}</span>
              </div>
            </section>
          </div>
        </Sheet>
      ) : null}

      {menu !== null ? (
        <Sheet
          titleId="dp-space-actions-title"
          onClose={() => setMenu(null)}
          from={menu.from}
          className="dp-actions-sheet"
        >
          <h2 className="dp-sheet-title" id="dp-space-actions-title">
            {menu.title}
          </h2>
          <ul className="dp-pick-list">
            <li>
              <button
                type="button"
                className="dp-pick-row"
                onClick={() => {
                  setRename(menu);
                  setMenu(null);
                }}
              >
                <span className="dp-pick-name">{t("PhoneWebRename")}</span>
                <IconEdit />
              </button>
            </li>
          </ul>

          <div className="dp-actions dp-composer-actions">
            <button type="button" className="dp-quiet" onClick={() => setMenu(null)}>
              {t("PhoneWebRenameCancel")}
            </button>
          </div>
        </Sheet>
      ) : null}

      {rename !== null ? (
        <RenameSheet
          t={t}
          kind="workspace"
          initial={rename.title}
          from={rename.from}
          onClose={() => setRename(null)}
          onSaved={(answer) => {
            setRenamed((was) => ({ ...was, [rename.id]: answer.title }));
            sessions.refresh();
          }}
          save={renameSpace(rename)}
        />
      ) : null}
      {rowMenu !== null ? (
        <div
          className="w8-menu w8-menu--fixed"
          role="menu"
          aria-label={t("PhoneWebSessionActions")}
          ref={menuRef}
          style={{ left: rowMenu.left, top: rowMenu.top }}
        >
          <button
            type="button"
            role="menuitem"
            className="w8-menu-item"
            onClick={() => {
              const sessionId = rowMenu.sessionId;
              menuReturn.current = null;
              setRowMenu(null);
              archiveNow(sessionId);
            }}
          >
            <IconArchive />
            {t("PhoneWebArchive")}
          </button>
        </div>
      ) : null}

      {toast !== null ? (
        <ToastStack>
          {toast.kind === "undo" ? (
            <Toast className="dp-toast-undo">
              <span className="dp-toast-text">{t("PhoneWebArchived")}</span>
              <button
                type="button"
                className="dp-toast-action"
                // DEF-328: пока архив в полёте, «Вернуть» погашено (aria-disabled, не disabled:
                // орган остаётся на месте и включается сразу по ответу двери).
                aria-disabled={archiving.has(toast.sessionId)}
                onClick={archiving.has(toast.sessionId) ? undefined : undoArchive}
              >
                {t("PhoneWebArchiveUndo")}
              </button>
            </Toast>
          ) : (
            <Toast className="dp-toast-undo">
              <span className="dp-toast-text">{toast.message}</span>
            </Toast>
          )}
        </ToastStack>
      ) : null}
    </main>
  );
}
