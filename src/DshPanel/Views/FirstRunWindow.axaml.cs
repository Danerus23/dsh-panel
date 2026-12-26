using System.Globalization;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using DshPanel.Server;
using DshPanel.Shell;

namespace DshPanel.Views;

/// <summary>Три состояния окна первого запуска (макет T8, страницы 01–03).</summary>
public enum FirstRunState
{
    /// <summary>Чего не хватает — как было: 560×424.</summary>
    Needs,

    /// <summary>Идёт настоящая подготовка/старт сервера: 560×360, кнопки недоступны.</summary>
    Preparing,

    /// <summary>Сервер не поднялся: 560×400, причина и «Проверить снова» — главное.</summary>
    Failed,
}


/// <summary>
/// ОКНО ПЕРВОГО ЗАПУСКА — «чего нет и что делать», один раз на профиль (A5, вариант «а»).
///
/// **От какого случая (находка C1 N-01, блокер).** Незнакомец ставил панель на чистую машину,
/// видел значок в трее и больше ничего: ни сервера DSH, ни ключа модели, ни объяснения, почему
/// ничего не работает. Полный мастер первой настройки (10 ч) — следующий цикл; здесь маленькое окно,
/// которое говорит ровно то, чего не хватает, и даёт ОДИН путь к исправлению.
///
/// **Чего окно не делает:** ничего не ставит, не заводит ключ, не поднимает сервер. Двери у него —
/// «открыть раздел „Обновление“» (там кнопка «Установить») и «Показать панель» (там карточка сервера
/// с причиной и кнопками); обе уводит вызывающий, окно только сообщает о щелчке.
///
/// ⚠️ **Строк не больше двух, и каждая — ответ на свой вопрос.** Логика строк живёт в
/// <see cref="FirstRunDecisions"/> и проверяется без окна; здесь только показ.
///
/// ⚠️ **Клавиатура — по норме диалогов Windows:** безопасное действие справа («Закрыть»),
/// <c>Esc</c> закрывает (<c>IsCancel</c>), ни одна кнопка не помечена <c>IsDefault</c> —
/// у окна нет «действия по Enter», и Enter не уводит человека в настройки.
/// </summary>
public partial class FirstRunWindow : Window
{
    /// <summary>Опознание окна для проверок и читалки (имя окна — его заголовок).</summary>
    public const string AutomationIdValue = "first-run";

    private IFirstRunFacts? _facts;

    /// <summary>
    /// СЕРВЕР, ЗА СОСТОЯНИЕМ КОТОРОГО ОКНО СЛЕДИТ (DEF-064). Подписка — на <see cref="IServerControl.Changed"/>,
    /// а не на таймер: окно обязано закрыться само, когда сервер ответил, и перерисоваться, когда
    /// наступила настоящая неудача, — без «Проверить снова».
    ///
    /// ⚠️ Снимается вместе с окном (<see cref="OnClosed"/>): мёртвый подписчик держал бы закрытое окно
    /// живым и будил бы его на каждую смену состояния.
    /// </summary>
    private IServerControl? _server;

    /// <summary>Последний прочитанный снимок фактов — нужен возврату из хода в состояние нехваток.</summary>
    private FirstRunFacts? _lastFacts;

    /// <summary>Идёт НАСТОЯЩАЯ операция — только тогда окно показывает ход и не закрывается.</summary>
    private bool _operationRunning;

