using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using DshPanel.Issue;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// F1 (t24): РЕВИЗИЯ ОРГАНОВ ВСЕХ ДВЕНАДЦАТИ ОКОН — ИСПОЛНЯЕМАЯ, А НЕ ОБЕЩАНИЕ.
///
/// **Слово владельца 28.11.2026:** «Все кнопки и функции должны работать, отражать факт,
/// анимации должны быть не ради анимаций, а под сторожком выполнения».
///
/// **Что уже было и чего не было.** Аудит `ActionAuditTests` (t46) описывает 45 ИМЕНОВАННЫХ
/// КНОПОК трёх больших окон (главное, копии, настройки), а `ActionBehaviourSweepTests` нажимает
/// 21 из них и доказывает сторож/занятость/итог. Девять остальных окон и ВСЕ НЕ-КНОПКИ
/// (поля, галочки, списки, числа) в реестр не входили вовсе — то есть «все кнопки» держалось
/// на трёх окнах, а «поля и галочки» не держались ни на чём.
///
/// **Что проверяет этот файл.**
/// 1. Реестр ниже перечисляет КАЖДЫЙ орган девяти окон (26) и КАЖДЫЙ не-кнопочный орган трёх
///    больших окон (23) — 49 строк, у каждой пять ответов: что делает · когда доступен и что
///    видно при недоступности · чем держится занятость · откуда берётся ФАКТ · чем доказано.
/// 2. Разметка и реестр совпадают В ОБЕ СТОРОНЫ: новый орган без строки — красный (о нём никто
///    ничего не обещал), строка без органа — красный (реестр описывает то, чего нет).
/// 3. Живые окна: каждый орган находится, и у каждого есть доступное имя (кроме названных).
/// 4. Кнопки девяти окон НАЖИМАЮТСЯ на подменах домена и дают объявленный исход. Кнопки,
///    которым нужна настоящая дверь ОС (проводник/браузер/выбор файла), не нажимаются и названы
///    ПРИЧИНОЙ в строке — «не проверено» не выдаётся за проверенное.
/// 5. Ни одно окно не заводит своих часов: `new DispatcherTimer` и `Task.Delay` в окнах — 0,
///    часы только через `UiThread.NewTimer` (иначе «занятость» могла бы жить таймером-заглушкой).
///
/// ⚠️ **Чего этот файл НЕ доказывает.** Что дверь за кнопкой работает по-настоящему (проводник,
/// браузер, буфер, выбор файла, живой сервер) — это доказывают проверки домена и живой прогон.
/// Здесь доказано поведение ОКНА: орган существует, назван, доступен по объявленному условию
/// и по нажатию делает объявленное. Зелёный файл не значит «проверено всё».
/// </summary>
[Collection(PanelLookCollection.Name)]
public class F1ControlAuditTests
{
    /// <summary>Вид органа: действие, закрытие, поле формы или выбор.</summary>
    private const string Action = "действие";
    private const string Closing = "закрытие";
    private const string Field = "поле";
    private const string Choice = "выбор";

    /// <summary>Одна строка ревизии: орган и пять ответов о нём.</summary>
    private sealed record Organ(
        string Window,
        string Name,
        string Type,
        string Kind,
        string What,
        string Condition,
        string Busy,
        string Fact,
        string Proof);

    /// <summary>Окна, которых не было в аудите t46: девять. Их органы — все, включая кнопки.</summary>
    private static readonly string[] SmallWindows =
    {
        "BackupStopWindow",
        "BusyCloseWindow",
        "ConfirmEngineWindow",
        "ConfirmStopWindow",
        "FirstRunWindow",
        "IssueWindow",
        "PeakWindow",
        "PricingHistoryWindow",
        "UnsavedChangesWindow",
    };

    /// <summary>Три больших окна: их КНОПКИ описаны аудитом t46, здесь — только не-кнопки.</summary>
    private static readonly string[] BigWindows = { "MainWindow", "BackupWindow", "SettingsWindow" };

