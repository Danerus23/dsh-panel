using System.Globalization;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Markup.Xaml;
using Avalonia.Automation;
using Avalonia.Threading;
using DshPanel.Backup;
using DshPanel.Localization;
using DshPanel.Restore;
using DshPanel.Server;
using DshPanel.Shell;

namespace DshPanel.Views;

/// <summary>
/// ОКНО «РЕЗЕРВНОЕ КОПИРОВАНИЕ» — два дела двумя вкладками: «Копии» и «Восстановление»
/// (слово владельца 19.11.2026: «Да, две вкладки»; итог вида — `_team\bad-day\design-itog.md`).
///
/// Три правила, по которым это окно устроено, и каждое выросло из случая:
///
/// 1. **Окно ничего не решает само.** Что можно, что нельзя и куда что ляжет — знает
///    <see cref="IBackupControl"/> и движки под ним; здесь только раскладка строк и нажатия.
///    Поэтому поведение проверяется без экрана (тесты модели окна и кадра), а не глазами.
/// 2. **Работа идёт в ФОНЕ.** Полная копия — это сотни мегабайт и минуты; синхронный вызов
///    заморозил бы окно, и человек решил бы, что панель повисла. Пока идёт копия или накат,
///    кнопки заблокированы, а строка состояния говорит, чего ждём.
/// 3. **Ничего не меняется, пока человек не нажал.** Выбор копии только ЧИТАЕТ её
///    (<see cref="RestoreEngine.Plan"/>): человек должен видеть, что именно он собирается
///    наложить, — правило v1, оплаченное накатом вслепую.
///
/// ⚠️ **Чего здесь нет и почему.**
/// * Кнопки «Восстановить из этой копии» — на утверждённом кадре `v-c` её нет, владелец её
///   не видел, а новый орган без кадра — тихая правка вида (`05-triggers.md` §4.3). Дверь одна:
///   вкладка «Восстановление» с выбором копии.
/// * Прокрутки «подвести план к глазам» (`BringIntoView`) — план больше не живёт под списком:
///   он первый на своей вкладке, и подводить к нему нечего. Причина, по которой эта прокрутка
///   существовала, устранена самим видом, а не спрятана.
/// * Галочки «гасить сервер перед копией». Это не настройка, а решение каждый раз: панель
///   спрашивает отдельным окном (<see cref="BackupStopWindow"/>), потому что сессии пишет живой
///   процесс, и «копия на ходу» — допущение, а не режим работы.
/// </summary>
public partial class BackupWindow : Window
{
    private IBackupControl? _backups;
    private IServerControl? _server;
    private RestorePlan? _plan;
    private bool _busy;

    /// <summary>
    /// ИДЁТ ПОСТРОЕНИЕ ПЛАНА (t31). Защита от рекурсии: `ShowPlan()` в конце зовёт `Render()`,
    /// а `Render()` теперь сам строит план, если его нет. Без флага это был бы бесконечный вызов
    /// там, где `PlanRestore` вернул `null` (папка нечитаема, копия исчезла между чтениями).
    /// </summary>
    private bool _planBuilding;

    /// <summary>Итог последнего наката — карточка «Чем кончилось» на вкладке восстановления.</summary>
    private RestoreOutcome? _result;

    /// <summary>
    /// ИДЁТ СНЯТИЕ КОПИИ — от этой операции живёт полоса хода (макет backup/04). Свой флаг, а не
    /// <c>_busy</c>: занятость бывает и у наката, и у ремонта, а полоса копии — только у копии.
    /// </summary>
    private bool _copyRunning;

    /// <summary>
    /// ЧТО ПОКАЗЫВАЕТ ПЛАШКА ИТОГА СНЯТИЯ (макет backup/05): заголовок, ОДНА строка и подсказка
    /// со служебными пояснениями. Пусто — плашки нет; выставляется только успешной копией.
    /// </summary>
    private CopyView? _copyView;

    /// <summary>Готовый вид плашки итога: что написать и что сказать подсказкой.</summary>
    private sealed record CopyView(string Title, string Line, string Tip);

    /// <summary>
    /// ДВЕРЬ РЕМОНТА (S01) — приходит от `App` тем же путём, что у раздела «Обновление»
    /// (`IEngineUpdateSection.Repair`). <c>null</c> — ремонта в этом запуске нет (прогон проверки,
    /// кадр); тогда отказ «сначала ремонт» показывается БЕЗ кнопки, а не с мёртвой.
    /// </summary>
    private Func<string>? _repairEngine;

    /// <summary>
    /// ДВЕРЬ СВЕРКИ СЕРВЕРА DSH (S01) — читает запись «что стоит» и проверенный набор.
    /// Спрашивается не на каждой отрисовке (это чтение диска), а на входе в окно и после ремонта.
    /// <c>null</c> — берётся последний известный ответ (<see cref="EngineHealthReport.Last"/>).
    /// </summary>
    private Func<EngineHealthReport>? _healthCheck;

    /// <summary>Последний прочитанный ответ о здоровье сервера DSH — для строки готовности и отказа.</summary>
    private EngineHealthReport _health = EngineHealthReport.Unknown;

    /// <summary>
    /// Что сейчас показано в таблице копий. Нужно, чтобы не пересобирать её зря: пересборка теряет
    /// выбор, а он будит <see cref="ShowPlan"/>, который снова зовёт <see cref="Render"/>.
    /// </summary>
    private string[] _listedSignatures = Array.Empty<string>();

    /// <summary>
    /// Номер выбранной строки таблицы, <c>-1</c> — не выбрано. Живёт ЗДЕСЬ, а не в таблице: у окна
    /// и таблицы не должно быть двух правд о том, что выбрано.
    ///
    /// ⚠️ Выбор строки НИЧЕГО не восстанавливает и больше ничего не «раскрывает»: план живёт
    /// на другой вкладке, и строка только выбирает копию (решение вида В).
    /// </summary>
    private int _selectedIndex = -1;

    /// <summary>Номер РАСКРЫТОЙ строки копии (-1 — ни одной): второй уровень списка.</summary>
    private int _expandedIndex = -1;

    /// <summary>С каким раскрытием собран список: расхождение — причина пересобрать строки.</summary>
    private int _listedExpanded = -1;
    /// <summary>
    /// Галочку состава копии ставит и код (при показе состояния), и человек. Без этого
    /// предохранителя показ состояния сам поднимал бы событие и панель записывала бы в настройки
    /// то, что только что прочитала, — та же грабля, что была у автозапуска.
    /// </summary>
    private bool _updatingKeys;

    /// <summary>
    /// Тот же предохранитель для галочки «копия для передачи»: показ состояния окна не должен
    /// выглядеть как действие человека.
    /// </summary>
    private bool _updatingShareable;

    /// <summary>
    /// Тот же предохранитель для выпадающего выбора копии: окно само ставит выбор, и этот показ
    /// не должен выглядеть как выбор человека (иначе план пересобирался бы круг за кругом).
    /// </summary>
    private bool _updatingCopy;

    /// <summary>
    /// «ЭТА КОПИЯ — ДЛЯ ПЕРЕДАЧИ»: РАЗОВОЕ состояние ОКНА, а не настройка. Решение владельца
    /// 27.09.2026 (п. 11 <c>docs\DESIGN.md</c>): *«функция по созданию копии и передачи кому-либо
    /// смешалась с настройками резервных копий, хотя это просто отдельная фича»*. Живёт здесь и
    /// только здесь: ночные копии её не наследуют вовсе, а после снятия копии она снимается САМА.
    /// </summary>
    private bool _shareable;

    /// <summary>
    /// ДЛЯ ЧЕГО СПРАШИВАЕМ ПРО СЕРВЕР: копия или восстановление (S11, BAD-DAY B).
    /// От этого зависят слова вопроса и подписи кнопок: при накате человек не «снимает копию»,
    /// а восстанавливает.
    /// </summary>
    private BackupPurpose _purpose = BackupPurpose.Copy;

    /// <summary>
    /// Тот же предохранитель для списка режимов объёма: <see cref="RenderScope"/> ставит выбор
    /// по значению из настроек, и без флага этот показ выглядел бы как выбор человека.
    /// </summary>
    private bool _updatingScope;

    /// <summary>
    /// Посчитанные размеры по режимам: обход дерева небыстрый, а режим человек щёлкает туда-сюда.
    /// Ключ — режим, значение — «сколько байт»; <c>null</c> значит «посчитать не удалось».
    /// </summary>
    private readonly Dictionary<BackupScope, long?> _estimates = new();

    /// <summary>Какой режим считается прямо сейчас (чтобы не запустить второй обход того же дерева).</summary>
    private BackupScope? _estimating;

    /// <summary>
    /// Что окно САМО положило в поле лишних имён (<c>null</c> — ещё ничего не клало). Нужно, чтобы
    /// отличить показ состояния от правки человека: замер размера заканчивается в фоне в любой
    /// момент, и до этой проверки его перерисовка СТИРАЛА набранные имена.
    /// </summary>
    private string? _shownExtras;

    /// <summary>Окно показано человеку. До показа замер размера не запускается вовсе.</summary>
    private bool _opened;

    /// <summary>Окно закрыто. Ответ фонового замера после этого рисовать нечего.</summary>
    private bool _closed;

    /// <summary>
    /// РАЗРЕШЕНО ЗАКРЫТЬСЯ — после ответа «оставить в фоне» (DEF-045, 2.4.0).
    /// Пока копия идёт, закрытие НЕ происходит сразу: <c>OnClosing</c> отменяет его и задаёт
    /// вопрос. Флаг ставится ровно на ответе «оставить в фоне».
    /// </summary>
    private bool _allowClose;

    /// <summary>Вопрос уже задаётся — второй щелчок по крестику не поднимает второй вопрос.</summary>
    private bool _askingBusyClose;

    /// <summary>
    /// Подстановка ответа на вопрос «закрыть, пока идёт копия?» для проверок без экрана: диалог
    /// в прогоне показать некому. Пусто — спрашиваем настоящим окном (<see cref="BusyCloseWindow"/>).
    /// </summary>
    internal Func<BusyCloseChoice>? BusyCloseForTests { get; set; }

    /// <summary>Сколько раз окно спросило про закрытие во время копии (для проверок).</summary>
    internal int BusyCloseAsked { get; private set; }

    /// <summary>
    /// СВОЯ нитка интерфейса, взятая при постройке окна (Н-1, задача D3 цикла 2.1.2).
    ///
    /// ⚠️ Спрашивать её заново в каждом ответе из фона НЕЛЬЗЯ: память общей двери одна на процесс,
    /// и её забывает проверка «нитки нет вовсе» — а она в полном прогоне идёт параллельно с этим
    /// окном. Замер: 1 падение из 5 прогонов, окно оставалось занятым навсегда.
    /// </summary>
    private readonly Dispatcher _ui;

    /// <summary>
    /// НИТКА ИНТЕРФЕЙСА ОКНА КОПИЙ ИЛИ ГРОМКИЙ ОТКАЗ (t13). Пустое значение не прячется в поле:
    /// без своей нитки окно не умеет возвращать ответы из фона, и отказ дешевле полудохлого окна.
    /// </summary>
    internal static Dispatcher RequireUiThread(Dispatcher? captured) =>
        UiThread.RequireWindow(captured, "ОКНО КОПИЙ");

    /// <summary>
    /// ФАКТЫ СТРОКИ ГОТОВНОСТИ — образцовые, для кадра `--shot` и проверок: здоровье сервера DSH
    /// и свободное место. <c>null</c> — живые: здоровье из двери сверки
    /// (<see cref="EngineHealthReport.Last"/> или <see cref="_healthCheck"/>), место — с диска
    /// папки копий.
    ///
    /// ⚠️ Зачем шов. Кадр обязан быть воспроизводимым (`--shot` уезжает в README), а свободное
    /// место на диске у каждой машины своё; здоровье в прогоне съёмки никто не проверял — без
    /// образцовых фактов кадр показывал бы «не сверен», то есть не тот вид, который утверждали.
    /// </summary>
    internal sealed record ReadinessFacts(EngineHealthReport Health, long? Free);

    /// <inheritdoc cref="ReadinessFacts"/>
    internal ReadinessFacts? ReadinessOverride { get; set; }

