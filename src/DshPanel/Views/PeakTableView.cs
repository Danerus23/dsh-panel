using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using DshPanel.Agents;
using DshPanel.Peak;
using DshPanel.Shell;

namespace DshPanel.Views;

/// <summary>
/// СЕТКА НЕДЕЛИ 7×24 — «когда дешевле» в окне «Пики и тарифы».
///
/// **От какого случая.** До t40 график был ТАБЛИЦЕЙ «День · Пик · Вне пика»; приёмка T22
/// (29.11.2026) показала, что утверждённый макет `peaks/peaks-window` рисует СЕТКУ недели:
/// дни строками, часы столбцами, пик залит, сегодняшняя строка выделена, клетка «сейчас» —
/// синяя с оранжевым углом (вариант B, кромка 1 px). Расхождение было 30,61 % / 38,52 %.
///
/// ⚠️ **Сетка ничего не решает.** Окна пика приходят из профиля агента
/// (<see cref="Agents.PeakWindow"/>), сдвиг часов — из <see cref="PeakDecisions.OffsetMinutes"/>,
/// «сейчас» — из того же мгновения, что и строки состояния. Второго расчёта тарифа здесь нет.
/// </summary>
public static class PeakTableView
{
    /// <summary>Клетка сетки. По классам тема и проверки видят состояние, не читая цвет.</summary>
    public const string CellClass = "peakCell";

    /// <summary>Клетка внутри пика — залита тоном внимания.</summary>
    public const string PeakClass = "peakCellPeak";

    /// <summary>Клетка «сейчас» — заливка основным цветом.</summary>
    public const string NowClass = "peakCellNow";

    /// <summary>Подпись сегодняшнего дня — текстовая роль и полужирный, без подложки.</summary>
    public const string TodayClass = "peakDayToday";

    /// <summary>Оранжевый угол клетки «сейчас в пике» — вариант B макета.</summary>
    public const string CornerClass = "peakCellCorner";

    /// <summary>Класс строки таблицы — общий с ценовой и копийной таблицами (`TableGrid`).</summary>
    public const string SeparatorClass = "peakRow";

    /// <summary>Ширина разделителя снизу строки: тонкая линия, а не рамка.</summary>
    public const double SeparatorThickness = 1;

    /// <summary>Внутренний отступ строки снизу: без него разделитель прилипает к тексту.</summary>
    public const double RowBottomPadding = 4;

    /// <summary>Высота клетки и ширина колонки дней — числа макета (14 и 26).</summary>
    public const double CellHeight = 14;

    public const double DayColumnWidth = 26;

    /// <summary>Промежуток между колонкой дней и часами макета: 6 px (t64; 8 = 6 + два зазора 1).</summary>
    public const double DayGutter = 9;

    /// <summary>Правый отступ сетки внутри карточки: 6 px — сетка кончается там же, где у макета (t64).</summary>
    public const double TableRightInset = 6;

    /// <summary>Наполнить сетку: часы столбцами, дни строками, пик и «сейчас» — по состоянию.</summary>
    public static void Fill(
        Grid target,
        AgentProfile? agent,
        IReadOnlyList<PeakTableRow> rows,
        int offsetMinutes,
        DateTimeOffset now,
        bool inPeakNow)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(rows);

        target.Children.Clear();
        target.ColumnDefinitions.Clear();
        target.RowDefinitions.Clear();