    public FirstRunWindow()
    {
        InitializeComponent();

        Icon = PanelIcon.Window;

        // Подписи ставим СРАЗУ, а не только по просьбе: окно, построенное без наполнения,
        // не должно выглядеть пустым — так его видят проверки и так его мог бы увидеть человек.
        Title = PanelStrings.FirstRunTitle;
        // ЗАГОЛОВОК ПОВТОРЁН СТРОКОЙ В ТЕЛЕ — так велит шаблон диалога (метка тона, заголовок 20,
        // вступление): слово то же, нового нет.
        TitleText.Text = PanelStrings.FirstRunHeading;
        IntroText.Text = PanelStrings.FirstRunIntro;
        RecheckButton.Content = PanelStrings.FirstRunRecheckButton;
        CloseButton.Content = PanelStrings.FirstRunCloseButton;

        // РОЛИ КНОПОК — ТОТ ЖЕ ШОВ, ЧТО У ДИАЛОГОВ (t37): вторичные контурные 14/34,
        // главное действие — заливкой. У ошибки главным станет «Проверить снова» (ShowFailure).
        CloseButton.Classes.Add("panelSecondary");
        RecheckButton.Classes.Add("panelSecondary");
        DoorButton.Classes.Add("panelDialogPrimary");
        NeedsNote.Text = PanelStrings.FirstRunNeedsNote;

        PanelToolTip.Set(RecheckButton, PanelStrings.TipFirstRunRecheck);
        PanelToolTip.Set(CloseButton, PanelStrings.TipFirstRunClose);

        AutomationProperties.SetName(PreparingBar, PanelStrings.AriaOperationRunning);

        RecheckButton.Click += (_, _) => Recheck();
        CloseButton.Click += (_, _) => Close();
        DoorButton.Click += (_, _) => OpenDoor();

        // ОПОЗНАНИЕ ДЛЯ ПРОГОНА, а не для человека: по нему проверка находит окно и его органы.
        AutomationProperties.SetAutomationId(this, AutomationIdValue);
        AutomationProperties.SetAutomationId(RowOnePanel, "first-run-row-one");
        AutomationProperties.SetAutomationId(RowTwoPanel, "first-run-row-two");

        // До первой сверки окно не обещает строк, которых в нём нет.
        RowOneCard.IsVisible = false;
        RowTwoCard.IsVisible = false;
        DoorButton.IsVisible = false;
    }

    /// <summary>
    /// ЧЕЛОВЕК ПОПРОСИЛ ОТКРЫТЬ РАЗДЕЛ «ОБНОВЛЕНИЕ» — там кнопка «Установить».
    /// Окно само ничего не открывает и не решает: окна друг поверх друга не ставим, поэтому
    /// вызывающий сначала закрывает это окно, а потом открывает раздел.
    /// </summary>
    public event Action? UpdateSectionRequested;

    /// <summary>ЧЕЛОВЕК ПОПРОСИЛ ПОКАЗАТЬ ОКНО ПАНЕЛИ — там причина и кнопки запуска сервера.</summary>
    public event Action? PanelRequested;

    /// <summary>Строки, которые окно показывает сейчас (для журнала и проверок).</summary>
    public IReadOnlyList<FirstRunRowKind> Rows { get; private set; } = Array.Empty<FirstRunRowKind>();

    /// <summary>Что окно показывает сейчас: нехватки, ход подготовки или «не поднялся».</summary>
    public FirstRunState State { get; private set; } = FirstRunState.Needs;

    /// <summary>
    /// СТРОКА ЖУРНАЛА: окно показано и С ЧЕМ — названиями строк, словами словаря. Ни путей, ни
    /// значения ключа здесь нет и быть не может: в <c>{0}</c> уходят только заголовки строк.
    /// </summary>
    public string ShownLogLine => string.Format(
        CultureInfo.CurrentCulture,
        PanelStrings.FirstRunShownLogFormat,
        string.Join(", ", Rows.Select(TitleOf)));

    /// <summary>Заголовок строки по её виду — одно место и для окна, и для строки журнала.</summary>
    internal static string TitleOf(FirstRunRowKind kind) => kind switch
    {
        FirstRunRowKind.EngineMissing => PanelStrings.FirstRunServerMissingEngineTitle,
        FirstRunRowKind.ServerNotStarted => PanelStrings.FirstRunServerNotStartedTitle,
        FirstRunRowKind.KeyMissing => PanelStrings.FirstRunKeyMissingTitle,
        _ => PanelStrings.FirstRunKeyUnreadableTitle,
    };

