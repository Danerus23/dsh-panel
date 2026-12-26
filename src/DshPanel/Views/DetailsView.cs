using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DshPanel.Localization;
using DshPanel.Shell;

namespace DshPanel.Views;

/// <summary>Один факт раскрытия: подпись (132 px) и значение (переносится).</summary>
public sealed record DetailsFact(string Label, string Value)
{
    public DetailsFact(string label, string value, bool bad = false, bool warning = false) : this(label, value)
    {
        Bad = bad;
        Warning = warning;
    }

    /// <summary>Тон значения: авария (красный) — факт плохой, не «просто текст».</summary>
    public bool Bad { get; init; }

    /// <summary>Тон значения: внимание (жёлтый) — факт требует решения, но не авария.</summary>
    public bool Warning { get; init; }
}

/// <summary>
/// Секция раскрытия: заголовок 12 px SemiBold, линия над ним и факты под ним.
///
/// ⚠️ Секция НЕ раскрывается: <see cref="DetailsView"/> — это ровно ДВА уровня иерархии
/// (базовая строка → разворот). Третьего уровня у строки нет — так сказал владелец 19.11.2026
/// (`_team\bad-day\design3\design-itog4.md` §2 п. 4: «Достаточно 2-а уровня иерархии»),
/// и вложенная секция его завела бы молча.
/// </summary>
public sealed record DetailsSection(string Title, IReadOnlyList<DetailsFact> Facts, Control? Action = null);

/// <summary>
/// ГЛИФ ШЕВРОНА — ДВЕ ЛИНИИ, А НЕ ЗАЛИТАЯ ФИГУРА (DEF-231).
///
/// Отдельный тип, а не <c>Path</c> напрямую: <see cref="Avalonia.Controls.Shapes.Path"/> дерётся
/// с <c>System.IO.Path</c> за короткое имя, и в сборке побеждает случайность (CS0104). Заодно у глифа
/// есть имя, по которому его находит проверка.
/// </summary>
public sealed class ChevronGlyph : Avalonia.Controls.Shapes.Path
{
}

/// <summary>
/// РАСКРЫТИЕ СТРОКИ ВНИЗ — ОДИН ОРГАН НА ВСЕ ОКНА (C2-a, t44).
///
/// **Что это.** Базовая строка (её содержимое даёт вызывающий) и под ней — разворот с двумя
/// секциями: заголовок, линия, подписи-факты. Ровно два уровня, третьего нет.
///
/// **Откуда вид** (`_team\bad-day\design-itog3.md` §2 п. 2–4, `design-itog4.md` §2 п. 4–5):
/// * шеврон стоит В САМОЙ строке и поворачивается на 90° при раскрытии;
/// * раскрытие — высота 0→полная И прозрачность 0→1, 200 мс, кривая
///   `cubic-bezier(0.215,0.61,0.355,1)`; при «уменьшить движение» движения нет вовсе;
/// * подпись факта 132 px, 14 px между секциями, 6 px между фактами;
/// * текст переносится, фиксированных px вне размеров окна нет.
///
/// **Доступность.** Шеврон — настоящая кнопка: достижим Tab, у него есть имя
/// (<see cref="PanelStrings.DetailsExpand"/> / <see cref="PanelStrings.DetailsCollapse"/>) и
/// подсказка, меняющиеся по состоянию. Enter и Space переключают раскрытие и с фокуса на строке:
/// строка тоже берётся с клавиатуры. Шеврон есть ТОЛЬКО у раскрывающейся строки: секций нет —
/// нет ни шеврона, ни разворота (шеврон у нераскрывающейся строки обещал бы действие, которого нет).
///
/// ⚠️ **«Подробности» — заголовок списка, а не кнопка** (`words-c2.md` §2). Поэтому
/// <see cref="Heading"/> — текст, и второй кнопки «Подробности» этот орган не заводит.
/// </summary>
public sealed class DetailsView : UserControl
{
    /// <summary>Ширина колонки подписи в раскрытии (design-itog3 §2 п. 2).</summary>
    public const double LabelWidth = 132;

    /// <summary>Промежуток между секциями раскрытия.</summary>
    public const double SectionGap = 14;

    /// <summary>Промежуток между фактами одной секции.</summary>
    public const double FactGap = 6;

    /// <summary>Размер глифа шеврона: 10×10 — вида (DEF-231, `c2-ui-fix-plan.md` §4).</summary>
    public const double ChevronSize = 10;

