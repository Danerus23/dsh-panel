// Точка входа пульта. Порядок важен:
//   1) ранний перехват beforeinstallprompt (install.ts) — ДО рендера: Chrome шлёт
//      событие одним разом на load, часто раньше монтирования (DEF-255, причина 1);
//   2) тема по системе, boot из атрибута `data-boot`, и только потом рендер.
// Никакого inline-скрипта: CSP страницы запрещает `unsafe-inline`.

import "./styles/app.css";
import "./install";
import { startConnectionMonitor } from "./connection/connectionState";
import { installPressLayer } from "./view/press";

import { useEffect, useMemo, useState } from "react";
import { createRoot } from "react-dom/client";
import { App } from "./App";
import { ErrorBoundary } from "./ErrorBoundary";
import { readBoot, type Boot } from "./boot";
import { applyTheme } from "./theme";
import { makeT } from "./words";
import { interfaceLang, useInterfaceLang, wordsForLang } from "./i18n";
import { ErrorScreen } from "./screens/ErrorScreen";
import { InstallSheet } from "./components/InstallSheet";

/** SW ставим только в secure context; на HTTP его просто нет — это не ошибка экрана. */
function registerServiceWorker(): void {
  if (!window.isSecureContext || !("serviceWorker" in navigator)) return;
  navigator.serviceWorker.register("/sw.js", { scope: "/" }).catch(() => undefined);
  // DEF-309 (часть 2): прекэш ассетов при возврате сети/видимости — SW-кэш обновляется без
  // ожидания новой установки; ошибка (офлайн, приватный режим) молчит и ничего не ломает.
  const nudge = (): void => {
    void navigator.serviceWorker.ready
      .then((registration) => registration.active?.postMessage({ type: "dsh-precache" }))
      .catch(() => undefined);
  };
  window.addEventListener("online", nudge);
  document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "visible") nudge();
  });
}

/**
 * Волна 8 (5.5): splash — подпись загрузки из оболочки. После первого рендера гаснет 200 мс
 * и снимается; при `prefers-reduced-motion` — сразу (без перехода). Если скрипт не загрузился,
 * splash остаётся с прежними словами загрузки и путём (fallback.spec).
 */
function dismissSplash(): void {
  const splash = document.getElementById("splash");
  if (splash === null) return;
  if (window.matchMedia?.("(prefers-reduced-motion: reduce)").matches === true) {
    splash.remove();
    return;
  }
  let removed = false;
  const finish = (): void => {
    if (removed) return;
    removed = true;
    splash.remove();
  };
  splash.classList.add("dp-splash--out");
  splash.addEventListener("transitionend", finish, { once: true });
  window.setTimeout(finish, 250);
}

/** Живое сопряжение: InstallSheet получает authed из состояния, а не из снимка boot (причина 2). */
function Root({ boot }: { boot: Boot }) {
  const [authed, setAuthed] = useState(boot.authed);
  // DEF-290: язык интерфейса — выбор человека поверх языка телефона; переключение перерисовывает
  // ВСЁ дерево здесь, без перезагрузки, и без состояния в каждом экране.
  const lang = useInterfaceLang(boot.lang);
  const words = useMemo(() => wordsForLang(boot.dictionaries, lang, boot.words), [boot, lang]);
  const t = useMemo(() => makeT(words), [words]);

  useEffect(() => {
    document.documentElement.lang = lang;
  }, [lang]);

  const view = useMemo(() => ({ ...boot, lang, words }), [boot, lang, words]);

  return (
    <ErrorBoundary t={t}>
      <App boot={view} onAuthedChange={setAuthed} />
      <InstallSheet t={t} authed={authed} />
    </ErrorBoundary>
  );
}

const container = document.getElementById("root");
const root = container === null ? null : createRoot(container);

if (container === null || root === null) {
  // Оболочка без `#root` — это поломка калитки; сказать словами, а не молчать.
  document.body.textContent = "PhoneWebCrash";
} else {
  // DEF-309: один heartbeat на всё приложение — значок, экраны и api-сторож читают его состояние.
  startConnectionMonitor();
  // DEF-309 (часть 2): просить постоянное хранилище для снапшотов (storage.persist) — отказ не беда.
  void navigator.storage?.persist?.().catch(() => undefined);
  let savedTheme: "light" | "dark" | null = null;
  try {
    const value = window.localStorage.getItem("dsh.phone.theme");
    savedTheme = value === "light" || value === "dark" ? value : null;
  } catch {
    savedTheme = null;
  }
  applyTheme(savedTheme ?? undefined);
  let boot: Boot | null = null;
  try {
    boot = readBoot(container);
  } catch {
    boot = null;
  }
  if (boot === null) {
    const t = makeT({});
    root.render(
      <ErrorScreen
        t={t}
        title="PhonePageProblemTitle"
        body="PhoneWebCrash"
        action="PhoneWebRefresh"
        onAction={() => window.location.reload()}
      />,
    );
  } else {
    // Сбой вне React показывает экран на ВЫБРАННОМ языке (DEF-290), иначе после переключения
    // аварийный экран вернул бы язык телефона.
    const t = makeT(wordsForLang(boot.dictionaries, interfaceLang(boot.lang), boot.words));
    const crash = () =>
      root.render(
        <ErrorScreen
          t={t}
          title={t("PhonePageProblemTitle")}
          body={t("PhoneWebCrash")}
          action={t("PhoneWebRefresh")}
          onAction={() => window.location.reload()}
        />,
      );
    // Сбой вне React (промис, обработчик) тоже показывает экран со словами, а не белый лист.
    window.addEventListener("error", crash);
    window.addEventListener("unhandledrejection", crash);
    root.render(<Root boot={boot} />);
  }

  // Рендер заказан (root.render выше) — splash гаснет; React успевает встать в тот же кадр/следом.
  dismissSplash();

  // SW ставим после рендера: без secure context его просто нет, и это не ошибка экрана.
  registerServiceWorker();
}

// Волна 7 (трек C): pressed/ripple — один делегированный слушатель на документ (pointerdown).
installPressLayer();