    /// <summary>Что сказала последняя проверка: «ничего не изменилось» или пусто.</summary>
    public string RecheckText => RecheckLine.Text ?? string.Empty;

    /// <summary>Следит ли окно за сервером — для проверки подписки (DEF-064).</summary>
    internal bool WatchesServer => _server is not null;

    /// <summary>
    /// ДАТЬ ОКНУ ДВЕРЬ ФАКТОВ и показать то, что она говорит СЕЙЧАС. Дверь, а не запись фактов:
    /// кнопка «Проверить снова» обязана спросить истину заново, а не перерисовать прежний ответ.
    /// </summary>
    public bool Attach(IFirstRunFacts facts) => Attach(facts, snapshot: null, server: null);

    /// <summary>
    /// ДАТЬ ОКНУ ГОТОВЫЙ СНИМОК ФАКТОВ, дверь для повторной проверки и сервер для слежения (DEF-064).
    ///
    /// **Почему снимок приходит доводом, а не читается здесь.** Вызывающий уже прочитал факты для
    /// решения «показывать ли»; второе чтение в окне — это ровно тот дефект, от которого задача:
    /// между чтениями состояние успевает смениться, и окно рисуется пустым по непустому решению.
    ///
    /// Возвращает, есть ли окну что сказать: пустое окно не показывается и пустой строки журнала
    /// «окно первого запуска показано: » не оставляет.
    /// </summary>
    public bool Attach(IFirstRunFacts facts, FirstRunFacts? snapshot, IServerControl? server = null)
    {
        _facts = facts ?? throw new ArgumentNullException(nameof(facts));
        _server = server;

        if (snapshot is { } known) RenderFacts(known);
        else Refresh();

        // ПОДПИСКА — ЗДЕСЬ, а не в OnOpened: окно может быть наполнено и показано разными
        // вызовами, а подписка обязана быть ровно одна. Пустой снимок её тут же снимает —
        // окно, которое так и не показали, не оставляет мёртвого подписчика.
        Subscribe();

        // ПУСТОЙ СПИСОК — ГОВОРИТЬ НЕЧЕГО, кроме одного: идёт настоящая попытка. Тогда окно
        // показывает ХОД (макет 02), а не молчит: старт запустил вызывающий, и он "виден".
        if (Rows.Count > 0)
        {
            ApplyState();
            return true;
        }

        if (_server?.Starting == true)
        {
            ShowPreparing();
            return true;
        }

        Unsubscribe();
        return false;
    }

    /// <summary>Подписаться на смену состояния сервера — один раз, повторный вызов не плодит обработчиков.</summary>
    private void Subscribe()
    {
        if (_server is null) return;

        _server.Changed -= OnServerChanged;
        _server.Changed += OnServerChanged;
    }

    /// <summary>Снять подписку: делается и при закрытии окна, и когда говорить оказалось нечего.</summary>
    private void Unsubscribe()
    {
        if (_server is not null) _server.Changed -= OnServerChanged;
    }

    /// <summary>Перечитать факты и перерисовать строки. Возвращает то, что показано.</summary>
    public IReadOnlyList<FirstRunRowKind> Refresh()
    {
        RenderFacts(_facts?.Read() ?? FirstRunFacts.Unknown);
        return Rows;
    }

    /// <summary>Показать готовый снимок фактов — строки считает чистое решение, окно только рисует.</summary>
    private void RenderFacts(FirstRunFacts facts)
    {
        _lastFacts = facts;
        Rows = FirstRunDecisions.Rows(facts);
        Render(Rows, facts);
    }

    /// <summary>ОКНО ЗАКРЫЛОСЬ — СНЯТЬ ПОДПИСКУ. Мёртвый подписчик держал бы закрытое окно живым.</summary>
    protected override void OnClosed(EventArgs e)
    {
        Unsubscribe();

        _server = null;
        base.OnClosed(e);
    }

