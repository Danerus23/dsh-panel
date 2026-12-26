using System;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Media;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Headless.XUnit;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ДИАЛОГ «ОСТАНОВИТЬ СЕРВЕР DSH?» ПО УТВЕРЖДЁННОМУ ШАБЛОНУ T7 — состав карточки, а не поведение
/// (поведение сторожат <see cref="CloseAndBusyTests"/> и <see cref="RestartServerTests"/>).
///
/// Проверка заведена по делу: кадр T22 показал, что окно было ОДНОЙ строкой вопроса, без метки тона
/// и заголовка, а кнопки стояли в обратном порядке («действие → Отмена»). Шаблон (`01-confirm-stop.html`)
/// требует метку 32 `bad`, заголовок 20 отдельной строкой и «Отмену» слева.
///
/// ⚠️ Клавиатура не равна порядку: `Esc` закрывает ответом «нет» (`IsCancel` у «Отмены»), а действия
/// по Enter нет ни у одной кнопки — поэтому здесь же видно, что порядок меняли, а привязки нет.
/// </summary>
public class ConfirmStopWindowLayoutTests
{
    /// <summary>Порт своего сервера (не 3080 — он живой у владельца).</summary>
    private const int Port = 3081;

    [AvaloniaFact]
    public void Метка_заголовок_и_порядок_кнопок_по_шаблону()
    {
        var window = new ConfirmStopWindow();
        window.Attach(Port, 4242, "node");
        window.Show();
        PanelTestStand.Settle();

        try
        {
            // ЗАГОЛОВОК — СЛОВО ИЗ СЛОВАРЯ, тем же словом, что и заголовок окна.
            var heading = window.FindControl<TextBlock>("HeadingText")!;

            Assert.Equal(PanelStrings.ConfirmStopTitle, heading.Text);
            Assert.Equal(heading.Text, window.Title);

            // МЕТКА ТОНА — декоративная: читалке она не нужна (смысл несут слова).
            var mark = window.FindControl<Border>("ToneMark")!;

            Assert.True(mark.IsEffectivelyVisible, "метки тона не видно");
            Assert.Equal(AccessibilityView.Raw, AutomationProperties.GetAccessibilityView(mark));

            // ТЕЛО — вопрос про конкретный порт, как и было.
            var question = window.FindControl<TextBlock>("QuestionText")!;

            Assert.Contains(
                Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                question.Text!,
                StringComparison.Ordinal);

            var cancel = window.FindControl<Button>("CancelButton")!;
            var confirm = window.FindControl<Button>("ConfirmButton")!;

            // КЛАВИАТУРА: Esc — «нет», Enter не гасит сервер ни у одной кнопки.
            Assert.True(cancel.IsCancel, "«Отмена» перестала закрываться по Esc");
            Assert.False(confirm.IsDefault, "у действия появилось действие по Enter");
            Assert.False(cancel.IsDefault, "у «Отмены» появилось действие по Enter");

            // ПОРЯДОК: «Отмена» СЛЕВА, действие справа (макет T7).
            static double X(Button button, Window owner)
            {
                var point = button.TranslatePoint(new Point(0, 0), owner);

                Assert.NotNull(point);

                return point!.Value.X;
            }

            Assert.True(
                X(cancel, window) < X(confirm, window),
                $"«Отмена» X {X(cancel, window):0.#} против действия X {X(confirm, window):0.#} — "
                + "порядок разошёлся с шаблоном");
        }
        finally
        {
            window.Close();
        }
    }
    /// <summary>
    /// ВТОРИЧНЫЕ КНОПКИ ВСЕХ ПЯТИ ДИАЛОГОВ — ОДНОЙ РОЛИ (T7 `.btn`, 14/34): белая подложка,
    /// рамка `line-strong`, кегль 14 и высота 34; заливка — РОВНО у одного действия в каждом окне.
    /// Раньше вторичные были кнопками каркаса (28/13, серая заливка) и спорили с главным действием.
    /// Размеры окон — из макета T7: ConfirmStop 300, ConfirmEngine 290, BackupStop 320,
    /// BusyClose 330, UnsavedChanges 290.
    /// </summary>
    [AvaloniaFact]
    public void Вторичные_кнопки_диалогов_одной_роли_и_мера_из_макета()
    {
        var expectations = new (Window Window, string Where, double Height, int Secondaries)[]
        {
            (new ConfirmStopWindow(), "ConfirmStop", 300, 1),
            (new ConfirmEngineWindow(), "ConfirmEngine", 290, 1),
            (new BackupStopWindow(), "BackupStop", 320, 2),
            (new BusyCloseWindow(), "BusyClose", 330, 1),
            (new UnsavedChangesWindow(), "UnsavedChanges", 290, 2),
        };

        var secondaries = 0;
        var filled = 0;

        try
        {
            foreach (var (window, where, height, expectedSecondaries) in expectations)
            {
                window.Show();
                PanelTestStand.Settle();

                Assert.Equal(height, window.Height);

                var buttons = PanelTestStand.Buttons(window)
                    .Where(b => b.GetType() == typeof(Button))
                    .ToList();

                var secondary = buttons.Where(b => b.Classes.Contains("panelSecondary")).ToList();
                var primary = buttons.Where(b => b.Classes.Contains("panelDialogPrimary")).ToList();
                var danger = buttons.Where(b => b.Classes.Contains("panelDanger")).ToList();

                Assert.Equal(expectedSecondaries, secondary.Count);
                Assert.Equal(1, primary.Count + danger.Count);

                Assert.True(
                    Application.Current!.TryFindResource(
                        PanelTokens.SurfaceKey, window.ActualThemeVariant, out var surface),
                    "роль PanelSurfaceBrush не объявлена — белую подложку вторичной кнопки взять негде");

                Assert.True(
                    Application.Current!.TryFindResource(
                        PanelTokens.DangerInkKey, window.ActualThemeVariant, out var dangerInk),
                    "роль PanelDangerInkBrush не объявлена — чернила опасной кнопки взять негде");

                var surfaceColour = ((ISolidColorBrush)surface!).Color;
                var dangerInkColour = ((ISolidColorBrush)dangerInk!).Color;

                foreach (var button in secondary)
                {
                    Assert.Equal(34, button.MinHeight);
                    Assert.Equal(14, button.FontSize);
                    Assert.Equal(surfaceColour, ((ISolidColorBrush)button.Background!).Color);
                    Assert.Equal(1, button.BorderThickness.Left);

                    secondaries++;
                }
                foreach (var button in danger)
                {
                    Assert.Equal(34, button.MinHeight);
                    Assert.Equal(14, button.FontSize);
                    Assert.Equal(dangerInkColour, ((ISolidColorBrush)button.Foreground!).Color);
                }

                filled += primary.Count + danger.Count;
            }

            Assert.Equal(7, secondaries);
            Assert.Equal(5, filled);
        }
        finally
        {
            foreach (var (window, _, _, _) in expectations)
            {
                window.Close();
            }
        }
    }

