// ФОТО В ЧАТЕ и ПРОСМОТР СЕРИИ (S3b-UI): вид заморожен (R3 `B-group`/`B-series`, R4 `D2r-view-nohint`),
// а ЖЕСТЫ — по норме t1 `_design-library\33-gestures-photo.md` (правила Ж-1…Ж-25, числа §3),
// принятой владельцем 15.11.2026 (опрос r1: предел 3×, двойной тап 1×↔3×, кнопок «+/−» нет).
//
// ЧТО ЗДЕСЬ ЖИВЁТ — и почему именно так:
//   * 1× (Ж-2): кадр ВПИСАН ЦЕЛИКОМ (contain) и длинное фото тоже. Лечение находки 6: сцена
//     ФИКСИРОВАННОЙ высоты + `min-height: 0` + `object-fit: contain` — иначе флекс-контейнер растёт
//     по картинке, и «contain» врёт (см. `app.css`, `.dp-photo-viewer-frame`);
//   * щипок (Ж-4): зум ДО 3× вокруг точки касания; два пальца не «таскают» кадр (Ж-5);
//   * двойной тап (Ж-3): 1× ↔ 3× вокруг точки тапа; кнопок «+ / −» НЕТ (Ж-18, §5.1);
//   * зум (Ж-17): панорама — РОДНАЯ прокрутка контейнера (`touch-action: pan-x pan-y`), а не
//     «хватание» кадра; границы кадра и «резинку» на краях держит браузер (Ж-6);
//   * 1× ось жеста (Ж-25, лечение находки 4): вбок — листание серии с анимацией и снапом (Ж-7,
//     250 мс по токенам M3), вниз — закрытие (кадр идёт за пальцем ТОЛЬКО вниз; порог высота/6,
//     Ж-8), диагональ и вверх — кадр НЕ таскается вовсе;
//   * в зуме листание и закрытие НЕ срабатывают (Ж-10); выход — двойной тап, ✕, `Esc`;
//   * вниз НИЧЕГО не удаляет (Ж-9, находка 5 владельца): удаление — только ✕ на плитке и корзина;
//   * органы шапки (Ж-13/Ж-14): ✕ 44, стрелки ←/→ 44 (в зуме ПОГАШЕНЫ, не исчезают), счётчик,
//     корзина; подсказок жестов нет (Ж-15).
//
// ОДНА реализация просмотра на все поверхности: чат (`PhotoGroup`), композер, пункт очереди, лист
// правки. Поверхность задаёт доводы: `onRemove` (есть корзина), `arrows` (стрелки в шапке), `from`
// (куда вернуть фокус) и `sessionId` (откуда взять ПОЛНЫЙ кадр). При `reduce` кадр за пальцем не
// следует, но действия работают (Ж-23).
//
// ВТОРАЯ часть файла — ГРУППА 64 в ленте: одно фото — миниатюра 64; серия — до ТРЁХ миниатюр 64 и
// плитка «+N» на скрытые (кадр `B-group`: 5 фото = 3 миниатюры + «+2»). Байты приходят дверью
// калитки `GET /api/phone/attachment` (t5): превью ≤ 30 КиБ, полный кадр — в просмотре (и — в
// двери B: по ним калитка пересоздаёт фото-пункт). Пока байтов нет — МЕСТО (скелет 64,
// `aria-busy`); если дверь отказала — МЕСТО и СЛОВО (`PhoneTaskAttachmentGone` — окончательно,
// `PhoneTaskAttachmentUnreadable` — временно), битой картинки не бывает. Подсказок жестов нет нигде.

import {
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  type PointerEvent as ReactPointerEvent,
} from "react";
import { createPortal } from "react-dom";
import { IconChevronLeft, IconChevronRight, IconClose, IconTrash } from "./icons";
import { attachmentUrl } from "../api";
import { PHOTO_GROUP_VISIBLE } from "../model/records";
import type { T } from "../words";

/** Предел зума — решение владельца 15.11.2026 (t1 §3, §7 п. 1). */
export const VIEWER_MAX_SCALE = 3;
/** Двойной тап ведёт СРАЗУ в предел — решение владельца (t1 §3, §7 п. 2). */
export const VIEWER_DOUBLE_TAP_SCALE = 3;
/** Платформенный slop начала жеста — 8 dp (AOSP `TOUCH_SLOP`, t1 §3). */
const VIEWER_SLOP_PX = 8;
/** Вниз начинает «закрытие» только с 30 dp и при `dy > 2·dx` (Telegram, t1 §3). */
const VIEWER_DOWN_START_PX = 30;
/** Анимация зума/снапа — 250 мс (M3 `DurationMedium1`, t1 §3). */
const VIEWER_ANIM_MS = 250;
/** Порог «флика» листания — 650 dp/s (Telegram, t1 §3). */
const VIEWER_FLICK_PX_PER_S = 650;
/** «Резинка» на краях серии: смещение за границу делится на 3 (t1 §3). */
const VIEWER_RUBBER = 3;
/** Шаг листания по расстоянию — ширина/3 (Telegram, t1 §3). */
const VIEWER_SIDE_NOTCH = 3;
/** Тап — это сдвиг меньше slop; окно второго касания 300 мс, допуск 100 dp (t1 §3). */
const VIEWER_TAP_SLOP_PX = 8;
const VIEWER_DOUBLE_TAP_MS = 300;
/**
 * Потолок «длины касания» при сверке двух тапов (t15). Окно нормы 300 мс — это расстояние между
 * ПЕРВЫМ ОТПУСКАНИЕМ и ВТОРЫМ КАСАНИЕМ (как `getDoubleTapTimeout()` в Android). Браузер на телефоне
 * задерживает `pointerup` тапа (замер: касание 45 мс → отпускание 137–659 мс), поэтому вместо
 * отпускания берём КАСАНИЕ, а длину первого касания вычитаем — но не больше этого потолка: иначе
 * задержанное отпускание «съело» бы окно целиком.
 */