    /// <summary>
    /// InitializeComponent, а не AvaloniaXamlLoader.Load(this): только первый прописывает поля
    /// <c>x:Name</c>. Та же грабля, что у главного окна и настроек (`docs\STACK.md` §6, грабля 13).
    /// </summary>
    public BackupWindow()
    {
        InitializeComponent();

        // РАЗВОРОТЫ КУДА/РЕЖИМ: органы объявлены в разметке и ПЕРЕЕЗЖАЮТ в разворот строки
        // (DEF-230): в XAML у органа обязан быть родитель, а разворот `DetailsView` собирает код.
        // Носитель в разметке спрятан — в свёрнутой строке ни поля, ни кнопок не остаётся.
        Adopt(ExpansionBodies, FolderExpansionBody);
        Adopt(ExpansionBodies, ScopeExpansionBody);

        // СОСТАВ КОПИИ И «ДЛЯ ПЕРЕДАЧИ» — В РАЗВОРОТЕ «ЧТО ВНУТРИ» (t49), не отдельной картой списка.
        Adopt(CompositionBodies, CompositionExpansionBody);

        // ПОДПИСИ СТРОК — КАПИТЕЛЬЮ (DEF-233): слова берутся из словаря, начертание ставит вид.
        FolderLabel.Text = PanelStrings.BackupFolderLabel.ToUpper(CultureInfo.CurrentCulture);
        ScopeLabel.Text = PanelStrings.BackupScopeLabel.ToUpper(CultureInfo.CurrentCulture);

        // ПОДПИСЬ ПОЛЯ — ОТ САМОЙ ПОДПИСИ СТРОКИ: после переезда в разворот привязка `#ScopeLabel`
        // из разметки уже не находится, а доступное имя остаётся тем же.
        AutomationProperties.SetLabeledBy(ScopeBox, ScopeLabel);
        AutomationProperties.SetLabeledBy(ScopeExtraBox, ScopeExtraLabel);

        // Окно живёт на нитке интерфейса — она и есть нитка панели для общей двери
        // (`Shell\UiThread`): замер объёма, копия и накат возвращаются сюда из фона.
        UiThread.Remember();
        _ui = RequireUiThread(UiThread.Capture());

        Icon = PanelIcon.Window;

        Title = PanelStrings.BackupWindowTitle;

        // ШАПКА НАД ВКЛАДКАМИ (макет backup/01, t82): крупный заголовок и подзаголовок.
        WindowHeadingText.Text = PanelStrings.BackupSectionTitle;
        WindowSubtitleText.Text = PanelStrings.BackupDataSectionTitle;

        // ВКЛАДКИ: подписи — из словаря, как и всё остальное. Второго места, где они записаны,
        // нет — и «Копии» на двери окна и «Копии» на вкладке не могут разойтись.
        CopiesTab.Header = PanelStrings.BackupTabCopies;
        RestoreTab.Header = PanelStrings.BackupTabRestore;

        // СЛОВО БЫВШЕГО H1 ОСТАЁТСЯ В РАБОТЕ (DEF-233): заголовка в содержимом больше нет (он в шапке
        // окна), но `BackupHeading`/`RestorePageHeading` — не мёртвые строки: они стали ДОСТУПНЫМИ
        // ИМЕНАМИ вкладок. Иначе сторож мёртвых строк справедливо назвал бы их лишними, а удалять
        // слова — не дело вида.
        AutomationProperties.SetName(CopiesTab, PanelStrings.BackupHeading);
        AutomationProperties.SetName(RestoreTab, PanelStrings.RestorePageHeading);

        // СИНЕГО H1 В СОДЕРЖИМОМ НЕТ (DEF-233, R7/t39): заголовок окна живёт в шапке окна
        // (`Title`), а под вкладками сразу идёт строка готовности — на кадре нормы так и есть.

        CreateButton.Content = PanelStrings.BackupCreateButton;
        RefreshButton.Content = PanelStrings.BackupRefreshButton;
        KindExplanationText.Text = PanelStrings.BackupKindExplanation;

        CopyLabel.Text = PanelStrings.BackupPickCopyLabel;
        CopyHint.Text = PanelStrings.BackupPickCopyHint;

        // ВЫБОР КОПИИ ПО МАКЕТУ backup/02 (t83): строка выбранной + «Выбрать другую».
        ChooseCopyButton.Content = PanelStrings.BackupChooseCopyButton;
        PanelToolTip.Set(ChooseCopyButton, PanelStrings.BackupPickCopyHint);
        ChooseCopyButton.Click += (_, _) => ToggleCopyPicker();
        CopyList.ItemTemplate = new FuncDataTemplate<BackupEntry>((entry, _) => CopyOption(entry));
        CopyList.SelectionChanged += (_, _) => OnCopyListChosen();
        AutomationProperties.SetName(CopyList, PanelStrings.BackupPickCopyLabel);
        ResultHeading.Text = PanelStrings.RestoreResultHeading;

        PlanReadOnlyText.Text = PanelStrings.RestoreReadOnlyNote;
        EngineCheck.Content = PanelStrings.RestoreEngineCheck;
        PanelCheck.Content = PanelStrings.RestorePanelCheck;
        KeysConsentCheck.Content = PanelStrings.RestoreKeysCheck;
        ConsentNoteText.Text = PanelStrings.RestoreConsentNote;

        // Состав копии: галочка, предупреждение и заголовок списка каталогов — тексты из строк.
        KeysCheck.Content = PanelStrings.BackupKeysCheck;
        KeysWarningText.Text = PanelStrings.BackupKeysWarning;
        KeysLabelText.Text = PanelStrings.BackupKeysLabel;

        // «Копия для передачи» — рядом с ключами и тоже из строк.
        ShareableCheck.Content = PanelStrings.BackupShareableCheck;
        ShareableWarningText.Text = PanelStrings.BackupShareableWarning;
        ShareableNoteText.Text = PanelStrings.BackupShareableOffNote;

        RunRestoreButton.Content = PanelStrings.RestoreRunButton;
        CancelRestoreButton.Content = PanelStrings.RestoreCancelButton;

        // Дверь ремонта: та же подпись и та же подсказка, что в разделе «Обновление» —
        // одно действие не может называться двумя словами.
        RepairButton.Content = PanelStrings.SrvEngineRepairButton;
        PanelToolTip.Set(RepairButton, PanelStrings.TipSrvEngineRepairButton);

        // Дверь «открыть папку копий проводником» (п. 31 `docs\DESIGN.md`): подпись и подсказка.
        OpenFolderButton.Content = PanelStrings.BackupOpenFolderButton;
        PanelToolTip.Set(OpenFolderButton, PanelStrings.TipBackupOpenFolderButton);

        // ДВЕРЬ «СМЕНИТЬ В НАСТРОЙКАХ» рядом со строкой «Папка» (C2-a): маленькая кнопка, которая
        // открывает настройки на поле «Папка копий». Само открытие — забота связки панели
        // (`App.axaml.cs`): у окна только просьба, второго способа открыть настройки нет.
        BackupFolderSettingsButton.Content = PanelStrings.BackupFolderSettingsButton;
        PanelToolTip.Set(BackupFolderSettingsButton, PanelStrings.TipBackupFolderSettingsButton);
        BackupFolderSettingsButton.Click += (_, _) => BackupFolderSettingsRequested?.Invoke();

        // РЕЖИМ ОБЪЁМА (v2.2). Подписи берутся у ОДНОГО места на всю панель
        // (<see cref="BackupController.ScopeText"/>): то же слово человек читает в журнале.
        // (Надпись «РЕЖИМ ОБЪЁМА» капителью уже поставлена выше — здесь только значения.)
        ScopeBox.ItemsSource = new[]
        {
            BackupController.ScopeText(BackupScope.Auto),
            BackupController.ScopeText(BackupScope.Full),
            BackupController.ScopeText(BackupScope.Custom),
        };

        ScopeExtraLabel.Text = PanelStrings.BackupScopeExtraLabel;
        ScopeExtraHint.Text = PanelStrings.BackupScopeExtraNote;
        SaveExtrasButton.Content = PanelStrings.BackupScopeExtraSave;

        // Правда о копии на ходу — там же, где кнопка: работающий сервер ради копии не гасится.
        LiveAdviceText.Text = PanelStrings.BackupLiveAdvice;

        // ПОЛОСА ХОДА И ПЛАШКА ИТОГА — ВИД ИЗ МАКЕТОВ backup/04 и backup/05. Слова — из
        // словаря, доступное имя полосы — aria-valuetext макета: читалка говорит «копия
        // снимается», а не «прогресс 0 %».
        CopyRunningText.Text = PanelStrings.BackupRunning;
        CopyRunningHint.Text = PanelStrings.BackupCopyLiveNote;
        AutomationProperties.SetName(CopyProgressBar, PanelStrings.AriaCopyRunning);

        // ПОДСКАЗКИ КНОПОК. Постоянные — здесь, изменчивые (у «копия», «обновить», «Восстановить»
        // и «Отмена») — в Render: их подсказка обязана называть ПРИЧИНУ недоступности.
        PanelToolTip.Set(AddKeyDirButton, PanelStrings.TipAddKeyDirButton);
        PanelToolTip.Set(SaveExtrasButton, PanelStrings.TipSaveExtrasButton);

        // ХОД НАКАТА ПРИХОДИТ ОТ САМОЙ ОПЕРАЦИИ (C2-a): движок кладёт числа в одну дверь, окно
        // подписывается на неё. Таймера, выдающего себя за работу, здесь нет и не будет.
        RestoreProgressBoard.Changed += OnRestoreProgress;
        Closed += (_, _) => RestoreProgressBoard.Changed -= OnRestoreProgress;
    }

    /// <summary>
    /// ПЕРЕВЕЗТИ ГОТОВЫЙ ОРГАН ИЗ СКРЫТОГО НОСИТЕЛЯ В РАЗВОРОТ СТРОКИ (DEF-230).
    ///
    /// **Зачем крюк.** В XAML у органа обязан быть родитель, а разворот `DetailsView` собирается кодом
    /// (`SetSections(..., Action)`) и другого способа положить туда готовые органы нет. Носитель
    /// `ExpansionBodies` спрятан: пока органы в нём, в свёрнутой строке их не видно и не измерить.
    /// </summary>
    private static void Adopt(Panel carrier, Control body)
    {
        ArgumentNullException.ThrowIfNull(carrier);
        ArgumentNullException.ThrowIfNull(body);

        carrier.Children.Remove(body);
        body.IsVisible = true;
    }

    /// <summary>
    /// ПОДГОТОВИТЬ ЗАМЕР РАЗВОРОТА ПОСЛЕ ПЕРЕСБОРКИ СЕКЦИЙ (DEF-229 в окне копий).
    ///
    /// **От какого случая.** `DetailsView` меряет раскрытие сам, но его `Measure` берёт замер
    /// по ограничению, который был до того, как факты получили ширину: панель оставалась 47–105 px
    /// при нужных 199 и обрезала всё после заголовка (замер t44). Здесь тот же замер делается
    /// СРАЗУ после `SetSections`, когда ширина уже известна — и `DetailsView` берёт готовый ответ.
    /// 🔥 В раскладке не сидим (`Render` — не раскладка), поэтому зацикливания нет; вызов — один
    /// на пересборку строки.
    /// </summary>

    /// <summary>Идёт ли копия или накат — для проверок без экрана.</summary>
    public bool Busy => _busy;

    /// <summary>
    /// ШОВ ТОЛЬКО ДЛЯ СЪЁМКИ: показать ХОД снятия копии (макет backup/04). Полоса на кадре
    /// живёт от того же флага, что и на живой операции: `busy` — и есть «копия снимается».
    /// </summary>
    internal void ShotShowCopyState(string status, bool busy)
    {
        _busy = busy;
        _copyRunning = busy;
        _copyView = null;
        StatusText.Text = status;
        Render();
    }

    /// <summary>
    /// ШОВ ТОЛЬКО ДЛЯ СЪЁМКИ: итог снятия копии плашкой по макету backup/05. Строка — самая
    /// настоящая (`CopyViewFor`), поэтому кадр не может разойтись с живым итогом.
    /// </summary>
    internal void ShotShowCopyDone(BackupEntry copy)
    {
        ArgumentNullException.ThrowIfNull(copy);

        _busy = false;
        _copyRunning = false;
        StatusText.Text = string.Empty;
        _copyView = CopyViewFor(
            copy.CreatedAt, copy.Bytes, copy.Files, restricted: true, tip: string.Empty);
        Render();
    }

    /// <summary>ШОВ ТОЛЬКО ДЛЯ СЪЁМКИ: показать итог неполного наката (страница 08 макета).</summary>
    internal void ShotShowPartial(RestoreOutcome outcome)
    {
        _result = outcome;

        // Кадр состояния 08 показывает ВЫБРАННУЮ копию, как макет: поле выбора не пустое.
        if (CopyBox.ItemCount > 0) CopyBox.SelectedIndex = 0;

        Render();
    }

    /// <summary>План наката, показанный человеку, — для проверок без экрана.</summary>
    public RestorePlan? Plan => _plan;

    /// <summary>Итог последнего наката — для проверок без экрана.</summary>
    internal RestoreOutcome? Result => _result;

    /// <summary>Строка состояния — для проверок без экрана.</summary>
    public string Status => StatusText.Text ?? string.Empty;

    /// <summary>
    /// Шов ТОЛЬКО для проверок без экрана: чем отвечать на вопрос «сервер работает — погасить?».
    /// У обычного запуска это свойство всегда <c>null</c> — ответ приходит от человека.
    /// </summary>
    internal Func<StopChoice>? StopChoiceForTests { get; set; }

