using System.Threading.Tasks;
using Avalonia.Automation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DshPanel.Agents;
using DshPanel.Autostart;
using DshPanel.Backup;
using DshPanel.Balance;
using DshPanel.Localization;
using DshPanel.Peak;
using DshPanel.Pricing;
using DshPanel.Server;
using DshPanel.Settings;
using DshPanel.Shell;
using DshPanel.Update;

namespace DshPanel.Views;

/// <summary>
/// Окно настроек. Показывает ровно то, что панель умеет СЕЙЧАС, и ничего «на будущее»:
/// рабочую папку сервера, папку копий, тему оформления, автозапуск, баланс и тариф активного
/// агента и честный отчёт о том, что панель видит вокруг себя.
///
/// **Дверь в «О программе» живёт ЗДЕСЬ** (решение владельца 27.09.2026: «„о программе“ не туда
/// воткнул. Предлагаю перенести вообще в настройки»). Это ДВЕРЬ, а не настройка: она стоит
/// в нижней строке рядом с «Сохранить», ВНЕ прокрутки раздела, — и потому видна при любом
/// разделе. В списке разделов ей места нет: список — это настройки, и пункт, который ничего
/// не настраивает, ломал бы и список, и подсветку выбранного раздела. Само окно осталось одно
/// на всю панель: его держит слот связки, и дверь лишь сообщает о просьбе.
///
/// Чего здесь СОЗНАТЕЛЬНО нет и почему:
///
/// * **порт сервера** — здесь ЕСТЬ (решение владельца 24.09.2026, значение пересмотрено
///   26.09.2026): постоянный порт своего сервера, умолчание — 3080, тот же адрес, на котором
///   стояла панель 1.x. Запрет на ЗАНЯТИЕ этого порта остался у прогонов проверки и живёт
///   в контроллере сервера, а не в этом окне: файл настроек принадлежит человеку;
/// * **сводка по всем агентам** — решение владельца: отдельное окно со балансами всех
///   установленных агентов планируется на следующие версии. Пока в окне активный агент;
/// * **язык** — появится вместе со своим кодом (этап 5).
///
/// **Папка копий появилась 26.09.2026** вместе с окном копий: сам экран копий — отдельное окно
/// (решение владельца), а его НАСТРОЙКА живёт здесь, в настройках. Это не противоречие:
/// «главное окно функциональное, настройки — в настройках», а копия — действие, а не настройка.
///
/// Поле, которое ничего не меняет, вреднее пустого места: человек ставит галочку, ничего
/// не происходит, и он перестаёт верить остальным.
/// </summary>
public partial class SettingsWindow : Window, IQuietClose, IUpdateSectionWindow, IAboutSectionWindow
{
    // ⏹ СОБЫТИЯ «ОТКРЫТЬ ОКНО КОПИЙ» У ОКНА НАСТРОЕК БОЛЬШЕ НЕТ (t17, круг 11). Карточка
    // «Окно копий» снята из раздела «Копии» по слову владельца 29.11.2026 («выглядит очень нелепо
    // как отдельный пункт в настройках»), и поднимать здесь больше нечего: мёртвое событие давало
    // CS0067, а мёртвая подписка в App — читалась как живая дверь. Вход в окно копий остался ОДИН:
    // кнопка «Резервное копирование…» в главном окне (`App: MainWindow.BackupsRequested`).

    private ISettingsControl? _settings;
    private IAutostartControl? _autostart;
    private IBalanceControl? _balance;
    private IPricingControl? _pricing;
    private AutostartPanelModel _autostartModel = new();

    /// <summary>
    /// РАЗДЕЛ «ТЕЛЕФОН» (этап F1.d) — дверь к решениям о телефоне: рубильник, порт, код
    /// сопряжения, список подключённых и адрес своей сети.
    ///
    /// ⚠️ **Ни одного своего решения здесь нет, и это тот же приём, что у раздела «Обновление».**
    /// Решение о том, годится ли адрес телефону, живёт в <see cref="PhoneDecisions.Suitable"/>,
    /// раскладка данных системы в адрес — в <see cref="NetworkAddresses"/>, слова о состоянии —
    /// в <see cref="PhoneDecisions"/> и <see cref="PhoneDecisions.PairingCodeText"/>. Окно только
    /// показывает готовое и просит у двери сделать то, что человек нажал.
    ///
    /// <see cref="IPhoneSection"/> нет (окно построено без связки — так его видят некоторые
    /// проверки) — раздел честно говорит, что телефоном в этом прогоне не управляют, а не
    /// показывает пустые поля без объяснения.
    /// </summary>
    private IPhoneSection? _phone;

    /// <summary>
    /// ДВЕРЬ БРАНДМАУЭРА (этап F4, кусок 1) — ОТДЕЛЬНЫМ ЧЛЕНОМ, а не внутри двери телефона.
    ///
    /// ⚠️ Почему отдельно. Правило брандмауэра — ИЗМЕНЕНИЕ НА МАШИНЕ, и права у него свои
    /// (<see cref="RunRights.MayChangeFirewall"/>): окно, которое умеет ставить правило, и окно,
    /// которое показывает состояние телефона, — разные двери, и слей их в одну, «нет права»
    /// у прогона проверки стало бы «нет телефона».
    ///
    /// ⚠️ Двери нет — раздел честно говорит, что брандмауэром в этом прогоне не управляют
    /// (<see cref="PanelStrings.FirewallNoDoor"/>), и НИ ОДНОГО чтения правил не делает:
    /// у съёмки (`--shot settings-phone`) двери нет вовсе, поэтому кадр не ходит в `netsh`.
    /// </summary>
    private IFirewallDoor? _firewall;

    /// <summary>
    /// СВОЯ нитка интерфейса, взятая при постройке окна (t13 — тот же класс, что Н-1).
    ///
    /// ⚠️ Через неё возвращаются ответы фоновой работы: главное действие раздела (OnPhoneOpenClick →
    /// FinishPhoneOpen), тихая уборка (OnFirewallRemoveClick → FinishFirewallRemove) и подготовка
    /// обновления (PrepareNow). Память общей двери одна на процесс,
    /// и её забывает проверка «нитки нет вовсе», идущая параллельно; тогда ответ не доходил,
    /// а кнопка брандмауэра / раздел обновления оставались занятыми навсегда.
    /// </summary>
    private readonly Dispatcher _ui;

    /// <summary>
    /// НИТКА ИНТЕРФЕЙСА ОКНА НАСТРОЕК ИЛИ ГРОМКИЙ ОТКАЗ (t13). Текст называет СВОЁ окно
    /// (см. `UiThread.RequireWindow`); проверяется это решение, а не постройка окна: окно на нитке
    /// без платформы построить нельзя (базовый `Window` падает первым).
    /// </summary>
    internal static Dispatcher RequireUiThread(Dispatcher? captured) =>
        UiThread.RequireWindow(captured, "ОКНО НАСТРОЕК");
    /// <summary>Последнее прочитанное состояние правила — по нему решается, что сделает кнопка.</summary>
    private FirewallState? _firewallState;

    /// <summary>Идёт изменение: кнопка выключена, второй раз не жмётся, сказано «ждём подтверждения».</summary>
    private bool _firewallBusy;

    /// <summary>
    /// ЗАНЯТОСТЬ «ПРОВЕРИТЬ ОКРУЖЕНИЕ» (t46): работа — чтение диска, netsh и версий, и она идёт
    /// в стороне от нитки окна. Кнопка гаснет ВМЕСТЕ с операцией и оживает её концом.
    /// </summary>
    private bool _envBusy;

    /// <summary>Подписка на «факты пробы пришли» — снимается при повторной привязке окна.</summary>
    private Action? _skillsChanged;

    /// <summary>Строка-действие «Живая проба умений» — ВНЕ списка умений (t38, F1): своя форма.
    /// Держим её, чтобы перерисовка не плодила копии в карточке.</summary>
    private Border? _skillsProbeLine;


    /// <summary>
    /// СЛОВО ПОСЛЕ ГЛАВНОГО ДЕЙСТВИЯ (карточка 1) — ВМЕСТЕ СО СНИМКОМ СОСТОЯНИЯ, О КОТОРОМ ОНО СКАЗАНО.
    ///
    /// ⚠️ **Без снимка строка врала (находка F1 ревью t8).** 14.11.2026 после успешного нажатия под
    /// главной строкой «Подключение с телефона не открыто» оставалось «Подключение с телефона открыто:
    /// входящие на порт 43127 разрешены» — дверь к тому времени уже упала, а слово жило своей жизнью.
    /// Теперь строка держится только пока Allowed, Listening и наличие правила ТЕ ЖЕ, что при её
    /// появлении; сменились — она гаснет (тот же класс лжи, что DEF-163, только об исходе действия).
    /// </summary>
    private sealed record PhoneAfterNote(string Text, bool Allowed, bool Listening, FirewallPresence? Presence);

    /// <summary>Слово после, уже привязанное к состоянию. <c>null</c> — строки нет.</summary>
    private PhoneAfterNote? _phoneAfter;

    /// <summary>
    /// Слово после, ЖДУЩЕЕ БЛИЖАЙШЕЙ ОТРИСОВКИ: снимок состояния есть только там (окно знает его
    /// из того же чтения, из которого рисует карточку). Ставится в <c>FinishPhoneOpen</c>.
    /// </summary>
    private string _phoneAfterPending = string.Empty;

    /// <summary>Проверка выпусков для РАЗДЕЛА «Обновление» — единственное место, где он показан.</summary>
    private IUpdateControl? _update;

    /// <summary>Дверь блока движка (даёт `App`; может молчать).</summary>
    private IEngineUpdateSection? _engineUpdate;

    /// <summary>Человек нажал «Да, поставить непроверенную» — согласие РАЗОВОЕ и снимается.</summary>
    private bool _engineFreshConfirmed;

    /// <summary>Идёт обновление движка: кнопки блока на это время недоступны, окно остаётся живым.</summary>
    private bool _engineBusy;

    /// <summary>Подставная дверь вопроса (проверки); у человека её нет — вопрос задаёт своё окно.</summary>
    private Func<PanelQuestion, Task<bool>>? _engineAsk;

    /// <summary>Подставная дверь браузера для ссылки на выпуски движка (проверки); у человека — своя.</summary>
    private Func<string, string>? _engineBrowse;

    /// <summary>Движок установки для того же раздела: готовит замену файлов и запускает сценарий.</summary>
    private IUpdateInstall? _install;

    /// <summary>«Запомнить пропущенную версию» — владелец настроек, как и у прочих одиночных решений.</summary>
    private Func<string, bool>? _skipUpdate;

    /// <summary>
    /// Закрыть панель ПОСЛЕ запуска сценария замены — общая дверь панели
    /// (<c>PanelShell.Exit</c>). Единственный случай, когда панель просят завершиться, и зовётся
    /// он ровно по щелчку человека.
    /// </summary>
    private Action? _exitForUpdate;

    /// <summary>
    /// СОСТОЯНИЕ ПОДГОТОВКИ ОБНОВЛЕНИЯ — ОБЪЕКТ УРОВНЯ ПАНЕЛИ, а не поле окна (DEF-058, 2.4.2).
    /// У человека его создаёт <c>App</c> и передаёт доводом <see cref="Attach"/>: одно состояние
    /// на процесс, поэтому закрытое окно больше не «забывает», что подготовка идёт.
    ///
    /// ⚠️ Здесь заводится СВОЁ только для окна, построенного без панели (проверки вида, съёмка
    /// кадра): это названный случай, а не второй дом состояния — у человека оно всегда приходит
    /// доводом. Показывать и менять его окно может только через двери объекта.
    /// </summary>
    private PanelUpdateState _updateState = new();

    /// <summary>
    /// ЧТО РАЗДЕЛ ПОКАЗАЛ В ПРОШЛЫЙ РАЗ. Нужно не для красоты: ход подготовки поднимает
    /// <see cref="PanelUpdateState.Changed"/> на каждый прочитанный буфер куска (сотни раз за
    /// загрузку), и перерисовывать весь раздел — с разбором заметок к выпуску — на каждое такое
    /// сообщение значит делать лишнюю работу. Полоса хода обновляется всегда, а весь раздел —
    /// только когда сменилось занятость, готовность или строка состояния.
    /// </summary>
    private (bool Busy, UpdatePreparation? Prepared, string Status) _shownUpdate;

    private IReadOnlyList<WorkDirSuggestion> _suggestions = Array.Empty<WorkDirSuggestion>();

    /// <summary>
    /// ОТКУДА БЕРУТСЯ АДРЕСА МАШИНЫ. По умолчанию — НАСТОЯЩАЯ дверь
    /// (<see cref="RealNetworkAddresses.Read"/>): раздел показывает то, что есть у человека.
    /// Проверка подставляет своё ЗНАЧЕНИЕ той же двери (<c>RealNetworkAddresses.Test</c>), а не
    /// свой путь: тогда проверенное правило держится на продукте, а не на стенде.
    /// </summary>
    private Func<IReadOnlyList<RawAddress>> _phoneAddresses = RealNetworkAddresses.Read;

    /// <summary>
    /// Что делать с адресом ПЕРЕД ПОКАЗОМ. **У человека маски НЕТ** (<c>null</c>) — он видит свой
    /// адрес как есть, иначе не смог бы набрать его на телефоне руками. У кадра маска есть
    /// (`Program.MaskAddress`): кадр уезжает в README, и номер адреса машины в нём лишний
    /// (решение владельца 11.10.2026).
    ///
    /// ⚠️ Маска стоит ЗДЕСЬ, а не в двери адресов, и это не перестановка: замаскированный адрес
    /// перестал бы быть адресом (в нём буква), и правило выбора (<c>PhoneDecisions.Suitable</c>)
    /// отбросило бы его как негодный. **Маскируется ПОКАЗ, а не решение.**
    ///
    /// ⚠️ <c>null</c> — не «то же самое, что тождество», а отдельный ответ: по нему видно, что
    /// это НЕ прогон съёмки, и QR рисуется для настоящего адреса (`RenderPhoneQr`).
    /// </summary>
    private Func<string, string>? _phoneAddressMask;

    /// <summary>Идёт раскладка списка кандидатов: отличить выбор ЧЕЛОВЕКА от нашей же подстановки.</summary>
    private bool _phoneAddressRendering;

    /// <summary>Последний выпущенный код — для проверок без экрана (человеку он виден крупно).</summary>
    public string PhoneCode { get; private set; } = string.Empty;

    /// <summary>
    /// ИДЁТ ВЫПУСК НОВОГО КОДА (t45): кнопка гаснет ВМЕСТЕ с операцией, второй щелчок не проходит.
    /// Код выпускает дверь, и ожидание — это её работа, а не таймер окна.
    /// </summary>
    private bool _phoneCodeBusy;

    /// <summary>
    /// Идёт подстановка значений раздела «Телефон» при отрисовке. Один флаг на рубильник и порт:
    /// оба поднимают событие изменения, и без предохранителя окно записало бы в настройки то,
    /// что только что прочитало.
    /// </summary>
    private bool _phoneUpdating;

    /// <summary>Строка под кнопкой кода: «взяли новый» или «этот уже показан».</summary>
    private string _phoneCodeNote = string.Empty;

    private bool _updatingAutostart;
    private bool _updatingTheme;
    private bool _updatingPort;
    private bool _updatingBackupScope;
    private bool _saved;

    /// <summary>
    /// Окно закрывает САМА панель (выход из панели, снятие значка), а не человек. Тогда вопроса
    /// о несохранённой правке быть не должно: человек уже сказал «Выход», и окно, отказавшееся
    /// закрыться, держало бы панель незакрытой. Дверь — <see cref="CloseQuietly"/>.
    /// </summary>
    private bool _closingQuietly;

    /// <summary>
    /// InitializeComponent, а не AvaloniaXamlLoader.Load(this): только первый прописывает поля
    /// <c>x:Name</c>. Та же грабля, что у главного окна (`docs\STACK.md` §6, грабля 13).
    /// </summary>
    public SettingsWindow()
    {
        InitializeComponent();

        // Окно живёт на нитке интерфейса — она и есть нитка панели для общей двери
        // (`Shell\UiThread`): подготовка обновления в разделе «Обновление» возвращается сюда
        // из фона, и дверь обязана знать, куда.
        UiThread.Remember();

        // ...и ЗДЕСЬ же она берётся на память самому окну (t13): ответы фоновой работы идут
        // через `UiThread.PostTo(_ui, …)` и не зависят от того, помнит ли дверь нитку.
        _ui = RequireUiThread(UiThread.Capture());

        Icon = PanelIcon.Window;

        // В разметке НЕТ ни одного текста: заголовок, подписи и подсказки ставятся здесь
        // из строк, а те — из словаря (`Localization\ru.json`). Правило одно на все экраны.
        Title = PanelStrings.SettingsWindowTitle;
        SettingsHeadingText.Text = PanelStrings.SettingsTitle;
        GeneralSectionTitle.Text = PanelStrings.SettingsGeneral;
        GeneralSubtitleText.Text = PanelStrings.SettingsGeneralSubtitle;

        // ЗАГОЛОВКИ КАРТОЧЕК-ГРУПП РАЗДЕЛА (макет T4, `01-settings-general.html`) — СЛОВА ИЗ СЛОВАРЯ,
        // внесённые до кода (t26): своих названий групп окно не выдумывает.
        GeneralFolderCardTitle.Text = PanelStrings.SettingsServerWorkTitle;
        GeneralLookCardTitle.Text = PanelStrings.SettingsLookAndLanguageTitle;
        ThemeHintText.Text = PanelStrings.SettingsAppliesAtOnceNote;
        WorkDirLabel.Text = PanelStrings.SettingsWorkDirLabel;
        WorkDirBox.PlaceholderText = PanelStrings.SettingsWorkDirPlaceholder;
        SuggestWorkDirButton.Content = PanelStrings.SettingsSuggestButton;
        PortLabel.Text = PanelStrings.SettingsPortLabel;

        // ⚠️ ПОЯСНЕНИЕ — НАД ПОЛЕМ, ПОДСКАЗКА — ПОД НИМ (норма GOV.UK: подсказка под полем это одна
        // короткая фраза без точки; всё длинное выносится над полем обычным текстом —
        // `40-forms.md` §3 и §11(б) п. 3). До 12.10.2026 всё лежало в подсказке, и читалка читала
        // её целиком при каждом входе в поле.
        PortExplainText.Text = PanelStrings.SettingsPortExplain;
        ThemeLabel.Text = PanelStrings.SettingsThemeLabel;
        LanguageLabel.Text = PanelStrings.SettingsLanguageLabel;
        LanguageHintText.Text = PanelStrings.SettingsLanguageAppliesNextStart;

        // Длинное — НАД полем, короткое — под ним (`40-forms.md` §3, §11(б) п. 3).
        // ОДНО ПОЯСНЕНИЕ К ЯЗЫКУ (DEF-236): «применится при следующем запуске» видно строкой,
        // а длинное объяснение — подсказкой у поля (второй строки в S1 нет).
        PanelToolTip.Set(LanguageBox, PanelStrings.SettingsLanguageExplain);
        AutostartCheck.Content = PanelStrings.AutostartCheck;

        BalanceSectionTitle.Text = PanelStrings.SettingsBalanceSection;
        BalanceSectionSubtitleText.Text = PanelStrings.BalanceSectionSubtitle;
        AgentCardTitle.Text = PanelStrings.SettingsAgentGroupTitle;
        ActiveAgentLabel.Text = PanelStrings.SettingsActiveAgentLabel;

        // ПОРОГ И ГАЛОЧКА — ЕДИНСТВЕННЫЕ ОРГАНЫ РАЗДЕЛА, КРОМЕ АГЕНТА (k4=B, t51). Автообновление,
        // период и напоминание о пике из формы убраны; их значения в файле не трогаются.
        BalanceWarnCardTitle.Text = PanelStrings.SettingsBalanceWarnGroupTitle;
        BalanceWarnCheck.Content = PanelStrings.SettingsBalanceWarn;
        BalanceThresholdLabel.Text = PanelStrings.SettingsBalanceThresholdLabel;


        ServerSectionTitle.Text = PanelStrings.SettingsServerSection;
        ServerFoundTitleText.Text = PanelStrings.EnvFoundTitle;
        ServerFoundSubtitleText.Text = PanelStrings.EnvFoundSubtitle;
        CheckEnvironmentLabel.Text = PanelStrings.SettingsCheckEnvironment;
        ServerChecksTitle.Text = PanelStrings.EnvChecksTitle;
        ServerInstallFolderLabel.Text = PanelStrings.SettingsInstallFolderButton;
        ServerInstallFolderHint.Text = PanelStrings.TipSettingsInstallFolderButton;
        CheckEnvironmentButton.Content = PanelStrings.SettingsCheckEnvironment;
        SaveButton.Content = PanelStrings.SettingsSave;

        // РАЗДЕЛ «ОБНОВЛЕНИЕ»: подписи ставятся здесь, подписи и подсказки — из словаря. Один
        // набор слов на одно действие — второго места с тем же ответом в панели нет
        // (отдельного окна обновления не стало 09.10.2026), и разойтись этим словам не с чем.
        UpdateSectionTitle.Text = PanelStrings.UpdateSectionTitle;
        UpdateSectionSubtitleText.Text = PanelStrings.UpdateSectionSubtitle;
        UpdateCheckButton.Content = PanelStrings.UpdateCheckNowButton;
        PanelToolTip.Set(UpdateCheckButton, PanelStrings.TipUpdateCheckNowButton);
        UpdateCheckButton.Click += (_, _) => CheckUpdateNow();

        UpdateGithubButton.Content = PanelStrings.UpdateOpenGithubButton;
        PanelToolTip.Set(UpdateGithubButton, PanelStrings.TipUpdateOpenGithubButton);
        UpdateGithubButton.Click += (_, _) => OpenUpdateOnGithub();

        UpdateSkipButton.Content = PanelStrings.UpdateSkipButton;
        PanelToolTip.Set(UpdateSkipButton, PanelStrings.TipUpdateSkipButton);
        UpdateSkipButton.Click += (_, _) => SkipUpdateVersion();

        UpdatePrepareButton.Content = PanelStrings.UpdatePrepareButton;
        PanelToolTip.Set(UpdatePrepareButton, PanelStrings.TipUpdatePrepareButton);
        UpdatePrepareButton.Click += (_, _) => PrepareUpdate();

        // БЛОК ДВИЖКА (этапы E3.2 и E3.3): две строки, РЯД ИЗ ДВУХ кнопок и откат отдельной тихой
        // строкой под ним (решение владельца 11.10.2026), плюс выжимка про версии и ссылка на выпуск.
        // Слова и решения живут в `Server\EngineUpdateFlow`, `Server\EngineUpdateDecisions`,
        // `Server\EngineRollbackDecisions` и `Server\EngineLines`, а окно только показывает и просит —
        // работа целиком за дверью `IEngineUpdateSection` (её даёт `App`).
        EngineBlockTitle.Text = PanelStrings.EngineBlockTitle;

        // ПОДСКАЗКА — ПО СОСТОЯНИЮ, а не «обе половины сразу» (находка F-1): до первой сверки
        // вторая половина (про непроверенную версию) не показывается, потому что её кнопки ещё нет.
        EngineHintText.Text = EngineHintParts(EngineVersionStanding.Unknown, freshButtonVisible: false);
        EngineUpdateButton.Content = PanelStrings.EngineUpdateButton;
        EngineInstallFreshButton.Content = PanelStrings.EngineUpdateFreshButton;
        EngineRollbackButton.Content = PanelStrings.EngineRollbackButtonFormat;
        PanelToolTip.Set(EngineUpdateButton, PanelStrings.TipEngineUpdateButton);
        PanelToolTip.Set(EngineInstallFreshButton, PanelStrings.TipEngineInstallFreshButton);
        PanelToolTip.Set(EngineRollbackButton, PanelStrings.TipEngineRollbackYes);

        EngineUpdateButton.Click += (_, _) => RunEngineUpdate(freshWanted: false);
        EngineInstallFreshButton.Click += (_, _) => RunEngineUpdate(freshWanted: true);
        EngineRollbackButton.Click += (_, _) => RunEngineRollback();

        // ССЫЛКА «ПОКАЗАТЬ ВСЕ ВЕРСИИ» (решение владельца 13.10.2026 №6): выжимка про версии
        // скрыта по умолчанию, чтобы карточка показывала РЕШЕНИЕ и две кнопки, а не хвост текста.
        EngineNotesShowAllButton.Content = PanelStrings.EngineNotesShowAll;
        PanelToolTip.Set(EngineNotesShowAllButton, PanelStrings.EngineNotesShowAll);
        EngineNotesShowAllButton.Click += (_, _) => ToggleEngineNotes();

        EngineNotesTitleText.Text = PanelStrings.EngineNotesTitle;
        EngineNotesEmptyText.Text = PanelStrings.EngineNotesEmpty;
        EngineReleasesButton.Content = PanelStrings.EngineReleasesLink;
        PanelToolTip.Set(EngineReleasesButton, PanelStrings.TipEngineReleasesLink);
        EngineReleasesButton.Click += (_, _) => OpenEngineReleases();

        RefreshEngineBlock();

        UpdateNotesTitleText.Text = PanelStrings.UpdateNotesTitle;
        UpdateNotesEmptyText.Text = PanelStrings.UpdateNotesEmpty;

        // РАЗДЕЛ «ТЕЛЕФОН»: слова ставятся здесь, как у всех разделов. Код сопряжения и адрес
        // сюда не пишутся — их показывает разметка крупно, а значения приходят при отрисовке.
        PhoneSectionTitle.Text = PanelStrings.PhoneSectionTitle;
        // ПОЯСНЕНИЕ ПРО HTTP — В ПОДСКАЗКЕ (t77): на виду одна строка состояния.
        PanelToolTip.Set(PhoneSectionTitle, PanelStrings.PhoneSectionSubtitle);
        PhoneAllowedCheck.Content = PanelStrings.PhoneAllowedCheck;
        PhoneAccessTitleText.Text = PanelStrings.PhoneAccessTitle;
        PhoneCodeButton.Content = PanelStrings.PhoneCodeRefreshButton;
        PanelToolTip.Set(PhoneCodeButton, PanelStrings.TipPhoneCodeRefreshButton);
        PhoneCodeButton.Click += (_, _) => ShowPhoneCode();
        PhoneDevicesTitle.Text = PanelStrings.PhoneDevicesTitle;
        PhoneDevicesCountText.Text = string.Empty;
        PhoneDevicesEmptyText.Text = PanelStrings.PhoneDevicesEmpty;
        PhoneAddressTitle.Text = PanelStrings.PhoneAddressTitle;
        PhoneAddressNoteText.Text = PanelStrings.PhoneAddressNote;
        PhoneSeenText.Text = string.Empty;

        // QR: подпись и слова ставятся здесь, а САМА КАРТИНКА — при отрисовке (`RenderPhoneQr`):
        // её рисует библиотека по строке адреса, и до отрисовки этой строки ещё нет.
        PhoneQrTitle.Text = PanelStrings.PhoneQrTitle;
        PhoneQrNoteText.Text = PanelStrings.PhoneQrNote;

        PhoneAddressCombo.SelectionChanged += (_, _) => OnPhoneAddressChosen();

        UpdateReplaceButton.Content = PanelStrings.UpdateReplaceButton;
        PanelToolTip.Set(UpdateReplaceButton, PanelStrings.TipUpdateReplaceButton);
        UpdateReplaceButton.Click += (_, _) => ReplaceUpdate();

        // РАЗДЕЛ «О ПРОГРАММЕ» (u14, 2.4.0) — СЕДЬМОЙ И ПОСЛЕДНИЙ. Прежде это было ОТДЕЛЬНОЕ ОКНО
        // (отдельное окно «О программе»), а в нижней строке стояла дверь в него. Решение владельца 27.09.2026
        // (`docs\DECISIONS.md:32` — «предлагаю перенести вообще в настройки») исполнено до конца:
        // окно удалено, ответ живёт разделом, и дверь меню значка открывает ЭТОТ раздел.
        //
        // Содержание — обязательный минимум по строке дизайн-лидера (`_team\240\u14-dizayn.md`):
        // версия (числовая, без хеша), что делает панель, ЖИВЫЕ ссылки, «Сообщить о проблеме…»,
        // MIT, ©. «Закрыть» из содержания убрано вместе с окном: закрытие делает само окно
        // настроек. `AboutTranslationNote`, `AboutDonateNote` и строка отказа оставлены —
        // это ответы, а не украшение.
        AboutSectionTitle.Text = PanelStrings.AboutSectionTitle;
        AboutVersionText.Text = string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            PanelStrings.AboutVersionFormat,
            AboutInfo.PanelVersion);