    /// <summary>Толщина линий шеврона — 2 px (DEF-231): глиф нарисован ШТРИХОМ, а не заливкой.</summary>
    public const double ChevronWeight = 2;

    /// <summary>Цвет линий шеврона `#5F5F5F` — тот же серый, что у подписей строк (DEF-233).</summary>
    public static readonly Color ChevronColor = Color.Parse("#5F5F5F");

    /// <summary>Сколько идёт раскрытие: 200 мс — слово владельца, не «на глаз».</summary>
    public static readonly TimeSpan MotionDuration = TimeSpan.FromMilliseconds(200);

    /// <summary>Наша кривая раскрытия: `cubic-bezier(0.215,0.61,0.355,1)` (`90-our-deviations` п. 31).</summary>
    public static readonly (double X1, double Y1, double X2, double Y2) MotionBezier =
        (0.215, 0.61, 0.355, 1);

    /// <summary>Готовая кривая для перехода — одна на все раскрытия панели.</summary>
    public static Easing MotionEasing => new SplineEasing(MotionBezier.X1, MotionBezier.Y1, MotionBezier.X2, MotionBezier.Y2);

    /// <summary>
    /// ДВИЖЕНИЕ ВКЛЮЧЕНО? На рабочем столе «prefers-reduced-motion» — это системная настройка
    /// «Показывать анимацию в Windows» (`SPI_GETCLIENTAREAANIMATION`). Выключена — раскрытие
    /// происходит без движения (мгновенно), состояние и слова те же.
    ///
    /// ⚠️ **Это названное отображение, а не выдумка:** в вебе правило спрашивают у браузера,
    /// в настольной программе — у системы; другого источника у нас нет.
    /// </summary>
    public static bool MotionEnabled { get; set; } = SystemMotion.Enabled;

    /// <summary>
    /// КУРСОР-УКАЗАТЕЛЬ СТРОКИ: «по мне можно щёлкнуть» видно ещё до нажатия (DEF-229).
    /// Наружу — чтобы проверка утверждала именно ЭТОТ курсор, а не «какой-то не пустой».
    /// </summary>
    public static readonly Cursor RowCursor = new(StandardCursorType.Hand);

    private readonly ContentControl _row = new();
    private readonly Button _chevron;
    private readonly ChevronGlyph _chevronGlyph;
    private readonly RotateTransform _rotation = new();
    private readonly StackPanel _facts;
    private readonly TextBlock _heading = new();
    private readonly Border _panel;
    private readonly StackPanel _sections;

    /// <summary>СВОЁ СОДЕРЖИМОЕ ОРГАНА: базовая строка и разворот. Внешний `Content` — это не оно.</summary>
    private readonly StackPanel _layout;

    private bool _expanded;

    /// <summary>
    /// ВЫСОТА-ЦЕЛЬ РАСКРЫТИЯ: что панель обязана показать. Сравнивать надо с НЕЙ, а не с
    /// <c>MaxHeight</c>: во время перехода MaxHeight — промежуточное число, и сравнение с ним
    /// дёргало бы переход каждый кадр.
    /// </summary>
    private double _heightTarget = -1;

    /// <summary>Отпечаток содержимого, под который посчитана высота-цель (см. <see cref="ContentSignature"/>).</summary>
    private long _heightSignature = -1;

    /// <summary>Пересчёт высоты уже стоит в очереди — второй не нужен (раскладка просит его каждый проход).</summary>
    private bool _heightPending;
    private IReadOnlyList<DetailsSection> _content = Array.Empty<DetailsSection>();

    public DetailsView()
        : this(baseRow: null)
    {
    }

    /// <summary>
    /// Раскрывающаяся строка. <paramref name="baseRow"/> пуст — тогда содержимое строки кладут в
    /// <see cref="RowHost"/>: так базовая строка живёт в разметке окна, а не собирается кодом.
    /// </summary>
    public DetailsView(Control? baseRow)
    {
        // ШЕВРОН — ДВЕ ЛИНИИ 2 px #5F5F5F, 10×10 (DEF-231). Прежде здесь была ЗАЛИТАЯ геометрия 13×13:
        // она читалась как кнопка «пуск», а не как «раскрыть», и обещала другое действие.
        _chevronGlyph = new ChevronGlyph
        {
            Data = Geometry.Parse("M3,2 L7,5 L3,8"),
            Width = ChevronSize,
            Height = ChevronSize,
            Stretch = Stretch.None,
            Fill = null,
            Stroke = new SolidColorBrush(ChevronColor),
            StrokeThickness = ChevronWeight,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            RenderTransform = _rotation,
            RenderTransformOrigin = RelativePoint.Center,
        };

        _chevron = new Button
        {
            Content = _chevronGlyph,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4),
            MinWidth = 24,
            MinHeight = 24,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Focusable = true,
            IsTabStop = true,
            IsVisible = false,
            Cursor = new Cursor(StandardCursorType.Hand),
        };