    /// <summary>Сколько копий сейчас в таблице — для проверок без экрана.</summary>
    public int ListedCount => BackupTableView.Rows(EntriesTable).Count;

    /// <summary>Номер выбранной строки таблицы (<c>-1</c> — не выбрано), для проверок без экрана.</summary>
    public int SelectedEntry => _selectedIndex;

    /// <summary>
    /// ДЛЯ ЧЕГО ОКНО СПРОСИТ ПРО СЕРВЕР — для проверок без экрана. Разница видна человеку
    /// СЛОВАМИ (`BackupStopDecisions.Words`): при копии вопрос про копию, при накате — про
    /// восстановление (S11). Вопрос в проверке подменён (`StopChoiceForTests`), поэтому
    /// намерение окна — единственное, что иначе не увидеть.
    /// </summary>
    internal BackupPurpose PurposeForTests => _purpose;

    /// <summary>
    /// Связать окно с доменом копий, сервером и двумя дверями движка.
    ///
    /// <paramref name="repairEngine"/> — поставить ту же версию сервера DSH заново (S01):
    /// без неё отказ «сначала ремонт» показывается словами, но без кнопки.
    /// <paramref name="healthCheck"/> — сверить файлы сервера DSH: без неё окно берёт последний
    /// известный ответ (<see cref="EngineHealthReport.Last"/>).
    /// </summary>
    public void Attach(
        IBackupControl backups,
        IServerControl? server = null,
        Func<string>? repairEngine = null,
        Func<EngineHealthReport>? healthCheck = null)
    {
        ArgumentNullException.ThrowIfNull(backups);

        _backups = backups;
        _server = server;
        _repairEngine = repairEngine;
        _healthCheck = healthCheck;

        CreateButton.Click += (_, _) => StartCopy();
        RefreshButton.Click += (_, _) => { backups.Refresh(); Render(); };
        OpenFolderButton.Click += (_, _) => OpenBackupFolder();
        RepairButton.Click += (_, _) => Repair();
        EngineCheck.IsCheckedChanged += (_, _) => ShowPlan();
        PanelCheck.IsCheckedChanged += (_, _) => ShowPlan();
        KeysConsentCheck.IsCheckedChanged += (_, _) => ShowPlan();
        CopyBox.SelectionChanged += (_, _) => OnCopyChosen();

        // ⚠️ ЩЕЛЧОК ПО ТОЙ ЖЕ КОПИИ (t31, живой дефект 29.11.2026). «Выбрать другую» открывает список,
        // но выбор ТОЙ ЖЕ строки не меняет `SelectedIndex` — `SelectionChanged` не приходит, план
        // не строится, и кнопка остаётся погашенной. Нажатие ловим отдельно и идём той же дверью,
        // что и смена выбора: одна правда о том, что значит «выбрал эту копию».
        CopyList.Tapped += (_, _) => OnCopyListTapped();
        CancelRestoreButton.Click += (_, _) => { _plan = null; ChooseEntry(-1); };
        RunRestoreButton.Click += (_, _) => StartRestore();

        // Состав копии меняется ЗДЕСЬ, а значение живёт в настройках: галочка и кнопка
        // «Добавить» пишут туда же, куда пишет окно настроек, — второго места правды нет.
        KeysCheck.IsCheckedChanged += (_, _) => OnKeysToggled();
        ShareableCheck.IsCheckedChanged += (_, _) => OnShareableToggled();
        AddKeyDirButton.Click += (_, _) => OnAddKeyDirectory();

        // Режим объёма и список лишних имён — как у ключей.
        ScopeBox.SelectionChanged += (_, _) => OnScopeChanged();
        SaveExtrasButton.Click += (_, _) => OnSaveExtras();

        // Копию может снять РАСПИСАНИЕ, пока окно открыто. Без этой подписки человек видел бы
        // список без только что снятой копии и нажал бы «создать» второй раз.
        backups.Changed += Render;

        // Замер размера считается ТОЛЬКО у показанного окна и только пока оно не закрыто.
        Opened += (_, _) =>
        {
            _opened = true;

            // ⚠️ ЗДОРОВЬЕ ЗДЕСЬ НЕ СПРАШИВАЕТСЯ ВТОРОЙ РАЗ (t21): сверка уже прошла на `Attach` —
            // ДО показа, и это то же самое чтение диска, которым строка готовности была
            // нарисована в первом кадре. Два вызова = два одинаковых обхода (поймано разбором t20).
            Render();
        };

        Closed += (_, _) =>
        {
            _closed = true;
            backups.Changed -= Render;
        };

        // ЗАКРЫТИЕ НА СЕРЕДИНЕ КОПИИ СПРАШИВАЕТ (DEF-045, 2.4.0).
        Closing += OnClosing;

        backups.Refresh();
        RefreshHealth();
        if (_backups.Entries.Count > 0) _selectedIndex = 0;
        Render();
    }
    /// <summary>
    /// ПЕРЕЧИТАТЬ ЗДОРОВЬЕ СЕРВЕРА DSH. Дверь сверки — чтение диска, поэтому она спрашивается
    /// НЕ НА КАЖДОЙ ОТРИСОВКЕ, а один раз на входе в окно, после ремонта и после копии/наката
    /// (те сами публикуют свежий ответ).
    ///
    /// ⚠️ **ЦЕНА ЗАМЕРЕНА, и поэтому вызов РОВНО ОДИН (t21).** На снимке этого прогона (замок
    /// `0.2.1-rc.2`, 683 записи, сверено 605 пакетов, дерево в `%TEMP%`) один `EngineHealth.Check`
    /// занимает **~105 мс** (пять прогонов: 104,9 · 101,7 · 101,5 · 115,4 · 100,0; среднее 104,7).
    /// Два вызова при открытии = ~210 мс работы с диском на нитке интерфейса; второй (на `Opened`)
    /// убран. Оставшийся стоит на `Attach` — ДО `Show()`, то есть до того, как человек увидит окно.
    /// </summary>
    private void RefreshHealth()
    {
        if (ReadinessOverride is not null)
        {
            _health = ReadinessOverride.Health;
            return;
        }

        _health = _healthCheck?.Invoke() ?? EngineHealthReport.Last;
    }

    /// <summary>
    /// ПОКАЗАТЬ ПАПКУ КОПИЙ В ПРОВОДНИКЕ — дверь окна, и она НИЧЕГО не решает сама.
    /// Право и существование каталога проверяет домен, а окно показывает его ответ словами.
    /// </summary>
    public void OpenBackupFolder()
    {
        if (_backups is null) return;

        StatusText.Text = _backups.OpenFolder(out var error) ? string.Empty : error;
        StatusBar.IsVisible = Status.Length > 0;
    }

    /// <summary>Перечитать папку и разложить состояние по строкам (зовут и проверки).</summary>
    public void Render()
    {
        if (_backups is null) return;

        FolderText.Text = DisplayMask.Path(_backups.Folder);

        FolderNoteText.Text = _backups.FolderFromDefault
            ? string.Format(
                CultureInfo.CurrentCulture,
                PanelStrings.BackupFolderHintFormat,
                DisplayMask.Path(_backups.Folder))
            : PanelStrings.BackupFolderCustomNote;

        // Две РАЗНЫЕ мысли — двумя строками, а не склейкой через пробел.
        if (!_backups.Writable) FolderNoteText.Text += "\n" + PanelStrings.BackupNotAllowed;

        ListLabel.Text = PanelStrings.BackupListCountFormat;

        ListNoteText.Text = ListNote();

        OrphanNoteText.Text = _backups.OrphanNote;
        OrphanNoteText.IsVisible = _backups.OrphanNote.Length > 0;


        RenderList();
        RenderDetails();

        CreateButton.IsEnabled = _backups.Writable && !_busy;
        RefreshButton.IsEnabled = !_busy;

        WillContainText.Text = WillContain();

        RenderKeyTips();

        RenderKeys();
        RenderShareable();
        RenderScope();

        // ВЫБОР КОПИИ на вкладке восстановления: поле показывает тот же выбор, что и строка
        // таблицы, — одна правда. Пустая папка гасит поле и говорит, что возвращать нечего.
        CopyBox.IsEnabled = !_busy && _backups.Entries.Count > 0;
        ChooseCopyButton.IsEnabled = !_busy && _backups.Entries.Count > 0;
        CopyList.IsEnabled = !_busy;
        if (_busy || _backups.Entries.Count == 0) CopyPickerPanel.IsVisible = false;

        // Подсказка «можно выбрать ДРУГУЮ копию» появляется только после выбора: пока копия
        // не выбрана, «другая» — неправда, а пустое поле с подписью сверху и так говорит,
        // что здесь выбирают. Пустая папка — отдельная строка (`RestoreNoCopiesNote`).
        CopyHint.IsVisible = false;

        EmptyNoteText.Text = PanelStrings.RestoreNoCopiesNote;
        EmptyNoteText.IsVisible = _backups.Entries.Count == 0;

        // СТРОКА ДЕЙСТВИЙ (`ActionsPanel`) ВИДНА ВСЕГДА, и это не мелочь (t21): в пустой папке
        // и до выбора копии человек обязан видеть «Восстановить» и ПОЧЕМУ оно погашено —
        // прежде кнопки прятались вместе с планом, и окно в этих двух состояниях молчало совсем.
        PlanPanel.IsVisible = _plan is not null;
        PlanReadOnlyText.IsVisible = _plan is not null;
        RunRestoreButton.IsEnabled = !_busy && _backups.Writable && _plan is not null;
        CancelRestoreButton.IsEnabled = !_busy;
        EngineCheck.IsEnabled = !_busy;
        PanelCheck.IsEnabled = !_busy;
        KeysConsentCheck.IsEnabled = !_busy;
        EntriesTable.IsEnabled = !_busy;

        RenderRefusal();
        RenderResult();
        RenderCopyState();

        // ПОКА ИДЁТ КОПИЯ, СТРОКА СОСТОЯНИЯ МОЛЧИТ (макет backup/04): те же слова уже стоят
        // в карточке хода, а нижняя полоса в макете не нарисована вовсе. После операции
        // строка снова говорит — отказ в ней, а успех живёт плашкой.
        StatusBar.IsVisible = Status.Length > 0 && !_copyRunning;

        // ⚠️ ПЛАН ДЛЯ ВЫБРАННОЙ КОПИИ СТРОИТСЯ САМ (t31, живой дефект 29.11.2026).
        // До этого `ShowPlan()` звали только щелчок по строке и галочки: окно открывалось
        // с выбранной копией, карточкой и ПОГАШЕННОЙ «Восстановить» — `_plan` был пуст.
        // Строим здесь, в самом конце отрисовки (а не внутри `RenderList`): `ShowPlan()` сам
        // зовёт `Render()`, и второй вызов в глубине сделал бы половину работы дважды.
        EnsurePlan();
    }

    /// <summary>
    /// ПОСТРОИТЬ ПЛАН ДЛЯ УЖЕ ВЫБРАННОЙ КОПИИ, БЕЗ ЩЕЛЧКА (t31).
    ///
    /// **Условия, и все три нужны:** окно не занято работой (иначе план строился бы поверх наката),
    /// есть на что строить (индекс указывает на копию), и плана ещё нет (иначе это второй проход
    /// по архиву ради того же ответа). Пустая папка и снятый выбор — штатные состояния: план
    /// остаётся пустым, а причину человек читает словами (это не меняется, пункт C постановки).
    ///
    /// Цена: чтение архива (~то же, что двойной щелчок по строке, — `RestoreEngine.Plan`).
    /// Оно и раньше происходило по щелчку; теперь — один раз при открытии и после обновления
    /// списка, то есть там, где человек и так ждёт загрузки окна.
    /// </summary>
    private void EnsurePlan()
    {
        if (_planBuilding) return;
        if (_backups is null || _busy) return;
        if (_plan is not null) return;
        if (_selectedIndex < 0 || _selectedIndex >= _backups.Entries.Count) return;

        _planBuilding = true;

        try
        {
            ShowPlan();
        }
        finally
        {
            _planBuilding = false;
        }
    }


    /// <summary>
    /// «ЧТО ПОПАДЁТ В КОПИЮ» до нажатия: данные, сервер DSH (или его отсутствие) и приватные
    /// ключи. Прежде это называлось «полная/тонкая» и читалось как выбор человека (S05).
    /// </summary>
    private string WillContain()
    {
        if (_backups is null) return string.Empty;

        var parts = new List<string> { PanelStrings.BackupInsideData };

        parts.Add(_backups.InstalledEngineVersion.Length > 0
            ? string.Format(
                CultureInfo.CurrentCulture, PanelStrings.BackupInsideServerFormat, _backups.InstalledEngineVersion)
            : PanelStrings.BackupInsideNoServer);

        parts.Add(_backups.WithKeys ? PanelStrings.BackupInsideKeysYes : PanelStrings.BackupInsideKeysNo);

        return string.Format(CultureInfo.CurrentCulture, PanelStrings.BackupWillContainFormat, string.Join(" · ", parts));
    }

