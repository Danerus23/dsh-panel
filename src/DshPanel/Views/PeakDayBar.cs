using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using DshPanel.Shell;

namespace DshPanel.Views;

/// <summary>
/// ШКАЛА СУТОК — 24 часа одной полосой: где сегодня окна пика и где в них сейчас человек.
///
/// **Зачем своим органом.** Это графика, а не текст: у неё нет переносов и строк, а доли
/// (минута → пиксель) пересчитываются на каждом такте. Собранная из Border’ов, она требовала бы
/// пересчёта ширин на каждое изменение размера окна — и на масштабе 200 % дала бы щели в один пиксель.
///
/// **Данные — чужие.** Окна приходят из <see cref="Peak.PeakTable"/> (единственный расчёт
/// расписания в панели), «сейчас» — часами окна, слово плашки — из словаря (его ставит окно).
/// Своих чисел шкала не выдумывает.
///
/// **Числа — из макета** (`_team\redesign\main\app.css`, круг 13, слово владельца 29.11.2026), ни
/// одно не подобрано: полоса 20 (`--bar`), заливка пика — 12, линейка делений — 6 под ней,
/// вертикаль «сейчас» — 2 px на всю высоту полосы, точка — 8 px с кольцом 2 px, плашка — 18 px
/// с текстом 12. Деления часов рисуются ОТДЕЛЬНЫМИ линиями с целой координатой: прежний
/// `repeating-linear-gradient` гасил линию на дробной координате, и из 25 отметок читались 18.
///
/// **Две темы.** Ни одного цвета внутри: кисти берутся из токенов вида по имени роли
/// (<see cref="PanelTokens"/>), поэтому тёмная тема — это те же роли с другими значениями.
///
/// **Доступность.** Полоса — украшение к словам: рядом стоят «вне пика»/«пик» и срок словами,
/// а плашка «сейчас 21:48» объявляется ИМЕНЕМ этого органа (слово — из словаря, его ставит окно).
/// </summary>
public sealed class PeakDayBar : Control
{
    private const int DayMinutes = 24 * 60;

    /// <summary>Часов в сутках: столько делений у линейки (плюс оба края — <see cref="Marks"/>).</summary>
    public const int Hours = 24;

    /// <summary>Отметок линейки: 24 деления = 25 линий, оба края входят (как SVG макета).</summary>
    public const int Marks = Hours + 1;

    /// <summary>Высота линейки делений (макет: `.daybar__ticks` 6 px) — всегда на светлом треке.</summary>
    public const double RulerHeight = 6;

    /// <summary>Высота плашки «сейчас 21:48» (макет: `.daynow` 18 px).</summary>
    public const double PlateHeight = 18;

    /// <summary>Ширина вертикали «сейчас» (макет: `.daybar__now` 2 px).</summary>
    public const double NowWidth = 2;

    /// <summary>Точка на маркере (макет: 8 px) и её кольцо (2 px) — точка видна и на оранжевом пике.</summary>
    public const double DotSize = 8;

    /// <summary>Кольцо вокруг точки — цветом подложки, шириной 2 px (макет: `box-shadow 0 0 0 2px`).</summary>
    public const double DotRing = 2;

    /// <summary>Поле плашки слева и справа (макет: `padding: 0 6px`).</summary>
    public const double PlatePadding = 6;

    private readonly Typeface _plateFace;

