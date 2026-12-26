// Наши линейные значки (сетка 24, штрих 1,8) — из утверждённых макетов волны 2.
// Свои, а не набор иконок: вид согласован владельцем 06.12.2026, внешних ресурсов нет.
// Имя органа всегда несёт текст/`aria-label`, поэтому сами значки — `aria-hidden`.

type IconProps = {
  className?: string;
  "aria-hidden"?: boolean | "true" | "false";
  size?: string | number;
};

const BOX = "0 0 24 24";

/** Общая оболочка: размер задаёт CSS (`.ico`), цвет — `currentColor`. */
function Glyph({
  className,
  children,
  strokeWidth = "1.8",
  fill = "none",
}: IconProps & { children: React.ReactNode; strokeWidth?: string; fill?: string }) {
  return (
    <svg
      className={className === undefined ? "ico" : `ico ${className}`}
      viewBox={BOX}
      fill={fill}
      stroke={fill === "none" ? "currentColor" : "none"}
      strokeWidth={strokeWidth}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      focusable="false"
    >
      {children}
    </svg>
  );
}

/** Волна 8 (5.4): «Копировать текст» в контекст-меню (вид утверждён 15.12). */
export function IconCopy({ className }: IconProps) {
  return (
    <Glyph className={className} strokeWidth="1.9">
      <rect x="8" y="8" width="13" height="13" rx="2" />
      <path d="M16 8V5a2 2 0 0 0-2-2H5a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h3" />
    </Glyph>
  );
}
export function IconBack({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M15 5l-7 7 7 7" />
    </Glyph>
  );
}

/** Связь с ПК: монитор с галочкой (онлайн) — выбор владельца, §17 манифеста. */
export function IconPc({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <rect x="2.5" y="4.5" width="19" height="13" rx="2" />
      <path d="M9 21h6" />
      <path d="M12 17.5V21" />
      <path d="M8.5 10.5l2.4 2.4 4.6-4.6" />
    </Glyph>
  );
}

export function IconEdit({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M4 20h4L18 10l-4-4L4 16v4z" />
      <path d="M14 6l4 4" />
    </Glyph>
  );
}

export function IconPaperclip({ className }: IconProps) {
  return (
    <Glyph className={className} strokeWidth="1.9">
      <path d="M21 11.5l-8.5 8.5a5 5 0 0 1-7-7l8.5-8.5a3.3 3.3 0 0 1 4.7 4.7l-8.5 8.5a1.7 1.7 0 0 1-2.4-2.4l7.8-7.8" />
    </Glyph>
  );
}

export function IconSend({ className }: IconProps) {
  return (
    <Glyph className={className} strokeWidth="2.2">
      <path d="M12 19V5M6 11l6-6 6 6" />
    </Glyph>
  );
}

export function IconStop({ className }: IconProps) {
  return (
    <Glyph className={className} fill="currentColor">
      <rect x="6" y="6" width="12" height="12" rx="2.5" />
    </Glyph>
  );
}

export function IconBell({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M12 4a5 5 0 015 5v4l2 3H5l2-3V9a5 5 0 015-5z" />
      <path d="M10 19a2 2 0 004 0" />
    </Glyph>
  );
}

export function IconPlus({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M12 5v14M5 12h14" />
    </Glyph>
  );
}

export function IconChevronDown({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M6 9l6 6 6-6" />
    </Glyph>
  );
}

export function IconChevronRight({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M9 6l6 6-6 6" />
    </Glyph>
  );
}

export function IconClose({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M6 6l12 12M18 6L6 18" />
    </Glyph>
  );
}

export function IconQuestion({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <circle cx="12" cy="12" r="9" />
      <path d="M9.5 9.5a2.5 2.5 0 115 .5c0 1.5-2.5 2-2.5 4" />
      <circle cx="12" cy="17.5" r=".9" />
    </Glyph>
  );
}

export function IconChevronLeft({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M15 5l-7 7 7 7" />
    </Glyph>
  );
}

export function IconChevronUp({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M6 15l6-6 6 6" />
    </Glyph>
  );
}

export function IconArrowUp({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M12 19V5" />
      <path d="M6 11l6-6 6 6" />
    </Glyph>
  );
}