const VIEWER_TAP_HOLD_CAP = 150;
const VIEWER_DOUBLE_TAP_SLOP_PX = 100;
/** Два чтения вложения разом — ровно столько держит калитка (t5: третье → 429). */
const ATTACHMENT_READS = 2;

/** Состояние одного вложения в ленте: место (loading), байты (ready) или слово (gone/unreadable). */
export type AttachmentState = {
  status: "loading" | "ready" | "gone" | "unreadable";
  /** Готовый адрес картинки (`blob:`) — только при `status: "ready"`. */
  src: string;
};

/** Фото в просмотре: тот же id и тот же адрес, что в ленте (у композера — уже готовый `data:`). */
export type ViewerPhoto = { id: string; src: string; status: AttachmentState["status"] };

/** Ось жеста в 1× (Ж-25): ещё не решили, вбок (листание) или вниз (закрытие). */
export type ViewerAxis = "pending" | "x" | "y";

/** Зум в предел нормы: 1…3, без NaN (t1 §3). */
export function clampZoom(scale: number): number {
  if (!Number.isFinite(scale)) return 1;
  return Math.min(VIEWER_MAX_SCALE, Math.max(1, scale));
}

/**
 * Ось жеста по первому движению (Ж-25). Возвращает `pending`, пока движение не решило ось:
 * вниз при `dy ≥ 30` и `dy > 2·dx`; вбок при `|dx| ≥ 8` и `|dx| > |dy|`. Вверх и диагональ,
 * не прошедшие эти условия, осью НЕ становятся — кадр не таскается вовсе.
 */
export function gestureAxis(dx: number, dy: number): ViewerAxis {
  if (dy >= VIEWER_DOWN_START_PX && dy > 2 * Math.abs(dx)) return "y";
  if (Math.abs(dx) >= VIEWER_SLOP_PX && Math.abs(dx) > Math.abs(dy)) return "x";
  return "pending";
}

/** «Резинка» на краях серии: за границей смещение делится на 3 (t1 §3). */
export function rubberShift(dx: number, atEdge: boolean): number {
  return atEdge ? dx / VIEWER_RUBBER : dx;
}

/** Шаг листания на отпускании: уход за ширину/3 ИЛИ флик ≥ 650 dp/s (t1 §3). */
export function pageStep(dx: number, velocity: number, width: number): -1 | 0 | 1 {
  if (Math.abs(dx) < VIEWER_SLOP_PX || width <= 0) return 0;
  const far = Math.abs(dx) >= width / VIEWER_SIDE_NOTCH;
  const fast = Math.abs(velocity) >= VIEWER_FLICK_PX_PER_S && velocity * dx > 0;
  if (!far && !fast) return 0;
  return dx < 0 ? 1 : -1;
}

/** Вниз закрывает только по порогу height/6 (t1 §3; было 64 px — наше число, к высоте не привязано). */
export function closesAt(dy: number, height: number): boolean {
  return height > 0 && dy >= height / 6;
}

/** Смещение центрирования содержимого в окне просмотра (меньше окна — центрируем). */
export function panOffset(content: number, frame: number): number {
  return content < frame ? (frame - content) / 2 : 0;
}

/** Прокрутка зума так, чтобы точка кадра (доля `frac`) осталась под пальцем (Ж-4). */
export function panScroll(frac: number, content: number, frame: number, point: number): number {
  const value = panOffset(content, frame) + frac * content - point;
  return Math.min(Math.max(0, value), Math.max(0, content - frame));
}

/** Вписанный (contain) размер кадра в окно — то, что видно в 1× (Ж-2). */
export function fitSize(
  natural: { w: number; h: number },
  frame: { w: number; h: number },
): { w: number; h: number } {
  if (natural.w <= 0 || natural.h <= 0 || frame.w <= 0 || frame.h <= 0) return { w: 0, h: 0 };
  const scale = Math.min(frame.w / natural.w, frame.h / natural.h);
  return { w: natural.w * scale, h: natural.h * scale };
}

/** Кривая нормы `cubic-bezier(.2, 0, 0, 1)` (M3 `EasingStandardCubicBezier`, t1 §3). */
export function easeStandard(t: number): number {
  const x = Math.min(1, Math.max(0, t));
  let low = 0;
  let high = 1;
  let s = x;
  for (let i = 0; i < 24; i += 1) {
    s = (low + high) / 2;
    const cx = 3 * (1 - s) * (1 - s) * s * 0.2 + 3 * (1 - s) * s * s + s * s * s;
    if (cx < x) low = s;
    else high = s;
  }
  return 3 * (1 - s) * s * s + s * s * s;
}

/** `prefers-reduced-motion: reduce` — кадр не следует за пальцем (80 Ш-40, Ж-23). */
function reducedMotion(): boolean {
  return (
    typeof window.matchMedia === "function" &&
    window.matchMedia("(prefers-reduced-motion: reduce)").matches
  );
}

/**
 * Байты вложений ленты: дверь калитки, ПО ДВА чтения разом, без повторов и без повтора после отказа.
 *
 * `sessionId` — сессия ленты; `ids` — id из записи (форма проверена моделью). Ответ 404 — «больше не
 * хранится» (в т. ч. чужой id: калитка отвечает тем же словом нарочно), ошибка/обрыв — «не
 * открылось». Своих адресов наружу нет: только `/api/phone/attachment` своего origin.
 */