        target.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(DayColumnWidth)));
        target.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(DayGutter)));
        for (var hour = 0; hour < 24; hour++) target.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

        target.RowDefinitions.Add(new RowDefinition(new GridLength(12)));
        for (var day = 0; day < 7; day++) target.RowDefinitions.Add(new RowDefinition(new GridLength(CellHeight)));

        target.ColumnSpacing = 1;
        target.RowSpacing = 1;

        // ЧАСЫ: 24 подписи, 00…23 — как в макете. Пустая клетка над днями остаётся пустой.
        for (var hour = 0; hour < 24; hour++)
        {
            var label = new TextBlock
            {
                Text = hour.ToString("00", CultureInfo.InvariantCulture),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
            };

            SetFont(label, PanelTokens.LabelSizeKey);
            SetInk(label, PanelTokens.MutedKey);

            Grid.SetRow(label, 0);
            Grid.SetColumn(label, hour + 2);
            target.Children.Add(label);
        }

        if (agent is null) return;

        var localNow = now.AddMinutes(offsetMinutes);
        var today = (int)localNow.DayOfWeek;
        var nowHour = localNow.Hour;

        var windows = agent.PeakWindows
            .Select(window => Local(window, offsetMinutes))
            .ToList();

        for (var day = 0; day < 7; day++)
        {
            var weekday = (day + 1) % 7;

            var dayLabel = new TextBlock
            {
                Text = day < rows.Count ? rows[day].Day : string.Empty,
                VerticalAlignment = VerticalAlignment.Center,
            };

            SetFont(dayLabel, PanelTokens.LabelSizeKey);
            SetInk(dayLabel, weekday == today ? PanelTokens.TextKey : PanelTokens.MutedKey);

            if (weekday == today)
            {
                dayLabel.Classes.Add(TodayClass);
                dayLabel.FontWeight = FontWeight.SemiBold;

                // ЦВЕТОМ ЕДИНСТВЕННЫМ ПРИЗНАКОМ «СЕГОДНЯ» БЫТЬ НЕ МОЖЕТ (WCAG 1.4.1): слово
                // «сегодня» остаётся в доступном имени — глазами его даёт выделенная строка.
                AutomationProperties.SetName(
                    dayLabel,
                    string.Format(
                        CultureInfo.CurrentCulture,
                        PanelStrings.PeakDayTodayFormat,
                        day < rows.Count ? rows[day].Day : string.Empty));
            }

            Grid.SetRow(dayLabel, day + 1);
            Grid.SetColumn(dayLabel, 0);
            target.Children.Add(dayLabel);

            for (var hour = 0; hour < 24; hour++)
            {
                var peak = windows.Any(window => Covers(window, weekday, hour));
                var isNow = weekday == today && hour == nowHour;

                var cell = Cell(peak, isNow, isNow && inPeakNow);

                Grid.SetRow(cell, day + 1);
                Grid.SetColumn(cell, hour + 2);
                target.Children.Add(cell);
            }
        }

        AutomationProperties.SetName(target, PanelStrings.PeakTableTitle);
    }

    /// <summary>Одна клетка: подложка, заливка пика, синяя «сейчас» и оранжевый угол варианта B.</summary>
    private static Border Cell(bool peak, bool now, bool corner)
    {
        var cell = new Border
        {
            Height = CellHeight,
            CornerRadius = new CornerRadius(1),
            Classes = { CellClass },
        };

        if (peak)
        {
            cell.Classes.Add(PeakClass);
            SetBackground(cell, PanelTokens.WarnDotKey);
        }
        else
        {
            SetBackground(cell, PanelTokens.Surface2Key);
        }

        if (!now) return cell;

        cell.Classes.Add(NowClass);
        SetBackground(cell, PanelTokens.PrimaryKey);

        if (!corner) return cell;

        // ВАРИАНТ B (слово владельца): синяя клетка и оранжевый угол в правом верхнем углу;
        // кромка 1 px цвета подложки отделяет «сейчас» от залитого пика.
        cell.Classes.Add(CornerClass);
        cell.BorderThickness = new Thickness(1);
        SetBorder(cell, PanelTokens.SurfaceKey);

        var triangle = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M6,0 L6,6 L0,0 Z"),
            Width = 6,
            Height = 6,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Stretch = Stretch.None,
        };

        triangle.Classes.Add(CornerClass);
        SetFill(triangle, PanelTokens.WarnDotKey);
        cell.Child = triangle;

        return cell;
    }

    /// <summary>Окно, приведённое к местному времени: дни после сдвига и границы в минутах суток.</summary>
    private readonly record struct LocalWindow(int[] Days, int From, int To)
    {
        public bool Wrap => To <= From;
    }

    private static LocalWindow Local(Agents.PeakWindow window, int offsetMinutes)
    {
        var from = Mod(window.FromMinutes + offsetMinutes, 1440);
        var to = Mod(window.ToMinutes + offsetMinutes, 1440);
        var shift = DayShift(window.FromMinutes + offsetMinutes);

        var days = window.Days.Select(day => Mod(day + shift, 7)).Distinct().ToArray();

        return new LocalWindow(days, from, to);
    }

    private static bool Covers(LocalWindow window, int weekday, int hour)
    {
        if (!window.Days.Contains(weekday)) return false;

        var minutes = hour * 60;

        return window.Wrap
            ? minutes >= window.From || minutes < window.To
            : minutes >= window.From && minutes < window.To;
    }

    private static int Mod(int value, int modulus) => ((value % modulus) + modulus) % modulus;

    private static int DayShift(int minutes) => minutes >= 0
        ? minutes / 1440
        : -((-minutes + 1439) / 1440);

    private static void SetBackground(Border target, string key)
    {
        if (Application.Current?.TryFindResource(key, Application.Current.ActualThemeVariant, out var value) == true
            && value is IBrush brush)
        {
            target.Background = brush;
        }
    }

    private static void SetBorder(Border target, string key)
    {
        if (Application.Current?.TryFindResource(key, Application.Current.ActualThemeVariant, out var value) == true
            && value is IBrush brush)
        {
            target.BorderBrush = brush;
        }
    }

    private static void SetFill(Avalonia.Controls.Shapes.Path target, string key)
    {
        if (Application.Current?.TryFindResource(key, Application.Current.ActualThemeVariant, out var value) == true
            && value is IBrush brush)
        {
            target.Fill = brush;
        }
    }

    private static void SetFont(TextBlock target, string key)
    {
        if (Application.Current?.TryFindResource(key, Application.Current.ActualThemeVariant, out var value) == true
            && value is double size)
        {
            target.FontSize = size;
        }
    }

    private static void SetInk(TextBlock target, string key)
    {
        if (Application.Current?.TryFindResource(key, Application.Current.ActualThemeVariant, out var value) == true
            && value is IBrush brush)
        {
            target.Foreground = brush;
        }
    }
}
