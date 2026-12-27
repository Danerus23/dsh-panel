using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using DshPanel.Agents;
using DshPanel.Balance;
using DshPanel.Backup;
using DshPanel.Isolation;
using DshPanel.Localization;
using DshPanel.Server;
using DshPanel.Settings;
using DshPanel.Peak;
using DshPanel.Shell;

namespace DshPanel.Views;

/// <summary>
/// Окно панели — УТВЕРЖДЁННЫЙ МАКЕТ T3 (`_team\redesign\main\`, стиль A, слово владельца
/// 23.11.2026): ВЕРДИКТ → ТРИ ПЛИТКИ ФАКТОВ → ПЛИТКА ПИКОВ → НАЙДЕННЫЙ СЕРВЕР → ПОЛОСА ДВЕРЕЙ.
///
/// **Вид.** Сверху — карточка вердикта: точка состояния, слово (24), объяснение и ДВА слота
/// действий справа (главное действие состояния и «Перезапустить»). Под ней три равные плитки —
/// адрес, журнал, баланс, — и широкая плитка Пиков со шкалой суток и дверью в своё окно.
/// Внизу — полоса дверей: копии и настройки. Каждый факт показан ПАРОЙ «подпись — значение»
/// (макет, круг 4: «плитка = структурный факт, не проза»).
///
/// **Слова.** Все подписи — из словаря (`Shell\PanelStrings` → `Localization\ru.json`); в разметке
/// и в коде ни одной литеральной строки. Слово «движок» в видимом тексте не встречается: только
/// «сервер DSH».
///
/// **Чего окно не делает.** Не решает само: тексты, доступность и тон берутся у
/// <see cref="ServerPanelModel"/>, <see cref="BalanceRows"/> и чистых решений. Единственное
/// решение, живущее здесь, — спросить подтверждение перед остановкой встроенного сервера, и его
/// велит предикат модели. Размер и положение окна окно тоже не читает: это дело связки.
///
/// **Работа с сервером идёт в фоне** (первый запуск — до минуты, разведка читает чужие командные
/// строки): синхронный вызов заморозил бы окно, и человек решил бы, что панель повисла.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// Сколько панель ждёт ответа сервера, нажав «Запустить». Столько же, сколько самотест:
    /// первый запуск в чистом профиле достраивается около минуты, и обрывать его раньше
    /// означало бы ровно ту ошибку, на которой v1 потеряла 11 прогонов.
    /// </summary>
    public static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(240);

    /// <summary>
    /// СРОК ОПЕРАЦИИ «ОСТАНОВИТЬ» (t8): ожидание выхода процесса 20 с плюс ожидание освобождения
    /// порта ещё 20 с — и запас. Меньше ставить нельзя: сторож снял бы ЖИВУЮ остановку и обвинил бы её
    /// в том, что она не идёт.
    /// </summary>
    public static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(45);

    private ServerPanelModel _model = new();
    private DiscoveryResult _discovery = DiscoveryResult.Nothing;

    private IServerControl? _server;
    private IBalanceControl? _balance;
    private ISettingsControl? _agentSettings;
    private DispatcherTimer? _timer;
    private bool _busy;
    private bool _refreshing;
    private bool _updatingAgent;
    private string _busyText = string.Empty;

    /// <summary>
    /// СТОРОЖ «ОБНОВИТЬ БАЛАНС» (t45). Ставится ДО вызова операции и снимается, когда операция
    /// сама сказала «свободна» (<see cref="IBalanceControl.Busy"/> = false в событии
    /// <see cref="IBalanceControl.Changed"/>). Пока он стоит, второй щелчок не зовёт операцию —
    /// и не потому, что кнопка серая: серую кнопку можно нажать с клавиатуры, а RaiseEvent —
    /// и вовсе в обход доступности.
    /// </summary>
    private bool _balanceRefreshRequested;

    /// <summary>
    /// Набор портов найденных серверов, для которого уже собраны кнопки в списке. Нужен, чтобы
    /// не пересобирать их каждую секунду: осмотр идёт раз в секунду, а пересборка съедала бы фокус.
    /// </summary>
    private string _renderedFoundPorts = string.Empty;

    /// <summary>
    /// СВОЯ нитка интерфейса, взятая при постройке окна. Спрашивать её заново в каждом ответе
    /// из фона НЕЛЬЗЯ: память общей двери (`Shell\UiThread`) одна на процесс, и её очищает
    /// проверка «нитки нет вовсе» (`UiThreadTests.ForgetForTests`), идущая параллельно с окнами.
    /// Тогда ответ терялся, а занятость оставалась навсегда.
    /// </summary>
    private readonly Dispatcher _ui;

    /// <summary>
    /// ШКАЛА СУТОК ПЛИТКИ ПИКОВ: полоса дня, окна пика и маркер «сейчас». Рисуется своим органом
    /// (<see cref="PeakDayBar"/>), потому что это графика, а не текст: у неё нет ни слов, ни
    /// переносов, и собрать её из Border’ов значило бы пересчитывать доли на каждом такте.
    /// </summary>
    private readonly PeakDayBar _dayBar = new();

    // ---- НАЙДЕННЫЙ СЕРВЕР: карточка предложения. Органы собираются кодом (как и всё
    // содержимое плиток): в макете у предложения своё содержимое и свои слова.
    internal readonly TextBlock FoundServerText =
        // ⚠️ СТРОКА НАЙДЕННОГО СЕРВЕРА — НЕ ДЛИННЕЕ ТРЁХ СТРОК (`MaxLines`). Карточка предложения
        // самая высокая в окне, и без потолка она выталкивала полосу дверей за нижний край
        // (замер: содержимое 732 против окна 716). Найденный сервер в трёх строках сказан
        // целиком; чего не влезло — то в журнале и в «Пиках».
        new()
        {
            Name = "FoundServerText",
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeight.SemiBold,
            MaxLines = 3,
        };

    internal readonly TextBlock AdoptNoteText =
        // ⚠️ ПОЯСНЕНИЕ — НЕ ДЛИННЕЕ ДВУХ СТРОК: карточка находки самая высокая в окне,
        // и третья строка пояснения выталкивала нижнюю полосу за край (замер: содержимое
        // выходило за окно 716).
        new() { Name = "AdoptNoteText", TextWrapping = TextWrapping.Wrap, MaxLines = 2 };
    internal readonly StackPanel FoundServersList = new() { Name = "FoundServersList", Spacing = 4 };

    /// <summary>Что сейчас в плитке Пиков — для проверок без экрана.</summary>
    internal PeakDayBar DayBar => _dayBar;

    // ---- ОРГАНЫ СТРОК. Имена прежние: их ищут связка (`PanelShell`) и проверки ----------------

    /// <summary>Основной шарик окна (12 точек) — состояние сервера.</summary>
    public Border ServerDot { get; }

    /// <summary>
    /// ЖЁЛТОЕ ВРАЩЕНИЕ НА ВРЕМЯ ЗАПУСКА И ОСТАНОВКИ (R5, `design-itog3.md` §2 п. 6): пока операция
    /// идёт, на месте шарика стоит жёлтая дужка, и она КРУТИТСЯ. Вращается именно дужка, а не
    /// шарик: круг, повёрнутый вокруг центра, не меняется ни на пиксель, и «вращение» было бы
    /// обещанием без движения.
    /// </summary>
    public Control ServerSpinner { get; }

    /// <summary>Поворот дужки — один на окно; его крутит таймер занятости.</summary>
    private readonly RotateTransform _spinnerRotation = new();

    private DispatcherTimer? _spinnerTimer;
    private const double SpinnerStep = 30;

    /// <summary>Поворот САМОГО ЗНАЧКА ОБНОВЛЕНИЯ (t79), а не подмена на дужку.</summary>
    private readonly RotateTransform _balanceRotation = new();
    private Animation? _balanceSpin;
    private CancellationTokenSource? _balanceSpinCancel;
    private bool _balanceSpinning;

    /// <summary>БЕГ ПОЛОСЫ БАЛАНСА (t82): фаза 0→1 за 1,4 с, та же анимация без часов.</summary>
    private Animation? _balanceBarSpin;
    private CancellationTokenSource? _balanceBarSpinCancel;
    private bool _balanceBarBusy;

    /// <summary>
    /// ДУГА У ВЕРДИКТА (t82, решение владельца 05.12.2026; вид утверждён дизайн-приёмкой
    /// 05.12.2026, вариант C): пока идёт ОСТАНОВКА или ПЕРЕЗАПУСК, на месте точки вердикта
    /// стоит вращающаяся дуга 16×16 — 3/4 оборота, один оборот в секунду линейно.
    /// Орган — <see cref="Avalonia.Controls.Shapes.Path"/> СО ШТРИХОМ: толщина 2, круглые
    /// концы и стыки, геометрия `M8 1.5a6.5 6.5 0 1 0 6.5 6.5` (внешний Ø 14,77 на кадре).
    ///
    /// ⚠️ **ПОЧЕМУ ЧАСЫ, А НЕ АНИМАЦИЯ.** Живая панель 05.12.2026: `Animation` на угле этого
    /// органа отрабатывала ~80 мс и замирала (0 → 28,4°), а кадр движения не видел. Настоящая
    /// причина нашлась позже: поток интерфейса запирал замок контроллера на всю операцию
    /// (DEF-253, починено `1e05d3c`), и после починки окно живое. Угол по-прежнему двигает
    /// шаг `DispatcherTimer` (18° каждые 50 мс), а не `Animation`.
    ///
    /// Декоративная: в доступности не участвует (`AccessibilityView.Raw`) — состояние
    /// объявляют слова вердикта.
    /// </summary>
    internal Avalonia.Controls.Shapes.Path VerdictArc { get; }

    /// <summary>Поворот дуги вердикта; угол ведёт ТАЙМЕР, как у жёлтой дужки занятости.</summary>
    private readonly RotateTransform _arcRotation = new();

    /// <summary>Часы дуги: шаг 18° каждые 50 мс (360°/с). Идут только на время операции.</summary>
    private DispatcherTimer? _arcTimer;

    private const double ArcStep = 18;
    private bool _arcSpinning;

    /// <summary>
    /// КНОПКА ПЕРСОНАЛЬНОЙ ЗАНЯТОСТИ: «Остановить» или «Перезапустить». <c>null</c> — общая
    /// занятость (запуск, ремонт, обновление): у неё свой индикатор (`ServerSpinner`), а дуга
    /// вердикта в это время НЕ показывается — она принадлежит только этим двум операциям.
    /// </summary>
    private Button? _personalBusyButton;

    /// <summary>
    /// ПОСЛЕДНИЙ ОТКАЗ ВРАЩЕНИЯ ЗНАЧКА — для проверок и журнала; <c>null</c> — отказов не было.
    /// Заведён по уроку «подавленное решение обязано быть видно»: прежний `_ =` делал
    /// упавшую задачу анимации неотличимой от работающей.
    /// </summary>
    private Exception? _lastSpinFailure;

    public TextBlock ServerStatusText { get; }

    public TextBlock ServerDetailText { get; }

    /// <summary>Предупреждение о запуске на ОБЩЕМ сервере — до щелчка (t33).</summary>
    public TextBlock SharedEngineNoteText { get; }

    /// <summary>«Сервер поднят не панелью» — своё положение, свои слова.</summary>
    public TextBlock NotStartedByPanelText { get; }

    /// <summary>Отказ записи журнала панели — постоянной строкой, а не молчанием.</summary>
    public TextBlock PanelLogFailureText { get; }

    public Button StartServerButton { get; }

    public Button RepairEngineButton { get; }

    public Button RestartServerButton { get; }

    public Button StopServerButton { get; }

    public Button DetachServerButton { get; }

    public Button RecoverOwnServerButton { get; }

    public Button OpenEngineLogButton { get; }

    /// <summary>Кнопка «Взять под управление» в карточке найденного сервера.</summary>
    public Button AdoptServerButton { get; }

    // --- АДРЕС ---
    public Border AddressDot { get; }

    public TextBlock AddressStatusText { get; }

    public TextBlock AddressDetailText { get; }

    /// <summary>Кнопка «Открыть» в плитке «Адрес» — панель DSH в браузере (t74).</summary>
    public Button OpenAddressButton { get; }

    // --- ЖУРНАЛ ---
    public TextBlock LogStatusText { get; }

    /// <summary>Строка «Размер» плитки «Журнал» — значение (число из `LogHousekeeping.Inspect`).</summary>
    public TextBlock LogSizeText { get; }

    /// <summary>Строка «Файлов» плитки «Журнал» — значение («{сколько} из {предела}»).</summary>
    public TextBlock LogFilesText { get; }

    // --- БАЛАНС ---
    public Border BalanceDot { get; }

    public TextBlock BalanceStatusText { get; }

    public TextBlock BalanceDetailText { get; }

    /// <summary>Жёлтая пометка «ниже порога» — плашка с янтарным тоном.</summary>
    public Border BalanceThresholdPlate { get; }

    public TextBlock BalanceThresholdText { get; }

    public Button RefreshBalanceButton { get; }

    /// <summary>ЗНАЧОК ОБНОВЛЕНИЯ в кнопке (t79): в занятости вращается он сам, без подмены.</summary>
    public PathIcon RefreshBalanceIcon { get; }

    /// <summary>
    /// ПОЛОСА ХОДА ОБНОВЛЕНИЯ БАЛАНСА (t82): 4 px, дорожка `--surface-3`, сегмент 35 %.
    /// Живёт в потоке ВСЕГДА, в покое прозрачна — поэтому появление полосы ни одной строки
    /// плитки не сдвигает (правило t79 «обновлено не прыгает»).
    /// </summary>
    internal BusyBar BalanceBusyBar { get; }

    /// <summary>Короткий путь в раздел настроек «Баланс и тариф» — свой адрес внутри окна настроек.</summary>

    public TextBlock ActiveAgentLabel { get; }

    public ComboBox AgentBox { get; }

    public TextBlock AgentNoteText { get; }

    /// <summary>Здоровье сервера — дверь «Сверить с набором».</summary>

    // --- ПИКИ ---
    public TextBlock PeakText { get; }

    public TextBlock PeakNextText { get; }

    /// <summary>Дата проверки цен — своим блоком: её читают проверки «две даты — две строки».</summary>
    public TextBlock PeakScheduleText { get; }

    /// <summary>Дата из профиля сервера DSH — отдельной строкой и с подписью источника (F-5).</summary>
    public TextBlock PeakProfileText { get; }

    public Button PeakButton { get; }

    /// <summary>Когда баланс прочитан — тихой строкой плитки («обновлено 21:48»).</summary>
    public TextBlock BalanceCheckedText { get; }

    /// <summary>Порог предупреждения значением («500 ₽») — пара «Порог — значение» в плитке баланса.</summary>
    public TextBlock BalanceThresholdValueText { get; }

    /// <summary>Окна пика рабочей недели — пара «пн–пт — 09:00–18:00» в плитке Пиков.</summary>
    public TextBlock PeakWorkWeekText { get; }

    /// <summary>Окна пика выходных — пара «выходные — нет» в плитке Пиков.</summary>
    public TextBlock PeakWeekendText { get; }


    /// <summary>
    /// НИТКА ИНТЕРФЕЙСА ОКНА ИЛИ ГРОМКИЙ ОТКАЗ (требование владельца, t11).
    ///
    /// **Почему отказ, а не пустое поле.** Окно без диспетчера своей нитки не умеет возвращать
    /// ответы из фона: `_busy` и `_refreshing` остались бы занятыми НАВСЕГДА — кнопки
    /// заблокированы, опрос состояния выключен, и человек видит мёртвое окно без единого слова.
    /// </summary>
    internal static Dispatcher RequireUiThread(Dispatcher? captured) =>
        UiThread.RequireWindow(captured, "ГЛАВНОЕ ОКНО");

    /// <summary>
    /// ОТПРАВИТЬ РАБОТУ НА СВОЮ НИТКУ ОКНА (t13). Так App возвращает занятость автоподъёма:
    /// `BeginServerStart` и `EndServerStart` — состояние ЭТОГО окна, и они обязаны дойти, даже если
    /// память нитки в общей двери к тому моменту забыта.
    /// </summary>
    public void PostToOwnUi(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (UiThread.PostTo(_ui, action)) return;

        PanelLog.Write(
            "ГЛАВНОЕ ОКНО: ответ из фона не дошёл — нитка интерфейса окна недоступна; " +
            "занятость окна могла остаться навсегда");
    }

    /// <summary>
    /// InitializeComponent, а не AvaloniaXamlLoader.Load(this): только первый прописывает
    /// поля, объявленные в разметке через x:Name.
    /// </summary>
    public MainWindow()
    {
        // 1) НИТКА ИНТЕРФЕЙСА — ДО РАЗМЕТКИ: отказ «нет нитки» обязан зависеть от НИТКИ,
        // а не от того, поднялась ли платформа.
        UiThread.Remember();
        _ui = RequireUiThread(UiThread.Capture());

        // 2) ОРГАНЫ ПЛИТОК — до разметки они не нужны, но и разметке они не мешают: окно
        //    собирает содержимое кодом (см. шапку файла). Кегли ставятся КЛАССАМИ
        //    (`panelVerdict`, `panelValue`, `panelValueMono`), а не числами в коде: число,
        //    вписанное здесь, разошлось бы с утверждённым `tokens.css` на первой же правке.
        // ТОЧКА ВЕРДИКТА — 10 px (`--dot-lg` макета) в клетке 16×16: на время остановки и
        // перезапуска в этой же клетке стоит дуга 16 px, поэтому заголовок не прыгает между
        // состояниями. Клетка одна на оба вида (макет `c-arc-at-verdict-final.html`).
        ServerDot = Dot(10, TrayTone.Neutral, "ServerDot");
        ServerDot.VerticalAlignment = VerticalAlignment.Center;
        ServerDot.Margin = new Thickness(0);
        ServerSpinner = Spinner();
        VerdictArc = ArcGlyph();
        ServerStatusText = Text("ServerStatusText", "panelVerdict");
        ServerDetailText = Text("ServerDetailText", "panelSay");
        SharedEngineNoteText = Hint("SharedEngineNoteText");
        NotStartedByPanelText = Hint("NotStartedByPanelText");
        PanelLogFailureText = Hint("PanelLogFailureText");

        AddressDot = Dot(8, TrayTone.Neutral, "AddressDot");
        AddressStatusText = Text("AddressStatusText", "panelValueMono");
        AddressDetailText = Hint("AddressDetailText");
        // ДВЕРЬ «ОТКРЫТЬ В БРАУЗЕРЕ» (t86/t87): клетка 26×26, значок 14 px — та же мера, что у
        // «Обновить баланс». Поведение прежней двери t74 не меняется: тот же щелчок, тот же
        // `OpenAddressRequested`; сменились только вид и место (угол плитки).
        OpenAddressButton = TileDoorButton("OpenAddressButton", TileDoor.External());

        LogStatusText = Text("LogStatusText", "panelValueMono");
        // ДВЕ СТРОКИ КЛЮЧ-ЗНАЧЕНИЕ, КАК В МАКЕТЕ (t28): у строки своё значение, а не одна плотная
        // строка через разделители — она переносилась на узкой плитке.
        LogSizeText = new TextBlock { Name = "LogSizeText" };
        LogFilesText = new TextBlock { Name = "LogFilesText" };

        BalanceDot = Dot(8, TrayTone.Neutral, "BalanceDot");
        BalanceStatusText = Text("BalanceStatusText", "panelValue");
        BalanceDetailText = Hint("BalanceDetailText");
        BalanceThresholdPlate = WarningPlate(out var thresholdText);
        BalanceThresholdText = thresholdText;
        BalanceThresholdValueText = new TextBlock { Name = "BalanceThresholdValueText", TextWrapping = TextWrapping.Wrap };
        BalanceCheckedText = Text("BalanceCheckedText", "panelQuiet");

        // ПОЛОСА ХОДА БАЛАНСА (t82) — в потоке ВСЕГДА, в покое прозрачна: место под неё
        // зарезервировано (4 px полосы + 4 px отступа), и появление полосы не сдвигает ни число,
        // ни «обновлено», ни кнопку. Отдельного отрицательного поля здесь НЕТ: у плитки
        // собственный шаг 4, и он уже даёт воздух сверху и снизу — так же, как у макета с шагом 8.
        BalanceBusyBar = new BusyBar
        {
            Name = "BalanceBusyBar",
            Opacity = 0,
        };

        RefreshBalanceButton = SmallDoor("RefreshBalanceButton");
        RefreshBalanceIcon = new PathIcon
        {
            Name = "RefreshBalanceIcon",
            Data = PanelGlyph.Circle,
            Width = 14,
            Height = 14,
            RenderTransform = _balanceRotation,
            RenderTransformOrigin = RelativePoint.Center,
        };
        ActiveAgentLabel = new TextBlock { Name = "ActiveAgentLabel", VerticalAlignment = VerticalAlignment.Center };
        // Мера поля — ролью `panelSelect` (макет T3c: `.sel` 150×26, кегль 12), а не числами здесь.
        AgentBox = new ComboBox { Name = "AgentBox" };
        AgentNoteText = Hint("AgentNoteText");

        PeakText = Text("PeakText", "panelValueLarge");
        PeakNextText = Hint("PeakNextText");
        PeakScheduleText = new TextBlock { Name = "PeakScheduleText", TextWrapping = TextWrapping.Wrap };
        PeakScheduleText.Classes.Add("panelQuiet");
        PeakProfileText = Hint("PeakProfileText");
        PeakWorkWeekText = new TextBlock { Name = "PeakWorkWeekText", TextWrapping = TextWrapping.Wrap };
        PeakWeekendText = new TextBlock { Name = "PeakWeekendText", TextWrapping = TextWrapping.Wrap };
        // ДВЕРЬ В ПЛИТКЕ ПИКОВ — КОНТУРНАЯ И У ПРАВОГО КРАЯ (макет, круги 13–14:
        // `.btn.tile__door` + `align-self: flex-end`): белая кнопка с рамкой стоит там, где кончаются
        // данные — правый край совпадает с правым краем шкалы и значений (замер дизайнера: 0,5 CSS).
        PeakButton = Ghost(SmallDoor("PeakButton"));
        PeakButton.HorizontalAlignment = HorizontalAlignment.Right;

        // МЕРА — 30 px РОЛЬЮ `.btn` (макет): у прочих мелких дверей 24, и здесь она была бы ниже
        // макета на шесть точек.
        PeakButton.Classes.Add("panelButton");

        // ⚠️ КНОПКИ ДЕЙСТВИЙ — КОНТУРНЫЕ, как `.btn` макета T3c (белые с рамкой, без заливки).
        // Заливка главным — только у ГЛАВНОГО действия состояния и у двери карточки находки —
        // её ставит `SetPrimary` по положению сервера, а не по порядку в разметке.
        StartServerButton = Ghost(new Button { Name = "StartServerButton" });
        RepairEngineButton = Ghost(new Button { Name = "RepairEngineButton", IsVisible = false });
        RestartServerButton = Ghost(new Button { Name = "RestartServerButton" });
        StopServerButton = Ghost(new Button { Name = "StopServerButton" });
        DetachServerButton = Ghost(new Button { Name = "DetachServerButton", IsVisible = false });
        RecoverOwnServerButton = Ghost(new Button { Name = "RecoverOwnServerButton", IsVisible = false });
        // ДВЕРЬ «ОТКРЫТЬ ЖУРНАЛ» (t86/t87) — ПОСТОЯННАЯ и такая же клетка со значком: прежняя
        // кнопка t78 (показывалась только при падении) стала этой дверью, второй нет.
        OpenEngineLogButton = TileDoorButton("OpenEngineLogButton", TileDoor.Journal());
        AdoptServerButton = new Button { Name = "AdoptServerButton" };
        // ГЛАВНАЯ ДВЕРЬ КАРТОЧКИ НАХОДКИ — заливка главным (макет T3c: `.btn.btn--primary`).
        // Она одна на окно в этом состоянии: «Остановить» и «Перезапустить» — контурные.
        AdoptServerButton.Classes.Add("panelAction");
        // ПЛИТКИ И СЛОТЫ ДЕЙСТВИЙ собираются ЗДЕСЬ, один раз на окно: в них стоят именованные
        // органы, и новый родитель на каждый показ был бы отказом Avalonia.
        // 3) РАЗМЕТКА
        InitializeComponent();

        Icon = PanelIcon.Window;

        // 4) СЛОВА — из словаря, ни одного текста в разметке.
        Title = PanelStrings.MainWindowTitle;

        // 5) ПЛИТКИ. Содержимое собирается ОДИН раз, как прежде собирались строки: у каждой
        //    плитки свои подписи, значения и своя дверь.
        BuildVerdict();
        BuildAddressTile();
        BuildLogTile();
        BuildBalanceTile();
        BuildPeaksTile();
        BuildFoundCard();
        BuildUnplacedDoors();

        // 7) ЗНАЧКИ И ПОДПИСИ КНОПОК — одним движением каждое (`WithIcon`: подпись и значок вместе).
        WithIcon(StartServerButton, PanelGlyph.Play, PanelStrings.StartButton);
        // СЛОВО ВЛАДЕЛЬЦА 29.11.2026 ОТМЕНЯЕТ DEF-233: у «Остановить» — квадрат, у
        // «Перезапустить» — круговая стрелка; значок у каждой свой и переживает смену подписи.
        // t82: значки СТАТИЧНЫ — индикатор операции один, дуга у вердикта (решение 05.12.2026).
        WithIcon(StopServerButton, PanelGlyph.Stop, PanelStrings.StopButton);
        WithIcon(RestartServerButton, PanelGlyph.Restart, PanelStrings.RestartButton);
        DetachServerButton.Content = PanelStrings.DetachButton;
        RecoverOwnServerButton.Content = PanelStrings.SrvRecoverButton;
        // СЛОВО У ДВЕРИ-ЗНАЧКА — ДОСТУПНОЕ ИМЯ И ПОДСКАЗКА, а не видимая подпись (t86/t87,
        // макет `.tiledoor`): видно значок, но читалка обязана назвать действие (DEF-038).
        AutomationProperties.SetName(OpenEngineLogButton, PanelStrings.SrvEngineOpenLogButton);
        AutomationProperties.SetName(OpenAddressButton, PanelStrings.MainOpenAddressButton);

        WithIcon(SettingsButton, PanelGlyph.Section(0), PanelStrings.SettingsMenuText);
        WithIcon(BackupsButton, PanelGlyph.Section(1), PanelStrings.BackupsButton);

        // Двери-ссылки (вариант C): подчёркнутый текст со значком.

        // ИМЕНА ДЛЯ ПРОВЕРОК И СВЯЗКИ: органы, собранные КОДОМ, тоже обязаны быть найдены
        // по имени (`FindControl`) — иначе проверка «нет кнопки ремонта в здоровом» искала бы
        // пустоту и была бы зелёной всегда.
        RegisterNames();

        // ПОДПИСЬ — ПОЛНОЕ ДЕЙСТВИЕ (C2-b, t45): «Обновить» без имени вещи рядом с суммой
        // читалось бы как «обновить страницу», а доступное имя обязано совпадать с подписью
        // (`AccessibleNamesTests`), и двух имён у одной двери не бывает.
        // КНОПКА-ИКОНКА: слово остаётся её ДОСТУПНЫМ ИМЕНЕМ и подсказкой, а видно значок
        // (T3c: `.balrefresh`). Своего слова у значка нет — словарь один на всё окно.
        RefreshBalanceButton.Content = RefreshBalanceIcon;
        AutomationProperties.SetName(RefreshBalanceButton, PanelStrings.BalanceRefreshButton);
        // ЗНАЧОК — СТОЛБИКИ 16 px (макет: `.btn__icon` 16, четыре столбика на базовой линии): значок
        // говорит «пики на сутках», а слово рядом называет окно — одно без другого не читается.
        var peakIcon = WithIcon(PeakButton, PanelGlyph.Bars, PanelStrings.PeakButton);
        peakIcon.Width = PanelGlyph.PeakDoorIcon;
        peakIcon.Height = PanelGlyph.PeakDoorIcon;

        AdoptServerButton.Content = PanelStrings.AdoptButton;
        AdoptNoteText.Text = PanelStrings.AdoptNote;

        ActiveAgentLabel.Text = PanelStrings.SettingsActiveAgentLabel;
        AgentBox.ItemsSource = AgentCatalog.All.Select(agent => agent.Title).ToArray();
        AutomationProperties.SetLabeledBy(AgentBox, ActiveAgentLabel);
        RenderAgent();

        // 8) ПОДСКАЗКИ. Постоянные — здесь; изменчивые (у «Запустить», «Остановить», у обновления
        //    баланса) ставит Render: у них подсказка обязана называть ПРИЧИНУ недоступности.
        PanelToolTip.Set(SettingsButton, PanelStrings.TipSettingsButton);
        PanelToolTip.Set(BackupsButton, PanelStrings.TipBackupsButton);
        PanelToolTip.Set(DetachServerButton, PanelStrings.TipDetachServerButton);
        PanelToolTip.Set(RepairEngineButton, PanelStrings.TipSrvEngineRepairButton);
        PanelToolTip.Set(RestartServerButton, PanelStrings.TipRestartServerButton);
        PanelToolTip.Set(StopServerButton, PanelStrings.TipStopServerButton);
        PanelToolTip.Set(StartServerButton, PanelStrings.TipStartServerButton);
        // Подсказка двери журнала — её же слово и макет: «Открыть журнал». Причина недоступности
        // ставится по состоянию (`RenderLogDoor`) и уточняет это слово, а не заменяет его.
        PanelToolTip.Set(OpenEngineLogButton, PanelStrings.SrvEngineOpenLogButton);
        PanelToolTip.Set(PeakButton, PanelStrings.TipPeakButton);
        PanelToolTip.Set(OpenAddressButton, PanelStrings.TipMainOpenAddressButton);
        PanelToolTip.Set(RefreshBalanceButton, PanelStrings.TipRefreshBalanceButton);
        PanelToolTip.Set(AgentBox, PanelStrings.SettingsActiveAgentNote);
        PanelToolTip.Set(RecoverOwnServerButton, PanelStrings.TipRecoverOwnServerButton);
        PanelToolTip.Set(AdoptServerButton, PanelStrings.AdoptNote);

        // 9) ДВЕРИ. Окно ничего не решает: оно сообщает связке.
        SettingsButton.Click += (_, _) => SettingsRequested?.Invoke();
        BackupsButton.Click += (_, _) => BackupsRequested?.Invoke();
        PeakButton.Click += (_, _) => PeaksRequested?.Invoke();
        OpenAddressButton.Click += (_, _) =>
        {
            var state = _model.State;
            if (state.Presence == ServerPresence.Running) OpenAddressRequested?.Invoke(state.Port);
        };

        // СВЕРИТЬ СОСТАВ ЗАНОВО — настоящая операция домена (t45): кнопка обещает сверку и делает
        // именно сверку, а не «перерисовать старое». Занятость и сторож — те же, что у сервера.

        // Обновление баланса — со сторожем и честной строкой хода (см. `RequestBalanceRefresh`).
        RefreshBalanceButton.Click += (_, _) => RequestBalanceRefresh();

        // Дверь баланса ведёт в НАСТРОЙКИ, сразу на раздел «Баланс и тариф»: просьба своя,
        // потому что у неё есть адрес внутри окна настроек.

        // 10) ПЛИТКИ СОБРАНЫ ВЫШЕ: у них нет раскрытий и нет «скелетов», которые надо было бы
        //     подложить заранее — содержимое плитки видно сразу.

        // 11) ПЕРВОЕ СОСТОЯНИЕ до контроллера: «панель не знает» — серым, а не «не работает».
        AddressStatusText.Text = PanelStrings.DetailsAnswersNo;
        LogStatusText.Text = PanelStrings.IssueNoLog;
        PeakText.Text = PanelStrings.BalanceNotRequested;
        RenderBalanceStructure();
        Render();
    }

    /// <summary>
    /// ПОКАЗАТЬ, ЧТО ПАНЕЛЬ САМА ПОДНИМАЕТ СЕРВЕР, — то же состояние, что при нажатии «Запустить».
    /// Зовётся с нитки интерфейса и гасится <see cref="EndServerStart"/> в `finally`.
    /// </summary>
    public void BeginServerStart(string busyText, Button? personalButton = null)
    {
        if (_busy) return;
        _busy = true;
        _busyText = busyText;
        _personalBusyButton = personalButton;
        Render();
    }

    /// <summary>Подъём кончился (чем бы он ни кончился) — окно снова показывает настоящее состояние.</summary>
    public void EndServerStart()
    {
        if (!_busy) return;

        _busy = false;
        _busyText = string.Empty;
        _personalBusyButton = null;
        Render();
    }

    /// <summary>Человек попросил настройки. Окно панели не решает, где они, — оно только сообщает.</summary>
    public event Action? SettingsRequested;

    /// <summary>Человек попросил окно копий (решение владельца 26.09.2026: копии живут отдельно).</summary>
    public event Action? BackupsRequested;

    /// <summary>Человек попросил окно «Пики и тарифы».</summary>
    public event Action? PeaksRequested;

    /// <summary>Человек попросил открыть панель DSH в браузере — связка решает, чем открывать.</summary>
    public event Action<int>? OpenAddressRequested;

    /// <summary>Состояние сервера разложено по строкам окна — то есть известно ТОЧНО и СВЕЖО.</summary>
    public event Action? StateRendered;

    /// <summary>
    /// ЗАНЯТО ЛИ ОКНО ОПЕРАЦИЕЙ — для проверок без экрана (t14). Одно место правды: тот же
    /// <c>_busy</c>, который гасит кнопки; второго признака занятости не заводится.
    /// </summary>
    internal bool BusyForTests => _busy;

    /// <summary>
    /// ДВЕРЬ «ОТКРЫТЬ ЖУРНАЛ» ДЛЯ ПРОВЕРОК (t14): чем ответить вместо проводника. У обычного
    /// запуска <c>null</c> — открывает настоящая дверь.
    /// </summary>
    internal Func<string?, string>? OpenEngineLogForTests { get; set; }

    /// <summary>
    /// ШОВ ТОЛЬКО ДЛЯ ПРОВЕРОК (t86/t87): какой файл считать журналом панели. У обычного запуска
    /// <c>null</c> — путь приходит из <see cref="RunContext"/> (единственная дверь к путям панели).
    /// </summary>
    internal Func<string>? JournalPathForTests { get; set; }

    /// <summary>Связать окно с сервером. До этого окно показывает «не подключён».</summary>
    public void Attach(IServerControl server)
    {
        ArgumentNullException.ThrowIfNull(server);

        _server = server;
        RebuildModel();

        // t33: В BROKEN «Запустить» — это ЯВНЫЙ запуск на общем сервере: на своём панель уже
        // отказала, а повторять отказ кнопкой бессмысленно. Предупреждение видно до щелчка.
        StartServerButton.Click += (_, _) =>
        {
            if (_server is null) return;

            RunInBackground(
                () => _server.EngineBroken ? _server.StartSharedEngine(StartTimeout) : _server.Start(StartTimeout),
                _server.EngineBroken ? PanelStrings.SrvEngineRepairButton : EngineFirstRun.StartingLabel(_server.FirstRunLooks));
        };

        RepairEngineButton.Content = PanelStrings.SrvEngineRepairButton;
        PanelToolTip.Set(RepairEngineButton, PanelStrings.TipSrvEngineRepairButton);
        RepairEngineButton.Click += (_, _) =>
        {
            if (_server is not null)
                RunInBackground(() => _server.RepairEngine(), PanelStrings.EngineRepairWorking, TimeSpan.FromMinutes(20));
        };

        StopServerButton.Click += (_, _) => RequestStop();
        RestartServerButton.Click += (_, _) => RequestRestart();
        DetachServerButton.Click += (_, _) => RunInBackground(
            () => server.Detach(),
            PanelStrings.ServerDetaching);

        AdoptServerButton.Click += (_, _) => AdoptCandidate();
        RecoverOwnServerButton.Click += (_, _) => RequestRecoverOwnServer();

        // F3 + t86/t87: ДВЕРЬ «ОТКРЫТЬ ЖУРНАЛ» — только щелчок человека; файл выбирает окно
        // (`JournalFile`): журнал этого запуска сервера, когда есть улика падения, иначе журнал
        // панели. ШОВ ТОЛЬКО ДЛЯ ПРОВЕРОК (t14): у обычного запуска свойство null — работает
        // настоящая дверь `EngineJournalDoor.Open`.
        OpenEngineLogButton.Click += (_, _) =>
            (OpenEngineLogForTests ?? EngineJournalDoor.Open)(JournalFile(PanelLogPath()));

        Render();
        StartPolling();
    }

    /// <summary>Перечитать состояние сейчас же (проверки зовут это вместо ожидания таймера).</summary>
    public void RefreshNow()
    {
        if (_server is null) return;

        _server.Refresh();
        _discovery = _server.Scan();
        RebuildModel();
        Render();
    }

    /// <summary>
    /// Связать окно с балансом активного агента. Баланс и пик показывает КОНТРОЛЛЕР — окно только
    /// раскладывает строки: ни сети, ни ключа, ни решений о сообщениях здесь нет.
    /// </summary>
    public void AttachBalance(IBalanceControl balance)
    {
        ArgumentNullException.ThrowIfNull(balance);

        _balance = balance;
        balance.Changed += RenderBalance;
        RenderBalance();
    }

    /// <summary>Что сейчас в блоке баланса — для проверок без экрана.</summary>
    public IBalanceControl? Balance => _balance;

    /// <summary>
    /// Подключить смену активного агента — БЕЗ второго способа записи.
    /// Без этого вызова (съёмка кадра, проверка, панель без настроек) список ЧЕСТНО недоступен.
    /// </summary>
    public void AttachAgentChoice(ISettingsControl settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _agentSettings = settings;
        AgentBox.SelectionChanged += OnAgentChanged;
        RenderAgent();
    }

    /// <summary>Активный агент сменился в списке: записать его владельцем настроек и перечитать баланс.</summary>
    private void OnAgentChanged(object? sender, SelectionChangedEventArgs e)
    {
        // Подстановка состояния сама поднимает это событие (RenderAgent ставит выбранное
        // значение): без предохранителя панель записывала бы в настройки то, что только что
        // прочитала, — и делала бы это на каждой перерисовке баланса.
        if (_updatingAgent || _busy) return;

        ChooseAgent(AgentBox.SelectedIndex);
    }

    /// <summary>
    /// Смена активного агента по номеру в списке — ОДНА дверь смены, и её же зовёт обработчик списка.
    /// Возвращает <c>true</c>, если выбор действительно записан.
    /// </summary>
    internal bool ChooseAgent(int index)
    {
        // F7: во время операции агент не меняется — ни щелчком, ни программно.
        if (_busy) return false;

        if (_agentSettings is null) return false;

        var chosen = AgentCatalog.IdAt(index);

        if (string.Equals(chosen, _agentSettings.Settings.ActiveAgent, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!_agentSettings.SetActiveAgent(chosen))
        {
            // Записать не удалось — говорим ПРЯМО и возвращаем список на то, что стоит в настройках.
            RenderAgent();
            AgentNoteText.Text = PanelStrings.SettingsSaveFailed;
            return false;
        }

        _balance?.AgentChanged();
        RenderAgent();
        return true;
    }

    /// <summary>
    /// Показать, кто сейчас активный агент, и честно сказать, можно ли его менять.
    /// </summary>
    private void RenderAgent()
    {
        _updatingAgent = true;
        AgentBox.SelectedIndex = AgentCatalog.IndexOf(_agentSettings?.Settings.ActiveAgent);
        _updatingAgent = false;

        var writable = _agentSettings is { Writable: true };

        AgentBox.IsEnabled = writable && AgentCatalog.HasChoice && !_busy;

        // ПРИЧИНА НЕДОСТУПНОСТИ ЖИВЁТ В ПОДСКАЗКЕ И В ДОСТУПНОМ ОПИСАНИИ (t45/F7): вне
        // занятости — прежнее объяснение про баланс и пики.
        PanelToolTip.Set(AgentBox, _busy ? PanelStrings.TipServerBusy : PanelStrings.SettingsActiveAgentNote);
        AutomationProperties.SetHelpText(
            AgentBox, _busy ? PanelStrings.TipServerBusy : PanelStrings.SettingsActiveAgentNote);
        AgentNoteText.Text = writable
            ? PanelStrings.SettingsActiveAgentNote
            : PanelStrings.SettingsReadOnlyNote;
    }

    /// <summary>
    /// Поставить окно туда, где его оставил человек. Прямоугольник приходит УЖЕ приведённым
    /// к видимому (<see cref="WindowPlacement"/>): окно ничего не решает.
    /// </summary>
    public void AttachPlacement(PixelRect frame)
    {
        var scale = Scaling();

        Width = frame.Width / scale;
        Height = frame.Height / scale;
        Position = new PixelPoint(frame.X, frame.Y);
    }

    /// <summary>Где окно стоит СЕЙЧАС — в пикселях экрана, как принимает <see cref="AttachPlacement"/>.</summary>
    public PixelRect CurrentFrame() => WindowPlacement.Frame(Position, ClientSize, RenderScaling);

    /// <summary>Масштаб экрана под окном. Ноль (окно ещё не мерилось) — «как есть».</summary>
    private double Scaling() => RenderScaling > 0 ? RenderScaling : 1;

    /// <summary>Что сейчас на кнопках и в строках — для проверок без экрана.</summary>
    public ServerPanelModel Model => _model;

    /// <summary>Что нашла разведка на последнем осмотре — для проверок без экрана.</summary>
    public DiscoveryResult Discovery => _discovery;

    /// <summary>Подсказка кнопки «Запустить»: что произойдёт и — когда нажать нельзя — почему.</summary>
    internal string StartTip()
    {
        if (_server is null) return PanelStrings.TipServerUnbound;

        // t33: В BROKEN «Запустить» — общий сервер, и подсказка говорит это ДО щелчка.
        if (_server.EngineBroken)
        {
            var note = _server.SharedEngineNote;
            return note.Length > 0 ? PanelStrings.TipMainSharedEngineButton : PanelStrings.SrvNoEngine;
        }

        if (_model.CanStart) return PanelStrings.TipStartServerButton;

        return _model.State.Presence == ServerPresence.Running
            ? PanelStrings.TipStartServerRunning
            : PanelStrings.TipStartServerPortBusy;
    }

    /// <summary>Подсказка кнопки «Остановить» — по тому же правилу, что у «Запустить».</summary>
    internal string StopTip()
    {
        if (_server is null) return PanelStrings.TipServerUnbound;

        if (_model.CanStop)
        {
            // У найденного сервера кнопка сначала спросит — и подсказка говорит это ДО нажатия.
            return _model.NeedsStopConfirmation
                ? PanelStrings.TipStopServerAsks
                : PanelStrings.TipStopServerButton;
        }

        return _model.State.Presence switch
        {
            ServerPresence.BusyByOther => PanelStrings.TipStopServerForeign,
            ServerPresence.Running => PanelStrings.TipStopServerNotMine,
            _ => PanelStrings.TipStopServerNothing,
        };
    }

    /// <summary>Подсказка кнопки «Перезапустить» — по образцу <see cref="StartTip"/> и <see cref="StopTip"/>.</summary>
    internal string RestartTip()
    {
        if (_server is null) return PanelStrings.TipServerUnbound;

        if (_model.CanRestart)
        {
            return _model.NeedsStopConfirmation
                ? PanelStrings.TipRestartServerAsks
                : PanelStrings.TipRestartServerButton;
        }

        return _model.State.Presence switch
        {
            ServerPresence.BusyByOther => PanelStrings.TipRestartServerForeign,
            ServerPresence.Running => PanelStrings.TipRestartServerNotMine,
            _ => PanelStrings.TipRestartServerNothing,
        };
    }

    private void RebuildModel() => _model = new ServerPanelModel(_server, _discovery);

    /// <summary>Взять найденный сервер под управление. Кандидата выбирает модель, не окно.</summary>
    private void AdoptCandidate()
    {
        if (_server is null || _busy) return;

        var candidate = _model.Candidate;

        if (candidate is null)
        {
            // Кнопка была видна, а кандидат уже пропал: между показом и щелчком мир изменился.
            RefreshNow();
            return;
        }

        RunInBackground(() => _server.Adopt(candidate.Value), PanelStrings.ServerAdopting);
    }

    /// <summary>ВЗЯТЬ ПОД УПРАВЛЕНИЕ ИМЕННО ЭТОТ СЕРВЕР — когда найденных два.</summary>
    private void AdoptFound(FoundServer found)
    {
        if (_server is null || _busy) return;

        RunInBackground(() => _server.Adopt(found), PanelStrings.ServerAdopting);
    }

    /// <summary>
    /// НАЙДЕННЫЙ РАБОЧИЙ СЕРВЕР, КОТОРЫЙ ПАНЕЛЬ НЕ ПОДНИМАЛА: карточка-предложение под списком
    /// строк. Показывается только когда есть что предложить, и спрашивает, а не встраивается
    /// молча (решение владельца 24.09.2026).
    /// </summary>
    private void RenderFoundServers()
    {
        var found = _model.FoundText;

        FoundServerPanel.IsVisible = found.Length > 0 && !_busy;
        FoundServerText.Text = found;

        // ⚠️ НЕСКОЛЬКО НАХОДОК — СТРОКАМИ (макет T3c `main-found-list.html`): каждая строка сама
        // называет свой сервер и несёт свою кнопку. Общая простыня и пояснение в этом состоянии
        // не показываются — они дублировали бы строки, а карточка выходила 118 при макете 91,
        // и окно с двумя находками прокручивалось. Пояснение остаётся подсказкой каждой кнопки.
        var many = _model.ManyCandidates;
        FoundServerText.IsVisible = !many;
        AdoptNoteText.IsVisible = !many;

        AdoptServerButton.Content = _model.AdoptButtonText;
        AdoptServerButton.IsEnabled = _model.CanAdopt && !_busy;
        AdoptServerButton.IsVisible = _model.CanAdopt && !_model.ManyCandidates;
        // ОДИН найденный — прежняя кнопка без порта; НЕСКОЛЬКО — своя кнопка на каждого.
        RenderFoundButtons();
    }

    /// <summary>
    /// КНОПКА НА КАЖДЫЙ НАЙДЕННЫЙ СЕРВЕР, когда их несколько. Пересобирается только когда
    /// сменился НАБОР портов: осмотр идёт раз в секунду, и пересборка съедала бы фокус.
    /// </summary>
    private void RenderFoundButtons()
    {
        var candidates = _model.ManyCandidates ? _model.Candidates : Array.Empty<FoundServer>();
        var ports = string.Join(",", candidates.Select(found => found.Port));

        if (ports == _renderedFoundPorts) return;
        _renderedFoundPorts = ports;

        FoundServersList.Children.Clear();

        // СТРОКА МАКЕТА: точка, слово о СВОЁМ сервере, кнопка справа. Слова берутся из того же
        // `FoundText` (строка на сервер, порядок совпадает с `Candidates`), а не собираются заново:
        // второй источник тех же слов однажды разошёлся бы с доменом.
        var lines = _model.FoundText.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        var index = 0;

        foreach (var found in candidates)
        {
            var button = new Button
            {
                // ПОДПИСЬ БЕЗ ПОРТА, КАК В МАКЕТЕ: порт называет сама строка рядом. Доступное имя
                // остаётся с портом — иначе читалке две кнопки двух серверов не различить.
                Content = PanelStrings.AdoptButton,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
                IsEnabled = !_busy,
            };

            // ВТОРИЧНАЯ, А НЕ ГЛАВНАЯ (макет `main-found-list.html`: в строках `.btn`, залитая —
            // только когда находка ОДНА). Две залитые кнопки в ряду спорили бы с главным действием.
            button.Classes.Add("panelGhost");

            AutomationProperties.SetName(button, _model.AdoptLabel(found));

            var server = found;
            button.Click += (_, _) => AdoptFound(server);
            PanelToolTip.Set(button, PanelStrings.AdoptNote);

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };

            var dot = Dot(8, TrayTone.Warning, $"FoundRowDot{found.Port}");
            dot.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(dot, 0);
            row.Children.Add(dot);

            var say = new TextBlock
            {
                Text = index < lines.Length ? lines[index] : string.Empty,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
            };
            say.Classes.Add("panelSay");
            Grid.SetColumn(say, 1);
            row.Children.Add(say);

            Grid.SetColumn(button, 2);
            row.Children.Add(button);

            FoundServersList.Children.Add(row);
            index++;
        }
    }


    /// <summary>
    /// Остановка. Для СВОЕГО сервера — сразу; для встроенного — сначала подтверждение, и каждый
    /// раз заново (решение владельца 24.09.2026). Решение принимает предикат, а не эта строка.
    /// </summary>
    private async void RequestStop()
    {
        if (_server is null || _busy) return;

        var confirmed = !_model.NeedsStopConfirmation;

        if (!confirmed)
        {
            var state = _server.State;
            var dialog = new ConfirmStopWindow();
            dialog.Attach(state.Port, state.Pid, state.ProcessName);

            confirmed = await dialog.ShowDialog<bool>(this);

            // Отказ — это не «попробуем без подтверждения»: панель не трогает сервер вовсе.
            if (!confirmed) return;
        }

        _personalBusyButton = StopServerButton;
        RunInBackground(() => _server.Stop(confirmed), PanelStrings.ServerStopping, StopTimeout);
    }

    /// <summary>
    /// Шов ТОЛЬКО для проверок без экрана: чем ответить на вопрос «перезапускать найденный сервер?».
    /// У обычного запуска это свойство <c>null</c>.
    /// </summary>
    internal Func<bool>? RestartConfirmedForTests { get; set; }

    /// <summary>ПЕРЕЗАПУСК — как «Остановить», только после гашения панель поднимает сервер заново.</summary>
    private async void RequestRestart()
    {
        if (_server is null || _busy) return;

        var confirmed = !_model.NeedsStopConfirmation;

        if (!confirmed)
        {
            if (RestartConfirmedForTests is not null)
            {
                confirmed = RestartConfirmedForTests();
            }
            else
            {
                var state = _server.State;
                var dialog = new ConfirmStopWindow();
                dialog.Attach(state.Port, state.Pid, state.ProcessName);

                confirmed = await dialog.ShowDialog<bool>(this);
            }

            // Отказ — это не «перезапустим без подтверждения»: панель не трогает сервер вовсе.
            if (!confirmed) return;
        }

        _personalBusyButton = RestartServerButton;
        RunInBackground(() => _server.Restart(StartTimeout, confirmed), PanelStrings.ServerRestarting);
    }

    /// <summary>Шов ТОЛЬКО для проверок без экрана: чем ответить на вопрос «поднять свой сервер заново?».</summary>
    internal Func<bool>? RecoverConfirmedForTests { get; set; }

    /// <summary>ПОДНЯТЬ СВОЙ СЕРВЕР ЗАНОВО — единственный путь из «сервер поднят не панелью».</summary>
    private async void RequestRecoverOwnServer()
    {
        if (_server is null || _busy) return;

        var confirmed = false;

        if (RecoverConfirmedForTests is not null)
        {
            confirmed = RecoverConfirmedForTests();
        }
        else
        {
            var state = _server.State;
            var dialog = new ConfirmStopWindow();

            dialog.AttachQuestion(
                PanelStrings.SrvRecoverTitle,
                string.Format(
                    CultureInfo.CurrentCulture,
                    PanelStrings.SrvRecoverConfirmFormat, state.Port, state.ProcessName, state.Pid));

            confirmed = await dialog.ShowDialog<bool>(this);
        }

        if (!confirmed) return;

        RunInBackground(
            () => _server.RecoverOwnServer(StartTimeout, confirmed: true),
            PanelStrings.ServerRestarting);
    }

    private void StartPolling()
    {
        _timer ??= UiThread.NewTimer(TimeSpan.FromSeconds(1));

        // Нитки интерфейса нет — опроса не будет: `new DispatcherTimer` на чужой нитке СОЗДАЛ бы
        // диспетчер и забрал нитку интерфейса у прогона проверок (см. `Shell\UiThread`).
        if (_timer is null) return;

        if (_timer.IsEnabled) return;

        _timer.Tick += (_, _) => Poll();
        _timer.Start();
    }

    /// <summary>
    /// Опрос состояния раз в секунду — ТОЖЕ в фоне: у чужой программы на порту панель может
    /// ждать ответа до двух секунд, а разведка читает командные строки чужих процессов.
    /// </summary>
    private void Poll()
    {
        if (_server is null || _busy || _refreshing) return;

        _refreshing = true;
        var server = _server;

        Task.Run(() =>
        {
            server.Refresh();
            return server.Scan();
        }).ContinueWith(task => UiThread.PostTo(_ui, () =>
        {
            _refreshing = false;

            if (task.IsCompletedSuccessfully) _discovery = task.Result;

            RebuildModel();
            Render();
        }));
    }

    /// <summary>
    /// ОПЕРАЦИЯ С СЕРВЕРОМ В ФОНЕ. Занятость ставится ДО работы и снимается её концом (в `finally`
    /// продолжения): состояние занятости, пережившее неудачу, оставило бы кнопки заблокированными
    /// навсегда. Второй щелчок в занятое окно сюда не доходит — сторож в начале.
    ///
    /// **С 29.11.2026 У ОПЕРАЦИИ ЕСТЬ СРОК (t8, аудит §5, §7.5).** До этого «зависло» и «идёт»
    /// выглядели одинаково: окно занято, кнопки погашены, в журнале ни строки. Теперь по истечении
    /// срока сторож пишет `wd.timeout` со словами и числами, ЗОВЁТ СБРОС занятости (окно оживает) —
    /// и человек видит, что попытка кончилась, а не что панель умерла.
    ///
    /// **Исключение работы не глотается** (DEF-245): раньше `Task.Run(work)` падал в никуда,
    /// и «нажал — ничего не произошло» нельзя было объяснить ничем. Теперь — `ui.op.fail`.
    /// </summary>
    /// <param name="limit">Срок операции; по умолчанию — срок подъёма сервера (самый долгий).</param>
    private void RunInBackground(Func<ServerState> work, string busyText, TimeSpan? limit = null)
    {
        if (_server is null || _busy) return;

        _busy = true;
        _busyText = busyText;
        Render();
        // ОДИН СБРОС НА ДВА СЛУЧАЯ — конец работы и истёкший срок: две разные версии «снять
        // занятость» однажды разошлись бы, и одно из двух оставило бы окно мёртвым.
        void Release() => UiThread.PostTo(_ui, () =>
        {
            _busy = false;
            _busyText = string.Empty;
            _personalBusyButton = null;
            Render();
        });

        var watch = OperationWatch.Start(
            op: "srv.op",
            clause: "операция с сервером («" + busyText + "»)",
            limit: limit ?? StartTimeout,
            log: PanelLog.Write,
            onTimeout: Release);

        Task.Run(() =>
            {
                try
                {
                    // Ответ работы не нужен: состояние уже лежит в контроллере, а окно перерисуется
                    // по событию. Важно, что исключение НЕ уйдёт в никуда.
                    work();
                }
                catch (Exception error)
                {
                    PanelLog.Write(LogEvent.Error(LogCode.UiOperationFailed, "фоновая операция окна упала")
                        .With("op", "srv")
                        .With("ex", error.GetType().Name)
                        .With("msg", error.Message)
                        .Format(DateTimeOffset.Now));
                }
            })
            .ContinueWith(_ =>
            {
                watch.Complete();
                Release();
            });
    }

    /// <summary>
    /// «ОБНОВИТЬ БАЛАНС»: сторож реальной операции (t45). Занятость показывает САМА операция
    /// (<see cref="IBalanceControl.Busy"/>), а не таймер: пока она не сказала «свободна»,
    /// второй щелчок не зовёт её снова и строка говорит «идёт обновление».
    /// </summary>
    private void RequestBalanceRefresh()
    {
        if (_balance is null || _balanceRefreshRequested || _balance.Busy) return;

        // Отказ читать ключ в этом прогоне — не «нажали и ничего не произошло»: причина
        // стоит в подсказке кнопки (она и объясняет недоступность).
        if (!_balance.Allowed)
        {
            RenderBalance();
            return;
        }

        _balanceRefreshRequested = true;
        RenderBalance();

        // Операция синхронно помечает себя занятой; её конец придёт событием `Changed`.
        _balance.Refresh();

        // Если она уже кончилась (отказ без запроса), сторож снимается сразу, а не «когда-нибудь».
        if (!_balance.Busy) _balanceRefreshRequested = false;

        RenderBalance();
    }

    /// <summary>
    /// Разложить баланс, агента и пики. Ничего не читает — только то, что уже есть.
    ///
    /// ⚠️ Здесь же снимается сторож «Обновить баланс»: «свободна» говорит ОПЕРАЦИЯ
    /// (<see cref="IBalanceControl.Busy"/>), а не окно и не таймер.
    /// </summary>
    private void RenderBalance()
    {
        if (_balance is not null && !_balance.Busy) _balanceRefreshRequested = false;

        // Активный агент показывается ЗДЕСЬ ЖЕ: он читается из настроек, а настройки могли
        // смениться и в окне настроек — тогда список обязан показать новое значение.
        RenderAgent();

        RenderBalanceStructure();
        RenderPeaks();

        var balanceRunning = _balance?.Busy == true;
        RefreshBalanceButton.IsEnabled = _balance is { Allowed: true, Busy: false };
        // БЕЗ ДВИЖЕНИЯ (Windows «Показывать анимацию» выключено) ЗНАЧОК СТОИТ — так требует
        // макет d-balance-bar: полоса остаётся статичным сегментом, и второго движения на экране нет.
        SetBalanceSpinning(balanceRunning && DetailsView.MotionEnabled);

        // ПОЛОСА ХОДА (t82): видна РОВНО в занятости; место под неё в потоке занято всегда.
        // Читалке она называет «идёт обновление», а в покое из содержимого убирается (`Raw`),
        // как `aria-hidden` макета: иначе пустая полоса была бы лишним органом в обходе.
        SetBalanceBarBusy(balanceRunning);
        AutomationProperties.SetAccessibilityView(
            BalanceBusyBar,
            balanceRunning ? AccessibilityView.Content : AccessibilityView.Raw);
        RefreshBalanceButton.IsVisible = true;

        // ЧТО ИДЁТ — словами словаря, а не только движением: у кнопки и у значка одно и то же
        // доступное описание, и оно честно называет операцию (`BalanceRefreshRunning`).
        AutomationProperties.SetHelpText(
            RefreshBalanceButton,
            balanceRunning ? PanelStrings.BalanceRefreshRunning : PanelStrings.BalanceRefreshButton);

        if (_balance is null)
        {
            PanelToolTip.Set(RefreshBalanceButton, PanelStrings.TipRefreshBalanceButton);
            return;
        }

        PanelToolTip.Set(
            RefreshBalanceButton,
            !_balance.Allowed
                ? PanelStrings.TipRefreshBalanceLocked
                : _balance.Busy
                    ? PanelStrings.TipRefreshBalanceBusy
                    : PanelStrings.TipRefreshBalanceButton);

        // ПОДРОБНОСТИ БАЛАНСА УШЛИ В ПЛИТКУ: порог и «когда прочитан» стоят рядом с суммой,
        // и второй раз их собирать неоткуда.
    }

    /// <summary>
    /// СТРОКА БАЛАНСА: крупная строка, подпись и шарик — по состоянию (шесть названных плюс
    /// честные «проверка панели» и «запрос не удался», см. <see cref="BalanceFace"/>).
    /// </summary>
    private void RenderBalanceStructure()
    {
        // ШАГ СТРОК (DEF-347): при мультивалютной сумме строк больше (сумма занимает две,
        // плюс подпись источника), и шаг 2 вместо 4 держит окно 640×640 без прокрутки;
        // одновалютная вёрстка остаётся с шагом 4 — как была.
        BalanceTileHost.Spacing = _balance is not null
            && _balance.Result.Summary.Contains(" + ", StringComparison.Ordinal)
                ? 2
                : 4;


        // ПОРОГ И «КОГДА ПРОЧИТАН» — из того же домена, что и пометка: второго числа
        // и второй даты окно не выдумывает.
        BalanceThresholdValueText.Text = _balance is null
            ? PanelStrings.EnvValueUnknown
            : BalanceRows.ThresholdText(_balance.WarnThreshold, _balance.Result.Currency);

        var checkedAt = _balance?.Result.CheckedAt;
        BalanceCheckedText.Text = checkedAt is { } at && at != default
            ? string.Format(
                CultureInfo.CurrentCulture, PanelStrings.BalanceCheckedFormat,
                at.ToString("HH:mm", CultureInfo.CurrentCulture))
            : string.Empty;

        if (_balance is null)
        {
            BalanceStatusText.Text = PanelStrings.BalanceNotRequested;
            BalanceDetailText.Text = string.Empty;
            BalanceDot.IsVisible = false;
            BalanceThresholdPlate.IsVisible = false;
            PanelLook.ValueTone(BalanceStatusText, TrayTone.Neutral);
            RefreshBalanceButton.IsEnabled = false;
            return;
        }

        var warn = _balance.WarnEnabled && _balance.WarnThreshold > 0;
        var face = BalanceRows.Face(_balance.Allowed, _balance.Result, warn, _balance.WarnThreshold);

        var big = BalanceRows.Big(face, _balance.Result);

        // ЗАНЯТОСТЬ НЕ МЕНЯЕТ ТЕКСТ И СЛОТЫ (t79): никакого общего шарика/строки в плитке —
        // только сам значок кнопки вращается, а «обновлено…» остаётся на месте.


        BalanceStatusText.Text = big;
        // КЛЮЧ — КОРОТКО (DEF-233/k3): у «ключа нет» крупная строка УЖЕ говорит «ключ модели
        // не найден», а имя переменной и путь остаются в развороте и журнале. У отвергнутого
        // ключа короткое слово даёт сам домен (BalanceRows.Note).
        var detail = face == BalanceFace.NoKey
            ? string.Empty
            : BalanceRows.Note(face, _balance.DetailText);

        // ОТМЕТКА «обновлено» — ОДИН РАЗ (DEF-347): контроллер уже вписал её в Detail (t16),
        // а плитка показывает её отдельной тихой строкой. Срезаем точный хвост, чтобы дата не
        // двоилась; подпись источника («по аккаунту»/«по ключу») при этом ОСТАЁТСЯ видна.
        BalanceDetailText.Text = BalanceRows.DetailWithoutChecked(detail, BalanceCheckedText.Text);

        // ТИХАЯ СТРОКА «обновлено 21:48» и подробность — ДВЕ РАЗНЫЕ СТРОКИ: дату уже срезали
        // из подробности выше, а подпись источника не прячем за датой (DEF-347).
        BalanceCheckedText.IsVisible = BalanceCheckedText.Text.Length > 0;

        BalanceDetailText.IsVisible = BalanceDetailText.Text.Length > 0
            && !string.Equals(BalanceDetailText.Text, big, StringComparison.Ordinal);

        // СУММА — 20, СЛОВО — 16 (в макете `tile__big` 16 для не-числа): длинная фраза
        // «Баланс не читается: проверка панели» в 20 точек занимала три строки и поднимала
        // весь ряд плиток на 48 точек — из-за этого окно в тесном состоянии прокручивалось.
        var numeric = face is BalanceFace.Loaded or BalanceFace.BelowThreshold or BalanceFace.Exhausted;
        SetValueSize(BalanceStatusText, numeric);

        // СУММА — ТЕКСТОМ, пока суммы не коснулась беда: тон — только у «ниже порога»,
        // «кончился» и хода операции (в макете T3 значение баланса тёмное).
        PanelLook.ValueTone(BalanceStatusText, BalanceRows.Tone(face));
        PanelLook.Tone(BalanceDetailText, TrayTone.Neutral);

        BalanceDot.IsVisible = BalanceRows.ShowsDot(face);
        PanelLook.Tone(BalanceDot, BalanceRows.Tone(face));

        // ЖЁЛТАЯ ПОМЕТКА «ниже порога» — своя строка рядом с суммой, а не вместо неё.
        var mark = BalanceRows.ThresholdMark(face, _balance.WarnThreshold, _balance.Result.Currency);

        BalanceThresholdPlate.IsVisible = mark is not null;
        BalanceThresholdText.Text = mark ?? string.Empty;

        // ДАТА — ОДИН РАЗ: тихая строка уже показала «обновлено 12:40», и второй такой же
        // строки ниже нет (её скрывает правило выше).
        BalanceCheckedText.Text = BalanceCheckedText.Text;
    }

    /// <summary>Строка «Пики»: окна, следующее переключение и ДВЕ даты проверки — двумя строками.</summary>
    private void RenderPeaks()
    {
        if (_balance is null)
        {
            PeakText.Text = PanelStrings.BalanceNotRequested;
            PeakNextText.Text = string.Empty;
            PeakScheduleText.Text = PanelStrings.PeakCheckedNever;
            PeakProfileText.Text = string.Empty;
            PeakProfileText.IsVisible = false;
            PeakWorkWeekText.Text = PanelStrings.EnvValueUnknown;
            PeakWeekendText.Text = PanelStrings.EnvValueUnknown;
            _dayBar.Spans = Array.Empty<(int From, int To)>();
            _dayBar.NowMinutes = null;
            _dayBar.NowLabel = string.Empty;
            _dayBar.InvalidateVisual();
            SetPeaksTile(inPeak: false);

            PanelLook.Tone(PeakText, TrayTone.Neutral);
            return;
        }

        PeakText.Text = _balance.PeakText;
        PeakNextText.Text = _balance.NextText;

        // ДВЕ ДАТЫ — ДВЕ СТРОКИ: своя (когда цены разбирала панель) и профильная с подписью
        // источника. Одна строка на обе дала бы человеку неверное чтение (F-5, 20.10.2026).
        PeakScheduleText.Text = _balance.PeakCheckedText;
        PeakProfileText.Text = _balance.PeakProfileCheckedText;
        PeakProfileText.IsVisible = PeakProfileText.Text.Length > 0;

        // ШКАЛА СУТОК — по тем же данным, что и таблица в окне «Пики и тарифы» (`PeakTable`):
        // второго расчёта расписания в панели нет, и разойтись двум видам негде.
        var now = DateTimeOffset.Now;
        var offset = PeakDecisions.OffsetMinutes(now);
        var rows = PeakTable.Rows(_balance.Agent, offset);

        // День — ЗНАЧЕНИЕМ DayOfWeek, как у профиля агента. Номер строки таблицы (0 = понедельник,
        // `TodayIndex`) сюда не подходит: `Spans` ждёт номер дня (0 = воскресенье) — DEF-254.
        _dayBar.Spans = PeakTable.Spans(_balance.Agent, offset, now.DayOfWeek);
        _dayBar.NowMinutes = (now.Hour * 60) + now.Minute;

        // ПЛАШКА «сейчас 21:48» (макет, круг 13): время — тем же числом, что и маркер, слово — из
        // словаря (`PeakNowTimeFormat`), формат часов — 24-часовой и не зависит от языка панели:
        // шкала суток везде одна, и «9:48 PM» рядом с подписями 00…24 читалось бы как другая шкала.
        _dayBar.NowLabel = string.Format(
            CultureInfo.CurrentCulture,
            PanelStrings.PeakNowTimeFormat,
            now.ToString("HH:mm", CultureInfo.InvariantCulture));

        _dayBar.InvalidateVisual();

        PeakWorkWeekText.Text = rows[0].PeakWindows;
        PeakWeekendText.Text = rows[5].PeakWindows;

        SetPeaksTile(inPeak: _balance.Peak.InPeak);

        PanelLook.Tone(PeakText, TrayStatus.PeakTone(_balance.Peak.InPeak));
    }

    /// <summary>Разложить состояние по строкам и кнопкам. Ничего не читает — только то, что уже есть.</summary>
    private void Render()
    {
        if (_busy)
        {
            RenderBusy();
            return;
        }
        // НЕ ЗАНЯТО — шарик на месте, дуга вердикта снята (и не крутится впустую).
        StopSpinner();
        StopVerdictArc();
        RenderServerRow();
        RenderAddressRow();
        RenderLogRow();
        RenderBalance();
        RenderFoundServers();
        SetQuietTiles(quiet: false);

        // ПЛИТКИ РАЗЛОЖЕНЫ — своего фокуса у них нет; состояние известно СВЕЖИМ.
        // Состояние разложено — оно известно СВЕЖИМ. Сообщаем об этом ТОЛЬКО здесь, а не в ветке
        // «идёт действие»: в ней состояние ещё не устоялось, и красить значок в «работает» рано.
        StateRendered?.Invoke();
    }

    /// <summary>
    /// ЗАНЯТОСТЬ: окно говорит, что панель работает, и не даёт нажать ничего, что её потревожит.
    /// </summary>
    private void RenderBusy()
    {
        // F7 (слово владельца 29.11.2026): выбор агента НЕДОСТУПЕН, пока идёт остановка/запуск/
        // обновление, как и прочие двери. Причина — словами в подсказке и в доступном описании:
        // недоступный орган без причины читается как поломка.
        AgentBox.IsEnabled = false;
        PanelToolTip.Set(AgentBox, PanelStrings.TipServerBusy);
        AutomationProperties.SetHelpText(AgentBox, PanelStrings.TipServerBusy);
        // СКУДНЫЕ ПЛИТКИ — только у ОБЩЕЙ занятости (запуск/ремонт). При персональной
        // остановке/перезапуске остальное окно не получает общего busy и остаётся читаемым.
        if (_personalBusyButton is null) SetQuietTiles(quiet: true);

        ServerStatusText.Text = _busyText;
        ServerDetailText.Text = PanelStrings.ServerStartingDetail;
        // ⚠️ ЗАГОЛОВОК В ЗАНЯТОСТИ НЕ КРАСИТСЯ ТОНОМ (макет `main-busy.html`): слово «идёт»
        // остаётся текстом, а о ходе говорит индикатор рядом — движение и цвет в одном месте.
        //
        // t82 (решение владельца 05.12.2026): у ОСТАНОВКИ и ПЕРЕЗАПУСКА индикатор один —
        // вращающаяся ДУГА на месте точки вердикта; значки кнопок статичны. У ОБЩЕЙ занятости
        // (запуск/ремонт/обновление) по-прежнему жёлтая дужка на месте шарика — её не трогаем.
        if (_personalBusyButton is null)
        {
            StopVerdictArc();
            StartSpinner();
        }
        else
        {
            ServerSpinner.IsVisible = false;
            ServerDot.IsVisible = false;
            StartVerdictArc();
        }

        PanelLook.Tone(ServerDetailText, TrayTone.Neutral);

        StartServerButton.IsEnabled = false;
        RestartServerButton.IsEnabled = false;
        StopServerButton.IsEnabled = false;
        DetachServerButton.IsVisible = false;
        FoundServerPanel.IsVisible = false;

        RepairEngineButton.IsEnabled = false;
        RepairEngineButton.IsVisible = false;
        SharedEngineNoteText.IsVisible = false;
        RecoverOwnServerButton.IsVisible = false;
        RefreshBalanceButton.IsEnabled = false;

        // Причина у всех одна: панель занята, и до конца работы сервер не трогается.
        PanelToolTip.Set(StartServerButton, PanelStrings.TipServerBusy);
        PanelToolTip.Set(RestartServerButton, PanelStrings.TipServerBusy);
        PanelToolTip.Set(StopServerButton, PanelStrings.TipServerBusy);
        PanelToolTip.Set(RefreshBalanceButton, PanelStrings.TipRefreshBalanceBusy);
    }

    /// <summary>
    /// СТРОКА «СЕРВЕР DSH»: главное состояние, слова о поломке и ОДНО главное действие.
    ///
    /// **BROKEN — оба честных пути на виду** (t33): «Переустановить» — главное действие, а
    /// «Запустить на общей установке» — вторая дверь с предупреждением ДО щелчка. Своего сервера
    /// у панели в этом положении нет, и «Запустить» молча поднимало бы чужой.
    /// </summary>
    private void RenderServerRow()
    {
        var broken = _server?.EngineBroken == true;
        var sharedNote = broken ? _server!.SharedEngineNote : string.Empty;

        // КРУПНАЯ СТРОКА: своё положение — своими словами.
        if (_model.NotStartedByPanel)
        {
            ServerStatusText.Text = _model.NotStartedByPanelTitle;
            ServerDetailText.Text = _model.NotStartedByPanelNote;
        }
        else if (broken)
        {
            ServerStatusText.Text = PanelStrings.SrvEngineBrokenMark;
            ServerDetailText.Text = _server!.EngineBrokenText;
        }
        else
        {
            // ADOPTED — ОДНА КОРОТКАЯ ФРАЗА В СВЁРНУТОЙ СТРОКЕ (DEF-237): три предложения
            // «панель не ставила…» уходят в разворот (ServerSections), и строка перестаёт быть
            // 143 px. Фраза — та же, что у работающего сервера; отличие adopted видно в развороте
            // и по кнопке «Отвязаться» (она есть только у встроенного).
            var adopted = _server is not null
                && _model.Owner == ServerOwner.Adopted
                && _model.State.Presence == ServerPresence.Running;

            ServerStatusText.Text = adopted ? PanelStrings.ServerRunning : _model.StatusText;
            // ВЕРДИКТ ПРИ ПАДЕНИИ — ОДНА КОРОТКАЯ ПРИЧИНА (t85/t86, макет `main-crash`):
            // под заголовком «Сервер завершился: код выхода N», полный хвост — в подсказке.
            RenderVerdictSay(adopted);
            ServerDetailText.IsVisible = !adopted;
        }

        // ЦВЕТ: тон несёт КРУЖОК — та же роль, что у огонька в меню значка; СЛОВО вердикта
        // остаётся текстом (`--text`), как в утверждённом макете T3: там `.verdict__text` цвета
        // не имеет, а тон виден точкой и (у плохого) красной подписью. Красить 24-й заголовок
        // тоном значило бы и говорить цветом, и кричать им.
        var tone = broken
            ? TrayTone.Bad
            : TrayStatus.ServerTone(_server is not null, _model.State.Presence);

        PanelLook.Tone(ServerDot, tone);
        // ПРЕДУПРЕЖДЕНИЕ ОБ ОБЩЕМ СЕРВЕРЕ — ДО ЩЕЛЧКА, версия и путь маской (t33).
        SharedEngineNoteText.Text = sharedNote;
        SharedEngineNoteText.IsVisible = sharedNote.Length > 0;
        PanelLook.Tone(SharedEngineNoteText, TrayTone.Warning);

        NotStartedByPanelText.Text = _model.NotStartedByPanelNote;
        NotStartedByPanelText.IsVisible = false;   // фраза уже стоит подписью крупной строки

        // ОТКАЗ ЗАПИСИ ЖУРНАЛА — постоянной строкой (A-4/S16).
        var logFailure = PanelLog.Failure ?? string.Empty;
        PanelLogFailureText.Text = logFailure;
        PanelLogFailureText.IsVisible = logFailure.Length > 0;
        PanelLook.Tone(PanelLogFailureText, TrayTone.Warning);

        // ПОДПИСИ И ЗНАЧКИ КНОПОК — по состоянию, одним движением каждое.
        if (broken)
        {
            WithIcon(StartServerButton, PanelGlyph.External, PanelStrings.MainSharedEngineButton);
            SetPrimary(StartServerButton, false);
            SetPrimary(RepairEngineButton, true);
        }
        else
        {
            WithIcon(StartServerButton, PanelGlyph.Play, _model.StartButtonText);
            SetPrimary(StartServerButton, true);
            SetPrimary(RepairEngineButton, false);
        }

        // ПОДПИСЬ МЕНЯЕТСЯ, ЗНАЧОК ОСТАЁТСЯ (слово 29.11.2026): WithIcon держит и то, и другое.
        WithIcon(StopServerButton, PanelGlyph.Stop, _model.StopButtonText);
        WithIcon(RestartServerButton, PanelGlyph.Restart, _model.RestartButtonText);

        // ОДНО ГЛАВНОЕ ДЕЙСТВИЕ ПО СОСТОЯНИЮ: «Остановить» ⇄ «Запустить» (в BROKEN — ремонт).
        var canStop = _model.CanStop;
        // ⚠️ «ЗАПУСТИТЬ» НЕ ПОКАЗЫВАЕТСЯ, КОГДА СЕРВЕР РАБОТАЕТ (C2-b, t45): в положении «сервер
        // поднят не панелью» главное действие — «Поднять свой сервер заново», а «Запустить»
        // рядом с РАБОТАЮЩИМ сервером обещало бы действие, которого нет (в BROKEN сервер не работает,
        // и там этот путь — «Запустить на общей установке»).
        var running = _model.State.Presence == ServerPresence.Running;
        StartServerButton.IsVisible = !running;
        StopServerButton.IsVisible = canStop;

        // ЗАЛИВКА ГЛАВНЫМ — У ГЛАВНОГО ДЕЙСТВИЯ СОСТОЯНИЯ, и она одна: «Запустить» (или
        // «Переустановить» в поломке, или «Поднять заново» у чужого сервера). «Остановить»
        // и «Перезапустить» в макете T3c — КОНТУРНЫЕ (`.btn`): гашение и перезапуск не
        // самое желанное действие окна, и залитая кнопка звала бы нажать именно её.
        SetPrimary(RecoverOwnServerButton, true);
        RestartServerButton.IsVisible = true;

        StartServerButton.IsEnabled = broken
            ? _model.CanStart && sharedNote.Length > 0
            : _model.CanStart;

        RepairEngineButton.IsVisible = broken;
        RepairEngineButton.IsEnabled = !_busy;
        // СВЕРИТЬ СОСТАВ — только когда панель свободна: это операция с тем же сервером.
        RestartServerButton.IsEnabled = _model.CanRestart;
        StopServerButton.IsEnabled = canStop;

        DetachServerButton.Content = _model.DetachButtonText;
        DetachServerButton.IsVisible = _model.CanDetach;

        RecoverOwnServerButton.Content = _model.RecoverOwnServerButtonText;
        RecoverOwnServerButton.IsVisible = _model.CanRecoverOwnServer && !_busy;

        // ⚠️ ДВЕРЬ ЖУРНАЛА ЗДЕСЬ БОЛЬШЕ НЕ ГАСИТСЯ И НЕ ПРЯЧЕТСЯ: она постоянная, а её доступность
        // считает `RenderLogDoor` по НАЛИЧИЮ ФАЙЛА (t86/t87, макет). Гасить её по занятости окна
        // значило бы объявлять «журнала нет», когда он есть.

        // ВЕРДИКТ ЖДЁТ ВЫБОРА АГЕНТА, А НЕ ДВЕРИ: пути к странице агента из главного окна
        // больше нет (T3c, слово владельца 28.11.2026) — страница живёт в настройках,
        // а второй вход был бы вторым способом делать то же самое.

        PanelToolTip.Set(StartServerButton, StartTip());
        PanelToolTip.Set(RestartServerButton, RestartTip());
        PanelToolTip.Set(StopServerButton, StopTip());
        PanelToolTip.Set(RecoverOwnServerButton, PanelStrings.TipRecoverOwnServerButton);

        // Подсказка «Отвязаться» — постоянная: у этого действия одна цена и один смысл.
        PanelToolTip.Set(DetachServerButton, PanelStrings.TipDetachServerButton);

    }

    /// <summary>
    /// СТРОКА «АДРЕС»: адрес и ответ панели. Все неисправные положения отмечены шариком
    /// со словом рядом — «не отвечает», «порт занят», «порт свободен».
    /// </summary>
    private void RenderAddressRow()
    {
        var state = _model.State;
        var presence = state.Presence;
        var port = state.Port;

        var running = presence == ServerPresence.Running;
        // ДВЕРЬ ЕСТЬ ТОЛЬКО ТАМ, ГДЕ ЕСТЬ ЧТО ОТКРЫВАТЬ (макет: в error/empty/crash её нет вовсе).
        OpenAddressButton.IsVisible = running;
        OpenAddressButton.IsEnabled = running;
        if (running)
        {
            AddressStatusText.Text = "127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
            AddressDetailText.Text = PanelStrings.DetailsAnswersYes;
            ToolTip.SetTip(AddressDetailText, null);
            AddressDot.IsVisible = false;
            PanelLook.ValueTone(AddressStatusText, TrayTone.Good);
            PanelLook.Tone(AddressDetailText, TrayTone.Neutral);
            return;
        }

        AddressStatusText.Text = presence == ServerPresence.BusyByOther
            ? PanelStrings.ServerForeign
            : PanelStrings.DetailsAnswersNo;

        // `ServerState.Detail` у непрочитанного состояния — ПУСТО (null): «не смотрели» ≠ «пустая улика».
        var detail = state.Detail ?? string.Empty;

        // В ПЛИТКЕ — ОДНА КОРОТКАЯ ПРИЧИНА (t78): полный хвост лога живёт в подсказке и журнале.
        var full = detail.Length > 0 ? detail : PanelStrings.SrvPortFree;
        var shortReason = state.Crash is { } crash
            ? ServerCrashText.ShortCodeLine(crash)
            : FirstAddressReason(full);

        AddressDetailText.Text = shortReason;

        if (full.Length > shortReason.Length)
            PanelToolTip.Set(AddressDetailText, full);
        else
            ToolTip.SetTip(AddressDetailText, null);

        var tone = presence == ServerPresence.BusyByOther ? TrayTone.Warning : TrayTone.Bad;

        AddressDot.IsVisible = true;
        PanelLook.Tone(AddressDot, tone);
        PanelLook.ValueTone(AddressStatusText, tone);
        PanelLook.Tone(AddressDetailText, TrayTone.Neutral);
    }

    /// <summary>
    /// КОРОТКАЯ ПРИЧИНА ДЛЯ ПЛИТКИ: первая строка, обрезанная по границе СЛОВА (t78).
    /// Полный текст остаётся в подсказке; обрезка посреди слова запрещена.
    /// </summary>
    private static string FirstAddressReason(string text)
    {
        var line = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')[0].Trim();
        const int max = 52;

        if (line.Length <= max) return line;

        var cut = line.LastIndexOf(' ', max);
        if (cut < 24) cut = max;

        return line[..cut].TrimEnd(' ', ',', ';', ':') + "…";
    }

    /// <summary>
    /// СТРОКА «ЖУРНАЛ»: имя файла, его вес, сколько файлов панели хранится и сколько весит ВЕСЬ
    /// журнал под <c>state\</c> (t9, аудит §8.3). Числа и пределы приходят из домена
    /// (<see cref="LogHousekeeping"/>), окно их не выдумывает. Раскладка плитки не меняется —
    /// меняются только числа в этой строке.
    /// </summary>
    private void RenderLogRow()
    {
        var path = PanelLogPath();

        // ДВЕРЬ ЖУРНАЛА — ПОСТОЯННАЯ: доступность по тому же пути, что и строки плитки (t86/t87).
        RenderLogDoor(path);

        if (path.Length == 0)
        {
            LogStatusText.Text = PanelStrings.IssueNoLog;
            LogSizeText.Text = string.Empty;
            LogFilesText.Text = string.Format(
                CultureInfo.CurrentCulture, PanelStrings.DetailsLogFilesRowFormat, 0, PanelLog.MaxFiles);
            PanelLook.Tone(LogStatusText, TrayTone.Warning);
            PanelLook.Tone(LogFilesText, TrayTone.Neutral);

            // ПОДСКАЗКИ НЕТ: журнала нет — «всего журналов» сказать нечем (нет чисел — нет строки).
            SetLogTotalTip(string.Empty);
            return;
        }

        LogStatusText.Text = Path.GetFileName(path);
        PanelLook.ValueTone(LogStatusText, TrayTone.Neutral);

        var facts = LogHousekeeping.Inspect(path);

        // ДВЕ СТРОКИ КАК В МАКЕТЕ: «Размер — 12,4 МБ» и «Файлов — 3 из 3». Числа — из домена
        // (`LogHousekeeping.Inspect`), окно их не считает; размер не прочитан — строка пустая,
        // а не «0 Б» (пустое значение честнее выдуманного нуля).
        LogSizeText.Text = facts.PanelBytes > 0 ? BackupFormat.Size(facts.PanelBytes) : string.Empty;
        LogFilesText.Text = string.Format(
            CultureInfo.CurrentCulture, PanelStrings.DetailsLogFilesRowFormat, facts.PanelFiles, facts.PanelCapacity);
        PanelLook.Tone(LogSizeText, TrayTone.Neutral);
        PanelLook.Tone(LogFilesText, TrayTone.Neutral);

        // ВЕСЬ ЖУРНАЛ (все семьи под state\) — В ПОДСКАЗКУ ПЛИТКИ, а не третьей строкой: третья
        // строка меняла бы высоту плитки (макет — две).
        SetLogTotalTip(string.Format(
            CultureInfo.CurrentCulture, PanelStrings.DetailsLogTotalFormat, BackupFormat.Size(facts.AllBytes)));
    }

    /// <summary>
    /// ПОДСКАЗКА ПЛИТКИ «ЖУРНАЛ»: сколько весит ВЕСЬ журнал под `state\` словом домена
    /// (<see cref="PanelStrings.DetailsLogTotalFormat"/>). Пусто — подсказки нет (нечего сказать).
    /// </summary>
    private void SetLogTotalTip(string text)
    {
        if (text.Length > 0) PanelToolTip.Set(LogTile, text);
        else ToolTip.SetTip(LogTile, null);
    }

    /// <summary>Файл журнала панели — пусто, если прогон идёт без корня (съёмка, проверка без панели).</summary>
    private string PanelLogPath()
    {
        // ШОВ ТОЛЬКО ДЛЯ ПРОВЕРОК (t86/t87): `RunContext` в прогоне проверок не установлен и
        // устанавливается один раз на процесс — без шва «журнал есть» было бы нечем показать.
        if (JournalPathForTests is { } seam) return seam();

        try
        {
            return RunContext.Current.Paths.LogFile;
        }
        catch (InvalidOperationException)
        {
            return string.Empty;
        }
    }



    // ---------------------------------------------------------------- мелкие органы вида

    /// <summary>
    /// ШАРИК СОСТОЯНИЯ: КРУГ, а не скруглённый квадрат. 12 точек — основной (один на окно),
    /// 8 — пометки в строках (`design-itog4.md` §2 п. 1). Рядом всегда слово: цвет — не
    /// единственный носитель смысла.
    /// </summary>
    private static Border Dot(double size, TrayTone tone, string name)
    {
        var dot = new Border
        {
            Name = name,
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            VerticalAlignment = size >= 12 ? VerticalAlignment.Top : VerticalAlignment.Center,
            Margin = size >= 12 ? new Thickness(0, 4, 0, 0) : new Thickness(0, 0, 4, 0),
        };

        PanelLook.Tone(dot, tone);

        return dot;
    }

    /// <summary>
    /// ТЕКСТ ОКНА С РОЛЬЮ ВИДА: имя для связки и проверок и класс роли из утверждённых токенов
    /// (`panelVerdict` 24, `panelValue` 20, `panelValueMono` 16 моно, `panelSay` 14, `panelQuiet` 12).
    /// Числа кеглей здесь нет намеренно: их знает один `App.axaml`.
    /// </summary>
    private static TextBlock Text(string name, string role)
    {
        var block = new TextBlock { Name = name, TextWrapping = TextWrapping.Wrap };
        block.Classes.Add(role);

        return block;
    }

    /// <summary>Подпись под значением: 12 точек, класс `hint` — один размер на всю панель.</summary>
    private static TextBlock Hint(string name)
    {
        var block = new TextBlock { Name = name, TextWrapping = TextWrapping.Wrap };
        block.Classes.Add("hint");

        return block;
    }

    /// <summary>
    /// ЖЁЛТАЯ ДУЖКА ЗАНЯТОСТИ: незамкнутое кольцо 12 точек, которое крутит окно.
    /// Тон — внимание (#A87A08 у палитры), тот же, что у жёлтого шарика.
    /// </summary>
    private Control Spinner()
    {
        var spinner = new PathIcon
        {
            Name = "ServerSpinner",
            Data = Geometry.Parse("M6,0.9 A5.1,5.1 0 1 1 1.4,7.4"),
            Width = 12,
            Height = 12,
            IsVisible = false,
            RenderTransform = _spinnerRotation,
            RenderTransformOrigin = RelativePoint.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 4, 0, 0),
        };

        PanelLook.Tone(spinner, TrayTone.Warning);

        return spinner;
    }

    /// <summary>
    /// ДУГА ВЕРДИКТА (t82): 3/4 оборота, 16×16, штрих 2, круглые концы. Цвет — роль заливки хода
    /// (ставит `App.axaml`: светлая #2457F5, тёмная #4A72FF). Декоративная: в доступности не
    /// участвует (`AccessibilityView.Raw`) — состояние объявляют слова вердикта.
    /// </summary>
    private Avalonia.Controls.Shapes.Path ArcGlyph()
    {
        var arc = new Avalonia.Controls.Shapes.Path
        {
            Name = "VerdictArc",
            Data = Geometry.Parse("M8 1.5a6.5 6.5 0 1 0 6.5 6.5"),
            Width = 16,
            Height = 16,
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            IsVisible = false,
            IsHitTestVisible = false,
            RenderTransform = _arcRotation,
            RenderTransformOrigin = RelativePoint.Center,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        AutomationProperties.SetAccessibilityView(arc, AccessibilityView.Raw);

        return arc;
    }


    /// <summary>
    /// ОДИН ШАГ ВРАЩЕНИЯ — ИМЕННО ТО, ЧТО ДЕЛАЕТ ТАЙМЕР. Отдельной дверью, потому что в безоконном
    /// прогоне часы диспетчера СТОЯТ (замер t45: DispatcherTimer на 50 мс за секунду даёт 0 тиков),
    /// и проверка иначе не отличила бы «крутится» от «нарисовано».
    /// </summary>
    internal void AdvanceSpinner() => _spinnerRotation.Angle = (_spinnerRotation.Angle + SpinnerStep) % 360;

    /// <summary>Угол дужки — для проверок «она правда крутится, а не нарисована».</summary>
    internal double SpinnerAngleForTests => _spinnerRotation.Angle;

    /// <summary>Вращение сейчас идёт (таймер занятости пущен).</summary>
    internal bool SpinnerRunning => _spinnerTimer is { IsEnabled: true };

    /// <summary>ПУСК И ОСТАНОВКА ВРАЩЕНИЯ. Таймер — только на время операции: в покое окно не тратит
    /// ни одного такта на анимацию (и проверка не ждёт вечно).</summary>
    private void StartSpinner()
    {
        ServerSpinner.IsVisible = true;
        ServerDot.IsVisible = false;

        _spinnerTimer ??= UiThread.NewTimer(TimeSpan.FromMilliseconds(100));
        if (_spinnerTimer is null || _spinnerTimer.IsEnabled) return;

        _spinnerTimer.Tick += (_, _) => AdvanceSpinner();
        _spinnerTimer.Start();
    }

    /// <summary>Операция кончилась — шарик вернулся на место, вращение остановлено.</summary>
    private void StopSpinner()
    {
        ServerSpinner.IsVisible = false;
        ServerDot.IsVisible = true;

        if (_spinnerTimer is { IsEnabled: true }) _spinnerTimer.Stop();
    }

    /// <summary>
    /// ВРАЩЕНИЕ САМОГО ЗНАЧКА ОБНОВЛЕНИЯ (t79): без подмены на дужку и без таймера —
    /// анимация живёт только пока Busy у настоящей операции, в покое снимается.
    /// </summary>
    private void SetBalanceSpinning(bool on)
    {
        if (_balanceSpinning == on) return;

        _balanceSpinning = on;

        PanelLog.Write(LogEvent.Info(LogCode.UiSpin, on ? "вращение значка баланса начато" : "вращение значка баланса остановлено")
            .With("icon", "balance")
            .With("angle", _balanceRotation.Angle.ToString("F1", CultureInfo.InvariantCulture))
            .Format(DateTimeOffset.Now));

        if (on)
        {
            _balanceRotation.Angle = 0;
            _balanceSpinCancel = new CancellationTokenSource();
            _balanceSpin ??= SpinAnimation();
            // ⚠️ ЦЕЛЬ — ЗНАЧОК, А НЕ ТРАНСФОРМ (измерено 05.12.2026): для `RotateTransform.AngleProperty`
            // Avalonia берёт `TransformAnimator`, который приводит цель к `Visual` и сам читает её
            // `RenderTransform`. `RunAsync(_balanceRotation, …)` поэтому кидает `InvalidCastException`.
            StartSpinAnimation(_balanceSpin, RefreshBalanceIcon, _balanceSpinCancel.Token, ReportSpinFailure);
            return;
        }

        _balanceSpinCancel?.Cancel();
        _balanceSpinCancel?.Dispose();
        _balanceSpinCancel = null;
        _balanceRotation.Angle = 0;
    }

    /// <summary>
    /// ОДНА АНИМАЦИЯ ВРАЩЕНИЯ (t79/t81): 1 с на оборот, практически бесконечно долго.
    ///
    /// ⚠️ **ПОЧЕМУ НЕ `IterationCount.Infinite` (измерено 05.12.2026).** В Avalonia 12.1.3
    /// `Animation.RunAsync` на бесконечном счётчике ставит задаче исключение
    /// («Looping animations must not use the Run method») и только потом применяет анимацию.
    /// Вращение при этом шло, а падение задачи глоталось `_ =` — то есть отказ анимации
    /// и её успех выглядели одинаково. Практически бесконечное число оборотов оставляет
    /// поведение прежним, но делает задачу честной: упала — значит правда упала.
    /// </summary>
    private static Animation SpinAnimation() => new()
    {
        Duration = TimeSpan.FromSeconds(1),
        IterationCount = new IterationCount((ulong)long.MaxValue),
        Children =
        {
            new KeyFrame
            {
                Cue = new Cue(0d),
                Setters = { new Setter(RotateTransform.AngleProperty, 0d) },
            },
            new KeyFrame
            {
                Cue = new Cue(1d),
                Setters = { new Setter(RotateTransform.AngleProperty, 360d) },
            },
        },
    };

    /// <summary>
    /// ПОКАЗАТЬ И ЗАПУСТИТЬ ДУГУ ВЕРДИКТА (t82). Точку в это время прячет вызывающий —
    /// индикатор один. reduced-motion: дуга остаётся статичным сегментом 3/4, вращения нет.
    /// </summary>
    private void StartVerdictArc()
    {
        VerdictArc.IsVisible = true;

        // УЛИКА В ЖУРНАЛ (05.12.2026): живое «дуга не крутится» кадром снять нельзя — захват
        // живёт в процессе DSH, а перезапуск его гасит. Пишем сами: старт (с состоянием движения)
        // и стоп с углом — но стоп ТОЛЬКО если вращение было, иначе журнал забивается строкой
        // каждую секунду в покое (см. `StopVerdictArc`).
        PanelLog.Write(LogEvent.Info(LogCode.UiSpin, "вращение дуги вердикта начато")
            .With("icon", "verdict")
            .With("motion", DetailsView.MotionEnabled ? "on" : "off")
            .With("spinning", _arcSpinning ? "yes" : "no")
            .Format(DateTimeOffset.Now));

        if (!DetailsView.MotionEnabled)
        {
            // БЕЗ ДВИЖЕНИЯ ЧАСОВ НЕТ ВОВСЕ: дуга остаётся статичным сегментом 3/4, а таймер,
            // если он был пущен прошлой операцией, не тикает.
            if (_arcTimer is { IsEnabled: true }) _arcTimer.Stop();
            _arcSpinning = false;
            _arcRotation.Angle = 0;
            return;
        }

        if (_arcSpinning) return;

        // ЧАСЫ, А НЕ АНИМАЦИЯ: тот же шаг таймера, что у жёлтой дужки занятости, — он на живой
        // панели виден, а `Animation` на `RotateTransform.Angle` этого органа давала расчётный
        // угол без живых перерисовок (см. справку у `VerdictArc`).
        if (_arcTimer is null)
        {
            _arcTimer = UiThread.NewTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal);

            // У нитки нет диспетчера — часов нет: дуга остаётся статичной, а не «обещает» вращение.
            if (_arcTimer is null) return;

            _arcTimer.Tick += (_, _) => AdvanceVerdictArc();
        }

        if (_arcTimer.IsEnabled) return;

        _arcSpinning = true;
        _arcRotation.Angle = 0;
        _arcTimer.Start();
    }

    /// <summary>
    /// Дуга вердикта снята: операция кончилась или началась общая занятость.
    ///
    /// ⚠️ СТОП ПИШЕТСЯ В ЖУРНАЛ ТОЛЬКО КОГДА ВРАЩЕНИЕ БЫЛО (`_arcSpinning`). Прежняя запись шла
    /// на КАЖДОЙ перерисовке окна (раз в секунду), даже когда дуга не крутилась, — журнал
    /// наполнялся строками «остановлено» без единого запуска (замер владельца 05.12.2026).
    /// Остановка того, что не начиналось, — не событие.
    /// </summary>
    private void StopVerdictArc()
    {
        VerdictArc.IsVisible = false;

        if (_arcSpinning)
        {
            PanelLog.Write(LogEvent.Info(LogCode.UiSpin, "вращение дуги вердикта остановлено")
                .With("icon", "verdict")
                .With("angle", _arcRotation.Angle.ToString("F1", CultureInfo.InvariantCulture))
                .Format(DateTimeOffset.Now));
        }

        if (_arcTimer is { IsEnabled: true }) _arcTimer.Stop();

        _arcSpinning = false;
        _arcRotation.Angle = 0;
    }

    /// <summary>
    /// ОДИН ШАГ ДУГИ — ИМЕННО ТО, ЧТО ДЕЛАЕТ ТАЙМЕР. Отдельной дверью, потому что в безоконном
    /// прогоне часы диспетчера СТОЯТ (замер t45: 50-мс таймер за секунду даёт 0 тиков), и проверка
    /// иначе не отличила бы «крутится» от «нарисовано».
    /// </summary>
    internal void AdvanceVerdictArc() => _arcRotation.Angle = (_arcRotation.Angle + ArcStep) % 360;

    /// <summary>
    /// ПОЛОСА БАЛАНСА: показать на время обновления и снять после. Место в потоке занято ВСЕГДА,
    /// меняется только прозрачность — появление полосы не сдвигает ни одной строки плитки (t79).
    /// </summary>
    private void SetBalanceBarBusy(bool on)
    {
        if (_balanceBarBusy == on) return;

        _balanceBarBusy = on;

        if (!on)
        {
            _balanceBarSpinCancel?.Cancel();
            _balanceBarSpinCancel?.Dispose();
            _balanceBarSpinCancel = null;
            BalanceBusyBar.Phase = 0;
            BalanceBusyBar.Opacity = 0;
            return;
        }

        BalanceBusyBar.Opacity = 1;

        // reduced-motion: статичный сегмент 35 % у левого края — без бега (макет `final.css`).
        if (!DetailsView.MotionEnabled)
        {
            BalanceBusyBar.Phase = 0.25;
            return;
        }

        BalanceBusyBar.Phase = 0;
        _balanceBarSpinCancel = new CancellationTokenSource();
        _balanceBarSpin ??= BarAnimation();
        StartSpinAnimation(_balanceBarSpin, BalanceBusyBar, _balanceBarSpinCancel.Token, ReportSpinFailure);
    }

    /// <summary>
    /// БЕГ ПОЛОСЫ: фаза 0 → 1 за 1,4 с, ease-in-out (`cubic-bezier(.42,0,.58,1)`), цикл бесконечный.
    /// Практически бесконечный счётчик — по той же причине, что у <see cref="SpinAnimation"/>:
    /// `IterationCount.Infinite` с `RunAsync` в Avalonia 12.1.3 ставит задаче исключение.
    /// </summary>
    private static Animation BarAnimation() => new()
    {
        Duration = TimeSpan.FromSeconds(1.4),
        IterationCount = new IterationCount((ulong)long.MaxValue),
        Easing = new SplineEasing(0.42, 0, 0.58, 1),
        Children =
        {
            new KeyFrame
            {
                Cue = new Cue(0d),
                Setters = { new Setter(BusyBar.PhaseProperty, 0d) },
            },
            new KeyFrame
            {
                Cue = new Cue(1d),
                Setters = { new Setter(BusyBar.PhaseProperty, 1d) },
            },
        },
    };

    /// <summary>Вращение значка баланса идёт — для проверок без экрана.</summary>
    internal bool BalanceIconSpinning => _balanceSpinning;

    // УГОЛ ДЛЯ ПРОВЕРОК ДВИЖЕНИЯ, А НЕ ФЛАГА: флаг говорит «анимацию просили», угол — «значок едет».
    internal double BalanceIconAngle => _balanceRotation.Angle;

    /// <summary>ДУГА ВЕРДИКТА ВИДНА — для проверок без экрана (t82).</summary>
    internal bool VerdictArcVisible => VerdictArc.IsVisible;

    /// <summary>Дуга вердикта вращается: индикатор остановки/перезапуска один.</summary>
    internal bool VerdictArcSpinning => _arcSpinning;

    /// <summary>Угол дуги вердикта — проверка движения, а не флага.</summary>
    internal double VerdictArcAngle => _arcRotation.Angle;

    /// <summary>Полоса баланса ЗАНЯТА (видна): в покое ложь.</summary>
    internal bool BalanceBarBusy => _balanceBarBusy;

    /// <summary>Фаза бегущего сегмента: 0 — слева за дорожкой, 0,25 — стоит у левого края.</summary>
    internal double BalanceBarPhase => BalanceBusyBar.Phase;

    /// <summary>Бег полосы ЗАПУЩЕН: без движения (reduced-motion) занятость есть, а бега нет.</summary>
    internal bool BalanceBarAnimating => _balanceBarSpinCancel is not null;

    /// <summary>Последний отказ анимации — <c>null</c>, если анимация честно запустилась.</summary>
    internal Exception? LastSpinFailure => Volatile.Read(ref _lastSpinFailure);

    /// <summary>
    /// ЗАПУСТИТЬ ВРАЩЕНИЕ И НЕ ПРОГЛОТИТЬ ОТКАЗ. Прежний `_ = animation.RunAsync(target, …)` терял
    /// исключение задачи молча: «анимации нет» и «анимация есть» выглядели одинаково.
    /// Панель от отказа не падает (в бою это строка журнала), но перестаёт молчать.
    /// </summary>
    internal static void StartSpinAnimation(
        Animation animation, Animatable target, CancellationToken token, Action<Exception> onFailure)
    {
        ArgumentNullException.ThrowIfNull(animation);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(onFailure);

        Task task;

        try
        {
            task = animation.RunAsync(target, token);
        }
        catch (Exception error)
        {
            // Синхронный отказ (например, цель — не Visual) не должен уходить из щелчка наружу.
            onFailure(error);
            return;
        }

        _ = task.ContinueWith(
            faulted => onFailure(faulted.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    private void ReportSpinFailure(Exception error)
    {
        Volatile.Write(ref _lastSpinFailure, error);

        PanelLog.Write(LogEvent.Error(LogCode.UiOperationFailed, "вращение значка не запустилось")
            .With("op", "spin")
            .With("ex", error.GetType().Name)
            .With("msg", error.Message)
            .Format(DateTimeOffset.Now));
    }

    /// ЖЁЛТАЯ ПОМЕТКА «ниже порога»: плашка янтарного тона с той же краской, что у остальных
    /// предупреждений. Подложка — ТОТ ЖЕ цвет палитры с прозрачностью: отдельного оттенка
    /// подложки в теме нет, а подобранный на глаз на другой теме перестал бы читаться.
    /// </summary>
    private static Border WarningPlate(out TextBlock text)
    {
        var amber = Tray.TrayPalette.Circle(TrayTone.Warning);

        text = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        PanelLook.Tone(text, TrayTone.Warning);

        var plate = new Border
        {
            Name = "BalanceThresholdPlate",
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(8, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            IsVisible = false,
            Background = new SolidColorBrush(Color.FromUInt32((0x26u << 24) | amber)),
            Child = text,
        };

        AutomationProperties.SetName(plate, PanelStrings.DetailsThresholdLabel);

        return plate;
    }

    /// <summary>Маленькая дверь-кнопка (R5): своя мера, значок и слово.</summary>
    private static Button SmallDoor(string name)
    {

        var button = new Button { Name = name };
        button.Classes.Add("smallDoor");
        button.Classes.Add("rowAction");

        return button;
    }

    /// <summary>
    /// ДВЕРЬ-ЗНАЧОК В УГЛУ ПЛИТКИ (t86/t87, макет `.tiledoor`): клетка 26×26, значок 14 px,
    /// слово — в доступном имени и подсказке, а не на кнопке.
    ///
    /// **Почему не `SmallDoor` с подписью.** Макет оставил слова только у «Пиков»: у «Адреса» и
    /// «Журнала» двери — ЗНАЧКИ в той же клетке, что у «Обновить баланс». Видимой подписи нет,
    /// поэтому доступное имя ставится отдельным движением — иначе читалка объявила бы кнопку
    /// безымянной (DEF-038).
    /// </summary>
    private static Button TileDoorButton(string name, Control glyph)
    {
        ArgumentNullException.ThrowIfNull(glyph);

        var button = SmallDoor(name);

        // КЛЕТКА 26×26 — роль `panelIcon`, та же, что у «Обновить баланс»: не своё число.
        if (!button.Classes.Contains("panelIcon")) button.Classes.Add("panelIcon");

        button.Content = glyph;

        return button;
    }

    /// <summary>
    /// ЧТО ОТКРОЕТ ДВЕРЬ ЖУРНАЛА: файл, который называет плитка «Журнал».
    ///
    /// Своё падение панель помнит уликой (<see cref="EngineCrashEvidence"/>, t78) — открывается
    /// журнал ЭТОГО запуска сервера: в нём полный вывод, и он же последняя улика. Во всех
    /// остальных положениях — журнал панели: он есть всегда и именно он назван в плитке.
    /// </summary>
    private string JournalFile(string panelLogPath) =>
        _model.State.Crash is { LogFileExists: true, LogPath.Length: > 0 } evidence
            ? evidence.LogPath
            : panelLogPath;

    /// <summary>
    /// ДВЕРЬ «ОТКРЫТЬ ЖУРНАЛ» — ПОСТОЯННАЯ (t86/t87; макеты `main-works`, `main-crash`,
    /// `main-error`, `main-empty`): стоит в плитке всегда, а доступна ровно тогда, когда есть
    /// файл, который она откроет.
    ///
    /// **Недоступная дверь не молчит:** причина — и в подсказке, и в доступном имени (макет:
    /// «Открыть журнал: журнала этого запуска нет»). Ответов два, и они разные: файла этого
    /// запуска ещё нет или каталога состояния нет вовсе.
    /// </summary>
    private void RenderLogDoor(string panelLogPath)
    {
        var journal = JournalFile(panelLogPath);
        var exists = journal.Length > 0 && File.Exists(journal);

        OpenEngineLogButton.IsEnabled = exists;

        if (exists)
        {
            AutomationProperties.SetName(OpenEngineLogButton, PanelStrings.SrvEngineOpenLogButton);
            PanelToolTip.Set(OpenEngineLogButton, PanelStrings.SrvEngineOpenLogButton);
            return;
        }

        // ИМЯ — ПО МАКЕТУ: «Открыть журнал: <короткая причина>», короткая одна для обоих ответов;
        // подсказка уточняет, ПОЧЕМУ журнала нет (каталог состояния или сам файл).
        var shortReason = PanelStrings.SrvEngineLogMissingNote;
        var fullReason = panelLogPath.Length == 0 ? PanelStrings.SrvEngineLogNoStateNote : shortReason;

        AutomationProperties.SetName(
            OpenEngineLogButton,
            string.Format(CultureInfo.CurrentCulture, PanelStrings.AriaSrvEngineOpenLogMissingFormat, shortReason));

        PanelToolTip.Set(OpenEngineLogButton, fullReason);
    }

    /// <summary>
    /// ПОДПИСЬ ВЕРДИКТА: при падении — ОДНА короткая причина, полный хвост — в подсказке (t85/t86).
    ///
    /// **От какого случая.** Под вердиктом стояла простыня `ServerState.Detail`: весь хвост вывода
    /// сервера плюс «где улика». Она же была и подсказкой — то есть подсказки не было, а причина
    /// обрывалась посреди слова на первой же строке.
    ///
    /// **Теперь.** Слово одно и целиком: «Сервер завершился: код выхода N» (словарь, макет
    /// `main-crash`), а весь текст — в подсказке к нему и в журнале.
    /// </summary>
    private void RenderVerdictSay(bool adopted)
    {
        if (adopted)
        {
            ServerDetailText.Text = string.Empty;
            ToolTip.SetTip(ServerDetailText, null);
            return;
        }

        var full = _model.DetailText;
        var crash = _model.State.Crash;

        if (crash is null)
        {
            ServerDetailText.Text = full;
            ToolTip.SetTip(ServerDetailText, null);
            return;
        }

        ServerDetailText.Text = ServerCrashText.ShortCodeLine(crash);
        PanelToolTip.Set(ServerDetailText, full);
    }

    /// <summary>
    /// ПОСТАВИТЬ НА КНОПКУ ЗНАЧОК И ПОДПИСЬ — ОДНИМ ДВИЖЕНИЕМ.
    ///
    /// `Content` у кнопки ОДИН, и второе присваивание затирает первое: кнопка молча осталась бы
    /// без значка. Подпись НЕ заменяется значком — значение имеет и слово.
    ///
    /// ⚠️ ДОСТУПНОЕ ИМЯ — ЗДЕСЬ ЖЕ (DEF-038): `Content` — панель, и читалка экрана без
    /// `AutomationProperties.Name` объявила бы кнопку безымянной.
    /// </summary>
    private static PathIcon WithIcon(
        Button button, Geometry glyph, string text, bool underline = false, string? doorClass = null)
    {
        ArgumentNullException.ThrowIfNull(button);
        ArgumentNullException.ThrowIfNull(glyph);

        if (doorClass is not null && !button.Classes.Contains(doorClass)) button.Classes.Add(doorClass);

        var label = new TextBlock
        {
            Text = text ?? string.Empty,
            VerticalAlignment = VerticalAlignment.Center,
        };

        if (underline) label.TextDecorations = TextDecorations.Underline;

        var icon = new PathIcon
        {
            Data = glyph,
            Width = 13,
            Height = 13,
            VerticalAlignment = VerticalAlignment.Center,
        };

        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { icon, label },
        };

        AutomationProperties.SetName(button, text ?? string.Empty);
        return icon;
    }
    /// <summary>
    /// ИМЕНА ВСЕХ ОРГАНОВ ОКНА — В ОДНОЙ ОБЛАСТИ ИМЁН.
    ///
    /// **Зачем своя область, а не та, что сделала разметка.** `FindControl` ищет в области имён,
    /// и у органа, созданного КОДОМ, имени в ней нет — `FindControl` вернул бы null. То есть
    /// проверка «в здоровом состоянии кнопки ремонта нет» была бы зелёной ВСЕГДА, а связка не
    /// нашла бы кнопок. Зарегистрировать свои имена в готовую область нельзя: после разбора
    /// разметки она ЗАВЕРШЕНА («NameScope is completed, no further registrations are allowed»,
    /// замер t45). Поэтому окно заводит СВОЮ область и кладёт в неё ОБА набора — имена разметки
    /// и имена собранных кодом органов.
    /// </summary>
    private void RegisterNames()
    {
        var scope = new NameScope();

        var named = new Control[]
        {
            // --- имена разметки
            BackupsButton, SettingsButton,
            FoundServerPanel, FoundServerText, AdoptNoteText, AdoptServerButton, FoundServersList,
            MainContentScroll, MainContent, VerdictCard, VerdictMainHost, VerdictActionsHost,
            AddressTile, LogTile, BalanceTile, PeaksTile, FoundServerHost, BottomDoorsHost,
            AddressTileHost, LogTileHost, BalanceTileHost, PeaksTileHost, UnplacedDoorsHost,
            AddressDoorHost, LogDoorHost, BalanceDoorHost,

            // --- органы, собранные кодом
            ServerDot, ServerStatusText, ServerDetailText, SharedEngineNoteText,
            NotStartedByPanelText, PanelLogFailureText, ServerSpinner, VerdictArc,
            BalanceBusyBar,
            StartServerButton, RepairEngineButton, RestartServerButton, StopServerButton,
            DetachServerButton, RecoverOwnServerButton, OpenEngineLogButton,
            AddressDot, AddressStatusText, AddressDetailText, OpenAddressButton,
            LogStatusText, LogSizeText, LogFilesText,
            BalanceDot, BalanceStatusText, BalanceDetailText, BalanceThresholdPlate,
            BalanceThresholdValueText, BalanceCheckedText,
            RefreshBalanceButton, RefreshBalanceIcon, ActiveAgentLabel, AgentBox, AgentNoteText,
            PeakText, PeakNextText, PeakScheduleText, PeakProfileText, PeakButton,
            PeakWorkWeekText, PeakWeekendText,
        };

        foreach (var control in named)
        {
            if (!string.IsNullOrEmpty(control.Name)) scope.Register(control.Name!, control);
        }

        NameScope.SetNameScope(this, scope);
    }

    /// <summary>КОНТУРНАЯ КНОПКА ДЕЙСТВИЯ (макет T3c, `.btn`): белая с рамкой, без заливки.</summary>
    private static Button Ghost(Button button)
    {
        ArgumentNullException.ThrowIfNull(button);

        if (!button.Classes.Contains("panelGhost")) button.Classes.Add("panelGhost");

        return button;
    }

    /// <summary>
    /// ГЛАВНОЕ ДЕЙСТВИЕ ОКНА — ЗАЛИВКА ГЛАВНЫМ ЦВЕТОМ (макет T3, `.btn--primary`), и оно одно
    /// по состоянию (`SetPrimary` зовётся для «Запустить» ИЛИ «Переустановить»).
    ///
    /// ⚠️ Классы ВЗАИМОИСКЛЮЧАЮЩИЕСЯ: `panelGhost` и `panelAction` задают одни и те же
    /// свойства (подложка, чернила, рамка), и две роли на одной кнопке дали бы вид последней
    /// в файле, а не того, что решило состояние. Поэтому одна снимается, вторая ставится.
    /// </summary>
    private static void SetPrimary(Button button, bool on)
    {
        ArgumentNullException.ThrowIfNull(button);

        if (on)
        {
            button.Classes.Remove("panelGhost");
            if (!button.Classes.Contains("panelAction")) button.Classes.Add("panelAction");
            return;
        }

        button.Classes.Remove("panelAction");
        if (!button.Classes.Contains("panelGhost")) button.Classes.Add("panelGhost");
    }

    // ---- СБОРКА ПЛИТОК (макет T3) -------------------------------------------------------------

    /// <summary>
    /// ВЕРДИКТ. Слева — точка состояния, слово и объяснение; справа — СТОЛБЕЦ действий:
    /// главное действие состояния («Запустить», «Остановить», «Переустановить», «Поднять заново…»),
    /// под ним «Перезапустить», ниже — редкие двери (отвязать). Видимость переключает Render,
    /// а порядок задаёт эта сборка.
    /// </summary>
    private void BuildVerdict()
    {
        // ОДНА КЛЕТКА 16×16 НА ТРИ ВИДА (t82): в покое в ней точка 10 px, во время ОБЩЕЙ
        // занятости — жёлтая дужка, во время ОСТАНОВКИ/ПЕРЕЗАПУСКА — дуга 16 px. Клетка не
        // меняется между состояниями, поэтому заголовок не прыгает (макет C).
        var gutter = new Grid
        {
            Width = 16,
            Height = 16,
            VerticalAlignment = VerticalAlignment.Center,
        };
        gutter.Children.Add(ServerDot);
        gutter.Children.Add(ServerSpinner);
        gutter.Children.Add(VerdictArc);

        // ГОРИЗОНТАЛЬНАЯ СЕТКА, А НЕ StackPanel: в горизонтальной панели ребёнок меряется
        // БЕСКОНЕЧНОЙ шириной, и слово вердикта сжималось до короткой строки (замер: 143 px
        // при окне 620 — текст шёл по одной букве). Колонка `*` отдаёт слову весь остаток.
        // РАССТОЯНИЕ 12 МЕЖДУ КРУЖКОМ И СЛОВОМ — макет `.verdict__row { gap: 12 }`. Прежние 4
        // клеили точку к букве и читались как значок буквы, а не как огонёк состояния.
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        Grid.SetColumn(gutter, 0);
        head.Children.Add(gutter);
        Grid.SetColumn(ServerStatusText, 1);
        head.Children.Add(ServerStatusText);

        VerdictMainHost.Children.Add(head);

        // ПОДПИСЬ И ДВЕРЬ СВЕРКИ — В ОДНОЙ СТРОКЕ: отдельной строкой дверь добавляла карточке
        // высоту, а вердикт — самая дорогая полоса окна (в тесном состоянии из-за неё
        // содержимое не влезало в 764 и включалась прокрутка).
        var sayRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(ServerDetailText, 0);
        sayRow.Children.Add(ServerDetailText);


        VerdictMainHost.Children.Add(sayRow);

        // АКТИВНЫЙ АГЕНТ — ВЫПАДАЮЩИЙ СПИСОК (T3c, слово владельца 28.11.2026): агент задаёт
        // и баланс, и окна пика, поэтому выбор стоит в вердикте. Имена в списке — ДАННЫЕ из
        // `AgentCatalog`, ни одного выдуманного имени; список и запись выбора — тот же шов,
        // что у настроек (`AttachAgentChoice`), второго способа смены агента нет.
        var agentRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*") };

        ActiveAgentLabel.VerticalAlignment = VerticalAlignment.Center;
        ActiveAgentLabel.Classes.Add("panelKey");
        Grid.SetColumn(ActiveAgentLabel, 0);
        agentRow.Children.Add(ActiveAgentLabel);

        AgentBox.VerticalAlignment = VerticalAlignment.Center;
        // МЕРА ПОЛЯ — из макета T3c (`.sel`: 150×26, кегль 12): роль `panelSelect` в App.axaml.
        if (!AgentBox.Classes.Contains("panelSelect")) AgentBox.Classes.Add("panelSelect");
        AgentBox.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(AgentBox, 1);
        agentRow.Children.Add(AgentBox);

        // ⚠️ ДВЕРИ «СВЕРИТЬ С НАБОРОМ» ЗДЕСЬ БОЛЬШЕ НЕТ — владелец убрал её из главного окна
        // (слово 28.11.2026, макет T3c `main-works.html`). В строке остаются подпись и список:
        // третьей колонки нет, и правый край вердикта отдан списку агента.

        VerdictMainHost.Children.Add(agentRow);

        // Пояснение к списку — ТОЛЬКО когда оно говорит о беде (сохранение не удалось):
        // постоянная подсказка «баланс и пики по нему» в макете T3c не показана.
        AgentNoteText.IsVisible = false;
        VerdictMainHost.Children.Add(AgentNoteText);
        VerdictMainHost.Children.Add(SharedEngineNoteText);
        VerdictMainHost.Children.Add(NotStartedByPanelText);
        VerdictMainHost.Children.Add(PanelLogFailureText);

        VerdictActionsHost.Children.Add(StartServerButton);
        VerdictActionsHost.Children.Add(RepairEngineButton);
        VerdictActionsHost.Children.Add(StopServerButton);
        VerdictActionsHost.Children.Add(RecoverOwnServerButton);
        VerdictActionsHost.Children.Add(DetachServerButton);
        VerdictActionsHost.Children.Add(RestartServerButton);
    }

    /// <summary>ПЛИТКА «АДРЕС»: адрес и ответ панели — парой «Ответ — слово».</summary>
    private void BuildAddressTile()
    {
        AddressTileHost.Children.Add(TileHead(PanelStrings.MainRowAddress, AddressDot));
        AddressTileHost.Children.Add(AddressStatusText);
        AddressTileHost.Children.Add(KeyRow(PanelStrings.DetailsAnswerLabel, AddressDetailText));

        // ДВЕРЬ — В СВОБОДНОМ УГЛУ, ПОВЕРХ СТРОК (макет `.tiledoor`): строки плитки она места не
        // занимает и ни одной из них не сдвигает.
        AddressDoorHost.Children.Add(OpenAddressButton);
    }

    /// <summary>
    /// ПЛИТКА «ЖУРНАЛ»: имя файла панели и ДВЕ строки ключ-значение (макет, t28) — «Размер» и
    /// «Файлов»; дверь — открыть журнал.
    /// </summary>
    private void BuildLogTile()
    {
        LogTileHost.Children.Add(TileHead(PanelStrings.MainRowLog));
        LogTileHost.Children.Add(LogStatusText);

        // ДВЕ СТРОКИ КЛЮЧ-ЗНАЧЕНИЕ — ОДНОЙ ГРУППОЙ, КАК `.kv` МАКЕТА: между собой они стоят плотно
        // (4), а не через восьмиточечный промежуток строк плитки; иначе плитка на узком месте
        // вырастает на точку и окно начинает прокручиваться (замер t28: 640×640, 593 против 592).
        var facts = new StackPanel { Spacing = 4 };
        facts.Children.Add(KeyRow(PanelStrings.DetailsLogSizeLabel, LogSizeText));
        facts.Children.Add(KeyRow(PanelStrings.DetailsLogFilesLabel, LogFilesText));
        LogTileHost.Children.Add(facts);
        // ДВЕРЬ — ПОВЕРХ СТРОК, В СВОБОДНОМ УГЛУ (макет `.tiledoor`), и ВСЕГДА: она постоянная.
        LogDoorHost.Children.Add(OpenEngineLogButton);
    }

    /// <summary>ПЛИТКА «БАЛАНС»: сумма, порог, пометка «ниже порога», когда прочитан и дверь обновления.</summary>
    private void BuildBalanceTile()
    {
        BalanceTileHost.Children.Add(TileHead(PanelStrings.BalanceTitle, BalanceDot));
        BalanceTileHost.Children.Add(BalanceStatusText);

        // ПОЛОСА ХОДА — МЕЖДУ ЧИСЛОМ И ПОРОГОМ, как `.balbar` макета. Она в потоке ВСЕГДА:
        // в покое непрозрачность 0, поэтому «обновлено» и кнопка не прыгают (t79).
        AutomationProperties.SetName(BalanceBusyBar, PanelStrings.BalanceRefreshRunning);
        BalanceTileHost.Children.Add(BalanceBusyBar);

        // ⚠️ НИЖНИЕ СТРОКИ НЕ ЗАХОДЯТ ПОД ДВЕРЬ (DEF-347): клетка 26×26 стоит в правом
        // нижнем углу поверх строк; при мультивалютной сумме строки опускаются в её полосу.
        // Резервируем 30 (26 + 4 — шаг шкалы) справа у порога, пометки, подписи и «обновлено»;
        // сумма выше по-прежнему занимает всю ширину и переносится, а плитка растёт по содержимому.
        const double doorReserve = 30;

        var thresholdRow = KeyRow(PanelStrings.DetailsThresholdLabel, BalanceThresholdValueText);
        thresholdRow.Margin = new Thickness(0, 0, doorReserve, 0);
        BalanceTileHost.Children.Add(thresholdRow);

        BalanceThresholdPlate.Margin = new Thickness(0, 0, doorReserve, 0);
        BalanceTileHost.Children.Add(BalanceThresholdPlate);

        BalanceDetailText.Margin = new Thickness(0, 0, doorReserve, 0);
        BalanceTileHost.Children.Add(BalanceDetailText);

        // ТИХАЯ СТРОКА СЛЕВА — ТОЛЬКО СЛОВО, БЕЗ ДВЕРИ: дверь «Обновить» стоит В УГЛУ ПЛИТКИ
        // (макет `.balrefresh`, как три соседние двери) и в строку «обновлено» не входит — иначе
        // она тянула строку вниз и расходилась с макетом по вертикали (t28).
        BalanceCheckedText.VerticalAlignment = VerticalAlignment.Center;
        BalanceCheckedText.Margin = new Thickness(0, 0, doorReserve, 0);
        BalanceTileHost.Children.Add(BalanceCheckedText);

        // ДВЕРЬ — ПОВЕРХ СТРОК, В ПРАВОМ НИЖНЕМ УГЛУ: та же клетка 26×26, что у соседних дверей.
        RefreshBalanceButton.Classes.Add("panelIcon");
        BalanceDoorHost.Children.Add(RefreshBalanceButton);
    }

    /// <summary>
    /// ПЛИТКА «ПИКИ» — широкая: состояние, срок, ШКАЛА СУТОК, окна по дням недели, тихая строка
    /// «проверено» и дверь в своё окно. Пик на экране — время, а не число: шкала показывает и окна,
    /// и где в них сейчас человек.
    /// </summary>
    private void BuildPeaksTile()
    {
        PeaksTileHost.Children.Add(TileHead(PanelStrings.MainRowPeaks));
        PeaksTileHost.Children.Add(PeakText);
        PeaksTileHost.Children.Add(PeakNextText);
        PeaksTileHost.Children.Add(DayScale());
        // ПОДПИСЬ СТРОКИ — «Пик: пн–пт» (макет `main-works`, слово владельца 23.11/28.11.2026):
        // префикс берётся из словаря (`PeakRowFormat`), а день — подстановка. Ключи дней остаются
        // ЗНАЧЕНИЕМ подстановки, а не подписью целиком (иначе из подписи пропадает «Пик:»).
        PeaksTileHost.Children.Add(KeyRow(PeakRow(PanelStrings.PeakDaysWorkWeek), PeakWorkWeekText));
        PeaksTileHost.Children.Add(KeyRow(PeakRow(PanelStrings.PeakDaysWeekend), PeakWeekendText));
        PeaksTileHost.Children.Add(PeakScheduleText);
        // ⚠️ СТРОКИ «дата из профиля сервера DSH: …» В ПЛИТКЕ НЕТ (макет T3c): факт остаётся
        // в окне «Пики и тарифы», где ему и место, а в главном он удлинял плитку без пользы.
        PeaksTileHost.Children.Add(PeakButton);
    }

    /// <summary>КАРТОЧКА НАЙДЕННОГО СЕРВЕРА: предложение, пояснение, кнопка и список находок.</summary>
    private void BuildFoundCard()
    {
        // КНОПКА СПРАВА ОТ ТЕКСТА (макет: `.found` — одна строка, кнопка справа): отдельной
        // строкой она добавляла карточке 30 точек, а в состоянии «найденный сервер» каждая
        // лишняя строка выбивала содержимое из 764 и включала прокрутку.
        var lines = new StackPanel { Spacing = 4 };
        lines.Children.Add(FoundServerText);
        lines.Children.Add(AdoptNoteText);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(lines, 0);
        grid.Children.Add(lines);

        AdoptServerButton.VerticalAlignment = VerticalAlignment.Center;
        AdoptServerButton.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(AdoptServerButton, 1);
        grid.Children.Add(AdoptServerButton);

        FoundServerHost.Children.Add(grid);
        FoundServerHost.Children.Add(FoundServersList);
    }

    /// <summary>
    /// ОРГАНЫ БЕЗ МЕСТА В УТВЕРЖДЁННОМ МАКЕТЕ (см. комментарий в разметке). Они живут и работают,
    /// но не показываются: своего места в макете у них нет, а своё место — это новый круг
    /// согласования, а не тихая правка вида.
    /// </summary>
    private void BuildUnplacedDoors()
    {
        // ЗДЕСЬ ПУСТО, И ЭТО НАРОЧНО: места без макета больше нет ни у одной двери. Выбор агента
        // стоит в вердикте (T3c), «Обновить» — иконкой в плитке баланса, «Открыть агента»
        // и «Настройки баланса» убраны по слову владельца. Хост оставлен, потому что окно
        // держит его в раскладке (`BottomDoorsHost` того же рода) и потому что сюда ляжет
        // следующая дверь, которой макет ещё не дал места.
    }

    // ---------------------------------------------------------------- мелкие части плиток

    /// <summary>Надпись плитки: КАПИТЕЛЬЮ, 12 — роль `panelLabel`.</summary>
    /// <remarks>
    /// Капитель — это ВИД, а не другое слово: в макете её делает `.tile__label { text-transform:
    /// uppercase }`, а у `TextBlock` Avalonia такого свойства нет. Словарь остаётся строгим
    /// («Адрес»), а на экран уходит то же слово в капители — так его и утвердил владелец в макете.
    /// </remarks>
    private static TextBlock Label(string text) => new()
    {
        Text = text.ToUpperInvariant(),
        Classes = { "panelLabel" },
    };

    /// <summary>Шапка плитки: необязательная пометка (шарик) и надпись.</summary>
    private static StackPanel TileHead(string labelText, params Control[] marks)
    {
        var head = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
        };

        foreach (var mark in marks) head.Children.Add(mark);
        head.Children.Add(Label(labelText));

        return head;
    }

    /// <summary>ПАРА «ПОДПИСЬ — ЗНАЧЕНИЕ»: подпись слева тихой, значение справа полужирным.</summary>
    private static Grid KeyRow(string key, TextBlock value)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };

        var label = new TextBlock { Text = key, Classes = { "panelKey" } };
        Grid.SetColumn(label, 0);
        row.Children.Add(label);

        value.TextAlignment = TextAlignment.Right;
        if (!value.Classes.Contains("panelKeyValue")) value.Classes.Add("panelKeyValue");
        Grid.SetColumn(value, 1);
        row.Children.Add(value);

        return row;
    }

    /// <summary>
    /// РАЗМЕР ЗНАЧЕНИЯ ПЛИТКИ: сумма — 20, слово — 16. Классы ролей объявлены в `App.axaml`,
    /// здесь только переключение: своего кегля окно не ставит.
    /// </summary>
    private static void SetValueSize(TextBlock block, bool numeric)
    {
        var wanted = numeric ? "panelValue" : "panelValueSmall";
        var other = numeric ? "panelValueSmall" : "panelValue";

        block.Classes.Remove(other);
        if (!block.Classes.Contains(wanted)) block.Classes.Add(wanted);
    }

    /// <summary>
    /// ШКАЛА СУТОК ЦЕЛИКОМ — плашка «сейчас», полоса (<see cref="PeakDayBar"/>) и 9 подписей часов
    /// под ней (макет: `.dayviews`; сверху 4 px до предыдущей строки, над полосой 18 px под плашку,
    /// под подписями ещё 4 px).
    /// </summary>
    private StackPanel DayScale()
    {
        var scale = new StackPanel
        {
            Spacing = 0,
            Margin = new Thickness(0, 4, 0, 0),
        };

        scale.Children.Add(_dayBar);

        // ПОДПИСИ — ОТДЕЛЬНЫМ ОРГАНОМ: 9 подписей ставятся по ДОЛЯМ ширины (первая — по левому краю,
        // последняя — по правому), а не по колонкам сетки: колонка центрировала бы подпись на 6,25 %,
        // и «09» не стояло бы над 09:00 (круг 13).
        scale.Children.Add(new PeakDayTicks { Margin = new Thickness(0, 4, 0, 0) });

        return scale;
    }

    /// <summary>
    /// ПОДПИСЬ СТРОКИ НЕДЕЛИ В ПЛИТКЕ ПИКОВ: «Пик: {день}». Слово — из словаря
    /// (<see cref="PanelStrings.PeakRowFormat"/>), день — подстановка
    /// (<see cref="PanelStrings.PeakDaysWorkWeek"/> / <see cref="PanelStrings.PeakDaysWeekend"/>).
    /// </summary>
    private static string PeakRow(string days) =>
        string.Format(CultureInfo.CurrentCulture, PanelStrings.PeakRowFormat, days);

    /// <summary>
    /// СКУДНОЕ СОСТОЯНИЕ ТРЁХ ПЛИТОК (макет: состояния «занято», «не запущен»): подложка чуть темнее
    /// и без тени. Меняется только ЦВЕТ — правило «состояние не меняет размер» действует и здесь.
    /// </summary>
    private void SetQuietTiles(bool quiet)
    {
        foreach (var tile in new[] { AddressTile, LogTile, BalanceTile })
        {
            if (quiet)
            {
                if (!tile.Classes.Contains("panelTileQuiet")) tile.Classes.Add("panelTileQuiet");
            }
            else
            {
                tile.Classes.Remove("panelTileQuiet");
            }
        }
    }

    /// <summary>ПИК ИДЁТ: кромка плитки в тон предупреждения — и в словах, и в цвете (макет).</summary>
    private void SetPeaksTile(bool inPeak)
    {
        if (inPeak)
        {
            if (!PeaksTile.Classes.Contains("panelTileInPeak")) PeaksTile.Classes.Add("panelTileInPeak");
            return;
        }

        PeaksTile.Classes.Remove("panelTileInPeak");
    }
}