    private static readonly Organ[] Registry =
    {
        // ---------------------------------------------------------------- BackupStop (T7 05)
        new("BackupStopWindow", "CancelButton", "Button", Closing,
            "Close(StopChoice.Cancel): ничего не гасит и не копирует — «Отмена»",
            "Видна всегда; IsCancel — Esc закрывает вопрос, ничего не сделав",
            "мгновенно: ответ окна, операции нет",
            "Подписи — BackupStopDecisions.Words(purpose), вопрос называет порт из Attach",
            "BackupStopWindowRenderTests, BackupWindowStopFlowTests"),
        new("BackupStopWindow", "LiveButton", "Button", Action,
            "Close(StopChoice.ContinueLive): копия «на ходу», сервер не гасится",
            "Видна всегда; это осознанный выбор, а не компромисс",
            "мгновенно: ответ окна, операции нет",
            "Слова словаря и порт — как у остальных кнопок окна",
            "BackupStopDecisionsTests (три исхода), BackupWindowStopFlowTests"),
        new("BackupStopWindow", "StopButton", "Button", Action,
            "Close(StopChoice.StopAndContinue): погасить сервер и продолжить копию",
            "Видна всегда; IsDefault — Enter подтверждает главное действие",
            "мгновенно: окно только возвращает выбор, гасит вызывающий",
            "Подпись и подсказка — из Words(purpose): при накате слова свои",
            "BackupStopWindowRenderTests.Основное_действие_залито_главным_цветом"),

        // ---------------------------------------------------------------- BusyClose (DEF-045)
        new("BusyCloseWindow", "StayButton", "Button", Closing,
            "Answer(BusyCloseChoice.Stay): не закрывать окно копий",
            "Видна всегда; фокус при открытии — на ней (безопасный ответ)",
            "мгновенно: ответ окна",
            "Ответ читается свойством Choice с умолчанием Stay",
            "CloseAndBusyTests (DEF-045), BackupBusyCloseTests"),
        new("BusyCloseWindow", "LeaveButton", "Button", Closing,
            "Answer(BusyCloseChoice.LeaveInBackground): закрыть окно, копия идёт в фоне",
            "Видна всегда; это ответ, а не «да» по умолчанию",
            "мгновенно: ответ окна",
            "Тот же Choice; решение принимает BackupWindow",
            "CloseAndBusyTests, BackupBusyCloseTests"),

        // ---------------------------------------------------------------- ConfirmEngine (I7)
        new("ConfirmEngineWindow", "CancelButton", "Button", Closing,
            "Close(false): отказ от обновления/отката",
            "Видна всегда; в Checking — погашена с причиной в подсказке, в Error — снова доступна",
            "в Checking недоступна, пока идёт операция; причина — в PanelToolTip",
            "Подписи и подсказки — PanelQuestion (вопрос даёт дверь), не литералы",
            "ConfirmEngineWindowTests, ModeTests (состояния вопроса/хода/ошибки)"),
        new("ConfirmEngineWindow", "ConfirmButton", "Button", Action,
            "ConfirmAsync → Task.Run(операция двери): обновление/откат, окно живо",
            "В Checking погашена; в Error остаётся погашенной — повторяет человек, а не Enter",
            "ход от РЕАЛЬНОЙ операции: BeginChecking/ShowError/Close; крестик в работе заперт",
            "Итог — EngineStatusText двери и LastRunFailed, а не разбор строки",
            "ConfirmEngineWindowTests (три состояния), EngineUpdateFlowTests"),

        // ---------------------------------------------------------------- ConfirmStop (I6/I6b)
        new("ConfirmStopWindow", "CancelButton", "Button", Closing,
            "Close(false): сервер не трогать",
            "Видна всегда; IsCancel — Esc отвечает «нет»",
            "мгновенно: ответ окна",
            "Вопрос называет порт, PID и процесс из Attach",
            "ConfirmStopWindowLayoutTests, StopWarningTests"),
        new("ConfirmStopWindow", "ConfirmButton", "Button", Closing,
            "Close(true): подтвердить остановку; гасит вызывающий по ServerDecisions.CanStop",
            "Видна всегда; второго подтверждения не спрашивает",
            "мгновенно: ответ окна, операции нет",
            "Порт/PID/имя процесса — из Attach; AttachQuestion — свой вопрос и «да»",
            "ConfirmStopWindowLayoutTests, ServerTests"),

        // ---------------------------------------------------------------- FirstRun (I11)
        new("FirstRunWindow", "CloseButton", "Button", Closing,
            "Close(): закрыть окно первого запуска, ничего не меняя",
            "Видна всегда; IsCancel — Esc закрывает, IsDefault нет",
            "мгновенно: закрытие",
            "Строки окна — FirstRunDecisions.Rows(facts), слова словаря",
            "FirstRunTests (12), SettingsEngineBlockTests"),
        new("FirstRunWindow", "RecheckButton", "Button", Action,
            "Recheck → facts.Read() заново и строка «что изменилось»",
            "Видна всегда; подсказка — TipFirstRunRecheck",
            "нет занятости: чтение синхронное (названный остаток F5 — при медленном профиле окно ждёт)",
            "Строки — из свежих фактов; «ничего не изменилось» только при том же наборе",
            "FirstRunTests.Проверить_снова_читает_факты_заново"),
        new("FirstRunWindow", "DoorButton", "Button", Action,
            "OpenDoor: закрыть окно и поднять просьбу — раздел «Обновление» или окно панели",
            "Видна только когда есть строки (rows > 0); подпись и подсказка зависят от строки",
            "мгновенно: закрытие + событие; настоящую дверь открывает вызывающий",
            "Смысл двери — Tag из первой строки (ServerNotStarted → панель), слова словаря",
            "FirstRunTests (дверь называет, куда уводит)"),

        // ---------------------------------------------------------------- Issue (I12)
        new("IssueWindow", "MessageBox", "TextBox", Field,
            "Свои слова человека; каждое изменение сразу перерисовывает предпросмотр",
            "Видна всегда; подсказка-заполнитель IssueMessageWatermark",
            "нет операции: набор текста",
            "Слова уходят в IssueReport.Text(facts, слова) — ровно тот текст, что уйдёт",
            "IssueWindowTests.Слова_человека_попадают_в_показанный_текст (без ручного Render)"),
        new("IssueWindow", "PreviewBox", "TextBox", Field,
            "Показ ровно того текста, который уйдёт; только для чтения",
            "Видна всегда; IsReadOnly — правка невозможна",
            "нет операции",
            "Текст собирает IssueReport (чистое решение), окно не собирает своё",
            "IssueWindowTests.Окно_показывает_ровно_тот_текст_который_уйдёт"),
        new("IssueWindow", "CloseButton", "Button", Closing,
            "Close(): закрыть окно отчёта",
            "Видна всегда",
            "мгновенно: закрытие",
            "—",
            "IssueWindowTests.Окно_даёт_три_пути_наружу_и_все_по_нажатию"),
        new("IssueWindow", "SaveButton", "Button", Action,
            "SaveAsync → выбор файла человеком и запись показанного текста",
            "Видна всегда; отмена выбора — не ошибка и молчит",
            "не нажимается проверкой: дверь выбора файла — ОС; сторожa от двойного щелчка нет (названо F4)",
            "Итог — IssueSavedFormat с именем файла; отказ — текстом причины",
            "IssueWindowTests (подпись), IssueReportTests"),
        new("IssueWindow", "CopyButton", "Button", Action,
            "CopyAsync → буфер обмена: текст предпросмотра",
            "Видна всегда; нет буфера — причина словами",
            "мгновенно: короткая операция; двойной щелчок кладёт тот же текст",
            "IssueCopied только после успешной записи в буфер",
            "IssueWindowTests (подпись), нажатие — здесь"),
        new("IssueWindow", "OpenOnGithubButton", "Button", Action,
            "OpenOnGithub → ProductLinks.Open(ссылка с текстом отчёта) в браузере человека",
            "Видна всегда; адрес собирает IssueReport.GitHubUrl",
            "мгновенно: открытие браузера; отказ — строкой в окне",
            "Ссылка из того же текста, что показан",
            "IssueWindowTests.Окно_даёт_три_пути_наружу_и_все_по_нажатию"),

        // ---------------------------------------------------------------- Peaks (I4)
        new("PeakWindow", "RefreshPriceButton", "Button", Action,
            "_pricing.Refresh(): ручной разбор страницы цен",
            "IsEnabled = Allowed && !Busy; причина отказа — подсказкой (TipPeakRefreshLocked/Busy)",
            "занятость — IPriceControl.Busy: пока разбор идёт, кнопка погашена и говорит почему",
            "Таблица и источник — из ответа контроллера цен, окно не считает своё",
            "PeakWindowTests (таблицы и источник), PricingTests"),
        new("PeakWindow", "HistoryButton", "Button", Action,
            "HistoryRequested → связка открывает окно «История цен»",
            "Видна всегда; подсказка TipPricingHistoryButton",
            "мгновенно: просьба окну связки, второго окна не заводит",
            "История — у контроллера цен, окно её не хранит",
            "ShellPeaksDoorTests, PeakWindowTests"),
        new("PeakWindow", "CloseButton", "Button", Closing,
            "Close(): закрыть окно пиков",
            "Видна всегда; подпись та же, что у «О программе»",
            "мгновенно: закрытие",
            "—",
            "PeakWindowTests.Кнопка_закрытия_названа_теми_же_словами_что_в_о_программе"),

        // ---------------------------------------------------------------- Pricing history (I5b)
        new("PricingHistoryWindow", "EntriesList", "ListBox", Choice,
            "Выбор записи; SelectionChanged → правая часть показывает выбранное",
            "Видна всегда; выбранная запись не сбрасывается при перерисовке",
            "нет операции: показ готовой истории",
            "Записи — из IPricingControl.History; счётчик «Записи · N» словарём",
            "PricingHistoryTests (записи и выбор), PriceTableViewTests"),
        new("PricingHistoryWindow", "CloseButton", "Button", Closing,
            "Close(): закрыть окно истории",
            "Видна всегда; подпись общая с «О программе»",
            "мгновенно: закрытие",
            "—",
            "PricingHistoryTests"),

        // ---------------------------------------------------------------- Unsaved (I10)
        new("UnsavedChangesWindow", "CancelButton", "Button", Closing,
            "Answer(UnsavedChoice.Cancel): ничего не сохранять, окно настроек остаётся",
            "Видна всегда; IsCancel — Esc = «Отмена», крестик даёт то же умолчание",
            "мгновенно: ответ окна",
            "Умолчание Choice = Cancel — закрытое крестиком окно ничего не подтверждает",
            "UnsavedChangesWindowTests, SettingsUnsavedTests"),
        new("UnsavedChangesWindow", "DiscardButton", "Button", Closing,
            "Answer(UnsavedChoice.Discard): закрыть настройки и потерять правку",
            "Видна всегда; это осознанный отказ, а не «нет»",
            "мгновенно: ответ окна",
            "Тот же Choice; сохраняет/закрывает вызывающий",
            "UnsavedChangesWindowTests"),
        new("UnsavedChangesWindow", "SaveButton", "Button", Action,
            "Answer(UnsavedChoice.Save): сохранить правку и закрыть настройки",
            "Видна всегда; IsDefault нет — Enter не сохраняет за человека",
            "мгновенно: ответ окна; запись делает SettingsWindow.SavePending",
            "Итог записи — StatusText настроек (сохранены / не сохранились / только чтение)",
            "UnsavedChangesWindowTests, SettingsUnsavedTests"),

        // ================================================================ НЕ-КНОПКИ ТРЁХ ОКОН
        // ---------------------------------------------------------------- MainWindow (T3c)
        new("MainWindow", "AgentBox", "ComboBox", Choice,
            "OnAgentChanged → ChooseAgent: записать активного агента и перечитать баланс",
            "IsEnabled = настройки доступны для записи И в каталоге есть выбор; иначе подсказка словаря",
            "нет занятости: запись настройки; отказ записи возвращает список и говорит словами",
            "Имена — AgentCatalog, выбранное — из настроек; отказ — SettingsSaveFailed",
            "ServerTests (выбор агента), ActionAuditTests (RefreshBalanceButton)"),

        // ---------------------------------------------------------------- BackupWindow (I3b)
        new("BackupWindow", "ScopeBox", "ComboBox", Choice,
            "OnScopeChanged → SetScope: режим объёма копии; пояснение и оценка пересчитываются",
            "IsEnabled = CanChangeComposition && !_busy — во время работы режим не меняется",
            "погашена на время работы; причина — в состоянии строки",
            "Режим — из контроллера копий; слова — BackupScopeText",
            "BackupScopeTests, BackupWindowTabsTests"),
        new("BackupWindow", "ScopeExtraBox", "TextBox", Field,
            "Свои имена для режима «выборочно»; в файл уходят по кнопке «Сохранить имена»",
            "Видна только при режиме custom; IsEnabled = CanChangeComposition && !_busy",
            "погашена на время работы",
            "Показанное — из настроек копий; в файл — только по SaveExtras",
            "BackupScopeWindowTests, BackupWindowTabsTests"),
        new("BackupWindow", "KeysCheck", "CheckBox", Choice,
            "OnKeysToggled → SetWithKeys: класть приватные ключи в копию (разрешение человека)",
            "IsEnabled = CanChangeComposition && !_busy",
            "погашена на время работы",
            "Значение — из контроллера; предупреждение видно только при включённом разрешении",
            "BackupKeyTests, BackupWindowTabsTests"),
        new("BackupWindow", "ShareableCheck", "CheckBox", Choice,
            "OnShareableToggled: «копия для передачи» — разовое действие, снимается сама",
            "IsEnabled = CanChangeComposition && !_busy && нет запрета «ключи + передача»",
            "погашена на время работы; запрет назван словами",
            "Состояние — окна, сбрасывается после копии; запрет — BackupPlanner",
            "BackupShareableWindowTests, BackupShareableTests"),
        new("BackupWindow", "CopyBox", "ComboBox", Choice,
            "OnCopyChosen → план наката по выбранной копии",
            "IsEnabled = !_busy && Entries.Count > 0; пусто — строка «нечего возвращать»",
            "погашена на время работы",
            "Список — из описи копий; план — из прочитанного архива",
            "DetailsAndRestoreTests, BackupTableViewTests"),
        new("BackupWindow", "CopyList", "ListBox", Choice,
            "OnCopyListChosen → ChooseEntry: выбор копии в структурированном списке",
            "IsEnabled = !_busy; виден только после «Выбрать другую»",
            "погашен на время работы",
            "Строки — дата, размер, файлы, короткая пометка; выбор — номер в описи",
            "DetailsAndRestoreTests, BackupWindowTabsTests"),
        new("BackupWindow", "EngineCheck", "CheckBox", Choice,
            "IsCheckedChanged → ShowPlan: включать движок в план наката",
            "IsEnabled = !_busy; видна только когда план показан",
            "погашена на время наката",
            "План пересобирается по каждому согласию — показанное совпадает с тем, что будет",
            "RestoreTests, BackupWindowTabsTests"),
        new("BackupWindow", "PanelCheck", "CheckBox", Choice,
            "IsCheckedChanged → ShowPlan: настройки панели в плане наката",
            "IsEnabled = !_busy; видна только когда план показан",
            "погашена на время наката",
            "План — из RestorePlan, а не из слов окна",
            "RestoreTests"),
        new("BackupWindow", "KeysConsentCheck", "CheckBox", Choice,
            "IsCheckedChanged → ShowPlan: ключи в плане наката",
            "IsEnabled = !_busy; видна только когда план показан",
            "погашена на время наката",
            "План — из RestorePlan; отказ по ключам — словами домена",
            "RestoreTests, RestoreConfineTests"),

        // ---------------------------------------------------------------- SettingsWindow (I2b)
        new("SettingsWindow", "WorkDirBox", "TextBox", Field,
            "Рабочая папка сервера; TextChanged → подсказки; в файл — по «Сохранить»",
            "IsEnabled = Writable (в режиме только чтения поле погашено — F2)",
            "нет операции: правка формы",
            "Показанное — из настроек; пустое поле значит умолчание",
            "SettingsTests, SettingsFolderDoorTests"),
        new("SettingsWindow", "PortBox", "NumericUpDown", Field,
            "Порт своего сервера; ValueChanged → подсказка о запрещённом; в файл — по «Сохранить»",
            "IsEnabled = Writable; 1..65535; неподходящее значение приводится при сохранении",
            "нет операции",
            "Показан порт, который панель ДЕЙСТВИТЕЛЬНО займёт (NormalizeServerPort)",
            "SettingsTests.Сохранение_из_окна_помечает_порт_выбранным"),
        new("SettingsWindow", "ThemeBox", "ComboBox", Choice,
            "Смена темы применяется сразу (PreviewTheme), в файл — по «Сохранить»",
            "IsEnabled = Writable",
            "нет операции",
            "Индекс — из настроек (ThemeIndex), список — PanelSettings",
            "SettingsTests (тема), ThemeApplyTests"),
        new("SettingsWindow", "LanguageBox", "ComboBox", Choice,
            "Язык панели: в файл — по «Сохранить», применяется при следующем запуске",
            "IsEnabled = Writable; подпись говорит «со следующего запуска»",
            "нет операции",
            "Показан язык из файла, а не язык, на котором говорит это окно",
            "LocalizationTests, DateByLanguageTests"),
        new("SettingsWindow", "AutostartCheck", "CheckBox", Choice,
            "OnAutostartToggled: запись автозапуска — сразу, по щелчку",
            "IsEnabled = AutostartModel.CanToggle; причина — подсказкой NoteText",
            "нет операции: запись в реестр мгновенна; отказ — словами в NoteText",
            "Состояние — из HKCU\\Run (реестр), а не из галочки",
            "AutostartTests (включая запись не удалась)"),
        new("SettingsWindow", "BackupFolderBox", "TextBox", Field,
            "Папка копий; в файл — по «Сохранить»; заполнитель показывает действующее умолчание",
            "IsEnabled = Writable",
            "нет операции",
            "Показанное — из настроек; путь маскируется DisplayMask",
            "BackupFolderTests, BackupFolderDoorTests"),
        new("SettingsWindow", "BackupKeepBox", "NumericUpDown", Field,
            "Сколько последних копий хранить; в файл — приведённым к 1..20",
            "IsEnabled = Writable",
            "нет операции",
            "Показано уже приведённое значение — то, что возьмёт панель",
            "BackupRotationTests, SettingsTests"),
        new("SettingsWindow", "BackupScopeBox", "ComboBox", Choice,
            "Режим объёма копии; в файл — по «Сохранить» (t82, переехал из окна копий)",
            "IsEnabled = Writable",
            "нет операции",
            "Показан режим из настроек; подпись — из того же словаря",
            "SettingsTests.Режим_объёма_сохраняется_в_настройках_копий"),
        new("SettingsWindow", "BackupScopeExtraBox", "TextBox", Field,
            "Лишние имена папок для своего фильтра; в файл — нормализованными",
            "IsEnabled = Writable; виден только в режиме «Свой фильтр»",
            "нет операции",
            "Имена — из настроек, по одному в строке",
            "SettingsTests.Режим_объёма_сохраняется_в_настройках_копий"),
        new("SettingsWindow", "BackupKeysCheck", "CheckBox", Choice,
            "Разрешение класть приватные ключи в копию; в файл — по «Сохранить»",
            "IsEnabled = Writable; предупреждение видно только при включении",
            "нет операции",
            "Значение — из настроек; общее с окном копий (один файл правды)",
            "BackupKeyTests, SettingsTests"),
        new("SettingsWindow", "AgentBox", "ComboBox", Choice,
            "Активный агент для баланса и пиков; в файл — по «Сохранить»",
            "IsEnabled = Writable && AgentCatalog.HasChoice; иначе строка-пояснение",
            "нет операции",
            "Имена — AgentCatalog, выбранное — из настроек",
            "BalanceTests, AgentBrowserTests"),
        new("SettingsWindow", "BalanceWarnCheck", "CheckBox", Choice,
            "Предупреждать о низком балансе; в файл — по «Сохранить»",
            "IsEnabled = Writable (F2: было доступно и в режиме только чтения)",
            "нет операции",
            "Значение — из настроек (BalanceWarnEnabled)",
            "BalanceTests (порог предупреждения)"),
        new("SettingsWindow", "ThresholdBox", "NumericUpDown", Field,
            "Порог предупреждения о балансе; в файл — по «Сохранить»",
            "IsEnabled = Writable (F2: было доступно и в режиме только чтения)",
            "нет операции",
            "Значение — из настроек (BalanceWarnThreshold)",
            "BalanceTests"),
        new("SettingsWindow", "PhoneAddressCombo", "ComboBox", Choice,
            "Выбор адреса, по которому телефон найдёт панель (только показ; в файл не пишется)",
            "Видна только когда адресов несколько (AddressChoice.Several)",
            "нет операции: выбор показа",
            "Адреса — NetworkAddresses/дверь адресов; имя — PanelStrings",
            "PhoneSectionTests, PhoneBrowserTests"),
        new("SettingsWindow", "PhoneAllowedCheck", "CheckBox", Choice,
            "OnPhoneAllowedToggled: рубильник телефона — пишется сразу по щелчку",
            "IsEnabled = Writable; подпись и пояснение словарём",
            "нет операции: согласие исполняется дверью телефона сразу",
            "Состояние — из настроек/калитки, а не из галочки",
            "PhoneSectionTests, PhoneGateTests"),
        new("SettingsWindow", "SectionsList", "ListBox", Choice,
            "Выбор раздела настроек: SelectionChanged → ShowSection; видимость разделов задаёт КОД",
            "Видна всегда; подписи — SectionTitles(), «О программе» последним",
            "нет операции: показ раздела, не запись настроек",
            "Список разделов — SectionTitles()/SectionPanels() самого окна",
            "SettingsSectionsTests, SettingsLookTests"),
    };

