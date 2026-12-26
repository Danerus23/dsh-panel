using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using DshPanel.Shell;

namespace DshPanel.Views;

/// <summary>Три состояния одного окна: вопрос, ход операции и ошибка (макет T7, файлы 02–04).</summary>
public enum ConfirmEngineState
{
    /// <summary>Вопрос до всякой работы: 560×290.</summary>
    Ask,

    /// <summary>Идёт НАСТОЯЩАЯ операция: 560×320, кнопки недоступны.</summary>
    Checking,

    /// <summary>Операция не сделана: 560×360, причина на плашке, «Отмена» доступна.</summary>
    Error,
}

/// <summary>
/// ВОПРОС ПЕРЕД ОБНОВЛЕНИЕМ СЕРВЕРА DSH — то самое «спрашивать ВСЕГДА» (решение владельца
/// 10.10.2026, пункт 4 плана E3.2).
///
/// **Почему спрашивать всегда, а не «когда идёт работа».** Замер разведки (10.10.2026): признака
/// «идёт работа агента» у панели **нет** — в нашей поверхности нет ни `session/status`, ни `job/*`
/// (у 0.2.x `job/*` появились, но панель их не зовёт и признак не измерен), а «сервер отвечает»
/// признаком занятости не является (отвечает и простаивающий). Поэтому безопасное поведение по
/// умолчанию: спросить перед каждой подменой версии, назвав словами, что именно прервётся.
///
/// **С I7 окно остаётся открытым на время работы** (слово владельца 28.11.2026, «как в макете»):
/// человек нажал «Обновить» — окно показывает ход, а при отказе называет причину на месте, а не
/// закрывается молча и не оставляет его искать строку в настройках. Занятость — ТОЛЬКО от реальной
/// операции (<see cref="AttachOperation"/>): окно не заводит таймеров-заглушек, а срок операции
/// держит сам путь обновления (`EngineInstallTooLong`, сроки пробы). Пока идёт работа, окно не
/// закрывается крестиком: брошенное окно показало бы «всё кончилось», хотя операция идёт.
///
/// **Окно не решает, что ставить.** Вопрос и подписи даёт дверь (<see cref="PanelQuestion"/>),
/// работу — её делегат, а «сделано или нет» — признак двери (<c>IEngineUpdateSection.LastRunFailed</c>),
/// а не разбор строки ответа: отказ, выданный за успех, — это ложь человеку.
/// </summary>
public partial class ConfirmEngineWindow : Window
{
    private Func<string>? _operation;
    private Func<bool>? _failed;

    /// <summary>Идёт НАСТОЯЩАЯ операция — только тогда крестик не закрывает окно.</summary>
    private bool _operationRunning;

    public ConfirmEngineWindow()
    {
        InitializeComponent();

        Icon = PanelIcon.Window;

        // Подписи ставим сразу, а не только в Attach: окно, построенное без наполнения,
        // не должно выглядеть пустым — так его видят проверки и так его мог бы увидеть человек.
        Title = PanelStrings.EngineUpdateAskTitle;
        HeadingText.Text = Title;

        // МЕТКА ТОНА — ДЕКОРАТИВНАЯ (макет: `aria-hidden`): читалке она не нужна, смысл несут
        // заголовок и вопрос. Но она и НЕ единственный носитель смысла — рядом стоят слова.
        AutomationProperties.SetAccessibilityView(ToneMark, AccessibilityView.Raw);

        // Полоса хода: имя из словаря — полоса без слова читалке ничего не говорит.
        AutomationProperties.SetName(CheckingBar, PanelStrings.AriaVersionCheckRunning);

        CancelButton.Content = PanelStrings.EngineUpdateAskNo;
        ConfirmButton.Content = PanelStrings.EngineUpdateAskYes;

        CancelButton.Click += (_, _) => Close(false);
        ConfirmButton.Click += async (_, _) => await ConfirmAsync();

        // ОКНО НЕ ЗАКРЫВАЕТСЯ НА СЕРЕДИНЕ РАБОТЫ: крестик означал бы «кончилось», а она идёт.
        // После ответа и в ошибке — закрывается свободно (это разные утверждения, и оба видны).
        Closing += (_, closing) =>
        {
            if (_operationRunning) closing.Cancel = true;
        };

        ShowAsk();
    }

    /// <summary>Что окно показывает сейчас — для проверок и съёмки; меняется только операцией.</summary>
    public ConfirmEngineState State { get; private set; } = ConfirmEngineState.Ask;

    /// <summary>Последняя строка операции: чем кончилось. Пусто — операции не было.</summary>
    public string ResultAnswer { get; private set; } = string.Empty;