export function IconArrowDown({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M12 5v14" />
      <path d="M6 13l6 6 6-6" />
    </Glyph>
  );
}

export function IconArrowRight({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M5 12h14" />
      <path d="M13 6l6 6-6 6" />
    </Glyph>
  );
}

export function IconTrash({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M4 7h16" />
      <path d="M9 7V4h6v3" />
      <path d="M6 7l1 13h10l1-13" />
      <path d="M10 11v5M14 11v5" />
    </Glyph>
  );
}

/** Архив (волна 8, 6.1): коробка с крышкой и прорезью — как в утверждённом макете swipe-a. */
export function IconArchive({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <rect x="3" y="4" width="18" height="5" rx="1.5" />
      <path d="M5 9v9a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V9" />
      <path d="M10 13h4" />
    </Glyph>
  );
}

export function IconAlert({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <circle cx="12" cy="12" r="9" />
      <path d="M12 8v5" />
      <circle cx="12" cy="16.5" r=".9" fill="currentColor" stroke="none" />
    </Glyph>
  );
}

export function IconRadio({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <circle cx="12" cy="12" r="9" />
      <circle cx="12" cy="12" r="3.2" fill="currentColor" stroke="none" />
    </Glyph>
  );
}

export function IconTick({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <circle cx="12" cy="12" r="9" />
      <path d="M7.5 12.5l3 3 6-7" />
    </Glyph>
  );
}

/** Мастер установки (DEF-255): значки дословно из макетов install-1/2/3. */
export function IconShield({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M12 3l7 3v6c0 4-3 7-7 9-4-2-7-5-7-9V6z" />
      <path d="M9 12l2 2 4-4" />
    </Glyph>
  );
}

export function IconCheck({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M5 12l4 4L19 7" />
    </Glyph>
  );
}

export function IconDownload({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M12 4v10" />
      <path d="M8 10l4 4 4-4" />
      <path d="M5 19h14" />
    </Glyph>
  );
}

export function IconExternal({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M14 4h6v6" />
      <path d="M20 4l-8 8" />
      <path d="M18 14v4a2 2 0 01-2 2H6a2 2 0 01-2-2V8a2 2 0 012-2h4" />
    </Glyph>
  );
}

export function IconPhone({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <rect x="7" y="3" width="10" height="18" rx="2" />
      <path d="M11 18h2" />
    </Glyph>
  );
}

export function IconWarnTri({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <path d="M12 4l9 16H3z" />
      <path d="M12 10v4" />
      <circle cx="12" cy="17" r=".9" fill="currentColor" stroke="none" />
    </Glyph>
  );
}

export function IconCircleCheck({ className }: IconProps) {
  return (
    <Glyph className={className}>
      <circle cx="12" cy="12" r="9" />
      <path d="M8 12l3 3 5-6" />
    </Glyph>
  );
}

// ── Значок связи (DEF-309): четыре иконки ровно из утверждённого макета
// `_design-lab/connection-composer/icon-states.html` (штрихи и формы не менять). ──

function ConnGlyph({
  className,
  width,
  children,
}: {
  className?: string;
  width: number;
  children: React.ReactNode;
}) {
  return (
    <svg
      className={className === undefined ? "ic" : `ic ${className}`}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={width}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      focusable="false"
    >
      {children}
    </svg>
  );
}

export function IconConnMonitor({ className }: IconProps) {
  return (
    <ConnGlyph className={className} width={1.9}>
      <rect x="2.5" y="4" width="19" height="13" rx="2" />
      <path d="M9 21h6M12 17v4" />
    </ConnGlyph>
  );
}

export function IconConnCheck({ className }: IconProps) {
  return (
    <ConnGlyph className={className} width={2.4}>
      <path d="M5 12.5l4.5 4.5L19 7" />
    </ConnGlyph>
  );
}

export function IconConnAlert({ className }: IconProps) {
  return (
    <ConnGlyph className={className} width={2.2}>
      <path d="M12 7v6" />
      <circle cx="12" cy="16.5" r="0.6" fill="currentColor" />
    </ConnGlyph>
  );
}

export function IconConnSlash({ className }: IconProps) {
  return (
    <ConnGlyph className={className} width={2.2}>
      <path d="M6 6l12 12" />
    </ConnGlyph>
  );
}