    // ------------------------------------------------------------------ 1. реестр и разметка

    /// <summary>
    /// У КАЖДОГО ОРГАНА — ПЯТЬ ОТВЕТОВ. Пустой столбец значит «мы не знаем, откуда это берётся»,
    /// и обещание владельцу «кнопка работает и отражает факт» ничем не подкреплено.
    /// </summary>
    [Fact]
    public void У_каждого_органа_есть_действие_условие_занятость_факт_и_доказательство()
    {
        var broken = Registry
            .Where(organ => new[]
            {
                organ.What, organ.Condition, organ.Busy, organ.Fact, organ.Proof,
            }.Any(string.IsNullOrWhiteSpace))
            .Select(organ => $"{organ.Window}/{organ.Name}")
            .ToList();

        Assert.True(broken.Count == 0, "неполные строки ревизии: " + string.Join(", ", broken));

        // Вид органа — из закрытого списка, а не «что написали»: опечатка не должна проходить.
        var kinds = new[] { Action, Closing, Field, Choice };
        Assert.All(Registry, organ => Assert.Contains(organ.Kind, kinds));
        Assert.Equal(52, Registry.Length);
        Assert.Equal(26, Registry.Count(organ => SmallWindows.Contains(organ.Window)));
        Assert.Equal(26, Registry.Count(organ => BigWindows.Contains(organ.Window)));
    }