    /// <summary>
    /// СЕРВЕР СМЕНИЛ СОСТОЯНИЕ — ПЕРЕЧИТАТЬ ФАКТЫ И, ЕСЛИ ГОВОРИТЬ БОЛЬШЕ НЕЧЕГО, ЗАКРЫТЬСЯ.
    ///
    /// Это сторож, а не таймер: событие приходит, когда сервер ответил (тогда строки «чего нет»
    /// исчезают и окно закрывается) или когда попытка кончилась настоящей неудачей (тогда строка
    /// с причиной остаётся и обновляется на месте). Окно, открытое с пустым списком, не бывает:
    /// <see cref="Attach"/> не пускает.
    /// </summary>
    private void OnServerChanged()
    {
        // Событие могло прийти уже после закрытия: перерисовывать нечего, и закрывать нечего.
        if (!IsVisible) return;

        // ИДЁТ НАСТОЯЩАЯ ПОПЫТКА — показываем ход, а не «не поднялся» (DEF-064).
        if (_server?.Starting == true)
        {
            ShowPreparing();
            return;
        }

        if (Refresh().Count == 0)
        {
            Close();
            return;
        }

        ApplyState();
    }

    /// <summary>
    /// НАЖАТИЕ «ПРОВЕРИТЬ СНОВА»: перечитать и сказать СЛОВАМИ, что изменилось. Строка результата
    /// объявляется читалке (<c>LiveSetting="Polite"</c>), поэтому она говорит сама за себя, без
    /// «нажал — не нажал» в контексте.
    ///
    /// ⚠️ Слов «изменилось, но не всё» в таблице слов НЕТ, и выдумывать их инженеру нельзя: в этом
    /// случае строка остаётся пустой, а строки окна говорят сами. Это названо в отчёте, а не
    /// замаскировано чужой фразой.
    /// </summary>
    internal void Recheck()
    {
        if (State == FirstRunState.Preparing) return;

        // «СЕРВЕР НЕ ПОДНЯЛСЯ» — ЭТО ПОВТОР НАСТОЯЩЕЙ ОПЕРАЦИИ, а не перечитывание слов:
        // человек нажал «Проверить снова» после неудачи запуска и вправе ждать попытку.
        if (State == FirstRunState.Failed && _server is not null)
        {
            _ = RetryStartAsync();
            return;
        }

        var before = Rows;
        var after = Refresh();

        ApplyState();

        RecheckLine.Text = after.Count == 0
            ? PanelStrings.FirstRunRecheckOkLine
            : Same(before, after)
                ? PanelStrings.FirstRunRecheckSameLine
                : string.Empty;
    }

    /// <summary>
    /// ПОВТОРИТЬ ЗАПУСК СЕРВЕРА: настоящая операция в фоне, пока она идёт — состояние хода.
    /// СТОРОЖ — срок самого запуска (<c>MainWindow.StartTimeout</c>): окно своего таймера не заводит
    /// (CODE-RULES §1: таймер живёт только как часы живой операции, а не как её замена).
    /// </summary>
    private async Task RetryStartAsync()
    {
        if (_server is null || _operationRunning) return;

        ShowPreparing();
        _operationRunning = true;

        try
        {
            await Task.Run(() => _server.Start(MainWindow.StartTimeout));
        }
        catch (Exception)
        {
            // Путь запуска исключений не бросает; но окно не имеет права замолчать — причину
            // ниже дадут факты, а не текст исключения (в нём могли быть пути машины).
        }
        finally
        {
            _operationRunning = false;
        }

        if (Refresh().Count == 0)
        {
            Close();
            return;
        }

        ApplyState();
    }