    /// <summary>
    /// РАЗЛОЖИТЬ КОПИИ ПО ТАБЛИЦЕ — одна дверь на отрисовку и на смену выбора.
    ///
    /// ⚠️ Таблица пересобирается ТОЛЬКО тогда, когда список и правда изменился. Сравнение — по
    /// СОДЕРЖИМОМУ строк, а не по ссылке: движок отдаёт новый список на каждое чтение. Содержимое
    /// изменилось — выбор снимается вместе со списком: номера строк теперь значат другое.
    /// </summary>
    private void RenderList()
    {
        if (_backups is null) return;

        var entries = _backups.Entries;
        var signatures = entries.Select(BackupTableView.Signature).ToArray();

        // ⚠️ Раскрытие — ТОЖЕ причина пересобрать: разворот стоит второй строкой и меняет номера
        // строк, по которым ходит выбор с клавиатуры. Без этого шеврон не открылся бы.
        var sameList = signatures.SequenceEqual(_listedSignatures);

        if (sameList && _listedExpanded == _expandedIndex)
        {
            // Список тот же — пересобирать нечего, а выбор показать надо: он мог смениться.
            BackupTableView.Select(EntriesTable, _selectedIndex);
            return;
        }

        // СМЕНИЛСЯ СПИСОК — выбор и раскрытие снимаются: номера строк теперь значат другое.
        // Тот же список пересобирается ТОЛЬКО ради раскрытия, и тогда выбор с раскрытием остаются.
        if (!sameList)
        {
            _listedSignatures = signatures;
            _selectedIndex = entries.Count > 0 ? 0 : -1;
            _expandedIndex = -1;
            _plan = null;
        }

        _listedExpanded = _expandedIndex;

        BackupTableView.Fill(
            EntriesTable, entries, _selectedIndex, _expandedIndex, ChooseEntry, ToggleDetails, CopyDetails);

        // Поле выбора копии на вкладке восстановления повторяет список теми же словами
        // (`BackupTableView.Choice`): второй вид строки копии панель не заводит.
        _updatingCopy = true;
        CopyBox.ItemsSource = entries.Select(BackupTableView.Choice).ToList();
        CopyBox.SelectedIndex = _selectedIndex;
        CopyList.ItemsSource = entries;
        CopyList.SelectedIndex = _selectedIndex;
        _updatingCopy = false;

        if (entries.Count == 0) CopyPickerPanel.IsVisible = false;
        RenderSelectedCopy();
    }

    /// <summary>
    /// ВЫБРАТЬ КОПИЮ — та же дверь, что и щелчок по строке таблицы: строка зовёт её же
    /// (<see cref="BackupTableView.Fill"/>), поэтому проверка идёт ровно тем путём, каким идёт
    /// человек. Номер вне списка значит «выбор снят».
    ///
    /// Панель при этом только ЧИТАЕТ архив (<see cref="ShowPlan"/>): до нажатия «Восстановить»
    /// на диске ничего не меняется. Выбор НЕ переключает вкладку: вкладки работу не переводят
    /// (design-itog §2 п. 5), а человек сам решает, когда смотреть план.
    /// </summary>
    public void ChooseEntry(int index)
    {
        if (_backups is null || _busy) return;

        SetSelection(index);
        ShowPlan();
    }

    /// <summary>Поставить выбор в строке и в поле выбора — ОДНО место на обе двери.</summary>
    private void SetSelection(int index)
    {
        if (_backups is null) return;

        _selectedIndex = index >= 0 && index < _backups.Entries.Count ? index : -1;

        BackupTableView.Select(EntriesTable, _selectedIndex);

        _updatingCopy = true;
        CopyBox.SelectedIndex = _selectedIndex;
        CopyList.SelectedIndex = _selectedIndex;
        _updatingCopy = false;
        RenderSelectedCopy();
    }

    /// <summary>Человек выбрал другую копию в поле выбора — план перечитывается той же дверью.</summary>
    private void OnCopyChosen()
    {
        if (_updatingCopy || _backups is null || _busy) return;

        var index = CopyBox.SelectedIndex;

        CopyPickerPanel.IsVisible = false;
        SetSelection(index);
        ShowPlan();
    }

    /// <summary>
    /// НАЖАТИЕ НА СТРОКУ В СПИСКЕ «ВЫБРАТЬ ДРУГУЮ» (t31).
    ///
    /// **Зачем отдельно от `SelectionChanged`.** Повторный выбор ТОЙ ЖЕ копии события не даёт —
    /// индекс не изменился, — а человек ждёт, что нажатая строка и есть выбранная. Владелец
    /// 29.11.2026 нажал именно так: копия видна, «Восстановить» недоступна, «Выбрать другую»
    /// и щелчок по той же строке ничего не меняют.
    ///
    /// Нажатие имею право толковать только когда список ОТКРЫТ: клик по строке вне выбора —
    /// не выбор (а `SelectionChanged` на чужой строке уже сделал всё сам и закрыл список).
    /// </summary>
    private void OnCopyListTapped()
    {
        if (_updatingCopy || _backups is null || _busy) return;
        if (!CopyPickerPanel.IsVisible) return;
        if (CopyList.SelectedIndex < 0) return;

        OnCopyListChosen();
    }

    private void ToggleCopyPicker()
    {
        if (_backups is null || _backups.Entries.Count == 0 || _busy) return;

        CopyPickerPanel.IsVisible = !CopyPickerPanel.IsVisible;
        if (!CopyPickerPanel.IsVisible) return;

        CopyList.SelectedIndex = _selectedIndex;
        CopyList.Focus();
    }

    private void OnCopyListChosen()
    {
        if (_updatingCopy || _backups is null || _busy) return;

        var index = CopyList.SelectedIndex;
        if (index < 0) return;

        CopyPickerPanel.IsVisible = false;
        ChooseEntry(index);
    }

    private void RenderSelectedCopy()
    {
        var entry = _backups is not null && _selectedIndex >= 0 && _selectedIndex < _backups.Entries.Count
            ? _backups.Entries[_selectedIndex]
            : null;

        if (entry is null)
        {
            SelectedCopyDate.Text = PanelStrings.RestoreNoCopiesNote;
            SelectedCopyMeta.Text = string.Empty;
            ChooseCopyButton.IsEnabled = false;
            CopyHint.IsVisible = false;
            return;
        }

        SelectedCopyDate.Text = BackupTableView.Moment(entry);
        SelectedCopyMeta.Text = string.Join(
            " · ", new[] { BackupTableView.Size(entry), BackupTableView.Files(entry) }
                .Where(part => part.Length > 0));
        ChooseCopyButton.IsEnabled = !_busy && _backups!.Entries.Count > 0;
        CopyHint.IsVisible = false;
    }

    private static Control CopyOption(BackupEntry entry)
    {
        var date = new TextBlock
        {
            Text = BackupTableView.Moment(entry),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
        };
        var meta = new TextBlock
        {
            Text = string.Join(
                " · ", new[] { BackupTableView.Size(entry), BackupTableView.Files(entry) }
                    .Where(part => part.Length > 0)),
            FontSize = 12,
            Classes = { "hint" },
        };
        var note = new TextBlock
        {
            Text = BackupTableView.Features(entry),
            FontSize = 12,
            Classes = { "hint" },
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.WordEllipsis,
        };

        var stack = new StackPanel { Spacing = 4, Margin = new Thickness(8, 6) };
        stack.Children.Add(date);
        stack.Children.Add(meta);
        if (note.Text.Length > 0) stack.Children.Add(note);

        AutomationProperties.SetName(stack, BackupTableView.Signature(entry));
        return stack;
    }

    /// <summary>
    /// Подсказки кнопок этого окна. Кнопка здесь бывает недоступна по ДВУМ разным причинам —
    /// «идёт копия или накат» и «этот прогон копии не снимает», — и человеку они говорят разное.
    /// </summary>
    private void RenderKeyTips()
    {
        if (_backups is null) return;

        var busy = _busy;
        var allowed = _backups.Writable;

        PanelToolTip.Set(CreateButton, busy
            ? PanelStrings.TipBackupBusy
            : allowed ? PanelStrings.TipCreateBackupButton : PanelStrings.TipBackupNotAllowed);

        PanelToolTip.Set(RefreshButton, busy ? PanelStrings.TipBackupBusy : PanelStrings.TipRefreshBackupsButton);

        var runTip = busy
            ? PanelStrings.TipBackupBusy
            : !allowed
                ? PanelStrings.TipBackupNotAllowed
                : _backups.Entries.Count == 0
                    ? PanelStrings.TipRestoreRunNoCopies
                    : PanelStrings.TipRunRestoreButton;

        PanelToolTip.Set(RunRestoreButton, runTip);

        PanelToolTip.Set(CancelRestoreButton, busy
            ? PanelStrings.TipBackupBusy
            : PanelStrings.TipCancelRestoreButton);
    }

    /// <summary>
    /// Раздел «ключи»: галочка состава, предупреждение, список каталогов и кнопка «Добавить».
    /// Галочка показывает ДЕЙСТВУЮЩЕЕ значение из настроек и меняет именно его.
    /// </summary>
    private void RenderKeys()
    {
        if (_backups is null) return;

        _updatingKeys = true;
        KeysCheck.IsChecked = _backups.WithKeys;
        KeysCheck.IsEnabled = _backups.CanChangeComposition && !_busy;
        _updatingKeys = false;

        var dirs = _backups.KeyDirectories;

        KeysWarningText.IsVisible = _backups.WithKeys;
        KeysList.ItemsSource = dirs;
        KeysList.IsVisible = dirs.Count > 0;

        KeysNoteText.Text = !_backups.WithKeys
            ? PanelStrings.BackupKeysOff
            : dirs.Count == 0
                ? PanelStrings.BackupKeysEmpty
                : string.Empty;

        var suggestion = _backups.KeySuggestions.FirstOrDefault();

        AddKeyDirButton.IsVisible = suggestion is not null && _backups.CanChangeComposition && !_busy;
        if (suggestion is not null)
        {
            AddKeyDirButton.Content = string.Format(
                CultureInfo.CurrentCulture, PanelStrings.BackupKeysAddFormat, suggestion.Describe());
        }
    }

    /// <summary>Человек переключил разрешение на ключи: значение уходит в настройки, окно перечитывает.</summary>
    private void OnKeysToggled()
    {
        if (_updatingKeys || _backups is null) return;

        if (!_backups.SetWithKeys(KeysCheck.IsChecked == true))
            StatusText.Text = PanelStrings.BackupKeysLockedLog;

        Render();
    }

    /// <summary>
    /// «ЭТА КОПИЯ — ДЛЯ ПЕРЕДАЧИ»: состояние ОКНА (<see cref="_shareable"/>), предупреждение при
    /// стоящей галочке и пояснение при снятой. НАСТРОЙКИ ЗДЕСЬ НЕ ЧИТАЮТСЯ ВОВСЕ (27.09.2026).
    /// </summary>
    private void RenderShareable()
    {
        if (_backups is null) return;

        var blocked = RefusalFor(shareable: true);

        if (blocked.Length > 0) _shareable = false;

        _updatingShareable = true;
        ShareableCheck.IsChecked = _shareable;
        ShareableCheck.IsEnabled = _backups.CanChangeComposition && !_busy && blocked.Length == 0;
        _updatingShareable = false;

        ShareableWarningText.IsVisible = _shareable;
        ShareableNoteText.Text = blocked.Length > 0
            ? blocked
            : _shareable
                ? string.Empty
                : PanelStrings.BackupShareableOffNote;
    }

    /// <summary>Почему ЭТУ копию нельзя объявить передаваемой (пусто — можно). Спрашивается у домена.</summary>
    private string RefusalFor(bool shareable) =>
        BackupPlanner.ShareableWithKeysRefusal(_backups?.WithKeys == true, shareable);

    /// <summary>Человек переключил «эту копию — для передачи».</summary>
    private void OnShareableToggled()
    {
        if (_updatingShareable || _backups is null) return;

        var wanted = ShareableCheck.IsChecked == true;
        var refusal = RefusalFor(wanted);

        if (refusal.Length > 0)
        {
            _shareable = false;
            StatusText.Text = refusal;
        }
        else
        {
            _shareable = wanted;
        }

        Render();
    }