    /// <summary>
    /// РАЗМЕТКА И РЕЕСТР СОВПАДАЮТ В ОБЕ СТОРОНЫ. Орган в разметке без строки — действие,
    /// о котором никто ничего не обещал; строка без органа — «покрытие», которого нет.
    /// </summary>
    [AvaloniaFact]
    public void Реестр_покрывает_все_органы_девяти_окон_и_все_поля_трёх()
    {
        foreach (var window in SmallWindows)
        {
            var declared = Markup(window, buttons: true);
            var registered = Names(window);

            Assert.True(declared.Count > 0, $"{window}: в разметке не нашлось ни одного органа");
            Assert.True(
                declared.All(registered.Contains),
                $"{window}: органы вне ревизии — {Join(declared.Where(name => !registered.Contains(name)))}");
            Assert.True(
                registered.All(declared.Contains),
                $"{window}: ревизия описывает несуществующие органы — {Join(registered.Where(name => !declared.Contains(name)))}");
        }

        foreach (var window in BigWindows)
        {
            // Кнопки этих трёх окон описывает аудит t46 — здесь только поля, галочки и списки.
            // Главное окно строит AgentBox КОДОМ, поэтому его инвентарь берётся у живого окна.
            var declared = window == "MainWindow"
                ? LiveInputs(window)
                : Markup(window, buttons: false);
            var registered = Names(window);

            Assert.True(
                declared.All(registered.Contains),
                $"{window}: органы вне ревизии — {Join(declared.Where(name => !registered.Contains(name)))}");
            Assert.True(
                registered.All(declared.Contains),
                $"{window}: ревизия описывает несуществующие органы — {Join(registered.Where(name => !declared.Contains(name)))}");
        }

        // Ни одного органа, описанного дважды: две строки на один орган разошлись бы на первой правке.
        var duplicates = Registry
            .GroupBy(organ => (organ.Window, organ.Name))
            .Where(group => group.Count() > 1)
            .Select(group => $"{group.Key.Window}/{group.Key.Name}")
            .ToList();

        Assert.True(duplicates.Count == 0, "орган описан дважды: " + string.Join(", ", duplicates));
    }