        // Шеврон — орган раскрытия, а не кнопка панели: у него своя мера (24×24 и 4 отступа),
        // и класс говорит это проверке ритма кнопок.
        _chevron.Classes.Add("detailsChevron");

        _chevron.Click += (_, _) => Toggle();
        AutomationProperties.SetName(_chevron, PanelStrings.DetailsExpand);
        PanelToolTip.Set(_chevron, PanelStrings.TipDetailsExpand);

        _heading.Text = PanelStrings.DetailsHeading;
        _heading.Classes.Add("hint");
        _heading.FontSize = 12;
        _heading.TextWrapping = TextWrapping.Wrap;
        _heading.IsVisible = false;

        _facts = new StackPanel { Spacing = FactGap };
        _sections = new StackPanel { Spacing = SectionGap };
        _sections.Children.Add(_heading);
        _sections.Children.Add(_facts);

        _panel = new Border
        {
            Child = _sections,
            IsVisible = false,
            MaxHeight = 0,
            Opacity = 0,
            ClipToBounds = true,
            Margin = new Thickness(0, 4, 0, 0),
        };

        // ⚠️ Переходы ставятся ОДИН раз и только когда движение разрешено: при выключенном
        // движении мгновенное раскрытие обязано быть мгновенным, а не «очень быстрым».
        if (MotionEnabled) _panel.Transitions = Motion();

        // ВЫСОТА ИДЁТ ЗА СОДЕРЖИМЫМ НА КАЖДОЙ РАСКЛАДКЕ (DEF-229). Одной смены секций мало:
        // дверь секции переезжает в разворот и меряется СЛЕДУЮЩИМ проходом, ширина меняет перенос.
        // Замер внутри раскладки зацикливает её («Infinite layout loop»), поэтому пересчёт
        // откладывается на следующий шаг очереди.
        _sections.LayoutUpdated += (_, _) => RequestHeight();

        if (baseRow is not null) _row.Content = baseRow;

        // Базовая строка сама берётся с клавиатуры: Enter/Space на ней переключают раскрытие —
        // так строка остаётся органом, а не только текстом (WCAG 2.1.1).
        _row.Focusable = true;
        _row.KeyDown += (_, e) => OnKey(e);