        // BUILD-ID ВОЛНЫ (DEF-331): короткий коммит + имя волны, словарь — PhoneWebAboutBuild.
        // Пуст (сборка без атрибута) — строки нет вовсе, а не «Сборка: —».
        var buildId = AboutBuild.Id(typeof(SettingsWindow).Assembly);
        AboutBuildText.Text = buildId.Length > 0
            ? DshPanel.Localization.Loc.T("PhoneWebAboutBuild") + ": " + buildId
            : string.Empty;
        AboutBuildText.IsVisible = buildId.Length > 0;
        AboutPurposeHeadingText.Text = PanelStrings.AboutPurposeHeading;
        AboutPurposeText.Text = PanelStrings.AboutPurpose;
        AboutLinksHeadingText.Text = PanelStrings.AboutLinksHeading;
        AboutRepoLinkButton.Content = PanelStrings.AboutRepoLink;
        AboutDonateLinkButton.Content = PanelStrings.AboutDonateLink;
        AboutDonateNoteText.Text = PanelStrings.AboutDonateNote;
        AboutTranslationNoteText.Text = PanelStrings.AboutTranslationNote;
        AboutIssueHeadingText.Text = PanelStrings.AboutIssueHeading;
        AboutIssueNoteText.Text = PanelStrings.AboutIssueNote;
        AboutIssueButton.Content = PanelStrings.AboutIssueButton;
        AboutLicenseText.Text = PanelStrings.AboutLicense;
        AboutCopyrightText.Text = PanelStrings.AboutCopyright;

        AboutRepoLinkButton.Click += (_, _) => OpenAboutLink(ProductLinks.RepositoryUrl);
        AboutDonateLinkButton.Click += (_, _) => OpenAboutLink(ProductLinks.Donate);

        // Дверь в окно «Сообщить о проблеме» даёт ВЛАДЕЛЕЦ окна (App) — разделу не нужны
        // ни журнал панели, ни состояние сервера. Без двери блок скрыт: кнопка в никуда хуже
        // отсутствующей кнопки. Перерисовка — здесь же, иначе блок остался бы скрытым навсегда.
        AboutIssueButton.Click += (_, _) => _openIssue?.Invoke();

        PanelToolTip.Set(AboutRepoLinkButton, PanelStrings.TipRepoLinkButton);
        PanelToolTip.Set(AboutDonateLinkButton, PanelStrings.TipDonateLinkButton);
        PanelToolTip.Set(AboutIssueButton, PanelStrings.TipAboutIssueButton);

        RenderAbout();

        // ДВЕРЬ В ОБНОВЛЕНИЕ ПАНЕЛИ здесь БОЛЬШЕ НЕТ — обновление стало РАЗДЕЛОМ списка слева
        // (решение владельца 28.09.2026: «это будет просто нормальный пункт меню как и остальные
        // во вкладке настройки, может быть просто „обновления“»). Подписи раздела и его кнопок —
        // ниже, вместе с остальными разделами: второго набора слов для того же раздела быть
        // не должно.

        ThemeBox.ItemsSource = new[]
        {
            PanelStrings.SettingsThemeSystem,
            PanelStrings.SettingsThemeLight,
            PanelStrings.SettingsThemeDark,
        };

        // Порядок языков — тот же, что у значений в файле настроек (`PanelSettings.LanguageValues`),
        // и включает «как в системе»: список из трёх языков без него заставлял бы человека
        // выбирать между «русским» и «как в системе» в одном и том же окне, ничего не выбирая.
        LanguageBox.ItemsSource = new[]
        {
            PanelStrings.SettingsLanguageAuto,
            PanelStrings.SettingsLanguageRussian,
            PanelStrings.SettingsLanguageEnglish,
            PanelStrings.SettingsLanguageChinese,
        };

        AgentBox.ItemsSource = AgentCatalog.All.Select(agent => agent.Title).ToArray();

        // Раздел «Копии» — новый, и его тексты берутся из строк, а не из разметки: правило для
        // новых экранов (AGENTS.md, 25.09.2026) — подписи живут в одном месте и переживут
        // этап локализации без поиска текста по разметке.
        BackupSectionTitle.Text = PanelStrings.BackupSectionTitle;
        BackupSectionSubtitleText.Text = PanelStrings.BackupSectionSubtitle;
        BackupFolderLabel.Text = PanelStrings.BackupFolderLabel;
        // Заголовок группы — то же слово, что в разделе «Общее»: одна вещь — одно имя.
        BackupFolderCardTitle.Text = PanelStrings.SettingsFolderAndStorageTitle;

        // «ХРАНИТЬ N ПОСЛЕДНИХ» — ЕДИНСТВЕННОЕ ЧИСЛО РАЗДЕЛА (k4=B, t51). Расписание и его заметки
        // из формы убраны; значения в файле проходят через «Сохранить» нетронутыми.
        BackupKeepLabel.Text = PanelStrings.SettingsBackupKeepLabel;
        BackupKeepNoteText.Text = PanelStrings.SettingsBackupKeepNote;

        // РЕЖИМ ОБЪЁМА ПЕРЕЕХАЛ СЮДА (t82): это настройка, а не действие окна копий.
        BackupScopeLabel.Text = PanelStrings.BackupScopeLabel;
        BackupScopeBox.ItemsSource = new[]
        {
            BackupController.ScopeText(BackupScope.Auto),
            BackupController.ScopeText(BackupScope.Full),
            BackupController.ScopeText(BackupScope.Custom),
        };
        BackupScopeExtraLabel.Text = PanelStrings.BackupScopeExtraLabel;
        BackupScopeExtraHint.Text = PanelStrings.BackupScopeExtraNote;
        BackupScopeBox.SelectionChanged += (_, _) =>
        {
            if (_updatingBackupScope) return;
            RenderBackupScopeFields(BackupScopeDecisions.FromIndex(BackupScopeBox.SelectedIndex));
        };
        // Состав копии: ключи. Раздел появился 26.09.2026 вместе с решением владельца «ключи снова
        // входят в копию, как в v1», и живёт он здесь потому, что это НАСТРОЙКА: окно копий
        // показывает то же значение, но меняет его через владельца настроек.
        KeysSectionTitle.Text = PanelStrings.SettingsKeysSection;
        BackupKeysCheck.Content = PanelStrings.BackupKeysCheck;
        BackupKeysWarningText.Text = PanelStrings.BackupKeysWarning;


        // ⏹ КАРТОЧКИ «ОКНО КОПИЙ» ЗДЕСЬ БОЛЬШЕ НЕТ (t17, круг 11, слово владельца 29.11.2026:
        // «выглядит очень нелепо как отдельный пункт в настройках»). Утверждённый вариант А —
        // `_team\redesign\settings\02-settings-copies.html`: раздел «Копии» — только настройки.
        //
        // ВХОД В ОКНО КОПИЙ ОСТАЛСЯ ОДИН — кнопка «Резервное копирование…» в главном окне
        // (`PanelShell.OpenBackups`, слот `_backups`: окно в панели одно). Второй двери больше нет.
        //
        // ⚠️ СОБЫТИЕ `BackupsRequested` ОСТАВЛЕНО (t17), хотя поднимать его здесь больше нечем:
        // на него ПОДПИСАН App (`CreateSettingsWindow`: `window.BackupsRequested += …OpenBackups`),
        // и снятие события — правка в чужом файле (App.axaml.cs), которая в этом круге занята другой
        // задачей. Мёртвая подписка названа в отчёте: убрать её — одна строка там же, когда App свободен.
        // ⚠️ Строк «копии для передачи» здесь больше НЕТ: решением владельца 27.09.2026 (п. 11)
        // передача — разовое действие в окне копий, а не настройка. Своего текста у этого окна
        // о ней не осталось вовсе (см. комментарий в `SettingsWindow.axaml`).

        // Закрытие окна с несохранённой правкой обязано СПРОСИТЬ (жалоба владельца, п. 16
        // `docs\DESIGN.md`). Подписка стоит здесь, а не в Attach: закрыть окно можно и до того,
        // как его связали с настройками, и тогда спрашивать не о чем — это решает сам обработчик.
        Closing += OnClosing;

        // РАЗДЕЛЫ — СПИСКОМ СЛЕВА (решение владельца 27.09.2026, п. 21). Подписи берутся из тех же
        // строк, что и заголовки разделов: второго набора имён для тех же четырёх разделов быть
        // не должно.
        //
        // ⚠️ **ItemsSource — по-прежнему список СТРОК**, и это не «пока так»: на нём стоят проверки
        // списка разделов (`SettingsSectionsTests`, `WindowContentTests`), и подмена его записями
        // «строка со значком» сломала бы им не разметку, а смысл. Значок — дело ПРЕДСТАВЛЕНИЯ
        // строки (`ItemTemplate`), а не данных.
        var titles = SectionTitles();

        SectionsList.ItemsSource = titles;
        SectionsList.ItemTemplate = new FuncDataTemplate<string>((title, _) => SectionRow(title, titles));
        SectionsList.SelectedIndex = GeneralSection;

        // Переключение раздела ТОЛЬКО показывает и прячет — и ничего больше. Здесь НЕ зовётся
        // Render(): он перечитывает поля из настроек, то есть стёр бы несохранённую правку
        // ровно в тот момент, когда человек уходит посмотреть другой раздел.
        SectionsList.SelectionChanged += (_, _) => ShowSection(SectionsList.SelectedIndex);

        // ИМЯ СПИСКА РАЗДЕЛОВ (F1, t24): без него читалка объявляет «список» без смысла,
        // а это первый орган окна, мимо которого идёт человек с клавиатуры. Слово —
        // СУЩЕСТВУЮЩЕЕ (имя окна): нового слова не выдумываем, слова — слово владельца.
        // Захочет владелец «Разделы настроек» — это одна строка словаря и одна правка здесь.
        AutomationProperties.SetName(SectionsList, PanelStrings.SettingsTitle);
        ShowSection(GeneralSection);

        // ПОДСКАЗКИ КНОПОК — у каждой кнопки окна: что произойдёт по нажатию. У недоступной
        // кнопки подсказка называет причину (это включает PanelToolTip).
        PanelToolTip.Set(SuggestWorkDirButton, PanelStrings.TipSuggestWorkDirButton);
        PanelToolTip.Set(CheckEnvironmentButton, PanelStrings.TipCheckEnvironmentButton);
        PanelToolTip.Set(SaveButton, PanelStrings.TipSaveSettingsButton);

        // ВТОРИЧНАЯ КНОПКА ШАПКИ — «Открыть файл настроек»: показать человеку сам файл, который
        // панель правит (он его правит и руками). Открывается тем же путём, что ссылка агента:
        // через общую дверь `AgentBrowser` и с проверкой права (см. <see cref="OpenSettingsFolder"/>).
        // DEF-236 (S1): кнопки «Открыть файл настроек» в шапке больше нет — там только
        // заголовок, как на кадре t42-settings-general. Дверь OpenSettingsFolder осталась
        // контрактом окна (её зовут проверки), но своим органом в шапке не стоит.

        // ⚠️ СВОЕГО КРЕСТИКА У ОКНА НЕТ (замечание владельца 29.09.2026). Закрывает окно
        // СИСТЕМНАЯ кнопка заголовка, и путь у неё тот же — `OnClosing`, который спрашивает
        // про несохранённую правку. Проверка этого пути есть: `SettingsUnsavedTests`.
        // Второй, «свой» крестик стоял рядом с «Открыть файл настроек» и читался третьей
        // кнопкой панели инструментов, делая то же самое.