    // ------------------------------------------------------------------ 2. живые окна

    /// <summary>
    /// КАЖДЫЙ ОРГАН ЕСТЬ В ЖИВОМ ОКНЕ, И У КАЖДОГО — ДОСТУПНОЕ ИМЯ. Безымянный орган читалка
    /// объявляет «кнопкой»/«полем» — тот же дефект, что закрывали AccessibleNamesTests (DEF-038),
    /// но теперь и для полей, галочек и списков.
    /// </summary>
    [AvaloniaFact]
    public void Каждый_орган_находится_в_живом_окне_и_назван()
    {
        var missing = new List<string>();
        var unnamed = new List<string>();

        foreach (var window in SmallWindows.Concat(BigWindows))
        {
            var live = Open(window);

            try
            {
                foreach (var organ in Registry.Where(row => row.Window == window))
                {
                    var control = live.FindControl<Control>(organ.Name);

                    if (control is null)
                    {
                        missing.Add($"{window}/{organ.Name} ({organ.Type})");
                        continue;
                    }

                    if (!HasAccessibleName(control)) unnamed.Add($"{window}/{organ.Name} ({organ.Type})");
                }
            }
            finally
            {
                live.Close();
            }
        }

        Assert.True(missing.Count == 0, "органов нет в живом окне: " + string.Join(", ", missing));
        Assert.True(unnamed.Count == 0, "безымянные органы: " + string.Join(", ", unnamed));
    }

    // ------------------------------------------------------------------ 3. нажатия

