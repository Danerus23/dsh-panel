using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Automation;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ВОПРОС ПЕРЕД ОБНОВЛЕНИЕМ ДВИЖКА: «спрашивать ВСЕГДА» (решение владельца 10.10.2026, пункт 4
/// плана E3.2).
///
/// Проверяется не вид, а СЛОВА: человек обязан видеть до щелчка, что панель остановит движок
/// и какую версию поставит. Пустое или чужое подтверждение здесь дороже, чем где-либо: через
/// движок может идти работа агента, и она прервётся.
/// </summary>
public class ConfirmEngineWindowTests
{
    /// <summary>Окно, построенное без наполнения, не выглядит пустым: подписи есть сразу.</summary>
    [AvaloniaFact]
    public void Окно_без_наполнения_не_пустое()
    {
        var window = new ConfirmEngineWindow();

        try
        {
            Assert.Equal(PanelStrings.EngineUpdateAskTitle, window.Title);
            Assert.Equal(PanelStrings.EngineUpdateAskNo, window.FindControl<Button>("CancelButton")!.Content as string);
            Assert.Equal(PanelStrings.EngineUpdateAskYes, window.FindControl<Button>("ConfirmButton")!.Content as string);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>ВОПРОС НАЗЫВАЕТ ВЕРСИЮ и говорит про прерывание работы — словами, а не намёком.</summary>
    [AvaloniaFact]
    public void Вопрос_называет_версию_и_предупреждает_о_работе()
    {
        var window = new ConfirmEngineWindow();
        window.Attach(new PanelQuestion(
            PanelStrings.EngineUpdateAskTitle,
            string.Format(
                System.Globalization.CultureInfo.CurrentCulture, PanelStrings.EngineUpdateAskFormat, "0.1.5-rc.2"),
            PanelStrings.EngineUpdateAskYes,
            PanelStrings.EngineUpdateAskNo,
            PanelStrings.TipEngineUpdateAskYes,
            PanelStrings.TipEngineUpdateAskNo));

        try
        {
            var question = window.FindControl<TextBlock>("QuestionText")!.Text!;

            Assert.Contains("0.1.5-rc.2", question, StringComparison.Ordinal);
            Assert.Contains("прервётся", question, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(PanelStrings.EngineUpdateAskTitle, window.Title);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ОКНО ОДНО НА ДВА ВОПРОСА: перед откатом оно показывает СВОИ слова — и они говорят про сессии,
    /// созданные новой версией, которые старый движок не откроет.
    /// </summary>
    [AvaloniaFact]
    public void Вопрос_об_откате_говорит_про_сессии()
    {
        var window = new ConfirmEngineWindow();
        window.Attach(new PanelQuestion(
            PanelStrings.EngineRollbackAskTitle,
            string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.EngineRollbackAskFormat, "0.2.0-rc.2", "0.1.5-rc.2"),
            PanelStrings.EngineRollbackAskYes,
            PanelStrings.EngineRollbackAskNo,
            PanelStrings.TipEngineRollbackYes,
            PanelStrings.TipEngineRollbackNo));

        try
        {
            var question = window.FindControl<TextBlock>("QuestionText")!.Text!;

            Assert.Contains("0.2.0-rc.2", question, StringComparison.Ordinal);
            Assert.Contains("0.1.5-rc.2", question, StringComparison.Ordinal);
            Assert.Contains("сессии", question, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(PanelStrings.EngineRollbackAskTitle, window.Title);
            Assert.Equal(PanelStrings.EngineRollbackAskYes, window.FindControl<Button>("ConfirmButton")!.Content as string);
        }
        finally
        {
            window.Close();
        }
    }
    /// <summary>
    /// ТРИ СОСТОЯНИЯ ОДНОГО ОКНА И РАЗМЕРЫ ИЗ МАКЕТА T7: вопрос 290, ход 320, ошибка 360.
    /// Ход — от РЕАЛЬНОЙ операции, поэтому `BeginChecking` публичный только для съёмки/проверки;
    /// живой путь включает его ИЗ `ConfirmAsync`, а не таймером.
    /// </summary>
    [AvaloniaFact]
    public void Три_состояния_и_размеры_из_макета()
    {
        var window = new ConfirmEngineWindow();
        window.Attach(ШаблонныйВопрос());

        try
        {
            Assert.Equal(ConfirmEngineState.Ask, window.State);
            Assert.Equal(290, window.Height);
            Assert.False(window.FindControl<Button>("ConfirmButton")!.IsDefault, "у вопроса появилось действие по Enter");
            Assert.True(window.FindControl<Button>("CancelButton")!.IsCancel, "«Отмена» перестала закрываться по Esc");

            var mark = window.FindControl<Border>("ToneMark")!;
            Assert.Equal(AccessibilityView.Raw, AutomationProperties.GetAccessibilityView(mark));

            window.BeginChecking();

            Assert.Equal(ConfirmEngineState.Checking, window.State);
            Assert.Equal(320, window.Height);
            Assert.True(window.FindControl<StackPanel>("CheckingPanel")!.IsVisible, "нет слова о ходе");
            Assert.True(window.FindControl<ProgressBar>("CheckingBar")!.IsVisible, "нет полосы хода");
            Assert.False(window.FindControl<TextBlock>("QuestionText")!.IsVisible, "в ходе всё ещё висит вопрос");
            Assert.False(window.FindControl<Button>("CancelButton")!.IsEnabled, "в ходе «Отмена» обещает отменить операцию");
            Assert.False(window.FindControl<Button>("ConfirmButton")!.IsEnabled, "в ходе главная кнопка осталась доступной");

            window.ShowError(PanelStrings.EngineUpdateStopFailed);

            Assert.Equal(ConfirmEngineState.Error, window.State);
            Assert.Equal(360, window.Height);
            Assert.True(window.FindControl<Border>("ErrorPlate")!.IsVisible, "нет плашки с причиной");
            Assert.Equal(
                PanelStrings.EngineUpdateStopFailed,
                window.FindControl<TextBlock>("ErrorText")!.Text);
            Assert.True(window.FindControl<Button>("CancelButton")!.IsEnabled, "из ошибки нечем выйти");
            Assert.False(window.FindControl<Button>("ConfirmButton")!.IsEnabled, "ошибка предлагает повторить молча");

            window.ShowAsk();

            Assert.Equal(ConfirmEngineState.Ask, window.State);
            Assert.Equal(290, window.Height);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>УСПЕШНАЯ ОПЕРАЦИЯ ЗАКРЫВАЕТ ОКНО ОТВЕТОМ «ДА» и оставляет последнюю строку.</summary>
    [AvaloniaFact]
    public void Успешная_операция_закрывает_окно_ответом_да()
    {
        var window = new ConfirmEngineWindow();
        window.Attach(ШаблонныйВопрос());
        window.AttachOperation(() => "Готово: сервер DSH обновлён", () => false);

        window.Show();
        Settle();

        try
        {
            Click(window, "ConfirmButton");

            Assert.True(WaitFor(() => !window.IsVisible), "окно не закрылось после настоящей операции");
            Assert.Equal("Готово: сервер DSH обновлён", window.ResultAnswer);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ОТКАЗ ОПЕРАЦИИ ОСТАЁТСЯ В ОКНЕ: метка и плашка «плохо», причина из домена, главное действие
    /// недоступно. Человек видит, что не сделано, а не закрытое окно и строку в настройках.
    /// </summary>
    [AvaloniaFact]
    public void Отказ_операции_остаётся_в_окне_с_причиной()
    {
        var window = new ConfirmEngineWindow();
        window.Attach(ШаблонныйВопрос());
        window.AttachOperation(() => PanelStrings.EngineUpdateStopFailed, () => true);

        window.Show();
        Settle();

        try
        {
            Click(window, "ConfirmButton");

            Assert.True(
                WaitFor(() => window.State == ConfirmEngineState.Error),
                "отказ операции не показан ошибкой");
            Assert.True(window.IsVisible, "окно закрылось на отказе — причина не увидена");
            Assert.Equal(PanelStrings.EngineUpdateStopFailed, window.FindControl<TextBlock>("ErrorText")!.Text);

            Click(window, "CancelButton");

            Assert.True(WaitFor(() => !window.IsVisible), "из ошибки нечем закрыть окно");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>ИСКЛЮЧЕНИЕ ОПЕРАЦИИ — ТОЖЕ ОШИБКА, а не молчание: имя и причина видны в окне.</summary>
    [AvaloniaFact]
    public void Исключение_операции_показывается_причиной()
    {
        var window = new ConfirmEngineWindow();
        window.Attach(ШаблонныйВопрос());
        window.AttachOperation(
            () => throw new InvalidOperationException("проба не поднялась"),
            () => false);

        window.Show();
        Settle();

        try
        {
            Click(window, "ConfirmButton");

            Assert.True(WaitFor(() => window.State == ConfirmEngineState.Error), "исключение операции проглочено");

            var text = window.FindControl<TextBlock>("ErrorText")!.Text ?? string.Empty;

            Assert.Contains("InvalidOperationException", text, StringComparison.Ordinal);
            Assert.Contains("проба не поднялась", text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>ОКНО НЕ ЗАКРЫВАЕТСЯ, ПОКА ИДЁТ ОПЕРАЦИЯ: крестик означал бы «кончилось», а она идёт.</summary>
    [AvaloniaFact]
    public void Окно_не_закрывается_пока_идёт_операция()
    {
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var window = new ConfirmEngineWindow();
        window.Attach(ШаблонныйВопрос());
        window.AttachOperation(() => gate.Task.GetAwaiter().GetResult(), () => false);

        window.Show();
        Settle();

        try
        {
            Click(window, "ConfirmButton");

            Assert.True(WaitFor(() => window.State == ConfirmEngineState.Checking), "операция не началась");

            window.Close();
            Settle();

            Assert.True(window.IsVisible, "окно закрылось на середине операции");
            Assert.Equal(ConfirmEngineState.Checking, window.State);

            gate.SetResult("Готово");

            Assert.True(WaitFor(() => !window.IsVisible), "окно не закрылось концом операции");
        }
        finally
        {
            gate.TrySetResult("Готово");
            window.Close();
        }
    }

    private static PanelQuestion ШаблонныйВопрос() => new(
        PanelStrings.EngineUpdateAskTitle,
        string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            PanelStrings.EngineUpdateAskFormat, "0.2.2"),
        PanelStrings.EngineUpdateAskYes,
        PanelStrings.EngineUpdateAskNo,
        PanelStrings.TipEngineUpdateAskYes,
        PanelStrings.TipEngineUpdateAskNo);

    private static void Click(Window window, string name) =>
        window.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static bool WaitFor(Func<bool> condition, int milliseconds = 5000) =>
        SpinWait.SpinUntil(
            () =>
            {
                Dispatcher.UIThread.RunJobs();
                return condition();
            },
            TimeSpan.FromMilliseconds(milliseconds));
}