    public PeakDayBar()
    {
        _plateFace = new Typeface(
            Token(PanelTokens.FontKey, FontFamily.Default),
            FontStyle.Normal,
            FontWeight.SemiBold);

        // ПОЛОСА НЕ ПРИТВОРЯЕТСЯ КНОПКОЙ ИЛИ ПОЛЕМ: она читается как «сейчас 21:48» (если плашка
        // есть) и ничего не обещает нажатием. Имя ставится вместе с плашкой — см. `NowLabel`.
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Content);
    }

    /// <summary>Окна пика сегодня: пары «от — до» в минутах от полуночи.</summary>
    public IReadOnlyList<(int From, int To)> Spans { get; set; } = Array.Empty<(int From, int To)>();

    /// <summary>Сколько минут прошло с полуночи; <c>null</c> — маркер не рисуется.</summary>
    public int? NowMinutes { get; set; }

    /// <summary>
    /// Текст плашки над маркером («сейчас 21:48»); пусто — плашки нет. Слово даёт словарь, а не
    /// шкала: у неё, как у графики, своих слов нет (`PanelStrings.PeakNowTimeFormat` зовёт окно).
    /// </summary>
    public string NowLabel
    {
        get => _nowLabel;
        set
        {
            _nowLabel = value ?? string.Empty;

            // ЧИТАЛКА ЭКРАНА СЛЫШИТ РОВНО ТО, ЧТО НАПИСАНО НА ПЛАШКЕ: время суток иначе не узнать
            // ничем — на шкале оно не подписано.
            AutomationProperties.SetName(this, _nowLabel);

            InvalidateVisual();
        }
    }

    private string _nowLabel = string.Empty;

    /// <summary>
    /// Доля суток, где стоит маркер «сейчас» (0…1); <c>null</c> — маркера нет. Считается по тем же
    /// минутам, что и рисование: второго расчёта положения в окне нет, и разойтись двум видам негде.
    /// </summary>
    public double? NowFraction => NowMinutes is { } minutes
        ? Math.Clamp(minutes, 0, DayMinutes) / (double)DayMinutes
        : null;

    /// <summary>
    /// Высота: плашка (18) и полоса (роль `--bar`, 20). Ширина — вся доступная. Мера полосы — из
    /// утверждённых токенов, а не из своего числа: та же роль, что у полосы хода в других окнах.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        var bar = Token(PanelTokens.BarHeightKey, 20d);

        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;

        return new Size(width, PlateHeight + bar);
    }

    /// <summary>
    /// X-координаты отметок линейки для ширины полосы: 25 линий, 24 деления, без пропусков.
    /// Координаты ЦЕЛЫЕ — на дробной линия гасла от сглаживания (замер круга 13: 18 отметок из 25).
    /// </summary>
    public static IReadOnlyList<double> TickPositions(double width)
    {
        var inner = Math.Max(0, width - 2);
        var marks = new double[Marks];

        for (var index = 0; index < Marks; index++)
        {
            marks[index] = 1 + Math.Round(inner * index / Hours, MidpointRounding.AwayFromZero);
        }

        return marks;
    }

    /// <summary>Рисование: плашка, трек, окна пика, линейка делений, маркер «сейчас» с точкой.</summary>
    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;

        if (width <= 0 || height <= 0) return;

        var track = Brush(PanelTokens.Surface2Key);
        var edge = Brush(PanelTokens.NeutralDotKey);
        var peak = Brush(PanelTokens.WarnDotKey);
        var now = Brush(PanelTokens.LinkKey);
        var surface = Brush(PanelTokens.SurfaceKey);
        var ruler = Brush(PanelTokens.MutedKey);

        var barHeight = Math.Max(0, height - PlateHeight);
        var top = PlateHeight;

        // ТРЕК: подложка и видимая кромка (3:1 по границе — иначе пустой день не читается вовсе).
        context.DrawRectangle(track, new Pen(edge, 1), new Rect(0, top, width, barHeight), 3, 3);

        // ДОЛИ СЧИТАЮТСЯ ПО ВНУТРЕННЕЙ ШИРИНЕ: кромка полосы съедает точку с каждой стороны, иначе
        // окно «18:00» уехало бы за край.
        var inner = Math.Max(0, width - 2);
        var content = Math.Max(0, barHeight - 2);

        // ЗАЛИВКА ПИКА — 12 px: линейка делений (6) под ней всегда остаётся на светлом треке.
        var fill = Math.Max(0, content - RulerHeight);

        foreach (var (from, to) in Spans)
        {
            var left = 1 + (inner * from / DayMinutes);
            var right = 1 + (inner * Math.Min(DayMinutes, to) / DayMinutes);
            if (right <= left) continue;

            context.DrawRectangle(peak, null, new Rect(left, top + 1, right - left, fill));
        }

        // ЛИНЕЙКА ДЕЛЕНИЙ: 25 отдельных линий по 1 px в нижних 6 px полосы, целые координаты.
        var rulerTop = top + 1 + fill;
        var rulerPen = new Pen(ruler, 1, lineCap: PenLineCap.Flat);

        foreach (var mark in TickPositions(width))
        {
            context.DrawLine(rulerPen, new Point(mark + 0.5, rulerTop), new Point(mark + 0.5, rulerTop + RulerHeight));
        }

        if (NowFraction is not { } fraction) return;

        // МАРКЕР «СЕЙЧАС»: вертикаль 2 px на всю высоту полосы (и на 3 px выше/ниже — он виден и на пике).
        var x = 1 + (inner * fraction);
        var centre = Math.Round(x);

        context.DrawRectangle(now, null, new Rect(centre - (NowWidth / 2), top - 3, NowWidth, barHeight + 6));

        // ТОЧКА 8 px С КОЛЬЦОМ 2 px: кольцо цветом подложки, чтобы точка читалась и на оранжевом пике.
        var dotCentre = new Point(centre + (NowWidth / 2), top + 2);
        var outer = (DotSize / 2) + DotRing;

        context.DrawEllipse(surface, null, dotCentre, outer, outer);
        context.DrawEllipse(now, null, dotCentre, DotSize / 2, DotSize / 2);

        if (_nowLabel.Length == 0) return;

        // ПЛАШКА: правый край — у маркера (макет: `translateX(-100%)`), высота 18, текст 12 px.
        var text = new FormattedText(
            _nowLabel,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            _plateFace,
            Token(PanelTokens.LabelSizeKey, 12d),
            surface);

        var plateWidth = text.Width + (PlatePadding * 2);

        // У самых ранних часов плашка не вылезает за полосу: она прижимается к левому краю.
        var plateLeft = Math.Clamp(centre - plateWidth, 0, Math.Max(0, width - plateWidth));

        // СКРУГЛЕНИЕ — РОЛЬЮ (`--r-sm`), а не своим числом: та же мера у плашек панели.
        var radius = Token(PanelTokens.RadiusSmallKey, new CornerRadius(4)).TopLeft;

        context.DrawRectangle(
            now,
            null,
            new Rect(plateLeft, 0, plateWidth, PlateHeight),
            radius,
            radius);

        context.DrawText(text, new Point(plateLeft + PlatePadding, (PlateHeight - text.Height) / 2));
    }

    /// <summary>Кисть роли из токенов вида; если ресурса нет — нейтральная серая (кадр не пустой).</summary>
    private IBrush Brush(string key) => Token<IBrush>(key, Brushes.Gray);

    /// <summary>
    /// Значение токена текущей темы. Спрашивается у приложения, а не у окна: шкала живёт и в проверке
    /// без экрана, где нет ни одного предка, и тогда ответ — умолчание, а не исключение и не ноль.
    /// </summary>
    private static T Token<T>(string key, T fallback)
    {
        var application = Application.Current;

        return application is not null
            && application.TryFindResource(key, application.ActualThemeVariant, out var value)
            && value is T typed
                ? typed
                : fallback;
    }
}