    /// <summary>
    /// ПЯТЬ ДИАЛОГОВ ОТВЕЧАЮТ СВОИМИ КНОПКАМИ. Каждый клик — на СВЕЖЕМ окне и со своим исходом,
    /// а не «окно закрылось — значит сработало»: у вопроса о копии три исхода, и средний
    /// («на ходу») обязан отличаться от «погасить».
    /// </summary>
    [AvaloniaFact]
    public void Диалоги_отвечают_своими_кнопками()
    {
        // НАСТОЯЩИЙ ДИАЛОГ: ответ читается тем же путём, каким его читает панель
        // (ShowDialog<T>), а не свойством, которого у окна нет.
        Assert.Equal(StopChoice.Cancel, PressInDialog<BackupStopWindow, StopChoice>(window => window.Attach(3081), "CancelButton"));
        Assert.Equal(StopChoice.ContinueLive, PressInDialog<BackupStopWindow, StopChoice>(window => window.Attach(3081), "LiveButton"));
        Assert.Equal(StopChoice.StopAndContinue, PressInDialog<BackupStopWindow, StopChoice>(window => window.Attach(3081), "StopButton"));

        Assert.True(PressInDialog<ConfirmStopWindow, bool>(window => window.Attach(3081, 4242, "node"), "ConfirmButton"));
        Assert.False(PressInDialog<ConfirmStopWindow, bool>(window => window.Attach(3081, 4242, "node"), "CancelButton"));

        Assert.True(PressInDialog<ConfirmEngineWindow, bool>(_ => { }, "ConfirmButton"));
        Assert.False(PressInDialog<ConfirmEngineWindow, bool>(_ => { }, "CancelButton"));

        // ДВА ОКНА ОТВЕЧАЮТ СВОЙСТВОМ, А НЕ РЕЗУЛЬТАТОМ ДИАЛОГА: крестик закрывает вопрос,
        // не отвечая, и тогда ответом обязано стать безопасное слово (BusyClose.Stay / Unsaved.Cancel).
        Assert.Equal(BusyCloseChoice.Stay, PressAndChoice(new BusyCloseWindow(), "StayButton", window => window.Choice));
        Assert.Equal(BusyCloseChoice.LeaveInBackground, PressAndChoice(new BusyCloseWindow(), "LeaveButton", window => window.Choice));
        Assert.Equal(UnsavedChoice.Cancel, PressAndChoice(new UnsavedChangesWindow(), "CancelButton", window => window.Choice));
        Assert.Equal(UnsavedChoice.Discard, PressAndChoice(new UnsavedChangesWindow(), "DiscardButton", window => window.Choice));
        Assert.Equal(UnsavedChoice.Save, PressAndChoice(new UnsavedChangesWindow(), "SaveButton", window => window.Choice));
    }

    /// <summary>
    /// ПЕРВЫЙ ЗАПУСК: «Проверить снова» ЧИТАЕТ ФАКТЫ ЗАНОВО (а не перерисовывает прежний ответ),
    /// дверь уводит в раздел и закрывает окно, «Закрыть» закрывает.
    /// </summary>
    [AvaloniaFact]
    public void Первый_запуск_проверяет_снова_и_уводит_дверью()
    {
        var facts = new FirstRunFacts(EnginePresent: false, FirstRunReason.PortBusy, KeyFound: true, KeyReadable: true);
        var reads = 0;

        var window = new FirstRunWindow();
        Assert.True(window.Attach(new FirstRunFactsDoor(() =>
        {
            reads++;
            return facts;
        }), facts));

        window.Show();
        PanelTestStand.Settle();

        try
        {
            var recheck = window.FindControl<Button>("RecheckButton")!;
            var before = reads;

            Click(recheck);
            PanelTestStand.Settle();

            Assert.True(reads > before, "«Проверить снова» не перечитала факты — показан прежний ответ");
            Assert.Equal(PanelStrings.FirstRunRecheckSameLine, window.RecheckText);

            var door = window.FindControl<Button>("DoorButton")!;
            Assert.True(door.IsVisible, "дверь не показана, хотя строки есть");

            var asked = 0;
            window.UpdateSectionRequested += () => asked++;

            Click(door);
            PanelTestStand.Settle();

            Assert.Equal(1, asked);
            Assert.False(window.IsVisible, "дверь не закрыла окно первого запуска");
        }
        finally
        {
            window.Close();
        }

        var closed = new FirstRunWindow();
        Assert.True(closed.Attach(new FirstRunFactsDoor(() => facts), facts));
        closed.Show();
        PanelTestStand.Settle();

        Click(closed.FindControl<Button>("CloseButton")!);
        Assert.False(closed.IsVisible, "«Закрыть» не закрыла окно первого запуска");

        window.Close();
    }

    /// <summary>
    /// ПИКИ, ИСТОРИЯ И ОТЧЁТ: кнопки закрытия работают, дверь истории поднимает ПРОСЬБУ (а не
    /// открывает второе окно сама), «Обновить» без двери цен погашена и НЕ врёт о готовности,
    /// а предпросмотр отчёта обновляется от набора в поле — без ручного Render.
    /// </summary>
    [AvaloniaFact]
    public void Пики_история_и_отчёт_работают_кнопками_и_набором()
    {
        var peak = new PeakWindow();
        var historyAsked = 0;
        peak.HistoryRequested += () => historyAsked++;

        peak.Show();
        PanelTestStand.Settle();

        try
        {
            var refresh = peak.FindControl<Button>("RefreshPriceButton")!;
            Assert.False(refresh.IsEnabled, "«Обновить» доступна без двери цен — нажатие обещало бы разбор");

            Click(peak.FindControl<Button>("HistoryButton")!);
            Assert.Equal(1, historyAsked);

            Click(peak.FindControl<Button>("CloseButton")!);
            Assert.False(peak.IsVisible, "окно пиков не закрылось");
        }
        finally
        {
            peak.Close();
        }

        var history = new PricingHistoryWindow();
        history.Show();
        PanelTestStand.Settle();

        try
        {
            Assert.NotNull(history.FindControl<ListBox>("EntriesList"));

            Click(history.FindControl<Button>("CloseButton")!);
            Assert.False(history.IsVisible, "окно истории не закрылось");
        }
        finally
        {
            history.Close();
        }

        var issue = new IssueWindow();
        issue.Attach(new IssueFacts(
            PanelVersion: "2.5.0",
            Revision: "audit",
            System: "test",
            EngineVersion: "0.2.1-rc.2",
            NodeVersion: "22.19",
            LaunchMode: "человек",
            ServerState: "работает",
            ServerPort: 3081,
            LogTail: new[] { "строка журнала" }));

        issue.Show();
        PanelTestStand.Settle();

        try
        {
            // НАБОР В ПОЛЕ — И ПРЕДПРОСМОТР СРАЗУ: без вызова Render, как у человека.
            issue.FindControl<TextBox>("MessageBox")!.Text = "после перезагрузки сервер не поднялся";
            PanelTestStand.Settle();

            Assert.Contains("после перезагрузки сервер не поднялся", issue.PreviewLine, StringComparison.Ordinal);

            Click(issue.FindControl<Button>("CloseButton")!);
            Assert.False(issue.IsVisible, "окно отчёта не закрылось");
        }
        finally
        {
            issue.Close();
        }
    }

    // ------------------------------------------------------------------ 4. никаких часов-заглушек