    /// <summary>
    /// РАЗДЕЛ «РЕЖИМ ОБЪЁМА» (v2.2): три значения, пояснение к выбранному и — для полного
    /// режима — честное предупреждение о размере, посчитанное ДО начала копии.
    /// </summary>
    private void RenderScope()
    {
        if (_backups is null) return;

        var scope = _backups.Scope;

        // БАЗОВАЯ СТРОКА РЕЖИМА НАЗЫВАЕТ ДЕЙСТВУЮЩИЙ РЕЖИМ (DEF-230): то же слово, что в поле выбора
        // и в журнале (`BackupController.ScopeText`) — второго слова у режима нет.
        ScopeValueText.Text = BackupController.ScopeText(scope);
        _updatingScope = true;
        ScopeBox.SelectedIndex = BackupScopeDecisions.IndexOf(scope);
        ScopeBox.IsEnabled = _backups.CanChangeComposition && !_busy;
        _updatingScope = false;

        var custom = scope == BackupScope.Custom;
        ScopeExtraLabel.IsVisible = custom;
        ScopeExtraBox.IsVisible = custom;
        ScopeExtraHint.IsVisible = custom;
        SaveExtrasButton.IsVisible = custom;

        if (custom) RenderExtras();

        ScopeHintText.Text = Hint(scope) + SizeLine(scope);
    }

    /// <summary>Пояснение к выбранному режиму. Про каждый режим — своё, и оно не смешивается с другими.</summary>
    private string Hint(BackupScope scope) => scope switch
    {
        BackupScope.Full => PanelStrings.BackupScopeFullWarning,
        BackupScope.Custom => _backups is not null && _backups.ExtraExclusions.Count == 0
            ? PanelStrings.BackupScopeCustomEmpty
            : PanelStrings.BackupScopeCustomNote,
        _ => PanelStrings.BackupScopeAutoNote,
    };

    /// <summary>Строка о размере: «Примерно 1,2 ГБ…», «считаю размер…» или пусто.</summary>
    private string SizeLine(BackupScope scope)
    {
        // Прогон проверки не читает данные владельца вовсе — считать нечего и НЕЛЬЗЯ (красная
        // линия 4). Поэтому здесь не «не знаю», а «не спрашиваю».
        if (_backups is null || !_backups.Writable) return string.Empty;

        // И считаем только у ПОКАЗАННОГО, не закрытого окна: ответ придёт из фоновой нити.
        if (!_opened || _closed) return string.Empty;

        if (_estimates.TryGetValue(scope, out var bytes))
        {
            return bytes is null
                ? string.Empty
                : Environment.NewLine + string.Format(
                    CultureInfo.CurrentCulture, PanelStrings.BackupScopeEstimateFormat,
                    BackupFormat.Size(bytes.Value));
        }

        StartEstimate(scope);

        return Environment.NewLine + PanelStrings.BackupScopeEstimateRunning;
    }

    /// <summary>Посчитать размер в фоне и перерисовать окно, когда ответ придёт.</summary>
    private void StartEstimate(BackupScope scope)
    {
        if (_estimating is not null || _backups is null) return;

        _estimating = scope;
        var backups = _backups;

        Task.Run(() => backups.Estimate(scope)).ContinueWith(task => UiThread.PostTo(_ui, () =>
        {
            // Окно закрыли, пока считалось, — рисовать нечего и НЕЛЬЗЯ: органы окна уже не наши.
            if (_closed) return;

            _estimating = null;

            _estimates[scope] = task.IsCompletedSuccessfully && task.Result.Known
                ? task.Result.Bytes
                : null;

            Render();
        }));
    }

    /// <summary>
    /// Показать действующий список лишних имён — то, что лежит в настройках.
    /// ⚠️ **Набранное человеком не затирается**: поле обновляется, только если оно всё ещё
    /// показывает то, что положило окно.
    /// </summary>
    private void RenderExtras()
    {
        if (_backups is null) return;

        ShowExtras(string.Join(Environment.NewLine, _backups.ExtraExclusions));

        ScopeExtraBox.IsEnabled = _backups.CanChangeComposition && !_busy;
        SaveExtrasButton.IsEnabled = _backups.CanChangeComposition && !_busy;

        // Кнопка сохранения списка бывает недоступна по ДВУМ причинам, и они разные.
        PanelToolTip.Set(SaveExtrasButton, _busy
            ? PanelStrings.TipBackupBusy
            : _backups.CanChangeComposition
                ? PanelStrings.TipSaveExtrasButton
                : PanelStrings.TipBackupCompositionLocked);
    }

    /// <summary>
    /// Положить в поле текст — если человек его не правил. Ровно одна дверь на всю запись в поле.
    /// <paramref name="force"/> — запись после сохранения: там показывается ЗАПИСАННОЕ.
    /// </summary>
    private void ShowExtras(string text, bool force = false)
    {
        if (!force && ScopeExtraBox.Text != _shownExtras) return;

        _shownExtras = text;
        ScopeExtraBox.Text = text;
    }

    /// <summary>Человек выбрал другой режим объёма — значение уходит в настройки.</summary>
    private void OnScopeChanged()
    {
        if (_updatingScope || _backups is null) return;

        if (!_backups.SetScope(BackupScopeDecisions.FromIndex(ScopeBox.SelectedIndex)))
            StatusText.Text = PanelStrings.BackupKeysLockedLog;

        Render();
    }

    /// <summary>
    /// Сохранить названные лишние имена. Замер своего фильтра после этого не годится: список —
    /// часть режима, и старый размер обещал бы не то, что будет скопировано.
    /// </summary>
    private void OnSaveExtras()
    {
        if (_backups is null) return;

        var names = (ScopeExtraBox.Text ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);

        if (!_backups.SetExtraExclusions(names))
        {
            StatusText.Text = PanelStrings.BackupKeysLockedLog;
        }
        else
        {
            _estimates.Remove(BackupScope.Custom);

            // Показать ЗАПИСАННОЕ (чистый список), а не то, что набрали.
            ShowExtras(string.Join(Environment.NewLine, _backups.ExtraExclusions), force: true);

            StatusText.Text = string.Format(
                CultureInfo.CurrentCulture, PanelStrings.BackupScopeExtraSavedLogFormat,
                _backups.ExtraExclusions.Count, string.Join(", ", _backups.ExtraExclusions));
        }

        Render();
    }

    /// <summary>Добавить найденный каталог ключей в настройки — и сразу увидеть его в списке.</summary>
    private void OnAddKeyDirectory()
    {
        if (_backups is null) return;

        var suggestion = _backups.KeySuggestions.FirstOrDefault();
        if (suggestion is null) return;

        if (!_backups.AddKeyDirectory(suggestion.Path))
            StatusText.Text = PanelStrings.BackupKeysLockedLog;

        Render();
    }

    /// <summary>
    /// Строка под списком. Порядок важен: причина недоступности папки и «папки ещё нет» —
    /// это разные вещи, и ни одна из них не должна выглядеть как «копий нет» (урок v1).
    /// </summary>
    private string ListNote()
    {
        if (_backups is null) return string.Empty;

        if (_backups.ListProblem.Length > 0) return _backups.ListProblem;

        if (_backups.Entries.Count > 0) return PanelStrings.BackupListSelectNote;

        return Directory.Exists(_backups.Folder)
            ? PanelStrings.BackupListEmpty
            : string.Format(
                CultureInfo.CurrentCulture,
                PanelStrings.BackupListMissingFolderFormat,
                DisplayMask.Path(_backups.Folder));
    }

    /// <summary>
    /// Показать план наката по выбранной копии. Панель ЧИТАЕТ архив и ничего не меняет.
    /// План пересобирается при смене галочек: снятая галочка «движок» (или «ключи») меняет состав
    /// наката, и показанный план обязан совпадать с тем, что произойдёт.
    /// </summary>
    private void ShowPlan()
    {
        if (_backups is null || _busy) return;

        var index = _selectedIndex;
        if (index < 0 || index >= _backups.Entries.Count)
        {
            _plan = null;
            Render();
            return;
        }

        var entry = _backups.Entries[index];
        _plan = _backups.PlanRestore(
            entry.Path,
            EngineCheck.IsChecked == true,
            PanelCheck.IsChecked == true,
            KeysConsentCheck.IsChecked == true);

        // План сам сверяет файлы сервера DSH (`RestoreEngine.Plan` → `EngineHealth.Check`) и
        // публикует свежий ответ: строка готовности и отказ берут его отсюда, без второго чтения.
        if (ReadinessOverride is null) _health = EngineHealthReport.Last;

        PlanVersionText.Text = VersionLine(entry.EngineVersion);

        // ПЛАН НЕ СОБРАЛСЯ (архив не прочитался — ответ `null`): карточки плана нет, и «Восстановить»
        // остаётся погашенной (`Render` прячет панель по `_plan is not null`). Без этой ветки окно
        // падало на `ShowPlanBody(null)` — а причина человеку и так сказана словами отказа (t31).
        if (_plan is null)
        {
            PlanProblemText.IsVisible = false;
            PlanProblemText.Text = string.Empty;
            Render();
            return;
        }

        ShowPlanBody(_plan);

        Render();
    }

    /// <summary>
    /// ПОКАЗАТЬ САМ ПЛАН: годный — ТАБЛИЦЕЙ, негодный — причиной словами.
    ///
    /// Слова владельца 29.09.2026 (п. 32 `docs\DESIGN.md`): *«Что вернём, копия? Текст очень
    /// неструктурированный, просто сплошной, и читать невозможно»*. Поэтому строки плана строит
    /// `Views\RestoreTableView.cs` — по СТРУКТУРНЫМ данным плана (`RestorePlan.Groups`), на общей
    /// сетке панели, как у таблицы копий (п. 29).
    ///
    /// ⚠️ ПУТЬ ОТКАЗА ПЛАНА СОХРАНЁН ЦЕЛИКОМ: `RestorePlan.Ok == false` — причина и примечания
    /// словами. Таблицы при отказе нет: раскладывать нечего.
    /// </summary>
    private void ShowPlanBody(RestorePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        PlanProblemText.IsVisible = !plan.Ok;
        PlanProblemText.Text = plan.Ok
            ? string.Empty
            : string.Format(CultureInfo.CurrentCulture, PanelStrings.RestorePlanImpossibleFormat, plan.Error);

        var rows = RestoreTableView.Rows(plan);

        // Шапка без единой строки ничего не сообщает: таблицы нет вовсе, а числа называет счётчик.
        PlanTable.IsVisible = plan.Ok && rows.Count > 0;
        if (plan.Ok) RestoreTableView.Fill(PlanTable, plan);

        PlanSummaryText.IsVisible = plan.Ok;
        PlanSummaryText.Text = plan.Ok ? RestoreTableView.Summary(plan) : string.Empty;

        PlanNotesText.Text = string.Join(Environment.NewLine, plan.Notes);
        PlanNotesText.IsVisible = plan.Notes.Count > 0;
    }

    /// <summary>
    /// ОТКАЗ «СНАЧАЛА РЕМОНТ» (S01/S06): сервер DSH повреждён — накат не начинается, потому что
    /// файлы легли бы, а работать было бы нечем. Причина, числа сверки и дверь ремонта стоят
    /// на экране ДО всякой работы, а не в журнале.
    /// </summary>
    private void RenderRefusal()
    {
        var broken = _health.Broken && ReadinessOverride is null || ReadinessOverride is { Health.Broken: true };

        RefusalPanel.IsVisible = broken;

        if (!broken) return;

        RefusalText.Text = string.Format(
            CultureInfo.CurrentCulture, PanelStrings.RestoreEngineBrokenRefusalFormat, _health.Missing);
        RefusalNote.Text = PanelStrings.RestoreEngineBrokenNote;

        // Числа сверки — по факту: сколько сверяли и сколько разошлось. Нет первого числа
        // (сверка не считала) — строки нет, а не «сверено 0».
        CompositionText.IsVisible = _health.Compared > 0;
        CompositionText.Text = _health.Compared > 0
            ? string.Format(
                CultureInfo.CurrentCulture, PanelStrings.BackupCompositionCheckFormat, _health.Compared, _health.Missing)
            : string.Empty;

        // Двери ремонта в этом запуске может не быть вовсе (прогон проверки): тогда отказа
        // не бывает без кнопки — но и мёртвой кнопки не бывает.
        RepairButton.IsVisible = _repairEngine is not null;
        RepairButton.IsEnabled = _repairEngine is not null && !_busy;
    }

    /// <summary>
    /// ПОСТАВИТЬ ТУ ЖЕ ВЕРСИЮ ЗАНОВО (S01) — работа в фоне: установка занимает минуты, и
    /// замороженное окно человек прочитал бы как «панель повисла». Ответ двери говорится словами.
    /// </summary>
    private async void Repair()
    {
        if (_repairEngine is null || _busy) return;

        var door = _repairEngine;

        _busy = true;
        StatusText.Text = PanelStrings.EngineUpdateWorking;
        Render();

        string answer;

        try
        {
            answer = await Task.Run(door);
        }
        catch (Exception error)
        {
            answer = error.GetType().Name + ": " + error.Message;
        }

        _busy = false;

        // ЗДОРОВЬЕ ПЕРЕЧИТЫВАЕТСЯ: дверь ремонта файлы поставила, и старый ответ «повреждён»
        // после неё был бы неправдой — ровно той, от которой эта задача и заведена.
        RefreshHealth();

        StatusText.Text = answer;
        Render();
    }