        // ⚠️ ДВЕРИ «О ПРОГРАММЕ» В НИЖНЕМ РЯДУ БОЛЬШЕ НЕТ (u14, 2.4.0): она стала разделом.
        // Просьбу о двери в отчёт подаёт сам раздел (см. `AttachIssueDoor`), а не кнопка окна.
    }

    /// <summary>
    /// Строка списка разделов: значок и подпись.
    ///
    /// Зачем значок (решение владельца 27.09.2026, шаг 2 вида — «стиль как в harness»): четыре
    /// раздела одним столбиком слов читаются медленно, глаз ищет строку по форме. Значок —
    /// векторная геометрия (<see cref="PanelGlyph"/>), без картинок и шрифтовых значков: файла
    /// рядом с панелью не лежит, а шрифтовой значок на чужой машине окажется пустым квадратом.
    ///
    /// Номер раздела берётся у СПИСКА ПОДПИСЕЙ (того же, что ушёл в <c>ItemsSource</c>), а не
    /// подбирается по тексту строки: порядок значков обязан совпадать с порядком разделов,
    /// и второй способ его определить однажды разошёлся бы с первым.
    /// </summary>
    private static Control SectionRow(string title, IReadOnlyList<string> titles)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };

        var index = -1;

        for (var i = 0; i < titles.Count; i++)
        {
            if (!string.Equals(titles[i], title, StringComparison.Ordinal)) continue;

            index = i;
            break;
        }

        row.Children.Add(new PathIcon
        {
            Data = PanelGlyph.Section(index),
            Width = 16,
            Height = 16,
            VerticalAlignment = VerticalAlignment.Center,
        });

        // ⚠️ ПОДПИСЬ ПЕРЕНОСИТСЯ, И ЭТО ЧАСТЬ ЛЕЧЕНИЯ ЗАМЕЧАНИЯ ВЛАДЕЛЬЦА (27.09.2026: пункт
        // «Резервное копирование» не вмещался в колонку разделов). Ширина колонки увеличена
        // до 240 (разметка окна), а это — вторая половина средства: подпись, которой места
        // всё-таки не хватило (другой язык, крупный системный шрифт), обязана перенестись
        // на вторую строку, а не обрезаться. Высота строки списка автоматическая, поэтому
        // перенос её увеличивает сам.
        //
        // ⚠️ Перенос БЕЗ ограничения ширины бесполезен: `MaxWidth` здесь не ставится намеренно —
        // ширину даёт сама колонка списка, и второй её источник разошёлся бы с первым.
        row.Children.Add(new TextBlock
        {
            Text = title,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        });

        return row;
    }

    /// <summary>
    /// Открыть каталог файла настроек — через ОБЩУЮ дверь (<see cref="AgentBrowser.TryOpenFolder"/>)
    /// и по тому же праву, что у панели на запись настроек: чужие каталоги прогон проверки
    /// не открывает, а отказ называет причину словами.
    ///
    /// Решение о праве живёт НЕ здесь, а у владельца настроек (<c>SettingsController.Writable</c>):
    /// окно не знает, чей это прогон, и второй такой ответ разошёлся бы с первым.
    ///
    /// ⚠️ **УДАЧА В ОКНЕ НЕ ПИШЕТСЯ НИЧЕМ** (решение дирижёра 27.09.2026 по замечанию владельца,
    /// который смотрел панель живьём: *«Я думаю это лишнее, видимо субагент добавил»*). Прежде
    /// в строке состояния вставала та же фраза, что уходит в журнал, — «каталог настроек открыт
    /// по щелчку человека». Человеку она не отвечает ни на один его вопрос: проводник он и так
    /// видит открытым, а слова «по щелчку человека» описывают способ вызова, а не результат.
    /// Поэтому строка <see cref="PanelStrings.SettingsFolderOpenedLog"/> осталась ровно там, где
    /// она полезна, — в ЖУРНАЛЕ (<see cref="AgentBrowser.TryOpenFolder"/> её туда и пишет),
    /// а окно при удаче очищает строку состояния.
    ///
    /// **Отказ по-прежнему виден словами**, и это не мелочь: молчащая кнопка читается как
    /// «панель не поняла», и человек жмёт её снова.
    /// </summary>
    public void OpenSettingsFolder()
    {
        if (_settings is null)
        {
            // Окно построено без владельца настроек (проверки вида): открывать нечего,
            // и сказать об этом надо словами, а не молчанием кнопки.
            StatusText.Text = PanelStrings.SettingsFolderMissing;
            return;
        }

        // Удача — пустая строка состояния; причина отказа — его собственные слова.
        StatusText.Text = _settings.OpenSettingsFolder(out var error) ? string.Empty : error;
    }

    /// <summary>
    /// ДВЕРЬ В ОТЧЁТ О ПРОБЛЕМЕ, данная владельцем окна (<see cref="AttachIssueDoor"/>).
    /// Пусто — кнопки нет: раздел без двери не должен показывать кнопку в никуда.
    ///
    /// ⚠️ Ссылку даёт `App`: отчёт собирается из журнала панели и состояния сервера, а раздел
    /// «О программе» их не знает и знать не должен. Порядок тот же, что был у удалённого окна.
    /// </summary>
    private Action? _openIssue;

    /// <summary>
    /// Привязать дверь «Сообщить о проблеме» и перерисовать раздел.
    /// ⚠️ Перерисовка ЗДЕСЬ обязательна: конструктор уже вызвал <see cref="RenderAbout"/>, когда
    /// двери ещё не было, — без этого вызова блок оставался бы скрытым НАВСЕГДА.
    /// </summary>
    public void AttachIssueDoor(Action? openIssue)
    {
        _openIssue = openIssue;
        RenderAbout();
    }

    /// <summary>
    /// Разложить по строкам то, что РЕШЕНО предикатами: какие ссылки показывать и показывать ли
    /// строку о машинном переводе. Зовётся при построении окна, при выдаче двери и проверками —
    /// второго места, где эти решения принимаются, в окне нет.
    /// </summary>
    public void RenderAbout()
    {
        AboutRepoLinkButton.IsVisible = ProductLinks.ShouldShow(ProductLinks.RepositoryUrl);

        AboutDonateLinkButton.IsVisible = ProductLinks.ShouldShow(ProductLinks.Donate);
        // Пояснение про донаты живёт ПОД ссылкой и без неё выглядело бы брошенным.
        AboutDonateNoteText.IsVisible = AboutDonateLinkButton.IsVisible;

        AboutTranslationNoteText.IsVisible = AboutInfo.ShowsTranslationNote(
            DshPanel.Localization.Loc.Language);

        // Блок «Сообщить о проблеме» показывается, только если у раздела ЕСТЬ дверь.
        AboutIssuePanel.IsVisible = AboutInfo.ShowIssueBlock(_openIssue is not null);
    }

    /// <summary>
    /// Щёлкнуть по ссылке раздела — открыть её общей дверью `<see cref="ProductLinks.Open"/>`;
    /// ошибка идёт СТРОКОЙ здесь же, а не отдельным окном ради одной строки.
    /// </summary>
    private void OpenAboutLink(string url)
    {
        var error = AboutOpenLinkForTests is not null
            ? AboutOpenLinkForTests(url)
            : ProductLinks.Open(url);

        AboutLinkStatusText.Text = error.Length == 0
            ? string.Empty
            : string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.AboutLinkFailedFormat,
                error);

        AboutLinkStatusText.IsVisible = AboutLinkStatusText.Text!.Length > 0;
    }

    /// <summary>
    /// Шов ТОЛЬКО для проверок без экрана: чем отвечать на «открой ссылку». В жизни ответ даёт
    /// <see cref="ProductLinks.Open"/> и он же открывает браузер человека; проверка показать
    /// браузер не имеет права. У обычного запуска это свойство <c>null</c>.
    /// </summary>
    internal Func<string, string>? AboutOpenLinkForTests { get; set; }

    /// <summary>Щёлкнуть по ссылке донатов — так же, как это делает человек (для проверок).</summary>
    public void ClickAboutDonate() =>
        AboutDonateLinkButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    /// <summary>
    /// Номера разделов. Числа, а не строки: по строкам решение о разделе зависело бы от языка,
    /// и «Общее» на китайском перестало бы быть первым.
    ///
    /// «Резервное копирование» открыто наружу: это САМЫЙ ДЛИННЫЙ раздел, и съёмка кадра
    /// фотографирует именно его — только на нём видно и полосу прокрутки, и то, что она
    /// не наезжает на поля (жалоба владельца 27.09.2026).
    /// </summary>
    public const int GeneralSection = 0;

    public const int BackupSection = 1;

    /// <summary>Раздел «Баланс и тариф» — открыт проверкам: в нём таблица окон пика.</summary>
    public const int BalanceSection = 2;

    /// <summary>Раздел «Сервер» — открыт наружу: в нём отчёт окружения, и его снимает кадр.</summary>
    public const int ServerSection = 3;

    /// <summary>
    /// Раздел «Обновление» — открыт наружу: проверки обязаны уметь показать РОВНО его (в нём
    /// и ряд кнопок, который обязан влезать в одну строку).
    /// </summary>
    public const int UpdateSection = 4;

    /// <summary>
    /// Раздел «Телефон» — открыт наружу: в нём рубильник, код сопряжения, список подключённых
    /// и адрес своей сети. Кадр раздела (`--shot settings-phone`) снимается именно с него.
    /// </summary>
    public const int PhoneSection = 5;

    /// <summary>
    /// Раздел «О программе» — СЕДЬМОЙ и ПОСЛЕДНИЙ (u14, 2.4.0). Открыт наружу: проверка «дверь
    /// меню значка ведёт ИМЕННО сюда» идёт прогоном, а кадр `--shot settings-about` снимает
    /// ровно этот раздел.
    /// </summary>
    public const int AboutSection = 6;

    /// <summary>Подписи СЕМИ разделов — в порядке списка слева.</summary>
    private static string[] SectionTitles() => new[]
    {
        PanelStrings.SettingsGeneral,
        PanelStrings.BackupSectionTitle,
        PanelStrings.SettingsBalanceSection,
        PanelStrings.SettingsServerSection,
        PanelStrings.UpdateSectionTitle,
        PanelStrings.PhoneSectionTitle,

        // «О программе» — последняя, потому что это справка, а не настройка. Нормы порядка
        // в банке нет: решение наше и названо в строке дизайн-лидера u14.
        PanelStrings.AboutSectionTitle,
    };

    /// <summary>Панели разделов — в том же порядке, что и подписи.</summary>
    private StackPanel[] SectionPanels() => new[]
    {
        GeneralSectionPanel,
        BackupSectionPanel,
        BalanceSectionPanel,
        ServerSectionPanel,
        UpdateSectionPanel,
        PhoneSectionPanel,
        AboutSectionPanel,
    };

    /// <summary>
    /// Показать ОДИН раздел и спрятать остальные. Содержимое всех четырёх построено заранее
    /// и живёт в окне целиком: пересборка на переключении потеряла бы введённое, а над окном
    /// стоит защита «несохранённая правка» (п. 16), которая опирается на те же поля.
    ///
    /// Возвращает номер показанного раздела — вызывающему (и проверкам) видно, что именно
    /// произошло, а не «какая-то из четырёх панелей стала видимой».
    /// </summary>
    public int ShowSection(int index)
    {
        var panels = SectionPanels();
        var chosen = index >= 0 && index < panels.Length ? index : GeneralSection;

        for (var i = 0; i < panels.Length; i++) panels[i].IsVisible = i == chosen;

        // Выбранный раздел обязан быть виден и в списке: подсветка — единственный признак,
        // по которому человек понимает, чей это содержимое справа.
        if (SectionsList.SelectedIndex != chosen) SectionsList.SelectedIndex = chosen;

        // ⚠️ РАЗДЕЛ «ТЕЛЕФОН» ОБНОВЛЯЕТСЯ ПРИ ВХОДЕ И ПОКА ОН ВИДЕН (решение владельца 12.10.2026).
        //
        // **От какого случая.** `ShowSection` только переключал видимость, часов в окне не было
        // вовсе, а `RenderPhoneSection` звался при загрузке и по действиям ВНУТРИ панели. Телефон
        // сопрягается СНАРУЖИ — и человек, открыв раздел, видел «устройств нет», пока не тронет
        // что-нибудь руками. Это и есть дефект шва: правда о работе меняется не от наших нажатий.
        ShowPhoneSection(chosen == PhoneSection);

        // РАЗДЕЛ «СЕРВЕР» ПЕРЕЧИТЫВАЕТСЯ ПРИ ВХОДЕ (t46): значения, умения и ремонт берутся
        // у дверей сервера и движка, а они привязываются к окну ПОСЛЕ первой отрисовки. Без этого
        // карточка показывала бы то, что было до привязки, — впроголодь: «не подключён» и без ремонта.
        if (chosen == ServerSection) RenderEnvironment();

        return chosen;
    }

    /// <summary>
    /// ЧАСЫ РАЗДЕЛА «ТЕЛЕФОН»: тихо перечитывают раздел, ПОКА ОН ВИДЕН, и молчат, когда ушли.
    ///
    /// ⚠️ **Часы заводит дверь <see cref="UiThread.NewTimer"/>, а не `new DispatcherTimer`:**
    /// второй спрашивает `Dispatcher.UIThread` и тем самым захватывает нитку интерфейса у прогона
    /// проверок (замер 09.10.2026, стерегут ворота `UiThreadTests`). Нет нитки — часов нет,
    /// и раздел просто не обновляется сам (это и есть поведение без окна).
    ///
    /// ⚠️ **Обновляется ТОЛЬКО раздел «Телефон»** (`RenderPhoneSection`), а не всё окно: полное
    /// `Render` переписало бы поля, которые человек в это время правит.
    /// </summary>
    private void ShowPhoneSection(bool visible)
    {
        if (!visible)
        {
            _phoneTimer?.Stop();
            return;
        }

        RenderPhoneSection();

        if (_phoneTimer is null)
        {
            _phoneTimer = UiThread.NewTimer(TimeSpan.FromSeconds(2));

            if (_phoneTimer is not null) _phoneTimer.Tick += (_, _) => RenderPhoneSection();
        }

        _phoneTimer?.Start();
    }

    /// <summary>Часы раздела «Телефон» — заводятся один раз и живут вместе с окном.</summary>
    private DispatcherTimer? _phoneTimer;

    /// <summary>
    /// ПОКАЗАТЬ РАЗДЕЛ «ОБНОВЛЕНИЕ» — уговор <see cref="IUpdateSectionWindow"/>, которым
    /// пользуется дверь связки `PanelShell.OpenUpdateSection` (пункт меню значка «Обновление панели…»).
    ///
    /// ⚠️ Номер раздела живёт ЗДЕСЬ и только здесь (<see cref="UpdateSection"/>): связка не знает,
    /// какое окно ей вернут, и второй копии этого числа в панели быть не должно — разойдясь, дверь
    /// открывала бы соседний раздел.
    /// </summary>
    public int ShowUpdateSection() => ShowSection(UpdateSection);

    /// <summary>
    /// ПОКАЗАТЬ РАЗДЕЛ «О ПРОГРАММЕ» — уговор <see cref="IAboutSectionWindow"/>, которым
    /// пользуется дверь связки `PanelShell.OpenAboutSection` (пункт меню значка «О программе…»).
    ///
    /// ⚠️ Номер раздела живёт ЗДЕСЬ и только здесь (<see cref="AboutSection"/>): связка не знает,
    /// какое окно ей вернут, и второй копии этого числа в панели быть не должно.
    /// </summary>
    public int ShowAboutSection() => ShowSection(AboutSection);

    /// <summary>
    /// ВСЁ, ЧТО ОКНО ГОВОРИТ ЧЕЛОВЕКУ ОБ ИСХОДЕ, — одной строкой (ремонт t46, шаг 2).
    /// Собирается из настоящих строк окна, а не из отдельного «поля для тестов».
    /// </summary>
    internal string SweepText
    {
        get
        {
            var names = new[]
            {
                "EngineStatusText", "UpdateStatusText", "UpdateVerdictText", "SkillsResultText", "ServerEnvResultText",
                "PhoneAfterText", "PhoneCodeText", "PhoneCodeNoteText", "FirewallResultText",
                "AboutLinkStatusText", "StatusText",
            };

            var parts = new System.Collections.Generic.List<string>();

            foreach (var name in names)
            {
                if (this.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>()
                        .FirstOrDefault(block => block.Name == name) is { } block
                    && !string.IsNullOrWhiteSpace(block.Text))
                {
                    parts.Add(block.Text!);
                }
            }

            return string.Join(" | ", parts);
        }
    }

    /// <summary>
    /// ЗАНЯТО ЛИ ОКНО ОПЕРАЦИЕЙ — для проверок без экрана (ремонт t46, шаг 2). Те же флаги,
    /// что гасят кнопки; второго признака занятости не заводится.
    /// </summary>
    /// <summary>ПЕРЕЧИТАТЬ БЛОК ДВИЖКА — шов для перебора: состояние двери меняется ПОСЛЕ открытия окна,
    /// и без перерисовки кнопки «Обновить»/«Поставить непроверенную» остались бы прежними (t16).</summary>
    internal void RefreshEngineNowForTests() => RefreshEngineBlock();

    internal bool BusyNow => _engineBusy || _firewallBusy || _envBusy || _phoneCodeBusy || (_updateState?.Busy ?? false);
    /// <summary>Что сейчас показывает окно — для проверок без экрана: номер видимого раздела.</summary>
    public int VisibleSection
    {
        get
        {
            var panels = SectionPanels();

            for (var i = 0; i < panels.Length; i++)
            {
                if (panels[i].IsVisible) return i;
            }

            return -1;
        }
    }

    /// <summary>Было ли сохранение, которое действительно прошло. Нужно вызывающему — и проверкам.</summary>
    public bool Saved => _saved;

    // ------------------------------------------------------------------ «О программе»: то, что видно

    /// <summary>Строка версии в разделе «О программе».</summary>
    public string AboutVersionLine => AboutVersionText.Text ?? string.Empty;

    /// <summary>Строка сборки в разделе «О программе»: build-id волны (DEF-331, t19).</summary>
    public string AboutBuildLine => AboutBuildText.Text ?? string.Empty;

    /// <summary>«Что делает панель» — ответ на вопрос, а не визитка.</summary>
    public string AboutPurposeLine => AboutPurposeText.Text ?? string.Empty;

    /// <summary>Строка лицензии.</summary>
    public string AboutLicenseLine => AboutLicenseText.Text ?? string.Empty;

    /// <summary>Строка авторского права.</summary>
    public string AboutCopyrightLine => AboutCopyrightText.Text ?? string.Empty;

    /// <summary>Строка отказа при открытии ссылки: пусто или причина.</summary>
    public string AboutStatus => AboutLinkStatusText.Text ?? string.Empty;

    /// <summary>Видна ли строка ссылки на репозиторий.</summary>
    public bool AboutRepoVisible => AboutRepoLinkButton.IsVisible;

    /// <summary>Видна ли ссылка на донаты (и пояснение под ней).</summary>
    public bool AboutDonateVisible => AboutDonateLinkButton.IsVisible;

    /// <summary>Видна ли строка о машинном переводе.</summary>
    public bool AboutTranslationNoteVisible => AboutTranslationNoteText.IsVisible;

    /// <summary>Виден ли блок «Сообщить о проблеме» (он же — есть ли дверь).</summary>
    public bool AboutIssueVisible => AboutIssuePanel.IsVisible;

    /// <summary>
    /// Есть ли в окне несохранённая правка — то, о чём окно обязано спросить при закрытии.
    /// Решение принимает ЧИСТАЯ функция (<see cref="SettingsCloseDecisions.HasUnsavedChanges"/>):
    /// в окне его нечем проверить, а там оно проверяется прогоном, который умеет падать.
    /// </summary>
    public bool HasUnsavedChanges() =>
        _settings is not null && SettingsCloseDecisions.HasUnsavedChanges(PendingSettings(), _settings.Settings);

    /// <summary>
    /// Шов ТОЛЬКО для проверок без экрана: чем отвечать на вопрос «сохранить изменения?».
    /// В жизни ответ даёт человек в <see cref="UnsavedChangesWindow"/>, и в проверке без экрана
    /// этот диалог всплыл бы сам и ответил не то, что решил бы человек. У обычного запуска
    /// это свойство <c>null</c>.
    /// </summary>
    internal Func<UnsavedChoice>? UnsavedChoiceForTests { get; set; }

    /// <summary>
    /// Закрыть окно, не спрашивая о несохранённой правке (<see cref="IQuietClose"/>).
    /// Так его закрывает панель при выходе: человек сказал «Выход», и вопрос был бы обращён
    /// к тому, кто уже ушёл.
    /// </summary>
    public void CloseQuietly()
    {
        _closingQuietly = true;
        Close();
    }

    /// <summary>
    /// КРЕСТИК С НЕСОХРАНЁННОЙ ПРАВКОЙ СПРАШИВАЕТ, А НЕ ТЕРЯЕТ ЕЁ.
    ///
    /// До этой работы окно закрывалось молча, и введённое пропадало без единого слова: сохраняла
    /// только кнопка «Сохранить». Жалоба владельца (п. 16 `docs\DESIGN.md`) — дословно про это.
    ///
    /// ⚠️ **Первое закрытие ОТМЕНЯЕТСЯ, и окно закрывается вторым.** Спросить человека можно
    /// только модальным окном, а модальное окно в Avalonia не блокирует нитку — оно возвращает
    /// задачу. Закрытие окна — событие СИНХРОННОЕ, и ждать в нём ответа значило бы заморозить
    /// интерфейс навсегда. Поэтому: отменяем, спрашиваем, и по ответу закрываем окно сами.
    ///
    /// Отказ в сохранении (настройки записать не удалось) закрытие НЕ продолжает: окно остаётся
    /// открытым с правкой на месте и с честной строкой о причине — потерять правку молча нельзя,
    /// ради этого всё и заведено.
    /// </summary>
    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closingQuietly || _settings is null) return;

        if (!HasUnsavedChanges()) return;

        // Первое закрытие — только вопрос. Окно пока НЕ закрываем: человек ещё не ответил.
        e.Cancel = true;

        var choice = await AskAboutUnsavedChanges();

        if (choice == UnsavedChoice.Cancel) return;

        if (choice == UnsavedChoice.Save && !SavePending()) return;

        // Ответ получен — закрываем по-настоящему, и второй раз не спрашиваем.
        CloseQuietly();
    }

    /// <summary>Спросить про несохранённую правку. Возвращает ответ человека, а не решение окна.</summary>
    private async Task<UnsavedChoice> AskAboutUnsavedChanges()
    {
        // Проверка без экрана: диалог показать некому, ответ задан проверкой.
        if (UnsavedChoiceForTests is not null) return UnsavedChoiceForTests();

        var dialog = new UnsavedChangesWindow();

        await dialog.ShowDialog(this);

        return dialog.Choice;
    }

    /// <summary>Записать то, что стоит в полях, и сказать об исходе. Возвращает, записалось ли.</summary>
    private bool SavePending()
    {
        if (_settings is null) return false;

        _saved = _settings.Save(PendingSettings());
        Render();

        StatusText.Text = _settings.Writable
            ? (_saved ? PanelStrings.SettingsSaved : PanelStrings.SettingsSaveFailed)
            : PanelStrings.SettingsReadOnlyNote;

        return _saved;
    }

    /// <summary>
    /// ПОЛЯ, КОТОРЫЕ ОКНО НАСТРОЕК ДЕЙСТВИТЕЛЬНО БЕРЁТ ИЗ ФОРМЫ (DEF-065).
    ///
    /// **Зачем список.** <see cref="PendingSettings"/> начинает с ПОЛНОЙ копии текущих настроек
    /// (<see cref="PanelSettings.Copy"/>) и перекрывает только эти поля. Тогда отметка первого
    /// запуска (<c>WelcomeShownAt</c>) и любое будущее поле проходят через «Сохранить» нетронутыми,
    /// а окно не считает правкой то, чего человек не менял. Список — единственное место, где
    /// названо, что окно правит; сторож (`SettingsUnsavedTests.Общий_сторож_полей_окна`) сверяет
    /// его с самими присваиваниями `pending.*` в этом файле, поэтому новое поле окна не может
    /// появиться молча.
    /// </summary>
    public static readonly string[] EditedFields =
    {
        nameof(PanelSettings.ServerWorkingDir),
        nameof(PanelSettings.ServerPort),
        nameof(PanelSettings.ServerPortChosen),
        nameof(PanelSettings.Theme),
        nameof(PanelSettings.Language),
        nameof(PanelSettings.ActiveAgent),
        nameof(PanelSettings.BalanceWarnEnabled),
        nameof(PanelSettings.BalanceWarnThreshold),
        nameof(PanelSettings.BackupFolder),
        nameof(PanelSettings.BackupKeepCount),
        nameof(PanelSettings.BackupScope),
        nameof(PanelSettings.BackupExtraExclusions),
        nameof(PanelSettings.BackupWithKeys),
        // СНЯТЫЕ ПО k4=B (t51) ПОЛЯ ЗДЕСЬ НЕ НАЗВАНЫ НАМЕРЕННО: автообновление, период, напоминание
        // о пике, расписание и часы копий, свои каталоги ключей — окно их больше не правит, они
        // проходят полной копией (DEF-065), и сторож «правит ровно список» это подтверждает.
        nameof(PanelSettings.PhoneEnabled),
        nameof(PanelSettings.PhonePort),
    };

    /// <summary>
    /// ЧТО СЕЙЧАС В ПОЛЯХ — ДЛЯ ПРОВЕРОК БЕЗ ЭКРАНА.
    ///
    /// **Основа — ПОЛНАЯ КОПИЯ текущих настроек (DEF-065), а не новый объект по списку полей.**
    /// От какого случая: `WelcomeShownAt` не попадал в `PendingSettings`, и окно, открытое после
    /// окна первого запуска, при закрытии спрашивало «Настройки изменены. Сохранить их перед
    /// закрытием?» у человека, который ничего не трогал; «Сохранить» стирало отметку — и окно
    /// первого запуска возвращалось на следующем старте. Тем же промахом раньше терялись следы
    /// проверки обновления (DEF-036) и прочитанные цены.
    ///
    /// Здесь перекрываются ТОЛЬКО поля из <see cref="EditedFields"/>; всё остальное — из копии,
    /// включая поля ОКНА КОПИЙ (режим объёма, лишние имена), согласие на сервер, следы цен
    /// и обновления, геометрию главного окна, телефонные следы и отметку первого запуска.
    /// </summary>
    public PanelSettings PendingSettings()
    {
        // КОПИЯ, А НЕ ПУСТОЙ ОБЪЕКТ: поле, которого окно не знает, обязано пережить «Сохранить».
        var pending = _settings?.Settings.Copy() ?? new PanelSettings();

        pending.ServerWorkingDir = WorkDirBox.Text ?? string.Empty;

        // Порт отдаётся уже приведённым: подсказка под полем обещает человеку, что будет взят
        // допустимый порт, и обещание обязано исполниться в том же нажатии, а не когда-нибудь
        // потом в хранилище.
        pending.ServerPort = PanelSettings.NormalizeServerPort(
            (int)(PortBox.Value ?? ServerDecisions.DefaultServerPort));

        // ⚠️ ПРИЗНАК «порт выбран человеком» ставится ЗДЕСЬ — нажатием «Сохранить» и нигде больше.
        // Без него панель считала бы 3081 в файле остатком прежнего умолчания и переводила бы его
        // на 3080 при КАЖДОМ чтении, то есть переписывала бы выбор человека руками (решение
        // владельца 26.09.2026). Проверка — «Сохранение_из_окна_помечает_порт_выбранным».
        pending.ServerPortChosen = true;
        pending.Theme = PanelSettings.ThemeAt(ThemeBox.SelectedIndex);

        // Язык: значение уходит в файл настроек и применяется при СЛЕДУЮЩЕМ запуске панели —
        // так решено дирижёром, и об этом человеку сказано подписью под списком. Пересобирать
        // окна и меню на ходу — отдельная работа, и обещать её молчанием нельзя.
        pending.Language = PanelSettings.LanguageAt(LanguageBox.SelectedIndex);
        pending.ActiveAgent = AgentCatalog.IdAt(AgentBox.SelectedIndex);

        // ⏹ АВТООБНОВЛЕНИЕ, ПЕРИОД И НАПОМИНАНИЕ О ПИКЕ (k4=B, t51): органов в разделе больше нет,
        // поэтому поля НЕ ЧИТАЮТСЯ из формы и приходят из копии настроек нетронутыми.
        pending.BalanceWarnEnabled = BalanceWarnCheck.IsChecked == true;
        pending.BalanceWarnThreshold = ThresholdBox.Value ?? 0;

        // Пустое поле означает «умолчание v1», и в файл уходит именно пустое: подставленное
        // значение перестало бы быть умолчанием, и вернуться к нему человек уже не смог бы.
        pending.BackupFolder = PanelSettings.NormalizeFolder(BackupFolderBox.Text);

        // Хранение — поле ЭТОГО окна и приводится к границам в том же нажатии (как у порта).
        // ⏹ Расписание (галочка и часы) из формы убрано по k4=B: значения в файле не переписываются.
        pending.BackupKeepCount = PanelSettings.ClampBackupKeep((int)(BackupKeepBox.Value ?? 2));

        // Режим объёма — теперь поле ЭТОГО окна (t82): та же дверь, что была в окне копий.
        pending.BackupScope = BackupScopeDecisions.Token(
            BackupScopeDecisions.FromIndex(BackupScopeBox.SelectedIndex));
        pending.BackupExtraExclusions = BackupScopeDecisions.NormalizeExclusions(
            (BackupScopeExtraBox.Text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries));

        // Ключи: разрешение и свои каталоги. Сюда же пишет и окно копий — через владельца
        // настроек, — поэтому файл остаётся единственным местом правды для обоих окон.
        pending.BackupWithKeys = BackupKeysCheck.IsChecked == true;

        // ⏹ СВОИ КАТАЛОГИ КЛЮЧЕЙ (k4=B, t51): поля в разделе больше нет, значит и читать нечего —
        // каталоги из файла проходят нетронутыми.

        // ⚠️ Мёртвое поле «копия для передачи» здесь НЕ читается и не пишется: передача — разовое
        // действие окна копий (п. 11 `docs\DESIGN.md`), и настройки о ней не знают. К `false` его
        // приводит общая дверь настроек (`SettingsStore.Clean`) — и при чтении, и при записи.

        // ТЕЛЕФОН (этап F1.d). Здесь поля показываются, и через «Сохранить» проходят НЕТРОНУТЫМИ
        // те, которых окно не меняет вовсе: след адреса, «когда видели» и «когда разрешили».
        // ⚠️ Рубильник и порт — поля ЭТОГО окна, и они читаются из формы: рубильник пишется сразу
        // по щелчку (он исполняет согласие человека), а порт — по кнопке «Сохранить», как у сервера.
        pending.PhoneEnabled = PhoneAllowedCheck.IsChecked == true;
        pending.PhonePort = PanelSettings.NormalizePhonePort(pending.PhonePort);

        // ⚠️ ПОЛЯ ПОРТА В РАЗДЕЛЕ БОЛЬШЕ НЕТ (S1, t45): порт приходит настройкой и приводится
        // к границам, а признак «порт выбирал человек» остаётся тем, что лежит в файле, — окно
        // его не переписывает и «выбрал» само не ставит.

        return pending;
    }


    public void Attach(
        ISettingsControl settings,
        IAutostartControl? autostart,
        IBalanceControl? balance = null,
        IPricingControl? pricing = null,
        IUpdateControl? update = null,
        IUpdateInstall? install = null,
        PanelUpdateState? updateState = null,
        Func<string, bool>? skipUpdate = null,
        Action? exitForUpdate = null,
        IPhoneSection? phone = null,
        Func<IReadOnlyList<RawAddress>>? phoneAddresses = null,
        Func<string, string>? phoneAddressMask = null,
        IFirewallDoor? firewall = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _settings = settings;
        _autostart = autostart;
        _balance = balance;
        _pricing = pricing;

        // РАЗДЕЛ «СЕРВЕР» ПОКАЗЫВАЕТ ПРАВДУ САМ (задание владельца 14.10.2026, §3).
        //
        // **От какого случая.** Владелец открыл раздел, увидел «кучу красных» меток и решил, что
        // панель сломана; на самом деле правду показывала только кнопка «Проверить окружение».
        // Его слова: *«Я думал панель автоматически это делает»*. Проба умений идёт в фоне и о своём
        // результате никому не сообщала, а состояние сервера раздел читал только в миг отрисовки.
        //
        // ⚠️ **ЗОВЁТСЯ ИМЕННО `RenderEnvironment()`, А НЕ `Render()`** — и это не мелочь: `Render()`
        // перечитывает поля из настроек и СТЁР БЫ несохранённую правку ровно в тот миг, когда
        // пришли факты пробы (то же объяснение, что у раздела «Обновление» строкой ниже).
        // Стережёт это `ServerSectionLiveTests.Перерисовка_раздела_не_стирает_несохранённую_правку`.
        _settings.EnvironmentChanged -= RenderEnvironment;
        _settings.EnvironmentChanged += RenderEnvironment;

        // ⚠️ ПРОБА УМЕНИЙ КОНЧИЛАСЬ — ПЕРЕРИСОВАТЬ УМЕНИЯ (t46): занятость кнопки и итог берутся
        // у пробы, и без подписки кнопка осталась бы погашенной после её конца.
        _skillsChanged -= RenderSkills;
        _skillsChanged += RenderSkills;
        _settings.SkillProbe.Changed -= _skillsChanged;
        _settings.SkillProbe.Changed += _skillsChanged;

        // РАЗДЕЛ «ТЕЛЕФОН» (F1.d): дверь к решениям о телефоне и дверь к адресам машины.
        // Порядок и раздельность дверей не случайны: адреса приходят от СИСТЕМЫ, а решения
        // о телефоне — от калитки и настроек; слей их в одну, и подставить в проверке адреса
        // можно было бы только вместе с подменой самого телефона.
        _phone = phone;
        if (phoneAddresses is not null) _phoneAddresses = phoneAddresses;
        if (phoneAddressMask is not null) _phoneAddressMask = phoneAddressMask;

        // ПРАВИЛО БРАНДМАУЭРА (F4) — своя дверь и своё право: её может не быть вовсе (прогон
        // проверки), и тогда раздел об этом говорит, а не показывает пустую кнопку.
        _firewall = firewall;

        // РАЗДЕЛ «ОБНОВЛЕНИЕ» — решение владельца 28.09.2026. Ему нужны ДВА домена: состояние
        // выпусков и движок установки. Ни сервера, ни копий ему не нужно, и второго места с этим
        // ответом в панели нет вовсе: отдельное окно обновления убрано 09.10.2026.
        if (_update is not null) _update.Changed -= RenderUpdateSection;

        _update = update;
        _install = install;
        _skipUpdate = skipUpdate;
        _exitForUpdate = exitForUpdate;

        // СОСТОЯНИЕ ПОДГОТОВКИ ПРИХОДИТ ДОВОДОМ (DEF-058, 2.4.2): у человека — один объект на
        // процесс из `App`, и окно только показывает его. Без довода (проверки вида, съёмка кадра)
        // окно заводит своё — названный случай, а не второй дом состояния.
        _updateState.Changed -= OnUpdateStateChanged;
        _updateState = updateState ?? new PanelUpdateState();
        _updateState.Changed += OnUpdateStateChanged;

        // ПОДПИСКА СНИМАЕТСЯ ВМЕСТЕ С ОКНОМ, а состояние панели продолжает жить: мёртвый
        // подписчик держал бы закрытое окно живым и будил бы его на каждый буфер загрузки.
        // Само закрытие окна состояние НЕ трогает (в этом и был DEF-058).
        Closed -= OnClosedDetachUpdateState;
        Closed += OnClosedDetachUpdateState;

        // Состояние изменилось (проверка началась, пришёл ответ) — перерисовать ТОЛЬКО раздел,
        // и ни в коем случае не весь Render: он перечитывает поля из настроек, то есть стёр бы
        // несохранённую правку ровно в тот момент, когда человек ждёт ответа о версии.
        if (_update is not null) _update.Changed += RenderUpdateSection;

        _autostartModel = new AutostartPanelModel(autostart);

        SaveButton.Click += OnSave;

        // ---- t46: S1 — значения текстом, умения, код телефона, дверь лицензии, «Закрыть» ---------
        //
        // ⚠️ ЗДЕСЬ ТОЛЬКО ПРОВОДКА: ни одного решения о содержимом. Значения приходят у дверей,
        // слова — из словаря, занятость — от операций.
        CloseButton.Content = PanelStrings.SettingsClose;
        PanelToolTip.Set(CloseButton, PanelStrings.TipSettingsClose);
        CloseButton.Click += (_, _) => Close();

        ServerVersionLabel.Text = PanelStrings.DetailsVersionLabel;
        ServerPathLabel.Text = PanelStrings.DetailsPathLabel;
        ServerHealthLabel.Text = PanelStrings.DetailsHealthLabel;
        ServerSetLabel.Text = PanelStrings.DetailsLockLabel;

        // ПОДПИСЬ — КОРОТКАЯ, СМЫСЛ — В ПОДПИСИ СТРОКИ И ПОДСКАЗКЕ (t17, макет `04-settings-server.html`):
        // в колонке действия 208 px слово «Открыть папку установки» не помещалось и ломало колонку
        // (замечание владельца). Подпись строки и title/aria-label остаются ПОЛНЫМИ.
        ServerInstallFolderButton.Content = PanelStrings.SettingsOpenButton;
        PanelToolTip.Set(ServerInstallFolderButton, PanelStrings.TipSettingsInstallFolderButton);
        ServerInstallFolderButton.Click += (_, _) => OpenInstallFolder();

        // ПЕРЕУСТАНОВКА — СВОЯ СТРОКА (t17): заголовок и подсказка строки берут ТЕ ЖЕ слова, что
        // кнопка и её подсказка: второго набора имён для одной вещи проекту не нужно.
        ServerRepairLabel.Text = PanelStrings.SrvEngineRepairButton;
        ServerRepairHint.Text = PanelStrings.SettingsServerRepairNote;

        ServerRepairButton.Content = PanelStrings.SrvEngineRepairButton;
        PanelToolTip.Set(ServerRepairButton, PanelStrings.TipSrvEngineRepairButton);
        ServerRepairButton.Click += async (_, _) => await RunEngineRepair(_engineUpdate);

        SkillsTitleText.Text = DshPanel.Localization.Loc.T(Server.SkillKeys.Title);
        SkillsSubtitleText.Text = PanelStrings.EnvSkillsSubtitle;
        SkillsCheckButton.Content = PanelStrings.SettingsSkillsCheckButton;
        PanelToolTip.Set(SkillsCheckButton, PanelStrings.TipSettingsSkillsCheckButton);
        SkillsCheckButton.Click += (_, _) => CheckSkillsNow();

        PhoneCodeTitleText.Text = PanelStrings.PhoneCodeTitle;
        PhoneStepsText.Text = PanelStrings.PhoneStepsText;

        // ШАГИ — В ПОДСКАЗКЕ (t68): в макетах 07–11 их блока нет, но слова продукта не теряем.
        PanelToolTip.Set(PhoneCodeText, PanelStrings.PhoneStepsText);
        FirewallBrokenPlateText.Text = PanelStrings.FirewallBrokenPlate;
        FirewallBrokenPlateText.Classes.Add("hint");
        PanelLook.Tone(FirewallBrokenPlateText, TrayTone.Warning);
        FirewallBrokenPlate.Background = new SolidColorBrush(
            Color.FromUInt32((0x26u << 24) | Tray.TrayPalette.Circle(TrayTone.Warning)));
        FirewallBrokenPlate.CornerRadius = new CornerRadius(3);
        FirewallBrokenPlate.Padding = new Thickness(8, 4);

        AboutLicenseDoorButton.Content = PanelStrings.AboutLicenseDoorButton;
        PanelToolTip.Set(AboutLicenseDoorButton, PanelStrings.TipAboutLicenseDoor);
        AboutLicenseDoorButton.Click += (_, _) => OpenAboutLink(ProductLinks.RepositoryUrl + "/blob/main/LICENSE");
        CheckEnvironmentButton.Click += (_, _) => CheckEnvironmentNow();
        SuggestWorkDirButton.Click += OnUseSuggestion;
        WorkDirBox.TextChanged += (_, _) => RenderSuggestions();
        ThemeBox.SelectionChanged += OnThemeChanged;
        AutostartCheck.IsCheckedChanged += OnAutostartToggled;
        PortBox.ValueChanged += (_, _) => RenderPortHint();
        BackupFolderBox.TextChanged += (_, _) => RenderBackupFolderHint();
        BackupKeysCheck.IsCheckedChanged += (_, _) => RenderKeysWarning();
        PhoneAllowedCheck.IsCheckedChanged += (_, _) => OnPhoneAllowedToggled();
        // ГЛАВНОЕ ДЕЙСТВИЕ РАЗДЕЛА (DEF-163): одна кнопка ставит или чинит правило и поднимает
        // доступ. Отдельного блока «Брандмауэр» и тихой уборки больше нет (S1, t45).
        AttachPhoneTooltips();

        PhoneOpenButton.Click += (_, _) => OnPhoneOpenClick();

        // ⚠️ ДВУХ ПОДПИСОК ЗДЕСЬ БОЛЬШЕ НЕТ, и это след решения владельца 28.09.2026: таблицы
        // пиков и цен из раздела убраны в своё окно, поэтому окну настроек нечего перерисовывать
        // ни на новый ответ по ценам, ни на смену агента. Смена агента по-прежнему ничего
        // не записывает — в файл он уйдёт по кнопке «Сохранить», как и тема.
        Render();
    }

    /// <summary>Перечитать всё из настроек и состояния (зовут и проверки).</summary>
    public void Render()
    {
        if (_settings is null) return;

        WorkDirBox.Text = _settings.Settings.ServerWorkingDir;

        _updatingTheme = true;
        ThemeBox.SelectedIndex = PanelSettings.ThemeIndex(_settings.Settings.Theme);
        _updatingTheme = false;

        // Язык — то, что СЕЙЧАС в файле, а не то, на котором говорит это окно: окно построено
        // на прежнем языке и переведётся только при следующем запуске. Показать здесь выбранный
        // язык — единственный честный ответ на «что у меня стоит».
        LanguageBox.SelectedIndex = PanelSettings.LanguageIndex(_settings.Settings.Language);

        RenderBalanceSection();
        RenderUpdateSection();
        RenderAutostart();
        RenderSuggestions();
        RenderPort();
        RenderBackupFolder();
        RenderBackupKeep();
        RenderBackupScope();
        RenderBackupKeys();
        RenderEnvironment();
        RenderPhoneSection();
        RenderWritable();
        StatusText.Text = _settings.LoadProblem;
    }

    /// <summary>
    /// РЕЖИМ «ТОЛЬКО ДЛЯ ЧТЕНИЯ» ГАСИТ ВСЕ ПОЛЯ, А НЕ ПОЛОВИНУ (F1, находка t24).
    ///
    /// **От какого случая.** Когда файл настроек не читается/не пишется (`Writable == false`),
    /// четыре органа уже гасли (`BackupKeepBox`, `BackupKeysCheck`, `AgentBox`, `PhoneAllowedCheck`),
    /// а семь — нет: рабочая папка, порт, тема, язык, папка копий, предупреждение о балансе и его
    /// порог. Окно принимало правку, которую физически не могло записать, и молчало до нажатия
    /// «Сохранить» — тот самый случай «орган выглядит живым, а результат не сохранится».
    ///
    /// **Почему это не ослабляет поведение.** Правка формы в этом режиме — черновик в никуда;
    /// выключенное поле не отнимает ни одного честного пути, а «Сохранить» остаётся доступной
    /// и объясняет отказ словами `SettingsReadOnlyNote` (серая кнопка без причины — дефект).
    /// </summary>
    private void RenderWritable()
    {
        if (_settings is null) return;

        var writable = _settings.Writable;

        WorkDirBox.IsEnabled = writable;
        PortBox.IsEnabled = writable;
        ThemeBox.IsEnabled = writable;
        LanguageBox.IsEnabled = writable;
        BackupFolderBox.IsEnabled = writable;
        BackupScopeBox.IsEnabled = writable;
        BackupScopeExtraBox.IsEnabled = writable;
        BalanceWarnCheck.IsEnabled = writable;
        ThresholdBox.IsEnabled = writable;

        // Подставить найденную папку в погашенное поле тоже нельзя: поле не запишут.
        SuggestWorkDirButton.IsEnabled = writable;
    }

    /// <summary>
    /// Порт в поле — ВСЕГДА тот, который панель действительно займёт. Файл правят руками, и порт
    /// 3080 в нём — умолчание v1, которое человек принесёт с собой; показать его как есть значило
    /// бы обещать сервер на порту, который панель занять не может.
    /// </summary>
    private void RenderPort()
    {
        _updatingPort = true;
        PortBox.Value = PanelSettings.NormalizeServerPort(_settings!.Settings.ServerPort);
        _updatingPort = false;

        RenderPortHint();
    }

    /// <summary>
    /// Подсказка под полем порта. Неподходящее значение называется вслух СРАЗУ, как только человек
    /// его набрал, — а не после сохранения, когда он уже ищет сервер не там.
    ///
    /// ⚠️ Здесь НЕТ запрета на 3080, и это не забывчивость: решение владельца 26.09.2026 — 2.0
    /// встаёт на место 1.x, и 3080 стал умолчанием. Запрет остался, но живёт там, где порт
    /// действительно занимают (<c>ServerController</c>): прогон проверки займёт 3081.
    /// </summary>
    private void RenderPortHint()
    {
        if (_settings is null) return;

        var typed = (int)(PortBox.Value ?? ServerDecisions.DefaultServerPort);

        if (_updatingPort || ServerDecisions.IsAllowedPort(typed, mayOccupyOwnerPort: true))
        {
            PortHintText.Text = PanelStrings.SettingsPortHint;
            return;
        }

        PortHintText.Text = string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            PanelStrings.SettingsPortForbiddenFormat,
            typed,
            PanelSettings.NormalizeServerPort(typed));
    }

    /// <summary>
    /// Показать в поле ту папку копий, которая действует сейчас.
    ///
    /// ⚠️ **Умолчание показывается В САМОМ ПОЛЕ, подсказкой-заполнителем** (жалоба владельца,
    /// п. 10 `docs\DESIGN.md`): окно копий пишет развёрнутый путь крупной строкой, а здесь поле
    /// стояло ПУСТЫМ, и связь «пусто = умолчание» жила только словами под ним. Два окна говорили
    /// об одном и том же по-разному — человек и путался. Заполнитель виден ровно тогда, когда
    /// поле пустое, то есть ровно тогда, когда действует умолчание.
    ///
    /// В файл при этом уходит по-прежнему ПУСТО (см. <see cref="PendingSettings"/>): подставленное
    /// значение перестало бы быть умолчанием, и вернуться к нему человек уже не смог бы.
    /// Путь показывается через маску — кадр окна уезжает в README.
    /// </summary>
    private void RenderBackupFolder()
    {
        if (_settings is null) return;

        var configured = _settings.Settings.BackupFolder ?? string.Empty;

        BackupFolderBox.Text = configured;
        BackupFolderBox.PlaceholderText = DisplayMask.Path(BackupNaming.Folder(configured));

        RenderBackupFolderHint();
    }

    /// <summary>
    /// Подсказка под папкой копий. Умолчание v1 называется ЦЕЛИКОМ и словами: пустое поле
    /// не должно выглядеть как «папка не выбрана». Путь показывается через маску — кадр окна
    /// уезжает в README, и имя пользователя в нём лишнее.
    /// </summary>
    private void RenderBackupFolderHint()
    {
        if (_settings is null) return;

        var configured = BackupFolderBox.Text ?? string.Empty;

        BackupFolderHintText.Text = BackupNaming.IsDefault(configured)
            ? string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.BackupFolderHintFormat,
                DisplayMask.Path(BackupNaming.Folder(configured)))
            : PanelStrings.BackupFolderCustomNote;
    }

    /// <summary>
    /// Предел хранения копий — ЕДИНСТВЕННОЕ число раздела (k4=B, t51): из настроек, в файл уйдёт
    /// по кнопке «Сохранить», как и всё остальное в этом окне.
    ///
    /// Число показывается УЖЕ приведённым к границам: файл правят руками, и «0» выглядело бы как
    /// принятое значение, хотя панель возьмёт минимум. Показать то, что будет на самом деле, —
    /// единственный честный ответ на «что у меня стоит».
    /// </summary>
    private void RenderBackupKeep()
    {
        if (_settings is null) return;

        BackupKeepBox.Value = PanelSettings.ClampBackupKeep(_settings.Settings.BackupKeepCount);
        BackupKeepBox.IsEnabled = _settings.Writable;
    }

    /// <summary>Режим объёма и лишние имена — теперь поля ЭТОГО окна (t82).</summary>
    private void RenderBackupScope()
    {
        if (_settings is null) return;

        var scope = BackupScopeDecisions.Parse(_settings.Settings.BackupScope);

        _updatingBackupScope = true;
        BackupScopeBox.SelectedIndex = BackupScopeDecisions.IndexOf(scope);
        _updatingBackupScope = false;

        BackupScopeBox.IsEnabled = _settings.Writable;
        BackupScopeExtraBox.IsEnabled = _settings.Writable;
        BackupScopeExtraBox.Text = string.Join(Environment.NewLine, _settings.Settings.BackupExtraExclusions);
        RenderBackupScopeFields(scope);
    }

    private void RenderBackupScopeFields(BackupScope scope)
    {
        var custom = scope == BackupScope.Custom;
        var names = (BackupScopeExtraBox.Text ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Count(line => !string.IsNullOrWhiteSpace(line));

        BackupScopeExtraLabel.IsVisible = custom;
        BackupScopeExtraBox.IsVisible = custom;
        BackupScopeExtraHint.IsVisible = custom;

        BackupScopeHintText.Text = scope switch
        {
            BackupScope.Full => PanelStrings.BackupScopeFullWarning,
            BackupScope.Custom when names == 0 => PanelStrings.BackupScopeCustomEmpty,
            BackupScope.Custom => PanelStrings.BackupScopeCustomNote,
            _ => PanelStrings.BackupScopeAutoNote,
        };
    }

    /// <summary>
    /// Раздел «ключи»: разрешение и свои каталоги. Галочка и поле показывают НАСТОЯЩИЕ настройки,
    /// а в файл они попадут по кнопке «Сохранить» — как и всё остальное в этом окне.
    /// </summary>
    private void RenderBackupKeys()
    {
        if (_settings is null) return;

        BackupKeysCheck.IsChecked = _settings.Settings.BackupWithKeys;
        BackupKeysCheck.IsEnabled = _settings.Writable;

        RenderKeysWarning();
    }

    /// <summary>
    /// Предупреждение видно ТОЛЬКО когда разрешение включено: оно про то, чем СТАНОВИТСЯ архив,
    /// и держать его на экране при выключенном разрешении значит приучать не читать его вовсе.
    /// </summary>
    private void RenderKeysWarning()
    {
        BackupKeysWarningText.IsVisible = BackupKeysCheck.IsChecked == true;
    }

    /// <summary>
    /// Раздел «Баланс и тариф»: поля ставятся из настроек, а расписание пиков берётся
    /// у КОНТРОЛЛЕРА — оно считается по профилю активного агента, и второго расчёта в панели быть
    /// не должно (иначе окно и значок однажды покажут разное).
    /// </summary>
    private void RenderBalanceSection()
    {
        var settings = _settings!.Settings;

        AgentBox.SelectedIndex = AgentCatalog.IndexOf(settings.ActiveAgent);

        // ЧЕСТНО О ВЫБОРЕ: пока агент один, список недоступен — живой список из одного пункта
        // обещал бы выбор, которого нет. Готовая строка под ним говорит об этом словами.
        AgentBox.IsEnabled = _settings.Writable && AgentCatalog.HasChoice;
        AgentNoteText.Text = PanelStrings.SettingsActiveAgentNote;

        BalanceWarnCheck.IsChecked = settings.BalanceWarnEnabled;
        ThresholdBox.Value = settings.BalanceWarnThreshold;
    }

    /// <summary>
    /// РАЗДЕЛ «ТЕЛЕФОН» (F1.d) — состояние, действия и подробности ЧЕТЫРЬМЯ карточками, как
    /// у раздела «Обновление». Что здесь можно узнать и что сделать: разрешён ли телефон и когда
    /// человек разрешил · на каком порту стоит калитка · код сопряжения на пять минут · кто уже
    /// подключён и когда его видели · по какому адресу телефон эту панель найдёт · пропустит ли
    /// входящее подключение брандмауэр Windows (F4 — и правило ставится ТОЛЬКО щелчком человека).
    ///
    /// ⚠️ **Ни одного решения о телефоне в окне нет.** Что годится телефону — решает
    /// <see cref="PhoneDecisions.Suitable"/>; раскладку данных системы в адрес делает
    /// <see cref="NetworkAddresses"/>; слова о коде собирает <see cref="PhoneDecisions.PairingCodeText"/>;
    /// а сам рубильник исполняет дверь (<see cref="IPhoneSection"/>). Окно показывает и просит —
    /// иначе решение о двери наружу жило бы в разметке.
    /// </summary>

    /// <summary>
    /// РАСКРЫТЬ ИЛИ СВЕРНУТЬ ВЫЖИМКУ ПРО ВЕРСИИ. Видимость ставится ВСЕМ трём частям сразу:
    /// заголовку, пустому состоянию и полю с прокруткой — иначе свёрнутая карточка оставила бы
    /// за собой пустое поле высотой 140 точек.
    /// </summary>
    /// <summary>
    /// РАСКРЫТЬ ИЛИ СВЕРНУТЬ ВЫЖИМКУ ПРО ВЕРСИИ.
    ///
    /// ⚠️ **Норма — СВЁРНУТО, и это состояние САМОЙ КАРТОЧКИ, а не поле окна.** Visibilité
    /// читается у заголовка выжимки: так «свёрнуто» — это отсутствие состояния, а не второе
    /// место, которое может разойтись с первым (проверено: отдельное поле однажды оказалось
    /// выставленным до первого щелчка, и разобраться, кто его тронул, было нельзя).
    /// </summary>
    private void ToggleEngineNotes()
    {
        ShowEngineNotes(!EngineNotesTitleText.IsVisible);
    }

    /// <summary>Показать или спрятать выжимку. Видимость ставится ВСЕМ трём частям сразу — иначе
    /// свёрнутая карточка оставила бы за собой пустое поле высотой 140 точек.</summary>
    private void ShowEngineNotes(bool show)
    {
        EngineNotesTitleText.IsVisible = show;
        EngineNotesEmptyText.IsVisible = show && EngineNotesPanel.Children.Count == 0;
        EngineNotesScroll.IsVisible = show && EngineNotesPanel.Children.Count > 0;
    }

    private void RenderPhoneSection()
    {
        if (_settings is null) return;


        var allowed = _settings.Settings.PhoneEnabled;
        var port = PanelSettings.NormalizePhonePort(_settings.Settings.PhonePort);

        // ПРАВИЛО БРАНДМАУЭРА — ЧИТАЕТСЯ ОДИН РАЗ на отрисовку и служит ДВУМ карточкам: первой
        // (главное состояние) и четвёртой (подробности). Двух чтений здесь быть не должно: `netsh`
        // зовётся не мгновенно, а два ответа о ДНОМ правиле однажды разошлись бы на одном экране.
        var firewall = _firewall?.Read(port);

        _firewallState = firewall;

        // РУБИЛЬНИК. Подстановка состояния сама поднимает событие — без этого окно записало бы
        // в настройки то, что только что прочитало (та же грабля, что у автозапуска).
        _phoneUpdating = true;
        PhoneAllowedCheck.IsChecked = allowed;
        PhoneAllowedCheck.IsEnabled = _settings.Writable;
        _phoneUpdating = false;

        // ПОРТ: показывается УЖЕ приведённым к границам — файл правят руками, и «порт 70000»
        // в поле выглядел бы принятым, хотя панель займёт умолчание (как у порта сервера).
        // ЧЕСТНО О БЕЗДВЕРЬЕ: окно без связки (так его видят проверки) телефоном
        // не управляет, и молчать об этом нельзя — пустая галочка читалась бы как «телефон выключен».
        var door = _phone;

        if (door is null)
        {
            PhoneStatusText.Text = PanelStrings.PhoneNoDoor;
            PhoneCodeButton.IsEnabled = false;
            PhoneConsentText.IsVisible = false;
            PhoneDevicesEmptyText.Text = PanelStrings.PhoneNoDoor;
            PhoneAddressNoText.Text = PanelStrings.PhoneNoDoor;

            // Состояний двери без двери не бывает: причина и действие гасятся ЦЕЛИКОМ,
            // а не остаются от прошлой отрисовки.
            ShowPhoneClosed(
                reason: string.Empty,
                showButton: false,
                allowed: allowed,
                listening: false,
                presence: firewall?.Presence);

            PhoneReasonText.IsVisible = false;
            PhoneGateStateText.IsVisible = false;
            PhoneConsentText.IsVisible = false;
            PhoneSeenText.IsVisible = false;

            // ⚠️ АДРЕС ПОКАЗЫВАЕТСЯ И БЕЗ ДВЕРИ, и это не мелочь: «по какому адресу телефон найдёт
            // панель» — свойство САМОЙ машины, а не калитки. Первая редакция возвращалась здесь
            // целиком, и карточка адреса оставалась ПУСТОЙ — на кадре раздела не было ни адреса,
            // ни слов о том, что его нет. Беду нашёл сам кадр, а не проверка: она смотрела на текст,
            // которого не было вовсе.
            RenderPhoneAddress(new PhoneSectionInfo(
                Allowed: allowed,
                Listening: false,
                DeviceCount: 0,
                Devices: Array.Empty<Server.PhoneDeviceView>(),
                LiveCode: false,
                ConsentText: string.Empty,
                LastAddress: _settings.Settings.PhoneLastAddress,
                ChosenAddress: _settings.Settings.PhoneChosenAddress,
                LastSeenText: string.Empty));

            return;
        }

        var info = door.PhoneInfo();

        // КОД ВСЕГДА НА ВИДУ (слово владельца 22:56:30: «QR код нужно отображать всегда», и код —
        // «ввожу только в телефоне код который генерирует панель»). Кода нет — он ещё не выпущен,
        // и это говорит заметка; выдумывать его окно не имеет права.
        ShowLivePhoneCode(info);

        // СОСТОЯНИЕ — первой строкой, как решение в разделе «Обновление»: человеку нужен ответ,
        // а не перечень полей. Тон — тот же язык, что у строк состояния в меню значка.
        //
        // ⚠️ **АДРЕС, А НЕ ВНУТРЕННЕЕ СЛОВО О ПОДКЛЮЧЕНИИ** (решение владельца 13.10.2026, живой
        // прогон на телефоне): прежде сюда уходило «слушает порт» или «закрыта» — слова про НАШУ
        // дверь, которых человек не ищет. Теперь строка отвечает на его вопрос: подключён ли
        // телефон и по какому адресу панель его ждёт. Адреса нет — так и сказано словами.
        var address = info.LastAddress.Length > 0 ? info.LastAddress : PanelStrings.PhoneAddressNone;

        // ⚠️ **ПОРЯДОК ВЕТОК — ЭТО И ЕСТЬ DEF-163.** Сначала «дверь закрыта», и только потом «нет
        // связи с сервером»: 14.11.2026 калитка не слушала, а раздел показывал «Телефон подключён»
        // по настройке. Признак — проверка сокета (`PhoneSectionInfo.Listening`), не `Allowed`.
        if (!allowed)
        {
            // ТЕЛЕФОН ВЫКЛЮЧЕН — принятая формулировка (D1 §3, S8).
            PhoneStatusText.Text = PanelStrings.PhoneAccessClosed;
            PanelLook.Tone(PhoneStatusText, TrayTone.Neutral);

            ShowPhoneClosed(
                PanelStrings.PhoneClosedOff,
                showButton: false,
                allowed: allowed,
                listening: false,
                presence: firewall?.Presence);
        }
        else if (info.Listening)
        {
            // КАЛИТКА СЛУШАЕТ — ВОТ ТЕПЕРЬ «ПОДКЛЮЧЁН». Связи с сервером DSH нет — говорим
            // правду (находка владельца 13.10.2026): дверь к телефону работает, а вопрос агента
            // не придёт никогда.
            if (!info.EngineLinked)
            {
                PhoneStatusText.Text = PanelStrings.PhoneSectionNoEngine;
                PanelLook.Tone(PhoneStatusText, TrayTone.Neutral);
            }
            else
            {
                var hasEndpoint = address.Length > 0 && !address.Contains(' ');

                PhoneStatusText.Text = hasEndpoint
                    ? string.Format(
                        System.Globalization.CultureInfo.CurrentCulture,
                        PanelStrings.PhoneAccessOpenFormat,
                        address + ":" + port.ToString(System.Globalization.CultureInfo.CurrentCulture))
                    : PanelStrings.PhoneAccessOpen;

                PanelLook.Tone(PhoneStatusText, TrayTone.Good);
            }

            ShowPhoneClosed(
                reason: string.Empty,
                showButton: false,
                allowed: allowed,
                listening: true,
                presence: firewall?.Presence);
        }
        else
        {
            // ДВЕРЬ ЗАКРЫТА — ГЛАВНОЕ СОСТОЯНИЕ (DEF-163). Причина — ПОД ГЛАВНОЙ СТРОКОЙ (14),
            // а не сноской внизу: именно этого не хватило 14.11.2026.
            var noRight = _firewall is null;

            PhoneStatusText.Text = PanelStrings.PhoneAccessClosed;
            // ⚠️ ТОН: «менять нечем» (S7) — НЕЙТРАЛЬНЫЙ, а не «внимание» (D1 §3; находка F3 ревью t8):
            // это не поломка и не беда — в этом запуске просто нет прав, и краснеть тут нечему.
            PanelLook.Tone(PhoneStatusText, noRight ? TrayTone.Neutral : TrayTone.Warning);

            // ДЕЙСТВИЕ ЕСТЬ ТОЛЬКО ТОГДА, КОГДА ЕСТЬ ЧЕМ: двери к брандмауэру нет — кнопки нет.
            var canAct = _firewall is not null && firewall is not null && (firewall.CanAdd || firewall.CanRemove);

            ShowPhoneClosed(
                ClosedReason(firewall, noRight),
                showButton: canAct,
                allowed: allowed,
                listening: false,
                presence: firewall?.Presence);

            if (canAct)
            {
                // ОДНА КНОПКА И ОДНО ИМЯ НА ВСЕ ЗАКРЫТЫЕ СОСТОЯНИЯ: она же чинит правило.
                // «ПОЧИНИТЬ» — когда разрешение было и его сняли (плашка «Сломана») или правило
                // стоит не наше: перевыдать разрешение. Иначе — просто разрешить.
                var repair = firewall!.CanRemove || BrokenGate(allowed, info.Listening, firewall);

                PhoneOpenButton.Content = repair ? PanelStrings.FirewallRepairButton : PanelStrings.FirewallAllowButton;
                PanelToolTip.Set(PhoneOpenButton, repair ? PanelStrings.TipFirewallRepairButton : PanelStrings.FirewallTipButton);
                PhoneOpenButton.IsEnabled = !_firewallBusy;

                // СЛОВА ДО — про то, что именно изменится, и названы по состоянию: поставить
                // с нуля или убрать своё и поставить заново.
                // СЛОВА ДО — про то, что именно изменится: поставить с нуля или перевыдать
                // разрешение (снять своё имя и поставить заново).
                PhoneBeforeText.Text = repair
                    ? FirewallDecisions.BeforeRepair(port)
                    : FirewallDecisions.BeforeAdd(port);
                PhoneBeforeText.IsVisible = true;
            }
        }

        // КОГДА РАЗРЕШИЛ: сам факт «включено» на этот вопрос не отвечает. Пусто — человек
        // не давал согласия, и строка молчит, а не показывает выдуманное «только что».
        RenderPhoneGate(firewall, port, allowed, info.Listening, address);

        PhoneConsentText.IsVisible = true;
        PhoneConsentText.Text = info.ConsentText.Length > 0
            ? string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.PhoneConsentFormat,
                info.ConsentText)
            : string.Empty;
        PhoneConsentText.IsVisible = PhoneConsentText.Text?.Length > 0;

        // КНОПКА КОДА: живой код уже есть — кнопка называет другое действие, а не «покажи то же».
        // Пустоты она не показывает НИКОГДА: нет живого кода — она берёт новый.
        //
        // ⚠️ **А ПРИ ЗАКРЫТОЙ ДВЕРИ ОНА ПОГАШЕНА** (D1 решение 4, слова — `TipPhoneShowCodeClosed`):
        // прежде она нажималась и отвечала отказом (`PhoneCodeFailed`) — тупик: орган был, а пути не было.
        var closed = allowed && !info.Listening;

        PhoneCodeButton.IsEnabled = _settings.Writable && !closed && !_phoneCodeBusy;
        PanelToolTip.Set(
            PhoneCodeButton,
            closed ? PanelStrings.TipPhoneShowCodeClosed : PanelStrings.TipPhoneCodeRefreshButton);

        PhoneCodeButton.Content = PanelStrings.PhoneCodeRefreshButton;

        // СРОК ЖИЗНИ КОДА — ИЗ ДОМЕНА, а не литералом: PhoneDecisions.CodeLifetime.

        // ЗАМЕТКА О КОДЕ: «взяли новый» / «уже показан» — чтобы человек не искал, куда делся прежний.
        // ЗАМЕТКА: своё слово (отказ выпуска / «код только что выпущен») СИЛЬНЕЕ срока жизни:
        // оно про то, что человек только что сделал, а срок — про то, что код теперь есть.
        PhoneCodeNoteText.Text = _phoneCodeNote.Length > 0
            ? _phoneCodeNote
            : info.LiveCode ? PhoneCodeLifeNote() : string.Empty;
        PhoneCodeNoteText.IsVisible = PhoneCodeNoteText.Text.Length > 0;

        RenderPhoneDevices(info);
        RenderPhoneAddress(info);

        // НА ВИДУ — ОДНА СТРОКА СОСТОЯНИЯ (t77), остальное в подсказке.
        var details = new[]
        {
            PanelStrings.PhoneSectionSubtitle,
            PhoneReasonText.Text ?? string.Empty,
            PhoneGateStateText.Text ?? string.Empty,
            PhoneConsentText.Text ?? string.Empty,
            PhoneSeenText.Text ?? string.Empty,
        }
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToArray();

        if (details.Length > 0) PanelToolTip.Set(PhoneStatusText, string.Join(Environment.NewLine, details));

        PhoneReasonText.IsVisible = false;
        PhoneGateStateText.IsVisible = false;
        PhoneConsentText.IsVisible = false;
        PhoneSeenText.IsVisible = false;
    }

    /// <summary>
    /// СОСТОЯНИЕ ДОСТУПА "ОТКРЫТ: АДРЕС:ПОРТ" И ПЛАШКА «СЛОМАНА» — в карточке доступа (S1).
    ///
    /// ⚠️ Слова — утверждённые безопасные (`PhoneGateOpenFormat`, `FirewallBrokenPlate`): слово
    /// «калитка» в строках запрещено `WordingRulesTests`, и новых имён окно не выдумывает.
    /// </summary>
    private void RenderPhoneGate(FirewallState? firewall, int port, bool allowed, bool listening, string address)
    {
        var open = allowed && listening && address.Length > 0;

        PhoneGateStateText.IsVisible = open;
        PhoneGateStateText.Text = open
            ? PanelStrings.PhoneAccessOpen + Environment.NewLine + string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.PhoneGateOpenFormat,
                address + ":" + port.ToString(System.Globalization.CultureInfo.CurrentCulture))
            : string.Empty;

        // «СЛОМАНА»: разрешение было, доступа нет и правило надо перевыдать — жёлтая плашка.
        FirewallBrokenPlate.IsVisible = BrokenGate(allowed, listening, firewall);
        FirewallBrokenPlateText.Text = PanelStrings.FirewallBrokenPlate;
    }

    /// <summary>
    /// «СЛОМАНА» ОДНИМ ПРАВИЛОМ: телефон разрешён, дверь не слушает и правила брандмауэра нет
    /// (его сняли) — тогда кнопка называет починку, а над ней стоит жёлтая плашка.
    /// </summary>
    private static bool BrokenGate(bool allowed, bool listening, FirewallState? firewall) =>
        allowed && !listening && firewall is { CanAdd: true };

    /// <summary>
    /// ГЛАВНАЯ ПРИЧИНА ЗАКРЫТОЙ ДВЕРИ — ОДНА ФРАЗА, БЕЗ ПОДСТАНОВОК (D2 §1.4).
    ///
    /// ⚠️ **Одно сообщение об одном** (`60-states.md` §9): причины живут в ПЕРВОЙ карточке, а
    /// карточка «Брандмауэр» остаётся подробностями и то же предложение не повторяет.
    ///
    /// Чистой функцией, а не веткой в отрисовке, — чтобы «чужой путь» и «другой порт» назывались
    /// разными словами, и это можно было проверить без окна (мутация «свести обе к одной фразе» краснеет).
    /// </summary>
    internal static string ClosedReason(FirewallState? state, bool noRight)
    {
        if (noRight) return PanelStrings.FirewallNoDoor;

        return state?.Presence switch
        {
            FirewallPresence.Absent => PanelStrings.FirewallStateAbsent,

            // Слова состояния: OtherPath и OtherPort — РАЗНЫЕ поломки и разные предложения.
            FirewallPresence.Other => state.Words,
            FirewallPresence.Ready => PanelStrings.PhoneClosedRuleReady,
            FirewallPresence.Several => PanelStrings.FirewallStateSeveral,

            // Unknown и Unverified — «прочитать не удалось», и это НЕ «правила нет».
            _ => PanelStrings.PhoneClosedUnread,
        };
    }

    /// <summary>
    /// ПОКАЗАТЬ ЗАКРЫТУЮ ДВЕРЬ: причина (14) и — если есть чем — одна кнопка с словами ДО.
    /// Пустые доводы гасят всё целиком, чтобы от прошлой отрисовки ничего не осталось.
    ///
    /// ⚠️ Доводы <paramref name="allowed"/>, <paramref name="listening"/> и <paramref name="presence"/> —
    /// СНИМОК СОСТОЯНИЯ для строки ПОСЛЕ: она живёт только при таком же снимке (F1 ревью t8).
    /// </summary>
    private void ShowPhoneClosed(string reason, bool showButton, bool allowed, bool listening, FirewallPresence? presence)
    {
        PhoneReasonText.FontSize = 14;
        PhoneReasonText.Text = reason;
        PhoneReasonText.IsVisible = reason.Length > 0;

        PhoneOpenButton.IsVisible = showButton;
        PhoneBeforeText.IsVisible = showButton;

        if (!showButton)
        {
            PhoneBeforeText.Text = string.Empty;
            PhoneOpenButton.IsEnabled = false;
        }

        // СЛОВО ПОСЛЕ — ТОЛЬКО ПРИ ТОМ ЖЕ СОСТОЯНИИ, О КОТОРОМ ОНО СКАЗАНО.
        if (_phoneAfterPending.Length > 0)
        {
            // Только что сказанное слово получает снимок ЗДЕСЬ: другой отрисовки с этим состоянием
            // может и не быть, а без снимка строка снова стала бы вечной.
            _phoneAfter = new PhoneAfterNote(_phoneAfterPending, allowed, listening, presence);
            _phoneAfterPending = string.Empty;
        }
        else if (_phoneAfter is { } note && (note.Allowed != allowed || note.Listening != listening || note.Presence != presence))
        {
            // Состояние сменилось — и слово об исходе больше не правда. Гасим, а не показываем.
            _phoneAfter = null;
        }

        PhoneAfterText.Text = _phoneAfter?.Text ?? string.Empty;
        PhoneAfterText.IsVisible = _phoneAfter is not null;
    }

    /// <summary>
    /// ПОДСКАЗКА ПОД ПОЛЕМ ПОРТА. Неподходящее значение называется вслух СРАЗУ, как его набрали,
    /// а не после сохранения. ⚠️ Здесь ЕСТЬ запрет на <c>3080</c> и <c>3081</c>, и это не забывчивость:
    /// у порта СЕРВЕРА их запрета нет (он владельца), а калитка телефона не занимает их никогда
    /// (<see cref="PhoneGate.PortForbidden"/>), и порт, на котором дверь не встанет, обязан быть
    /// назван запрещённым до нажатия, а не отказом после.
    /// </summary>

    /// <summary>
    /// ЧЕЛОВЕК ЩЁЛКНУЛ РУБИЛЬНИК. Это ЕДИНСТВЕННОЕ действие раздела, которое пишет настройки
    /// сразу, не дожидаясь «Сохранить», — и потому, что оно не настройка, а согласие: включение
    /// запоминает ВРЕМЯ согласия, выключение стирает его и отвязывает ВСЕ устройства (иначе
    /// выключение ничего бы не значило: старые cookie продолжали бы пускать), а открытая калитка
    /// гасится. Показывать это галочкой, которую человек ещё не подтвердил, значило бы держать
    /// дверь наружу открытой до нажатия другой кнопки.
    ///
    /// ⚠️ Отказ записи (прогон без права) назван словами: сделать вид, что телефон разрешён,
    /// значило бы обещать дверь, которой нет.
    /// </summary>
    private void OnPhoneAllowedToggled()
    {
        if (_phoneUpdating || _phone is null || _settings is null) return;

        var allowed = PhoneAllowedCheck.IsChecked == true;

        if (!_phone.SetPhoneAllowed(allowed))
        {
            StatusText.Text = PanelStrings.PhoneToggleFailed;
            RenderPhoneSection();
            return;
        }

        StatusText.Text = string.Empty;

        // ⚠️ ПОРЯДОК: СНАЧАЛА УЗКОЕ ПРАВИЛО, ПОТОМ ДВЕРЬ (уточнение владельца 11.10.2026 —
        // на живом прогоне вышло наоборот, и Windows задала свой вопрос и открыла ШИРОКИЕ правила).
        // Калитка при этом уже существует (владеет ею обычный запуск человеком), поэтому «включить»
        // и «поднять» — два разных действия, и поднимаем мы ТУ ЖЕ калитку.
        if (allowed) StartPhoneGateAfterFirewall();

        RenderPhoneSection();
    }

    /// <summary>
    /// ПОДСКАЗКИ КНОПОК РАЗДЕЛА — ставятся ВСЕГДА, а не в одной ветке состояния: кнопка без
    /// подсказки появилась бы там, где о ней забыли, а `ButtonTooltipTests` сторожит КАЖДОЕ окно.
    ///
    /// ⚠️ Слов для подсказки «Подробностей» контент-дизайнер не дал (D2 назвал только подпись),
    /// и выдумывать их молча нельзя: подсказка = подпись. Она не врёт и называет орган; настоящие
    /// слова — за D2.
    /// </summary>
    private void AttachPhoneTooltips()
    {
        PanelToolTip.Set(PhoneOpenButton, PanelStrings.FirewallTipButton);
    }

    /// <summary>
    /// ПОДНЯТЬ КАЛИТКУ, ЕСЛИ ПРАВИЛО БРАНДМАУЭРА ГОТОВО.
    /// Три ответа, и все три названы:
    ///
    /// * **двери брандмауэра нет** (прогон проверки, съёмка) — требовать правило не с кого, и калитка
    ///   встаёт: прогон проверки правил машины не меняет вовсе;
    /// * **правило прочитано как наше** (<see cref="FirewallPresence.Ready"/>) — калитка встаёт;
    /// * **во всех прочих случаях** — НЕ встаёт, и причину называют СЛОВА РАЗДЕЛА: главное
    ///   состояние «дверь закрыта», причина под ним и одна кнопка. ⚠️ Прежде здесь писалось словами
    ///   в четвёртую карточку (`PhoneGateBlockedByFirewall`) — и причина оказалась в двух местах
    ///   сразу. Теперь она в одном (`60-states.md` §9), а тот же текст остался в ЖУРНАЛЕ панели
    ///   (`App.axaml.cs`).
    /// </summary>
    private void StartPhoneGateAfterFirewall()
    {
        if (_phone is null || _settings is null) return;

        if (_firewall is null)
        {
            _phone.StartPhoneGate();
            return;
        }

        var port = PanelSettings.NormalizePhonePort(_settings.Settings.PhonePort);

        if (_firewall.Read(port).Presence == FirewallPresence.Ready) _phone.StartPhoneGate();
    }


    /// <summary>
    /// ПОКАЗАТЬ КОД СОПРЯЖЕНИЯ — крупно и словами, со сроком жизни. Живой код уже есть — он
    /// и показывается: выдавать второй значило бы обесценить тот, который человек, может быть,
    /// уже диктует на телефон. Кода нет — берётся новый.
    ///
    /// ⚠️ **Пустоты кнопка не показывает никогда:** нет живого кода — значит будет новый, и это
    /// единственное, что она может сделать. Проверка «без живого кода пустоты нет» сторожит
    /// именно это: в первой редакции она показала бы пустую строку и человек решил бы, что панель
    /// сломалась.
    /// </summary>
    /// <summary>СРОК ЖИЗНИ КОДА СЛОВАМИ — из домена, а не литералом: окно не решает, сколько живёт код.</summary>
    private static string PhoneCodeLifeNote() => string.Format(
        System.Globalization.CultureInfo.CurrentCulture,
        PanelStrings.PhoneCodeLifeNoteFormat,
        ((int)PhoneDecisions.CodeLifetime.TotalMinutes).ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// ЖИВОЙ КОД — ВСЕГДА НА ВИДУ (слово владельца 22:56:30: «QR код нужно отображать всегда»,
    /// а код генерирует панель и вводят его на телефоне). Кода нет — не выдумываем: строка скрыта,
    /// заметка говорит, что выпустить его не удалось.
    ///
    /// ⚠️ Новый код здесь НЕ выпускается: второй обесценил бы тот, который человек, может быть,
    /// уже диктует на телефон. Выпуск — только кнопкой.
    /// </summary>
    private void ShowLivePhoneCode(PhoneSectionInfo info)
    {
        if (_phone is null || !info.LiveCode)
        {
            PhoneCodeText.Text = string.Empty;
            PhoneCodeText.IsVisible = false;

            return;
        }

        var code = _phone.PhoneCode() ?? string.Empty;

        // КРУПНО — ТОЛЬКО ЦИФРЫ: слова о сроке живут заметкой под строкой (S1).
        PhoneCodeText.Text = code.Length > 0 ? PairingDigits(code) : string.Empty;
        AutomationProperties.SetName(PhoneCodeText, code.Length > 0 ? PhoneDecisions.PairingCodeText(code) : string.Empty);
        PhoneCodeText.IsVisible = PhoneCodeText.Text.Length > 0;
    }

    /// <summary>
    /// ВЫПУСТИТЬ НОВЫЙ КОД — С ЗАНЯТОСТЬЮ ОТ ОПЕРАЦИИ (S1: «Обновить код» — кнопка с анимацией).
    /// Код выдаёт дверь; окно гаснет кнопкой и показывает слова ожидания, пока ответ не придёт,
    /// а второй щелчок за это время не проходит (сторож).
    ///
    /// ⚠️ Живой код второй раз НЕ выпускается: он тот же, и «обновить» здесь значит «показать
    /// тот, что уже есть». Пустой ответ двери честно превращается в слова отказа.
    /// </summary>
    public void ShowPhoneCode()
    {
        if (_phone is null || _phoneCodeBusy) return;

        var door = _phone;

        _phoneCodeBusy = true;
        _phoneCodeNote = PanelStrings.PhoneCodeWorking;
        PhoneCodeButton.IsEnabled = false;
        PhoneCodeNoteText.Text = PanelStrings.PhoneCodeWorking;
        PhoneCodeNoteText.IsVisible = true;

        Task.Run(() =>
        {
            var live = door.PhoneInfo().LiveCode;

            return (Live: live, Code: live ? door.PhoneCode() ?? string.Empty : door.NewPhoneCode() ?? string.Empty);
        }).ContinueWith(task => OnUi(() => FinishPhoneCode(task)), TaskScheduler.Default);
    }

    /// <summary>ОТВЕТ ДВЕРИ О КОДЕ — на нитке окна: занятость снимается, слова и цифры ставятся.</summary>
    private void FinishPhoneCode(Task<(bool Live, string Code)> task)
    {
        _phoneCodeBusy = false;

        var (live, code) = task.Status == TaskStatus.RanToCompletion ? task.Result : (false, string.Empty);
        PhoneCode = code;

        if (code.Length == 0)
        {
            _phoneCodeNote = PanelStrings.PhoneCodeFailed;
            RenderPhoneSection();
            return;
        }

        _phoneCodeNote = live ? PanelStrings.PhoneCodeShownAgain : PanelStrings.PhoneCodeFresh;

        RenderPhoneSection();

        // Текст кода ставится ПОСЛЕ перерисовки: перерисовка чистит поле кода — она про состояние,
        // а не про то, что человек только что попросил обновить.
        PhoneCodeText.Text = PairingDigits(code);
        AutomationProperties.SetName(PhoneCodeText, PhoneDecisions.PairingCodeText(code));
        PhoneCodeText.IsVisible = true;
    }

    /// <summary>ЩЕЛЧОК ПО КОДУ — ДВЕРЬЮ, ОТКРЫТОЙ ПРОВЕРКАМ: сторож проверяется мутацией.</summary>
    internal void PressPhoneCode() => ShowPhoneCode();

    /// <summary>
    /// ЦИФРЫ КОДА ДЛЯ КРУПНОЙ СТРОКИ: «482 913». Слова о сроке живут ОТДЕЛЬНОЙ заметкой —
    /// человек читает КОД, а не предложение (S1: код крупно, слова под ним).
    /// </summary>
    private static string PairingDigits(string code)
    {
        // НЕ ЦИФРЫ — НЕ ТРОГАЕМ: проверки и подстановки могут дать «КОД-1», и это не код
        // телефона; группировать там нечего.
        foreach (var symbol in code)
        {
            if (!char.IsDigit(symbol)) return code;
        }

        var clean = code;
        var grouped = new System.Text.StringBuilder(clean.Length + (clean.Length / 3));

        for (var at = 0; at < clean.Length; at++)
        {
            if (at > 0 && at % 3 == 0) grouped.Append(' ');
            grouped.Append(clean[at]);
        }

        return grouped.ToString();
    }

    /// <summary>
    /// СПИСОК ПОДКЛЮЧЁННЫХ: у каждого — «когда подключился» и «когда видели», и своя кнопка
    /// «Отвязать». Пустой список говорит словами, что телефон ещё не подключался: пустое место
    /// человек прочитал бы как «список не догрузился».
    ///
    /// ⚠️ Строка устройства — ТОЛЬКО имя и две отметки времени. Ни адреса телефона, ни чего-либо
    /// ещё: список приходит из <c>PhonePass.SafeDevices</c>, где поля адреса нет вовсе, — вернуть
    /// его в окно нечем (и это проверяется отдельно).
    /// </summary>
    private void RenderPhoneDevices(PhoneSectionInfo info)
    {
        PhoneDevicesPanel.Children.Clear();

        // DEF-271 (вариант 1 владельца): ОДНА карточка на телефон (группировка по Model+имя,
        // НЕ по IP), внутри — именованные сеансы браузеров. Группировка DISPLAY-only:
        // id/cookie/signature каждого сеанса не меняются, сопряжение по браузеру прежнее.
        var phones = GroupPhones(info.Devices);

        PhoneDevicesCountText.Text = string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            PanelStrings.PhoneDevicesSummaryFormat,
            phones.Count,
            info.Devices.Count);
        PhoneDevicesNoteText.Text = PanelStrings.PhoneDevicesCookieNote;
        PhoneDevicesEmptyText.IsVisible = info.Devices.Count == 0;

        foreach (var phone in phones)
        {
            var sessions = phone.ToList();
            var card = new StackPanel { Spacing = 4 };

            var head = new DockPanel { LastChildFill = true };
            var forgetPhone = new Button { Content = PanelStrings.PhoneDevicesForgetPhoneButton };
            PanelToolTip.Set(forgetPhone, PanelStrings.TipPhoneForgetDeviceButton);
            var ids = sessions.Select(session => session.Id).ToList();
            forgetPhone.Click += (_, _) => ForgetPhoneGroup(ids);
            DockPanel.SetDock(forgetPhone, Dock.Right);
            head.Children.Add(forgetPhone);

            var dot = new Border
            {
                Width = 12,
                Height = 12,
                CornerRadius = new CornerRadius(6),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
            };
            PanelLook.Tone(dot, TrayTone.Good);
            DockPanel.SetDock(dot, Dock.Left);
            head.Children.Add(dot);

            var idStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            var model = EffectiveModel(sessions[0]);
            var title = model.Length > 0
                ? model
                : PhoneDecisions.DeviceDisplay(sessions[0].Name, PanelStrings.PhonePageDeviceFallback);
            var titleBlock = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap };
            titleBlock.FontWeight = Avalonia.Media.FontWeight.SemiBold;
            idStack.Children.Add(titleBlock);
            if (sessions[0].Description.Length > 0)
            {
                var subtitleBlock = new TextBlock { Text = sessions[0].Description, TextWrapping = TextWrapping.Wrap };
                subtitleBlock.Classes.Add("hint");
                idStack.Children.Add(subtitleBlock);
            }
            head.Children.Add(idStack);
            card.Children.Add(head);

            foreach (var session in sessions)
            {
                var row = new DockPanel { LastChildFill = true };
                var forget = new Button { Content = PanelStrings.PhoneForgetDeviceButton };
                PanelToolTip.Set(forget, PanelStrings.TipPhoneForgetDeviceButton);
                var sessionId = session.Id;
                forget.Click += (_, _) => ForgetPhoneDevice(sessionId);
                DockPanel.SetDock(forget, Dock.Right);
                row.Children.Add(forget);

                var sessionStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
                var labelBlock = new TextBlock { Text = SessionLabel(session.Browser), TextWrapping = TextWrapping.Wrap };
                labelBlock.FontWeight = Avalonia.Media.FontWeight.SemiBold;
                sessionStack.Children.Add(labelBlock);
                var stampsBlock = new TextBlock { Text = StampsText(session.AddedAt, session.LastSeen), TextWrapping = TextWrapping.Wrap };
                stampsBlock.Classes.Add("hint");
                sessionStack.Children.Add(stampsBlock);
                row.Children.Add(sessionStack);
                card.Children.Add(row);
            }

            PhoneDevicesPanel.Children.Add(card);
        }
    }

    /// <summary>DEF-271: «Отвязать телефон» — убирает ВСЕ сеансы этой карточки, поимённо.</summary>
    private void ForgetPhoneGroup(System.Collections.Generic.IReadOnlyList<string> ids)
    {
        foreach (var id in ids) ForgetPhoneDevice(id);
    }

    /// <summary>
    /// DEF-271 (вариант 1): группировка сеансов в телефоны — по (Model, имя телефона), НЕ по IP.
    /// Display-only: порядок сеансов внутри карточки — порядок записей пропуска. Вынесено отдельно,
    /// чтобы проверка группировки была возможна без экрана (и мутация removal имела названный тест).
    /// </summary>
    internal static System.Collections.Generic.IReadOnlyList<System.Collections.Generic.IReadOnlyList<Server.PhoneDeviceView>> GroupPhones(
        System.Collections.Generic.IEnumerable<Server.PhoneDeviceView> devices)
        => devices
            .GroupBy(device =>
            {
                var model = EffectiveModel(device);

                // DEF-282: КЛЮЧ — МОДЕЛЬ ТЕЛЕФОНА, имя в него идёт ТОЛЬКО когда модели нет.
                // Почему не (Model, Name): у браузеров ОДНОГО телефона имя разное — Chrome присылает
                // сокращённый UA и зовётся «Android», Яндекс in-app — «SM-F926B»; с именем в ключе
                // один телефон снова давал бы две карточки (живой кадр владельца 13.12).
                // Разные телефоны различаются моделью; без модели остаётся честная группировка по имени.
                return model.Length > 0 ? "model:" + model : "name:" + device.Name;
            })
            .Select(group => (System.Collections.Generic.IReadOnlyList<Server.PhoneDeviceView>)group.ToList())
            .ToList();

    /// <summary>
    /// DEF-282: МОДЕЛЬ КАРТОЧКИ — сначала клиентская <c>Model</c>, а если её нет (старый пропуск
    /// Яндекса), то ПОСЛЕДНИЙ СЕГМЕНТ <c>Description</c> («Samsung · Android 15 · SM-F926B»).
    /// Берём только последний сегмент и только если он не «Android …»; пусто — честно пусто
    /// (никакой модели не выдумываем). Display-only: файл пропуска не мигрирует.
    /// </summary>
    internal static string EffectiveModel(Server.PhoneDeviceView device)
    {
        var model = device.Model.Trim();

        if (model.Length > 0) return model;

        var parts = device.Description.Split(
            '·', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length == 0) return string.Empty;

        var last = parts[parts.Length - 1].Trim();

        return last.Length == 0 || last.StartsWith("Android", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : last;
    }
    /// <summary>
    /// СТРОКА ОДНОГО ПОДКЛЮЧЁННОГО УСТРОЙСТВА: имя, «подключился» и «видели».
    ///
    /// **От какого случая (находка владельца 14.10.2026, ночь).** Строка уходила на экран сырыми
    /// отметками записи пропуска — `2026-10-13T21:18:17.6132318+00:00` вместо «14.10.2026, 00:18»:
    /// машинная форма вместо формы панели, время в UTC вместо местного, и один и тот же миг
    /// напечатанный ДВАЖДЫ («подключился» и «видели») — то есть две формы одной даты на одном
    /// экране, ровно то, что запрещает банк (`_design-library\50-lists-navigation.md`, строка 46).
    ///
    /// ⚠️ Приводит отметки ТА ЖЕ дверь, что у «Разрешение выдано» и у истории цен
    /// (<see cref="Pricing.PricingDecisions.CheckedText"/>): своего формата у списка устройств быть
    /// не должно, иначе он однажды разойдётся с соседней строкой той же карточки.
    ///
    /// ⚠️ **Один миг печатается ОДИН раз.** У только что сопряжённого телефона «подключился»
    /// и «видели» — одно событие; две одинаковые отметки рядом читались бы как две разные величины.
    /// Совпали — так и сказано: «подключился и уже виден».
    /// </summary>
    internal static string DeviceLine(Server.PhoneDeviceView device)
        => DeviceLineWithName(device, PhoneDecisions.DeviceDisplay(device.Name, PanelStrings.PhonePageDeviceFallback));

    /// <summary>DEF-271: строка сеанса — имя браузера + отметки (вместо имени телефона).</summary>
    internal static string SessionLine(Server.PhoneDeviceView device)
        => DeviceLineWithName(device, SessionLabel(device.Browser));

    /// <summary>DEF-271: имя сеанса по display-only токену браузера; нераспознанный — честно «браузер телефона».</summary>
    internal static string SessionLabel(string browser) => browser switch
    {
        "yandex-inapp" => PanelStrings.PhoneDeviceSessionYandexInapp,
        "yandex" => PanelStrings.PhoneDeviceSessionYandex,
        "chrome" => PanelStrings.PhoneDeviceSessionChrome,
        _ => PanelStrings.PhoneDeviceSessionOther,
    };

    /// <summary>DEF-271: отметки сеанса одной формой панели; один миг — одна строка.</summary>
    internal static string StampsText(string addedAt, string lastSeen)
    {
        var added = Pricing.PricingDecisions.CheckedText(addedAt);
        var seen = Pricing.PricingDecisions.CheckedText(lastSeen);
        return string.Equals(added, seen, StringComparison.Ordinal)
            ? string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.PhoneDeviceStampsOneMomentFormat,
                added)
            : string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.PhoneDeviceStampsFormat,
                added,
                seen);
    }

    private static string DeviceLineWithName(Server.PhoneDeviceView device, string name)
    {
        var added = Pricing.PricingDecisions.CheckedText(device.AddedAt);
        var seen = Pricing.PricingDecisions.CheckedText(device.LastSeen);
        return string.Equals(added, seen, StringComparison.Ordinal)
            ? string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.PhoneDeviceOneMomentFormat,
                name,
                added)
            : string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.PhoneDeviceFormat,
                name,
                added,
                seen);
    }

    /// <summary>
    /// «ОТВЯЗАТЬ» ОДНО УСТРОЙСТВО. Убирается РОВНО одно: остальные продолжают ходить, и это
    /// не мелочь — отвязать все можно рубильником, а здесь человек называет одно.
    /// Отказ записи говорится словами: устройство, оставшееся в списке, выглядело бы как «кнопка
    /// не работает».
    /// </summary>
    public void ForgetPhoneDevice(string deviceId)
    {
        if (_phone is null || string.IsNullOrWhiteSpace(deviceId)) return;

        StatusText.Text = _phone.ForgetPhoneDevice(deviceId)
            ? string.Empty
            : PanelStrings.PhoneForgetFailed;

        RenderPhoneSection();
    }


    /// <summary>
    /// ГЛАВНОЕ ДЕЙСТВИЕ: ОДНА КНОПКА СТАВИТ ИЛИ ЧИНИТ ПРАВИЛО И ПОДНИМАЕТ КАЛИТКУ (DEF-163).
    ///
    /// **Слова, потом дело, потом одна строка.** Слова ДО уже стоят на экране постоянно, пока
    /// действие возможно (`PhoneBeforeText`): что именно изменится и что Windows спросит
    /// подтверждение. Здесь на экран уходит «ждём подтверждения» — и только потом дело.
    ///
    /// ⚠️ **Изменение идёт В ФОНЕ.** С повышением панель ждёт запрос Windows (человек может думать
    /// над ним сколько угодно), и на нитке интерфейса окно замёрзло бы — то есть строка «ждём» не
    /// успела бы появиться ДО запроса, а обещание владельца говорит именно «сначала слова».
    /// Ответ возвращается на нитку интерфейса общей дверью (<see cref="OnUi"/>).
    /// </summary>
    private void OnPhoneOpenClick()
    {
        if (_firewall is null || _settings is null || _firewallBusy) return;

        var state = _firewallState;

        if (state is null || (!state.CanAdd && !state.CanRemove)) return;

        // ПРАВИЛА НЕТ — СТАВИМ. ПРАВИЛО ЕСТЬ, НО НЕ НАШЕ (другая сборка / другой порт) — ЧИНИМ.
        // И то и другое — ОДНО нажатие и ОДНО подтверждение Windows: починка убирает своё имя и
        // ставит одно правило внутри двери (`FirewallDecisions.Repair`).
        // «СЛОМАНА» (разрешение есть, дверь не слушает) — ПЕРЕВЫДАТЬ, даже если правила нет:
        // кнопка в этом состоянии называется «Починить доступ», и дело обязано совпасть со словом.
        var broken = _settings.Settings.PhoneEnabled && _phone?.PhoneInfo().Listening != true;
        var action = state.CanAdd && !broken ? FirewallAction.Add : FirewallAction.Repair;
        var port = PanelSettings.NormalizePhonePort(_settings.Settings.PhonePort);
        var door = _firewall;

        _firewallBusy = true;
        PhoneOpenButton.IsEnabled = false;
        // НОВОЕ НАЖАТИЕ ЗАБЫВАЕТ СТАРОЕ СЛОВО ЦЕЛИКОМ — и сказанное, и ждущее: иначе на экране
        // оказалось бы слово об исходе одного нажатия рядом с исходом другого (F1 ревью t8).
        _phoneAfter = null;
        _phoneAfterPending = string.Empty;
        PhoneAfterText.Text = string.Empty;
        PhoneAfterText.IsVisible = false;
        PhoneBeforeText.Text = FirewallDecisions.Working();
        PhoneBeforeText.IsVisible = true;

        Task.Run(() => FirewallWork.Run(door, action, port))
            .ContinueWith(task => OnUi(() => FinishPhoneOpen(task, port)));
    }

    /// <summary>
    /// ГЛАВНОЕ НАЖАТИЕ — ДВЕРЬЮ, И ЭТА ДВЕРЬ ОТКРЫТА ПРОВЕРКАМ.
    ///
    /// ⚠️ Зачем отдельным членом. Кнопка на время изменения **выключается**, и второе нажатие до
    /// обработчика просто не доходит — выключенная кнопка события не даёт. Это защита, но она сделала
    /// бы НЕПРОВЕРЯЕМЫМ второй предохранитель («одно нажатие — одно изменение», <see cref="_firewallBusy"/>).
    /// Через эту дверь предохранитель можно уронить мутацией, а без неё он был бы строкой, в которую все верят.
    /// </summary>
    internal void PressFirewall() => OnPhoneOpenClick();


    /// <summary>
    /// ОДНА СТРОКА ПОСЛЕ ГЛАВНОГО ДЕЙСТВИЯ — И ОНА ПРО ДВЕРЬ, А НЕ ПРО КОМАНДУ (D2 §1.4).
    ///
    /// ⚠️ **УСПЕХ РЕШАЕТ «КАЛИТКА СЛУШАЕТ», А НЕ КОД ВОЗВРАТА.** «Правило добавлено» — отчёт о
    /// команде; человек ждёт ответ «телефон подключится», и он берётся проверкой сокета
    /// после `StartPhoneGate`.
    ///
    /// ⚠️ Падение в фоне не показывается текстом исключения (в нём бывают пути машины) — говорится,
    /// что изменение не сделано, и это правда: `FirewallWork` не доехал до конца.
    /// </summary>
    private void FinishPhoneOpen(Task<FirewallChange> task, int port)
    {
        _firewallBusy = false;

        if (task.Status != TaskStatus.RanToCompletion)
        {
            _phoneAfterPending = FirewallDecisions.Failed(PanelStrings.FirewallNotRemoved);
        }
        else if (!task.Result.Done)
        {
            // Отказ человека и беда двери приходят СВОИМИ словами — второй раз их не собираем.
            _phoneAfterPending = task.Result.Text;
        }
        else
        {
            // ПРАВИЛО ВСТАЛО — ДВЕРЬ ПОДНИМАЕТСЯ ЗДЕСЬ ЖЕ, и только если телефон разрешён:
            // «телефон разрешён» и «дверь открыта» — разные вещи, вторая без первой не бывает.
            if (_settings?.Settings.PhoneEnabled == true) _phone?.StartPhoneGate();

            _phoneAfterPending = _phone?.PhoneInfo().Listening == true
                ? FirewallDecisions.DoneOpened(port)
                : FirewallDecisions.DoneNotOpened();
        }

        RenderPhoneSection();
    }

    /// <summary>
    /// АДРЕС ДЛЯ ТЕЛЕФОНА. Один подходящий — показывается крупно словами «этот адрес видит
    /// телефон»; несколько — показываются ВСЕ и человек выбирает (решение владельца: гадать
    /// нельзя); ни одного — сказано словами, что показывать нечего.
    ///
    /// Рядом — «когда телефон выходил на связь» и замечание о смене адреса: он выдан по DHCP
    /// с арендой два часа (<c>docs\PHONE-F0.md</c> §7.4), и «адрес изменился» — не поломка,
    /// а одно сканирование.
    /// </summary>
    private void RenderPhoneAddress(PhoneSectionInfo info)
    {
        // АДРЕСА ПРИХОДЯТ ОТ СИСТЕМЫ, А РЕШЕНИЕ — ОТ ПРАВИЛА: раскладка сырых данных в адрес
        // делается чистой функцией (`NetworkAddresses.Collect`), отбор годных и выбор человека —
        // `PhoneDecisions.PickAddressChosen`. Окно не решает ни того, ни другого.
        var candidates = NetworkAddresses.Collect(_phoneAddresses());
        var picked = PhoneDecisions.PickAddressChosen(candidates, info.ChosenAddress, _phoneAddressMask);

        // РАСКЛАДКА СПИСКА ИДЁТ ПОД ФЛАГОМ: подстановка выделения поднимает событие выбора,
        // и без флага окно записало бы решение, которого человек не принимал (та же грабля,
        // что у автозапуска и темы).
        _phoneAddressRendering = true;

        try
        {
            // СЛОВА — ПРО МАСКУ, А СПИСОК ВЫБОРА — ПРО НАСТОЯЩИЙ АДРЕС: по маске выбрать нечего,
            // она не адрес. На кадре список и не виден вовсе — маска там ради README.
            PhoneAddressText.Text = picked.Text();
            PhoneAddressText.IsVisible = picked.Choice != AddressChoice.Several;

            PhoneAddressCombo.ItemsSource = candidates.Select(address => address.Ip).ToList();
            PhoneAddressCombo.IsVisible = picked.Choice == AddressChoice.Several;

            if (PhoneAddressCombo.IsVisible)
            {
                var chosen = info.ChosenAddress.Length > 0 ? info.ChosenAddress : info.LastAddress;

                // Выбор человека — ПЕРВЫМ: он уже назвал адрес, и список не должен выглядеть так,
                // будто человек ничего не решал. Не выбран никто — список начинается с первого.
                var index = candidates
                    .Select((address, at) => (address, at))
                    .Where(item => string.Equals(item.address.Ip, chosen, StringComparison.OrdinalIgnoreCase))
                    .Select(item => item.at)
                    .DefaultIfEmpty(0)
                    .First();

                PhoneAddressCombo.SelectedIndex = index;
            }
            else
            {
                PhoneAddressCombo.SelectedIndex = -1;
            }
        }
        finally
        {
            _phoneAddressRendering = false;
        }

        // «КОГДА ВЫХОДИЛ НА СВЯЗЬ»: у телефонной строки в меню значка этого нет, а здесь человек
        // вправе знать, когда телефон видели в последний раз. Пусто — строка молчит словами.
        PhoneSeenText.Text = info.LastSeenText.Length > 0
            ? string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.PhoneSeenFormat,
                info.LastSeenText)
            : PanelStrings.PhoneSeenNever;

        PhoneAddressNoText.Text = PanelStrings.PhoneAddressNoAddresses;
        PhoneAddressNoText.IsVisible = picked.Choice == AddressChoice.None;

        // QR — ТОЙ ЖЕ СТРОКОЙ, ЧТО ПОКАЗАНА ВЫШЕ. Строка берётся из `picked.Address`, а не
        // собирается заново: два независимых выбора адреса однажды разошлись бы, и человек
        // навёл бы камеру на ОДИН адрес, а панель ждала бы телефон на другом.
        RenderPhoneQr(picked.Address, picked.Masked);
    }

    /// <summary>
    /// НАРИСОВАТЬ QR ИЛИ ЧЕСТНО СКАЗАТЬ, ЧТО ЕГО НЕТ (этап F1, хвост 1).
    ///
    /// **Правило одно и оно проверяемо:** QR кодирует ровно ту строку, которую раздел показывает
    /// как адрес (<see cref="Server.PhoneQr.PanelsQrRule"/>). Отсюда:
    ///
    /// * в обычном запуске это настоящий адрес машины — человек наводит камеру, а не набирает
    ///   цифры глазами;
    /// * в прогоне съёмки (`--shot settings-phone`) — **та же строка, но замаскированная**
    ///   (<c>Program.MaskAddress</c>): кадр уезжает в README, и настоящего номера машины в нём
    ///   быть не должно (решение владельца 11.10.2026). ⚠️ **Код в кадре РИСУЕТСЯ и из этой
    ///   строки** — требование владельца «кадр обязан показать код»: замаскированная строка
    ///   (`192.168.0.х`) — обычный текст без номера машины, и утечь из неё нечему. Это **образец**,
    ///   а не рабочий код, и так и сказано словами (<see cref="PanelStrings.PhoneQrMasked"/>);
    /// * адреса нет (или он ещё не выбран из нескольких) — **QR НЕ РИСУЕТСЯ**, и раздел говорит
    ///   словами, почему. Выдуманный адрес в коде хуже его отсутствия: человек пошёл бы
    ///   с телефоном туда, где панели нет.
    ///
    /// ⚠️ **Строка и признак маски приходят ОДНИМ решением** (<c>picked.Address</c>,
    /// <c>picked.Masked</c> из <c>PhoneDecisions.PickAddressChosen</c>): собери окно их само —
    /// и строка у QR однажды разошлась бы со строкой на экране, а признак маски стал бы догадкой
    /// по буквам в тексте. Маска при этом ложится на ПОКАЗ, а не на отбор: вне прогона съёмки
    /// её нет вовсе.
    ///
    /// ⚠️ **И ЧТО ИМЕННО УЕЗЖАЕТ В КОД, РЕШАЕТСЯ ЗДЕСЬ ЖЕ ОДНИМ МЕСТОМ** (решение владельца
    /// 11.10.2026): <see cref="PhoneDecisions.QrText"/> добавляет к ПОКАЗАННОМУ адресу схему и порт,
    /// который раздел показывает рядом. Прежде в коде был голый адрес, и камера показывала текст
    /// вместо страницы.
    /// </summary>
    private void RenderPhoneQr(string shownAddress, bool masked)
    {
        var shown = (shownAddress ?? string.Empty).Trim();
        var port = PanelSettings.NormalizePhonePort(_settings?.Settings.PhonePort ?? Server.PhonePass.DefaultPort);
        var text = PhoneDecisions.QrText(shown, port);

        // QR РИСУЕТ ДВЕРЬ, а не окно: она объявлена в `IPhoneSection` ровно затем, чтобы «нарисован
        // ли QR и что в нём закодировано» проверялось без библиотеки и без картинок.
        // ⚠️ Маска НЕ мешает рисованию: она меняет СТРОКУ (её и кодируем), а не право её показать.
        var png = text.Length > 0 && _phone is not null
            ? _phone.QrPng(text)
            : Array.Empty<byte>();

        PhoneQrImage.Source = png.Length > 0 ? Decode(png) : null;

        // Слова — по причине, а не одни и те же: «телефону нечего показать» и «кода не вышло» —
        // разные беды, и человеку нужно знать, какая именно. Под маской слова стоят И рядом
        // с нарисованным кодом: код там образец, и об этом надо сказать, а не молчать.
        PhoneQrNoText.Text = masked
            ? PanelStrings.PhoneQrMasked
            : shown.Length == 0
                ? PanelStrings.PhoneQrNoAddress
                : PanelStrings.PhoneQrFailed;

        PhoneQrNoText.IsVisible = png.Length == 0 || masked;
    }

    /// <summary>
    /// БАЙТЫ PNG → КАРТИНКА. Не разобрались — пусто, и раздел скажет словами, что кода нет:
    /// картинка, из-за которой падает окно, недопустима.
    /// </summary>
    private static Bitmap? Decode(byte[] png)
    {
        try
        {
            using var stream = new MemoryStream(png);

            return new Bitmap(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// ПОКАЗАТЬ АДРЕСА ПОД МАСКОЙ — шов ТОЛЬКО для проверок: в жизни маску ставит `Program`
    /// (кадр уезжает в README), а человеку адрес показывается как есть. Отдельной дверью, потому
    /// что «адрес в кадре замаскирован» — утверждение о ПУТИ съёмки, и его надо уметь проверить,
    /// не запуская саму съёмку. Заодно по ней видно, что это прогон съёмки, — и QR рисуется
    /// ИЗ замаскированной строки, а словами сказано, что он образец (<see cref="PanelStrings.PhoneQrMasked"/>).
    /// </summary>
    internal void AttachAddressMaskForTests(Func<string, string>? mask)
    {
        _phoneAddressMask = mask;

        RenderPhoneSection();
    }

    /// <summary>
    /// ЧЕЛОВЕК ВЫБРАЛ АДРЕС ИЗ СПИСКА. Выбор запоминается настройками — он обязан пережить
    /// перезапуск панели, иначе человек выбирал бы его каждый раз заново. Отказ записи говорится
    /// словами: сделать вид, что выбор запомнен, значило бы обещать адрес, которого панель не знает.
    /// </summary>
    private void OnPhoneAddressChosen()
    {
        if (_phoneAddressRendering || _phone is null) return;
        if (PhoneAddressCombo.SelectedItem is not string address) return;
        if (address.Length == 0) return;

        StatusText.Text = _phone.ChoosePhoneAddress(address)
            ? string.Empty
            : PanelStrings.PhoneAddressFailed;

        RenderPhoneSection();
    }

    private void OnSave(object? sender, RoutedEventArgs e) => SavePending();

    // ------------------------------------------------------------------ раздел «Обновление»

    /// <summary>
    /// РАЗДЕЛ «ОБНОВЛЕНИЕ» — ответ на вопрос «что у меня стоит и что лежит на GitHub», внутри
    /// настроек, как и остальные разделы (решение владельца 28.09.2026).
    ///
    /// **Ни одного своего решения здесь нет.** Сравнение версий, выбор заметок по языку, «пропущена
    /// ли эта версия», «можно ли готовить замену» — всё это живёт в ядре обновления, и раздел
    /// показывает ГОТОВЫЕ ответы чистыми функциями <see cref="UpdateLines"/> (`VerdictLine` и соседи).
    /// Второго сравнения версий в панели быть не должно: оно однажды разошлось бы с первым,
    /// и человек увидел бы два разных ответа об одном выпуске в двух местах.
    ///
    /// ⚠️ **Связки может не быть вовсе** (окно строят проверки вида, съёмка кадра): тогда раздел
    /// честно говорит «в этом прогоне панель замену файлов не готовит», а не молчит и не обещает.
    /// </summary>
    private void RenderUpdateSection()
    {
        // Пришло новое состояние (окно раздела не открыто — контроллер мог сказать о смене) —
        // перерисовать; сам вызов уже на нитке интерфейса, как и все прочие Render.
        var update = _update;
        var result = update?.Result;
        var ok = result?.Ok == true;

        var current = update?.Current ?? AboutInfo.PanelVersion;
        var latest = result?.Latest ?? string.Empty;
        var skipped = update?.Skipped == true;

        UpdateCurrentText.Text = UpdateLines.CurrentLine(current);
        UpdateGithubText.Text = UpdateLines.GithubLine(ok, latest);

        UpdatePublishedText.Text = UpdateLines.PublishedLine(ok, result?.Published);
        UpdatePublishedText.IsVisible = UpdatePublishedText.Text?.Length > 0;

        UpdateVerdictText.Text = UpdateLines.VerdictLine(ok, latest, current, skipped);
        PanelLook.Tone(UpdateVerdictText, UpdateLines.VerdictTone(ok, latest, current, skipped));

        // Строка «когда проверяли» молчит, когда повторяет решение: в непроверенном состоянии
        // они говорили одно и то же ДВАЖДЫ подряд — владелец увидел это на кадре раздела.
        UpdateSourceText.Text = UpdateLines.SourceLine(update?.SourceText, UpdateVerdictText.Text);
        UpdateSourceText.IsVisible = UpdateSourceText.Text.Length > 0;

        // СТРОКА О ПОПЫТКЕ: отдельная правда, а не замена источника состояния. Прежний ответ
        // остаётся выше с датой, а здесь человек видит, что новая попытка не вышла и (после
        // отказа по числу запросов) когда панель попробует снова.
        UpdateAttemptText.Text = update?.AttemptText ?? string.Empty;
        UpdateAttemptText.IsVisible = UpdateAttemptText.Text.Length > 0;

        // ЗАМЕТКИ: своё поле с прокруткой и постоянной высотой. Пустые заметки говорят о себе
        // словами: пустое место читалось бы как «не догрузилось».
        var notes = UpdateNotes.Parse(result?.Notes);
        UpdateNotesView.Fill(UpdateNotesPanel, notes);
        UpdateNotesEmptyText.IsVisible = notes.Count == 0;
        UpdateNotesScroll.IsVisible = notes.Count > 0;

        var assets = result?.Assets ?? ReleaseAssets.None;
        var (ready, hint) = UpdateLines.PrepareState(_install, ok, update?.Newer == true, assets);

        // СОСТОЯНИЕ ПОДГОТОВКИ ЧИТАЕТСЯ ОДИН РАЗ: оно живёт в объекте уровня панели (DEF-058),
        // и его может сменить фоновая нитка между двумя чтениями. Запомненное показанное —
        // чтобы окно не перерисовывало раздел на каждое сообщение хода.
        var busy = _updateState.Busy;
        var preparedAnswer = _updateState.Prepared;
        var status = _updateState.Status;

        _shownUpdate = (busy, preparedAnswer, status);

        UpdateHintText.Text = hint;
        UpdatePrepareButton.Content = busy
            ? PanelStrings.UpdatePreparingButton
            : PanelStrings.UpdatePrepareButton;

        // ПОДСКАЗКА СМЕННОЙ КНОПКИ: пока идёт подготовка, «нажать нельзя» говорит причину —
        // это КОРОТКАЯ дверь отказа второго старта (W0, 2.4.2). Полная причина
        // (`UpdatePreparationBusy`) встаёт только по факту отказа, и двух фраз об одном на
        // экране не бывает.
        PanelToolTip.Set(
            UpdatePrepareButton,
            busy ? PanelStrings.TipUpdatePrepareBusy : PanelStrings.TipUpdatePrepareButton);

        // Подготовленная сборка уже лежит на диске: второй раз готовить нечего, и кнопка молчит
        // делом — она недоступна.
        UpdatePrepareButton.IsEnabled = UpdatePrepareDecisions.ButtonEnabled(ready, busy, preparedAnswer is not null);
        UpdateCheckButton.IsEnabled = update?.Allowed == true;
        PanelToolTip.Set(
            UpdateCheckButton,
            update?.Allowed == true ? PanelStrings.TipUpdateCheckNowButton : PanelStrings.UpdateRefusedLocked);

        // Пропускать нечего, когда обновляться некуда — то же правило и та же причина, что были
        // у прежнего окна обновления (замечание владельца 09.10.2026): кнопка на своём же выпуске
        // обещала бы молчание о версии, которая уже стоит.
        var newer = update?.Newer == true;

        UpdateSkipButton.IsEnabled = newer && !busy;
        PanelToolTip.Set(UpdateSkipButton, UpdateLines.SkipTip(ok, latest, newer));

        UpdateGithubButton.IsEnabled = UpdateLines.GithubAddress(result?.PageUrl).Length > 0;

        UpdateStatusText.Text = status;

        var prepared = preparedAnswer is { Ok: true };

        // Карточка замены — вокруг «последнего нажатия»: появляется ТОЛЬКО после подготовки
        // (до неё показывать нечего), и панель заменяет файлы ровно по этой кнопке.
        UpdateReplaceCard.IsVisible = prepared;
        UpdatePreparedText.IsVisible = prepared;
        UpdateReplaceButton.IsVisible = prepared;

        if (prepared)
        {
            UpdatePreparedText.Text = string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.UpdatePreparedStagedFormat,
                DisplayMask.Path(preparedAnswer!.StagedFolder));
        }

        UpdateReplaceButton.IsEnabled = prepared;

        RenderProgress();
    }

    /// <summary>
    /// ПОДВЕСТИ КАРТОЧКУ ЗАМЕНЫ К ГЛАЗАМ И ПОСТАВИТЬ НА НЕЁ ФОКУС — после УСПЕШНОЙ подготовки.
    ///
    /// **От какого случая** (пункт 1 владельца 20.10.2026; класс — живое обновление
    /// 2.2.1 → 2.3.0): после «Скачать и подготовить» кнопка гаснет, а кнопка «Обновить
    /// и перезапустить панель» оказывается за краем окна — владелец решил, что обновление
    /// сломалось. Одного переноса карточки под ряд кнопок мало: окно настроек тянется до
    /// `MinHeight 420`, и в нём места может не хватить. Норма банка (`60-states.md` §7):
    /// **действие, появившееся после шага, видно без прокрутки; не помещается — панель
    /// прокручивает к нему и ставит фокус.**
    ///
    /// **Почему фокус — на карточку, а не на её кнопку** (`60-states.md` §12(5), вариант А):
    /// кнопка замены необратима — панель закрывается и подменяется, — и держать её под Enter
    /// сразу после шага значило бы дать одному нажатию запустить замену. Карточка `Focusable`
    /// и в обходе стоит перед кнопкой замены: читалка скажет, что появилось, а Enter/Space
    /// на карточке ничего не делают.
    ///
    /// ⚠️ **Фокус ставится «с клавиатуры»** (<see cref="NavigationMethod.Directional"/>): только
    /// тогда каркас зажигает `:focus-visible` и кольцо фокуса карточки видно. Замер дизайн-лидера
    /// 20.10.2026: `Focusable` + `Focus()` без этого кадр НЕ менял — фокус был невидим.
    ///
    /// ⚠️ **Прокрутка откладывается до конца прохода вёрстки** — как у плана наката в окне копий
    /// (`BackupWindow.ShowPlanOnScreen`): карточка только что стала видимой, вёрстка её ещё
    /// не измерила, и прямой `BringIntoView()` ушёл бы в `ScrollViewer` со старыми координатами.
    /// </summary>
    private void RevealReplaceCard()
    {
        // Человек ушёл в другой раздел (или окно закрыли) — трогать органы нечего: карточка
        // скрыта, фокуса у неё не будет, а прокручивать чужой раздел нельзя.
        if (!IsVisible || !UpdateSectionPanel.IsVisible) return;

        UpdateReplaceCard.Focus(NavigationMethod.Directional);

        if (!UiThread.PostTo(
                _ui,
                () =>
                {
                    if (!UpdateReplaceCard.IsVisible) return;

                    UpdateReplaceCard.BringIntoView();
                },
                DispatcherPriority.Loaded))
        {
            // Ветка НЕДОСТИЖИМА по конструкции (_ui non-nullable), но названа вслух: здесь
            // теряется не занятость окна, а прокрутка к появившемуся действию.
            PanelLog.Write("ОКНО НАСТРОЕК: отложенная прокрутка к карточке замены не отправлена — нитка интерфейса окна недоступна");
        }
    }

    /// <summary>
    /// ВЕРНУТЬ ФОКУС НА ПОВТОРЯЕМОЕ ДЕЙСТВИЕ — после ОТКАЗА подготовки и после исключения фоновой
    /// задачи.
    ///
    /// **От какого случая.** Пока идёт подготовка, кнопка «Скачать и подготовить» выключена
    /// (<see cref="UpdatePrepareDecisions.ButtonEnabled"/>), и фокус с неё снимается — человек нажал
    /// и больше ничего не выбрал. На успехе фокус забирает появившаяся карточка замены
    /// (<see cref="RevealReplaceCard"/>), а на отказе карточки нет — и фокус уходил В НИКУДА, тот же
    /// класс, что замер дизайн-лидера 20.10.2026 «фокус = ничего» (`_team\231\u0-design.md` §2.3).
    /// Замер прогоном 24.10.2026 уточняет это словами: каркас Avalonia фокус на погасшей кнопке
    /// **удерживает**, и «в никуда» он уходит **видимостью** — кольца нет ни на одном органе,
    /// и с клавиатуры человек не видит, где он (WCAG 2.4.7 / F78).
    ///
    /// **Нормы «куда фокус после отказа в настольном окне» в банке НЕТ** — это решение, а не норма:
    /// принят вариант А (`_team\241\d1-normy.md` §1) — фокус на ПОВТОРЯЕМОЕ действие, а причина уже
    /// сказана словами рядом (<see cref="UpdateStatusText"/>). Вариант Б (фокус на строке причины)
    /// требовал бы `Focusable` и кольца у неинтерактивного текста, а урок 231 — «без кольца фокус
    /// невидим». Кнопка же настоящий орган обхода, и в этом состоянии она снова доступна: отказ
    /// движка не отнимает ни права, ни новизны выпуска.
    ///
    /// ⚠️ **Фокус ставится «с клавиатуры»** (<see cref="NavigationMethod.Directional"/>) — по тому же
    /// замеру, что у карточки: без способа получения каркас не зажжёт `:focus-visible`, и кольца
    /// человек не увидит.
    /// </summary>
    private void ReturnFocusToPrepareButton()
    {
        // Человек ушёл в другой раздел (или окно закрыли) — трогать органы нечего: фокуса в чужом
        // разделе не видно, а прокручивать чужой раздел нельзя (та же дверь-сторож, что у карточки).
        if (!IsVisible || !UpdateSectionPanel.IsVisible) return;

        // Повторять нечего: кнопка скрыта или выключена. Так выглядят отказы «нет права»
        // и «обновляться некуда» — они гасят кнопку ДО нажатия, и человек её нажать не мог.
        // Тащить фокус на недоступный орган значило бы потерять его молча: каркас такую
        // попытку отбрасывает.
        if (!UpdatePrepareButton.IsVisible || !UpdatePrepareButton.IsEnabled) return;

        // ⚠️ **ФОКУС МОЖЕТ УЖЕ СТОЯТЬ НА ЭТОЙ КНОПКЕ, НО БЫТЬ НЕВИДИМЫМ.** Каркас не снимает фокус,
        // когда кнопка гаснет на время работы, а повторный `Focus` на уже сфокусированном органе —
        // no-op: способ получения не меняется, и `:focus-visible` не зажигается. Замер прогоном до
        // этой строки: у кнопки остались `:focus` и `:focus-within`, а кольца нет — то есть человек
        // фокуса не видит (WCAG 2.4.7, провал F78), хотя формально «фокус не потерян». Поэтому фокус
        // ставится ЗАНОВО: снять и поставить с клавиатуры. Между двумя вызовами нет ни одного
        // прохода цикла, так что мигания человек не увидит.
        FocusManager?.Focus(null);
        UpdatePrepareButton.Focus(NavigationMethod.Directional);
    }

    /// <summary>«Проверить сейчас»: суточный гейт не спрашивается — человек попросил.</summary>
    public void CheckUpdateNow() => _update?.Check();

    /// <summary>Открыть страницу выпуска в браузере — ТОЛЬКО по щелчку человека.</summary>
    public void OpenUpdateOnGithub()
    {
        var address = UpdateLines.GithubAddress(_update?.Result.PageUrl);

        // ⚠️ ТА ЖЕ ДВЕРЬ НАРУЖУ, ЧТО У ССЫЛОК «О ПРОГРАММЕ»: проверка подменяет её и считает
        // щелчки, а обычный запуск открывает настоящий браузер. Второго способа выйти наружу нет.
        var error = AboutOpenLinkForTests is not null ? AboutOpenLinkForTests(address) : ProductLinks.Open(address);

        if (error.Length > 0) _updateState.ReportStatus(error);

        RenderUpdateSection();
    }

    /// <summary>
    /// «Пропустить эту версию»: ответ человека, и он запоминается настройками. Записать не удалось
    /// (прогон без права) — раздел говорит об этом: сделать вид, что пропуск запомнен, значило бы
    /// обещать молчание, которого не будет.
    /// </summary>
    public void SkipUpdateVersion()
    {
        var version = (_update?.Result.Latest ?? string.Empty).Trim();
        if (version.Length == 0) return;

        var saved = _skipUpdate?.Invoke(version) ?? false;

        _updateState.ReportStatus(saved
            ? string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.UpdateSkipDoneFormat,
                version)
            : PanelStrings.UpdateSkipFailed);

        RenderUpdateSection();
    }

    /// <summary>
    /// «Скачать и подготовить» — в фоне: скачивание в сотни мегабайт на нитке интерфейса заморозило
    /// бы окно. Файлы панели при этом НЕ заменяются: замену запускает отдельная кнопка.
    ///
    /// ⚠️ **Работа вынесена в СИНХРОННЫЙ шов <see cref="PrepareNow"/>** — тем же приёмом, каким
    /// это было у прежнего окна обновления (`UpdateWindow.PrepareNow`, убрано 09.10.2026). Шов
    /// заведён потому, что нажатие уходило в фоновую задачу, а дождаться её проверке нечем:
    /// три кнопки раздела остались без прямых проверок. Нажатие и проверка идут ОДНИМ путём —
    /// нажатие дожидается того же шва, а не ходит мимо него.
    ///
    /// ⚠️ **ДВЕРЬ СТАРТА ОДНА — <see cref="PanelUpdateState.TryBegin"/>, и она в ОБЪЕКТЕ ПАНЕЛИ**
    /// (DEF-058/059, 2.4.2), а не в этом окне. Прежний флаг окна разрешал второй старт из нового
    /// окна, хотя первая загрузка шла: две подготовки писали в одни файлы, и вторая удаляла куски
    /// первой. Теперь второй старт возвращает <c>false</c> и говорит причину словами — сколько бы
    /// окон ни было открыто.
    /// </summary>
    public void PrepareUpdate()
    {
        if (_update is null || _install is null) return;

        // ⚠️ ОТКАЗ ВТОРОГО СТАРТА — СЛОВАМИ, А НЕ ГОНКОЙ. Текст причины уже стоит в состоянии
        // (его видит ЛЮБОЕ окно на этом состоянии), и здесь остаётся только показать раздел.
        if (!_updateState.TryBegin())
        {
            RenderUpdateSection();
            return;
        }

        RenderUpdateSection();

        Task.Run(() =>
        {
            try
            {
                PrepareNowCore();
            }
            catch (Exception error)
            {
                // СЫРОЕ ИСКЛЮЧЕНИЕ ЧЕЛОВЕКУ НЕ ПОКАЗЫВАЕТСЯ (DEF-059, 2.4.2). Человеку — слова
                // «причина не названа» и что делать; тип и сообщение — техслед, и его место
                // В ЖУРНАЛЕ, под маской путей (`DisplayMask.PathsIn`), а не в строке окна.
                // Прежде сюда попадало «InvalidOperationException: …», а в отказе загрузки —
                // тип исключения вместе с путём владельца.
                PanelLog.Write(string.Format(
                    System.Globalization.CultureInfo.CurrentCulture,
                    PanelStrings.UpdateLogFormat,
                    DisplayMask.PathsIn(error.GetType().Name + ": " + error.Message)));

                OnUi(() =>
                {
                    _updateState.Finish(null, PanelStrings.UpdateRefusedUnknown);
                    RenderUpdateSection();

                    // ИСКЛЮЧЕНИЕ — ТОТ ЖЕ ИСХОД, ЧТО ОТКАЗ, и по тому же правилу «одно на все
                    // исходы»: причина сказана словами, фокус возвращается на повторяемое действие.
                    ReturnFocusToPrepareButton();
                });
            }
        });
    }

    /// <summary>
    /// САМА подготовка — без фона: скачать, сверить, распаковать, снять страховочную копию
    /// и написать сценарий замены. Файлы панели не заменяются и здесь: замену запускает человек
    /// отдельной кнопкой.
    ///
    /// ⚠️ Шов проверок: он САМ проходит дверь старта, поэтому «два старта подряд» проверяются
    /// тем же путём, каким идёт нажатие, а не своей выдумкой проверки.
    ///
    /// Ход подготовки приходит от движка ЗВОНКАМИ — и уходит в состояние панели
    /// (<see cref="PanelUpdateState.Report"/>), а не в органы окна: рисовать из фоновой нитки
    /// нельзя, и переводит сообщение в свою нитку уже подписчик состояния (`OnUi`).
    /// </summary>
    internal void PrepareNow()
    {
        if (_update is null || _install is null) return;

        if (!_updateState.TryBegin()) return;

        PrepareNowCore();
    }

    /// <summary>
    /// РАБОТА ПОДГОТОВКИ БЕЗ ДВЕРИ СТАРТА: её зовут после <see cref="PanelUpdateState.TryBegin"/>
    /// и нажатие, и шов проверок. Отдельной дверью — чтобы дверь старта была ОДНА: две копии
    /// «начать» разошлись бы ровно так же, как разошлись флаг окна и настоящая занятость.
    /// </summary>
    private void PrepareNowCore()
    {
        var update = _update;
        var install = _install;

        if (update is null || install is null) return;

        var result = update.Result;
        var preparation = install.Prepare(
            result.Latest,
            result.Assets,
            progress => _updateState.Report(progress));

        OnUi(() =>
        {
            // ⚠️ Отказ НЕ становится «тем, что подготовлено»: это решает сама дверь состояния
            // (`Finish` берёт только удачный ответ) — держать отказ готовым значило бы оставить
            // открытой дверь замены файлов. Отказ человек читает словами
            // (<see cref="UpdateRefusalLines"/>).
            //
            // Ход кончился ЛЮБЫМ исходом — успехом и отказом одинаково: `Finish` забывает снимок
            // хода, и строка с полосой уходят с экрана. Прежде строка оставалась («висит» после
            // подготовки — замечание владельца 20.10.2026). Вызов ОДИН на оба исхода.
            _updateState.Finish(
                preparation,
                preparation.Ok ? string.Empty : UpdateRefusalLines.Line(preparation));

            RenderUpdateSection();

            // Появилось новое действие (карточка замены) — подвести его к глазам и поставить на него
            // фокус. Только на успехе: у отказа карточки нет, и подводить нечего.
            if (preparation.Ok) RevealReplaceCard();

            // ОТКАЗ ФОКУС НЕ ТЕРЯЕТ: кнопка подготовки к этому мгновению погасла и снова доступна,
            // и фокус возвращается на неё — на повторяемое действие (вариант А, d1-normy §1).
            // Причина к этому мгновению уже сказана словами строкой выше.
            else ReturnFocusToPrepareButton();
        });
    }

    /// <summary>
    /// СМЕНА СОСТОЯНИЯ ПОДГОТОВКИ: сообщение может прийти с ФОНОВОЙ нитки (ход загрузки), поэтому
    /// переводим его в свою дверью <see cref="OnUi"/> и только потом трогаем органы.
    /// </summary>
    private void OnUpdateStateChanged() => OnUi(RenderUpdateState);

    /// <summary>Окно закрылось — снять подписку. Состояние панели закрытие окна НЕ трогает (DEF-058).</summary>
    private void OnClosedDetachUpdateState(object? sender, EventArgs e) =>
        _updateState.Changed -= OnUpdateStateChanged;

    /// <summary>
    /// ПОКАЗАТЬ СОСТОЯНИЕ ПОДГОТОВКИ: ход — всегда, раздел целиком — только когда сменилось
    /// НЕ-ХОДОВОЕ (занятость, готовность, строка состояния).
    ///
    /// **Зачем развилка.** Ход приходит на каждый прочитанный буфер куска — сотни сообщений за
    /// одну загрузку. Перерисовывать на каждое весь раздел (с разбором заметок к выпуску) значит
    /// делать работу, которой человек не видит; при этом полоса и строка хода обязаны обновляться
    /// на каждое сообщение — иначе «видно, что делается» превратится в застывшее число.
    /// </summary>
    private void RenderUpdateState()
    {
        RenderProgress();

        var shown = (Busy: _updateState.Busy, Prepared: _updateState.Prepared, Status: _updateState.Status);

        if (shown == _shownUpdate) return;

        RenderUpdateSection();
    }

    /// <summary>
    /// ХОД ПОДГОТОВКИ НА ЭКРАНЕ — ИЗ СНИМКА СОСТОЯНИЯ, а не из органов окна: закрыл окно и открыл
    /// снова — числа на месте, а не с нуля (DEF-058). Пустой снимок — строки нет, полосы нет:
    /// это и есть «ход кончился», одно правило на успех, отказ и исключение.
    /// </summary>
    private void RenderProgress()
    {
        var progress = _updateState.Progress;

        UpdateProgressBar.IsVisible = progress is not null;
        UpdateProgressText.Text = progress is null ? string.Empty : UpdateLines.ProgressLine(progress);

        if (progress is null) return;

        UpdateProgressBar.IsIndeterminate = progress.Percent < 0;

        if (progress.Percent >= 0) UpdateProgressBar.Value = progress.Percent;
    }

    /// <summary>
    /// «Обновить и перезапустить панель» — отдельным нажатием и только после подготовки. При
    /// неудаче раздел говорит причину словами и панель НЕ закрывается.
    /// </summary>
    public void ReplaceUpdate() => ReplaceNow();

    /// <summary>
    /// САМА замена — синхронный шов нажатия; ответ: запущен ли сценарий. Отдельной дверью, а не
    /// прямо в обработчике кнопки, по той же причине, что и у подготовки: проверка проходит ровно
    /// тот же путь и видит и запуск, и просьбу панели закрыться, и слова отказа.
    ///
    /// Ничего не готовили — запускать нечего: «обновить» без подготовленной сборки значило бы
    /// заменить папку неизвестно чем.
    /// </summary>
    internal bool ReplaceNow()
    {
        var install = _install;
        var preparation = _updateState.Prepared;

        if (install is null || preparation is null) return false;

        var error = install.Launch(preparation);

        if (error.Length > 0)
        {
            _updateState.ReportStatus(string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.UpdateLaunchFailedFormat,
                error));

            RenderUpdateSection();
            return false;
        }

        _updateState.ReportStatus(string.Empty);
        _exitForUpdate?.Invoke();

        return true;
    }

    /// <summary>
    /// Работа на нитке интерфейса: мы на ней — делаем сразу, нет — отправляем дверью
    /// (<see cref="UiThread"/>). Второго обращения к диспетчеру в панели быть не должно, а
    /// «отправить и не знать, приняли ли» здесь не годится: ответ о подготовке — не мелочь.
    /// </summary>
    private void OnUi(Action action)
    {
        if (UiThread.CheckAccess())
        {
            action();
            return;
        }

        if (UiThread.PostTo(_ui, action)) return;

        // Ветка НЕДОСТИЖИМА по конструкции: _ui non-nullable. Но потеря здесь — занятость
        // брандмауэра или раздела обновления навсегда, поэтому она названа строкой журнала
        // (и не исключением: это ответ фоновой задачи, бросок уронил бы процесс).
        PanelLog.Write("ОКНО НАСТРОЕК: ответ фоновой работы не дошёл — нитка интерфейса окна недоступна");
    }

    /// <summary>Строка состояния раздела — для проверок без экрана.</summary>
    public string UpdateStatusLine => _updateState.Status;

    /// <summary>Что подготовлено — для проверок без экрана (пусто — не готовили).</summary>
    public UpdatePreparation? UpdatePrepared => _updateState.Prepared;

    /// <summary>
    /// Смена темы в списке применяется СРАЗУ, не дожидаясь «Сохранить»: человек выбирает тему
    /// глазами, и увидеть её он должен в тот же момент. В файл она попадёт по кнопке.
    /// </summary>
    private void OnThemeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_updatingTheme || _settings is null) return;

        _settings.PreviewTheme(PanelSettings.ThemeAt(ThemeBox.SelectedIndex));
    }

    private void OnUseSuggestion(object? sender, RoutedEventArgs e)
    {
        if (_suggestions.Count == 0) return;

        WorkDirBox.Text = _suggestions[0].Path;
        StatusText.Text = PanelStrings.SettingsWorkDirAppliesNextStart;
    }

    private void RenderSuggestions()
    {
        if (_settings is null) return;

        _suggestions = _settings.Suggestions();
        var has = _suggestions.Count > 0;

        SuggestWorkDirButton.IsVisible = has;
        if (has)
        {
            SuggestWorkDirButton.Content = string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.SettingsSuggestFormat,
                _suggestions[0].Source,
                DisplayMask.Path(_suggestions[0].Path));
        }

        // Подписи под полем рабочей папки БОЛЬШЕ НЕТ (замечание владельца 28.09.2026: «Это
        // абсолютно лишнее»). Прежде здесь стояла подсказка про «из этого каталога поднимается
        // сервер», а к ней при наличии предложения дописывалась оговорка «применится при следующем
        // запуске». Строка убрана целиком — и из разметки, и из словарей: подпись объясняла то,
        // что человек и так видит, и занимала место над полем «Порт своего сервера». Оговорка
        // о следующем запуске осталась там, где она что-то говорит: строкой состояния на нажатие
        // «Найдена рабочая папка…». ⚠️ Имени строки в пояснении нет намеренно: ворота «каждая
        // строка где-то используется» читают и комментарии, поэтому названное здесь имя сделало бы
        // мёртвую строку «живой» — ровно там, где проверка и нужна.
    }

    /// <summary>
    /// РАЗДЕЛ «СЕРВЕР»: отчёт окружения КАРТОЧКАМИ. Строки собирает одна дверь отчёта
    /// (<see cref="SettingsController.EnvironmentInfo"/>), раскладывает их
    /// <see cref="EnvironmentPanelView"/> — окно не решает ни что показать, ни как это называется.
    ///
    /// ⚠️ **Дверь открытия папки отдаётся СПИСКУ, а не ставится кнопкой в разметке:** строк
    /// в отчёте девять, у трёх из них есть папка, а решение о ПРАВЕ живёт у владельца настроек
    /// (<c>SettingsController.OpenFolder</c>) — окно только показывает отказ словами.
    /// </summary>
    private void RenderEnvironment()
    {
        if (_settings is null) return;

        var report = _settings.EnvironmentInfo();

        // ⚠️ УМЕНИЯ — В СВОЕЙ КАРТОЧКЕ, А НЕ В ОТЧЁТЕ (t46): отчёт окружения их тоже умеет,
        // и без этого фильтра один и тот же список стоял бы на экране ДВА раза (нашли кадром).
        var skillsTitle = DshPanel.Localization.Loc.T(Server.SkillKeys.Title);

        var groups = report.Groups.Where(group => group.Title != skillsTitle).ToList();

        EnvironmentPanelView.FillRows(EnvironmentPanel, new Settings.EnvironmentReport(groups), OpenReportFolder);

        RenderServerValues();
        RenderSkills();
    }

    /// <summary>
    /// ЗНАЧЕНИЯ СЕРВЕРА — ТОЛЬКО ЧТЕНИЕ И ТОЛЬКО ТЕКСТОМ (слово владельца 22:47:10: «версия тоже
    /// не корректно показывать как в строке ввода»). Поле ввода здесь обещало бы правку, которой нет:
    /// это факты, а не настройки.
    ///
    /// ⚠️ Источник — ОДИН ответ дома (ServerDetails). «Версия», «здоровье» и «проверенный набор»
    /// не собираются в окне по кусочкам: собрав их здесь, окно однажды показало бы версию от одного
    /// сервера, а здоровье — от другого.
    /// </summary>
    private void RenderServerValues()
    {
        if (_settings is null) return;

        var details = _settings.ServerDetails();

        // ⚠️ ДВЕРИ СЕРВЕРА МОЖЕТ НЕ БЫТЬ (прогон проверки, съёмка), А ПОЛОМКУ ЗНАЕТ ДВЕРЬ ДВИЖКА
        // (IEngineUpdateDoor.Unhealthy, t33): ремонт обязан быть виден и здесь, иначе t33
        // потерял бы свой путь из настроек в прогоне без сервера.
        var unhealthy = _engineUpdate?.Unhealthy == true;

        if (details is null)
        {
            ServerVersionText.Text = PanelStrings.ServerUnbound;
            ServerPathText.Text = string.Empty;
            ServerHealthText.Text = unhealthy && _engineUpdate is not null
                ? _engineUpdate.HealthText
                : PanelStrings.DetailsHealthUnchecked;
            ServerSetText.Text = PanelStrings.DetailsHealthUnchecked;
            ServerRepairButton.IsVisible = unhealthy;

            // СТРОКА И КНОПКА ПОКАЗЫВАЮТСЯ ВМЕСТЕ (t17): пустая строка с заголовком без действия
            // читалась бы как поломка вида.
            ServerRepairRow.IsVisible = unhealthy;
            ServerInstallFolderButton.IsEnabled = false;

            return;
        }

        ServerVersionText.Text = details.Version.Length > 0 ? details.Version : PanelStrings.EnvValueUnknown;

        // Путь — МАСКОЙ (личные каталоги не показываются), и моноширинным: это путь, а не проза.
        ServerPathText.Text = details.Path.Length > 0 ? Shell.DisplayMask.Path(details.Path) : PanelStrings.EnvValueUnknown;

        ServerHealthText.Text = !details.HealthChecked
            ? PanelStrings.DetailsHealthUnchecked
            : details.HealthOk
                ? string.Format(
                    System.Globalization.CultureInfo.CurrentCulture,
                    PanelStrings.DetailsHealthCheckedFormat,
                    details.Compared,
                    details.Missing)
                : PanelStrings.DetailsHealthProblemFormat;

        ServerSetText.Text = details.LockState switch
        {
            Server.EngineLockState.Live => string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.DetailsLockLiveFormat,
                details.LockPid.ToString(System.Globalization.CultureInfo.CurrentCulture)),
            Server.EngineLockState.Stale => PanelStrings.DetailsLockStale,
            Server.EngineLockState.Missing => PanelStrings.DetailsLockFree,
            _ => PanelStrings.DetailsHealthUnchecked,
        };

        // РЕМОНТ — ТОЛЬКО В ПОВРЕЖДЁННОМ СОСТОЯНИИ (t33/t46): в здоровом его нет вовсе.
        ServerRepairButton.IsVisible = details.Broken || unhealthy;
        ServerRepairRow.IsVisible = ServerRepairButton.IsVisible;

        // Открывать папку можно, когда путь ИЗВЕСТЕН: кнопка в пустоту обещала бы действие.
        var folder = InstallFolder(details);
        ServerInstallFolderButton.IsEnabled = folder.Length > 0;
    }

    /// <summary>Папка установки сервера DSH: каталог его <c>bin.js</c>. Пусто — путь не назван.</summary>
    private static string InstallFolder(Server.ServerDetails details)
    {
        var path = details.Path;

        if (path.Length == 0) return string.Empty;

        try
        {
            return System.IO.Path.GetDirectoryName(path) ?? string.Empty;
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }

    /// <summary>Дверь «Открыть папку установки»: открывает владелец настроек, окно только говорит отказ.</summary>
    private void OpenInstallFolder()
    {
        if (_settings is null) return;

        var details = _settings.ServerDetails();
        var folder = details is null ? string.Empty : InstallFolder(details);

        if (folder.Length == 0)
        {
            StatusText.Text = PanelStrings.SettingsFolderMissing;
            return;
        }

        StatusText.Text = _settings.OpenFolder(folder, out var error) ? string.Empty : error;
    }

    /// <summary>
    /// БЛОК УМЕНИЙ: восемь строк «шарик · имя · как проверено · слово», итог и кнопка пробы.
    ///
    /// ⚠️ СТРОКИ БЕРУТСЯ ИЗ ГОТОВОГО ОТЧЁТА (`EnvironmentReport`), а не считаются здесь заново:
    /// вердикты решает домен (`EngineSkills.Measure`), и второй расчёт в окне однажды разошёлся бы
    /// с карточкой окружения на том же экране. Шарик — рядом со словом (R5: цвет не единственный
    /// носитель смысла), «как проверено» — рядом с именем: это разные ответы на один вопрос.
    /// </summary>
    private void RenderSkills()
    {
        if (_settings is null) return;

        var title = DshPanel.Localization.Loc.T(Server.SkillKeys.Title);

        var group = _settings.EnvironmentInfo().Groups
            .FirstOrDefault(candidate => candidate.Title == title);

        // ПРОБА — НЕ ДЕВЯТОЕ УМЕНИЕ (F1 t38): снимаем прежнюю строку-действие из карточки.
        if (_skillsProbeLine?.Parent is Panel oldHost) oldHost.Children.Remove(_skillsProbeLine);
        _skillsProbeLine = null;

        SkillsPanel.Children.Clear();

        var confirmed = 0;
        var total = 0;
        Settings.EnvironmentLine? probeLine = null;

        foreach (var line in group?.Lines ?? Array.Empty<Settings.EnvironmentLine>())
        {
            // Служебная строка группы без слова вердикта — не умение: у умения слово есть всегда.
            if (line.Word.Length == 0) continue;

            // «ЖИВАЯ ПРОБА УМЕНИЙ» — НЕ УМЕНИЕ (F1 t38): в СПИСКЕ её нет вовсе; ниже она
            // стоит отдельной строкой-действием иной формы, а в счёте восьми умений не участвует.
            if (line.What == PanelStrings.EnvSkillsProbe)
            {
                probeLine = line;
                continue;
            }

            var ok = line.State == Settings.EnvLineState.Ok;

            total++;
            if (ok) confirmed++;

            var tone = line.State switch
            {
                Settings.EnvLineState.Ok => TrayTone.Good,
                Settings.EnvLineState.Error => TrayTone.Bad,
                Settings.EnvLineState.Warning => TrayTone.Warning,
                _ => TrayTone.Neutral,
            };

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("16,240,16,*,16,Auto"),
                Margin = new Thickness(0, 4),
            };

            var dot = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                VerticalAlignment = VerticalAlignment.Center,
            };

            PanelLook.Tone(dot, tone);

            var name = new TextBlock { Text = line.What, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            var how = new TextBlock { Text = line.Detail, Classes = { "rowHint" }, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            var word = new TextBlock { Text = line.Word, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

            PanelLook.Tone(word, tone);

            Grid.SetColumn(dot, 0);
            Grid.SetColumn(name, 1);
            Grid.SetColumn(how, 3);
            Grid.SetColumn(word, 5);

            row.Children.Add(dot);
            row.Children.Add(name);
            row.Children.Add(how);
            row.Children.Add(word);

            SkillsPanel.Children.Add(new Border { Classes = { "envRow" }, Child = row });
        }

        SkillsTotalText.Text = string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            PanelStrings.SettingsSkillsTotalFormat,
            confirmed,
            total);

        // ЖИВАЯ ПРОБА — ОТДЕЛЬНАЯ СТРОКА-ДЕЙСТВИЕ (F1 t38), сразу под итогом и ВНЕ SkillsPanel.
        // Форма другая (hint, а не envRow): она читается как действие над списком, не как умение.
        if (probeLine is { } probe && SkillsPanel.Parent is Panel host)
        {
            var probeTone = probe.State switch
            {
                Settings.EnvLineState.Ok => TrayTone.Good,
                Settings.EnvLineState.Error => TrayTone.Bad,
                Settings.EnvLineState.Warning => TrayTone.Warning,
                _ => TrayTone.Neutral,
            };

            // ТРИ TextBlock, А НЕ ОДНА СКЛЕЕННАЯ СТРОКА: слово вердикта живёт отдельным блоком
            // (его проверяет раздел), «как проверено» — отдельным, и всё вместе — своя форма (hint).
            var probeRow = new WrapPanel { Orientation = Orientation.Horizontal };

            var probeName = new TextBlock
            {
                Text = probe.What + ": ",
                TextWrapping = TextWrapping.Wrap,
                Classes = { "hint" },
            };

            probeRow.Children.Add(probeName);

            if (probe.Detail.Length > 0)
            {
                probeRow.Children.Add(new TextBlock
                {
                    Text = probe.Detail + " · ",
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { "hint" },
                });
            }

            var probeWord = new TextBlock { Text = probe.Word, TextWrapping = TextWrapping.Wrap };

            PanelLook.Tone(probeWord, probeTone);

            probeRow.Children.Add(probeWord);

            _skillsProbeLine = new Border { Child = probeRow, Margin = new Thickness(0, 8, 0, 0) };

            var probeAt = host.Children.IndexOf(SkillsTotalText);

            if (probeAt >= 0) host.Children.Insert(probeAt + 1, _skillsProbeLine);
            else host.Children.Add(_skillsProbeLine);
        }

        // ЗАНЯТОСТЬ — ОТ ПРОБЫ, А НЕ ОТ ТАЙМЕРА: пока проба идёт, кнопка погашена и говорит это.
        var running = _settings.SkillsRunning;

        SkillsCheckButton.IsEnabled = !running;
        SkillsCheckButton.Content = running ? PanelStrings.SettingsSkillsRunning : PanelStrings.SettingsSkillsCheckButton;

        var measured = _settings.SkillsMeasuredAt();

        SkillsResultText.Text = measured is { } at
            ? string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.SettingsSkillsResultFormat,
                Pricing.PricingDecisions.CheckedText(at.ToString("O", System.Globalization.CultureInfo.InvariantCulture)))
            : PanelStrings.SettingsSkillsNoDoor;
    }

    private void CheckSkillsNow()
    {
        if (_settings is null) return;

        if (!_settings.CheckSkills())
        {
            StatusText.Text = PanelStrings.SettingsSkillsNoDoor;
            return;
        }

        // Занятость ставится СРАЗУ и снимается, когда проба скажет «кончилась» (её Changed).
        RenderSkills();
    }

    /// <summary>
    /// «ПРОВЕРИТЬ ОКРУЖЕНИЕ» — ОПЕРАЦИЯ, А НЕ ПЕРЕРИСОВКА (t46). Чтение диска, netsh и версий идёт
    /// в стороне от нитки окна; кнопка гаснет вместе с операцией, а итог — время проверки, а не
    /// «нарисовалось».
    /// </summary>
    private void CheckEnvironmentNow()
    {
        if (_settings is null || _envBusy) return;

        var settings = _settings;

        _envBusy = true;
        CheckEnvironmentButton.IsEnabled = false;
        CheckEnvironmentButton.Content = PanelStrings.SettingsEnvRunning;

        System.Threading.Tasks.Task.Run(() => settings.EnvironmentInfo())
            .ContinueWith(task => OnUi(() =>
            {
                _envBusy = false;
                CheckEnvironmentButton.IsEnabled = true;
                CheckEnvironmentButton.Content = PanelStrings.SettingsCheckEnvironment;

                RenderEnvironment();

                ServerEnvResultText.Text = task.IsCompletedSuccessfully
                    ? string.Format(
                        System.Globalization.CultureInfo.CurrentCulture,
                        PanelStrings.SettingsEnvCheckedFormat,
                        DateTimeOffset.Now.ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture))
                    : PanelStrings.SettingsSkillsNoDoor;

                ServerEnvResultText.IsVisible = true;
            }));
    }

    /// <summary>Щелчок «Открыть папку» в строке отчёта: удача — пустая строка состояния, отказ — словами.</summary>
    private void OpenReportFolder(string folder)
    {
        if (_settings is null) return;

        StatusText.Text = _settings.OpenFolder(folder, out var error) ? string.Empty : error;
    }

    private void RenderAutostart()
    {
        _updatingAutostart = true;

        AutostartCheck.Content = _autostartModel.CheckText;
        AutostartCheck.IsChecked = _autostartModel.Enabled;
        AutostartCheck.IsEnabled = _autostartModel.CanToggle;
        // S1: под автозапуском — одна галочка без подписи-пояснения (DEF-236); причина
        // отключённой галочки живёт подсказкой, а не второй строкой.
        PanelToolTip.Set(AutostartCheck, _autostartModel.NoteText);
        // Строка остаётся в дереве (её читают проверки кадра и S1-строки), но в S1 не показывается:
        // под галочкой нет второй строки — причина живёт подсказкой.
        AutostartNoteText.Text = _autostartModel.NoteText;

        _updatingAutostart = false;
    }

    private void OnAutostartToggled(object? sender, RoutedEventArgs e)
    {
        // Подстановка состояния сама поднимает это событие: без предохранителя панель записала бы
        // в реестр то, что только что прочитала (та же грабля, что была в главном окне).
        if (_updatingAutostart || _autostart is null) return;

        // Меняет запись МОДЕЛЬ, а не окно: она же помнит отказ и показывает его подписью под
        // галочкой. Окно только рисует NoteText — иначе отказ видел бы один журнал,
        // а человек у галочки не увидел бы ничего.
        _autostartModel.Set(AutostartCheck.IsChecked == true);
        RenderAutostart();
    }

    /// <summary>
    /// ДАТЬ ОКНУ ДВЕРЬ БЛОКА ДВИЖКА (её даёт `App`); без неё окно честно говорит, что обновлять нечем.
    /// </summary>
    public void AttachEngineUpdate(IEngineUpdateSection engineUpdate)
    {
        _engineUpdate = engineUpdate;
        RefreshEngineBlock();
    }

    /// <summary>
    /// ДАТЬ ОКНУ ДВЕРЬ ВОПРОСА (проверки подставляют свой ответ; у человека вопрос задаёт
    /// <see cref="ConfirmEngineWindow"/>). Отдельной дверью — потому что «спрашивать ВСЕГДА» это
    /// утверждение о ПУТИ, и его надо уметь проверить, не открывая окно.
    /// </summary>
    public void AttachEngineAsk(Func<PanelQuestion, Task<bool>> ask) => _engineAsk = ask;

    /// <summary>СПРОСИТЬ ЧЕЛОВЕКА: своё окно подтверждения или подставной ответ проверки.</summary>
    /// <summary>ЧТО ВЕРНУЛ ВОПРОС: ответ, сделала ли работу сама окно и не отказала ли она.</summary>
    private readonly record struct EngineAskOutcome(bool Confirmed, bool Ran, bool Failed, string Answer);

    /// <summary>
    /// СПРОСИТЬ ЧЕЛОВЕКА: своё окно подтверждения или подставной ответ проверки.
    ///
    /// ⚠️ С I7 ОКНО ДЕРЖИТ И РАБОТУ: человек ответил «да» — окно показывает ход и ошибку,
    /// и операция не запускается второй раз в настройках. При подставном ответе (проверки)
    /// окна нет, и работу ведёт вызывающий — прежний путь `Task.Run(door.Run)`.
    /// </summary>
    private async Task<EngineAskOutcome> AskEngine(PanelQuestion question, Func<string>? operation = null)
    {
        if (_engineAsk is not null) return new(await _engineAsk(question), false, false, string.Empty);

        var window = new ConfirmEngineWindow();
        window.Attach(question);

        if (operation is not null) window.AttachOperation(operation, () => _engineUpdate?.LastRunFailed ?? false);

        var confirmed = await window.ShowDialog<bool>(this);

        return new(confirmed, operation is not null, window.State == ConfirmEngineState.Error, window.ResultAnswer);
    }

    /// <summary>
    /// ПОКАЗАТЬ ДВЕ СТРОКИ: рекомендуемую (проверенную) и свежую — и только если новее.
    ///
    /// ⚠️ Когда обновлять НЕЛЬЗЯ, окно говорит это СЛОВАМИ двери (`RefusalKey`), а не пустыми
    /// строками: у прогона проверки движок не ставится вовсе, и «обновлять некуда: проверенной
    /// версии в подсказках нет» было бы неправдой.
    /// </summary>
    private void RefreshEngineBlock()
    {
        var door = _engineUpdate;

        // ⚠️ СЕРВЕР DSH ПОДНЯТ НЕ ПАНЕЛЬЮ — И ЭТО СКАЗАНО ЗДЕСЬ СЛОВАМИ (решение владельца
        // 13.10.2026, ответ 3). Признак берётся у КАЛИТКИ ТЕЛЕФОНА (`EngineLinked`): дверь событий
        // собирается по ссылке входа, и её отсутствие значит ровно «своей ссылки входа у панели
        // нет» — то есть панель в этот сервер не входит и обновить его не может. Прежде блок
        // в этом положении молчал: человек видел «обновление недоступно» и не знал почему.
        var noOwnServer = _phone is not null && !_phone.PhoneInfo().EngineLinked;

        UpdateEngineNotOwnText.Text = PanelStrings.EngineUpdateNoOwnServer;
        UpdateEngineNotOwnText.IsVisible = noOwnServer;

        // ОТКАТ ЖИВЁТ ОТДЕЛЬНО ОТ ОБНОВЛЕНИЯ: вернуться к прежней версии можно и тогда, когда
        // обновлять нечем (подсказок нет), — это разные вопросы, и путать их нельзя.
        EngineRollbackButton.IsVisible = door is not null && door.RollbackAvailable;
        EngineRollbackButton.IsEnabled = !_engineBusy;
        EngineRollbackButton.Content = door is not null && door.RollbackTarget.Length > 0
            ? string.Format(
                System.Globalization.CultureInfo.CurrentCulture, PanelStrings.EngineRollbackButtonFormat, door.RollbackTarget)
            : PanelStrings.EngineRollbackButtonFormat;

        // ВЫЖИМКА И ССЫЛКА — от той же двери и независимо от того, есть ли чем обновлять: заметки
        // про версию и место, где человек посмотрит подробности, нужны и когда кнопка молчит.
        RenderEngineNotes(door?.Notes);
        RenderEngineReleases(door?.ReleasesAddress);

        // СВОЯ ВЕРСИЯ — ПЕРВОЙ СТРОКОЙ, всегда, когда дверь отвечает (решение владельца 14.10.2026).
        // Прежде её на карточке не было вовсе: человек видел «рекомендуемая 0.1.5-rc.2» и кнопку
        // «Обновить» — в том числе тогда, когда у него стояла ровно эта же версия.
        //
        // ⚠️ СОСТОЯНИЕ СЧИТАЕТСЯ ОДИН РАЗ И ЗДЕСЬ, а не в трёх местах по отдельности: сравнение
        // с рекомендуемой, факт присутствия и подпись кнопки обязаны говорить ОДНО (A5 §7).
        // Факт присутствия приходит от двери отдельно (`EnginePresent`); «сервера нет» и «версию
        // не прочитали» — РАЗНЫЕ состояния, и слитые в строку версии они врут в обе стороны.
        var installed = door?.Installed ?? string.Empty;
        var standing = door is null
            ? EngineVersionStanding.Unknown
            : EngineUpdateDecisions.Standing(installed, door.Recommended, door.EnginePresent);

        EngineRecommendedText.Text = noOwnServer
            ? string.Empty

            // СЕРВЕРА DSH НЕТ ВОВСЕ — свой слот: «не найден», а не «версию прочитать не удалось».
            // Слова не говорят «не установлен»: панель не ставит машине диагноз.
            : standing == EngineVersionStanding.Absent
                ? PanelStrings.EngineOwnVersionAbsent
                : installed.Length > 0
                    ? string.Format(
                        System.Globalization.CultureInfo.CurrentCulture, PanelStrings.EngineOwnVersionFormat, installed)
                    : PanelStrings.EngineOwnVersionUnknown;

        // Свежая версия и кнопка главного действия решаются НИЖЕ, по состоянию: у отказа и у
        // «обновлять нечего» их быть не должно, а забытая видимость кнопки — это и есть дефект
        // «предлагает обновить на то же самое». Поэтому гасим ЗДЕСЬ, до всех веток.
        EngineFreshLineText.Text = string.Empty;
        EngineUpdateButton.IsVisible = false;

        // A-9/S01: СВОЙ СЕРВЕР ПОВРЕЖДЁН — карточка предлагает РЕМОНТ той же версии,
        // а не обновление: «обновить» здесь было бы ложью. Признак — сверка состава на старте.
        if (door?.Unhealthy == true)
        {
            EngineFreshText.Text = string.Empty;
            EngineFreshLineText.Text = string.Empty;
            EngineHintText.Text = string.Empty;
            EngineInstallFreshButton.IsVisible = false;
            EngineNotesShowAllButton.IsVisible = false;
            ShowEngineNotes(false);
            // ⚠️ РЕМОНТА ЗДЕСЬ НЕТ (t46): он переехал в раздел «Сервер» и появляется ТОЛЬКО в BROKEN.
            // Здесь остаётся ответ словами и путь к нему — иначе на одном экране стояли бы два
            // места ремонта, и человек не знал бы, какое из них настоящее.
            EngineStatusText.Text = door.HealthText.Length > 0 ? door.HealthText : PanelStrings.SrvEngineUncheckableNote;
            EngineUpdateButton.IsVisible = false;
            return;
        }

        if (noOwnServer)
        {
            // ОБНОВЛЯТЬ НЕЧЕМ: панель в этот сервер не входит. Кнопки гасим, а причину и путь
            // («в разделе „Сервер“») называет строка выше — она и есть ответ человеку.
            EngineFreshText.Text = string.Empty;
            EngineHintText.Text = string.Empty;
            EngineInstallFreshButton.IsVisible = false;
            EngineUpdateButton.IsEnabled = false;
            EngineStatusText.Text = string.Empty;
            EngineNotesShowAllButton.IsVisible = false;
            ShowEngineNotes(false);
            return;
        }

        EngineNotesShowAllButton.IsVisible = true;

        if (door is null || !door.Available)
        {
            EngineFreshText.Text = door is null || door.RefusalKey.Length == 0
                ? PanelStrings.EngineUpdateNoRecommended
                : EngineInstallPhrases.UpdateRefusal(door.RefusalKey);
            EngineInstallFreshButton.IsVisible = false;
            EngineUpdateButton.IsEnabled = false;

            // ОБНОВЛЯТЬ НЕЧЕМ — и подсказки про кнопки нет: она звала бы кнопку, которой на экране
            // нет (тот же класс, что находка F-1). Слова о причине уже сказаны строкой выше.
            EngineHintText.Text = string.Empty;
            EngineStatusText.Text = string.Empty;
            return;
        }

        // ЧТО СКАЗАТЬ ПРО ОБНОВЛЕНИЕ — из сравнения СВОЕЙ версии с рекомендуемой. Три состояния,
        // и «обновлять нечего» — одно из них, а не молчание карточки. Состояние посчитано ВЫШЕ
        // и один раз (вместе с фактом присутствия): второй расчёт рядом разошёлся бы с первым.
        var culture = System.Globalization.CultureInfo.CurrentCulture;

        EngineFreshText.Text = standing switch
        {
            EngineVersionStanding.Same => PanelStrings.EngineUpdateSameLine,

            // СВОЯ НОВЕЕ — панель свою версию не понижает (решение владельца 14.10.2026):
            // понижение это его решение, а не щелчок панели, и кнопки здесь нет.
            EngineVersionStanding.Newer => string.Format(
                culture, PanelStrings.EngineUpdateNewerFormat, installed, door.Recommended),

            // Версию не прочитали — говорим рекомендацию. Главной кнопки в этом состоянии нет
            // (она видна только в Older/Absent — `MainActionVisible`), поэтому нет и подсказки о ней.
            // Сравнивать не с чем, и это названо первой строкой.
            _ => string.Format(culture, PanelStrings.EngineUpdateRecommendedFormat, door.Recommended),
        };

        // КНОПКА ГЛАВНОГО ДЕЙСТВИЯ — РОВНО ДВА СОСТОЯНИЯ, и оба ведут к УСТАНОВКЕ ПРОВЕРЕННОЙ
        // версии (действие одно — `RunEngineUpdate(freshWanted: false)`):
        //   * «стоит старше»    — «Обновить»;
        //   * «сервера нет»     — «Установить» (A5 §7): обновлять нечего, и подпись обязана
        //                          называть то, что произойдёт. Это и есть выход из тупика:
        //                          прежде в этом состоянии не было НИ ОДНОЙ кнопки.
        // Ни «то же самое», ни «своя новее» кнопки не получают: первое — обновлять нечего,
        // второе — понижение, а его панель не делает. Правило видимости ОДНО (`MainActionVisible`):
        // им же пользуется подсказка, чтобы не звать скрытую кнопку (DEF-341, F-1).
        var installAction = MainActionVisible(standing);

        EngineUpdateButton.IsVisible = installAction;
        EngineUpdateButton.IsEnabled = !_engineBusy;
        EngineUpdateButton.Content = standing == EngineVersionStanding.Absent
            ? PanelStrings.EngineInstallButton
            : PanelStrings.EngineUpdateButton;

        // ПОДСКАЗКА КАРТОЧКИ — ПО СОСТОЯНИЮ (находка F-1). Прежде она собиралась БЕЗУСЛОВНО и звала
        // кнопку «Обновить», а в состоянии «сервера нет» кнопка подписана «Установить» — подсказка
        // начинала врать ровно в том состоянии, ради которого делалась установка. И вторая половина
        // подсказки (про непроверенную версию) видна только вместе со СВОЕЙ кнопкой.
        PanelToolTip.Set(
            EngineUpdateButton,
            standing == EngineVersionStanding.Absent
                ? PanelStrings.TipEngineInstallButton
                : PanelStrings.TipEngineUpdateButton);

        // ⚠️ СВЕЖАЯ БЕЗ ЗАМКА: строку показываем, а КНОПКИ НЕТ. Панель ставит движок только по замку,
        // и кнопка, которая всегда отказывает, — ловушка; причина сказана словами в самой строке.
        //
        // ⚠️ И В СОСТОЯНИИ «СЕРВЕРА DSH НЕТ» ЕЁ НЕТ ВОВСЕ (A5 §7): у незнакомца на чистой машине
        // выбор «поставить непроверенную» — вредный совет, а не забота; проверенная версия у него
        // единственная дверь. Заодно это держит подсказку честной: она рассказывает только о том,
        // что человек видит.
        // ⚠️ И СРАВНЕНИЕ СО СТОЯЩЕЙ (находка F-1, слово владельца 20.10.2026). Прежнее правило
        // смотрело только на рекомендованную версию — и на скрине владельца кнопка «Поставить
        // непроверенную…» была видна и «что-то делала», хотя ставить было нечего: стояла 0.2.1-rc.2,
        // свежая в реестре — ТА ЖЕ 0.2.1-rc.2, рекомендованная — 0.1.5-rc.2. Теперь свежая обязана
        // быть новее И рекомендуемой, И стоящей: первая половина — готовый ответ двери, вторая —
        // правило панели (`EngineUpdateDecisions.FreshWorthShowing`). Стоящая не прочитана — «новее»
        // не доказано, и кнопки нет (главная кнопка при этом остаётся).
        var freshVisible = standing != EngineVersionStanding.Absent
                           && door.FreshInstallable
                           && EngineUpdateDecisions.FreshWorthShowing(door.FreshIsNewer, installed, door.Fresh);

        EngineFreshLineText.Text = door.FreshIsNewer
            ? string.Format(
                culture,
                door.FreshInstallable ? PanelStrings.EngineUpdateFreshLineFormat : PanelStrings.EngineUpdateFreshNoLockFormat,
                door.Fresh)
            : string.Empty;

        EngineInstallFreshButton.IsVisible = freshVisible;
        EngineInstallFreshButton.IsEnabled = !_engineBusy;
        EngineInstallFreshButton.Content = PanelStrings.EngineUpdateFreshButton;

        // ПОДСКАЗКА КАРТОЧКИ — ПО СОСТОЯНИЮ (находка F-1). Прежде она собиралась БЕЗУСЛОВНО и звала
        // кнопку «Обновить», а в состоянии «сервера нет» кнопка подписана «Установить» — подсказка
        // начинала врать ровно в том состоянии, ради которого делалась установка. И вторая половина
        // подсказки (про непроверенную версию) видна только вместе со СВОЕЙ кнопкой.
        EngineHintText.Text = EngineHintParts(standing, freshVisible);

        EngineStatusText.Text = string.Empty;
    }

    /// <summary>
    /// ПОДСКАЗКА КАРТОЧКИ ДВИЖКА — ПО СОСТОЯНИЮ, ОДНИМ МЕСТОМ (находка F-1, DEF-341).
    ///
    /// Правило простое и названное: подсказка говорит про ТЕ кнопки, которые человек видит.
    /// Главная кнопка карточки видна ровно в двух состояниях — «стоит старше» («Обновить») и
    /// «сервера DSH нет» («Установить»); в «то же», «новее» и «версию не прочитали» её нет
    /// (<see cref="MainActionVisible"/>), поэтому и подсказки о ней нет. Вторая половина
    /// (про непроверенную версию) — только когда её кнопка действительно видима.
    ///
    /// ⚠️ Отдельным членом, а не строкой в отрисовке: иначе проверке до правила не дотянуться —
    /// окно на проверках собирается без двери движка, и «подсказка совпадает с подписью» нечем измерить.
    /// </summary>
    internal static string EngineHintParts(EngineVersionStanding standing, bool freshButtonVisible) =>
        EngineHintParts(standing, freshButtonVisible, key => Loc.T(key));

    /// <summary>
    /// ТА ЖЕ ПОДСКАЗКА, НО СЛОВА — СНАРУЖИ (для проверки всех трёх языков без смены языка прогона):
    /// ключ выбирается по состоянию, а текст берёт переданная дверь (<c>Loc.T</c> в окне, <c>Loc.TIn</c>
    /// в проверках). Так проверка видит не только ключи, но и то, какие именно кнопки названы словами.
    /// </summary>
    internal static string EngineHintParts(EngineVersionStanding standing, bool freshButtonVisible, Func<string, string> text)
    {
        var main = !MainActionVisible(standing)
            ? string.Empty
            : standing == EngineVersionStanding.Absent
                ? text(nameof(PanelStrings.EngineInstallHint))
                : text(nameof(PanelStrings.EngineUpdateMainHint));

        // ⚠️ ДВЕ ФРАЗЫ — ДВЕ СТРОКИ (находка F-1, слово владельца 20.10.2026). Прежде они
        // склеивались ПРОБЕЛОМ, и на карточке получалось «…панель проверила сама непроверенная
        // версия ставится только этой кнопкой…» — две мысли в одном предложении. Вторая строка
        // видна ТОЛЬКО вместе со своей кнопкой: правило F-1 действует и здесь.
        if (!freshButtonVisible) return main;

        var fresh = text(nameof(PanelStrings.EngineUpdateFreshHint));
        return main.Length > 0
            ? main + System.Environment.NewLine + fresh
            : fresh;
    }

    /// <summary>
    /// ВИДНА ЛИ ГЛАВНАЯ КНОПКА КАРТОЧКИ — ОДНО РЕШЕНИЕ НА ДВОИХ: им ставится видимость кнопки
    /// в отрисовке и им же подсказка решает, звать ли её (DEF-341, F-1). Кнопка есть ровно в двух
    /// состояниях: «стоит старше» — «Обновить», «сервера DSH нет» — «Установить».
    /// </summary>
    internal static bool MainActionVisible(EngineVersionStanding standing) =>
        standing is EngineVersionStanding.Older or EngineVersionStanding.Absent;

    /// <summary>
    /// ПОКАЗАТЬ ВЫЖИМКУ ПРО ВЕРСИИ: заметки и беды из файла подсказок — строками в СВОЁМ поле.
    /// Пусто — говорим словами, что заметок нет: пустое поле человек прочитал бы как «всё хорошо».
    /// </summary>
    private void RenderEngineNotes(IReadOnlyList<string>? notes)
    {
        EngineNotesPanel.Children.Clear();

        var lines = notes ?? Array.Empty<string>();

        // ⚠️ Свёрнутая карточка ОСТАЁТСЯ свёрнутой: отрисовка сама видимость НЕ включает (иначе
        // первая же перерисовка раскрыла бы выжимку обратно и выдавила кнопки вниз).
        ShowEngineNotes(EngineNotesTitleText.IsVisible);

        foreach (var line in lines)
            EngineNotesPanel.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap });
    }

    /// <summary>
    /// ПОКАЗАТЬ ССЫЛКУ НА ВЫПУСКИ ДВИЖКА. Пустой адрес — ссылки нет вовсе: «ссылка в никуда» хуже
    /// её отсутствия. Открывает её <see cref="OpenEngineReleases"/> — и только по щелчку человека.
    /// </summary>
    private void RenderEngineReleases(string? address)
    {
        EngineReleasesButton.IsVisible = ProductLinks.ShouldShow(address);
    }

    /// <summary>
    /// ОТКРЫТЬ СТРАНИЦУ ВЫПУСКОВ ДВИЖКА В БРАУЗЕРЕ — **только по щелчку человека**, тем же путём,
    /// что страница выпусков панели: панель сама по этому адресу не ходит и ничего туда не шлёт.
    /// Неудача открытия говорится словами в строке состояния блока, а не молчанием.
    /// </summary>
    public void OpenEngineReleases()
    {
        var address = _engineUpdate?.ReleasesAddress;

        if (!ProductLinks.ShouldShow(address)) return;

        var error = (_engineBrowse ?? ProductLinks.Open)(address!);

        if (error.Length > 0) EngineStatusText.Text = error;
    }

    /// <summary>
    /// ДАТЬ ОКНУ ДВЕРЬ БРАУЗЕРА (проверки подставляют свой ответ: настоящий щелчок открыл бы браузер
    /// у человека). Отдельной дверью — потому что «открывается ТОЛЬКО по щелчку» это утверждение
    /// о пути, и его надо уметь проверить, не открывая ничего.
    /// </summary>
    public void AttachEngineBrowse(Func<string, string> browse) => _engineBrowse = browse;

    /// <summary>
    /// НАЖАТИЕ. Порядок один и тот же у обеих кнопок, и он — исполнение решений владельца:
    /// 1. **спросить ВСЕГДА** (<see cref="ConfirmEngineWindow"/>) — признака «идёт работа» у панели
    ///    нет, поэтому спрашиваем перед каждой подменой версии;
    /// 2. **работать в стороне от нитки окна**: установка и проба занимают минуты, и замершее окно
    ///    «не отвечает» — это худший вид поломки (правило шва: правда о работе видна на живом пути);
    /// 3. у отдельной кнопки непроверенной версии **сначала подтверждение словами** (разово,
    ///    без галочек и «запомнить»).
    /// </summary>
    private async void RunEngineUpdate(bool freshWanted)
    {
        var door = _engineUpdate;

        // СОСТОЯНИЕ «ПОВРЕЖДЁН» — ЭТО РЕМОНТ, А НЕ ОБНОВЛЕНИЕ (S01): та же кнопка, другое действие.
        if (door?.Unhealthy == true)
        {
            await RunEngineRepair(door);
            return;
        }

        if (door is null || !door.Available)
        {
            EngineStatusText.Text = door is null || door.RefusalKey.Length == 0
                ? PanelStrings.EngineUpdateNoRecommended
                : EngineInstallPhrases.UpdateRefusal(door.RefusalKey);
            return;
        }

        if (_engineBusy) return;

        if (freshWanted && !_engineFreshConfirmed)
        {
            EngineStatusText.Text = string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.EngineUpdateFreshWarningFormat, door.Fresh);
            EngineInstallFreshButton.Content = PanelStrings.EngineUpdateFreshConfirmButton;
            _engineFreshConfirmed = true;
            return;
        }

        // (1) СПРОСИТЬ ВСЕГДА: без ответа «да» не начинается ничего. Вопрос собирает ДВЕРЬ — она
        // знает, какая версия будет поставлена (`UpdateQuestionFor`) и что станется с журналом
        // сессий (блок C: формат v4 и молчаливый откат). Пока окно собирало вопрос САМО, подменяя
        // текст свежей версией, всё, что дверь добавляла к вопросу, до человека не доходило —
        // у отдельной кнопки терялось предупреждение о журнале (находка блока C).
        var question = door.UpdateQuestionFor(freshWanted);

        var outcome = await AskEngine(question, () => door.Run(freshWanted));

        if (!outcome.Confirmed)
        {
            _engineFreshConfirmed = false;
            EngineInstallFreshButton.Content = PanelStrings.EngineUpdateFreshButton;
            EngineStatusText.Text = outcome.Failed ? outcome.Answer : PanelStrings.EngineUpdateAskCancelled;
            return;
        }

        // ОПЕРАЦИЯ УЖЕ СДЕЛАНА ОКНОМ (I7): второй раз её не запускаем — только показываем итог.
        if (outcome.Ran)
        {
            _engineFreshConfirmed = false;
            EngineInstallFreshButton.Content = PanelStrings.EngineUpdateFreshButton;
            RefreshEngineBlock();
            EngineStatusText.Text = outcome.Answer;
            return;
        }

        // (2) Работа — в стороне: окно остаётся живым и говорит, что идёт и почему это не мгновение.
        _engineBusy = true;
        EngineUpdateButton.IsEnabled = false;
        EngineInstallFreshButton.IsEnabled = false;
        EngineStatusText.Text = PanelStrings.EngineUpdateWorking;

        string answer;

        try
        {
            answer = await System.Threading.Tasks.Task.Run(() => door.Run(freshWanted));
        }
        catch (Exception error)
        {
            // Путь обновления исключений не бросает (беда — это ответ), но окно не имеет права
            // замолчать: человек должен увидеть, что работа не сделана.
            answer = error.GetType().Name + ": " + error.Message;
        }

        _engineBusy = false;
        _engineFreshConfirmed = false;
        EngineInstallFreshButton.Content = PanelStrings.EngineUpdateFreshButton;

        RefreshEngineBlock();

        // ⚠️ Строку ответа ставим ПОСЛЕ перерисовки блока: перерисовка чистит строку состояния.
        EngineStatusText.Text = answer;
    }

    /// <summary>
    /// ОТКАТ ПО КНОПКЕ (этап E3.3): тот же порядок, что у обновления — **спросить ВСЕГДА** и работать
    /// в стороне от нитки окна. Вопрос здесь другой и он — суть отката: **сколько сессий прежний
    /// сервер DSH не увидит**. Число даёт дверь (`EngineJournalFuse`, снимает с диска), а не окно:
    /// замер `l2` показал, что движок об этом молчит (197 → 196 без поля и без слова), поэтому
    /// предупредить может только панель.
    /// </summary>
    private async void RunEngineRollback()
    {
        var door = _engineUpdate;

        if (door is null || _engineBusy) return;

        if (!door.RollbackAvailable)
        {
            EngineStatusText.Text = door.RollbackQuestion.Text;
            return;
        }

        var outcome = await AskEngine(door.RollbackQuestion, () => door.Rollback());

        if (!outcome.Confirmed)
        {
            EngineStatusText.Text = outcome.Failed ? outcome.Answer : PanelStrings.EngineUpdateAskCancelled;
            return;
        }

        // ОПЕРАЦИЯ УЖЕ СДЕЛАНА ОКНОМ (I7): второй раз её не запускаем — только показываем итог.
        if (outcome.Ran)
        {
            RefreshEngineBlock();
            EngineStatusText.Text = outcome.Answer;
            return;
        }

        _engineBusy = true;
        EngineUpdateButton.IsEnabled = false;
        EngineInstallFreshButton.IsEnabled = false;
        EngineRollbackButton.IsEnabled = false;
        EngineStatusText.Text = PanelStrings.EngineUpdateWorking;

        string answer;

        try
        {
            answer = await System.Threading.Tasks.Task.Run(() => door.Rollback());
        }
        catch (Exception error)
        {
            answer = error.GetType().Name + ": " + error.Message;
        }

        _engineBusy = false;

        RefreshEngineBlock();

        EngineStatusText.Text = answer;
    }

    /// <summary>
    /// РЕМОНТ ТОЙ ЖЕ ВЕРСИИ (S01): та же дверь, что у старта (`EngineHealth.Repair`).
    /// Работа — в стороне от нитки окна, как у обновления: установка занимает минуты.
    /// </summary>
    private async System.Threading.Tasks.Task RunEngineRepair(IEngineUpdateSection? door)
    {
        if (door is null || _engineBusy) return;

        _engineBusy = true;
        EngineUpdateButton.IsEnabled = false;
        EngineStatusText.Text = PanelStrings.EngineUpdateWorking;

        string answer;

        try
        {
            answer = await System.Threading.Tasks.Task.Run(() => door.Repair());
        }
        catch (Exception error)
        {
            answer = error.GetType().Name + ": " + error.Message;
        }

        _engineBusy = false;

        RefreshEngineBlock();

        // Строку ответа — ПОСЛЕ перерисовки: она чистит строку состояния (то же, что у обновления).
        EngineStatusText.Text = answer;
    }
}