export function usePhotoAttachments(
  sessionId: string,
  ids: readonly string[],
): Record<string, AttachmentState> {
  const [states, setStates] = useState<Record<string, AttachmentState>>({});
  // Массив id приходит новым объектом каждый рендер: работаем по СТРОКЕ, иначе эффект перезапускался бы.
  const key = ids.join("\n");

  useEffect(() => {
    if (sessionId === "" || key === "") return;
    let cancelled = false;
    const urls: string[] = [];
    const queue = key.split("\n");
    const seen = new Set<string>();

    const readOne = async (id: string) => {
      try {
        const response = await fetch(attachmentUrl(sessionId, id), {
          method: "GET",
          credentials: "same-origin",
          cache: "no-store",
        });
        if (cancelled) return;
        if (!response.ok) {
          // 404 — окончательно (нет вложения / чужой id / срок хранения); прочее — «не открылось».
          const status: AttachmentState["status"] = response.status === 404 ? "gone" : "unreadable";
          setStates((prev) => ({ ...prev, [id]: { status, src: "" } }));
          return;
        }
        const type = (response.headers.get("content-type") ?? "").toLowerCase();
        if (!type.startsWith("image/")) {
          setStates((prev) => ({ ...prev, [id]: { status: "unreadable", src: "" } }));
          return;
        }
        const blob = await response.blob();
        if (cancelled) return;
        const src = URL.createObjectURL(blob);
        urls.push(src);
        setStates((prev) => ({ ...prev, [id]: { status: "ready", src } }));
      } catch {
        if (!cancelled) setStates((prev) => ({ ...prev, [id]: { status: "unreadable", src: "" } }));
      }
    };

    const worker = async () => {
      while (!cancelled) {
        const id = queue.shift();
        if (id === undefined) return;
        if (seen.has(id)) continue;
        seen.add(id);
        setStates((prev) =>
          prev[id] === undefined ? { ...prev, [id]: { status: "loading", src: "" } } : prev,
        );
        await readOne(id);
      }
    };

    // ДВЕ очереди — по числу разрешённых калиткой чтений (третье она отбивает 429).
    void Promise.all(Array.from({ length: ATTACHMENT_READS }, () => worker()));

    return () => {
      cancelled = true;
      for (const url of urls) URL.revokeObjectURL(url);
    };
  }, [sessionId, key]);

  return states;
}

/**
 * ПОЛНЫЙ КАДР для просмотра: дверь чтения отдаёт и его (`size=full`, t5). Миниатюры 64/44 живут
 * превью (10–30 КБ), а просмотр показывает ПОЛНЫЙ кадр — иначе человек увеличивал бы превью.
 *
 * Один запрос на кадр, отказа — слово (без битой картинки). `null` — просмотр рисует то, что уже
 * прочитано для ленты (композер: байты локальные, двери не нужно).
 */
export function useFullFrame(sessionId: string | undefined, id: string): AttachmentState | null {
  const [state, setState] = useState<AttachmentState | null>(null);

  useEffect(() => {
    if (sessionId === undefined || sessionId === "" || id === "") {
      setState(null);
      return;
    }
    let cancelled = false;
    let url = "";
    setState({ status: "loading", src: "" });
    void (async () => {
      try {
        const response = await fetch(attachmentUrl(sessionId, id, "full"), {
          method: "GET",
          credentials: "same-origin",
          cache: "no-store",
        });
        if (cancelled) return;
        if (!response.ok) {
          const status: AttachmentState["status"] = response.status === 404 ? "gone" : "unreadable";
          setState({ status, src: "" });
          return;
        }
        const type = (response.headers.get("content-type") ?? "").toLowerCase();
        if (!type.startsWith("image/")) {
          setState({ status: "unreadable", src: "" });
          return;
        }
        const blob = await response.blob();
        if (cancelled) return;
        url = URL.createObjectURL(blob);
        setState({ status: "ready", src: url });
      } catch {
        if (!cancelled) setState({ status: "unreadable", src: "" });
      }
    })();
    return () => {
      cancelled = true;
      if (url !== "") URL.revokeObjectURL(url);
    };
  }, [sessionId, id]);

  return state;
}

/** Куда вести прокрутку зума: доля кадра под пальцем и точка в окне (см. `panScroll`). */
type PendingScroll = {
  fracX: number;
  fracY: number;
  pointX: number;
  pointY: number;
  frameW: number;
  frameH: number;
};

/** Что запомнили про жест под пальцем: ось, стартовая точка и скорость последнего движения. */
type DragState = {
  x: number;
  y: number;
  axis: ViewerAxis;
  lastX: number;
  lastY: number;
  lastT: number;
  velocity: number;
};

/**
 * ПРОСМОТР ФОТО: полный экран, кадр по центру, шапка по кадру поверхности (см. шапку файла).
 *
 * Жесты — по норме t1 (Ж-1…Ж-25): 1× листает серию и закрывается вниз; зум до 3× щипком и
 * двойным тапом, панорама в зуме — родной прокруткой. Закрытие ещё и ✕/`Esc`; фокус входит в
 * просмотр и не уходит за него (Tab ходит по кругу внутри кадра). Подсказок нет.
 */