    /// <summary>
    /// ЧЕМ КОНЧИЛОСЬ ВОССТАНОВЛЕНИЕ (60-states §4): факт, живая проверка и путь назад.
    /// Итог живёт в окне, а не только в строке состояния: строку перекроет следующее действие.
    /// </summary>
    private void RenderResult()
    {
        ResultPanel.IsVisible = _result is not null;

        if (_result is null) return;

        var outcome = _result;
        var result = outcome.Result;
        var landed = result is { Files: > 0 };

        var numbers = result is null ? string.Empty : Numbers(result);

        var partial = !outcome.Ok && landed;

        if (partial)
        {
            // ПЛАШКА ИТОГА — ПО МАКЕТУ 08 (t67): заголовок — слово исхода, текст — причина,
            // без чисел-дубля и без заголовка «Чем кончилось». Плашка ниже и короче.
            var headline = Headline(outcome);
            var cut = headline.IndexOf(':');

            ResultHeading.Text = cut > 0 ? headline[..cut] : PanelStrings.RestoreResultHeading;
            ResultText.Text = outcome.Error.Length > 0 ? outcome.Error : headline;
            ResultText.FontWeight = FontWeight.Normal;
            ResultPanel.Padding = new Thickness(12);
            ResultStack.Spacing = 4;
        }
        else
        {
            ResultHeading.Text = PanelStrings.RestoreResultHeading;
            ResultText.Text = Headline(outcome);
            ResultText.FontWeight = FontWeight.SemiBold;
            ResultPanel.Padding = new Thickness(24);
            ResultStack.Spacing = 12;
        }
        var notes = result?.Notes ?? Array.Empty<string>();

        ResultNotesText.Text = string.Join(Environment.NewLine, notes);
        ResultNotesText.IsVisible = notes.Count > 0;

        var guard = GuardNote(result?.SafetyPath);
        GuardNoteText.Text = guard;
        GuardNoteText.IsVisible = guard.Length > 0;
    }

    /// <summary>
    /// ПОКАЗАТЬ ХОД И ИТОГ СНЯТИЯ (макеты backup/04 и backup/05). Полоса — только пока идёт
    /// настоящая операция (<c>_copyRunning</c>), плашка — только после успешной копии. Служебные
    /// пояснения стоят подсказкой плашки: в окне — одна строка, как на утверждённом кадре.
    /// </summary>
    private void RenderCopyState()
    {
        CopyRunningPanel.IsVisible = _copyRunning;

        var view = _copyView;
        CopyResultPanel.IsVisible = view is not null;

        if (view is null) return;

        CopyResultHeading.Text = view.Title;
        CopyResultText.Text = view.Line;

        if (view.Tip.Length > 0) PanelToolTip.Set(CopyResultPanel, view.Tip);
        else ToolTip.SetTip(CopyResultPanel, null);
    }

    /// <summary>
    /// ПЛАШКА ИТОГА — ОДНА строка вида «дата · размер · файлы · права» (макет backup/05) и
    /// подсказка с тем, что раньше было абзацем в окне. Числа берутся у результата движка,
    /// дата — ИЗ ЗАПИСИ КОПИИ (BackupEntry.CreatedAt: время съёмки из описи, тот же источник,
    /// что у строки списка BackupTableView.Moment — DEF-252), а не из mtime файла (это конец
    /// записи архива) и не из часов. Записи нет — время ответа, как раньше.
    /// </summary>
    private static CopyView CopyResultView(CopyOutcome outcome, DateTime? copyMoment, string archive)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        var result = outcome.Result;
        var when = copyMoment ?? DateTime.Now;

        // ПОДСКАЗКА = то, что раньше было портянкой на экране: числа и проверка, служебные
        // оговорки движка, ротация и путь к файлу копии (под маской). Здесь это уместно:
        // подсказку человек открывает сам, а в окне остаётся одна строка.
        var details = new List<string>();

        if (result is not null) details.Add(outcome.Summary());
        if (outcome.Rotation.Length > 0) details.Add(outcome.Rotation);

        details.Add(string.Format(
            CultureInfo.CurrentCulture,
            PanelStrings.BackupFileFormat,
            DisplayMask.Path(archive)));

        var tip = string.Join(Environment.NewLine, details);