        // ПРОЗРАЧНЫЙ ФОН — ЧАСТЬ ОРГАНА (DEF-229): без него щелчок по пустому месту полосы проваливался
        // бы в рамку окна, и «клик по строке» работал бы только по тексту.
        var rowLine = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Background = Brushes.Transparent,
        };
        Grid.SetColumn(_row, 0);
        rowLine.Children.Add(_row);
        Grid.SetColumn(_chevron, 1);
        rowLine.Children.Add(_chevron);

        // ВСЯ ПОЛОСА СТРОКИ — ОРГАН РАСКРЫТИЯ (DEF-229): щелчок в любом её месте, а не только по шеврону.
        rowLine.PointerPressed += OnRowPointer;

        var layout = new StackPanel();
        layout.Children.Add(rowLine);
        layout.Children.Add(_panel);

        // Своё содержимое запоминается ДО присвоения: обработчик внешнего `Content`
        // (см. `OnPropertyChanged`) отличает своё от чужого именно по этой ссылке.
        _layout = layout;
        Content = layout;
    }

    /// <summary>Куда положить содержимое базовой строки, когда её даёт разметка окна.</summary>
    public ContentControl RowHost => _row;

    /// <summary>
    /// ВНЕШНИЙ CONTENT — ЭТО БАЗОВАЯ СТРОКА, А НЕ ВЕСЬ ОРГАН (t45, дефект t44 назван).
    ///
    /// **От какого случая.** Разметка умеет класть содержимое прямо в орган:
    /// <c>&lt;views:DetailsView&gt;&lt;StackPanel&gt;…&lt;/StackPanel&gt;&lt;/views:DetailsView&gt;</c>, и делает
    /// это в окне копий для строк КУДА, РЕЖИМ и ЧТО ПОПАДЁТ. Это присвоение `Content` — свойства
    /// `ContentControl` — ЗАТИРАЛО всё содержимое органа вместе с шевроном и разворотом: строка
    /// выглядела нормально, но раскрыть её было нечем (проверка t44 звала `Toggle()` напрямую
    /// и дефекта не видела). Теперь внешнее содержимое становится БАЗОВОЙ СТРОКОЙ в
    /// <see cref="RowHost"/>, а свой вид (шеврон + разворот) возвращается на место.
    /// </summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);

        base.OnPropertyChanged(change);

        if (change.Property != ContentProperty) return;

        // Своё положили — делать нечего (и это же останавливает повтор после возврата ниже).
        if (ReferenceEquals(change.NewValue, _layout)) return;

        var incoming = change.NewValue as Control;

        // СНАЧАЛА свой вид — так внешний орган успевает отцепиться от ЭТОГО органа,
        // прежде чем стать базовой строкой: Control с родителем в чужое содержимое не кладётся.
        Content = _layout;

        if (incoming is not null) _row.Content = incoming;
    }
    /// <summary>Шеврон — для окна-таблицы, которое ставит его в СВОЮ строку (список копий).</summary>
    public Button Chevron => _chevron;

    /// <summary>Заголовок списка «Подробности» — текст, не кнопка: кнопки с этим словом нет.</summary>
    public string Heading
    {
        get => _heading.Text ?? string.Empty;
        set => _heading.Text = value;
    }

    /// <summary>Раскрыто ли сейчас. Состояние живёт ЗДЕСЬ — окно его не дублирует.</summary>
    public bool IsExpanded => _expanded;

    /// <summary>Панель раскрытия: её видят проверки (высота/прозрачность/переходы).</summary>
    public Border Panel => _panel;

    /// <summary>Секций нет — строка не раскрывается: шеврона у неё тоже нет.</summary>
    public bool CanExpand => _content.Count > 0;

    /// <summary>Сработало раскрытие или закрытие — окно может перестроить соседей.</summary>
    public event EventHandler? Toggled;

    /// <summary>Показать ровно эти две секции (третьего уровня не будет — он не предусмотрен).</summary>
    public void SetSections(IReadOnlyList<DetailsSection> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);

        _content = sections;
        _facts.Children.Clear();
        _sections.Children.Clear();
        _sections.Children.Add(_heading);
        _sections.Children.Add(_facts);

        foreach (var section in sections)
        {
            _sections.Children.Add(Line());

            var title = new TextBlock
            {
                Text = section.Title,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap,
            };
            title.Classes.Add("hint");

            _sections.Children.Add(title);

            foreach (var fact in section.Facts) _sections.Children.Add(FactLine(fact));

            // ДВЕРЬ СЕКЦИИ (маленькая кнопка) — последней: сначала факты, потом действие над ними.
            if (section.Action is not null) _sections.Children.Add(section.Action);
        }

        _heading.IsVisible = sections.Count > 0;
        _chevron.IsVisible = CanExpand;

        // КУРСОР — УКАЗАТЕЛЬ НА ВСЕЙ СТРОКЕ (DEF-229). Нераскрывающаяся строка курсора не меняет:
        // она ничего не обещает.
        _row.Cursor = CanExpand ? RowCursor : Cursor.Default;

        if (!CanExpand) Collapse();

        // СЕКЦИИ СМЕНИЛИСЬ — ВЫСОТА ИДЁТ ЗА НИМИ (DEF-229): иначе раскрытая панель осталась бы
        // прежней высоты и новые (или выросшие) факты обрезались бы её низом.
        RefreshHeight();
    }

    /// <summary>Переключить раскрытие — та же дверь у шеврона, у строки и у проверок.</summary>
    public void Toggle()
    {
        if (!CanExpand) return;

        if (_expanded) Collapse();
        else Expand();
    }

    /// <summary>Раскрыть: высота 0→полная и прозрачность 0→1 за <see cref="MotionDuration"/>.</summary>
    public void Expand()
    {
        if (!CanExpand || _expanded) return;

        _expanded = true;
        _panel.IsVisible = true;

        var height = MeasureHeight();

        if (MotionEnabled && _panel.Transitions is not null)
        {
            _heightTarget = height;
            _panel.MaxHeight = height;
            _panel.Opacity = 1;
        }
        else
        {
            _heightTarget = -1;
            _panel.MaxHeight = double.PositiveInfinity;
            _panel.Opacity = 1;
        }

        Rotate(90);
        RefreshWords();
        Toggled?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Закрыть: обратный ход тех же двух свойств.</summary>
    public void Collapse()
    {
        if (!_expanded)
        {
            // Первый вызов (строка ещё не раскрыта) — только привести вид в исходное.
            _panel.IsVisible = false;
            _heightTarget = -1;
            _panel.MaxHeight = 0;
            _panel.Opacity = 0;
            Rotate(0);
            RefreshWords();
            return;
        }

        _expanded = false;

        if (MotionEnabled && _panel.Transitions is not null)
        {
            _heightTarget = -1;
            _panel.MaxHeight = 0;
            _panel.Opacity = 0;
        }
        else
        {
            _heightTarget = -1;
            _panel.MaxHeight = 0;
            _panel.Opacity = 0;
        }

        _panel.IsVisible = false;
        Rotate(0);
        RefreshWords();
        Toggled?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Значок папки для маленьких дверей («Открыть папку копии»): своих значков у панели нет.</summary>
    public static Geometry FolderIcon() => Geometry.Parse("M1,3 H6 L7.5,5 H13 V12 H1 Z");

    /// <summary>Сменить состояние без события — для проверок и для пересборки таблицы.</summary>
    public void SetExpanded(bool expanded)
    {
        if (expanded == _expanded) return;

        if (expanded) Expand();
        else Collapse();
    }

    /// <summary>Переходы раскрытия — одни на все раскрытия: Opacity и MaxHeight, 200 мс.</summary>
    public static Transitions Motion() => new()
    {
        new DoubleTransition
        {
            Property = OpacityProperty,
            Duration = MotionDuration,
            Easing = MotionEasing,
        },
        new DoubleTransition
        {
            Property = MaxHeightProperty,
            Duration = MotionDuration,
            Easing = MotionEasing,
        },
    };

    private static Control Line() => new Border
    {
        Height = 1,
        Margin = new Thickness(0, 2, 0, 0),
        Background = new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)),
    };

    private Control FactLine(DetailsFact fact)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{LabelWidth},*") };

        var label = new TextBlock
        {
            Text = fact.Label,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Top,
        };
        label.Classes.Add("hint");

        var value = new TextBlock
        {
            Text = fact.Value,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Top,
        };

        if (fact.Bad) PanelLook.Tone(value, TrayTone.Bad);
        else if (fact.Warning) PanelLook.Tone(value, TrayTone.Warning);

        Grid.SetColumn(label, 0);
        Grid.SetColumn(value, 1);
        grid.Children.Add(label);
        grid.Children.Add(value);

        return grid;
    }

    /// <summary>
    /// ВЫСОТА РАСКРЫТИЯ ПО СОДЕРЖИМОМУ: мерим САМИ СЕКЦИИ, а не панель.
    ///
    /// Панель ограничена своим <c>MaxHeight</c>, поэтому её собственный замер уже обрезан и для
    /// ответа «сколько нужно фактам» не годится: мерить надо содержимое при бесконечной высоте.
    /// </summary>
    private double MeasureHeight()
    {
        // ШИРИНА — та, что у содержимого сейчас: по ней факты и переносятся. Пока вёрстки не было,
        // берём ширину органа, а если и её нет — щедрые 600 (как было).
        var width = _sections.Bounds.Width > 0 ? _sections.Bounds.Width
            : Bounds.Width > 0 ? Bounds.Width
            : 600;

        _sections.Measure(new Size(Math.Max(0, width), double.PositiveInfinity));
        return Math.Max(0, _sections.DesiredSize.Height);
    }

    /// <summary>
    /// ОТПЕЧАТОК СОДЕРЖИМОГО: сколько детей и какие у них меры (дёшево, БЕЗ ЗАМЕРА).
    ///
    /// Зачем: пересчёт меряет содержимое (<c>Measure</c> с бесконечной высотой), а тот замер объявляет
    /// следующий проход раскладки — и та снова просит пересчёт. Отпечаток рвёт этот круг: тот же
    /// набор с теми же мерами — мерить нечего. Меняется он сам, когда содержимое пересобрали
    /// или текст переехал на другую ширину.
    /// </summary>
    private long ContentSignature()
    {
        long signature = _sections.Children.Count;

        foreach (var child in _sections.Children)
        {
            if (child is not Layoutable layoutable || !layoutable.IsVisible) continue;

            signature = (signature * 31) + (long)Math.Round(layoutable.DesiredSize.Height * 10);
        }

        return signature;
    }

    /// <summary>
    /// ОТЛОЖИТЬ ПЕРЕСЧЁТ ВЫСОТЫ НА СЛЕДУЮЩИЙ ШАГ ОЧЕРЕДИ.
    ///
    /// Замер во время раскладки зацикливает её: <c>Measure</c> идёт с другим ограничением, чем у родителя,
    /// и каждый проход объявляет следующий. Поэтому раскладка только ПРОСИТ пересчёт, а мерит он уже
    /// после неё. Повторный запрос до исполнения не ставится — очередь не забивается кадрами.
    /// </summary>
    private void RequestHeight()
    {
        if (_heightPending || !_expanded) return;

        _heightPending = true;

        // НИТКА ИНТЕРФЕЙСА — ТОЛЬКО ЧЕРЕЗ ДВЕРЬ (`Shell\UiThread`): прямой `Dispatcher.UIThread`
        // на нитке без диспетчера заводит ЕГО на этой нитке и отбирает нитку у прогона проверок.
        if (!UiThread.Post(
                () =>
                {
                    _heightPending = false;
                    RefreshHeight();
                },
                DispatcherPriority.Background))
        {
            _heightPending = false;
        }
    }

    /// <summary>
    /// ВЫСОТА РАСКРЫТИЯ — ПО ФАКТАМ, А НЕ ПО ПРЕЖНЕМУ ЗАМЕРУ (DEF-229).
    ///
    /// **От какого случая.** Окно пересобирает секции раскрытой строки на каждом показе
    /// (<c>RefreshSections</c>): путь стал длиннее, добавился факт, окно сузили — содержимое выросло,
    /// а <c>Border.MaxHeight</c> остался прежним, и новые строки обрезались низом панели.
    ///
    /// Зовётся из <see cref="SetSections"/> (один механизм на главное окно и на копии), на каждой
    /// раскладке содержимого (смена ширины переносит текст, а дверь секции меряется следующим проходом)
    /// и из окна после пересборки секций.
    /// </summary>
    public void RefreshHeight()
    {
        if (!_expanded) return;

        // Движение выключено — высота не ограничивается вовсе (см. Expand): мерить нечего.
        if (!MotionEnabled || _panel.Transitions is null)
        {
            _heightTarget = -1;
            _panel.MaxHeight = double.PositiveInfinity;
            return;
        }

        // ОТПЕЧАТОК ТОТ ЖЕ — МЕРИТЬ НЕЧЕГО: иначе каждый проход раскладки объявлял бы следующий
        // (замер идёт с другим ограничением, чем у родителя) и раскладка крутилась бы вечно.
        var signature = ContentSignature();

        if (_heightTarget > 0 && signature == _heightSignature) return;

        var height = MeasureHeight();

        if (height <= 0) return;

        _heightSignature = signature;

        // Та же высота — не трогаем: присвоение «того же» дёргало бы переход на ровном месте.
        if (Math.Abs(_heightTarget - height) < 0.5) return;

        _heightTarget = height;
        _panel.MaxHeight = height;
    }

    private void Rotate(double angle)
    {
        _rotation.Angle = MotionEnabled ? angle : angle;
    }

    private void RefreshWords()
    {
        var name = _expanded ? PanelStrings.DetailsCollapse : PanelStrings.DetailsExpand;
        AutomationProperties.SetName(_chevron, name);
        PanelToolTip.Set(_chevron, _expanded ? PanelStrings.TipDetailsCollapse : PanelStrings.TipDetailsExpand);
    }

    /// <summary>
    /// ЩЕЛЧОК ПО СТРОКЕ — РАСКРЫТИЕ (DEF-229). Строка была органом только с клавиатуры и шевроном:
    /// человек щёлкал по ней и не получал ничего.
    ///
    /// Органы внутри (кнопки строки) щёлкаются сами: их нажатие помечается ими и до строки не доходит.
    /// <see cref="Organ"/> оставлен вторым поясом — будущий орган без своего нажатия не должен
    /// раскрывать строку «заодно».
    /// </summary>
    private void OnRowPointer(object? sender, PointerPressedEventArgs e)
    {
        if (!CanExpand) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (Organ(e.Source)) return;

        // Фокус — на строку: после щелчка Enter/Space/Esc работают там, куда человек только что нажал.
        _row.Focus();
        Toggle();
        e.Handled = true;
    }

    /// <summary>Нажатие пришло по органу ВНУТРИ строки (кнопка, поле, список) — это его нажатие.</summary>
    private bool Organ(object? source)
    {
        for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is Button or TextBox or ComboBox) return true;

            // Дошли до базовой строки — дальше начинается «около строки», а не «внутри неё».
            if (ReferenceEquals(visual, _row)) return false;
        }

        return false;
    }

    /// <summary>
    /// КЛАВИАТУРА СТРОКИ: Enter/Space переключают, Esc закрывает (DEF-229).
    ///
    /// Enter и Space считаются нажатием СТРОКИ только когда пришли с неё самой: то же нажатие
    /// с кнопки внутри строки — это нажатие кнопки, и второго действия к нему добавлять нельзя.
    /// Esc не занят ни одной дверью строки, поэтому он закрывает раскрытие и с органа внутри.
    /// </summary>
    private void OnKey(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (!_expanded) return;

            Collapse();
            e.Handled = true;
            return;
        }

        if (e.Key is not (Key.Enter or Key.Space)) return;
        if (e.Source is not null && !ReferenceEquals(e.Source, _row)) return;

        Toggle();
        e.Handled = true;
    }
}

