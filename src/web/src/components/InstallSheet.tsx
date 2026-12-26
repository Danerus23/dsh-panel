// МАСТЕР УСТАНОВКИ PWA (DEF-255). Вид — по утверждённым макетам
// `_team/mobile-redesign/design/install-1-cert.html / install-2-app.html / install-3-done.html`
// и спеке `_team/def255/design-spec.md` (полноэкранный оверлей, НЕ нижняя шторка:
// владелец отверг шторку 08.12). Механика фокуса — из Sheet.tsx, вид свой.
//
// Причины DEF-255 закрыты здесь:
//  1) событие ловится модулем install.ts ДО рендера (ранний перехват);
//  2) eligibility живая (authed приходит пропом из живого состояния App);
//  3) без события — честная инструкция Chrome как действие, кнопка не притворяется;
//  4) отказ prompt() — словами в try/catch, без unhandledrejection → ErrorScreen;
//  5) шаг 3 — своё слово/состояние.
import { useEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { FOCUSABLE, focusBack } from "./Sheet";
import {
  IconAlert,
  IconBack,
  IconCheck,
  IconCircleCheck,
  IconDownload,
  IconExternal,
  IconPhone,
  IconShield,
  IconWarnTri,
} from "./icons";
import { capturedInstall, installAvailable, markInstallSpent } from "../install";
import type { T, WordKey } from "../words";

// Частота показа — слово владельца 11.12 (D1): НЕ одноразово. Мастер показывается,
// пока браузер предлагает установку (пойман beforeinstallprompt) и панель не открыта
// как приложение; «Позже»/Esc/назад шага 1 — пауза 7 дней; после принятой установки
// автопоказа больше нет. Пункт меню «Установить приложение» открывает всегда.
const SNOOZE_KEY = "dsh.phone.install.snoozeUntil";
const INSTALLED_KEY = "dsh.phone.install.installedAt";
const SNOOZE_MS = 7 * 24 * 60 * 60 * 1000;

function readStamp(key: string): number {
  try {
    return Number(window.localStorage.getItem(key) ?? 0) || 0;
  } catch {
    return 0; // приватный режим — памяти между сессиями нет
  }
}

function writeStamp(key: string, value: number): void {
  try {
    window.localStorage.setItem(key, String(value));
  } catch {
    // приватный режим — пауза живёт только в этой сессии
  }
}

const snoozed = (): boolean => Date.now() < readStamp(SNOOZE_KEY);
const installed = (): boolean => readStamp(INSTALLED_KEY) > 0;

function isStandalone(): boolean {
  return (
    window.matchMedia?.("(display-mode: standalone)").matches === true ||
    (navigator as Navigator & { standalone?: boolean }).standalone === true
  );
}

/**
 * DEF-287 (живая приёмка владельца 13.12 ~22:35): предлагать установку УЖЕ установленному
 * приложению нечестно. Строка меню «Установить приложение» видна только пока приложение не
 * установлено: в standalone (WebAPK) установка состоялась; в браузере после принятой установки
 * (метка `installedAt` от prompt/appinstalled) повторное предложение тоже бессмысленно.
 * «Настройки» от этого не зависят и видны всегда.
 */
export function installRowVisible(): boolean {
  return !isStandalone() && !installed();
}

function isList(): boolean {
  const url = new URL(window.location.href);
  return url.pathname === "/" && !url.searchParams.has("session") && !url.searchParams.has("new");
}

/** Браузер телефона: подсказка установки зависит от него (DEF-261: Яндекс ≠ Chrome;
 * D4, слово владельца 11.12: + Samsung Internet / Opera / Edge / Firefox).
 * «Прочие» остаётся запасным вариантом. */
// `yandex-inapp` — встроенный браузер приложения Яндекса (ru.yandex.searchplugin, замер 13.12.2026):
// НЕ Яндекс Браузер. Рабочее имя; финальное слово/ветка — по вердикту владельца (капитан).
export type BrowserKind =
  | "yandex"
  | "yandex-inapp"
  | "samsung"
  | "opera"
  | "edge"
  | "firefox"
  // DEF-266 (рекомендация A, слово владельца 12.12): китайские Chromium — до Chrome;
  // без GMS WebAPK не минтится, поэтому обещать установку как в Chrome нельзя.
  | "qq"
  | "uc"
  | "quark"
  | "baidu"
  | "huawei"
  | "xiaomi"
  | "via"
  | "360"
  | "sogou"
  | "chrome"
  | "other";

/** Бренды из `navigator.userAgentData` — второй признак браузера, когда UA сокращён (DEF-267). */
function brandNames(): string {
  const data = (
    navigator as Navigator & {
      userAgentData?: { brands?: ReadonlyArray<{ brand?: string }> };
    }
  ).userAgentData;
  if (!Array.isArray(data?.brands)) return "";
  return data.brands.map((item) => item.brand ?? "").join(" ");
}

export function browserKind(): BrowserKind {
  const ua = navigator.userAgent;
  const brands = brandNames();
  // Настоящий Яндекс Браузер (YaBrowser) — своя ветка; встроенный браузер приложения Яндекса
  // (searchplugin) НЕ содержит «YaBrowser» и распознаётся ниже отдельным kind (DEF-267).
  if (/YaBrowser/i.test(ua)) return "yandex";
  // DEF-267 (замер владельца 13.12.2026): «Яндекс» на Fold 3 — приложение ru.yandex.searchplugin
  // с встроенным браузером; его UA НЕ содержит «YaBrowser»: YaApp_Android/YaSearchBrowser/BroPP,
  // а бренд «Yandex» живёт в userAgentData.brands. Проверка Яндекса — ДО Chrome.
  if (/YaSearchBrowser|YaApp_Android|BroPP/i.test(ua) || /\bYandex\b/i.test(brands)) {
    return "yandex-inapp";
  }
  // Свои браузеры проверяются ДО Chrome: их UA содержит «Chrome».
  if (/SamsungBrowser/i.test(ua)) return "samsung";
  if (/OPR|Opera/i.test(ua)) return "opera";
  if (/EdgA|Edge/i.test(ua)) return "edge";
  if (/Firefox|FxiOS/i.test(ua)) return "firefox";
  // DEF-266: именованные китайские Chromium — ДО ветки Chrome (их UA содержит «Chrome»).
  if (/MQQBrowser|QQBrowser/i.test(ua)) return "qq";
  if (/UCBrowser|UCWEB/i.test(ua)) return "uc";
  if (/Quark\//i.test(ua)) return "quark";
  if (/baidubrowser|BIDUBrowser/i.test(ua)) return "baidu";
  if (/HuaweiBrowser/i.test(ua)) return "huawei";
  if (/MiuiBrowser|XiaoMi\//i.test(ua)) return "xiaomi";
  if (/Via\/\d/i.test(ua)) return "via";
  if (/QihooBrowser|360SE|QHBrowser/i.test(ua)) return "360";
  if (/SogouMobileBrowser|MetaSr|SogouSearch/i.test(ua)) return "sogou";
  if (/Chrome|Chromium|CriOS/i.test(ua)) {
    // Chrome — только когда UA-CH говорит именно «Google Chrome»: иначе это НЕИЗВЕСТНЫЙ
    // Chromium (WebView/китайский без опознанного маркера) → нейтральный fallback `other`,
    // без обещаний установки как в Chrome (DEF-266).
    if (/\bGoogle Chrome\b/i.test(brands)) return "chrome";
    return "other";
  }
  return "other";
}

/**
 * Подпись пункта меню «Установить приложение · …» — ФАКТИЧЕСКИЙ браузер (DEF-267).
 * Раньше здесь стоял один статичный ключ «браузер Chrome» — на Яндексе он и врал.
 */
const HINT_INSTALL_KEY = {
  yandex: "PhoneWebHintInstallYandex",
  // Вердикт владельца 13.12: встроенный браузер приложения Яндекс — своя подпись (он ≠ Яндекс Браузер).
  "yandex-inapp": "PhoneWebHintInstallYandexInapp",
  // DEF-266: подписи китайских браузеров (рекомендация A).
  qq: "PhoneWebHintInstallQq",
  uc: "PhoneWebHintInstallUc",
  quark: "PhoneWebHintInstallQuark",
  baidu: "PhoneWebHintInstallBaidu",
  huawei: "PhoneWebHintInstallHuawei",
  xiaomi: "PhoneWebHintInstallXiaomi",
  via: "PhoneWebHintInstallVia",
  "360": "PhoneWebHintInstall360",
  sogou: "PhoneWebHintInstallSogou",
  samsung: "PhoneWebHintInstallSamsung",
  opera: "PhoneWebHintInstallOpera",
  edge: "PhoneWebHintInstallEdge",
  firefox: "PhoneWebHintInstallFirefox",
  chrome: "PhoneWebHintInstallChrome",
  other: "PhoneWebHintInstallOther",
} as const;

export function installHintKey(kind: BrowserKind = browserKind()): WordKey {
  return HINT_INSTALL_KEY[kind];
}

const NOTE_KEY = {
  yandex: "PhoneInstallWizYandexNote",
  // Вердикт владельца 13.12: встроенный браузер приложения Яндекс не ставит приложения —
  // честные слова без имён Chrome/Yandex (Z7, t35): открыть панель в обычном браузере телефона.
  "yandex-inapp": "PhoneInstallWizYandexInappNote",
  // DEF-266: честные подсказки китайских Chromium — «ярлык/окно браузера», без обещания WebAPK.
  qq: "PhoneInstallWizQqNote",
  uc: "PhoneInstallWizUcNote",
  quark: "PhoneInstallWizQuarkNote",
  baidu: "PhoneInstallWizBaiduNote",
  huawei: "PhoneInstallWizHuaweiNote",
  xiaomi: "PhoneInstallWizXiaomiNote",
  via: "PhoneInstallWizViaNote",
  "360": "PhoneInstallWiz360Note",
  sogou: "PhoneInstallWizSogouNote",
  samsung: "PhoneInstallWizSamsungNote",
  opera: "PhoneInstallWizOperaNote",
  edge: "PhoneInstallWizEdgeNote",
  firefox: "PhoneInstallWizFirefoxNote",
  chrome: "PhoneInstallWizChromeNote",
  other: "PhoneInstallWizOtherNote",
} as const;

const NO_EVENT_KEY = {
  yandex: "PhoneInstallWizYandexNoEvent",
  // Вердикт владельца 13.12 (см. NOTE_KEY): свой честный no-event.
  "yandex-inapp": "PhoneInstallWizYandexInappNoEvent",
  // DEF-266: свои no-event для китайских Chromium.
  qq: "PhoneInstallWizQqNoEvent",
  uc: "PhoneInstallWizUcNoEvent",
  quark: "PhoneInstallWizQuarkNoEvent",
  baidu: "PhoneInstallWizBaiduNoEvent",
  huawei: "PhoneInstallWizHuaweiNoEvent",
  xiaomi: "PhoneInstallWizXiaomiNoEvent",
  via: "PhoneInstallWizViaNoEvent",
  "360": "PhoneInstallWiz360NoEvent",
  sogou: "PhoneInstallWizSogouNoEvent",
  samsung: "PhoneInstallWizSamsungNoEvent",
  opera: "PhoneInstallWizOperaNoEvent",
  edge: "PhoneInstallWizEdgeNoEvent",
  firefox: "PhoneInstallWizFirefoxNoEvent",
  chrome: "PhoneInstallWizNoEventBody",
  other: "PhoneInstallWizOtherNoEvent",
} as const;

function installNoteKey() {
  return NOTE_KEY[browserKind()];
}

function noEventKey() {
  return NO_EVENT_KEY[browserKind()];
}

type CertState = "idle" | "checking" | "trusted" | "fail";

export function InstallSheet({ t, authed }: { t: T; authed: boolean }) {
  const [visible, setVisible] = useState(
    () => new URLSearchParams(window.location.search).get("install") === "1",
  );
  const [step, setStep] = useState(1);
  const [cert, setCert] = useState<CertState>("idle");
  const [checkNonce, setCheckNonce] = useState(0);
  const [promptFail, setPromptFail] = useState(false);
  const [dismissed, setDismissed] = useState(false);
  const [manual, setManual] = useState(false);
  const [, bump] = useState(0);
  const fromRef = useRef<HTMLElement | null>(null);
  const dialogRef = useRef<HTMLDivElement | null>(null);

  // Живая eligibility (причина 2): пересчитывается каждый рендер, не застывает.
  const eligible =
    authed &&
    isList() &&
    !isStandalone() &&
    (navigator.webdriver !== true ||
      new URLSearchParams(window.location.search).get("install") === "1");

  const open = (reset: boolean) => {
    fromRef.current = document.activeElement as HTMLElement | null;
    if (reset) {
      setStep(1);
      setCert("idle");
      setPromptFail(false);
      setDismissed(false);
      setManual(false);
    }
    setVisible(true);
  };

  // Автопоказ по D1 (уточнён DEF-268, слово владельца 13.12): на первом eligible-рендере
  // (после сопряжения) мастер показывается НЕЗАВИСИМО от beforeinstallprompt — Яндекс и другие
  // браузеры bip не шлют, а инструкция нужна именно им. Пауза/установка по-прежнему сильнее.
  const prevEligible = useRef(false);
  useEffect(() => {
    if (eligible && !prevEligible.current) {
      if (!snoozed() && !installed()) open(true);
    }
    prevEligible.current = eligible;
  }, [eligible]);

  // Пункт меню «Установить приложение» (dsh-install) открывает мастер сразу,
  // в том числе сразу после первого сопряжения (причина 2). Новый bip
  // (dsh-install-available) показывает мастер снова, если нет паузы/установки (D1);
  // appinstalled (установка в том числе через меню браузера) гасит автопоказ навсегда.
  useEffect(() => {
    const onOpen = () => {
      // DEF-287: установленному приложению мастер установки не нужен — из меню он не открывается
      // (строки в меню тоже нет); явный `?install=1` остаётся отладочным путём макета.
      if (isStandalone()) return;
      open(true);
    };
    const onAvail = () => {
      bump((n) => n + 1);
      if (eligible && !visible && installAvailable() && !snoozed() && !installed()) open(true);
    };
    const onInstalled = () => writeStamp(INSTALLED_KEY, Date.now());
    window.addEventListener("dsh-install", onOpen);
    window.addEventListener("dsh-install-available", onAvail);
    window.addEventListener("appinstalled", onInstalled);
    return () => {
      window.removeEventListener("dsh-install", onOpen);
      window.removeEventListener("dsh-install-available", onAvail);
      window.removeEventListener("appinstalled", onInstalled);
    };
  }, [eligible, visible]);

  // Сторож сертификата (t18): лёгкий HTTPS-запрос к панели; три состояния.
  useEffect(() => {
    if (!visible || step !== 1) return;
    let cancelled = false;
    setCert("checking");
    const started = Date.now();
    const probe = fetch("/setup/ping", { cache: "no-store" })
      .then((r) => r.ok || r.status === 204)
      .catch(() => false);
    void probe.then(async (ok) => {
      const wait = Math.max(0, 3000 - (Date.now() - started));
      await new Promise((r) => setTimeout(r, wait));
      if (cancelled) return;
      if (ok) {
        setCert("trusted");
        await new Promise((r) => setTimeout(r, 1000));
        if (!cancelled) setStep(2);
      } else {
        setCert("fail");
      }
    });
    return () => {
      cancelled = true;
    };
    // cert НЕ в deps: смена idle→checking не должна отменять свою же пробу.
  }, [visible, step, checkNonce]);

  // Фокус-ловушка / Esc / возврат фокуса — механика Sheet.tsx.
  useEffect(() => {
    if (!visible) return;
    window.requestAnimationFrame(() => {
      dialogRef.current?.querySelector<HTMLElement>(FOCUSABLE)?.focus();
    });
    const onKey = (event: KeyboardEvent) => {
      if (event.key === "Escape") {
        event.preventDefault();
        event.stopPropagation();
        writeStamp(SNOOZE_KEY, Date.now() + SNOOZE_MS); // Esc — «не сейчас»: пауза 7 дней (D1)
        setVisible(false);
        return;
      }
      if (event.key !== "Tab") return;
      const node = dialogRef.current;
      if (node === null) return;
      const items = [...node.querySelectorAll<HTMLElement>(FOCUSABLE)].filter(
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
    return () => {
      window.removeEventListener("keydown", onKey, true);
      focusBack(fromRef.current);
    };
  }, [visible]);

  if (!eligible || !visible) return null;

  // «Позже»/назад шага 1 (и scrim на шаге 1) — пауза 7 дней (D1); закрытие с шагов 2/3
  // паузу не ставит: браузер всё ещё предлагает установку, приглашение повторится.
  const close = () => {
    if (step === 1) writeStamp(SNOOZE_KEY, Date.now() + SNOOZE_MS);
    setVisible(false);
  };
  const addr = window.location.host;

  const runInstall = async () => {
    const event = capturedInstall();
    if (event === null || !event.prompt) {
      setManual(true);
      return;
    }
    try {
      await event.prompt();
      const choice = await event.userChoice;
      if (choice?.outcome === "accepted") {
        markInstallSpent();
        writeStamp(INSTALLED_KEY, Date.now()); // принятая установка — автопоказа больше нет (D1)
        setStep(3);
      } else {
        setDismissed(true);
      }
    } catch {
      // Причина 4: отказ prompt() — словами, НЕ краш всего приложения.
      markInstallSpent();
      setPromptFail(true);
    }
  };

  const status =
    step === 1
      ? t("PhoneInstallWizStep1")
      : step === 2
        ? t("PhoneInstallWizStep2")
        : t("PhoneInstallWizStep3");

  const indicator = (
    <div className="dp-wiz-steps" aria-label={t("PhoneInstallWizStepsAria")}>
      {[1, 2, 3].map((n) => (
        <span key={n} className="dp-wiz-steps-item">
          {n > 1 ? <span className="dp-wiz-steps-line" aria-hidden="true" /> : null}
          <span
            className={
              n < step
                ? "dp-wiz-step dp-wiz-step--done"
                : n === step
                  ? "dp-wiz-step dp-wiz-step--on"
                  : "dp-wiz-step"
            }
          >
            <span className="dp-wiz-step-n">{n < step ? "✓" : n}</span>
            <span
              className={n === step ? "dp-wiz-step-name dp-wiz-step-name--on" : "dp-wiz-step-name"}
            >
              {n === 1
                ? t("PhoneInstallWizName1")
                : n === 2
                  ? t("PhoneInstallWizName2")
                  : t("PhoneInstallWizName3")}
            </span>
          </span>
        </span>
      ))}
    </div>
  );

  const banner =
    step === 1 ? (
      <div className="dp-wiz-banner dp-wiz-banner--off" role="status">
        <IconShield className="ico--sm" />
        <span>{t("PhoneInstallWizBannerUnverified")}</span>
      </div>
    ) : step === 2 ? (
      <div className="dp-wiz-banner dp-wiz-banner--on" role="status">
        <IconCheck className="ico--sm" />
        <span>{t("PhoneInstallWizBannerCert")}</span>
      </div>
    ) : (
      <div className="dp-wiz-banner dp-wiz-banner--on" role="status">
        <IconCheck className="ico--sm" />
        <span>{t("PhoneInstallWizBannerDone")}</span>
      </div>
    );

  return createPortal(
    <div className="dp-wiz-root">
      <div className="dp-wiz-scrim" aria-hidden="true" onClick={close} />
      <div
        className="dp-wiz"
        role="dialog"
        aria-modal="true"
        aria-labelledby="dp-wiz-title"
        ref={dialogRef}
      >
        <header className="dp-wiz-hdr">
          {step === 1 ? (
            <button
              type="button"
              className="dp-wiz-back"
              aria-label={t("PhoneInstallWizBackLater")}
              onClick={close}
            >
              <IconBack />
            </button>
          ) : step === 2 ? (
            <button
              type="button"
              className="dp-wiz-back"
              aria-label={t("PhoneInstallWizBackCert")}
              onClick={() => setStep(1)}
            >
              <IconBack />
            </button>
          ) : null}
          <div className="dp-wiz-hdr-titles">
            <h1 className="dp-wiz-title" id="dp-wiz-title">
              {t("PhoneInstallWizTitle")}
            </h1>
            <p className="dp-wiz-status">{status}</p>
          </div>
        </header>
        {indicator}
        {banner}
        <div className="dp-wiz-body">
          {step === 1 ? (
            <>
              <section className="dp-wiz-card">
                <h2 className="dp-wiz-card-title">{t("PhoneInstallWizCertTitle")}</h2>
                <p className="dp-wiz-card-text">{t("PhoneInstallWizCertBody")}</p>
                <div className="dp-wiz-kv">
                  <span>{t("PhoneInstallWizFile")}</span>
                  <span>dsh-panel-ca.crt</span>
                </div>
                <div className="dp-wiz-kv">
                  <span>{t("PhoneInstallWizAddr")}</span>
                  <span>{addr}</span>
                </div>
              </section>
              <section className="dp-wiz-card">
                <div className="dp-wiz-actions">
                  <a
                    className="dp-wiz-btn dp-wiz-btn--primary"
                    href="/setup/ca.crt"
                    download="dsh-panel-ca.crt"
                  >
                    <IconDownload className="ico--sm" />
                    {t("PhoneInstallWizDownload")}
                  </a>
                  <a className="dp-wiz-btn" href="/setup/ca.crt" target="_blank" rel="noopener">
                    <IconExternal className="ico--sm" />
                    {t("PhoneInstallWizOpenCert")}
                  </a>
                </div>
                <p className="dp-wiz-note">{t("PhoneInstallWizOpenNote")}</p>
              </section>
              <div className="dp-wiz-warn">
                <IconWarnTri className="ico--sm" />
                <span className="dp-wiz-warn-body">
                  <b>{t("PhoneInstallWizAndroidWarnTitle")}</b>
                  {t("PhoneInstallWizAndroidWarnBody")}
                </span>
              </div>
              <section className="dp-wiz-card">
                <h2 className="dp-wiz-card-title">{t("PhoneInstallWizCheckTitle")}</h2>
                {cert === "checking" ? (
                  <div className="dp-wiz-state">
                    <div className="dp-wiz-state-hdr">
                      <span className="dp-wiz-ring" aria-hidden="true" />
                      <div>
                        <p className="dp-wiz-state-title">{t("PhoneInstallWizChecking")}</p>
                        <p className="dp-wiz-state-sub">{t("PhoneInstallWizCheckingSub")}</p>
                      </div>
                    </div>
                    <div
                      className="dp-wiz-progress"
                      role="progressbar"
                      aria-label={t("PhoneInstallWizChecking")}
                    >
                      <span className="dp-wiz-progress-bar" />
                    </div>
                    <div className="dp-wiz-actions">
                      <button
                        type="button"
                        className="dp-wiz-btn dp-wiz-btn--primary dp-wiz-btn--block"
                        disabled
                      >
                        {t("PhoneInstallWizChecking")}
                      </button>
                    </div>
                  </div>
                ) : cert === "trusted" ? (
                  <div className="dp-wiz-state">
                    <span className="dp-wiz-toast" role="status">
                      <IconCheck className="ico--sm" />
                      {t("PhoneInstallWizTrusted")}
                    </span>
                    <p className="dp-wiz-note">{t("PhoneInstallWizTrustedNote")}</p>
                    <div className="dp-wiz-actions">
                      <button
                        type="button"
                        className="dp-wiz-btn dp-wiz-btn--primary"
                        onClick={() => setStep(2)}
                      >
                        {t("PhoneInstallWizNext")}
                      </button>
                    </div>
                  </div>
                ) : cert === "fail" ? (
                  <div className="dp-wiz-state">
                    <div className="dp-wiz-warn">
                      <IconAlert className="ico--sm" />
                      <span className="dp-wiz-warn-body">
                        <b>{t("PhoneInstallWizFailTitle")}</b>
                        {t("PhoneInstallWizFailIntro")}
                      </span>
                    </div>
                    <ol className="dp-wiz-ol">
                      <li>{t("PhoneInstallWizFailReason1")}</li>
                      <li>{t("PhoneInstallWizFailReason2")}</li>
                      <li>{t("PhoneInstallWizFailReason3")}</li>
                      <li>{t("PhoneInstallWizFailReason4")}</li>
                    </ol>
                    <div className="dp-wiz-actions">
                      <button
                        type="button"
                        className="dp-wiz-btn dp-wiz-btn--primary"
                        onClick={() => setCheckNonce((n) => n + 1)}
                      >
                        {t("PhoneInstallWizRetry")}
                      </button>
                      <a className="dp-wiz-btn" href="#dp-wiz-fallback">
                        {t("PhoneInstallWizHowInstall")}
                      </a>
                      <a className="dp-wiz-btn" href={window.location.origin}>
                        {t("PhoneInstallWizOpenHttps")}
                      </a>
                    </div>
                    <p className="dp-wiz-note">{t("PhoneInstallWizHttpsNote")}</p>
                  </div>
                ) : (
                  <>
                    <button
                      type="button"
                      className="dp-wiz-btn dp-wiz-btn--primary dp-wiz-btn--block"
                      onClick={() => setCheckNonce((n) => n + 1)}
                    >
                      {t("PhoneInstallWizCheck")}
                    </button>
                    <p className="dp-wiz-note">{t("PhoneInstallWizCheckNote")}</p>
                  </>
                )}
              </section>
              <section className="dp-wiz-card" id="dp-wiz-fallback">
                <h2 className="dp-wiz-card-title dp-wiz-card-title--small">
                  {t("PhoneInstallWizFallbackTitle")}
                </h2>
                <ol className="dp-wiz-ol">
                  <li>{t("PhoneInstallWizFallback1")}</li>
                  <li>{t("PhoneInstallWizFallback2")}</li>
                  <li>{t("PhoneInstallWizFallback3")}</li>
                  <li>{t("PhoneInstallWizFallback4")}</li>
                  <li>{t("PhoneInstallWizFallback5")}</li>
                </ol>
                <p className="dp-wiz-note">{t("PhoneInstallWizFallbackNote")}</p>
              </section>
              <p className="dp-wiz-note dp-wiz-note--pad">{t("PhoneInstallWizOnceNote")}</p>
            </>
          ) : step === 2 ? (
            <>
              <section className="dp-wiz-card">
                <h2 className="dp-wiz-card-title">{t("PhoneInstallWizAppTitle")}</h2>
                <p className="dp-wiz-card-text">{t("PhoneInstallWizAppBody")}</p>
                <button
                  type="button"
                  className="dp-wiz-btn dp-wiz-btn--primary dp-wiz-btn--block"
                  onClick={() => void runInstall()}
                >
                  <IconPhone className="ico--sm" />
                  {installAvailable()
                    ? t("PhoneInstallWizInstall")
                    : t("PhoneInstallWizHowInstall")}
                </button>
                <p className="dp-wiz-note">{t(installNoteKey())}</p>
                {manual && !installAvailable() ? (
                  <div className="dp-wiz-warn dp-wiz-warn--good" role="status">
                    <IconAlert className="ico--sm" />
                    <span className="dp-wiz-warn-body">
                      <b>{t("PhoneInstallWizNoEventTitle")}</b>
                      {t(noEventKey())}
                    </span>
                  </div>
                ) : null}
                {promptFail ? (
                  <div className="dp-wiz-warn" role="alert">
                    <IconAlert className="ico--sm" />
                    <span className="dp-wiz-warn-body">
                      <b>{t("PhoneInstallWizPromptFailTitle")}</b>
                      {t("PhoneInstallWizPromptFailBody")}
                    </span>
                  </div>
                ) : null}
                {dismissed && !promptFail ? (
                  <p className="dp-wiz-note" role="status">
                    {t(installNoteKey())}
                  </p>
                ) : null}
              </section>
              <div className="dp-wiz-warn">
                <IconAlert className="ico--sm" />
                <span className="dp-wiz-warn-body">
                  <b>{t("PhoneInstallWizStandaloneWarnTitle")}</b>
                  {t("PhoneInstallWizStandaloneWarnBody")}
                </span>
              </div>
              <p className="dp-wiz-note dp-wiz-note--pad">{t("PhoneInstallWizShortcutWarn")}</p>
              <section className="dp-wiz-card">
                <h2 className="dp-wiz-card-title dp-wiz-card-title--small">
                  {t("PhoneInstallWizAfterTitle")}
                </h2>
                <div className="dp-wiz-kv">
                  <span>{t("PhoneInstallWizKvIcon")}</span>
                  <span>{t("PhoneInstallWizKvIconV")}</span>
                </div>
                <div className="dp-wiz-kv">
                  <span>{t("PhoneInstallWizKvLaunch")}</span>
                  <span>{t("PhoneInstallWizKvLaunchV")}</span>
                </div>
                <div className="dp-wiz-kv">
                  <span>{t("PhoneInstallWizKvOffline")}</span>
                  <span>{t("PhoneInstallWizKvOfflineV")}</span>
                </div>
                <p className="dp-wiz-note">{t("PhoneInstallWizCacheNote")}</p>
              </section>
              <div className="dp-wiz-actions dp-wiz-actions--pad">
                <button
                  type="button"
                  className="dp-wiz-btn dp-wiz-btn--block"
                  onClick={() => setStep(3)}
                >
                  {t("PhoneInstallWizDone")}
                </button>
              </div>
            </>
          ) : (
            <>
              <section className="dp-wiz-card dp-wiz-card--center">
                <IconCircleCheck className="dp-wiz-done-ico" />
                <h2 className="dp-wiz-card-title">{t("PhoneInstallWizDoneTitle")}</h2>
                <p className="dp-wiz-card-text">{t("PhoneInstallWizDoneBody")}</p>
              </section>
              <section className="dp-wiz-card">
                <div className="dp-wiz-kv">
                  <span>{t("PhoneInstallWizKvApp")}</span>
                  <span>{t("PhoneInstallWizKvAppV")}</span>
                </div>
                <div className="dp-wiz-kv">
                  <span>{t("PhoneInstallWizAddr")}</span>
                  <span>{addr}</span>
                </div>
                <div className="dp-wiz-kv">
                  <span>{t("PhoneInstallWizKvCache")}</span>
                  <span>{t("PhoneInstallWizKvCacheV")}</span>
                </div>
                <div className="dp-wiz-kv">
                  <span>{t("PhoneInstallWizKvClear")}</span>
                  <span>{t("PhoneInstallWizKvClearV")}</span>
                </div>
              </section>
              <div className="dp-wiz-actions dp-wiz-actions--pad dp-wiz-actions--col">
                <button
                  type="button"
                  className="dp-wiz-btn dp-wiz-btn--primary dp-wiz-btn--block"
                  onClick={close}
                >
                  {t("PhoneInstallWizOpenSessions")}
                </button>
                <button
                  type="button"
                  className="dp-wiz-btn dp-wiz-btn--block"
                  onClick={() => setStep(2)}
                >
                  {t("PhoneInstallWizAgain")}
                </button>
              </div>
              <p className="dp-wiz-note dp-wiz-note--pad">{t("PhoneInstallWizOnceNote2")}</p>
            </>
          )}
        </div>
      </div>
    </div>,
    document.body,
  );
}
