// Список слов, которые зовёт веб. Это НЕ словарь: тексты живут в словарях панели
// (`src\DshPanel\Localization\{ru,en,zh}.json`) и приезжают в `boot.words`.
//
// Здесь только ключи — чтобы опечатка в имени ключа падала на типах (`tsc`), а паритет трёх
// словарей проверялся прогоном (`i18n.test.ts`): ключ, которого нет хотя бы в одном языке, —
// красная проверка, а не пустая строка на экране.

import { useSyncExternalStore } from "react";

import type { Lang } from "./boot";

/**
 * ВЫБОР ЯЗЫКА ИНТЕРФЕЙСА (DEF-290, слово владельца 13.12 ~22:43 «Язык не меняется»).
 *
 * Язык телефона — значение по умолчанию: без записи в `localStorage` страница говорит на нём
 * (прежнее поведение). Выбор человека перекрывает его до сброса. Ключ — `dsh.phone.lang`;
 * мусор в хранилище — это не выбор (читаем как «нет выбора»), а не падение страницы.
 *
 * Свой словарь веб НЕ держит: все три словаря приезжают в `boot.dictionaries` (калитка кладёт
 * `words` для всех известных языков), поэтому переключение клиентское и без перезагрузки.
 */
export const INTERFACE_LANG_KEY = "dsh.phone.lang";
export const INTERFACE_LANGS: readonly Lang[] = ["ru", "en", "zh"];

function isLang(value: string | null | undefined): value is Lang {
  return value === "ru" || value === "en" || value === "zh";
}

function storedLang(): Lang | null {
  try {
    const value = window.localStorage.getItem(INTERFACE_LANG_KEY);
    return isLang(value) ? value : null;
  } catch {
    // Хранилище недоступно (приватный режим/квота) — это не выбор, а не поломка страницы.
    return null;
  }
}

/** `undefined` — ещё не читали хранилище; `null` — выбора нет (язык телефона). */
let chosen: Lang | null | undefined;
const listeners = new Set<() => void>();

function ensureRead(): Lang | null {
  if (chosen === undefined) chosen = storedLang();
  return chosen;
}

/** Действующий язык: выбор человека, иначе язык телефона из `boot` (= значение по умолчанию). */
export function interfaceLang(phone: Lang): Lang {
  return ensureRead() ?? phone;
}

