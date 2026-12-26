using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using DshPanel.Agents;
using DshPanel.Balance;
using DshPanel.Pricing;
using DshPanel.Peak;
using DshPanel.Shell;
using DshPanel.Tray;
using DshPanel.Views;
using Xunit;

// ⚠️ У имени `PeakWindow` в панели два смысла: запись РАСПИСАНИЯ (DshPanel.Agents.PeakWindow —
// дни недели и границы окна, лежит в профиле агента) и само окно (DshPanel.Views.PeakWindow).
// Этому файлу нужны оба пространства имён, поэтому окно зовётся псевдонимом: без него имя
// неоднозначно, а переименовывать ни то, ни другое нельзя (запись — домен, окно — требование).
using PeakView = DshPanel.Views.PeakWindow;

namespace DshPanel.Tests;

/// <summary>
/// ОКНО «ПИКИ И ТАРИФЫ» — отдельное окно с состоянием, переключением, таблицей и источником.
///
/// Решение дирижёра, названное владельцу: расписание окон, цена и состояние не помещаются
/// в карточку главного окна, не превратив её в простыню. Здесь проверяется то, что окно обещает:
///
/// 1. **четыре разные вещи отдельными строками** — состояние, переключение, пояснение цен
///    и откуда окна; ни одна не пуста и они не совпадают текстом;
/// 2. **та же таблица, что в разделе настроек** — один построитель (<see cref="PeakTableView"/>)
///    наполняет оба окна, и структура таблиц совпадает строка в строку;
/// 3. **окно живёт без связки** — его строят проверки, и построение без <c>Attach</c> не падает:
///    строки про живое состояние пусты, а не выдуманы;
/// 4. **связка действительно работает** — состояние берётся у контроллера, и окно
///    перерисовывается по его сигналу, а не по своим часам.
///
/// ⚠️ Подставной контроллер баланса живёт в этом файле намеренно: общая оснастка
/// (<c>PanelTestStand</c>) чужая, её правят другие рабочие, а проверке нужен свой ответ
/// на «какой сейчас тариф».
///
/// ⚠️ Коллекция вида взята та же, что у остальных проверок с кадром (<c>PanelLookCollection</c>):
/// у неё запрещён параллельный прогон, потому что указатель и тема — состояние ОДНО на процесс,
/// и соседняя проверка сдвинула бы кадр этой (на этом панель уже спотыкалась).
/// </summary>
[Collection(PanelLookCollection.Name)]
public class PeakWindowTests
{
    private static void Settle() => PanelTestStand.Settle();

    /// <summary>Момент внутри окна пика: 02:00 UTC понедельника (окно 01:00–04:00).</summary>
    private static readonly DateTimeOffset InPeakMoment = new(2026, 9, 21, 2, 0, 0, TimeSpan.Zero);