/// <summary>
/// СИСТЕМНОЕ «МЕНЬШЕ ДВИЖЕНИЯ»: на рабочем столе правило `prefers-reduced-motion` — это настройка
/// Windows «Показывать анимацию в Windows» (`SPI_GETCLIENTAREAANIMATION`). Не прочиталась —
/// считаем, что движение разрешено: молча выключенная анимация была бы тихим отступлением от вида,
/// который согласован.
/// </summary>
internal static class SystemMotion
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    public static bool Enabled { get; } = Read();

    private static bool Read()
    {
        if (!OperatingSystem.IsWindows()) return true;

        try
        {
            return SysParametersInfo(SpiGetClientAreaAnimation, 0, out var enabled, 0) && enabled;
        }
        catch
        {
            // P/Invoke недоступен (урезанное окружение) — движемся как обычно.
            return true;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SysParametersInfo(uint action, uint param, [MarshalAs(UnmanagedType.Bool)] out bool value, uint winIni);
}

/// <summary>
/// КАТАЛОГ СЛОВ, ЖДАВШИХ ОКОН C2, — ОПУСТЕЛ И ОСТАЁТСЯ ЗДЕСЬ ПУСТЫМ (t45 + t46).
///
/// **Что было.** t44 заказал слова для двух окон сразу: главного (t45) и настроек (t46), — и
/// держал их каталогом, чтобы сторож мёртвых строк не удалил тридцать девять переведённых строк
/// за день до их окна. Тридцать шесть из них теперь ЗОВУТСЯ главным окном (`MainWindow.axaml.cs`).
///
/// **Что стало с четырьмя.** `DetailsKeyOk`, `MainSharedEngineFormat`, `DetailsCopyCompositionFormat`
/// и `DetailsCompositionLabel` не понадобились ни одному окну: «ключ модели на месте» владелец снял
/// с экрана (§3: если баланс показан — ключ работает), версии общего сервера у окна нет, а «Состав
/// копии» рядом с «Что внутри» был бы вторым заголовком об одном. Держать их «на всякий случай»
/// значило бы держать мёртвые строки — поэтому строки УДАЛЕНЫ из трёх словарей, а не спрятаны.
///
/// ⚠️ **Каталог оставлен пустым с проверкой, а не удалён:** так у сторожа мёртвых строк есть
/// второй конец — «список пуст» проверяется, и вернуть сюда строку без окна не получится молча.
/// </summary>
internal static class DetailsReserved
{
    /// <summary>Пусто: своих окон все слова дождались (или их не понадобилось).</summary>
    public static IReadOnlyList<string> WaitingForWindows { get; } = Array.Empty<string>();
}