    /// <summary>
    /// ГЕОМЕТРИЯ ВСЕХ ПЯТИ ДИАЛОГОВ ПО ШАБЛОНУ T7 (t43): поля 24 по бокам и 16 сверху/снизу,
    /// промежуток «ШАПКА → ТЕЛО» 14 и «ТЕЛО → ДЕЙСТВИЯ» 16; зазор внутри шапки — 12.
    /// Прежде было поле 24 со всех сторон и промежутки 12, и приёмка T22 видела сдвиг 10–20 px.
    ///
    /// **Мутация, которая обязана упасть:** вернуть `Margin="24"` — проверка назовёт толщину.
    /// </summary>
    [AvaloniaFact]
    public void Геометрия_всех_пяти_диалогов_по_шаблону_T7()
    {
        Window[] windows =
        {
            new ConfirmStopWindow(),
            new ConfirmEngineWindow(),
            new BackupStopWindow(),
            new BusyCloseWindow(),
            new UnsavedChangesWindow(),
        };

        try
        {
            foreach (var window in windows)
            {
                window.Show();
                PanelTestStand.Settle();

                var grid = Assert.IsType<Grid>(window.Content);

                Assert.Equal(new Thickness(24, 16), grid.Margin);
                Assert.Equal(6, grid.RowDefinitions.Count);
                Assert.Equal(14, grid.RowDefinitions[1].Height.Value);
                Assert.Equal(16, grid.RowDefinitions[4].Height.Value);

                var head = grid.Children
                    .OfType<StackPanel>()
                    .Single(panel => Grid.GetRow(panel) == 0);

                Assert.Equal(12, head.Spacing);
            }
        }
        finally
        {
            foreach (var window in windows) window.Close();
        }
    }

