using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DshPanel.Localization;
using DshPanel.Shell;

namespace DshPanel.Server;

/// <summary>
/// ПУЛЬТ S1+S2 ВНУТРИ EXE: оболочка, её ассеты и слова, которые она читает из `data-boot`.
///
/// **Почему внутри, а не файлами рядом.** Панель раздаётся ОДНИМ exe (так же, как словари и значок):
/// файл, который может потеряться или не уехать в архив, для интерфейса не годится. Поэтому
/// `src\web` собирается в `src\DshPanel\WebAssets`, а проект кладёт его в ресурсы сборки
/// (`EmbeddedResource` в `DshPanel.csproj`), и имена ресурсов заданы ЯВНО (`LogicalName`): имя,
/// собранное из пути точками, ломается от переименования папки, а опечатка в нём ищется прогоном.
///
/// **Что здесь есть и чего нет:**
/// * <see cref="Shell"/> — оболочка с подставленными словами, языком и `data-boot` (JSON, экранированный
///   как значение атрибута);
/// * <see cref="Asset"/> — ОДИН файл ассетов по имени из <c>assets.json</c> (никакого обхода каталога:
///   имя сравнивается с именами ресурсов один в один);
/// * <see cref="Csp"/> — политика новой поверхности. `style-src` без `unsafe-inline`: полу
///   (Semi) не нужны ни `<style>`-вставки, ни `style=`-атрибуты от нас — проверено чтением
///   собранного бандла (ни `createElement("style")`, ни `insertRule`); если живой прогон скажет иное,
///   это будет НАЗВАННЫМ отступлением, а не «политику ослабили на всякий случай».
///
/// ⚠️ **Никаких внешних ресурсов.** В бандле нет сетевых адресов (проверка прогоном), шрифты и
/// картинки — `data:` внутри CSS; поэтому `default-src 'none'` и `img-src/font-src 'self' data:`.
/// </summary>
public static class PhoneWeb
{
    /// <summary>Ресурс оболочки (имя задано в csproj через `LogicalName`).</summary>
    public const string ShellResource = "DshPanel.WebAssets.shell.html";

    /// <summary>Ресурс карты ассетов (её пишет сборка веба: `js`, `css`, `placeholders`).</summary>
    public const string MapResource = "DshPanel.WebAssets.assets.json";

    /// <summary>Ресурс service worker (корневой `/sw.js`, имя задано в csproj).</summary>
    public const string SwResource = "DshPanel.WebAssets.sw.js";

    /// <summary>Начало имён ресурсов ассетов: `DshPanel.WebAssets.assets.<файл>`.</summary>
    public const string AssetResourcePrefix = "DshPanel.WebAssets.assets.";

    /// <summary>Адрес, по которому телефон получает файл ассетов.</summary>
    public const string AssetPath = "/assets/";

    /// <summary>Сколько живёт ассет в кэше телефона: имя файла содержит хеш, значит содержимое не меняется.</summary>
    public const string AssetCache = "public, max-age=31536000, immutable";

    /// <summary>
    /// МАНИФЕСТ — СВЕЖИЙ КАЖДЫЙ РАЗ (DEF-283): Chrome минтит WebAPK из кэш-копии манифеста,
    /// и годовой `immutable` держал старый `theme_color` (синюю полосу) даже после переустановки.
    /// `no-store` — единственный заголовок, который не даёт клиенту переиспользовать копию вовсе.
    /// </summary>
    public const string ManifestCache = "no-store";

    /// <summary>
    /// ОБОЛОЧКА И HTML-ДОКУМЕНТЫ — `no-cache`: браузер обязан спросить сервер, иначе после
    /// обновления панели живёт старый документ (условный запрос дешевле, чем старый экран).
    /// </summary>
    public const string DocumentCache = "no-cache";