    /// <summary>
    /// Наполнить окно ВОПРОСОМ: заголовок, текст, подписи кнопок и их подсказки. Дверью — потому что
    /// вопросов у панели ДВА (обновление и откат), и оба обязаны спрашивать одинаково: слова у них
    /// разные, а окно одно.
    /// </summary>
    public void Attach(PanelQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        Title = question.Title;
        HeadingText.Text = question.Title;
        QuestionText.Text = question.Text;

        CancelButton.Content = question.No;
        ConfirmButton.Content = question.Yes;

        PanelToolTip.Set(CancelButton, question.TipNo);
        PanelToolTip.Set(ConfirmButton, question.TipYes);

        ShowAsk();
    }

    /// <summary>
    /// ДАТЬ ОКНУ РАБОТУ: настоящую операцию и признак «не сделано». Без неё окно — только вопрос
    /// (кадр, подстановка): «да» закрывает его, и работу ведёт вызывающий, как было до I7.
    /// </summary>
    public void AttachOperation(Func<string> operation, Func<bool> failed)
    {
        _operation = operation ?? throw new ArgumentNullException(nameof(operation));
        _failed = failed ?? throw new ArgumentNullException(nameof(failed));
    }

    /// <summary>
    /// ПОКАЗАТЬ ХОД: 560×320, вопрос сменяется словом операции и полосой, обе кнопки недоступны.
    /// Вызывается ТОЛЬКО вместе с началом настоящей операции (см. `ConfirmAsync`) и съёмкой кадра.
    /// </summary>
    public void BeginChecking()
    {
        State = ConfirmEngineState.Checking;
        Height = 320;

        CheckingText.Text = PanelStrings.EngineUpdateWorking;
        QuestionText.IsVisible = false;
        CheckingPanel.IsVisible = true;
        ErrorPlate.IsVisible = false;

        CancelButton.IsEnabled = false;
        ConfirmButton.IsEnabled = false;

        // ПРИЧИНА НАЗВАНА (правило «серая кнопка без объяснения — дефект»).
        PanelToolTip.Set(CancelButton, PanelStrings.EngineUpdateWorking);
        PanelToolTip.Set(ConfirmButton, PanelStrings.EngineUpdateWorking);
    }

    /// <summary>
    /// ПОКАЗАТЬ ОШИБКУ: 560×360, метка и плашка «плохо», причина из домена. «Отмена» снова
    /// доступна, главное действие — нет: повторять операцию должен человек, а не случайный Enter.
    /// </summary>
    public void ShowError(string reason)
    {
        State = ConfirmEngineState.Error;
        Height = 360;

        CheckingPanel.IsVisible = false;
        ErrorPlate.IsVisible = true;
        ErrorText.Text = reason;

        QuestionText.IsVisible = true;

        SetTone(PanelTokens.BadBgKey, PanelTokens.BadKey);

        CancelButton.IsEnabled = true;
        ConfirmButton.IsEnabled = false;

        PanelToolTip.Set(CancelButton, PanelStrings.TipEngineUpdateAskNo);
        PanelToolTip.Set(ConfirmButton, reason);
    }

    /// <summary>Вернуть состояние-вопрос (окно строится и переиспользуется).</summary>
    public void ShowAsk()
    {
        State = ConfirmEngineState.Ask;
        Height = 290;

        CheckingPanel.IsVisible = false;
        ErrorPlate.IsVisible = false;
        QuestionText.IsVisible = true;

        SetTone(PanelTokens.WarnBgKey, PanelTokens.WarnKey);

        CancelButton.IsEnabled = true;
        ConfirmButton.IsEnabled = true;
    }

    /// <summary>
    /// НАЖАТИЕ «ДА». Без операции — прежний ответ «да». С операцией — ход, настоящая работа
    /// в фоне (окно живо), затем либо «готово» (закрыть ответом «да»), либо ошибка на месте.
    /// </summary>
    private async Task ConfirmAsync()
    {
        if (_operation is null)
        {
            Close(true);
            return;
        }

        if (State == ConfirmEngineState.Checking) return;

        _operationRunning = true;
        BeginChecking();

        string answer;
        var failed = false;

        try
        {
            answer = await Task.Run(_operation);
            failed = _failed?.Invoke() ?? false;
        }
        catch (Exception error)
        {
            // Путь обновления исключений не бросает (беда — это ответ), но окно не имеет права
            // замолчать: человек должен увидеть, что работа не сделана.
            answer = error.GetType().Name + ": " + error.Message;
            failed = true;
        }
        _operationRunning = false;
        ResultAnswer = answer;

        if (failed)
        {
            ShowError(answer);
            return;
        }

        Close(true);
    }

    /// <summary>Краска метки тона: подложка и знак — ролями из токенов, а не подобранными цветами.</summary>
    private void SetTone(string backgroundKey, string strokeKey)
    {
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
}