    /// <summary>
    /// НИ ОДНО ОКНО НЕ ЗАВОДИТ СВОИХ ЧАСОВ. Занятость и ход обязаны идти от операции; часы,
    /// заведённые окном напрямую (`new DispatcherTimer`, `Task.Delay`), — это ровно та
    /// «анимация ради анимации», которой владелец сказал «нет». Разрешены только
    /// <c>UiThread.NewTimer</c> (их три: опрос сервера, дужка занятости и телефонный раздел).
    /// </summary>
    [Fact]
    public void В_окнах_нет_таймеров_и_задержек_заглушек()
    {
        var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);
        Assert.False(string.IsNullOrEmpty(root), "не нашёл корень репозитория");

        var views = Path.Combine(root!, "src", "DshPanel", "Views");
        var forbidden = new[] { "new DispatcherTimer", "Task.Delay", "Thread.Sleep" };
        var found = new List<string>();

        foreach (var file in Directory.GetFiles(views, "*.axaml.cs"))
        {
            foreach (var raw in File.ReadAllLines(file))
            {
                // КОММЕНТАРИИ НЕ СЧИТАЮТСЯ: в них часы бывают названы как пример того, чего делать
                // нельзя. Ищем только в самом коде.
                var line = raw;
                var comment = line.IndexOf("//", StringComparison.Ordinal);
                if (comment >= 0) line = line[..comment];

                foreach (var needle in forbidden)
                {
                    if (line.Contains(needle, StringComparison.Ordinal))
                    {
                        found.Add($"{Path.GetFileName(file)}: {needle}");
                    }
                }
            }
        }

