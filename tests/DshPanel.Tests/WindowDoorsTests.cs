using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ГДЕ КАКАЯ ДВЕРЬ В ГЛАВНОМ ОКНЕ. Решения владельца 27.09.2026:
///
/// * *«кнопка настройки не должна быть в одном ряду с кнопками управления сервером»*;
/// * *«„о программе“ не туда воткнул. Предлагаю перенести вообще в настройки»*.
///
/// Отсюда три обещания, и каждое проверяется отдельно:
///
/// 1. **ряд управления сервером — только про сервер**: «Запустить», «Остановить», «Отвязаться».
///    Ни настроек, ни копий рядом с «Запустить» нет;
/// 2. **шапка**: слева имя панели, справа «Копии и восстановление…» и «Настройки…» — одним рядом;
/// 3. **двери «О программе» в этом окне БОЛЬШЕ НЕТ** — она переехала в настройки, и её место
///    сторожит <c>AboutDoorTests</c>: дверь, оставшаяся в двух окнах, вернула бы человеку
///    ту самую путаницу, из-за которой её и переносили.
///
/// ⚠️ Проверяется и ГЕОМЕТРИЯ, а не только родство в дереве: двери могут быть «не в ряду
/// сервера» и всё же стоять рядом с «Запустить» по вертикали — этого владелец и не хотел.
/// </summary>
[Collection(PanelLookCollection.Name)]
public class WindowDoorsTests
{
    /// <summary>Окно панели с найденным чужим сервером: тогда видны ВСЕ кнопки, включая встраивание.</summary>
    private static MainWindow Stand()
    {
        var window = PanelTestStand.MainWith(new PanelTestStand.StubServer(ServerState.Stopped(0))
        {
            Found = new FoundServer(3081, 4242, "node"),
        });

        window.Show();
        PanelTestStand.Settle();

        return window;
    }

    private static Button Require(Window window, string name)
    {
        var button = window.FindControl<Button>(name);
        Assert.NotNull(button);

        return button!;
    }

    /// <summary>
    /// РЯД УПРАВЛЕНИЯ СЕРВЕРОМ — ТОЛЬКО ПРО СЕРВЕР. Это первое, что сказал владелец: настройки
    /// не должны стоять в одном ряду с кнопками управления сервером, и рядом с «Запустить»
    /// не должно быть ни настроек, ни копий.
    /// </summary>
    [AvaloniaFact]
    public void В_столбце_управления_сервером_нет_посторонних_кнопок()
    {
        var window = Stand();

        var start = Require(window, "StartServerButton");
        var stack = start.Parent as StackPanel;

        Assert.NotNull(stack);

        var inRow = stack!.Children
            .OfType<Button>()
            .Select(button => button.Name)
            .Where(name => name is not null)
            .ToList();

        // ⚠️ ПОРЯДОК — ЧАСТЬ ОБЕЩАНИЯ (макет T3): главное действие состояния, потом ремонт,
        // остановка, «поднять заново», «отвязаться» и последней «Перезапустить». «Открыть журнал»
        // живёт в ПЛИТКЕ ЖУРНАЛА — там, где о журнале и говорят.
        Assert.Equal(
            new[]
            {
                "StartServerButton", "RepairEngineButton", "StopServerButton",
                "RecoverOwnServerButton", "DetachServerButton", "RestartServerButton",
            },
            inRow);

        // И обратная сторона обещания: дверей в столбце сервера нет НИ ОДНОЙ — ни в столбце,
        // ни где-то ещё внутри карточки вердикта (карточка — предок столбца).
        var empty = new List<string>();

        foreach (var name in new[] { "SettingsButton", "BackupsButton" })
        {
            var button = Require(window, name);

            if (stack.Children.Contains(button) ||
                button.GetVisualAncestors().Contains(stack.Parent))
            {
                empty.Add(name);
            }
        }

        Assert.True(
            empty.Count == 0,
            "двери стоят в карточке вердикта: " + string.Join(", ", empty) +
            ". Столбец управления сервером и полоса дверей больше не смешиваются.");

        window.Close();
    }