        return CopyViewFor(
            when,
            result?.Bytes ?? 0,
            result?.Files ?? 0,
            result?.Restricted,
            tip);
    }

    /// <summary>Собрать плашку из чисел: одно место на живой итог и на кадр съёмки.</summary>
    private static CopyView CopyViewFor(
        DateTime when, long bytes, int files, bool? restricted, string tip)
    {
        var parts = new List<string> { DateText.DateAndTime(when) };

        if (bytes > 0) parts.Add(BackupFormat.Size(bytes));

        var filesText = BackupTableView.FilesText(files);
        if (filesText.Length > 0) parts.Add(filesText);

        var line = string.Join(" · ", parts);

        if (restricted == true) line += PanelStrings.BackupRightsOwnerOnly;
        else if (restricted == false) line += PanelStrings.BackupRightsOpenWarning;

        return new CopyView(PanelStrings.BackupResultDone, line, tip);
    }

    /// <summary>
    /// СТРОКА ИТОГА — ОДНИ СЛОВА НА КАРТОЧКУ И НА СТРОКУ СОСТОЯНИЯ. Три исхода, а не два:
    /// «не сделано» и «сделано не всё» — разные вещи (находка В6), и второе говорит, что именно легло.
    ///
    /// ⚠️ Числа — КОРОТКИЕ («N файл(ов), размер, время»), а не `RestoreOutcome.Summary()`:
    /// тот собирает и пути, и перечень групп — на кадре это читалось как полотно служебного
    /// текста в строке состояния (поймано кадром, а не глазом).
    /// </summary>
    private static string Headline(RestoreOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        var result = outcome.Result;
        var landed = result is { Files: > 0 };
        var numbers = result is null ? string.Empty : Numbers(result);

        if (outcome.Ok)
            return string.Format(CultureInfo.CurrentCulture, PanelStrings.RestoreDoneFormat, numbers);

        if (landed)
        {
            var what = numbers.Length > 0 && outcome.Error.Length > 0
                ? numbers + " · " + outcome.Error
                : numbers.Length > 0 ? numbers : outcome.Error;

            return string.Format(CultureInfo.CurrentCulture, PanelStrings.RestoreIncompleteFormat, what);
        }

        return string.Format(CultureInfo.CurrentCulture, PanelStrings.RestoreFailedFormat, outcome.Summary());
    }

    /// <summary>Числа итога одним куском: «41 208 файл(ов), 1,4 ГБ, 2 м 14 с».</summary>
    private static string Numbers(RestoreRunResult result)
    {
        var parts = new List<string>();

        var files = BackupTableView.FilesText(result.Files);
        if (files.Length > 0) parts.Add(files);

        if (result.Bytes > 0) parts.Add(BackupFormat.Size(result.Bytes));

        var took = BackupFormat.Duration(result.Took);
        if (took.Length > 0) parts.Add(took);

        return string.Join(", ", parts);
    }

    /// <summary>
    /// ПУТЬ НАЗАД: предохранительная копия перед восстановлением и где она останется (S13).
    /// Время и размер берутся у самого файла — это тот же файл, что лежит в папке копий;
    /// прочитать не удалось — называется путь под маской, а не выдуманные числа.
    /// </summary>
    private static string GuardNote(string? safetyPath)
    {
        if (string.IsNullOrEmpty(safetyPath)) return string.Empty;

        var when = string.Empty;
        var size = string.Empty;

        try
        {
            var info = new FileInfo(safetyPath);

            if (info.Exists)
            {
                when = DateText.DateAndTime(info.LastWriteTime);
                if (info.Length > 0) size = BackupFormat.Size(info.Length);
            }
        }
        catch
        {
            // см. ниже: путь под маской честнее выдуманных чисел.
        }

        var parts = new[] { when, size }.Where(part => part.Length > 0).ToList();

        return string.Format(
            CultureInfo.CurrentCulture,
            PanelStrings.RestoreGuardCopyNoteFormat,
            parts.Count > 0 ? string.Join(", ", parts) : DisplayMask.Path(safetyPath));
    }

    /// <summary>Строка про версию сервера DSH: копию, снятую одной версией, другая может не открыть.</summary>
    private string VersionLine(string copyVersion) =>
        RestoreEngine.VersionNote(copyVersion, _backups?.InstalledEngineVersion);

    /// <summary>
    /// Снять копию. Сначала — вопрос про сервер (решение владельца 26.09.2026), потом сама копия
    /// в фоне. Отказ от копии на любом из шагов не трогает ни сервер, ни папку.
    /// </summary>
    private async void StartCopy()
    {
        if (_backups is null || _busy || !_backups.Writable) return;

        var refusal = RefusalFor(_shareable);

        if (refusal.Length > 0)
        {
            _shareable = false;
            StatusText.Text = refusal;
            Render();
            return;
        }

        // Копия спрашивает про сервер своими словами, накат — своими (S11).
        _purpose = BackupPurpose.Copy;

        var running = _server is not null && _server.State.Presence == ServerPresence.Running;
        var stopSucceeded = false;
        var choice = StopChoice.ContinueLive;

        if (running)
        {
            choice = await AskAboutServer();

            // ГАСИМ ЗДЕСЬ, а не «помечаем, что собирались»: без этого вызова выбор «Погасить
            // и продолжить» ничего не гасил, а движку сообщалось, что сервер не работает.
            if (choice == StopChoice.StopAndContinue)
                stopSucceeded = await StopServer();
        }

        var decision = BackupStopDecisions.Decide(running, choice, stopSucceeded);
        if (!decision.Proceed) return;

        // Оговорка «на ходу» — это правда о СЕРВЕРЕ, а не намерение человека.
        var liveCopy = decision.LiveCopy;
        var archive = _backups.NextArchivePath();
        var backups = _backups;

        // Решение о передаче СНИМАЕТСЯ здесь же (до фона): оно про ОДНУ копию.
        var shareable = _shareable;
        _shareable = false;

        // ПОЛОСА ХОДА — ОТ ЭТОЙ ОПЕРАЦИИ, не от часов: пока `RunInBackground` держит
        // `_copyRunning`, карточка хода на виду; конец операции (успех или отказ) её убирает.
        _copyRunning = true;
        _copyView = null;

        RunInBackground(
            () => backups.CreateCopy(archive, liveCopy, shareable),
            PanelStrings.BackupRunning,
            outcome =>
            {
                // ПОЛОСА УХОДИТ, ПЛАШКА ОСТАЁТСЯ (макеты 04/05): в окно идёт ОДНА строка
                // «дата · размер · файлы · права», а раскладка/7-Zip/журнал/ключи/ротация —
                // в подсказку плашки. Портянки служебного текста на экране больше нет.
                _copyRunning = false;

                // СПИСОК ПЕРЕЧИТЫВАЕТСЯ ДО ПЛАШКИ: время плашки берётся у ЗАПИСИ КОПИИ из
                // этого же списка (`BackupEntry.CreatedAt` — время съёмки из описи; один источник
                // правды со строкой списка `BackupTableView.Moment`), а не у mtime файла (DEF-252):
                // mtime — конец записи архива, и на одном кадре стояли два разных момента об одной
                // копии. Записи нет (список не перечитался) — прежнее время ответа.
                backups.Refresh();

                var written = outcome.Result?.ArchivePath ?? archive;

                var copy = outcome.Ok
                    ? backups.Entries.FirstOrDefault(entry =>
                        string.Equals(entry.Path, written, StringComparison.OrdinalIgnoreCase))
                    : null;

                _copyView = outcome.Ok ? CopyResultView(outcome, copy?.CreatedAt, archive) : null;

                // Отказ остаётся в строке состояния: плашки «копия снята» для него нет.
                StatusText.Text = outcome.Ok
                    ? string.Empty
                    : string.Format(
                        CultureInfo.CurrentCulture,
                        PanelStrings.BackupFailedFormat,
                        outcome.Summary());

                // Новая копия уже в списке: он перечитан выше, ДО плашки (DEF-252).
                _plan = null;

                // Копия сверяет сервер DSH перед съёмкой — ответ свежий, берём его для строки
                // готовности: второго чтения диска не делаем.
                if (ReadinessOverride is null) _health = EngineHealthReport.Last;
            });
    }

    /// <summary>
    /// Разложить копию. Вопрос про сервер задаётся тем же окном и по той же причине: накат поверх
    /// работающего сервера не заменит занятые файлы.
    /// </summary>
    private async void StartRestore()
    {
        if (_backups is null || _plan is null || _busy || !_backups.Writable) return;

        var plan = _plan;
        var withEngine = EngineCheck.IsChecked == true;
        var withPanel = PanelCheck.IsChecked == true;
        var withKeys = KeysConsentCheck.IsChecked == true;

        // Накат спрашивает про сервер СВОИМИ словами: он не «снимает копию» (S11).
        _purpose = BackupPurpose.Restore;

        var running = _server is not null && _server.State.Presence == ServerPresence.Running;
        var stopSucceeded = false;
        var choice = StopChoice.ContinueLive;

        if (running)
        {
            choice = await AskAboutServer();

            if (choice == StopChoice.StopAndContinue)
                stopSucceeded = await StopServer();
        }

        var decision = BackupStopDecisions.Decide(running, choice, stopSucceeded);
        if (!decision.Proceed) return;

        var liveRestore = decision.LiveCopy;
        var backups = _backups;

        // Итог прошлого наката снимается: показывать старый итог рядом с идущим — врать.
        _result = null;
        Render();

        // КНОПКА ГАСНЕТ И ПОЛУЧАЕТ ЗНАЧОК РАБОТЫ — от РЕАЛЬНОЙ операции: полоса и отсчёт пойдут
        // от разложенных записей, а не от часов (C2-a).
        BeginRestoreProgress();

        RunInBackground(
            () => backups.RunRestore(plan, withEngine, withPanel, withKeys, liveRestore),
            PanelStrings.RestoreRunning,
            outcome =>
            {
                // Три вида итога — ОДНИМ местом (`Headline`): карточка «Чем кончилось» и коротка
                // строка состояния не могут разойтись в том, что случилось.
                StatusText.Text = Headline(outcome);

                // Итог — В ОКНО, а не только в строку: карточка переживёт следующее действие.
                _result = outcome;

                backups.Refresh();

                // ВЫБОР СНИМАЕТСЯ: план читался ДО наката, а после него файлы другие — прежний
                // план обещал бы не то. Результат при этом остаётся на экране.
                SetSelection(-1);
                _plan = null;

                if (ReadinessOverride is null) _health = EngineHealthReport.Last;

                EndRestoreProgress();
            });
    }

    /// <summary>
    /// ЗАКРЫТИЕ НА СЕРЕДИНЕ КОПИИ: СПРОСИТЬ, А НЕ ЗАМОЛЧАТЬ (DEF-045, 2.4.0).
    ///
    /// **Почему закрытие ОТМЕНЯЕТСЯ, а не «спрашивается потом».** Вопрос задаётся в тот миг,
    /// когда окно уже закрывают: если пропустить закрытие, спрашивать будет некого.
    ///
    /// ⚠️ **«Прервать» не предлагается:** отмены у копии нет (`IBackupControl` без
    /// CancellationToken), и кнопка, которая ничего не прерывает, была бы ложью.
    /// </summary>
    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        // Уже закрываемся по ответу человека — не спрашиваем второй раз.
        if (_allowClose || _closed) return;

        // Копия/накат не идёт — закрываемся молча: спрашивать не о чем.
        if (!_busy) return;

        e.Cancel = true;

        if (_askingBusyClose) return;

        _askingBusyClose = true;

        // Вопрос — ПОСЛЕ обработки события: показывать диалог изнутри Closing нельзя.
        UiThread.PostTo(_ui, () => _ = AskAndCloseAsync());
    }

    /// <summary>Задать вопрос и, если человек велел, закрыть окно. Один путь на вопрос и на закрытие.</summary>
    private async Task AskAndCloseAsync()
    {
        BusyCloseAsked++;

        var choice = BusyCloseForTests is not null
            ? BusyCloseForTests()
            : await AskBusyClose();

        _askingBusyClose = false;

        if (choice != BusyCloseChoice.LeaveInBackground) return;

        _allowClose = true;
        Close();
    }

    /// <summary>Спросить настоящим окном. Проверка без экрана подставляет ответ выше.</summary>
    private async Task<BusyCloseChoice> AskBusyClose()
    {
        var dialog = new BusyCloseWindow();

        await dialog.ShowDialog(this);

        return dialog.Choice;
    }

    /// <summary>Спросить про работающий сервер. Возвращает выбор человека, а не решение окна.</summary>
    private async Task<StopChoice> AskAboutServer()
    {
        // Проверка без экрана: диалог показать некому, ответ задан проверкой.
        if (StopChoiceForTests is not null) return StopChoiceForTests();

        var dialog = new BackupStopWindow();
        dialog.Attach(_server?.State.Port ?? 0, _purpose);

        return await dialog.ShowDialog<StopChoice>(this);
    }

    /// <summary>
    /// Погасить сервер перед копией или накатом. СВОЙ сервер панель гасит свободно; найденный
    /// и взятый под управление — только по отдельному подтверждению КАЖДЫЙ РАЗ.
    /// </summary>
    private async Task<bool> StopServer()
    {
        if (_server is null) return false;

        // Спрашивать ли подтверждение — это ОТДЕЛЬНЫЙ вопрос от «есть ли уже согласие».
        var confirmed = false;

        if (ServerDecisions.NeedsStopConfirmation(
                _server.Owner, _server.State.Presence, _server.ConsentRemembered))
        {
            var state = _server.State;
            var dialog = new ConfirmStopWindow();
            dialog.Attach(state.Port, state.Pid, state.ProcessName);

            confirmed = await dialog.ShowDialog<bool>(this);
            if (!confirmed) return false;
        }
        else
        {
            // Свой сервер — процесс панели, и подтверждения ему не нужно.
            confirmed = true;
        }

        var server = _server;

        _busy = true;
        StatusText.Text = PanelStrings.ServerStopping;
        Render();

        var stopped = await Task.Run(() => server.Stop(confirmed));

        _busy = false;

        if (stopped.Presence != ServerPresence.Stopped)
            StatusText.Text = string.Format(
                CultureInfo.CurrentCulture,
                BackupStopDecisions.StopFailedFormat(_purpose),
                stopped.Detail);

        Render();
        return stopped.Presence == ServerPresence.Stopped;
    }

    /// <summary>
    /// Выполнить работу в фоне и вернуть окно в рабочее состояние. Тот же приём, что в главном окне:
    /// синхронная копия на сотни мегабайт заморозила бы интерфейс.
    /// </summary>
    private void RunInBackground<T>(Func<T> work, string busyText, Action<T> done)
    {
        _busy = true;
        StatusText.Text = busyText;
        Render();

        Task.Run(work).ContinueWith(task => UiThread.PostTo(_ui, () =>
        {
            _busy = false;

            // ОПЕРАЦИЯ КОНЧИЛАСЬ — чем бы ни кончилась: полоса хода больше не живая.
            EndRestoreProgress();

            // И ПОЛОСА КОПИИ тоже: операция кончилась — ход не может остаться на экране.
            // Здесь, а не только в `done`: отказ из фона тоже обязан её убрать.
            _copyRunning = false;

            // ОКНО ЗАКРЫЛИ, ПОКА РАБОТА ШЛА (DEF-045): органы закрытого окна уже не наши, и
            // трогать их нельзя. Итог при этом НЕ теряется — его записал домен.
            if (_closed) return;

            if (task.IsCompletedSuccessfully)
            {
                done(task.Result);
            }
            else
            {
                StatusText.Text = string.Format(
                    CultureInfo.CurrentCulture,
                    PanelStrings.BackupFailedFormat,
                    task.Exception?.GetBaseException().Message ?? PanelStrings.BackupUnknown);
            }

            Render();
        }));
    }
    // ==================================================================== C2-a (t44): подробности строк
    // Два уровня и только два: базовая строка → разворот с двумя секциями. Третьего уровня нет —
    // так сказал владелец 19.11.2026 (`design3\design-itog4.md` §2 п. 4).

    /// <summary>Просьба открыть настройки на поле «Папка копий» — дверь зовёт связка панели.</summary>
    public event Action? BackupFolderSettingsRequested;

    /// <summary>Шов ТОЛЬКО для проверок: что ответит дверь «показать папку этой копии».</summary>
    internal Func<BackupEntry, string>? CopyFolderDoorForTests { get; set; }

    /// <summary>Номер раскрытой строки копии (-1 — ни одной), для проверок без экрана.</summary>
    public int ExpandedEntry => _expandedIndex;

    /// <summary>Виден ли ход наката — для проверок без экрана.</summary>
    public bool RestoreProgressVisible => RestoreProgressPanel.IsVisible;

    /// <summary>Виден ли ход снятия копии — для проверок без экрана.</summary>
    public bool CopyProgressVisible => CopyRunningPanel.IsVisible;

    /// <summary>Полоса хода копии неопределённая (макет backup/04) — для проверок без экрана.</summary>
    public bool CopyProgressIndeterminate => CopyProgressBar.IsIndeterminate;

    /// <summary>Заголовок плашки итога снятия — для проверок без экрана.</summary>
    public string CopyResultTitle => CopyResultHeading.Text ?? string.Empty;

    /// <summary>Единственная строка плашки итога снятия — для проверок без экрана.</summary>
    public string CopyResultLine => CopyResultText.Text ?? string.Empty;

    /// <summary>Строка хода наката — для проверок без экрана.</summary>
    public string RestoreProgressLine => RestoreProgressText.Text ?? string.Empty;

    /// <summary>Сколько показывает полоса хода (0…1) — для проверок без экрана.</summary>
    public double RestoreProgressValue => RestoreProgressBar.Value;

    /// <summary>
    /// СКОЛЬКО РАЗ ХОД НАКАТА ДЕЙСТВИТЕЛЬНО ОБНОВИЛ ОКНО (F2, t31) — для проверок без экрана.
    /// На потоке событий это число обязано быть на порядки меньше самих событий: иначе очередь
    /// диспетчера снова забита, и окно не отвечает.
    /// </summary>
    public int RestoreProgressShown => Volatile.Read(ref _restoreProgressShown);

    /// <summary>РАСКРЫТЬ/СВЕРНУТЬ ПОДРОБНОСТИ КОПИИ — одна дверь у шеврона строки и у проверок.</summary>
    public void ToggleDetails(int index)
    {
        if (_backups is null || _busy) return;

        _expandedIndex = _expandedIndex == index ? -1 : index;

        // Пересобрать обязательно: разворот — вторая строка таблицы, номера строк меняются.
        // Список при этом ТОТ ЖЕ — выбор и сам разворот переживают пересборку.
        var entries = _backups.Entries;
        _listedSignatures = entries.Select(BackupTableView.Signature).ToArray();
        _listedExpanded = _expandedIndex;

        BackupTableView.Fill(
            EntriesTable, entries, _selectedIndex, _expandedIndex, ChooseEntry, ToggleDetails, CopyDetails);
    }

    /// <summary>
    /// ПОКАЗАТЬ ПАПКУ ЭТОЙ КОПИИ (C2-a). Дверь открывает именно её каталог, а не папку копий:
    /// копия может лежать не там, где стоит умолчание, и человек ищет файл рядом с собой.
    /// </summary>
    public void OpenCopyFolder(BackupEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var error = CopyFolderDoorForTests is not null
            ? CopyFolderDoorForTests(entry)
            : CopyFolderDoor(entry);

        StatusText.Text = error;
        StatusBar.IsVisible = Status.Length > 0;
    }

    /// <summary>Дверь по умолчанию: право прогона, существование каталога и ошибка — как у папки копий.</summary>
    private string CopyFolderDoor(BackupEntry entry)
    {
        var folder = System.IO.Path.GetDirectoryName(entry.Path) ?? string.Empty;

        var opened = AgentBrowser.TryOpenFolder(
            _backups?.Writable == true,
            folder,
            AgentBrowser.FolderDoorWords.Backups,
            mustExist: true,
            AgentBrowser.OpenWithShell,
            _ => { },
            out var error);

        return opened ? string.Empty : error;
    }

    /// <summary>Разложить подробности трёх раскрывающихся строк: папка, режим, состав.</summary>
    private void RenderDetails()
    {
        if (_backups is null) return;

        // ПАПКА: по умолчанию ли она и что в ней лежит — числами (words-c2 §4.1).
        var free = ReadinessOverride is not null ? ReadinessOverride.Free : DiskSpace.Free(_backups.Folder);
        var freeWords = free is null ? PanelStrings.BackupReadyPlaceUnknown : BackupFormat.Size(free.Value);
        var used = _backups.Entries.Sum(entry => entry.Bytes);

        FolderDetails.SetSections(new[]
        {
            new DetailsSection(PanelStrings.BackupFolderLabel, new[]
            {
                new DetailsFact(
                    PanelStrings.DetailsDefaultLabel,
                    _backups.FolderFromDefault ? PanelStrings.DetailsFolderDefault : PanelStrings.DetailsFolderCustom),
                new DetailsFact(
                    PanelStrings.BackupFolderLabel,
                    string.Format(
                        CultureInfo.CurrentCulture,
                        PanelStrings.DetailsFolderContentsFormat,
                        _backups.Entries.Count,
                        BackupFormat.Size(used),
                        freeWords)),
            }, FolderExpansionBody),
        });


        // РЕЖИМ: что не попадёт, лишние имена и оценка — только то, что домен ЗНАЕТ.
        var scope = _backups.Scope;
        var scopeFacts = new List<DetailsFact> { new(PanelStrings.DetailsScopeSkipsLabel, Hint(scope)) };

        if (_backups.ExtraExclusions.Count > 0)
            scopeFacts.Add(new DetailsFact(PanelStrings.DetailsScopeExtraLabel, string.Join(", ", _backups.ExtraExclusions)));

        if (_estimates.TryGetValue(scope, out var estimate) && estimate is long known && known > 0)
        {
            scopeFacts.Add(new DetailsFact(
                PanelStrings.BackupTableSize,
                string.Format(CultureInfo.CurrentCulture, PanelStrings.DetailsScopeEstimateFormat, BackupFormat.Size(known))));
        }

        ScopeDetails.SetSections(new[]
        {
            new DetailsSection(PanelStrings.BackupScopeLabel, scopeFacts, ScopeExpansionBody),
        });


        // «ЧТО ПОПАДЁТ» — РАСКРЫВАЮЩАЯСЯ СТРОКА (design-itog3 §2 п.3), как и остальные строки карточки.
        //
        // ⚠️ НАЗВАННОЕ ОТСТУПЛЕНИЕ ПО СЛОВАМ: отдельного ключа для ЗАГОЛОВКА этой секции в словаре
        // НЕТ (`DetailsSectionWillContain` не заказан), а выдумывать слова нельзя. Поэтому заголовком
        // взято существующее слово `DetailsSectionInside` («Что внутри»), а содержимое собрано
        // целиком из готовых: `BackupInsideData`/`BackupInsideServerFormat`/`BackupInsideNoServer`
        // (что войдёт), `BackupInsideKeysYes|No` (ключи) и `BackupKeysWarning` (цена ключей — до
        // нажатия, а не после). Базовая строка остаётся `BackupWillContainFormat`.
        var inside = new List<DetailsFact>
        {
            new(
                PanelStrings.BackupTableInside,
                string.Join(
                    " · ",
                    PanelStrings.BackupInsideData,
                    _backups.InstalledEngineVersion.Length > 0
                        ? string.Format(
                            CultureInfo.CurrentCulture,
                            PanelStrings.BackupInsideServerFormat,
                            _backups.InstalledEngineVersion)
                        : PanelStrings.BackupInsideNoServer)),
            new(
                PanelStrings.DetailsKeyLabel,
                _backups.WithKeys ? PanelStrings.BackupInsideKeysYes : PanelStrings.BackupInsideKeysNo),
        };

        if (_backups.WithKeys)
        {
            inside.Add(new DetailsFact(PanelStrings.BackupTableFeatures, PanelStrings.BackupKeysWarning, warning: true));
        }

        WillContainDetails.SetSections(new[]
        {
            new DetailsSection(PanelStrings.DetailsSectionInside, inside, CompositionExpansionBody),
        });

    }

    /// <summary>
    /// РАЗВОРОТ СТРОКИ КОПИИ: ровно две секции — «Что внутри» и «Состояние» (R7/t39).
    /// Вес и число файлов сюда НЕ переезжают: они остаются в базовой строке, так сказал владелец.
    /// </summary>
    private IReadOnlyList<DetailsSection> CopyDetails(BackupEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var version = entry.Readable && entry.EngineVersion.Length > 0
            ? string.Format(CultureInfo.CurrentCulture, PanelStrings.DetailsCopyVersionFormat, entry.EngineVersion)
            : PanelStrings.DetailsCopyVersionUnknown;

        var health = entry.EngineBroken
            ? PanelStrings.BackupFeatureBroken
            : entry.EngineForeign
                ? PanelStrings.BackupFeatureForeign
                : PanelStrings.BackupFeatureLive;

        // «Проверка» — то, что список ДЕЙСТВИТЕЛЬНО знает: опись прочиталась или нет. Отдельного
        // «7-Zip прогнан» в описи строки нет, и выдавать одно за другое панель не станет.
        var check = entry.Readable ? PanelStrings.BackupZipVerified : PanelStrings.BackupZipBroken;

        var keys = entry.WithKeyRing ? PanelStrings.BackupInsideKeysYes : PanelStrings.BackupInsideKeysNo;

        var inside = new List<DetailsFact>
        {
            new(PanelStrings.DetailsVersionLabel, version),
            // ⚠️ «Состава» числом здесь НЕТ: вес и число файлов остаются в базовой строке — так сказал
            // владелец 19.11.2026. В развороте — ЧТО внутри словами (данные · сервер DSH версии).
            new(PanelStrings.BackupTableInside, BackupTableView.Inside(entry)),
            new(PanelStrings.DetailsKeyLabel, keys),
            new(PanelStrings.DetailsPathLabel, DisplayMask.Path(entry.Path)),
        };

        var state = new List<DetailsFact>
        {
            new(PanelStrings.DetailsHealthLabel, health, bad: entry.EngineBroken, warning: entry.EngineForeign),
            new(PanelStrings.DetailsCheckLabel, check, bad: !entry.Readable),
        };

        if (entry.Marks.Count > 0)
            state.Add(new DetailsFact(PanelStrings.BackupTableFeatures, string.Join(", ", entry.Marks)));

        // ДВЕРЬ «ОТКРЫТЬ ПАПКУ КОПИИ» — маленькая кнопка со значком папки (слово владельца).
        var open = new Button
        {
            Content = SmallButton(DetailsView.FolderIcon(), PanelStrings.BackupCopyOpenFolderButton),
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 2, 8, 2),
            FontSize = 12,
            MinHeight = 24,
        };
        // ⚠️ МАЛЕНЬКАЯ КНОПКА — НАЗВАННОЕ ОТСТУПЛЕНИЕ от общей высоты кнопок панели: так сказал
        // владелец 19.11.2026 («маленькая кнопка со значком»), и класс говорит это проверке ритма.
        open.Classes.Add("smallDoor");
        PanelToolTip.Set(open, PanelStrings.TipBackupCopyOpenFolderButton);
        open.Click += (_, _) => OpenCopyFolder(entry);

        var openRow = new StackPanel { Orientation = Orientation.Horizontal };
        openRow.Children.Add(open);

        return new[]
        {
            new DetailsSection(PanelStrings.DetailsSectionInside, inside, openRow),
            new DetailsSection(PanelStrings.DetailsSectionState, state),
        };
    }

    /// <summary>Маленькая кнопка со значком: значок слева, слово справа, зазор 8.</summary>
    private static Control SmallButton(Geometry glyph, string text)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };

        line.Children.Add(new PathIcon { Data = glyph, Width = 13, Height = 13, VerticalAlignment = VerticalAlignment.Center });
        line.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });

        return line;
    }

    // ------------------------------------------------------------- ход наката: полоса и отсчёт

    /// <summary>
    /// САМОЕ СВЕЖЕЕ СОСТОЯНИЕ ХОДА, ещё не показанное (F2, t31). Событие приходит на КАЖДУЮ
    /// обработанную запись, и на медленном накате это десятки тысяч вызовов; здесь лежит последнее,
    /// а на показ ставится одно отложенное задание.
    /// </summary>
    private RestoreProgress? _restoreProgressLatest;

    /// <summary>Отложенное задание показа уже стоит (0/1; меняется только под <see cref="_restoreProgressGate"/>).</summary>
    private int _restoreProgressPosted;

    /// <summary>Сколько раз ход ДЕЙСТВИТЕЛЬНО показан окну — счётчик проверки коалесцирования.</summary>
    private int _restoreProgressShown;

    private readonly object _restoreProgressGate = new();

    /// <summary>Накат начинается: кнопка гаснет и получает значок работы, полоса — на виду.</summary>
    private void BeginRestoreProgress()
    {
        RestoreProgressBoard.Reset();
        ForgetRestoreProgress();
        _restoreProgressShown = 0;

        RestoreProgressBar.Value = 0;
        RestoreProgressText.Text = PanelStrings.RestoreUnpackIndeterminate;
        RestoreProgressPanel.IsVisible = true;

        SetRestoreBusy(true);
    }

    /// <summary>Накат кончился — полоса и значок работы уходят, кнопка снова называет действие.</summary>
    private void EndRestoreProgress()
    {
        ForgetRestoreProgress();
        RestoreProgressPanel.IsVisible = false;
        RestoreProgressBar.Value = 0;
        SetRestoreBusy(false);
    }

    private void SetRestoreBusy(bool busy)
    {
        if (!busy)
        {
            RunRestoreButton.Content = PanelStrings.RestoreRunButton;
            return;
        }

        var icon = new PathIcon
        {
            Data = Geometry.Parse("M9,1 A8,8 0 1 1 1,9"),
            Width = 13,
            Height = 13,
            RenderTransform = _spin ??= new RotateTransform(),
            RenderTransformOrigin = RelativePoint.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        line.Children.Add(icon);
        line.Children.Add(new TextBlock
        {
            Text = PanelStrings.RestoreRunning,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        });

        RunRestoreButton.Content = line;

        // ⚠️ ВРАЩЕНИЕ — ОТ РАБОТЫ, А НЕ ОТ ЧАСОВ: значок поворачивается на каждом шаге операции
    }

    /// <summary>
    /// Ход пришёл от операции: числа и остаток берутся у неё, окно только показывает.
    ///
    /// ⚠️ ЗОВЁТСЯ НА КАЖДУЮ ЗАПИСЬ (F2, t31). На медленном накате это тридцать тысяч событий, и
    /// «поставить показ на каждое» значит забить очередь диспетчера: окно переставало отвечать
    /// на двести секунд, а полоса стояла на нуле до самого финиша (замер t30c: 334,8 с / 30 003
    /// файла, UIA блокировалась 117 с). Поэтому запоминается САМОЕ СВЕЖЕЕ состояние, а на показ
    /// ставится ОДНО задание: пока оно ждёт, события только обновляют память, и очередь не растёт.
    /// </summary>
    private void OnRestoreProgress(RestoreProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);

        if (_closed) return;

        lock (_restoreProgressGate)
        {
            _restoreProgressLatest = progress;

            if (_restoreProgressPosted != 0) return;   // показ уже стоит — он возьмёт самое свежее
            _restoreProgressPosted = 1;
        }

        // ОЧЕРЕДЬ НАПЕРЁД (Background): перерисовка и ответ человеку важнее показа счётчика.
        if (UiThread.PostTo(_ui, ShowLatestRestoreProgress, DispatcherPriority.Background)) return;

        // Нитки интерфейса нет — задание не ушло: снимаем флаг, иначе показ не повторится никогда.
        lock (_restoreProgressGate) _restoreProgressPosted = 0;
    }

    /// <summary>
    /// ПОКАЗАТЬ САМЫЙ СВЕЖИЙ ХОД (F2, t31): одно отложенное задание на все события. Берёт последнее
    /// состояние, а не то, с которым пришло, — иначе поток событий снова стал бы потоком показов.
    /// Значения по-прежнему от операции (<see cref="RestoreProgressBoard"/>), часов-имитации нет.
    /// </summary>
    private void ShowLatestRestoreProgress()
    {
        RestoreProgress? progress;

        lock (_restoreProgressGate)
        {
            progress = _restoreProgressLatest;
            _restoreProgressLatest = null;
            _restoreProgressPosted = 0;
        }

        if (progress is null || _closed || !RestoreProgressPanel.IsVisible) return;

        // СЧЁТЧИК ФАКТИЧЕСКИХ ПОКАЗОВ: им проверка доказывает, что событий было 30 000, а показов
        // на порядки меньше (F2, t31). Считается здесь, а не при постановке: интересует показ.
        Interlocked.Increment(ref _restoreProgressShown);

        RestoreProgressBar.Value = progress.Fraction;

        // Значок поворачивается на шаг работы: у застрявшей операции он стоит.
        if (_spin is not null) _spin.Angle = (_spin.Angle + 30) % 360;

        var remaining = RestoreProgressBoard.Remaining(progress, DateTime.UtcNow);

        RestoreProgressText.Text = remaining is null
            ? PanelStrings.RestoreUnpackIndeterminate
            : string.Format(
                CultureInfo.CurrentCulture, PanelStrings.RestoreUnpackProgressFormat, MmSs(remaining.Value));
    }

    /// <summary>Забыть отложенный показ: новый накат и его конец не должны показать чужой ход.</summary>
    private void ForgetRestoreProgress()
    {
        lock (_restoreProgressGate)
        {
            _restoreProgressLatest = null;
            _restoreProgressPosted = 0;
        }
    }

    /// <summary>Минуты и секунды без часов: «01:07». Часы не нужны — накат идёт минутами.</summary>
    private static string MmSs(TimeSpan value)
    {
        var span = value < TimeSpan.Zero ? TimeSpan.Zero : value;

        return ((int)span.TotalMinutes).ToString("00", CultureInfo.InvariantCulture) + ":" +
               span.Seconds.ToString("00", CultureInfo.InvariantCulture);
    }

    /// <summary>Значок работы крутится одним и тем же оборотом — второй анимации не заводим.</summary>
    private RotateTransform? _spin;
}