export function PhotoViewer({
  t,
  photos,
  index,
  onIndex,
  onClose,
  onRemove,
  arrows = false,
  onSwipeDown,
  sessionId,
  from = null,
}: {
  t: T;
  photos: readonly ViewerPhoto[];
  index: number;
  onIndex: (index: number) => void;
  onClose: () => void;
  /** Корзина в шапке — только композер (Ж-13): удаление кнопкой, не жестом (Ж-9). */
  onRemove?: (id: string) => void;
  /** Стрелки в шапке (Ж-14): есть на всех поверхностях, в зуме погашены. */
  arrows?: boolean;
  /** Жест ВНИЗ в 1× — ЗАКРЫТЬ просмотр на любой поверхности (Ж-8/Ж-9, находка 5). */
  onSwipeDown: () => void;
  /**
   * Сессия ленты: с ней просмотр просит ПОЛНЫЙ кадр (`size=full`, t5). Композер её не передаёт —
   * у него байты уже свои (`data:`), и дверь для просмотра не нужна.
   */
  sessionId?: string;
  /**
   * ОРГАН, КОТОРЫМ ОТКРЫЛИ (F-04a ревью t24): приходит из ОБРАБОТЧИКА НАЖАТИЯ. Читать
   * `document.activeElement` в эффекте НЕЛЬЗЯ там, где поверхность под просмотром уже стала
   * `inert` (композер, лист правки): к моменту эффекта фокус снят, и opener терялся — после
   * закрытия человек оказывался в `body`. Не передан — берём активный элемент.
   */
  from?: HTMLElement | null;
}) {
  const closeRef = useRef<HTMLButtonElement | null>(null);
  const dialogRef = useRef<HTMLDivElement | null>(null);
  const frameRef = useRef<HTMLDivElement | null>(null);
  const panRef = useRef<HTMLDivElement | null>(null);

  const count = photos.length;
  const safe = Math.min(Math.max(index, 0), Math.max(count - 1, 0));
  const current = photos[safe];

  // ПОЛНЫЙ кадр текущего фото: превью (64/44) живёт в ленте, просмотр показывает полный. Пока
  // полного нет — рисуем превью (мгновенно); отказ полного говорит СЛОВОМ (без битой картинки).
  const full = useFullFrame(sessionId, current?.id ?? "");
  const failed =
    full !== null && full.status !== "loading" && full.status !== "ready"
      ? full.status
      : current !== undefined && current.status !== "ready" && current.status !== "loading"
        ? current.status
        : null;
  const src =
    full !== null && full.status === "ready"
      ? full.src
      : current?.status === "ready"
        ? current.src
        : "";

  /** Окно кадра (внутренний прямоугольник сцены) — для contain, порогов и прокрутки зума. */
  const [size, setSize] = useState({ w: 0, h: 0 });
  /**
   * Настоящие размеры кадра — из них считается вписанный размер (contain). Приходят и onLoad, и
   * 
ef: на уже готовой картинке (data:, кеш) onLoad может НЕ сработать, и тогда размер остался бы
   * нулевым — а с ним и весь contain.
   */
  const [natural, setNatural] = useState({ w: 0, h: 0 });
  const readNatural = (node: HTMLImageElement | null) => {
    if (node === null || node.naturalWidth <= 0 || node.naturalHeight <= 0) return;
    const w = node.naturalWidth;
    const h = node.naturalHeight;
    setNatural((prev) => (prev.w === w && prev.h === h ? prev : { w, h }));
  };
  const [zoom, setZoom] = useState(1);
  const [shift, setShift] = useState({ x: 0, y: 0 });
  const [animating, setAnimating] = useState(false);
  const zoomed = zoom > 1.0001;

  const points = useRef(new Map<number, { x: number; y: number }>());
  const drag = useRef<DragState | null>(null);
  const pinch = useRef<{ dist: number; zoom: number } | null>(null);
  /**
   * Где и КОГДА началось касание: `t` — момент КАСАНИЯ (t15). Сравнивать двойной тап по времени
   * отпускания нельзя: Chrome задерживает `pointerup` нативной разметки (замер на AVD: касание
   * 45 мс → отпускание через 137–659 мс), и окно 300 мс между двумя тапами промахивалось.
   */
  const press = useRef<{ x: number; y: number; t: number } | null>(null);
  const lastTap = useRef<{ t: number; hold: number; x: number; y: number } | null>(null);
  const pendingScroll = useRef<PendingScroll | null>(null);
  const zoomRef = useRef(1);
  const animFrame = useRef<number | null>(null);
  const animTimer = useRef<number | null>(null);

  // ВХОД И ВЫХОД ФОКУСА (t23): пришли — фокус на «Закрыть» (точка входа читалки), закрыли — фокус
  // ВОЗВРАЩАЕТСЯ на тот орган, которым просмотр открыли: плитку ленты, миниатюру пункта, скрепку.
  // Без этого клавиатурный человек после Esc оказывался в начале страницы — жест был единственным
  // путём назад. Повтор через 20 мс — на случай, когда фокус снимают с органа под `inert`.
  useEffect(() => {
    const opener =
      from ?? (document.activeElement instanceof HTMLElement ? document.activeElement : null);
    const focus = () => closeRef.current?.focus();
    const frame = window.requestAnimationFrame(focus);
    const again = window.setTimeout(focus, 20);
    return () => {
      window.cancelAnimationFrame(frame);
      window.clearTimeout(again);
      // Возврат — следующим кадром и только к ЖИВОМУ органу: за время просмотра плитку могли убрать
      // (удаление пункта, правка), и фокус в оторванный узел ушёл бы в пустоту.
      if (opener !== null) {
        window.requestAnimationFrame(() => {
          if (opener.isConnected) opener.focus();
        });
      }
    };
  }, [from]);

  // `Esc` — закрыть просмотр и НЕ отдать событие дальше: в композере под ним лист ввода, и его
  // закрытие — другой уровень той же двери.
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      event.preventDefault();
      event.stopPropagation();
      onClose();
    };
    window.addEventListener("keydown", onKey, true);
    return () => window.removeEventListener("keydown", onKey, true);
  }, [onClose]);

  // Tab не уходит за просмотр: страница под ним живёт своей жизнью (в чате она не инертна).
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if (event.key !== "Tab") return;
      const node = dialogRef.current;
      if (node === null) return;
      const items = [...node.querySelectorAll<HTMLElement>("button")].filter(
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
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  // Окно кадра меряем по факту (поворот, клавиатура, смена ширины): от него зависят contain,
  // порог закрытия (высота/6) и шаг листания (ширина/3).
  useLayoutEffect(() => {
    const node = frameRef.current;
    if (node === null) return;
    const measure = () => setSize({ w: node.clientWidth, h: node.clientHeight });
    measure();
    if (typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(measure);
    observer.observe(node);
    return () => observer.disconnect();
  }, [zoomed]);

  // Окно кадра могли измерить раньше раскладки: добираем на каждом рендере (сравнение — чтобы не
  // зациклиться: новый объект размера запускал бы рендер бесконечно).
  useEffect(() => {
    const node = frameRef.current;
    if (node === null) return;
    const w = node.clientWidth;
    const h = node.clientHeight;
    setSize((prev) => (prev.w === w && prev.h === h ? prev : { w, h }));
  });

  // Прокрутка зума — ПОСЛЕ перерисовки нового масштаба: ставим её так, чтобы точка кадра под
  // пальцем не «уехала» (Ж-4). Точку считает жест, здесь только применяем.
  useLayoutEffect(() => {
    const pan = panRef.current;
    const target = pendingScroll.current;
    if (pan === null) return;
    if (!zoomed) {
      pan.scrollLeft = 0;
      pan.scrollTop = 0;
      pendingScroll.current = null;
      return;
    }
    if (target === null) return;
    const fit = fitSize(natural, { w: target.frameW, h: target.frameH });
    pan.scrollLeft = panScroll(target.fracX, fit.w * zoom, target.frameW, target.pointX);
    pan.scrollTop = panScroll(target.fracY, fit.h * zoom, target.frameH, target.pointY);
    pendingScroll.current = null;
  }, [zoom, zoomed, natural, size]);

  // Новый кадр серии — снова 1× (листание живёт только в 1×, Ж-10), и тап не «доклеивается».
  useEffect(() => {
    zoomRef.current = 1;
    setZoom(1);
    setShift({ x: 0, y: 0 });
    pendingScroll.current = null;
    lastTap.current = null;
  }, [safe]);

  useEffect(
    () => () => {
      if (animFrame.current !== null) window.cancelAnimationFrame(animFrame.current);
      if (animTimer.current !== null) window.clearTimeout(animTimer.current);
    },
    [],
  );

  /** Доля кадра под точкой экрана при текущем масштабе и прокрутке (для зума «вокруг пальца»). */
  const fractionAt = (clientX: number, clientY: number) => {
    const node = frameRef.current;
    if (node === null) return { x: 0.5, y: 0.5, frameW: 0, frameH: 0, left: 0, top: 0 };
    const rect = node.getBoundingClientRect();
    const fit = fitSize(natural, { w: rect.width, h: rect.height });
    const pan = panRef.current;
    const contentW = fit.w * zoomRef.current;
    const contentH = fit.h * zoomRef.current;
    const scrollX = pan?.scrollLeft ?? 0;
    const scrollY = pan?.scrollTop ?? 0;
    const relX = clientX - rect.left;
    const relY = clientY - rect.top;
    const fracX =
      contentW > 0 ? (relX + scrollX - panOffset(contentW, rect.width)) / contentW : 0.5;
    const fracY =
      contentH > 0 ? (relY + scrollY - panOffset(contentH, rect.height)) / contentH : 0.5;
    return {
      x: fracX,
      y: fracY,
      frameW: rect.width,
      frameH: rect.height,
      left: rect.left,
      top: rect.top,
    };
  };

  /** Поставить масштаб вокруг точки экрана (без анимации). */
  const zoomTo = (next: number, clientX: number, clientY: number) => {
    const frac = fractionAt(clientX, clientY);
    const value = clampZoom(next);
    pendingScroll.current = {
      fracX: frac.x,
      fracY: frac.y,
      pointX: clientX - frac.left,
      pointY: clientY - frac.top,
      frameW: frac.frameW,
      frameH: frac.frameH,
    };
    zoomRef.current = value;
    setZoom(value);
  };

  /** Зум с анимацией нормы (250 мс, `cubic-bezier(.2,0,0,1)`): двойной тап и возврат в 1×. */
  const animateZoom = (next: number, clientX: number, clientY: number) => {
    const target = clampZoom(next);
    if (reducedMotion()) {
      zoomTo(target, clientX, clientY);
      return;
    }
    if (animFrame.current !== null) window.cancelAnimationFrame(animFrame.current);
    const frac = fractionAt(clientX, clientY);
    if (frac.frameW <= 0 || frac.frameH <= 0) {
      zoomTo(target, clientX, clientY);
      return;
    }
    const from = zoomRef.current;
    const started = performance.now();
    const pointX = clientX - frac.left;
    const pointY = clientY - frac.top;
    const step = (now: number) => {
      const progress = Math.min(1, (now - started) / VIEWER_ANIM_MS);
      const value = progress >= 1 ? target : from + (target - from) * easeStandard(progress);
      zoomRef.current = value;
      pendingScroll.current = {
        fracX: frac.x,
        fracY: frac.y,
        pointX,
        pointY,
        frameW: frac.frameW,
        frameH: frac.frameH,
      };
      setZoom(value);
      animFrame.current = progress < 1 ? window.requestAnimationFrame(step) : null;
    };
    animFrame.current = window.requestAnimationFrame(step);
  };

  /** Анимация снапа листания (250 мс) — включаем переход и гасим его по времени. */
  const animateSnap = () => {
    if (animTimer.current !== null) window.clearTimeout(animTimer.current);
    if (reducedMotion()) {
      setAnimating(false);
      return;
    }
    setAnimating(true);
    animTimer.current = window.setTimeout(() => {
      animTimer.current = null;
      setAnimating(false);
    }, VIEWER_ANIM_MS + 20);
  };

  const down = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (event.pointerType === "mouse" && event.button !== 0) return;
    points.current.set(event.pointerId, { x: event.clientX, y: event.clientY });
    if (points.current.size === 2) {
      // Щипок: два пальца — только масштаб, кадр НЕ «таскается» (Ж-5).
      drag.current = null;
      press.current = null;
      setShift({ x: 0, y: 0 });
      const [a, b] = [...points.current.values()];
      if (a !== undefined && b !== undefined) {
        pinch.current = { dist: Math.hypot(a.x - b.x, a.y - b.y), zoom: zoomRef.current };
      }
      try {
        event.currentTarget.setPointerCapture(event.pointerId);
      } catch {
        // Захвата нет — движение и отпускание придут на тот же орган.
      }
      return;
    }
    if (points.current.size > 2) return;
    press.current = { x: event.clientX, y: event.clientY, t: performance.now() };
    if (zoomRef.current > 1) {
      // В зуме одиночное движение — РОДНАЯ прокрутка (Ж-17): захват не берём, панораму ведёт браузер.
      return;
    }
    drag.current = {
      x: event.clientX,
      y: event.clientY,
      axis: "pending",
      lastX: event.clientX,
      lastY: event.clientY,
      lastT: performance.now(),
      velocity: 0,
    };
    try {
      event.currentTarget.setPointerCapture(event.pointerId);
    } catch {
      // Захвата нет — движение и отпускание придут на тот же орган.
    }
  };

  const move = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (!points.current.has(event.pointerId)) return;
    points.current.set(event.pointerId, { x: event.clientX, y: event.clientY });

    const pinching = pinch.current;
    if (pinching !== null) {
      const values = [...points.current.values()];
      const a = values[0];
      const b = values[1];
      if (points.current.size < 2 || a === undefined || b === undefined) return;
      const dist = Math.hypot(a.x - b.x, a.y - b.y);
      const next = pinching.dist > 0 ? clampZoom((pinching.zoom * dist) / pinching.dist) : 1;
      zoomTo(next, (a.x + b.x) / 2, (a.y + b.y) / 2);
      return;
    }

    if (zoomRef.current > 1) return; // в зуме панораму ведёт браузер (Ж-17)

    const state = drag.current;
    if (state === null) return;
    const dx = event.clientX - state.x;
    const dy = event.clientY - state.y;
    if (state.axis === "pending") {
      const axis = gestureAxis(dx, dy);
      if (axis !== "pending") state.axis = axis;
    }
    const now = performance.now();
    const elapsed = now - state.lastT;
    if (elapsed > 0) state.velocity = ((event.clientX - state.lastX) / elapsed) * 1000;
    state.lastX = event.clientX;
    state.lastY = event.clientY;
    state.lastT = now;

    // При `reduce` кадр за пальцем НЕ следует: жест решает порог, а не картинка (80 Ш-40, Ж-23).
    if (reducedMotion()) {
      setShift({ x: 0, y: 0 });
      return;
    }
    if (state.axis === "x") {
      const atEdge = (safe === 0 && dx > 0) || (safe === count - 1 && dx < 0);
      setShift({ x: rubberShift(dx, atEdge), y: 0 });
    } else if (state.axis === "y") {
      // Вниз — кадр идёт за пальцем ТОЛЬКО вниз (Ж-25); вверх сдвига нет.
      setShift({ x: 0, y: Math.max(0, dy) });
    } else {
      setShift({ x: 0, y: 0 });
    }
  };

  const up = (event: ReactPointerEvent<HTMLDivElement>) => {
    // t15: id может не найтись (касание уже снято `pointercancel`/свайпом), но НАЧАТЫЙ тап терять
    // нельзя — второй tap иначе выходил бы здесь и двойной тап молчал. Решает `press`, а не карта.
    const known = points.current.delete(event.pointerId);

    const pinching = pinch.current;
    if (pinching !== null) {
      if (points.current.size < 2) {
        pinch.current = null;
        lastTap.current = null;
      }
      return;
    }

    const state = drag.current;
    drag.current = null;
    const start = press.current;
    press.current = null;
    // t15: карта могла потерять id (см. выше) — но начатый тап (`start`) и жест (`state`) не теряются.
    if (!known && start === null && state === null) return;
    const dx = state !== null ? event.clientX - state.x : 0;
    const dy = state !== null ? event.clientY - state.y : 0;
    const moved = Math.hypot(dx, dy);

    // Двойной тап — 1× ↔ 3× (Ж-3). Одиночный тап не делает ничего (Ж-11).
    // t15: интервал считается ОТ КАСАНИЯ ДО КАСАНИЯ (`start.t`), а не от отпусканий: Chrome
    // задерживает `pointerup` нативной разметки (замер: касание 45 мс → отпускание 137…659 мс), и
    // окно 300 мс промахивалось тем сильнее, чем больше разница задержек двух тапов.
    if (moved < VIEWER_TAP_SLOP_PX && (state !== null || start !== null)) {
      const downAt = start?.t ?? event.timeStamp;
      const hold = Math.min(VIEWER_TAP_HOLD_CAP, Math.max(0, performance.now() - downAt));
      const prev = lastTap.current;
      lastTap.current = { t: downAt, hold, x: event.clientX, y: event.clientY };
      if (
        prev !== null &&
        // расстояние между ОТПУСКАНИЕМ первого тапа и КАСАНИЕМ второго: `down2 − down1 − hold1`.
        downAt - prev.t - prev.hold <= VIEWER_DOUBLE_TAP_MS &&
        Math.hypot(event.clientX - prev.x, event.clientY - prev.y) <= VIEWER_DOUBLE_TAP_SLOP_PX &&
        // t15: кадр может прийти из кэша блобов с пустым адресом в миг тапа — жесту это не мешает:
        // важно, что кадр ЕСТЬ и дверь не сказала «не открылось».
        failed === null
      ) {
        lastTap.current = null;
        animateZoom(
          zoomRef.current > 1 ? 1 : VIEWER_DOUBLE_TAP_SCALE,
          event.clientX,
          event.clientY,
        );
        return;
      }
    }

    if (zoomRef.current > 1) return; // в зуме ни листания, ни закрытия (Ж-10)
    if (state === null) {
      setShift({ x: 0, y: 0 });
      return;
    }

    if (state.axis === "y") {
      const close = closesAt(dy, size.h);
      setShift({ x: 0, y: 0 });
      if (close) onSwipeDown();
      else animateSnap();
      return;
    }

    if (state.axis === "x") {
      const step = pageStep(dx, state.velocity, size.w);
      const next = safe + step;
      setShift({ x: 0, y: 0 });
      if (step !== 0 && next >= 0 && next < count) {
        animateSnap();
        onIndex(next);
      } else {
        animateSnap();
      }
      return;
    }

    setShift({ x: 0, y: 0 });
  };

  const cancel = () => {
    points.current.clear();
    drag.current = null;
    pinch.current = null;
    press.current = null;
    setShift({ x: 0, y: 0 });
  };

  if (current === undefined) return null;

  const label = t("PhoneWebPhotoCounterFormat", safe + 1, count);
  const prev = safe > 0;
  const next = safe < count - 1;
  /** В зуме стрелки ПОГАШЕНЫ, а не исчезают (Ж-14). */
  const prevOff = zoomed || !prev;
  const nextOff = zoomed || !next;
  const hidden = (edge: boolean) =>
    edge && !zoomed ? { visibility: "hidden" as const } : undefined;
  const fit = fitSize(natural, size);

  const frameContent =
    failed !== null ? (
      <p className="dp-photo-viewer-word" role="status">
        {t(failed === "gone" ? "PhoneTaskAttachmentGone" : "PhoneTaskAttachmentUnreadable")}
      </p>
    ) : src === "" ? (
      // Место под кадр: обрезка не мигает сломанной картинкой (`aria-busy`), слово не нужно.
      <span
        className="dp-photo-viewer-image dp-photo-loading"
        aria-busy="true"
        aria-hidden="true"
      />
    ) : zoomed ? null : (
      <img
        className="dp-photo-viewer-image"
        src={src}
        alt=""
        draggable={false}
        // 1×: кадр ВПИСАН целиком — размер считается как contain (`scale` может и увеличивать).
        style={fit.w > 0 && fit.h > 0 ? { width: `${fit.w}px`, height: `${fit.h}px` } : undefined}
        ref={readNatural}
        onLoad={(event) => readNatural(event.currentTarget)}
      />
    );

  return createPortal(
    <div className="dp-photo-viewer-root">
      <div
        className="dp-photo-viewer"
        role="dialog"
        aria-modal="true"
        aria-label={label}
        ref={dialogRef}
      >
        <div className="dp-photo-viewer-top">
          <button
            type="button"
            ref={closeRef}
            className="dp-quiet dp-icon-button"
            aria-label={t("PhoneWebPhotoClose")}
            onClick={onClose}
          >
            <IconClose aria-hidden="true" />
          </button>

          {/* Стрелка «предыдущее»: на первом кадре СКРЫТА, но МЕСТО ЗАНИМАЕТ (`visibility: hidden`),
              иначе счётчик прыгал бы влево-вправо при листании (кадр `B-series`). В зуме — погашена. */}
          {arrows ? (
            <button
              type="button"
              className="dp-quiet dp-icon-button dp-photo-viewer-arrow"
              aria-label={t("PhoneWebPhotoPrev")}
              aria-disabled={prevOff ? true : undefined}
              disabled={prevOff}
              aria-hidden={prevOff && !zoomed ? true : undefined}
              tabIndex={prevOff ? -1 : undefined}
              style={hidden(!prev)}
              onClick={prevOff ? undefined : () => onIndex(safe - 1)}
            >
              <IconChevronLeft aria-hidden="true" />
            </button>
          ) : null}

          {/* Счётчик при N = 1 не печатается: «1 из 1» — шум (t4 §2). */}
          {count > 1 ? (
            <p className="dp-photo-viewer-count">{label}</p>
          ) : (
            <span className="dp-photo-viewer-count" />
          )}

          {arrows ? (
            <button
              type="button"
              className="dp-quiet dp-icon-button dp-photo-viewer-arrow"
              aria-label={t("PhoneWebPhotoNext")}
              aria-disabled={nextOff ? true : undefined}
              disabled={nextOff}
              aria-hidden={nextOff && !zoomed ? true : undefined}
              tabIndex={nextOff ? -1 : undefined}
              style={hidden(!next)}
              onClick={nextOff ? undefined : () => onIndex(safe + 1)}
            >
              <IconChevronRight aria-hidden="true" />
            </button>
          ) : null}

          {onRemove !== undefined ? (
            <button
              type="button"
              className="dp-quiet dp-icon-button"
              aria-label={t("PhoneWebPhotoRemove")}
              onClick={() => onRemove(current.id)}
            >
              <IconTrash aria-hidden="true" />
            </button>
          ) : null}
        </div>

        {/* СЦЕНА: фиксированная высота + `min-height: 0` — иначе contain врёт (Ж-2, находка 6). */}
        <div className="dp-photo-viewer-stage" data-zoom={zoomed ? "on" : "off"}>
          <div
            className="dp-photo-viewer-frame"
            ref={frameRef}
            data-zoom={zoomed ? "on" : "off"}
            onPointerDown={down}
            onPointerMove={move}
            onPointerUp={up}
            onPointerCancel={cancel}
          >
            {zoomed ? (
              // ЗУМ: кадр больше окна, панорама — РОДНАЯ прокрутка (Ж-17), границы держит браузер.
              <div className="dp-photo-viewer-pan" ref={panRef} data-zoom="on">
                {src !== "" && failed === null ? (
                  <img
                    className="dp-photo-viewer-image dp-photo-viewer-pan-image"
                    src={src}
                    alt=""
                    draggable={false}
                    style={{
                      width: `${Math.max(1, fit.w * zoom)}px`,
                      height: `${Math.max(1, fit.h * zoom)}px`,
                    }}
                    ref={readNatural}
                    onLoad={(event) => readNatural(event.currentTarget)}
                  />
                ) : (
                  frameContent
                )}
              </div>
            ) : (
              // 1×: лента кадров; сдвиг — только по оси жеста (Ж-25), снап — 250 мс (Ж-7).
              <div
                className="dp-photo-viewer-track"
                data-anim={animating ? "on" : "off"}
                style={{ transform: `translate3d(${-safe * size.w + shift.x}px, ${shift.y}px, 0)` }}
              >
                {photos.map((photo, position) => (
                  <div className="dp-photo-viewer-slide" key={photo.id}>
                    {position === safe ? (
                      frameContent
                    ) : photo.status === "ready" ? (
                      <img
                        className="dp-photo-viewer-image"
                        src={photo.src}
                        alt=""
                        draggable={false}
                      />
                    ) : photo.status === "loading" ? (
                      <span
                        className="dp-photo-viewer-image dp-photo-loading"
                        aria-busy="true"
                        aria-hidden="true"
                      />
                    ) : (
                      <p className="dp-photo-viewer-word" role="status">
                        {t(
                          photo.status === "gone"
                            ? "PhoneTaskAttachmentGone"
                            : "PhoneTaskAttachmentUnreadable",
                        )}
                      </p>
                    )}
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      </div>
    </div>,
    document.body,
  );
}

/**
 * ГРУППА ФОТО В ЛЕНТЕ (кадр `B-group`): одно фото — миниатюра 64; серия — до трёх миниатюр 64 и
 * плитка «+N» на скрытые (5 фото = 3 + «+2»), имя группы для читалки — «{0} фото».
 *
 * Тап по миниатюре — просмотр с ЭТОГО кадра; тап по плитке — с первого скрытого. Просмотр живёт
 * здесь же: он показывает те же байты, что уже прочитаны для ленты (второго чтения нет).
 */
export function PhotoGroup({
  t,
  sessionId,
  ids,
}: {
  t: T;
  sessionId: string;
  ids: readonly string[];
}) {
  const states = usePhotoAttachments(sessionId, ids);
  const [open, setOpen] = useState<number | null>(null);
  const visible = ids.slice(0, PHOTO_GROUP_VISIBLE);
  const more = ids.length - visible.length;

  const photos: ViewerPhoto[] = ids.map((id) => {
    const state = states[id] ?? { status: "loading", src: "" };
    return { id, src: state.src, status: state.status };
  });

  return (
    <>
      <div
        className="dp-photo-group"
        role="group"
        aria-label={t("PhoneWebPhotoGroupFormat", ids.length)}
      >
        {visible.map((id, position) => {
          const state = states[id] ?? { status: "loading", src: "" };
          return (
            <button
              type="button"
              key={id}
              className="dp-photo-thumb"
              aria-label={t("PhoneWebPhotoCounterFormat", position + 1, ids.length)}
              onClick={() => setOpen(position)}
            >
              {state.status === "ready" ? (
                <img src={state.src} alt="" draggable={false} />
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
          );
        })}
        {more > 0 ? (
          <button
            type="button"
            className="dp-photo-more"
            aria-label={t("PhoneWebPhotoCounterFormat", visible.length + 1, ids.length)}
            onClick={() => setOpen(visible.length)}
          >
            {`+${more}`}
          </button>
        ) : null}
      </div>

      {open !== null ? (
        <PhotoViewer
          t={t}
          photos={photos}
          index={open}
          onIndex={setOpen}
          onClose={() => setOpen(null)}
          arrows
          sessionId={sessionId}
          // ЧАТ: вниз — ЗАКРЫТЬ просмотр (убирать из истории нечего, корзины нет).
          onSwipeDown={() => setOpen(null)}
        />
      ) : null}
    </>
  );
}