    /// <summary>
    /// ПОЛИТИКА КЭША ПО ТИПУ РЕСУРСА (DEF-283). Контент-адресные файлы (js/css/иконки/шрифты)
    /// остаются `immutable`; манифест — `no-store`; html-документы (в т.ч. offline) — `no-cache`.
    /// </summary>
    public static string CacheControlForAsset(string name) =>
        Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".webmanifest" => ManifestCache,
            ".html" => DocumentCache,
            _ => AssetCache,
        };

    /// <summary>
    /// ПОЛИТИКА НОВОЙ ПОВЕРХНОСТИ. `frame-ancestors 'none'` здесь тоже: оболочку нельзя вставлять
    /// в чужую рамку так же, как и остальные ответы калитки.
    /// </summary>
    public const string Csp =
        "default-src 'none'; "
        + "script-src 'self'; "
        + "style-src 'self'; "
        + "img-src 'self' data: blob:; "
        + "font-src 'self' data:; "
        + "connect-src 'self'; "
        + "manifest-src 'self'; "
        + "base-uri 'none'; "
        + "form-action 'self'; "
        + "frame-ancestors 'none'";

    /// <summary>
    /// КЛЮЧИ СЛОВ, КОТОРЫЕ ЗОВЁТ ПУЛЬТ (число НЕ пишем: оно врало — список рос, а счёт нет).
    /// Список ОДИН на калитку и сверяется проверкой с
    /// `src\web\src\i18n.ts` (там он же для TypeScript): разойдись они — экран покажет имя ключа,
    /// и это ловится прогоном, а не глазами.
    ///
    /// ⚠️ Каждое имя стоит здесь как `nameof(PanelStrings.X)`: это и есть место вызова для
    /// `SourceStringsTests` (строка, которую не зовёт ни один продуктовый файл, — мёртвая).
    /// </summary>
    public static IReadOnlyList<string> Keys { get; } = new[]
    {
        nameof(PanelStrings.PhoneWebListTitle),
        nameof(PanelStrings.PhoneWebListCountFormat),
        nameof(PanelStrings.PhoneWebListShownFormat),
        nameof(PanelStrings.PhoneWebListEmptyTitle),
        nameof(PanelStrings.PhoneWebListEmpty),
        nameof(PanelStrings.PhoneWebStateWaiting),
        nameof(PanelStrings.PhoneWebStateRunning),
        nameof(PanelStrings.PhoneWebStateDone),
        nameof(PanelStrings.PhoneWebStateBlank),
        nameof(PanelStrings.PhoneWebStateUnknown),
        nameof(PanelStrings.PhoneWebUntitled),
        nameof(PanelStrings.PhoneWebInboxFormat),
        nameof(PanelStrings.PhoneWebStatsFormat),
        nameof(PanelStrings.PhoneWebBackToList),
        nameof(PanelStrings.PhoneWebRefresh),
        nameof(PanelStrings.PhoneWebSessionMissingTitle),
        nameof(PanelStrings.PhoneWebSessionMissing),
        nameof(PanelStrings.PhoneWebSessionEmptyTitle),
        nameof(PanelStrings.PhoneWebSessionEmpty),
        nameof(PanelStrings.PhoneWebLiveConnecting),
        nameof(PanelStrings.PhoneWebLiveLost),
        // S4a / D1: слово владельца «Переподключиться», панель «Ждут ответа» и её счёт.
        // Без этих четырёх имён в списке (и в трёх словарях) экран показал бы ИМЯ КЛЮЧА.
        nameof(PanelStrings.PhoneWebReconnect),
        nameof(PanelStrings.PhoneWebWaitingTitle),
        nameof(PanelStrings.PhoneWebWaitingEmpty),
        nameof(PanelStrings.PhoneWebWaitingCountFormat),
        // Хвост S4a (P2 §2): орган «к последнему сообщению» — имя при счёте 0 и имя со счётом.
        // Оба имени нужны экрану: видимого слова на кнопке нет, а цифра в значке — aria-hidden.
        nameof(PanelStrings.PhoneWebToLast),
        nameof(PanelStrings.PhoneWebToLastCountFormat),
        // Fix-заход 11.11.2026 (D1 §1, §9): ОДИН новый ключ — имя верхней кнопки пары
        // «вверх/вниз». Ключ без языка валит проверку, а без этого списка экран показал бы имя.
        nameof(PanelStrings.PhoneWebToTop),
        nameof(PanelStrings.PhoneWebShowEarlier),
        nameof(PanelStrings.PhoneWebOlderFailed),
        nameof(PanelStrings.PhoneWebTurnFormat),
        nameof(PanelStrings.PhoneWebTurnError),
        nameof(PanelStrings.PhoneWebToolRunningFormat),
        nameof(PanelStrings.PhoneWebToolDoneFormat),
        nameof(PanelStrings.PhoneWebToolFailedFormat),
        // DEF-276 (макет A, вердикт владельца 13.12): шапка хода со временем; C#-свойств не заводим
        // (это слова веба) — литералами, как подписи меню; паритет проверяет PhoneWebTests.
        "PhoneWebTurnSecondsFormat",
        "PhoneWebTurnMinutesFormat",
        "PhoneWebTurnCallsDone",
        "PhoneWebTurnCallsRunning",
        "PhoneWebTurnCallsFailed",
        "PhoneWebReasoning",
        // DEF-332 (27.12): ход-продолжение без шапки и пометка «начало не загружено» у синтетической
        // шапки обрезанного снимка. Слова веба — литералами, паритет проверяет PhoneWebTests.
        "PhoneWebTurnContinuation",
        "PhoneWebTurnPartial",
        nameof(PanelStrings.PhoneWebAttachmentNote),
        nameof(PanelStrings.PhoneWebQuestionElsewhere),
        nameof(PanelStrings.PhoneWebOpen),
        nameof(PanelStrings.PhoneWebFromSubagent),
        nameof(PanelStrings.PhoneWebAnswerSending),
        nameof(PanelStrings.PhoneWebNoScriptTitle),
        nameof(PanelStrings.PhoneWebNoScript),
        nameof(PanelStrings.PhoneWebBootFallback),
        nameof(PanelStrings.PhoneWebLoading),
        nameof(PanelStrings.PhoneWebCrash),
        "PhoneWebInstallApp",
        "PhoneWebSettings",
        "PhoneWebClearCache",
        "PhoneWebAbout",
        "PhoneWebPanelLater",
        "PhoneWebServer",
        "PhoneWebBalance",
        "PhoneWebPeaks",
        "PhoneWebTheme",
        "PhoneWebThemeSystem",
        "PhoneWebThemeLight",
        "PhoneWebThemeDark",
        "PhoneWebLanguage",
        "PhoneWebAboutBody",
        "PhoneWebCacheCleared",
        // DEF-272 (A2, вердикт владельца 13.12): настройки-шторка — числа кэша, исход очистки,
        // «о приложении» только в настройках. Порядок — как в i18n WORD_KEYS (паритет сверяет тест).
        "PhoneWebCacheSessions",
        "PhoneWebCacheMessages",
        "PhoneWebCacheSize",
        "PhoneWebCacheSizeMb",
        "PhoneWebCacheEmpty",
        "PhoneWebCacheClearing",
        "PhoneWebCacheClearedFormat",
        "PhoneWebCacheFailedTitle",
        "PhoneWebCacheFailedBody",
        "PhoneWebOfflineCache",
        "PhoneWebAppName",
        "PhoneWebAboutApp",
        "PhoneWebAboutVersion",
        "PhoneWebAboutBuild",
        "PhoneWebAboutAddress",
        "PhoneWebMenuHintSettings",
        "PhoneWebLangNote",
        // DEF-290 (слово владельца 13.12 ~22:43): подсказка рабочего переключателя языка.
        "PhoneWebLangHint",
        "PhoneWebLangRu",
        "PhoneWebLangEnglish",
        "PhoneWebLangChinese",
        // DEF-277: лимит кэша и состояние авто-очистки числом.
        "PhoneWebCacheLimit",
        "PhoneWebCacheLimitNote",
        "PhoneWebCacheLimitMb",
        "PhoneWebCacheLimitGb",
        "PhoneWebCacheAutoTitle",
        "PhoneWebCacheAutoFormat",
        "PhoneWebCacheLimitFailed",
        "PhoneWebOffline",
        "PhoneWebOfflineAtFormat",
        "PhoneWebRetry",
        "PhoneWebRefreshing",
        "PhoneWebRefreshed",
        "PhoneWebActionsOffline",
        "PhoneWebListNoteFormat",
        "PhoneWebStatePreparing",
        // DEF-267: подпись меню по ФАКТИЧЕСКОМУ браузеру (7 ключей вместо одной «браузер Chrome»).
        "PhoneWebHintInstallYandex",
        "PhoneWebHintInstallSamsung",
        "PhoneWebHintInstallOpera",
        "PhoneWebHintInstallEdge",
        "PhoneWebHintInstallFirefox",
        "PhoneWebHintInstallChrome",
        "PhoneWebHintInstallOther",
        // Вердикт владельца 13.12: встроенный браузер приложения Яндекс (≠ Яндекс Браузер).
        "PhoneWebHintInstallYandexInapp",
        // DEF-266: подписи китайских браузеров (рекомендация A; слова в словарях ×3).
        "PhoneWebHintInstallQq",
        "PhoneWebHintInstallUc",
        "PhoneWebHintInstallQuark",
        "PhoneWebHintInstallBaidu",
        "PhoneWebHintInstallHuawei",
        "PhoneWebHintInstallXiaomi",
        "PhoneWebHintInstallVia",
        "PhoneWebHintInstall360",
        "PhoneWebHintInstallSogou",
        "PhoneWebHintSettings",
        "PhoneWebHintCache",
        "PhoneWebHintAbout",
        "PhoneWebQuestionAgent",
        nameof(PanelStrings.PhoneWebMenu),
        nameof(PanelStrings.PhoneInstallWizTitle),
        nameof(PanelStrings.PhoneInstallWizStep1),
        nameof(PanelStrings.PhoneInstallWizStep2),
        nameof(PanelStrings.PhoneInstallWizStep3),
        nameof(PanelStrings.PhoneInstallWizStepsAria),
        nameof(PanelStrings.PhoneInstallWizName1),
        nameof(PanelStrings.PhoneInstallWizName2),
        nameof(PanelStrings.PhoneInstallWizName3),
        nameof(PanelStrings.PhoneInstallWizBannerUnverified),
        nameof(PanelStrings.PhoneInstallWizBannerCert),
        nameof(PanelStrings.PhoneInstallWizBannerDone),
        nameof(PanelStrings.PhoneInstallWizCertTitle),
        nameof(PanelStrings.PhoneInstallWizCertBody),
        nameof(PanelStrings.PhoneInstallWizFile),
        nameof(PanelStrings.PhoneInstallWizAddr),
        nameof(PanelStrings.PhoneInstallWizDownload),
        nameof(PanelStrings.PhoneInstallWizOpenCert),
        nameof(PanelStrings.PhoneInstallWizOpenNote),
        nameof(PanelStrings.PhoneInstallWizAndroidWarnTitle),
        nameof(PanelStrings.PhoneInstallWizAndroidWarnBody),
        nameof(PanelStrings.PhoneInstallWizCheckTitle),
        nameof(PanelStrings.PhoneInstallWizCheck),
        nameof(PanelStrings.PhoneInstallWizCheckNote),
        nameof(PanelStrings.PhoneInstallWizChecking),
        nameof(PanelStrings.PhoneInstallWizCheckingSub),
        nameof(PanelStrings.PhoneInstallWizTrusted),
        nameof(PanelStrings.PhoneInstallWizTrustedNote),
        nameof(PanelStrings.PhoneInstallWizNext),
        nameof(PanelStrings.PhoneInstallWizFailTitle),
        nameof(PanelStrings.PhoneInstallWizFailIntro),
        nameof(PanelStrings.PhoneInstallWizFailReason1),
        nameof(PanelStrings.PhoneInstallWizFailReason2),
        nameof(PanelStrings.PhoneInstallWizFailReason3),
        nameof(PanelStrings.PhoneInstallWizFailReason4),
        nameof(PanelStrings.PhoneInstallWizRetry),
        nameof(PanelStrings.PhoneInstallWizHowInstall),
        nameof(PanelStrings.PhoneInstallWizOpenHttps),
        nameof(PanelStrings.PhoneInstallWizHttpsNote),
        nameof(PanelStrings.PhoneInstallWizFallbackTitle),
        nameof(PanelStrings.PhoneInstallWizFallback1),
        nameof(PanelStrings.PhoneInstallWizFallback2),
        nameof(PanelStrings.PhoneInstallWizFallback3),
        nameof(PanelStrings.PhoneInstallWizFallback4),
        nameof(PanelStrings.PhoneInstallWizFallback5),
        nameof(PanelStrings.PhoneInstallWizFallbackNote),
        nameof(PanelStrings.PhoneInstallWizOnceNote),
        nameof(PanelStrings.PhoneInstallWizAppTitle),
        nameof(PanelStrings.PhoneInstallWizAppBody),
        nameof(PanelStrings.PhoneInstallWizInstall),
        nameof(PanelStrings.PhoneInstallWizChromeNote),
        nameof(PanelStrings.PhoneInstallWizStandaloneWarnTitle),
        nameof(PanelStrings.PhoneInstallWizStandaloneWarnBody),
        nameof(PanelStrings.PhoneInstallWizAfterTitle),
        nameof(PanelStrings.PhoneInstallWizKvIcon),
        nameof(PanelStrings.PhoneInstallWizKvIconV),
        nameof(PanelStrings.PhoneInstallWizKvLaunch),
        nameof(PanelStrings.PhoneInstallWizKvLaunchV),
        nameof(PanelStrings.PhoneInstallWizKvOffline),
        nameof(PanelStrings.PhoneInstallWizKvOfflineV),
        nameof(PanelStrings.PhoneInstallWizCacheNote),
        nameof(PanelStrings.PhoneInstallWizDone),
        nameof(PanelStrings.PhoneInstallWizDoneTitle),
        nameof(PanelStrings.PhoneInstallWizDoneBody),
        nameof(PanelStrings.PhoneInstallWizKvApp),
        nameof(PanelStrings.PhoneInstallWizKvAppV),
        nameof(PanelStrings.PhoneInstallWizKvCache),
        nameof(PanelStrings.PhoneInstallWizKvCacheV),
        nameof(PanelStrings.PhoneInstallWizKvClear),
        nameof(PanelStrings.PhoneInstallWizKvClearV),
        nameof(PanelStrings.PhoneInstallWizOpenSessions),
        nameof(PanelStrings.PhoneInstallWizAgain),
        nameof(PanelStrings.PhoneInstallWizOnceNote2),
        nameof(PanelStrings.PhoneInstallWizBackLater),
        nameof(PanelStrings.PhoneInstallWizBackCert),
        nameof(PanelStrings.PhoneInstallWizPromptFailTitle),
        nameof(PanelStrings.PhoneInstallWizPromptFailBody),
        nameof(PanelStrings.PhoneInstallWizNoEventTitle),
        nameof(PanelStrings.PhoneInstallWizNoEventBody),
        nameof(PanelStrings.PhoneInstallWizYandexNote),
        nameof(PanelStrings.PhoneInstallWizYandexInappNote),
        nameof(PanelStrings.PhoneInstallWizOtherNote),
        nameof(PanelStrings.PhoneInstallWizYandexNoEvent),
        nameof(PanelStrings.PhoneInstallWizYandexInappNoEvent),
        nameof(PanelStrings.PhoneInstallWizOtherNoEvent),
        // DEF-266: note + no-event китайских Chromium; C#-свойств не заводём (это слова веба) —
        // литералами, как подписи меню выше; паритет с i18n.ts проверяет PhoneWebTests.
        "PhoneInstallWizQqNote",
        "PhoneInstallWizQqNoEvent",
        "PhoneInstallWizUcNote",
        "PhoneInstallWizUcNoEvent",
        "PhoneInstallWizQuarkNote",
        "PhoneInstallWizQuarkNoEvent",
        "PhoneInstallWizBaiduNote",
        "PhoneInstallWizBaiduNoEvent",
        "PhoneInstallWizHuaweiNote",
        "PhoneInstallWizHuaweiNoEvent",
        "PhoneInstallWizXiaomiNote",
        "PhoneInstallWizXiaomiNoEvent",
        "PhoneInstallWizViaNote",
        "PhoneInstallWizViaNoEvent",
        "PhoneInstallWiz360Note",
        "PhoneInstallWiz360NoEvent",
        "PhoneInstallWizSogouNote",
        "PhoneInstallWizSogouNoEvent",
        nameof(PanelStrings.PhoneInstallWizSamsungNote),
        nameof(PanelStrings.PhoneInstallWizSamsungNoEvent),
        nameof(PanelStrings.PhoneInstallWizOperaNote),
        nameof(PanelStrings.PhoneInstallWizOperaNoEvent),
        nameof(PanelStrings.PhoneInstallWizEdgeNote),
        nameof(PanelStrings.PhoneInstallWizEdgeNoEvent),
        nameof(PanelStrings.PhoneInstallWizFirefoxNote),
        nameof(PanelStrings.PhoneInstallWizFirefoxNoEvent),
        nameof(PanelStrings.PhoneInstallWizShortcutWarn),
        nameof(PanelStrings.PhoneWebQuestionLater),
        nameof(PanelStrings.PhoneWebListUnreadable),
        nameof(PanelStrings.PhoneWebTooManyScreens),
        nameof(PanelStrings.PhoneWebSubagentRefused),
        nameof(PanelStrings.PhonePageCancelYes),
        nameof(PanelStrings.PhonePageCancelNo),
        nameof(PanelStrings.PhonePageTitle),
        nameof(PanelStrings.PhonePageIntro),
        nameof(PanelStrings.PhonePageCodeLabel),
        nameof(PanelStrings.PhonePageSubmit),
        nameof(PanelStrings.PhonePageError),
        nameof(PanelStrings.PhonePageDeviceFormat),
        nameof(PanelStrings.PhonePageDeviceFallback),
        nameof(PanelStrings.PhonePageQuestionTitle),
        nameof(PanelStrings.PhonePageProblemTitle),
        nameof(PanelStrings.PhonePageCheckButton),
        nameof(PanelStrings.PhonePageRepeatButton),
        nameof(PanelStrings.PhonePageCancelButton),
        nameof(PanelStrings.PhonePageCancelWarning),
        nameof(PanelStrings.PhonePageAnswerButton),
        // W10 (D11 §5.2, DEF-146): подпись главной кнопки, пока есть неотвеченные карточки, —
        // «Далее». Едет в `boot.words` тем же путём, что и «Ответить».
        nameof(PanelStrings.PhonePageNextButton),
        nameof(PanelStrings.PhonePageChooseAll),
        // «Вопрос {0} из {1}» — ключ уже печатала серверная страница; с S3e его показывает пейджер
        // карточки вопроса в React (`src\web\src\i18n.ts`), поэтому он обязан ехать в `boot.words`.
        nameof(PanelStrings.PhonePageQuestionCountFormat),
        nameof(PanelStrings.PhonePageOwnLabel),
        nameof(PanelStrings.PhonePageOwnPlaceholder),
        nameof(PanelStrings.PhonePageAnswered),
        nameof(PanelStrings.PhonePageTaken),
        nameof(PanelStrings.PhonePageCancelled),
        nameof(PanelStrings.PhonePageUnreadable),
        nameof(PanelStrings.PhonePageWaitingTitle),
        nameof(PanelStrings.PhonePageAnsweredNext),
        nameof(PanelStrings.PhonePageTakenNext),
        nameof(PanelStrings.PhonePageCancelledNext),
        nameof(PanelStrings.PhonePageAnswerFailedFormat),
        nameof(PanelStrings.PhonePageCancelFailedFormat),
        nameof(PanelStrings.PhoneGateQuestionNoAnswerFormat),
        nameof(PanelStrings.PhoneGateNoQuestion),
        nameof(PanelStrings.PhoneGateStaleQuestion),
        nameof(PanelStrings.PhoneGateAnswerNotTaken),
        nameof(PanelStrings.PhoneGateNoChannel),
        nameof(PanelStrings.PhonePageOwnLabelRequired),
        nameof(PanelStrings.PhoneWebTaskTitle),
        nameof(PanelStrings.PhoneWebTaskLabel),
        nameof(PanelStrings.PhoneWebTaskHint),
        nameof(PanelStrings.PhoneWebTaskCounterFormat),
        nameof(PanelStrings.PhoneWebTaskSend),
        nameof(PanelStrings.PhoneWebTaskNew),
        nameof(PanelStrings.PhoneWebTaskNewNote),
        nameof(PanelStrings.PhoneWebDraftRestored),
        nameof(PanelStrings.PhoneWebDraftDiscard),
        nameof(PanelStrings.PhoneWebDraftUnavailable),
        nameof(PanelStrings.PhoneWebQueueTitle),
        nameof(PanelStrings.PhoneWebQueueEmpty),
        nameof(PanelStrings.PhoneWebQueueMoreFormat),
        nameof(PanelStrings.PhoneWebQueueRemove),
        nameof(PanelStrings.PhoneWebQueueRemoveAsk),
        nameof(PanelStrings.PhoneWebQueueRemoveCost),
        nameof(PanelStrings.PhoneWebQueueKeep),
        nameof(PanelStrings.PhoneWebQueueRemoveYes),
        nameof(PanelStrings.PhoneWebPlacementQueued),
        nameof(PanelStrings.PhoneWebPlacementSteering),
        nameof(PanelStrings.PhoneWebStop),
        // DEF-275: PhoneWebStopWarning убран из слов веба — постоянной подсказки стопа нет.
        // S3: эти фразы печатает калитка, а пульт повторяет их, когда ответ пришёл без `message`
        // (обрыв, таймаут) — слова берутся из boot, поэтому ключи обязаны быть в списке.
        nameof(PanelStrings.PhoneQueueAlreadyGone),
        nameof(PanelStrings.PhoneQueueBusy),
        nameof(PanelStrings.PhoneQueueNoLive),
        nameof(PanelStrings.PhoneQueueRemoved),
        nameof(PanelStrings.PhoneQueueRemoveFailedFormat),
        nameof(PanelStrings.PhoneQueueUnreadable),
        nameof(PanelStrings.PhoneStopDone),
        nameof(PanelStrings.PhoneStopFailedFormat),
        nameof(PanelStrings.PhoneStopIdle),
        // DEF-274: PhoneTaskAccepted убран из слов веба (статус «Задача принята.» не печатается);
        // слово осталось в PanelStrings/словарях — им отвечает калитка в API.
        nameof(PanelStrings.PhoneTaskBusy),
        nameof(PanelStrings.PhoneTaskEmpty),
        nameof(PanelStrings.PhoneTaskNewAccepted),
        nameof(PanelStrings.PhoneTaskNewFailedFormat),
        nameof(PanelStrings.PhoneTaskNotTakenFormat),
        nameof(PanelStrings.PhoneTaskReasonNoConnection),
        nameof(PanelStrings.PhoneTaskTooLongFormat),
        // S3b: ФОТО И ВКЛИНИВАНИЕ — имена по `..\_team\s3b\w1-slova.md` ред. 3 (14 экранных и
        // 7 отказов двери: их печатает и пульт, и калитка — одна строка — одно место правды).
        // Журнальные ключи (`PhoneTaskImageLogFormat`, `PhoneImageLimitsFallbackLogFormat`) сюда НЕ идут:
        // их печатает только калитка, и паритет с `src\web\src\i18n.ts` (`PhoneWebTests`) требовал бы их и на телефоне.
        nameof(PanelStrings.PhoneWebPhotoAttach),
        // S3b-UI (t7, вид заморожен 14.11.2026): просмотр фото — закрыть, стрелки, счётчик;
        // лента композера — «до 5 фото» и слова предела. Перенесены СЮДА из `PendingS3bUi` вместе
        // с `i18n.ts` и пересборкой `WebAssets` — одним изменением, как того требует паритет.
        nameof(PanelStrings.PhoneWebPhotoClose),
        nameof(PanelStrings.PhoneWebPhotoPrev),
        nameof(PanelStrings.PhoneWebPhotoNext),
        nameof(PanelStrings.PhoneWebPhotoCounterFormat),
        nameof(PanelStrings.PhoneWebPhotoUpToFormat),
        nameof(PanelStrings.PhoneWebPhotoLimitFormat),
        nameof(PanelStrings.PhoneWebPhotoPreparing),
        nameof(PanelStrings.PhoneWebPhotoRemove),
        nameof(PanelStrings.PhoneWebPhotoUnreadable),
        // S3b-UI (t8, вид заморожен 14.11.2026): ФОТО В ЧАТЕ — имя группы 64 («{0} фото» для
        // читалки) и ДВА слова отказа двери чтения (они уже были в словарях с t5, и до сих пор их
        // звала только калитка — теперь их печатает и лента, значит они входят в слова пульта).
        nameof(PanelStrings.PhoneWebPhotoGroupFormat),
        nameof(PanelStrings.PhoneTaskAttachmentGone),
        nameof(PanelStrings.PhoneTaskAttachmentUnreadable),
        // S3b-UI (t9, вид заморожен): ОЧЕРЕДЬ — «Следующее», действия пункта, лист правки и слова
        // выхода из него без сохранения (t15). Перенесены из `PendingS3bUi` вместе с `i18n.ts`.
        nameof(PanelStrings.PhoneWebQueuePhoto),
        nameof(PanelStrings.PhoneWebQueueNext),
        nameof(PanelStrings.PhoneWebQueueChip),
        nameof(PanelStrings.PhoneWebQueueEdit),
        nameof(PanelStrings.PhoneWebQueueEditLabel),
        nameof(PanelStrings.PhoneWebQueueSave),
        // Волна долгов (26.12.2026, DEF-188): ожидание после «Сохранить» фото-пункта.
        // Слово зовёт только веб (t5), поэтому оно литералом — как слова кэша ниже, без члена PanelStrings.
        "PhoneWebQueueSaving",
        nameof(PanelStrings.PhoneWebQueueCancel),
        nameof(PanelStrings.PhoneQueueSaved),
        nameof(PanelStrings.PhoneQueueEditFailedFormat),
        nameof(PanelStrings.PhoneWebEditDiscardAsk),
        nameof(PanelStrings.PhoneWebEditDiscardYes),
        nameof(PanelStrings.PhoneWebPhotoSending),
        nameof(PanelStrings.PhoneWebSteer),
        nameof(PanelStrings.PhoneWebSteerNote),
        nameof(PanelStrings.PhoneTaskImageTooBigFormat),
        nameof(PanelStrings.PhoneTaskImageBadType),
        nameof(PanelStrings.PhoneTaskImageBusy),
        nameof(PanelStrings.PhoneTaskBadMode),
        nameof(PanelStrings.PhoneTaskModelNoImages),
        nameof(PanelStrings.PhoneTaskImageBodyTooBig),
        nameof(PanelStrings.PhoneTaskImageNotAccepted),

        // S6 (16.11.2026): ключи, которые зовёт пульт. Список ОБЯЗАН совпасть с литералами
        // `i18n.ts` (проверка `PhoneWebTests.Список_слов_пульта_совпадает_с_вебом`): разойдутся —
        // экран покажет имя ключа вместо слов, и этого не поймает ни `tsc`, ни сборка.
        // Отказы переименования (`PhoneRenameEmpty/TooLongFormat/FailedFormat`) здесь потому, что
        // телефон печатает их САМ: пустое и длинное имя он ловит до отправки, а фразу обрыва
        // собирает из существующей причины. Отказы, приходящие значением `message`, здесь НЕ нужны:
        // их печатает калитка, и лишней поверхности не заводим (`t2` §3).
        nameof(PanelStrings.PhoneWebGroupUngrouped),
        nameof(PanelStrings.PhoneWebGroupStateWaiting),
        nameof(PanelStrings.PhoneWebGroupStateRunning),
        nameof(PanelStrings.PhoneWebGroupStateDone),
        nameof(PanelStrings.PhoneWebGroupQueuedHiddenFormat),
        nameof(PanelStrings.PhoneWebWorkspacesTitle),
        nameof(PanelStrings.PhoneWebWorkspacesEmptyTitle),
        nameof(PanelStrings.PhoneWebWorkspacesEmpty),
        nameof(PanelStrings.PhoneWebRename),
        nameof(PanelStrings.PhoneWebRenameSession),
        nameof(PanelStrings.PhoneWebRenameWorkspace),
        nameof(PanelStrings.PhoneWebRenameLabel),
        nameof(PanelStrings.PhoneWebRenameLimitHintFormat),
        nameof(PanelStrings.PhoneWebRenameCounterFormat),
        nameof(PanelStrings.PhoneWebRenameSave),
        nameof(PanelStrings.PhoneWebRenameCancel),
        nameof(PanelStrings.PhoneWebRenameCutFormat),
        nameof(PanelStrings.PhoneWebWorkspaceActionsFormat),
        nameof(PanelStrings.PhoneWebTaskSpaceLabel),
        nameof(PanelStrings.PhoneWebWorkspaceDefault),
        nameof(PanelStrings.PhoneWebWorkspaceNew),
        nameof(PanelStrings.PhoneTaskWorkspaceRequired),
        nameof(PanelStrings.PhoneRenameEmpty),
        nameof(PanelStrings.PhoneRenameTooLongFormat),
        nameof(PanelStrings.PhoneRenameFailedFormat),

        // DEF-202 (18.11.2026): слова значка-органа у блока кода — доступное имя и объявление для
        // читалки. Значок БЕЗ подписи (названное отступление №40), поэтому имён у него ровно два,
        // и оба печатает ЭКРАН: калитка о копировании не говорит ничего.
        nameof(PanelStrings.PhoneWebCopyLabel),
        nameof(PanelStrings.PhoneWebCopied),
        // Волна 8 (трек B): long-press меню — «Копировать текст» (клипборд API), имена меню
        // сообщения/задачи и тост отказа буфера. Все четыре слова печатает только экран.
        nameof(PanelStrings.PhoneWebCopyText),
        nameof(PanelStrings.PhoneWebCopyFailed),
        nameof(PanelStrings.PhoneWebMessageActions),
        nameof(PanelStrings.PhoneWebTaskActions),

        // Волна 2 (редизайн ядра): связь с ПК, разделитель дня, срок вопроса в свёрнутой карточке.
        nameof(PanelStrings.PhoneWebConnectionTitle),
        nameof(PanelStrings.PhoneWebConnectionOn),
        nameof(PanelStrings.PhoneWebConnectionBody),
        // DEF-309 (волна 7): слова живого значка связи (по состоянию).
        nameof(PanelStrings.PhoneWebConnOnlineTitle),
        nameof(PanelStrings.PhoneWebConnOnlineBody),
        nameof(PanelStrings.PhoneWebConnLostTitle),
        nameof(PanelStrings.PhoneWebConnLostBody),
        nameof(PanelStrings.PhoneWebConnOfflineTitle),
        nameof(PanelStrings.PhoneWebConnOfflineBody),
        nameof(PanelStrings.PhoneWebConnProbingTitle),
        nameof(PanelStrings.PhoneWebConnProbingBody),
        nameof(PanelStrings.PhoneWebConnLastReply),
        nameof(PanelStrings.PhoneWebConnJustNow),
        nameof(PanelStrings.PhoneWebConnLastConnected),
        // DEF-309 (часть 2): слова офлайн-очереди.
        nameof(PanelStrings.PhoneWebOfflineQueueCountFormat),
        nameof(PanelStrings.PhoneWebOfflineQueueSend),
        nameof(PanelStrings.PhoneWebOfflineQueueView),
        nameof(PanelStrings.PhoneWebOfflineQueueDismiss),
        nameof(PanelStrings.PhoneWebClose),
        nameof(PanelStrings.PhoneWebDayToday),
        nameof(PanelStrings.PhoneWebDayYesterday),
        nameof(PanelStrings.PhoneWebQuestionWaitFormat),

        // ВОЛНА 8 (6.1): swipe-строка архива + undo и меню строки. Список ОБЯЗАН совпасть с `i18n.ts`
        // (PhoneWebTests.Список_слов_пульта_совпадает_с_вебом) — имена ниже добавлены в оба места.
        nameof(PanelStrings.PhoneWebArchiveAction),
        nameof(PanelStrings.PhoneWebArchive),
        nameof(PanelStrings.PhoneWebArchiveLabelFormat),
        nameof(PanelStrings.PhoneWebArchived),
        nameof(PanelStrings.PhoneWebArchiveUndo),
        nameof(PanelStrings.PhoneWebArchiveFailedFormat),
        nameof(PanelStrings.PhoneWebUnarchiveFailedFormat),
        nameof(PanelStrings.PhoneWebSessionActions),

        // ⚠️ Слова `PhoneTaskNewNotTakenFormat` здесь НЕТ и быть не должно: его печатает КАЛИТКА
        // значением `message`, а список пульта — только то, что зовёт экран (паритет с `i18n.ts`).

    };

    private static readonly Lazy<string?> ShellTemplate = new(ReadText(ShellResource));

    private static readonly Lazy<AssetMap> Assets = new(ReadMap);

    /// <summary>КАРТА АССЕТОВ (`js`, `css` из `assets.json`) — ею проверяется, что сборка веба доехала.</summary>
    public static AssetMap Map => Assets.Value;

    /// <summary>Оболочка пульта: язык телефона, вход и `data-boot` со словами.</summary>
    public sealed record AssetMap(string Js, string Css, string Manifest = "");

    /// <summary>ЧТО ВИДИТ ТЕЛЕФОН: HTML оболочки. `null` — ресурс оболочки не вложился (сборка неполна).</summary>
    public static string? Shell(string language, bool authed, string device)
    {
        var template = ShellTemplate.Value;

        if (template is null) return null;

        var map = Assets.Value;

        return template
            .Replace("__LANG__", Html(language), StringComparison.Ordinal)
            .Replace("__TITLE__", Html(Loc.TIn(language, nameof(PanelStrings.PhonePageTitle))), StringComparison.Ordinal)
            .Replace("__BOOT__", Html(Boot(language, authed, device)), StringComparison.Ordinal)
            .Replace("__LOADING__", Html(Loc.TIn(language, nameof(PanelStrings.PhoneWebLoading))), StringComparison.Ordinal)
            .Replace(
                "__BOOT_FALLBACK__",
                Html(Loc.TIn(language, nameof(PanelStrings.PhoneWebBootFallback))),
                StringComparison.Ordinal)
            .Replace(
                "__NOSCRIPT_TITLE__",
                Html(Loc.TIn(language, nameof(PanelStrings.PhoneWebNoScriptTitle))),
                StringComparison.Ordinal)
            .Replace(
                "__NOSCRIPT_TEXT__",
                Html(Loc.TIn(language, nameof(PanelStrings.PhoneWebNoScript))),
                StringComparison.Ordinal)
            .Replace("__JS__", Html(map.Js), StringComparison.Ordinal)
            .Replace("__CSS__", Html(map.Css), StringComparison.Ordinal)
            .Replace("__MANIFEST__", Html(map.Manifest), StringComparison.Ordinal);
    }

    /// <summary>
    /// `data-boot` — ОДНА строка JSON: язык, вход, имя устройства и СЛОВА (`Loc.TIn` на нужном языке).
    /// Значение уходит в атрибут, поэтому экранируется как атрибут, а не как текст.
    /// </summary>
    public static string Boot(string language, bool authed, string device)
    {
        using var stream = new MemoryStream();

        using (var writer = new Utf8JsonWriter(stream, Readable))
        {
            writer.WriteStartObject();
            writer.WriteString("lang", language);
            writer.WriteBoolean("authed", authed);
            writer.WriteString("device", device ?? string.Empty);
            // DEF-272 (A2): «о приложении» только в настройках — версия и сборка едут в boot.
            // Версия — из AssemblyInformationalVersion («2.5.0+abc»); хвост после «+» — сборка.
            var informational = typeof(PhoneWeb).Assembly.GetCustomAttribute<
                System.Reflection.AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
            var plus = informational.IndexOf('+');
            writer.WriteString("version", plus >= 0 ? informational[..plus] : informational);
            writer.WriteString("build", plus >= 0 ? informational[(plus + 1)..] : string.Empty);
            // DEF-290: ВСЕ словари сразу — переключатель языка в шторке работает без перезагрузки
            // (`words` ниже — слова языка телефона, совместимость со старой страницей).
            writer.WriteStartObject("wordsByLang");

            foreach (var known in Loc.Known)
            {
                writer.WriteStartObject(known);

                foreach (var key in Keys) writer.WriteString(key, Loc.TIn(known, key));

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteStartObject("words");

            foreach (var key in Keys) writer.WriteString(key, Loc.TIn(language, key));

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// ФАЙЛ АССЕТОВ ПО ИМЕНИ: `main-abc.js`. <c>null</c> — такого файла нет (и это НЕ повод
    /// искать «похожий»: имя сравнивается с именами ресурсов один в один, обхода каталога нет).
    /// </summary>
    public static string? Asset(string name, out string contentType)
    {
        var bytes = AssetBytes(name, out contentType);
        return bytes is null ? null : Encoding.UTF8.GetString(bytes);
    }

    /// <summary>
    /// БАЙТЫ АССЕТА: PNG иконки нельзя читать UTF-8 (`StreamReader`) — они приедут битыми.
    /// Текст (js/css/json) тоже идёт этим путём: ответ пишется байтами, длина честная.
    /// </summary>
    public static byte[]? AssetBytes(string name, out string contentType)
    {
        contentType = "application/octet-stream";

        if (string.IsNullOrWhiteSpace(name)) return null;

        // Только безопасные имена: ни пути, ни вида «..», ни обратной косой, ни NUL.
        foreach (var symbol in name)
        {
            var ok = symbol is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '_' or '-';

            if (!ok) return null;
        }

        var resource = AssetResourcePrefix + name;

        if (!typeof(PhoneWeb).Assembly.GetManifestResourceNames()
                .Any(found => string.Equals(found, resource, StringComparison.Ordinal)))
            return null;

        contentType = ContentType(name);

        using var stream = typeof(PhoneWeb).Assembly.GetManifestResourceStream(resource);
        if (stream is null) return null;

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary>ТЕЛО SERVICE WORKER — текстом: браузеру нужен JavaScript, а не JSON.</summary>
    public static string? ServiceWorker() => ReadText(SwResource);

    /// <summary>ИМЕНА ВЛОЖЕННЫХ АССЕТОВ — для проверки «сборка веба доехала до exe».</summary>
    public static IReadOnlyList<string> AssetNames { get; } = typeof(PhoneWeb).Assembly
        .GetManifestResourceNames()
        .Where(name => name.StartsWith(AssetResourcePrefix, StringComparison.Ordinal))
        .Select(name => name[AssetResourcePrefix.Length..])
        .OrderBy(name => name, StringComparer.Ordinal)
        .ToArray();

    /// <summary>ТИП ФАЙЛА по расширению. Всё незнакомое — байты, а не «на угад HTML».</summary>
    public static string ContentType(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".js" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".json" => "application/json; charset=utf-8",
        ".webmanifest" => "application/manifest+json; charset=utf-8",
        ".html" => "text/html; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".ico" => "image/x-icon",
        ".woff2" => "font/woff2",
        ".woff" => "font/woff",
        _ => "application/octet-stream",
    };

    private static string? ReadText(string resource)
    {
        using var stream = typeof(PhoneWeb).Assembly.GetManifestResourceStream(resource);

        if (stream is null) return null;

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        return reader.ReadToEnd();
    }

    private static AssetMap ReadMap()
    {
        var text = ReadText(MapResource);

        // Сборка веба кладёт карту рядом с оболочкой; если её нет — пульт не соберётся, и это
        // должно быть видно сразу (адреса пустые → оболочка без скрипта), а не «страница на месте».
        if (string.IsNullOrWhiteSpace(text)) return new AssetMap(string.Empty, string.Empty);

        try
        {
            using var document = JsonDocument.Parse(text);

            return new AssetMap(
                Text(document.RootElement, "js"),
                Text(document.RootElement, "css"),
                Text(document.RootElement, "manifest"));
        }
        catch (JsonException)
        {
            return new AssetMap(string.Empty, string.Empty);
        }
    }

    private static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>ЭКРАНИРОВАТЬ ЗНАЧЕНИЕ ДЛЯ HTML: и текст, и атрибут — `&lt;`, `&amp;`, кавычки.</summary>
    private static string Html(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);

    private static readonly JsonWriterOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