    /// <summary>Момент между окнами: 12:00 UTC понедельника — цена вне пика.</summary>
    private static readonly DateTimeOffset OffPeakMoment = new(2026, 9, 21, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Контроллер баланса с заданным состоянием: настоящее окно не нужно — нужен ответ.
    ///
    /// Открыт внутрь сборки проверок: им пользуется и <c>PriceTableViewTests</c> (окну «Пики
    /// и тарифы» нужен баланс, чтобы вообще показать таблицы). Второй такой же подстановки
    /// в проверках быть не должно — разойдясь, они мерили бы разные окна.
    /// </summary>
    internal sealed class StubBalance : IBalanceControl
    {
        public StubBalance(AgentProfile agent, PeakState peak)
        {
            Agent = agent;
            Peak = peak;
        }

        public event Action? Changed;

        public AgentProfile Agent { get; }

        public BalanceResult Result => BalanceResult.NotRequested(Agent.Id);

        public PeakState Peak { get; private set; }

        public bool Busy => false;

        public bool Allowed => false;

        public string StatusText => string.Empty;

        public string DetailText => string.Empty;

        public string PeakText => PeakTable.NowText(Peak);

        public string NextText => PeakTable.NextText(Peak);

        public string ScheduleText =>
            PeakDecisions.SourceText(Agent, PeakDecisions.OffsetMinutes(DateTimeOffset.Now));

        /// <summary>Короткая строка главного окна — здесь не показывается, но её требует интерфейс.</summary>
        public string PeakCheckedText => PeakDecisions.CheckedText(Agent);

        /// <summary>Дата из профиля движка — окну «Пики и тарифы» не нужна, но её требует дверь.</summary>
        public string PeakProfileCheckedText => string.Empty;

        public TrayTone Tone => TrayTone.Neutral;

        public int Refreshes { get; private set; }

        public void Refresh()
        {
            Refreshes++;
        }

        public void AgentChanged()
        {
        }

        /// <summary>Один такт часов контроллера: пересчитать пик и сказать об этом подписчику.</summary>
        public void Tick(DateTimeOffset now)
        {
            Peak = PeakDecisions.State(Agent, now);
            Changed?.Invoke();
        }
    }

    /// <summary>Подставные цены: считает свои обновления, чтобы доказать, что баланс не тронут.</summary>
    private sealed class StubPricing : IPricingControl
    {
        public PricingResult Result => PricingResult.NotRequested("ru");

        public bool Busy { get; set; }

        public bool Allowed => true;

        public string PriceHeadingText => "Стоимость";

        public string PriceSourceText => string.Empty;

        public PricingHistory History => PricingHistory.Empty;

        public int Refreshes { get; private set; }

        public event Action? Changed;

        public void Refresh()
        {
            Refreshes++;
            Changed?.Invoke();
        }

        public void Signal() => Changed?.Invoke();
    }
    private static StubBalance Stub(DateTimeOffset now) =>
        new(AgentCatalog.DeepSeek, PeakDecisions.State(AgentCatalog.DeepSeek, now));

    /// <summary>Таблица, как её читает человек: одна строка — один день.</summary>
    private static IReadOnlyList<string> Flat(Grid table) =>
        PeakTableProbe.Cells(table).Select(line => string.Join(" | ", line)).ToList();

    // ------------------------------------------------------------------ окно без связки

    /// <summary>
    /// ОБНОВЛЕНИЕ ПИКОВ НЕ ТРОГАЕТ БАЛАНС (t80): кнопка окна зовёт только `IPricingControl.Refresh`;
    /// баланс остаётся с прежним числом запросов, своей полосы от чужой операции в окне нет.
    /// </summary>
    [AvaloniaFact]
    public void Обновление_пиков_не_трогает_баланс()
    {
        var balance = Stub(InPeakMoment);
        var pricing = new StubPricing();
        var window = new PeakView();

        window.Attach(balance, pricing, InPeakMoment);
        window.Show();
        Settle();

        try
        {
            var refresh = window.FindControl<Button>("RefreshPriceButton")!;

            var bar = window.FindControl<ProgressBar>("RefreshBar")!;
            var busyText = window.FindControl<TextBlock>("RefreshBusyText")!;

            Assert.True(refresh.IsEnabled);
            Assert.False(bar.IsVisible);

            refresh.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Settle();

            Assert.Equal(1, pricing.Refreshes);
            Assert.Equal(0, balance.Refreshes);
            Assert.False(bar.IsVisible);

            // СВОЙ РАЗБОР — ЕДИНСТВЕННЫЙ ИСТОЧНИК ПОЛОСЫ: баланс в этом не участвует.
            pricing.Busy = true;
            pricing.Signal();
            Settle();

            Assert.True(bar.IsVisible);
            Assert.True(busyText.IsVisible);
            Assert.Equal(PanelStrings.TipPeakRefreshBusy, busyText.Text);
            Assert.False(refresh.IsEnabled);
            Assert.Equal(0, balance.Refreshes);

            pricing.Busy = false;
            pricing.Signal();
            Settle();

            Assert.False(bar.IsVisible);
            Assert.True(refresh.IsEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ОКНО, ПОСТРОЕННОЕ БЕЗ СВЯЗКИ, НЕ ПАДАЕТ и честно говорит, что живого состояния нет:
    /// строки про «сейчас», переключение и источник ПУСТЫ, а не заполнены чужим агентом.
    /// Именно так окно строят проверки, и упасть на этом оно не имеет права.
    /// </summary>
    [AvaloniaFact]
    public void Окно_без_связки_строится_и_не_выдумывает_состояние()
    {
        var window = new PeakView();

        // До Show: построение уже обязано пройти целиком (подписи ставятся в конструкторе).
        Assert.Equal(PanelStrings.PeakWindowTitle, window.Title);
        Assert.Equal(string.Empty, window.StateText);
        Assert.Equal(string.Empty, window.SourceText);
        Assert.Empty(window.Rows);

        window.Show();
        Settle();

        var heading = window.FindControl<TextBlock>("HeadingText")!;
        var subtitle = window.FindControl<TextBlock>("SubtitleText")!;
        var tableTitle = window.FindControl<TextBlock>("TableTitleText")!;
        var tableHeading = window.FindControl<TextBlock>("TableHeadingText")!;
        var legend = window.FindControl<TextBlock>("LegendText")!;

        Assert.Equal(PanelStrings.PeakWindowHeading, heading.Text);
        Assert.Equal(PanelStrings.PeakWindowSubtitle, subtitle.Text);
        Assert.Contains("hint", subtitle.Classes);

        // Название таблицы графика и заголовок с часовым поясом есть ВСЕГДА: они не зависят
        // ни от агента, ни от связки — это свойства самих часов.
        Assert.Equal(PanelStrings.PeakTableTitle, tableTitle.Text);
        Assert.Contains(PeakDecisions.ZoneLabel(PeakDecisions.OffsetMinutes(DateTimeOffset.Now)), tableHeading.Text!);
        Assert.Equal(PeakTable.Legend(), legend.Text);
        Assert.Contains(PanelStrings.PeakInPeak, legend.Text!, StringComparison.Ordinal);

        // Сетка графика без агента — только подписи часов: ни одной выдуманной клетки.
        var table = window.FindControl<Grid>("PeakTablePanel")!;

        Assert.Equal(24, table.Children.OfType<TextBlock>().Count());
        Assert.Empty(table.Children.OfType<Border>());
        // И ВТОРАЯ таблица тоже на месте — одной шапкой: цен панель ещё не читала, а выдумывать
        // их она не вправе.
        var priceTable = window.FindControl<Grid>("PriceTablePanel")!;
        Assert.Single(PeakTableProbe.Lines(priceTable));
        Assert.Equal(PanelStrings.PriceTableTitle, window.FindControl<TextBlock>("PriceTitleText")!.Text);

        // Связки с контроллером цен нет — строка-объяснение молчит, а не советует кнопку,
        // которой в этом окне может и не быть.
        Assert.Equal(string.Empty, window.FindControl<TextBlock>("PriceSourceText")!.Text);
        Assert.Equal(string.Empty, window.FindControl<TextBlock>("NowLineText")!.Text);

        // Прокрутка — как в настройках: полоса видна всегда, горизонтальная запрещена.
        var scroll = window.FindControl<ScrollViewer>("ContentScroll")!;

        Assert.Equal(ScrollBarVisibility.Visible, scroll.VerticalScrollBarVisibility);
        Assert.Equal(ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);

        window.Close();
    }

    /// <summary>Подпись кнопки закрытия берётся из тех же строк панели, что и раньше: второго набора слов нет.</summary>
    [AvaloniaFact]
    public void Кнопка_закрытия_названа_теми_же_словами_что_в_о_программе()
    {
        var window = new PeakView();

        window.Show();
        Settle();

        var close = window.FindControl<Button>("CloseButton")!;

        Assert.Equal(PanelStrings.AboutCloseButton, close.Content?.ToString());
        Assert.Equal(PanelStrings.TipCloseAboutButton, ToolTip.GetTip(close));

        close.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle();

        Assert.False(window.IsVisible, "кнопка закрытия не закрыла окно");
    }
    /// <summary>
    /// «ЗАКРЫТЬ» — В ПОДВАЛЕ, А НЕ В ШАПКЕ (t50, макет peaks-window): в шапке только
    /// «Обновить информацию» и «История»; дверь окна стоит отдельно от действий над данными.
    /// Мутация: вернуть кнопку в шапку — проверка падает.
    /// </summary>
    [AvaloniaFact]
    public void Кнопка_закрытия_живёт_в_подвале_а_не_в_шапке()
    {
        var window = new PeakView();

        window.Show();
        Settle();

        try
        {
            var close = window.FindControl<Button>("CloseButton")!;
            var footer = window.FindControl<Border>("FooterBar")!;
            var refresh = window.FindControl<Button>("RefreshPriceButton")!;
            var header = Assert.IsType<StackPanel>(refresh.Parent);

            Assert.Contains(close, footer.GetVisualDescendants());
            Assert.DoesNotContain(close, header.GetVisualDescendants());
            Assert.True(close.IsEffectivelyVisible, "кнопка закрытия не видна в подвале");
        }
        finally
        {
            window.Close();
        }
    }

    // ------------------------------------------------------------------ четыре ответа

    /// <summary>
    /// ОКНО ПОКАЗЫВАЕТ ЧЕТЫРЕ РАЗНЫЕ ВЕЩИ ЧЕТЫРЬМЯ СТРОКАМИ: состояние (<c>NowText</c>),
    /// переключение (<c>NextText</c>), пояснение цен (<c>LegendText</c>) и откуда окна
    /// (<c>PeakSourceText</c>). Ни одна не пуста, и они не подменяют друг друга.
    /// </summary>
    [AvaloniaFact]
    public void Окно_называет_состояние_переключение_цену_и_источник()
    {
        var agent = AgentCatalog.DeepSeek;
        var now = DateTimeOffset.Now;
        var state = PeakDecisions.State(agent, now);

        var window = new PeakView();
        window.Attach(new StubBalance(agent, state));
        window.Show();
        Settle();

        var nowText = window.FindControl<TextBlock>("NowText")!;
        var nextText = window.FindControl<TextBlock>("NextText")!;
        var legendText = window.FindControl<TextBlock>("LegendText")!;
        var sourceText = window.FindControl<TextBlock>("PeakSourceText")!;

        var lines = new[] { nowText.Text, nextText.Text, legendText.Text, sourceText.Text };

        Assert.All(lines, line => Assert.False(string.IsNullOrWhiteSpace(line), "одна из четырёх строк пуста"));
        Assert.Equal(4, lines.Distinct().Count());

        // Каждая строка — свой орган, а не одна склейка из четырёх ответов.
        Assert.Equal(4, new object[] { nowText, nextText, legendText, sourceText }.Distinct().Count());

        Assert.Equal(PeakTable.NowText(state), nowText.Text);
        Assert.Equal(PeakTable.NextText(state), nextText.Text);
        Assert.Equal(PeakTable.Legend(), legendText.Text);

        var offset = PeakDecisions.OffsetMinutes(now);
        Assert.Equal(PeakDecisions.SourceText(agent, offset), sourceText.Text);

        // То же видно и снаружи окна — тем, кто проверяет окно без глаз.
        Assert.Equal(nowText.Text, window.StateText);
        Assert.Equal(sourceText.Text, window.SourceText);

        // Состояние покрашено тем же тоном, что строка тарифа в меню значка.
        Assert.Contains(PanelLook.ToneClass(TrayStatus.PeakTone(state.InPeak)), nowText.Classes);

        window.Close();
    }

    // ------------------------------------------------------------------ одна таблица на панель

    /// <summary>
    /// ТАБЛИЦА ГРАФИКА — ОДНА НА ПАНЕЛЬ, и живёт она в окне «Пики и тарифы»: у неё один построитель
    /// (<see cref="PeakTableView.Fill"/>), поэтому разойтись с чем-либо она не может по устройству.
    ///
    /// ⚠️ Проверка переписана 28.09.2026 вместе с решением владельца: таблицы пиков и цен из окна
    /// настроек УБРАНЫ (для них есть своё окно). Прежняя редакция мерила «окно против раздела
    /// настроек» — то есть сторожила ровно тот дубль, которого больше быть не должно. Теперь она
    /// сторожит ОТСУТСТВИЕ дубля в настройках и полноту таблицы в окне: вернётся дубль — упадёт здесь.
    /// </summary>
    [AvaloniaFact]
    public void Таблица_графика_есть_только_в_окне_и_она_полная()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var agent = AgentCatalog.DeepSeek;

            var settings = PanelTestStand.SettingsStand(dir);
            settings.Show();
            Settle();

            settings.ShowSection(SettingsWindow.BalanceSection);
            Settle();

            var peak = new PeakView();
            peak.Attach(Stub(DateTimeOffset.Now));
            peak.Show();
            Settle();

            // Ни построителя расписания, ни построителя цен в настройках не осталось.
            Assert.Null(settings.FindControl<Grid>("PeakTablePanel"));
            Assert.Null(settings.FindControl<Grid>("PriceTablePanel"));

            var inPeak = peak.FindControl<Grid>("PeakTablePanel")!;

            // Сетка в окне полная: 24 часа × 7 дней клеток и подписи.
            Assert.Equal(24 + 7 + 7 * 24, inPeak.Children.Count);
            Assert.Equal(7 * 24, inPeak.Children.OfType<Border>().Count());

            // И она — про того же агента: семь строк и обе цены на месте.
            Assert.Equal(7, peak.Rows.Count);
            Assert.Equal(PeakTable.Rows(agent, PeakDecisions.OffsetMinutes(DateTimeOffset.Now)), peak.Rows);

            peak.Close();
            settings.CloseQuietly();
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    // ------------------------------------------------------------------ выравнивание

    /// <summary>
    /// КОЛОНКИ ВЫРОВНЕНЫ ПО ВСЕМ ВОСЬМИ СТРОКАМ: у дня, у окон и у цены каждый столбец стоит
    /// на своей вертикали — и в шапке, и в строках.
    ///
    /// Проверка родилась из дефекта этой же работы: у каждой строки своя сетка (строка — это рамка
    /// с разделителем снизу), и колонки <c>Auto</c> в разных сетках совпадают только тогда, когда
    /// совпадает их содержимое. А содержимое разное — в шапке «День», в строках «пн», — поэтому
    /// шапка «Окна пика» уезжала вправо от самих окон на ширину слова «День». Заметить это
    /// на одной строке нельзя: сравнивать надо шапку со ВСЕМИ строками.
    /// </summary>
    [AvaloniaFact]
    public void Колонки_таблицы_выровнены_по_всем_строкам()
    {
        var window = new PeakView();
        window.Attach(Stub(DateTimeOffset.Now));
        window.Show();
        Settle();

        var table = window.FindControl<Grid>("PeakTablePanel")!;
        var cells = table.Children.OfType<Border>().ToList();

        Assert.Equal(7 * 24, cells.Count);

        // Левая граница клетки в координатах окна: мерится НАСТОЯЩАЯ вёрстка, а не свойство.
        double Left(Control cell)
        {
            var point = cell.TranslatePoint(new Point(0, 0), window);

            Assert.NotNull(point);

            return point!.Value.X;
        }

        var firstRow = cells.Where(cell => Grid.GetRow(cell) == 1).OrderBy(Grid.GetColumn).ToList();

        Assert.Equal(24, firstRow.Count);

        foreach (var cell in cells)
        {
            var column = Grid.GetColumn(cell) - 2;

            Assert.True(
                Math.Abs(Left(cell) - Left(firstRow[column])) < 1,
                $"клетка дня {Grid.GetRow(cell)} в часе {column} съехала с вертикали шапки");
        }

        window.Close();
    }
    /// <summary>
    /// КОЛОНКА ДЕШЁВОГО ВРЕМЕНИ СТОИТ НА СВОЕЙ ВЕРТИКАЛИ ПО ВСЕМ ВОСЬМИ СТРОКАМ — так же, как
    /// день и пик. Прежде эта проверка мерила ПРАВЫЙ край колонки цены: цены из этой таблицы уехали
    /// в свою («Стоимость»), и здесь остались две колонки окон, обе слева. Мерится НАСТОЯЩАЯ
    /// вёрстка: свойство <c>TextAlignment</c> можно выставить и не увидеть ничего.
    /// </summary>
    [AvaloniaFact]
    public void Колонка_дешёвого_времени_стоит_на_своей_вертикали()
    {
        var window = new PeakView();
        window.Attach(Stub(DateTimeOffset.Now));
        window.Show();
        Settle();

        var table = window.FindControl<Grid>("PeakTablePanel")!;
        var headers = table.Children
            .OfType<TextBlock>()
            .Where(block => Grid.GetRow(block) == 0)
            .OrderBy(Grid.GetColumn)
            .ToList();

        var firstRow = table.Children
            .OfType<Border>()
            .Where(cell => Grid.GetRow(cell) == 1)
            .OrderBy(Grid.GetColumn)
            .ToList();

        Assert.Equal(24, headers.Count);
        Assert.Equal(24, firstRow.Count);

        for (var hour = 0; hour < 24; hour++)
        {
            var head = headers[hour].TranslatePoint(new Point(0, 0), window);
            var cell = firstRow[hour].TranslatePoint(new Point(0, 0), window);

            Assert.NotNull(head);
            Assert.NotNull(cell);
            Assert.Equal(hour.ToString("00"), headers[hour].Text);

            Assert.True(
                Math.Abs(head!.Value.X + headers[hour].Bounds.Width / 2 - (cell!.Value.X + firstRow[hour].Bounds.Width / 2)) < 1,
                $"подпись часа {hour:00} стоит не над своей клеткой");
        }

        window.Close();
    }

    // ------------------------------------------------------------------ связка работает

    /// <summary>
    /// ОКНО ДЕЙСТВИТЕЛЬНО РИСУЕТ ТО, О ЧЁМ ГОВОРИТ: кадр пустого окна не равен кадру со связкой,
    /// а кадр в пик не равен кадру вне пика.
    ///
    /// Это проверка ЖИВОГО ПУТИ (правило шва): свойства можно выставить и не увидеть ничего —
    /// так в панели уже случалось. Здесь мерятся НАРИСОВАННЫЕ точки настоящего окна, и пустой
    /// (или не меняющийся) кадр обязан провалить проверку.
    /// </summary>
    [AvaloniaFact]
    public void Кадр_окна_меняется_вместе_с_состоянием()
    {
        var stub = Stub(DateTimeOffset.Now);

        var window = new PeakView();
        window.Show();
        Settle();

        var empty = PanelTestStand.FrameHash(window);

        window.Attach(stub);
        Settle();

        var filled = PanelTestStand.FrameHash(window);

        Assert.NotEqual(empty, filled);

        stub.Tick(InPeakMoment);
        Settle();

        var inPeak = PanelTestStand.FrameHash(window);

        stub.Tick(OffPeakMoment);
        Settle();

        var offPeak = PanelTestStand.FrameHash(window);

        Assert.NotEqual(inPeak, offPeak);

        window.Close();
    }

    /// <summary>
    /// СОСТОЯНИЕ БЕРЁТСЯ У КОНТРОЛЛЕРА, И ОКНО СЛЕДИТ ЗА НИМ: два разных такта его часов дают
    /// два разных ответа на экране. Без подписки на <c>Changed</c> окно показало бы состояние,
    /// застывшее на моменте построения, — то есть неправду про текущий тариф.
    /// </summary>
    [AvaloniaFact]
    public void Окно_следит_за_состоянием_контроллера_и_перерисовывается()
    {
        var stub = Stub(DateTimeOffset.Now);

        var window = new PeakView();
        window.Attach(stub);
        window.Show();
        Settle();

        var nowText = window.FindControl<TextBlock>("NowText")!;

        // Пик: 02:00 UTC понедельника — внутри окна 01:00–04:00.
        stub.Tick(InPeakMoment);
        Settle();

        Assert.Equal(PanelStrings.PeakInPeak, window.StateText);
        Assert.Contains(PanelLook.ToneClass(TrayStatus.PeakTone(inPeak: true)), nowText.Classes);

        // Вне пика: 12:00 UTC того же дня — между окнами.
        stub.Tick(OffPeakMoment);
        Settle();

        Assert.Equal(PanelStrings.PeakOffPeak, window.StateText);
        Assert.Contains(PanelLook.ToneClass(TrayStatus.PeakTone(inPeak: false)), nowText.Classes);

        // Переключение тоже пересчитано — иначе окно показывало бы «когда» от прежнего такта.
        var nextText = window.FindControl<TextBlock>("NextText")!;
        Assert.Equal(PeakTable.NextText(stub.Peak), nextText.Text);
        Assert.False(string.IsNullOrWhiteSpace(nextText.Text));

        window.Close();
    }

    /// <summary>
    /// СЕТКА ТЯНЕТСЯ ПО ШИРИНЕ КАРТОЧКИ (t55): в макете `repeat(24, 1fr)` с зазором 1 px,
    /// колонка дней 26. Прежняя сетка сжималась до подписей часов, справа оставалось пусто.
    /// Высоты НЕ меняются: клетка 14, строка часов 12.
    /// Мутация: убрать FitPeakTable — ширина сетки снова станет меньше карточки.
    /// </summary>
    [AvaloniaFact]
    public void Сетка_тянется_по_ширине_карточки()
    {
        var window = new PeakView();

        window.Attach(Stub(DateTimeOffset.Now));
        window.Show();
        Settle();

        try
        {
            var card = window.FindControl<Border>("PeakChartCard")!;
            var grid = window.FindControl<Grid>("PeakTablePanel")!;
            var content = card.Bounds.Width - card.Padding.Left - card.Padding.Right;

            Assert.True(content > 0, "ширина карточки не померилась");
            Assert.InRange(
                grid.Bounds.Width,
                content - PeakTableView.TableRightInset - 1.5,
                content - PeakTableView.TableRightInset + 1.5);

            var cell = grid.Children.OfType<Border>()
                .Single(border => Grid.GetRow(border) == 1 && Grid.GetColumn(border) == 2);

            Assert.InRange(cell.Bounds.Width, 20, 21.3);
            Assert.Equal(PeakTableView.CellHeight, grid.RowDefinitions[1].Height.Value);
            Assert.Equal(PeakTableView.DayColumnWidth, grid.ColumnDefinitions[0].Width.Value);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ГЕОМЕТРИЯ СЕТКИ ПО МАКЕТУ (t64): колонка дней 26, зазор до часов 6 (9 = 6 + два зазора 1),
    /// клетка 20–21, сетка кончается на 6 px левее правого поля карточки — как у макета.
    /// Мутации: убрать колонку-зазор — первая клетка уйдёт влево; убрать TableRightInset — правый край.
    /// </summary>
    [AvaloniaFact]
    public void Сетка_начинается_после_дня_и_кончается_у_поля_макета()
    {
        var window = new PeakView();

        window.Attach(Stub(DateTimeOffset.Now));
        window.Show();
        Settle();

        try
        {
            var grid = window.FindControl<Grid>("PeakTablePanel")!;

            var first = grid.Children.OfType<Border>()
                .Single(border => Grid.GetRow(border) == 1 && Grid.GetColumn(border) == 2);
            var last = grid.Children.OfType<Border>()
                .Single(border => Grid.GetRow(border) == 1 && Grid.GetColumn(border) == 25);
            var gridX = grid.TranslatePoint(default, window)?.X ?? double.NaN;
            var firstX = first.TranslatePoint(default, window)?.X ?? double.NaN;
            Assert.False(double.IsNaN(gridX) || double.IsNaN(firstX), "сетка не померилась");
            Assert.Equal(PeakTableView.DayColumnWidth, grid.ColumnDefinitions[0].Width.Value);
            Assert.Equal(PeakTableView.DayGutter, grid.ColumnDefinitions[1].Width.Value);
            Assert.InRange(firstX - gridX, 36, 38);
            Assert.InRange(first.Bounds.Width, 20, 21.3);

            var lastX = last.TranslatePoint(default, window)?.X ?? double.NaN;
            var lastRight = lastX + last.Bounds.Width;

            // Сетка макета кончается на x=580; клетка может округлиться на 1 px.
            Assert.InRange(lastRight, 579, 581);
        }
        finally
        {
            window.Close();
        }
    }
}