    /// <summary>СОСТОЯНИЕ «ЧЕГО НЕ ХВАТАЕТ» (макет 01): 560×424, метка «внимание», двери видны.</summary>
    public void ShowNeeds()
    {
        State = FirstRunState.Needs;
        Height = 424;

        TitleText.Text = PanelStrings.FirstRunHeading;
        IntroText.Text = PanelStrings.FirstRunIntro;
        IntroText.IsVisible = true;
        PreparingPanel.IsVisible = false;
        RecheckLine.IsVisible = true;
        NeedsNote.IsVisible = true;

        SetTone(PanelTokens.WarnBgKey, PanelTokens.WarnKey, ToneTriangle);
        SetBrush(RowOneDot, PanelTokens.WarnDotKey);

        // КАРТОЧКА ОШИБКИ — ВЕРНУТЬ ОБЫЧНЫЕ ПОЛЯ: в состоянии отказа они плотнее (t57),
        // иначе следующее «нужно для работы» унаследовало бы отступ ошибки.
        RowOneCard.Margin = new Thickness(0);
        RowOneCard.Padding = new Thickness(12);
        SetBrush(RowOneDot, PanelTokens.WarnDotKey);

        CloseButton.IsEnabled = true;
        RecheckButton.IsEnabled = true;
        RecheckButton.Classes.Remove("panelDialogPrimary");
        if (!RecheckButton.Classes.Contains("panelSecondary")) RecheckButton.Classes.Add("panelSecondary");
        PanelToolTip.Set(RecheckButton, PanelStrings.TipFirstRunRecheck);

        if (_lastFacts is { } facts) Render(Rows, facts);
    }

    /// <summary>СОСТОЯНИЕ ХОДА (макет 02): 560×360, полоса, обе кнопки недоступны с причиной.</summary>
    public void ShowPreparing()
    {
        State = FirstRunState.Preparing;
        Height = 360;

        TitleText.Text = PanelStrings.FirstRunHeading;
        IntroText.IsVisible = false;
        PreparingText.Text = PanelStrings.ServerStartingFirstRun;
        PreparingPanel.IsVisible = true;

        RowOneCard.IsVisible = false;
        RowTwoCard.IsVisible = false;
        RecheckLine.Text = string.Empty;
        RecheckLine.IsVisible = false;
        NeedsNote.IsVisible = true;

        SetTone(PanelTokens.Surface2Key, PanelTokens.MutedKey, ToneInfo);

        CloseButton.IsEnabled = false;
        RecheckButton.IsEnabled = false;
        RecheckButton.Classes.Remove("panelDialogPrimary");
        if (!RecheckButton.Classes.Contains("panelSecondary")) RecheckButton.Classes.Add("panelSecondary");
        DoorButton.IsVisible = false;

        PanelToolTip.Set(CloseButton, PanelStrings.ServerStartingFirstRun);
        PanelToolTip.Set(RecheckButton, PanelStrings.ServerStartingFirstRun);
    }

    /// <summary>СОСТОЯНИЕ «НЕ ПОДНЯЛСЯ» (макет 03): 560×400, красная метка, причина, главное — повтор.</summary>
    public void ShowFailure(FirstRunReason? reason)
    {
        State = FirstRunState.Failed;
        Height = 400;

        TitleText.Text = PanelStrings.FirstRunServerNotStartedTitle;
        IntroText.Text = PanelStrings.FirstRunIntro;
        IntroText.IsVisible = true;
        PreparingPanel.IsVisible = false;
        RecheckLine.Text = string.Empty;
        RecheckLine.IsVisible = false;
        NeedsNote.IsVisible = false;

        SetTone(PanelTokens.BadBgKey, PanelTokens.BadKey, ToneAlert);
        SetBrush(RowOneDot, PanelTokens.BadDotKey);

        var cause = FirstRunDecisions.ReasonText(reason ?? FirstRunReason.Unknown);

        // КАРТОЧКА ПРИЧИНЫ — ПО МАКЕТУ 03: на 16 px ниже (после короткого вступления) и
        // плотнее по вертикали (46 px против 55), как pcard макета.
        RowOneCard.Margin = new Thickness(0, 16, 0, 0);
        RowOneCard.Padding = new Thickness(14, 8);
        RowOneCard.IsVisible = true;
        RowOneTitle.Text = Capitalize(cause);
        RowOneBody.Text = PanelStrings.FirstRunReasonUnknown;
        RowOneBody.IsVisible = true;
        RowOneHint.Text = string.Empty;
        RowOneHint.IsVisible = false;
        RowTwoCard.IsVisible = false;

        CloseButton.IsEnabled = true;
        RecheckButton.IsEnabled = true;
        RecheckButton.Classes.Remove("panelSecondary");
        if (!RecheckButton.Classes.Contains("panelDialogPrimary")) RecheckButton.Classes.Add("panelDialogPrimary");
        PanelToolTip.Set(RecheckButton, PanelStrings.TipFirstRunRecheck);
        DoorButton.IsVisible = false;
    }