    /// <summary>
    /// ШАПКА: слева имя панели, СПРАВА «Копии и восстановление…» и «Настройки…» — одним рядом.
    /// Справа значит «правее имени» и «в правой колонке», а не «где-то в окне».
    /// </summary>
    [AvaloniaFact]
    public void В_нижней_полосе_двери_справа_а_имя_панели_в_заголовке()
    {
        var window = Stand();

        var backups = Require(window, "BackupsButton");
        var settings = Require(window, "SettingsButton");

        // ИМЯ ПАНЕЛИ — В ЗАГОЛОВКЕ ОКНА (макет T3: сверху отведено 32 точки — это строка ОС).
        Assert.Equal(PanelStrings.MainWindowTitle, window.Title);
        Assert.Equal("DSH Panel 2.0", window.Title);

        // Обе двери — соседи в ОДНОМ ряду: две разные двери в двух разных углах читались бы
        // как разные по смыслу.
        var row = backups.Parent as StackPanel;
        Assert.NotNull(row);
        Assert.Same(row, settings.Parent);

        // И ряд прижат ВПРАВО в своей полосе — не растянут по всей ширине окна.
        Assert.Equal(HorizontalAlignment.Right, row!.HorizontalAlignment);

        var titleTop = backups.TranslatePoint(new Point(0, 0), window);
        var backupsTop = backups.TranslatePoint(new Point(0, 0), window);
        var settingsTop = settings.TranslatePoint(new Point(0, 0), window);

        Assert.NotNull(titleTop);
        Assert.NotNull(backupsTop);
        Assert.NotNull(settingsTop);

        var where = $"копии X={backupsTop!.Value.X:0.#}, настройки X={settingsTop!.Value.X:0.#}, " +
                    $"ширина окна {window.ClientSize.Width:0.#}";

        Assert.True(settingsTop.Value.X > backupsTop.Value.X, $"«Настройки…» не правее «Копий…» — {where}");

        // Обе внутри окна: дверь, уехавшая за край, — это недостижимая дверь (дефект Д2).
        Assert.True(
            settingsTop.Value.X + settings.Bounds.Width <= window.ClientSize.Width + 0.5,
            $"двери полосы не вмещаются в окно — {where}");

        // И двери стоят НИЖЕ содержимого: полоса — не шапка, а подвал окна.
        var content = window.FindControl<ScrollViewer>("MainContentScroll");
        Assert.NotNull(content);

        var contentBottom = content!.TranslatePoint(new Point(0, content.Bounds.Height), window);
        Assert.NotNull(contentBottom);

        Assert.True(
            backupsTop.Value.Y >= contentBottom.Value.Y - 0.5,
            $"полоса дверей не ниже содержимого — двери Y={backupsTop.Value.Y:0.#}, содержимое кончается {contentBottom.Value.Y:0.#}");

        window.Close();
    }

    /// <summary>
    /// ДВЕРИ «О ПРОГРАММЕ» В ГЛАВНОМ ОКНЕ БОЛЬШЕ НЕТ (слова владельца: «„о программе“ не туда
    /// воткнул. Предлагаю перенести вообще в настройки»). Проверка именно про ОТСУТСТВИЕ:
    /// дверь, оставшаяся тут «на всякий случай», вернула бы ту самую путаницу, из-за которой
    /// её переносили.
    ///
    /// ⚠️ Ищется по ИМЕНИ органа, а не по подписи: подпись переводят, и поиск по ней перестал бы
    /// что-либо значить на английском языке. Где дверь теперь — <c>AboutDoorTests</c>.
    /// </summary>
    [AvaloniaFact]
    public void В_главном_окне_двери_о_программе_больше_нет()
    {
        var window = Stand();

        Assert.Null(window.FindControl<Control>("AboutButton"));

        // Прежнее место двери (нижний левый угол содержимого) занято карточкой баланса: там,
        // где стояла кнопка, теперь ничего не осталось — «пустое место» тут не дефект, а след
        // переезда, и проверка называет его прямо.
        var main = window.FindControl<StackPanel>("MainContent");
        Assert.NotNull(main);

        var buttons = main!.Children.OfType<Button>().Select(button => button.Name).ToList();

        Assert.DoesNotContain("AboutButton", buttons);

        window.Close();
    }

    /// <summary>
    /// ЩЕЛЧОК ПО КАЖДОЙ ДВЕРИ ПОДНИМАЕТ СВОЮ ПРОСЬБУ РОВНО ОДИН РАЗ — и подписи у дверей
    /// из строк панели. Ворота «нет текста в разметке» имена кнопок не защищают: имя совпадает
    /// с <c>x:Name</c>, и подпись обязана подтверждать проверка.
    /// </summary>
    [AvaloniaFact]
    public void Каждая_дверь_подписана_и_поднимает_свою_просьбу()
    {
        var window = Stand();

        var settings = Require(window, "SettingsButton");
        var backups = Require(window, "BackupsButton");

        Assert.Equal(PanelStrings.SettingsMenuText, PanelTestStand.Label(settings));
        Assert.Equal(PanelStrings.BackupsButton, PanelTestStand.Label(backups));

        var asked = (Settings: 0, Backups: 0);

        window.SettingsRequested += () => asked.Settings++;
        window.BackupsRequested += () => asked.Backups++;

        settings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        backups.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal((1, 1), asked);

        window.Close();
    }
}