    /// <summary>
    /// ПОЛОСА ДЕЙСТВИЙ ПРИЖАТА К НИЗУ, КАК В МАКЕТЕ T7 (t56): нижнее поле 20 px
    /// (16 сетки + 4 отступа ряда), а не 16. Прежняя полоса стояла на 5 px ниже макета.
    /// Верх/высота окна, слова и порядок кнопок не меняются.
    /// Мутация: убрать `Margin="0,0,0,4"` — проверка падает.
    /// </summary>
    [AvaloniaFact]
    public void Полоса_действий_прижата_к_низу_как_в_макете()
    {
        Window[] windows =
        {
            new ConfirmStopWindow(),
            new ConfirmEngineWindow(),
            new BackupStopWindow(),
            new BusyCloseWindow(),
            new UnsavedChangesWindow(),
        };

        try
        {
            foreach (var window in windows)
            {
                window.Show();
                PanelTestStand.Settle();

                var grid = Assert.IsType<Grid>(window.Content);
                var actions = grid.Children
                    .OfType<StackPanel>()
                    .Single(panel => Grid.GetRow(panel) == 5);
                var button = actions.Children.OfType<Button>().Last();
                var top = button.TranslatePoint(default, window)?.Y ?? double.NaN;

                Assert.False(double.IsNaN(top), "кнопка полосы действий не померилась");
                Assert.Equal(34, button.Bounds.Height);

                // У BusyClose ряд стоит по ТЕЛУ макета (t63): его .win 330 включает строку
                // заголовка 32, и после её снятия кнопки на 52 px от клиента, а не на 20.
                var expectedBottom = window is BusyCloseWindow ? 52 : 20;
                Assert.Equal(expectedBottom, window.ClientSize.Height - (top + button.Bounds.Height), 1);
            }
        }
        finally
        {
            foreach (var window in windows) window.Close();
        }
    }

    /// <summary>
    /// BUSYCLOSE — РЯД КНОПОК ПО ТЕЛУ МАКЕТА (t63): 330 клиента включают 32 px, которых в теле
    /// макета нет (его .win держит свою строку заголовка). Поэтому ряд стоит на 244–278,
    /// 52 px от низа клиента; прежние 20 оставляли его на 32 px ниже ряда макета.
    /// Мутации: убрать Height/Margin — ряд уедет вниз; убрать VerticalAlignment=Top — на 8 ниже.
    /// </summary>
    [AvaloniaFact]
    public void BusyClose_ряд_кнопок_по_телу_макета()
    {
        var window = new BusyCloseWindow();

        try
        {
            window.Show();
            PanelTestStand.Settle();

            Assert.Equal(330, window.Height);

            var grid = Assert.IsType<Grid>(window.Content);
            var actions = grid.Children
                .OfType<StackPanel>()
                .Single(panel => Grid.GetRow(panel) == 5);
            var buttons = actions.Children.OfType<Button>().ToList();

            Assert.Equal(66, actions.Bounds.Height);
            Assert.Equal(2, buttons.Count);

            foreach (var button in buttons)
            {
                var top = button.TranslatePoint(default, window)?.Y ?? double.NaN;

                Assert.False(double.IsNaN(top), "кнопка ряда не померилась");
                Assert.Equal(34, button.Bounds.Height);
                Assert.Equal(VerticalAlignment.Top, button.VerticalAlignment);
                Assert.InRange(top, 243, 245);
                Assert.Equal(52, window.ClientSize.Height - (top + button.Bounds.Height), 1);
            }

            Assert.True(
                buttons[0].TranslatePoint(default, window)!.Value.X <
                buttons[1].TranslatePoint(default, window)!.Value.X,
                "порядок кнопок сломан");
        }
        finally
        {
            window.Close();
        }
    }
}