/// <summary>
/// ПОДПИСИ ЧАСОВ ПОД ШКАЛОЙ СУТОК — «00 03 06 09 12 15 18 21 24» (круг 13, слово владельца
/// 29.11.2026): каждые три часа, шаг 12,5 %, и каждая подпись стоит РОВНО над своим часом.
///
/// Первая подпись прижата к левому краю полосы, последняя — к правому, остальные центрируются на
/// своём часе (макет: `translateX(-50%)`, у крайних — `none` / `-100%`). Это числа шкалы, а не слова:
/// в словаре им делать нечего — их не переводят.
/// </summary>
public sealed class PeakDayTicks : Panel
{
    /// <summary>Подпись каждые столько часов (макет: 9 подписей на сутки).</summary>
    public const int Step = 3;

    /// <summary>Сколько подписей у шкалы: 24 / 3 + 1 = 9.</summary>
    public const int Labels = (PeakDayBar.Hours / Step) + 1;

    public PeakDayTicks()
    {
        for (var hour = 0; hour <= PeakDayBar.Hours; hour += Step)
        {
            Children.Add(new TextBlock
            {
                Text = hour.ToString("00", CultureInfo.InvariantCulture),
                Classes = { "panelQuiet" },
            });
        }
    }

    /// <summary>Высота — по самой подписи (роль `panelQuiet`, 12 px): своего кегля панель не заводит.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        var height = 0d;

        foreach (var child in Children)
        {
            child.Measure(Size.Infinity);
            height = Math.Max(height, child.DesiredSize.Height);
        }

        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = finalSize.Width;
        var last = Children.Count - 1;

        for (var index = 0; index < Children.Count; index++)
        {
            var child = Children[index];
            var labelWidth = Math.Min(child.DesiredSize.Width, width);

            var left = index == 0
                ? 0
                : index == last
                    ? width - labelWidth
                    : (width * index / last) - (labelWidth / 2);

            child.Arrange(new Rect(Math.Clamp(left, 0, Math.Max(0, width - labelWidth)), 0, labelWidth, child.DesiredSize.Height));
        }

        return finalSize;
    }
}