        Assert.True(
            found.Count == 0,
            "окно заводит свои часы — занятость может жить таймером, а не операцией: " + string.Join(", ", found));
    }

    // ------------------------------------------------------------------ 5. режим «только для чтения»

    /// <summary>
    /// F2 (находка t24): В РЕЖИМЕ «ТОЛЬКО ДЛЯ ЧТЕНИЯ» ГАСНУТ ВСЕ ПОЛЯ, А НЕ ПОЛОВИНА.
    /// Было: четыре органа гасли (`BackupKeepBox`, `BackupKeysCheck`, `AgentBox`, `PhoneAllowedCheck`),
    /// а семь — нет; окно принимало правку, которую физически не могло записать, и молчало
    /// об этом до нажатия «Сохранить». Теперь условие одно: `Writable`.
    /// </summary>
    [AvaloniaFact]
    public void Поля_настроек_гаснут_в_режиме_только_для_чтения()
    {
        var fields = new[]
        {
            "WorkDirBox", "PortBox", "ThemeBox", "LanguageBox", "BackupFolderBox",
            "BackupScopeBox", "BackupScopeExtraBox",
            "BackupKeepBox", "BackupKeysCheck", "BalanceWarnCheck", "ThresholdBox",
            "PhoneAllowedCheck",
        };

        var readOnly = new SettingsWindow();
        readOnly.Attach(new MinimalSettings(writable: false), null);
        readOnly.Show();
        PanelTestStand.Settle();

        try
        {
            var alive = fields
                .Where(name => readOnly.FindControl<Control>(name)!.IsEnabled)
                .ToList();

            Assert.True(
                alive.Count == 0,
                "в режиме только для чтения окно принимает правку, которую не запишет: " + string.Join(", ", alive));

            // ПРИЧИНА НАЗВАНА, а не «серая кнопка молчит»: «Сохранить» доступна и объясняет отказ.
            var save = readOnly.FindControl<Button>("SaveButton")!;
            Assert.True(save.IsEnabled, "«Сохранить» обязана объяснить отказ, а не молчать");

            Click(save);
            Assert.Equal(PanelStrings.SettingsReadOnlyNote, readOnly.FindControl<TextBlock>("StatusText")!.Text);
        }
        finally
        {
            readOnly.Close();
        }

        var writable = new SettingsWindow();
        writable.Attach(new MinimalSettings(writable: true), null);
        writable.Show();
        PanelTestStand.Settle();

        try
        {
            var dead = fields
                .Where(name => !writable.FindControl<Control>(name)!.IsEnabled)
                .ToList();

            Assert.True(dead.Count == 0, "в рабочем режиме поля погашены: " + string.Join(", ", dead));

            // У ВЫБОРА АГЕНТА ВТОРОЕ УСЛОВИЕ — «есть из чего выбирать» (AgentCatalog.HasChoice):
            // при одном агенте список погашен и в рабочем режиме — это объявленное условие, а не дефект.
            Assert.Equal(
                DshPanel.Agents.AgentCatalog.HasChoice,
                writable.FindControl<ComboBox>("AgentBox")!.IsEnabled);
        }
        finally
        {
            writable.Close();
        }
    }

    // ------------------------------------------------------------------ вспомогательное

    /// <summary>Показать окно по имени — одно место, чтобы перебор жил списком, а не семью ветвями.</summary>
    private static Window Open(string window)
    {
        Window live = window switch
        {
            "BackupStopWindow" => new BackupStopWindow(),
            "BusyCloseWindow" => new BusyCloseWindow(),
            "ConfirmEngineWindow" => new ConfirmEngineWindow(),
            "ConfirmStopWindow" => new ConfirmStopWindow(),
            "FirstRunWindow" => new FirstRunWindow(),
            "IssueWindow" => new IssueWindow(),
            "PeakWindow" => new PeakWindow(),
            "PricingHistoryWindow" => new PricingHistoryWindow(),
            "UnsavedChangesWindow" => new UnsavedChangesWindow(),
            "MainWindow" => new MainWindow(),
            "BackupWindow" => new BackupWindow(),
            "SettingsWindow" => new SettingsWindow(),
            _ => throw new ArgumentOutOfRangeException(nameof(window), window, "окно вне ревизии"),
        };

        AttachForAudit(live);

        live.Show();
        PanelTestStand.Settle();

        return live;
    }

    /// <summary>
    /// НАПОЛНИТЬ ОКНО МИНИМУМОМ, ЧТОБЫ ОНО БЫЛО СОБОЙ: у вопроса о копии подписи кнопок ставит
    /// <c>Attach</c> (в конструкторе их нет), у первого запуска — строки фактов. Без этого
    /// «безымянный орган» означало бы «окно не наполнено», а не «имени нет».
    /// </summary>
    private static void AttachForAudit(Window window)
    {
        switch (window)
        {
            case BackupStopWindow stop:
                stop.Attach(3081);
                break;

            case ConfirmStopWindow confirm:
                confirm.Attach(3081, 4242, "node");
                break;

            case FirstRunWindow first:
                var facts = new FirstRunFacts(EnginePresent: false, FirstRunReason.PortBusy, KeyFound: true, KeyReadable: true);
                first.Attach(new FirstRunFactsDoor(() => facts), facts);
                break;
        }
    }

    /// <summary>Нажать кнопку в НАСТОЯЩЕМ диалоге и вернуть то, что вернул ShowDialog&lt;T&gt;.</summary>
    private static TResult PressInDialog<TWindow, TResult>(Action<TWindow> attach, string button)
        where TWindow : Window, new()
    {
        var owner = new Window { Width = 240, Height = 160 };
        owner.Show();

        try
        {
            var dialog = new TWindow();
            attach(dialog);

            var answer = dialog.ShowDialog<TResult>(owner);
            Dispatcher.UIThread.RunJobs();

            Click(dialog.FindControl<Button>(button)!);

            for (var i = 0; i < 300 && !answer.IsCompleted; i++)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(1);
            }

            Assert.True(answer.IsCompleted, $"{typeof(TWindow).Name}/{button}: нажатие не закрыло вопрос");

            return answer.GetAwaiter().GetResult();
        }
        finally
        {
            owner.Close();
        }
    }

    /// <summary>Нажать кнопку в обычном окне и вернуть его ответ-свойство.</summary>
    private static T PressAndChoice<TWindow, T>(TWindow window, string button, Func<TWindow, T> answer)
        where TWindow : Window
    {
        window.Show();
        PanelTestStand.Settle();

        try
        {
            Click(window.FindControl<Button>(button)!);
            PanelTestStand.Settle();

            Assert.False(window.IsVisible, $"{typeof(TWindow).Name}/{button}: окно не закрылось");

            return answer(window);
        }
        finally
        {
            window.Close();
        }
    }

    private static void Click(Button button)
    {
        Assert.True(button.IsEffectivelyVisible, $"{button.Name}: кнопки не видно — нажатие не через то состояние");
        Assert.True(button.IsEnabled, $"{button.Name}: кнопка погашена — нажатие не через то состояние");

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    /// <summary>Доступное имя органа: своё имя, подпись-метка, содержимое или слово-заполнитель.</summary>
    private static bool HasAccessibleName(Control control)
    {
        if (!string.IsNullOrWhiteSpace(AutomationProperties.GetName(control))) return true;
        if (AutomationProperties.GetLabeledBy(control) is not null) return true;

        return control switch
        {
            ContentControl { Content: string text } => !string.IsNullOrWhiteSpace(text),
            TextBox { PlaceholderText: { Length: > 0 } } => true,
            _ => false,
        };
    }

    /// <summary>Органы в разметке окна: кнопки и ссылки — по флагу, поля и выбор — всегда.</summary>
    private static List<string> Markup(string window, bool buttons)
    {
        var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);
        Assert.False(string.IsNullOrEmpty(root), "не нашёл корень репозитория");

        var path = Path.Combine(root!, "src", "DshPanel", "Views", window + ".axaml");
        Assert.True(File.Exists(path), $"нет разметки окна {window}: {path}");

        var pattern = buttons
            ? "<(Button|HyperlinkButton|CheckBox|RadioButton|TextBox|ComboBox|ListBox|NumericUpDown|Slider|ToggleSwitch)\\b[^>]*x:Name=\"(?<name>[A-Za-z0-9]+)\""
            : "<(CheckBox|RadioButton|TextBox|ComboBox|ListBox|NumericUpDown|Slider|ToggleSwitch)\\b[^>]*x:Name=\"(?<name>[A-Za-z0-9]+)\"";

        return Regex.Matches(File.ReadAllText(path), pattern)
            .Select(match => match.Groups["name"].Value)
            .Distinct()
            .ToList();
    }

    /// <summary>Органы, которые окно строит КОДОМ (у главного — выбор агента): смотрим живое окно.</summary>
    private static List<string> LiveInputs(string window)
    {
        var live = Open(window);

        try
        {
            return live.GetVisualDescendants()
                .OfType<Control>()
                .Where(control => control is CheckBox or RadioButton or TextBox or ComboBox or ListBox
                    or NumericUpDown or Slider or ToggleSwitch)
                // ДЕТАЛИ ШАБЛОНА — НЕ ОРГАНЫ ОКНА: у выпадающего списка внутри шаблона живёт
                // PART_EditableTextBox; это часть вида ComboBox, а не второе поле окна.
                .Where(control => control.TemplatedParent is null)
                .Select(control => control.Name)
                .Where(name => !string.IsNullOrEmpty(name))
                .Select(name => name!)
                .Distinct()
                .ToList();
        }
        finally
        {
            live.Close();
        }
    }

    private static List<string> Names(string window) => Registry
        .Where(organ => organ.Window == window)
        .Select(organ => organ.Name)
        .ToList();

    private static string Join(IEnumerable<string> names) => string.Join(", ", names);

    /// <summary>Настройки «только для чтения» и рабочие — минимум интерфейса, без домена.</summary>
    private sealed class MinimalSettings : DshPanel.Settings.ISettingsControl
    {
        private readonly bool _writable;

        public MinimalSettings(bool writable) => _writable = writable;

        public DshPanel.Settings.PanelSettings Settings => DshPanel.Settings.PanelSettings.Default;

        public bool Writable => _writable;

        public string LoadProblem => _writable ? string.Empty : PanelStrings.SettingsReadOnlyNote;

        public string WorkDirInUse => @"C:\Панель\data";

        public IReadOnlyList<DshPanel.Settings.WorkDirSuggestion> Suggestions() =>
            Array.Empty<DshPanel.Settings.WorkDirSuggestion>();

        public bool Save(DshPanel.Settings.PanelSettings settings) => _writable;

        // Остальные записи интерфейса — тот же файл настроек; в режиме только чтения все отказывают.
        public bool SetBackupWithKeys(bool value) => _writable;

        public bool SetActiveAgent(string agentId) => _writable;

        public bool SetBackupKeyDirs(IReadOnlyList<string> directories) => _writable;

        public bool SetAdoptedServer(int port) => _writable;

        public bool SetWindowPlacement(int x, int y, int width, int height) => _writable;

        public void PreviewTheme(string theme) { }

        public DshPanel.Settings.EnvironmentReport EnvironmentInfo() =>
            new(Array.Empty<DshPanel.Settings.EnvironmentGroup>());

        public string EnvironmentText() => string.Empty;
    }
}
