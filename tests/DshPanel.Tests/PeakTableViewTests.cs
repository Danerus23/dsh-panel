using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using DshPanel.Agents;
using DshPanel.Peak;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// СЕТКА НЕДЕЛИ 7×24 В ОКНЕ «ПИКИ И ТАРИФЫ» (t40, приёмка T22).
///
/// Утверждённый макет `peaks/peaks-window` рисует сетку: дни строками, 24 часа столбцами,
/// пик залит, сегодняшняя строка помечена словом и тоном, клетка «сейчас» синяя, а внутри пика —
/// с оранжевым углом (вариант B, кромка 1 px). Проверки ниже стерегут ровно это.
/// </summary>
[Collection(PanelLookCollection.Name)]
public class PeakTableViewTests
{
    private static readonly AgentProfile Agent = AgentCatalog.DeepSeek;

    private static (Grid Grid, IReadOnlyList<PeakTableRow> Rows) Build(
        DateTimeOffset? now = null,
        bool inPeakNow = false,
        AgentProfile? agent = null)
    {
        var rows = PeakTable.Rows(Agent, offsetMinutes: 0);
        var grid = new Grid();

        PeakTableView.Fill(
            grid,
            agent ?? Agent,
            rows,
            offsetMinutes: 0,
            now ?? new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero),
            inPeakNow);

        return (grid, rows);
    }

    private static Border CellAt(Grid grid, int day, int hour) => grid.Children
        .OfType<Border>()
        .Single(cell => Grid.GetRow(cell) == day + 1 && Grid.GetColumn(cell) == hour + 2);

    private static TextBlock DayLabel(Grid grid, int day) => grid.Children
        .OfType<TextBlock>()
        .Single(block => Grid.GetRow(block) == day + 1 && Grid.GetColumn(block) == 0);

    /// <summary>СЕТКА — ЭТО 24 ЧАСА СТОЛБЦАМИ И 7 ДНЕЙ СТРОКАМИ: 24 подписи часов, 7 подписей дней, 168 клеток.</summary>
    [AvaloniaFact]
    public void Сетка_двадцать_четыре_часа_на_семь_дней()
    {
        var (grid, rows) = Build();

        Assert.Equal(24 + 7 + 7 * 24, grid.Children.Count);

        var hours = grid.Children
            .OfType<TextBlock>()
            .Where(block => Grid.GetRow(block) == 0)
            .OrderBy(block => Grid.GetColumn(block))
            .Select(block => block.Text)
            .ToList();

        Assert.Equal(24, hours.Count);
        Assert.Equal("00", hours[0]);
        Assert.Equal("23", hours[23]);

        for (var day = 0; day < 7; day++) Assert.Equal(rows[day].Day, DayLabel(grid, day).Text);

        Assert.Equal(PeakTableView.DayColumnWidth, grid.ColumnDefinitions[0].Width.Value);
        Assert.Equal(PeakTableView.CellHeight, grid.RowDefinitions[1].Height.Value);
    }

    /// <summary>
    /// ПИК ЗАЛИТ ПО ОКНАМ АГЕНТА: будни 01–04 и 06–10, выходные пусты. Ни одного «пика» вне окон.
    /// </summary>
    [AvaloniaFact]
    public void Пик_залит_только_в_окнах_агента()
    {
        var (grid, _) = Build();

        for (var day = 0; day < 7; day++)
        {
            var weekday = (day + 1) % 7;

            for (var hour = 0; hour < 24; hour++)
            {
                var expected = weekday is >= 1 and <= 5
                    && (hour is >= 1 and < 4 || hour is >= 6 and < 10);

                Assert.Equal(expected, CellAt(grid, day, hour).Classes.Contains(PeakTableView.PeakClass));
            }
        }
    }

    /// <summary>СЕГОДНЯШНЯЯ СТРОКА ПОМЕЧЕНА СЛОВОМ И ТОНОМ: «сегодня» в доступном имени, класс — на подписи.</summary>
    [AvaloniaFact]
    public void Сегодняшний_день_помечен_словом_и_классом()
    {
        // 26.11.2026 — четверг (день 3 при счёте с понедельника).
        var (grid, rows) = Build(now: new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero));

        const int today = 3;

        var label = DayLabel(grid, today);

        Assert.Contains(PeakTableView.TodayClass, label.Classes);
        Assert.Equal(FontWeight.SemiBold, label.FontWeight);

        var name = AutomationProperties.GetName(label);

        Assert.Contains(
            string.Format(CultureInfo.CurrentCulture, PanelStrings.PeakDayTodayFormat, rows[today].Day),
            name,
            StringComparison.Ordinal);

        for (var day = 0; day < 7; day++)
        {
            if (day == today) continue;

            Assert.DoesNotContain(PeakTableView.TodayClass, DayLabel(grid, day).Classes);
        }
    }

    /// <summary>КЛЕТКА «СЕЙЧАС» — СИНЯЯ; ВНУТРИ ПИКА — С ОРАНЖЕВЫМ УГЛОМ И КРОМКОЙ (вариант B).</summary>
    [AvaloniaFact]
    public void Клетка_сейчас_синяя_а_внутри_пика_с_углом()
    {
        // Четверг 08:00 UTC — внутри окна 06:00–10:00.
        var (grid, _) = Build(
            now: new DateTimeOffset(2026, 11, 26, 8, 0, 0, TimeSpan.Zero),
            inPeakNow: true);

        var now = CellAt(grid, day: 3, hour: 8);

        Assert.Contains(PeakTableView.NowClass, now.Classes);
        Assert.Contains(PeakTableView.PeakClass, now.Classes);
        Assert.Contains(PeakTableView.CornerClass, now.Classes);
        Assert.NotNull(now.Child);
        Assert.Equal(1, now.BorderThickness.Left);

        // Вне пика угол не рисуется: синяя клетка и всё.
        var (outside, _) = Build(
            now: new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero),
            inPeakNow: false);

        var noon = CellAt(outside, day: 3, hour: 12);

        Assert.Contains(PeakTableView.NowClass, noon.Classes);
        Assert.DoesNotContain(PeakTableView.CornerClass, noon.Classes);
        Assert.Null(noon.Child);
    }

    /// <summary>БЕЗ АГЕНТА СЕТКИ НЕТ: остаются только подписи часов, ни одной выдуманной клетки.</summary>
    [AvaloniaFact]
    public void Без_агента_клеток_нет()
    {
        var rows = PeakTable.Rows(Agent, offsetMinutes: 0);
        var grid = new Grid();

        PeakTableView.Fill(
            grid,
            agent: null,
            rows,
            offsetMinutes: 0,
            new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero),
            inPeakNow: false);

        Assert.Equal(24, grid.Children.Count);
        Assert.Empty(grid.Children.OfType<Border>());
    }

    /// <summary>ПОВТОРНОЕ НАПОЛНЕНИЕ ЗАМЕНЯЕТ СЕТКУ, А НЕ ДОПОЛНЯЕТ ЕЁ.</summary>
    [AvaloniaFact]
    public void Повторное_наполнение_заменяет_сетку()
    {
        var (grid, rows) = Build();

        var before = grid.Children.Count;

        PeakTableView.Fill(
            grid,
            Agent,
            rows,
            offsetMinutes: 0,
            new DateTimeOffset(2026, 11, 27, 9, 0, 0, TimeSpan.Zero),
            inPeakNow: true);

        Assert.Equal(before, grid.Children.Count);
    }
}