    /// <summary>Показать состояние по фактам: идёт попытка — ход; не поднялся — ошибка; иначе нехватки.</summary>
    private void ApplyState()
    {
        if (_server?.Starting == true)
        {
            ShowPreparing();
            return;
        }

        if (Rows.Contains(FirstRunRowKind.ServerNotStarted))
        {
            ShowFailure(_lastFacts?.ServerProblem);
            return;
        }

        ShowNeeds();
    }

    /// <summary>Краска метки и знак: роли токенов, форма — по состоянию (треугольник/круг).</summary>
    private void SetTone(string backgroundKey, string strokeKey, Geometry glyph)
    {
        ToneGlyph.Data = glyph;

        if (Application.Current is null) return;

        if (Application.Current.TryFindResource(backgroundKey, ActualThemeVariant, out var background)
            && background is IBrush backgroundBrush)
        {
            ToneMark.Background = backgroundBrush;
        }

        if (Application.Current.TryFindResource(strokeKey, ActualThemeVariant, out var stroke)
            && stroke is IBrush strokeBrush)
        {
            ToneGlyph.Stroke = strokeBrush;
        }
    }

    /// <summary>Кисть роли на орган: точка строки — тон состояния (внимание/плохо).</summary>
    private void SetBrush(Control target, string key)
    {
        if (Application.Current is null) return;

        if (Application.Current.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush)
        {
            target.SetValue(Border.BackgroundProperty, brush);
        }
    }

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..];

    private static readonly Geometry ToneTriangle =
        Geometry.Parse("M10,2.6 L17.4,15.8 H2.6 Z M10,7.6 V11 M10,13.6 H10.01");

    private static readonly Geometry ToneInfo =
        Geometry.Parse("M10,2.4 A7.6,7.6 0 1 1 9.99,2.4 M10,9 V13.4 M10,6.4 H10.01");

    private static readonly Geometry ToneAlert =
        Geometry.Parse("M10,2.4 A7.6,7.6 0 1 1 9.99,2.4 M10,6.4 V10.6 M10,13.6 H10.01");

    private static bool Same(IReadOnlyList<FirstRunRowKind> left, IReadOnlyList<FirstRunRowKind> right) =>
        left.Count == right.Count && left.Zip(right).All(pair => pair.First == pair.Second);

    /// <summary>Показать строки и НАЗВАТЬ ИХ СМЫСЛ СЛОВАМИ СЛОВАРЯ — ни одного литерала здесь.</summary>
    private void Render(IReadOnlyList<FirstRunRowKind> rows, FirstRunFacts facts)
    {
        // ПОРЯДОК СТРОК — по зависимости (сначала сервер DSH, потом ключ). Порядок задаёт чистая
        // функция, а не этот член: он лишь раскладывает готовый список по двум местам.
        FirstRunRowKind? serverRow = null;
        FirstRunRowKind? keyRow = null;

        foreach (var row in rows)
        {
            if (row is FirstRunRowKind.EngineMissing or FirstRunRowKind.ServerNotStarted && serverRow is null)
                serverRow = row;
            else if (row is FirstRunRowKind.KeyMissing or FirstRunRowKind.KeyUnreadable && keyRow is null)
                keyRow = row;
        }

        // КАРТОЧКА, а не голая строка: у нехватки своя подложка, и прятать надо её целиком
        // (скрытая плашка внутри видимой карточки оставила бы пустую рамку с полем).
        RowOneCard.IsVisible = serverRow is not null;
        RowTwoCard.IsVisible = keyRow is not null;

        Fill(RowOneTitle, RowOneBody, RowOneHint, serverRow, facts);
        Fill(RowTwoTitle, RowTwoBody, RowTwoHint, keyRow, facts);

        // ДВЕРЬ: у состояния «сервер не поднялся» путь — окно панели; у остальных — раздел
        // «Обновление» (там кнопка «Установить»). Своего ключа для второй кнопки не заводим:
        // это тот же пункт меню значка (`ShowPanelText`), и одна вещь — одно имя.
        var panelDoor = serverRow == FirstRunRowKind.ServerNotStarted;

        DoorButton.Content = panelDoor ? PanelStrings.ShowPanelText : PanelStrings.FirstRunDoorUpdate;
        PanelToolTip.Set(
            DoorButton,
            panelDoor ? PanelStrings.TipFirstRunDoorPanel : PanelStrings.TipFirstRunDoorUpdate);

        DoorButton.Tag = panelDoor;
        DoorButton.IsVisible = rows.Count > 0;

        if (rows.Count > 0) RecheckLine.Text = string.Empty;
    }

    /// <summary>
    /// НАПОЛНИТЬ ОДНУ СТРОКУ. Слова — из словаря; причина сервера приходит ЗАКРЫТЫМ СПИСКОМ фраз
    /// (<see cref="FirstRunFacts.ServerProblem"/> — уже готовая фраза, а не код и не текст исключения).
    /// </summary>
    private static void Fill(
        TextBlock title,
        TextBlock body,
        TextBlock hint,
        FirstRunRowKind? kind,
        FirstRunFacts facts)
    {
        if (kind is null)
        {
            title.Text = string.Empty;
            body.Text = string.Empty;
            hint.Text = string.Empty;
            hint.IsVisible = false;

            return;
        }

        (title.Text, body.Text, hint.Text) = kind switch
        {
            FirstRunRowKind.EngineMissing => (
                PanelStrings.FirstRunServerMissingEngineTitle,
                PanelStrings.FirstRunServerMissingEngineBody,
                PanelStrings.FirstRunServerMissingEngineHint),

            FirstRunRowKind.ServerNotStarted => (
                PanelStrings.FirstRunServerNotStartedTitle,
                string.Format(
                    CultureInfo.CurrentCulture,
                    PanelStrings.FirstRunServerNotStartedReasonFormat,
                    FirstRunDecisions.ReasonText(facts.ServerProblem ?? FirstRunReason.Unknown)),
                string.Empty),

            FirstRunRowKind.KeyMissing => (
                PanelStrings.FirstRunKeyMissingTitle,
                PanelStrings.FirstRunKeyMissingBody,
                PanelStrings.FirstRunKeyMissingHint),

            _ => (
                PanelStrings.FirstRunKeyUnreadableTitle,
                PanelStrings.FirstRunKeyUnreadableBody,
                string.Empty),
        };

        hint.IsVisible = hint.Text.Length > 0;
    }

    /// <summary>
    /// ДВЕРЬ НАЖАТА — сообщить вызывающему, какая именно. Окно закрывается ДО открытия следующего:
    /// два окна друг поверх друга панель не ставит.
    /// </summary>
    private void OpenDoor()
    {
        var panel = DoorButton.Tag is true;

        Close();

        if (panel) PanelRequested?.Invoke();
        else UpdateSectionRequested?.Invoke();
    }
}
