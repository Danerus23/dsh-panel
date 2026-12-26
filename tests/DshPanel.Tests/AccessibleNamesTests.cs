using System.Linq;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using DshPanel.Server;
using DshPanel.Shell;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ДОСТУПНЫЕ ИМЕНА КНОПОК ГЛАВНОГО ОКНА (DEF-038, 2.4.0).
///
/// **От какого случая.** Восемь кнопок главного окна рисуются помощником `WithIcon`: в `Content`
/// кладётся `StackPanel` (значок + `TextBlock`). Читалка экрана не находит у такой кнопки ни
/// свойства `Name`, ни текста в `Content` (там не строка) и объявляет её просто «кнопкой» —
/// человек, работающий с экранной читалкой, слышит восемь безымянных кнопок. Замер до правки:
/// `AutomationProperties.Name` — **0 применений** на всю панель.
///
/// **Что проверяется.** Для КАЖДОЙ из восьми кнопок: имя не пустое и РАВНО подписи, которую
/// видит глаз (текст внутри значка-панели). Перебор по именам, а не «хотя бы у одной»: правило
/// одно на все, и одна забытая кнопка — тот же дефект для того, кто ею пользуется.
///
/// **Мутации, которые обязаны упасть:** убрать `AutomationProperties.SetName` из `WithIcon`
/// (имена снова пустые) · поставить имя константой (разойдётся с подписью).
/// </summary>
public class AccessibleNamesTests
{
    /// <summary>Восемь кнопок, которые рисует `WithIcon` (значок + подпись).</summary>
    private static readonly string[] IconButtons =
    {
        // ⚠️ ДВЕ КНОПКИ УШЛИ ИЗ СПИСКА ВМЕСТЕ С ПОДПИСЬЮ: `OpenAgentButton` убрана владельцем
        // (T3c: на её месте выбор агента), а `RefreshBalanceButton` стала КНОПКОЙ-ИКОНКОЙ
        // в правом нижнем углу плитки баланса (`balrefresh`). У неё подписи нет, но доступное
        // имя обязано быть — оно проверяется отдельно, ниже.
        "StartServerButton", "RestartServerButton", "StopServerButton",
        "SettingsButton", "BackupsButton", "PeakButton",
    };

    /// <summary>Подпись кнопки так, как её видит глаз: текст внутри значка-панели.</summary>
    private static string Caption(Button button) =>
        button.Content is StackPanel panel
            ? string.Concat(panel.Children.OfType<TextBlock>().Select(text => text.Text))
            : button.Content as string ?? string.Empty;

    [AvaloniaFact]
    public void Доступное_имя_кнопки_с_картинкой_равно_её_подписи()
    {
        var window = PanelTestStand.MainStand(ServerState.Stopped(0));

        try
        {
            window.Show();
            PanelTestStand.Settle();

            Assert.Equal(6, IconButtons.Length);

            foreach (var name in IconButtons)
            {
                var button = window.FindControl<Button>(name);

                Assert.NotNull(button);

                var caption = Caption(button!);
                var accessible = AutomationProperties.GetName(button!);

                Assert.False(
                    string.IsNullOrWhiteSpace(caption),
                    $"«{name}»: подписи нет вовсе — сравнивать нечего");

                Assert.False(
                    string.IsNullOrWhiteSpace(accessible),
                    $"«{name}»: доступного имени нет — читалка объявит кнопку безымянной (DEF-038)");

                Assert.Equal(caption, accessible);
            }

            // КНОПКА-ИКОНКА В ПЛИТКЕ БАЛАНСА (T3c: `.balrefresh`): видимой подписи нет, поэтому
            // сравнивать нечего — но читалка обязана назвать кнопку делом, а не «кнопка».
            var refresh = window.FindControl<Button>("RefreshBalanceButton");
            Assert.NotNull(refresh);
            Assert.Equal(PanelStrings.BalanceRefreshButton, AutomationProperties.GetName(refresh!));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ДВЕРИ-ЗНАЧКИ ПЛИТОК (t86/t87): видимой подписи нет, но читалка обязана назвать дело.
    /// У «Адреса» имя — слово владельца «Открыть в браузере»; у «Журнала» — «Открыть журнал»,
    /// а у НЕДОСТУПНОЙ — имя с причиной (макет: «Открыть журнал: журнала этого запуска нет»).
    /// </summary>
    [AvaloniaFact]
    public void Доступные_имена_дверей_плиток()
    {
        var window = PanelTestStand.MainStand(new ServerState(ServerPresence.Running, 3080, 42, "node", "отвечает"));

        try
        {
            window.Show();
            PanelTestStand.Settle();

            var address = window.FindControl<Button>("OpenAddressButton");
            Assert.NotNull(address);
            Assert.Equal(PanelStrings.MainOpenAddressButton, AutomationProperties.GetName(address!));
            Assert.Equal(PanelStrings.MainOpenAddressButton, ToolTip.GetTip(address!) as string);

            // ЖУРНАЛА В ПРОГОНЕ ПРОВЕРОК НЕТ (`RunContext` не установлен) → имя с ПРИЧИНОЙ.
            var journal = window.FindControl<Button>("OpenEngineLogButton");
            Assert.NotNull(journal);
            Assert.Equal(
                string.Format(
                    System.Globalization.CultureInfo.CurrentCulture,
                    PanelStrings.AriaSrvEngineOpenLogMissingFormat,
                    PanelStrings.SrvEngineLogMissingNote),
                AutomationProperties.GetName(journal!));
        }
        finally
        {
            window.Close();
        }
    }
}