/** Выбрать язык (или сбросить выбор в `null` — снова язык телефона) и разбудить страницу. */
export function setInterfaceLang(lang: Lang | null): void {
  chosen = lang;
  try {
    if (lang === null) window.localStorage.removeItem(INTERFACE_LANG_KEY);
    else window.localStorage.setItem(INTERFACE_LANG_KEY, lang);
  } catch {
    // Не записалось — выбор всё равно действует до перезагрузки; это названо в отчёте.
  }
  for (const listener of listeners) listener();
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** Хук: действующий язык и перерисовка всех экранов при выборе (без перезагрузки). */
export function useInterfaceLang(phone: Lang): Lang {
  return useSyncExternalStore(
    subscribe,
    () => interfaceLang(phone),
    () => phone,
  );
}

/** Слова выбранного языка из `boot.dictionaries`; старый boot без карты — язык телефона. */
export function wordsForLang(
  dictionaries: Record<string, Record<string, string>>,
  lang: Lang,
  fallback: Record<string, string>,
): Record<string, string> {
  return dictionaries[lang] ?? fallback;
}

/** Новые ключи S1+S2 (контракт §3.7) — их добавляют в словари панели задачи калитки. */
export const NEW_WORD_KEYS = [
  "PhoneWebListTitle",
  "PhoneWebListCountFormat",
  "PhoneWebListShownFormat",
  "PhoneWebListEmptyTitle",
  "PhoneWebListEmpty",
  "PhoneWebStateWaiting",
  "PhoneWebStateRunning",
  "PhoneWebStateDone",
  "PhoneWebStateBlank",
  "PhoneWebStateUnknown",
  "PhoneWebUntitled",
  "PhoneWebInboxFormat",
  "PhoneWebQueueChip",
  "PhoneWebStatsFormat",
  "PhoneWebBackToList",
  "PhoneWebRefresh",
  "PhoneWebSessionMissingTitle",
  "PhoneWebSessionMissing",
  "PhoneWebSessionEmptyTitle",
  "PhoneWebSessionEmpty",
  "PhoneWebLiveConnecting",
  "PhoneWebLiveLost",
  "PhoneWebShowEarlier",
  "PhoneWebOlderFailed",
  "PhoneWebTurnFormat",
  "PhoneWebTurnError",
  "PhoneWebToolRunningFormat",
  "PhoneWebToolDoneFormat",
  "PhoneWebToolFailedFormat",
  // DEF-276 (макет A, вердикт владельца 13.12): шапка хода со временем и строка группы вызовов.
  "PhoneWebTurnSecondsFormat",
  "PhoneWebTurnMinutesFormat",
  "PhoneWebTurnCallsDone",
  "PhoneWebTurnCallsRunning",
  "PhoneWebTurnCallsFailed",
  // DEF-279 (слово владельца 13.12): подпись свёрнутого блока размышлений шага.
  "PhoneWebReasoning",
  // DEF-332 (27.12): слова хода-продолжения (номер ещё неизвестен) и пометки обрезанного снимка.
  "PhoneWebTurnContinuation",
  "PhoneWebTurnPartial",
  "PhoneWebAttachmentNote",
  "PhoneWebQuestionElsewhere",
  "PhoneWebOpen",
  "PhoneWebFromSubagent",
  "PhoneWebAnswerSending",
  "PhoneWebNoScriptTitle",
  "PhoneWebNoScript",
  "PhoneWebBootFallback",
  "PhoneWebLoading",
  "PhoneWebCrash",
  "PhoneWebListUnreadable",
  "PhoneWebTooManyScreens",
  "PhoneWebSubagentRefused",
  "PhonePageCancelYes",
  "PhonePageCancelNo",
  // S3 «Запускать и останавливать» — 22 экранных ключа паспорта `s3-screens.md` §6 (слова — §4.1
  // `s3-words.md`). Порядок — паспортный; имена не переименовываются: они уже в словарях панели.
  "PhoneWebTaskTitle",
  "PhoneWebTaskLabel",
  "PhoneWebTaskHint",
  "PhoneWebTaskCounterFormat",
  "PhoneWebTaskSend",
  "PhoneWebTaskNew",
  "PhoneWebTaskNewNote",
  "PhoneWebDraftRestored",
  "PhoneWebDraftDiscard",
  "PhoneWebDraftUnavailable",
  "PhoneWebQueueTitle",
  "PhoneWebQueueEmpty",
  "PhoneWebQueueMoreFormat",
  "PhoneWebQueueRemove",
  "PhoneWebQueueRemoveAsk",
  "PhoneWebQueueRemoveCost",
  "PhoneWebQueueKeep",
  "PhoneWebQueueRemoveYes",
  "PhoneWebPlacementQueued",
  "PhoneWebPlacementSteering",
  "PhoneWebStop",
  // DEF-275: ключ предупреждения стопа убран — постоянной подсказки больше нет,
  // слова стопа показываются кратким тостом после нажатия.
  // S4a (D1, `_team\s4a\d1-slova-vid.md` §2): слово владельца «Переподключиться», панель
  // «Ждут ответа», её пустое состояние и доступное имя счёта. Одним изменением с C# и словарями.
  "PhoneWebReconnect",
  "PhoneWebWaitingTitle",
  "PhoneWebWaitingEmpty",
  "PhoneWebWaitingCountFormat",
  // Хвост S4a (P2 `_team\s4a-tail\p2-slova.md` §2): орган «к последнему сообщению» — имя при счёте 0
  // и имя со счётом. Два, а не один: «0» не печатается, а формат с {0} при нуле сказал бы «новых: 0».
  "PhoneWebToLast",
  "PhoneWebToLastCountFormat",
  // 11.11.2026 (D1 §1, §9): доступное имя ОДНОГО нового органа пары «вверх/вниз» — верхней
  // кнопки «к началу разговора». Видимого слова нет, новых слов больше не заводится.
  "PhoneWebToTop",
  // 12.11.2026 (D11 §5.2/§7.1, DEF-146): ОДНО новое слово многошагового вопроса — подпись главной
  // кнопки, пока есть неотвеченные карточки: «Далее» / «Next» / «下一步». Когда отвечено всё,
  // кнопка снова называет отправку (`PhonePageAnswerButton` — существующий ключ).
  "PhonePageNextButton",
  // S3b «Вложение и вклинивание» — ключи по `_team\s3b\w1-slova.md` ред. 3 (слово владельца
  // 31.10.2026 + его ответы 14.11.2026). Имена — те же, что в `PhoneWeb.Keys`: иначе падает паритет
  // (`Список_слов_пульта_совпадает_с_вебом`).
  // ⚠️ Слов про модель, облако и шифрование НЕТ (В1: предупреждений не нужно), `PhoneWebPhotoNote`
  // и `PhoneWebPhotoNetwork` не заводятся; «Фото до {0}» — тоже (предела числом на телефоне нет).
  "PhoneWebPhotoAttach",
  // S3b-UI (вид заморожен 14.11.2026, `_team\s3b-ui\w1-slova.md` §2.1): просмотр фото — закрыть,
  // стрелки и счётчик; лента композера — «до 5 фото» и слова предела (ОДИН ключ на оба случая:
  // система вернула больше и лента уже полна). Семь мёртвых ключей S3b сняты ЗДЕСЬ же: лист
  // «Откуда фото» и отдельная строка вложения ушли из вида (R4), и `--lang-selftest` не терпит
  // записей без члена `PanelStrings`.
  "PhoneWebPhotoClose",
  "PhoneWebPhotoPrev",
  "PhoneWebPhotoNext",
  "PhoneWebPhotoCounterFormat",
  "PhoneWebPhotoUpToFormat",
  "PhoneWebPhotoLimitFormat",
  // S3b-UI (t8): ФОТО В ЧАТЕ — имя группы 64 для читалки («{0} фото») и ДВА слова отказа двери
  // чтения («больше не хранится» / «не открылось»; до сих пор их звала только калитка).
  "PhoneWebPhotoGroupFormat",
  "PhoneTaskAttachmentGone",
  "PhoneTaskAttachmentUnreadable",
  // S3b-UI (t9): ОЧЕРЕДЬ — «Следующее», действия пункта, лист правки и его слова (t4/t15).
  // Переехали из `PhoneWeb.PendingS3bUi` в `Keys` одним изменением с `i18n.ts` и `WebAssets`.
  "PhoneWebQueuePhoto",
  "PhoneWebQueueNext",
  "PhoneWebQueueEdit",
  "PhoneWebQueueEditLabel",
  "PhoneWebQueueSave",
  // Волна долгов (26.12.2026, DEF-188): ожидание после «Сохранить» фото-пункта — до ответа двери.
  "PhoneWebQueueSaving",
  "PhoneWebQueueCancel",
  "PhoneQueueSaved",
  "PhoneQueueEditFailedFormat",
  // S3b-UI (t5, вариант B): ключа отказа «фото не меняются» больше НЕТ — фото-пункт пересоздаётся
  // калиткой, и старый пункт не теряется. Слова успеха/отказа B печатает калитка в `message`.
  "PhoneWebEditDiscardAsk",
  "PhoneWebEditDiscardYes",
  "PhoneWebPhotoPreparing",
  "PhoneWebPhotoRemove",
  "PhoneWebPhotoUnreadable",
  "PhoneWebPhotoSending",
  "PhoneWebSteer",
  "PhoneWebSteerNote",
  // Отказы — их печатает калитка в `message`; три из них знает и телефон ДО отправки
  // (тип по сигнатуре, «не прочиталось», «больше предела» — слова без числа: числа у телефона нет).
  "PhoneTaskImageTooBigFormat",
  "PhoneTaskImageBadType",
  "PhoneTaskImageBusy",
  "PhoneTaskBadMode",
  "PhoneTaskModelNoImages",
  "PhoneTaskImageBodyTooBig",
  "PhoneTaskImageNotAccepted",
  // S6 «группы и рабочие пространства» (`_team\s6\t2-slova.md` §2, строки 1–23): заголовок группы,
  // сводка свёрнутой группы, шторки переименования, строка «Пространство» в композере. У группы —
  // множественное число («Ждут ответа», «Закончили», правка `t2` С2); у строки остаются свои
  // `PhoneWebState*` в единственном числе: у группы своё число и свой род.
  // Отказы переименования (`PhoneRenameEmpty`, `PhoneRenameTooLongFormat`, `PhoneRenameFailedFormat`)
  // стоят здесь потому, что телефон печатает их САМ: пустое и длинное имя он ловит до отправки, а
  // фразу без `message` (обрыв) собирает из существующей причины `PhoneTaskReasonNoConnection`.
  "PhoneWebGroupUngrouped",
  "PhoneWebGroupStateWaiting",
  "PhoneWebGroupStateRunning",
  "PhoneWebGroupStateDone",
  "PhoneWebGroupQueuedHiddenFormat",
  "PhoneWebWorkspacesTitle",
  "PhoneWebWorkspacesEmptyTitle",
  "PhoneWebWorkspacesEmpty",
  "PhoneWebRename",
  "PhoneWebRenameSession",
  "PhoneWebRenameWorkspace",
  "PhoneWebRenameLabel",
  "PhoneWebRenameLimitHintFormat",
  "PhoneWebRenameCounterFormat",
  "PhoneWebRenameSave",
  "PhoneWebRenameCancel",
  "PhoneWebRenameCutFormat",
  "PhoneWebWorkspaceActionsFormat",
  "PhoneWebTaskSpaceLabel",
  "PhoneWebWorkspaceNew",
  // S6, t16: пометка «по умолчанию» у первого пространства в шторке выбора (слово t15).
  "PhoneWebWorkspaceDefault",
  "PhoneTaskWorkspaceRequired",
  "PhoneRenameEmpty",
  "PhoneRenameTooLongFormat",
  "PhoneRenameFailedFormat",
  // DEF-202 (18.11.2026): значок-орган у блока кода — без подписи (отступление №40), поэтому
  // слов у него два: доступное имя и объявление. Оба печатает только экран.
  "PhoneWebCopyLabel",
  "PhoneWebCopied",
  // Волна 8 (трек B, вид long-press утверждён 15.12): действие меню, отказ буфера и имена меню.
  "PhoneWebCopyText",
  "PhoneWebCopyFailed",
  "PhoneWebMessageActions",
  "PhoneWebTaskActions",
  // Волна 2 (редизайн ядра): связь с ПК, разделитель дня, срок вопроса в свёрнутой карточке.
  "PhoneWebConnectionTitle",
  "PhoneWebConnectionOn",
  "PhoneWebConnectionBody",
  "PhoneWebClose",
  "PhoneWebDayToday",
  "PhoneWebDayYesterday",
  "PhoneWebQuestionWaitFormat",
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
  // DEF-272 (A2, вердикт владельца 13.12): настройки-шторка — числа кэша, обратная связь очистки,
  // «о приложении» только здесь; язык — сегменты-статус (язык берётся у телефона).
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
  // DEF-290 (слово владельца 13.12 ~22:43): честная подсказка рабочего переключателя языка.
  "PhoneWebLangHint",
  "PhoneWebLangRu",
  "PhoneWebLangEnglish",
  "PhoneWebLangChinese",
  // DEF-277: лимит кэша (512МБ/1ГБ/2ГБ) и состояние авто-очистки числом.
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
  // DEF-267: подпись меню «Установить приложение · …» — по ФАКТИЧЕСКОМУ браузеру; одна статичная
  // «браузер Chrome» врала на Яндексе владельца.
  "PhoneWebHintInstallYandex",
  // Вердикт владельца 13.12: встроенный браузер приложения Яндекс — своя подпись.
  "PhoneWebHintInstallYandexInapp",
  "PhoneWebHintInstallSamsung",
  "PhoneWebHintInstallOpera",
  "PhoneWebHintInstallEdge",
  "PhoneWebHintInstallFirefox",
  "PhoneWebHintInstallChrome",
  "PhoneWebHintInstallOther",
  // DEF-266: подписи китайских браузеров (рекомендация A, слово владельца 12.12).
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
  "PhoneWebMenu",
  "PhoneInstallWizTitle",
  "PhoneInstallWizStep1",
  "PhoneInstallWizStep2",
  "PhoneInstallWizStep3",
  "PhoneInstallWizStepsAria",
  "PhoneInstallWizName1",
  "PhoneInstallWizName2",
  "PhoneInstallWizName3",
  "PhoneInstallWizBannerUnverified",
  "PhoneInstallWizBannerCert",
  "PhoneInstallWizBannerDone",
  "PhoneInstallWizCertTitle",
  "PhoneInstallWizCertBody",
  "PhoneInstallWizFile",
  "PhoneInstallWizAddr",
  "PhoneInstallWizDownload",
  "PhoneInstallWizOpenCert",
  "PhoneInstallWizOpenNote",
  "PhoneInstallWizAndroidWarnTitle",
  "PhoneInstallWizAndroidWarnBody",
  "PhoneInstallWizCheckTitle",
  "PhoneInstallWizCheck",
  "PhoneInstallWizCheckNote",
  "PhoneInstallWizChecking",
  "PhoneInstallWizCheckingSub",
  "PhoneInstallWizTrusted",
  "PhoneInstallWizTrustedNote",
  "PhoneInstallWizNext",
  "PhoneInstallWizFailTitle",
  "PhoneInstallWizFailIntro",
  "PhoneInstallWizFailReason1",
  "PhoneInstallWizFailReason2",
  "PhoneInstallWizFailReason3",
  "PhoneInstallWizFailReason4",
  "PhoneInstallWizRetry",
  "PhoneInstallWizHowInstall",
  "PhoneInstallWizOpenHttps",
  "PhoneInstallWizHttpsNote",
  "PhoneInstallWizFallbackTitle",
  "PhoneInstallWizFallback1",
  "PhoneInstallWizFallback2",
  "PhoneInstallWizFallback3",
  "PhoneInstallWizFallback4",
  "PhoneInstallWizFallback5",
  "PhoneInstallWizFallbackNote",
  "PhoneInstallWizOnceNote",
  "PhoneInstallWizAppTitle",
  "PhoneInstallWizAppBody",
  "PhoneInstallWizInstall",
  "PhoneInstallWizChromeNote",
  "PhoneInstallWizStandaloneWarnTitle",
  "PhoneInstallWizStandaloneWarnBody",
  "PhoneInstallWizAfterTitle",
  "PhoneInstallWizKvIcon",
  "PhoneInstallWizKvIconV",
  "PhoneInstallWizKvLaunch",
  "PhoneInstallWizKvLaunchV",
  "PhoneInstallWizKvOffline",
  "PhoneInstallWizKvOfflineV",
  "PhoneInstallWizCacheNote",
  "PhoneInstallWizDone",
  "PhoneInstallWizDoneTitle",
  "PhoneInstallWizDoneBody",
  "PhoneInstallWizKvApp",
  "PhoneInstallWizKvAppV",
  "PhoneInstallWizKvCache",
  "PhoneInstallWizKvCacheV",
  "PhoneInstallWizKvClear",
  "PhoneInstallWizKvClearV",
  "PhoneInstallWizOpenSessions",
  "PhoneInstallWizAgain",
  "PhoneInstallWizOnceNote2",
  "PhoneInstallWizBackLater",
  "PhoneInstallWizBackCert",
  "PhoneInstallWizPromptFailTitle",
  "PhoneInstallWizPromptFailBody",
  "PhoneInstallWizNoEventTitle",
  "PhoneInstallWizNoEventBody",
  "PhoneInstallWizYandexNote",
  "PhoneInstallWizYandexInappNote",
  "PhoneInstallWizOtherNote",
  "PhoneInstallWizYandexNoEvent",
  "PhoneInstallWizYandexInappNoEvent",
  "PhoneInstallWizOtherNoEvent",
  // DEF-266: note + no-event китайских Chromium (без обещания WebAPK, «ярлык/окно браузера»).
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
  "PhoneInstallWizSamsungNote",
  "PhoneInstallWizSamsungNoEvent",
  "PhoneInstallWizOperaNote",
  "PhoneInstallWizOperaNoEvent",
  "PhoneInstallWizEdgeNote",
  "PhoneInstallWizEdgeNoEvent",
  "PhoneInstallWizFirefoxNote",
  "PhoneInstallWizFirefoxNoEvent",
  "PhoneInstallWizShortcutWarn",
  "PhoneWebQuestionLater",
  // DEF-309 (волна 7; слова — ровно из утверждённого макета `icon-states.html`, 15.12.2026):
  // значок связи — текст по состоянию и время последнего соединения.
  "PhoneWebConnOnlineTitle",
  "PhoneWebConnOnlineBody",
  "PhoneWebConnLostTitle",
  "PhoneWebConnLostBody",
  "PhoneWebConnOfflineTitle",
  "PhoneWebConnOfflineBody",
  "PhoneWebConnProbingTitle",
  "PhoneWebConnProbingBody",
  "PhoneWebConnLastReply",
  "PhoneWebConnJustNow",
  "PhoneWebConnLastConnected",
  // DEF-309 (часть 2, 15.12.2026): офлайн-очередь — предложение сверки (вердикт владельца №1).
  "PhoneWebOfflineQueueCountFormat",
  "PhoneWebOfflineQueueSend",
  "PhoneWebOfflineQueueView",
  "PhoneWebOfflineQueueDismiss",
  // ВОЛНА 8 (6.1, 15.12.2026): swipe-строка архива + undo и меню строки (макет утверждён владельцем).
  "PhoneWebArchiveAction",
  "PhoneWebArchive",
  "PhoneWebArchiveLabelFormat",
  "PhoneWebArchived",
  "PhoneWebArchiveUndo",
  "PhoneWebArchiveFailedFormat",
  "PhoneWebUnarchiveFailedFormat",
  "PhoneWebSessionActions",
] as const;

/** Существующие ключи панели, которые пульт переиспользует БЕЗ правки текстов (контракт §3.7). */
export const REUSED_WORD_KEYS = [
  "PhonePageTitle",
  "PhonePageIntro",
  "PhonePageCodeLabel",
  "PhonePageSubmit",
  "PhonePageError",
  "PhonePageDeviceFormat",
  "PhonePageDeviceFallback",
  "PhonePageQuestionTitle",
  "PhonePageProblemTitle",
  "PhonePageCheckButton",
  "PhonePageRepeatButton",
  "PhonePageCancelButton",
  "PhonePageCancelWarning",
  "PhonePageAnswerButton",
  "PhonePageChooseAll",
  // «Вопрос {0} из {1}» — ключ уже есть в трёх словарях панели; раньше его печатала только
  // серверная страница (`PhonePage.cs`), теперь его показывает и пейджер карточки (S3e).
  "PhonePageQuestionCountFormat",
  "PhonePageOwnLabel",
  "PhonePageOwnPlaceholder",
  "PhonePageAnswered",
  "PhonePageTaken",
  "PhonePageCancelled",
  "PhonePageUnreadable",
  "PhonePageWaitingTitle",
  "PhonePageAnsweredNext",
  "PhonePageTakenNext",
  "PhonePageCancelledNext",
  "PhonePageAnswerFailedFormat",
  "PhonePageCancelFailedFormat",
  "PhoneGateQuestionNoAnswerFormat",
  "PhoneGateNoQuestion",
  "PhoneGateStaleQuestion",
  "PhoneGateAnswerNotTaken",
  "PhoneGateNoChannel",
  // S3: ЭТИ фразы печатает калитка (ключи контракта §10 — их имена не меняются). Экран
  // повторяет их только тогда, когда ответ пришёл без `message` (обрыв, таймаут), — чтобы
  // «принято/остановлено/уже нет» не зависело от того, дошла ли строка. Новыми они не считаются.
  // DEF-274: ключ статуса «Задача принята.» убран из слов веба — статус в композере не печатается
  // (остаётся словом калитки для API, панель его в пульт больше не отдаёт).
  "PhoneTaskNewAccepted",
  "PhoneTaskBusy",
  "PhoneTaskEmpty",
  "PhoneTaskNotTakenFormat",
  "PhoneTaskReasonNoConnection",
  "PhoneStopDone",
  "PhoneStopIdle",
  "PhoneStopFailedFormat",
  "PhoneQueueRemoved",
  "PhoneQueueAlreadyGone",
  "PhoneQueueRemoveFailedFormat",
  "PhoneQueueNoLive",
  "PhoneQueueBusy",
  "PhoneQueueUnreadable",
  "PhoneTaskTooLongFormat",
  "PhoneTaskNewFailedFormat",
] as const;

/**
 * Ключ, добавленный ПОСЛЕ контракта — словом капитана (25.10.2026 → 30.10.2026): метка
 * обязательного «своего ответа», когда вариантов у вопроса нет. В контрактные 42 не входит:
 * это наша добавка, и она нарочно отделена, чтобы счёт 42 оставался проверяемым.
 */
export const EXTRA_WORD_KEYS = ["PhonePageOwnLabelRequired"] as const;

export const WORD_KEYS = [...NEW_WORD_KEYS, ...EXTRA_WORD_KEYS, ...REUSED_WORD_KEYS] as const;
export type WordKey = (typeof WORD_KEYS)[number];

/** Ключи, которые обязан показать S1. S2 добавит свои — они уже в списке выше. */
export const S1_WORD_KEYS = [
  "PhonePageTitle",
  "PhonePageIntro",
  "PhonePageCodeLabel",
  "PhonePageSubmit",
  "PhonePageError",
  "PhonePageDeviceFormat",
  "PhonePageDeviceFallback",
  "PhonePageProblemTitle",
  "PhonePageQuestionTitle",
  "PhoneWebListTitle",
  "PhoneWebListCountFormat",
  "PhoneWebListShownFormat",
  "PhoneWebListEmptyTitle",
  "PhoneWebListEmpty",
  "PhoneWebStateWaiting",
  "PhoneWebStateRunning",
  "PhoneWebStateDone",
  "PhoneWebStateBlank",
  "PhoneWebUntitled",
  "PhoneWebInboxFormat",
  "PhoneWebStatsFormat",
  "PhoneWebBackToList",
  "PhoneWebRefresh",
  "PhoneWebSessionMissingTitle",
  "PhoneWebSessionMissing",
  "PhoneWebSessionEmptyTitle",
  "PhoneWebSessionEmpty",
  "PhoneWebLiveConnecting",
  "PhoneWebLiveLost",
  "PhoneWebShowEarlier",
  "PhoneWebOlderFailed",
  "PhoneWebTurnFormat",
  "PhoneWebTurnError",
  "PhoneWebToolRunningFormat",
  "PhoneWebToolDoneFormat",
  "PhoneWebToolFailedFormat",
  "PhoneWebAttachmentNote",
  "PhoneWebOpen",
  "PhoneWebNoScriptTitle",
  "PhoneWebNoScript",
  "PhoneWebBootFallback",
  "PhoneWebLoading",
  "PhoneWebCrash",
  "PhoneWebListUnreadable",
  "PhoneWebTooManyScreens",
  "PhoneWebSubagentRefused",
] as const satisfies readonly WordKey[];
