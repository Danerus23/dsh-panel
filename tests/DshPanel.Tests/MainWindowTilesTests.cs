using System;
using System.Linq;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DshPanel.Agents;
using DshPanel.Balance;
using DshPanel.Localization;
using DshPanel.Peak;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ПЛИТКИ ГЛАВНОГО ОКНА — утверждённый владельцем макет T3 (`_team\redesign\main\`): вердикт,
/// три плитки фактов, широкая плитка Пиков с шкалой суток, карточка найденного сервера и полоса
/// дверей.
///
/// **Откуда эти проверки.** Прежние проверки главного окна мерили ПЯТЬ РАСКРЫВАЮЩИХСЯ СТРОК
/// с шевронами и разворотами. Редизайн убрал этот слой по слову владельца, и вместе с ним ушли
/// сами предметы: шеврон, разворот, «скелеты» секций. Поведение, которое за строками стояло
/// (состояние сервера, занятость, баланс, пики, минимум окна, находка), здесь проверяется заново —
/// на тех органах, которые в макете действительно есть.
///
/// **Чего здесь намеренно нет.** Проверок вида «подпись стоит на 132 точках»: вид утверждается
/// кадром и приёмкой дизайнера (`docs\CI.md`, «Макет и приёмка вида»), а не числом в тесте.
/// </summary>
public class MainWindowTilesTests
{
    /// <summary>Подставной баланс: состояние задаёт проверка, запросов не делает.</summary>
    private sealed class StubBalance : IBalanceControl
    {
        public AgentProfile Agent { get; set; } = AgentCatalog.Find(AgentCatalog.DefaultId);

        public BalanceResult Result { get; set; } = new(
            Ok: true,
            Available: true,
            Total: 12.34m,
            Currency: "CNY",
            Summary: "12.34 CNY",
            Detail: string.Empty,
            Error: string.Empty,
            CheckedAt: default,
            AgentId: AgentCatalog.DefaultId);

        public PeakState Peak { get; set; } = default;

        public TrayTone Tone => TrayTone.Good;

        public bool Busy { get; set; }

        public bool Allowed { get; set; } = true;

        public decimal WarnThreshold { get; set; }

        public bool WarnEnabled { get; set; }

        public event Action? Changed;

        public void Refresh() => Changed?.Invoke();

        public void AgentChanged() => Changed?.Invoke();

        public void Tick(DateTimeOffset now) { }

        public string StatusText => string.Empty;

        public string DetailText { get; set; } = string.Empty;

        public string PeakText => PanelStrings.PeakOffPeak;

        public string NextText => PanelStrings.PeakNextStartFormat;

        public string PeakCheckedText => string.Format(
            System.Globalization.CultureInfo.CurrentCulture, PanelStrings.PeakCheckedFormat, "19.10.2026");

        public string PeakProfileCheckedText => string.Empty;

        /// <summary>Сообщить окну, что состояние сменилось (та же дверь, что у контроллера).</summary>
        public void Signal() => Changed?.Invoke();
    }

    // ---------------------------------------------------------------- сборка окна

    private static MainWindow Stand(IServerControl server, IBalanceControl? balance = null)
    {
        var window = new MainWindow();

        window.Attach(server);

        if (balance is not null) window.AttachBalance(balance);

        window.Show();
        PanelTestStand.Settle();

        return window;
    }

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PanelTestStand.Settle();
    }

    // ---------------------------------------------------------------- вид: плитки и их порядок

    /// <summary>
    /// ПЛИТКИ СТОЯТ В ПОРЯДКЕ ВИДА: вердикт, три плитки фактов, широкая плитка Пиков, полоса дверей.
    /// Порядок — это не украшение: человек читает сверху вниз «что с сервером → три факта →
    /// когда дорого», и перестановка плиток ломает именно чтение, а не картинку.
    /// </summary>
    [AvaloniaFact]
    public void Плитки_стоят_в_порядке_вида_и_Пики_шире_остальных()
    {
        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)));

        var verdict = window.FindControl<Border>("VerdictCard");
        var address = window.FindControl<Border>("AddressTile");
        var log = window.FindControl<Border>("LogTile");
        var balance = window.FindControl<Border>("BalanceTile");
        var peaks = window.FindControl<Border>("PeaksTile");

        Assert.NotNull(verdict);
        Assert.NotNull(address);
        Assert.NotNull(log);
        Assert.NotNull(balance);
        Assert.NotNull(peaks);

        foreach (var tile in new[] { verdict!, address!, log!, balance!, peaks! })
        {
            Assert.True(tile.IsEffectivelyVisible, $"плитка {tile.Name} не видна");

            // Порядок в дереве: верх плитки растёт сверху вниз в порядке вида.
            Assert.True(tile.Bounds.Height > 0, $"плитка {tile.Name} нулевой высоты");
        }

        Assert.True(verdict!.Bounds.Top <= address!.Bounds.Top, "вердикт ниже первой плитки фактов");
        Assert.True(address.Bounds.Top <= peaks!.Bounds.Top, "плитка Пиков выше плиток фактов");

        // ПОЛНАЯ ШИРИНА: Пики шире любой из трёх плиток фактов — это и есть «ведущая плитка».
        Assert.True(
            peaks.Bounds.Width > address.Bounds.Width * 2,
            $"плитка Пиков не во всю ширину: {peaks.Bounds.Width:0} против {address.Bounds.Width:0}");

        window.Close();
    }

    /// <summary>
    /// ВЕРДИКТ ГОВОРИТ СЛОВОМ ДОМЕНА, а не своим: что показывает модель — то и стоит в крупной
    /// строке. Проверка ловит и обратное: подмену слова «на красивее» в окне.
    /// </summary>
    [AvaloniaFact]
    public void Вердикт_берёт_слово_у_модели_и_красит_его_тоном()
    {
        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)));

        Assert.Equal(window.Model.StatusText, window.ServerStatusText.Text);
        Assert.True(window.ServerDot.IsVisible, "точка состояния не видна");

        window.Close();
    }

    /// <summary>
    /// ЗАНЯТОСТЬ: пока операция идёт, шарик уступает место ЖЁЛТОЙ ДУЖКЕ и крутится, а действия
    /// выключены. Это обещание кнопки — «нажал, значит идёт», и оно обязано быть видно движением,
    /// а не только цветом.
    /// </summary>
    [AvaloniaFact]
    public void Занятость_крутит_дужку_и_гасит_действия()
    {
        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)));

        window.BeginServerStart(PanelStrings.ServerStarting);
        PanelTestStand.Settle();

        Assert.True(window.ServerSpinner.IsVisible, "дужка занятости не видна");
        Assert.False(window.ServerDot.IsVisible, "шарик не уступил место дужке");
        Assert.False(window.StartServerButton.IsEnabled, "«Запустить» доступна во время операции");

        var angle = window.SpinnerAngleForTests;
        window.AdvanceSpinner();
        Assert.NotEqual(angle, window.SpinnerAngleForTests);

        window.EndServerStart();
        PanelTestStand.Settle();

        Assert.False(window.ServerSpinner.IsVisible, "дужка осталась после операции");
        Assert.True(window.ServerDot.IsVisible, "шарик не вернулся");

        window.Close();
    }

    /// <summary>
    /// БАЛАНС В ПЛИТКЕ: сумма, ПОРОГ значением и тихая строка «обновлено». Порог и дата берутся
    /// у домена (`BalanceRows.ThresholdText`, `BalanceCheckedFormat`) — окно своих чисел не
    /// выдумывает.
    /// </summary>
    [AvaloniaFact]
    public void Баланс_показывает_порог_и_когда_прочитан()
    {
        var balance = new StubBalance
        {
            WarnEnabled = true,
            WarnThreshold = 500m,
            Result = new BalanceResult(
                Ok: true,
                Available: true,
                Total: 2480m,
                Currency: "CNY",
                Summary: "2480 CNY",
                Detail: string.Empty,
                Error: string.Empty,
                CheckedAt: new DateTimeOffset(2026, 11, 28, 21, 48, 0, TimeSpan.FromHours(3)),
                AgentId: AgentCatalog.DefaultId),
        };

        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), balance);

        Assert.Equal(
            BalanceRows.ThresholdText(500m, "CNY"),
            window.BalanceThresholdValueText.Text);

        Assert.Equal(
            string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.BalanceCheckedFormat,
                "21:48"),
            window.BalanceCheckedText.Text);

        window.Close();
    }
    /// <summary>
    /// ЗАНЯТОСТЬ БАЛАНСА (t79 + t82): вращается ТОТ ЖЕ значок в кнопке, в зарезервированном
    /// месте бежит ПОЛОСА, кнопка видна и недоступна, а число, «обновлено…», кнопка и высота
    /// плитки НЕ СДВИГАЮТСЯ ни на точку.
    ///
    /// Замер — по фактическим координатам трёх органов в трёх положениях (покой → занятость →
    /// после), а не «на глаз»: 0,00 px — это и есть правило t79 «обновлено не прыгает».
    /// Мутации: «убрать зарезервированный слот» → строки уезжают на 4+4 px; «не показывать
    /// полосу» → прозрачность 0 в занятости.
    /// </summary>
    [AvaloniaFact]
    public void Баланс_крутит_свой_значок_без_сдвига_обновлено()
    {
        var balance = new StubBalance
        {
            Result = new BalanceResult(
                Ok: true, Available: true, Total: 2480m, Currency: "CNY",
                Summary: "2480 CNY", Detail: string.Empty, Error: string.Empty,
                CheckedAt: new DateTimeOffset(2026, 11, 28, 21, 48, 0, TimeSpan.FromHours(3)),
                AgentId: AgentCatalog.DefaultId),
        };

        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), balance);

        try
        {
            var button = window.FindControl<Button>("RefreshBalanceButton")!;
            var icon = window.FindControl<PathIcon>("RefreshBalanceIcon")!;
            var bar = window.BalanceBusyBar;

            (double Number, double Checked, double Button, double Tile) Measure() => (
                window.BalanceStatusText.TranslatePoint(default, window)?.Y ?? double.NaN,
                window.BalanceCheckedText.TranslatePoint(default, window)?.Y ?? double.NaN,
                button.TranslatePoint(default, window)?.Y ?? double.NaN,
                window.BalanceTile.Bounds.Height);

            var idle = Measure();

            Assert.Same(icon, button.Content);
            Assert.True(button.IsEffectivelyVisible);

            // МЕСТО ПОД ПОЛОСУ В ПОКОЕ: в потоке (видимый орган 4 px) и прозрачно.
            Assert.True(bar.IsVisible, "слот полосы убран из потока — строки поедут");
            Assert.Equal(4d, bar.Bounds.Height, 3);
            Assert.Equal(0d, bar.Opacity, 6);
            Assert.False(window.BalanceBarBusy);

            balance.Busy = true;
            balance.Signal();
            PanelTestStand.Settle();

            var busy = Measure();

            Assert.True(window.BalanceIconSpinning, "значок не крутится в занятости");
            Assert.True(button.IsEffectivelyVisible, "кнопка исчезла в занятости");
            Assert.False(button.IsEnabled, "кнопка доступна в занятости");
            Assert.Same(icon, button.Content);
            Assert.Null(window.FindControl<PathIcon>("RefreshSpinner"));

            Assert.True(window.BalanceBarBusy, "полоса не запустилась в занятости");
            Assert.Equal(1d, bar.Opacity, 6);

            // НОЛЬ СДВИГА между покоем и занятостью — по каждой строке отдельно.
            Assert.Equal(idle.Number, busy.Number, 6);
            Assert.Equal(idle.Checked, busy.Checked, 6);
            Assert.Equal(idle.Button, busy.Button, 6);
            Assert.Equal(idle.Tile, busy.Tile, 6);

            balance.Busy = false;
            balance.Signal();
            PanelTestStand.Settle();

            var after = Measure();

            Assert.False(window.BalanceIconSpinning);
            Assert.True(button.IsEnabled);
            Assert.Same(icon, button.Content);
            Assert.False(window.BalanceBarBusy);
            Assert.Equal(0d, bar.Opacity, 6);

            Assert.Equal(idle.Number, after.Number, 6);
            Assert.Equal(idle.Checked, after.Checked, 6);
            Assert.Equal(idle.Button, after.Button, 6);
            Assert.Equal(idle.Tile, after.Tile, 6);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ДВЕРЬ «ОБНОВИТЬ БАЛАНС» — В ПРАВОМ НИЖНЕМ УГЛУ ПЛИТКИ, КАК ТРИ СОСЕДНИЕ (макет
    /// `.balrefresh`, t28): клетка 26×26, отступ 12 от кромки, а строка «обновлено» — только слово
    /// слева от двери. Мутация «вернуть значок в строку» роняет проверку.
    /// </summary>
    /// <summary>
    /// БЕЗ ДВИЖЕНИЯ (Windows «Показывать анимацию» выключено) ЗНАЧОК БАЛАНСА СТОИТ (макет
    /// d-balance-bar): полоса остаётся статичным сегментом, второго движения на экране нет.
    /// Мутация «убрать гейт MotionEnabled у SetBalanceSpinning» роняет проверку.
    /// </summary>
    [AvaloniaFact]
    public void Без_движения_значок_баланса_стоит_а_полоса_видна()
    {
        var wasEnabled = DetailsView.MotionEnabled;

        var balance = new StubBalance
        {
            Result = new BalanceResult(
                Ok: true, Available: true, Total: 2480m, Currency: "CNY",
                Summary: "2480 CNY", Detail: string.Empty, Error: string.Empty,
                CheckedAt: new DateTimeOffset(2026, 11, 28, 21, 48, 0, TimeSpan.FromHours(3)),
                AgentId: AgentCatalog.DefaultId),
        };

        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), balance);

        try
        {
            DetailsView.MotionEnabled = false;

            balance.Busy = true;
            balance.Signal();
            PanelTestStand.Settle();

            Assert.False(window.BalanceIconSpinning, "без движения значок обязан стоять");
            Assert.Equal(0d, window.BalanceIconAngle, 6);
            Assert.True(window.BalanceBarBusy, "полоса — статичный сегмент, но она видна");
            Assert.Equal(1d, window.BalanceBusyBar.Opacity, 6);
        }
        finally
        {
            DetailsView.MotionEnabled = wasEnabled;
            balance.Busy = false;
            balance.Signal();
            window.Close();
        }
    }


    [AvaloniaFact]
    public void Баланс_дверь_в_углу_плитки_как_у_соседей()
    {
        var window = Stand(new PanelTestStand.StubServer(
            new ServerState(ServerPresence.Running, 3080, 42, "node", "сервер DSH отвечает на порту 3080")));

        try
        {
            var tile = window.FindControl<Border>("BalanceTile")!;
            var door = window.FindControl<Button>("RefreshBalanceButton")!;

            // КЛЕТКА — та же, что у трёх соседних дверей.
            Assert.Equal(26, door.Bounds.Width, 1);
            Assert.Equal(26, door.Bounds.Height, 1);

            var doorCorner = door.TranslatePoint(new Point(door.Bounds.Width, door.Bounds.Height), window)!.Value;
            var tileCorner = tile.TranslatePoint(new Point(tile.Bounds.Width, tile.Bounds.Height), window)!.Value;

            Assert.Equal(tileCorner.X - tile.BorderThickness.Right - tile.Padding.Right, doorCorner.X, 1);
            Assert.Equal(tileCorner.Y - tile.BorderThickness.Bottom - tile.Padding.Bottom, doorCorner.Y, 1);

            // НИЗ — НА ОДНОЙ ЛИНИИ С ДВЕРЯМИ АДРЕСА И ЖУРНАЛА: плитки стоят в одном ряду.
            foreach (var name in new[] { "OpenAddressButton", "OpenEngineLogButton" })
            {
                var other = window.FindControl<Button>(name)!;
                var otherCorner = other.TranslatePoint(new Point(other.Bounds.Width, other.Bounds.Height), window)!.Value;

                Assert.Equal(other.Bounds.Width, door.Bounds.Width, 1);
                Assert.Equal(otherCorner.Y, doorCorner.Y, 1);
            }

            // ДВЕРЬ — НЕ В СТРОКЕ «ОБНОВЛЕНО»: она лежит в УГЛУ-ХОСТЕ плитки, а не в её строках.
            // Строка «обновлено» остаётся строкой одного слова и своей высоты у двери не занимает.
            var cornerHost = window.FindControl<Panel>("BalanceDoorHost")!;

            Assert.Contains(door, cornerHost.Children);
            Assert.True(
                window.BalanceCheckedText.Bounds.Height <= 20,
                $"строка «обновлено» выросла до {window.BalanceCheckedText.Bounds.Height:0.#} — в ней снова дверь");
        }
        finally
        {
            window.Close();
        }
    }

    // ---- DEF-347: мультивалютная сумма не налезает на дверь обновления --------------------

    private static Rect RectInWindow(Control control, Window window)
    {
        var origin = control.TranslatePoint(default, window) ?? default;
        return new Rect(origin, control.Bounds.Size);
    }

    private static void AssertNoDoorOverlap(Window window, params Control[] rows)
    {
        var door = window.FindControl<Button>("RefreshBalanceButton")!;
        var doorRect = RectInWindow(door, window);

        foreach (var row in rows)
        {
            Assert.True(row.IsEffectivelyVisible, $"{row.Name} не виден");
            var rect = RectInWindow(row, window);

            Assert.True(rect.Width > 0 && rect.Height > 0, $"{row.Name} пуст");
            Assert.False(
                rect.Intersects(doorRect),
                $"{row.Name} пересекает дверь обновления: {rect} vs {doorRect}");
        }
    }

    /// <summary>Строка целиком лежит в поле плитки — значит, содержимое не обрезано.</summary>
    private static void AssertInsideTile(Window window, Border tile, params Control[] rows)
    {
        var rect = RectInWindow(tile, window);
        var thickness = tile.BorderThickness;
        var padding = tile.Padding;
        var inner = new Rect(
            rect.X + thickness.Left + padding.Left,
            rect.Y + thickness.Top + padding.Top,
            rect.Width - thickness.Left - thickness.Right - padding.Left - padding.Right,
            rect.Height - thickness.Top - thickness.Bottom - padding.Top - padding.Bottom);

        foreach (var row in rows)
        {
            var r = RectInWindow(row, window);

            Assert.True(
                r.Left >= inner.Left - 0.5 && r.Right <= inner.Right + 0.5
                && r.Top >= inner.Top - 0.5 && r.Bottom <= inner.Bottom + 0.5,
                $"{row.Name} вне плитки (обрезка): {r} vs {inner}");
        }
    }

    /// <summary>
    /// DEF-347: ПРИ МУЛЬТИВАЛЮТНОЙ СУММЕ НИ ОДНА НИЖНЯЯ СТРОКА НЕ ЗАХОДИТ ПОД ДВЕРЬ.
    ///
    /// Сумма «1.42 USD + 95.75 CNY» переносится, строки опускаются в полосу двери 26×26;
    /// резерв справа у порога/подписи/«обновлено» и растущая плитка держат их врозь.
    /// Мутации «зафиксировать высоту плитки» и «убрать резерв под дверь» роняют этот тест.
    /// </summary>
    [AvaloniaFact]
    public void Мультивалютная_сумма_плитка_не_налезает_на_дверь_обновления()
    {
        var balance = new StubBalance
        {
            WarnEnabled = true,
            WarnThreshold = 1m,
            DetailText = PanelStrings.BalanceSourceAccount + " · " + string.Format(
                CultureInfo.CurrentCulture, PanelStrings.BalanceCheckedFormat, "14:56"),
            Result = new BalanceResult(
                Ok: true,
                Available: true,
                Total: 1.42187599m,
                Currency: "USD",
                Summary: "1.42187599 USD + 95.751576 CNY",
                Detail: string.Empty,
                Error: string.Empty,
                CheckedAt: new DateTimeOffset(2026, 12, 27, 14, 56, 0, TimeSpan.FromHours(3)),
                AgentId: AgentCatalog.DefaultId),
        };

        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), balance);

        try
        {
            var tile = window.FindControl<Border>("BalanceTile")!;

            Assert.Equal("1.42187599 USD + 95.751576 CNY", window.BalanceStatusText.Text);
            Assert.Equal(BalanceRows.ThresholdText(1m, "USD"), window.BalanceThresholdValueText.Text);

            // ПОДПИСЬ ИСТОЧНИКА ВИДНА отдельной строкой, дата — отдельной тихой строкой и один раз.
            Assert.True(window.BalanceDetailText.IsVisible, "подпись источника скрыта");
            Assert.Equal(PanelStrings.BalanceSourceAccount, window.BalanceDetailText.Text);
            Assert.True(window.BalanceCheckedText.IsVisible);
            Assert.Equal(
                string.Format(CultureInfo.CurrentCulture, PanelStrings.BalanceCheckedFormat, "14:56"),
                window.BalanceCheckedText.Text);

            AssertNoDoorOverlap(window, window.BalanceThresholdValueText, window.BalanceCheckedText, window.BalanceDetailText);
            AssertInsideTile(
                window,
                tile,
                window.BalanceStatusText,
                window.BalanceThresholdValueText,
                window.BalanceCheckedText,
                window.BalanceDetailText);

            // ПЛИТКА ВЫРОСЛА ПО СОДЕРЖИМОМУ, а не обрезала строки на MinHeight 150.
            Assert.True(tile.Bounds.Height > 150, $"плитка не выросла: {tile.Bounds.Height:0.#}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// DEF-347: ОДНОВАЛЮТНЫЙ БАЛАНС — ПРЕЖНЯЯ ГЕОМЕТРИЯ: та же MinHeight 150, те же строки,
    /// дверь 26×26 в углу; подпись источника видна и не пересекает дверь.
    /// </summary>
    [AvaloniaFact]
    public void Одновалютный_баланс_плитка_без_регресса_по_высоте()
    {
        var balance = new StubBalance
        {
            WarnEnabled = true,
            WarnThreshold = 1m,
            DetailText = PanelStrings.BalanceSourceKey + " · " + string.Format(
                CultureInfo.CurrentCulture, PanelStrings.BalanceCheckedFormat, "12:40"),
            Result = new BalanceResult(
                Ok: true,
                Available: true,
                Total: 12.34m,
                Currency: "USD",
                Summary: "12.34 USD",
                Detail: string.Empty,
                Error: string.Empty,
                CheckedAt: new DateTimeOffset(2026, 12, 27, 12, 40, 0, TimeSpan.FromHours(3)),
                AgentId: AgentCatalog.DefaultId),
        };

        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), balance);

        try
        {
            var tile = window.FindControl<Border>("BalanceTile")!;
            var door = window.FindControl<Button>("RefreshBalanceButton")!;

            Assert.Equal(150d, tile.Bounds.Height, 1);
            Assert.Equal(26d, door.Bounds.Width, 1);
            Assert.Equal(26d, door.Bounds.Height, 1);
            Assert.Equal("12.34 USD", window.BalanceStatusText.Text);
            Assert.Equal(PanelStrings.BalanceSourceKey, window.BalanceDetailText.Text);
            Assert.True(window.BalanceDetailText.IsVisible, "подпись источника скрыта");

            AssertNoDoorOverlap(window, window.BalanceThresholdValueText, window.BalanceCheckedText, window.BalanceDetailText);
            AssertInsideTile(
                window,
                tile,
                window.BalanceStatusText,
                window.BalanceThresholdValueText,
                window.BalanceCheckedText,
                window.BalanceDetailText);
        }
        finally
        {
            window.Close();
        }
    }


    /// <summary>
    /// DEF-348: ПОДПИСЬ ИСТОЧНИКА ВИДНА НА ЗАГРУЖЕННОМ БАЛАНСЕ ВМЕСТЕ С «обновлено».
    ///
    /// Прежде BalanceDetailText подавлялся правилом «дата один раз» (`&& !BalanceCheckedText.IsVisible`),
    /// и на загруженном балансе «по ключу»/«по аккаунту» не показывалось вовсе. Теперь это отдельная
    /// видимая строка, а дата — в своей тихой строке и один раз. Мутация «вернуть подавление» красна.
    /// </summary>
    [AvaloniaFact]
    public void Подпись_источника_видна_при_загруженном_балансе_с_обновлено()
    {
        var balance = new StubBalance
        {
            DetailText = PanelStrings.BalanceSourceKey + " · " + string.Format(
                CultureInfo.CurrentCulture, PanelStrings.BalanceCheckedFormat, "12:40"),
            Result = new BalanceResult(
                Ok: true,
                Available: true,
                Total: 12.34m,
                Currency: "USD",
                Summary: "12.34 USD",
                Detail: string.Empty,
                Error: string.Empty,
                CheckedAt: new DateTimeOffset(2026, 12, 27, 12, 40, 0, TimeSpan.FromHours(3)),
                AgentId: AgentCatalog.DefaultId),
        };

        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), balance);

        try
        {
            Assert.True(window.BalanceDetailText.IsVisible, "подпись источника подавлена датой");
            Assert.Equal(PanelStrings.BalanceSourceKey, window.BalanceDetailText.Text);
            Assert.True(window.BalanceCheckedText.IsVisible);
            Assert.Equal(
                string.Format(CultureInfo.CurrentCulture, PanelStrings.BalanceCheckedFormat, "12:40"),
                window.BalanceCheckedText.Text);
            Assert.DoesNotContain("обновлено", window.BalanceDetailText.Text ?? string.Empty, StringComparison.Ordinal);

            AssertNoDoorOverlap(
                window,
                window.BalanceThresholdValueText,
                window.BalanceCheckedText,
                window.BalanceDetailText);
        }
        finally
        {
            window.Close();
        }
    }


    /// <summary>
    /// ПЛИТКА «ЖУРНАЛ» — ДВЕ СТРОКИ КЛЮЧ-ЗНАЧЕНИЕ, А ОБЩИЙ ВЕС — В ПОДСКАЗКЕ ПЛИТКИ (макет, t28):
    /// «Размер» и «Файлов» друг под другом, третьей строки нет (высота плитки не меняется).
    /// </summary>
    [AvaloniaFact]
    public void Журнал_две_строки_а_общий_вес_в_подсказке()
    {
        var dir = PanelTestStand.TempDir();
        System.IO.Directory.CreateDirectory(dir);
        var journal = System.IO.Path.Combine(dir, "panel.log");
        System.IO.File.WriteAllText(journal, new string('x', 4096));

        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)));

        try
        {
            window.JournalPathForTests = () => journal;
            window.RefreshNow();
            PanelTestStand.Settle();

            var tile = window.FindControl<Border>("LogTile")!;
            var labels = tile.GetVisualDescendants().OfType<TextBlock>()
                .Select(text => text.Text ?? string.Empty)
                .ToList();

            // ДВЕ ПОДПИСИ — ДВЕ СТРОКИ (а не одна плотная с разделителями).
            Assert.Contains(PanelStrings.DetailsLogSizeLabel, labels);
            Assert.Contains(PanelStrings.DetailsLogFilesLabel, labels);
            Assert.DoesNotContain(" · ", labels);

            Assert.False(string.IsNullOrWhiteSpace(window.LogSizeText.Text));
            Assert.Contains(" из ", window.LogFilesText.Text ?? string.Empty, StringComparison.Ordinal);

            // ОБЩИЙ ВЕС ВСЕХ ЖУРНАЛОВ — В ПОДСКАЗКЕ ПЛИТКИ, не третьей строкой.
            var tip = ToolTip.GetTip(tile) as string ?? string.Empty;

            Assert.Contains(
                PanelStrings.DetailsLogTotalFormat.Split('{')[0].Trim(), tip, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// БАЛАНС НЕ ЗАПУСКАЕТ ПОЛОСУ В ПИКАХ (t80): плитка Пиков не показывает общий busy-бар
    /// от чужой операции; собственного разбора в плитке нет.
    /// Мутация «вернуть PeaksBusyBar и _balance.Busy» роняет проверку.
    /// </summary>
    [AvaloniaFact]
    public void Баланс_не_запускает_полосу_в_Пиках()
    {
        var balance = new StubBalance();
        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), balance);

        try
        {
            balance.Busy = true;
            balance.Signal();
            PanelTestStand.Settle();

            Assert.Null(window.FindControl<ProgressBar>("PeaksBusyBar"));
            Assert.DoesNotContain(
                window.PeaksTile.GetVisualDescendants().OfType<ProgressBar>(),
                _ => true);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ПИКИ: шкала суток показывает ОКНА СЕГОДНЯ из той же таблицы, что окно «Пики и тарифы»,
    /// а пары «пн–пт / выходные» — те же строки расписания. Второго расчёта расписания нет,
    /// и разойтись двум видам негде.
    /// </summary>
    [AvaloniaFact]
    public void Пики_рисуют_окна_сегодня_и_пары_дней()
    {
        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), new StubBalance());

        var now = DateTimeOffset.Now;
        var agent = AgentCatalog.Find(AgentCatalog.DefaultId);
        var offset = PeakDecisions.OffsetMinutes(now);
        var rows = PeakTable.Rows(agent, offset);

        Assert.Equal(rows[0].PeakWindows, window.PeakWorkWeekText.Text);
        Assert.Equal(rows[5].PeakWindows, window.PeakWeekendText.Text);

        // День шкалы — DayOfWeek, а не номер строки таблицы (DEF-254): сравниваются сами окна,
        // а не их число: подмена дня на соседний с тем же числом окон иначе осталась бы зелёной.
        Assert.Equal(PeakTable.Spans(agent, offset, now.DayOfWeek), window.DayBar.Spans);

        Assert.NotNull(window.DayBar.NowMinutes);

        // ДВЕРЬ ПИКОВ — ВНУТРИ ПЛИТКИ: она ведёт в своё окно, а не в настройки.
        Assert.True(window.PeakButton.IsEffectivelyVisible, "дверь «Пики и тарифы…» не видна");

        window.Close();
    }

    /// <summary>
    /// ШКАЛА БЕРЁТ ДЕНЬ ИЗ ТОГО ЖЕ МОМЕНТА, ЧТО И ЧАСЫ (DEF-254): прежде окно отдавало номер
    /// строки таблицы (0 = понедельник), а расчёт ждал DayOfWeek (0 = воскресенье), и шкала
    /// показывала окна соседнего дня — субботний кадр показывал пятничные окна.
    ///
    /// Профиль — со своим окном на каждый день (<see cref="PeakDayFixture"/>): у DeepSeek будни
    /// одинаковы, и подмена вторник→среда на числах не видна. С таким профилем мутация видна
    /// в любой день прогона, а не только в понедельник и субботу.
    /// Мутация: `(DayOfWeek)PeakTable.TodayIndex(now)` на месте `now.DayOfWeek` — красная.
    /// </summary>
    [AvaloniaFact]
    public void Пики_шкала_берёт_день_из_момента_а_не_номер_строки()
    {
        var balance = new StubBalance { Agent = PeakDayFixture.DistinctDays() };
        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), balance);

        try
        {
            var now = DateTimeOffset.Now;
            var offset = PeakDecisions.OffsetMinutes(now);

            Assert.Equal(PeakTable.Spans(balance.Agent, offset, now.DayOfWeek), window.DayBar.Spans);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ЛИНЕЙКА СУТОК БЕЗ ПРОПУСКОВ (круг 13, слово владельца 29.11.2026): 24 деления (25 линий,
    /// оба края) и 9 подписей каждые три часа, каждая — РОВНО над своим часом.
    /// Мутация «пропустить деление» роняет проверку.
    /// </summary>
    [AvaloniaFact]
    public void Пики_линейка_суток_без_пропусков()
    {
        // МОДЕЛЬ: 25 отметок, 24 равных деления, координаты целые — на дробной линия гасла.
        const double width = 548;
        var marks = PeakDayBar.TickPositions(width);

        Assert.Equal(PeakDayBar.Marks, marks.Count);
        Assert.Equal(25, marks.Count);
        Assert.Equal(1, marks[0]);
        Assert.Equal(width - 1, marks[^1]);

        for (var index = 1; index < marks.Count; index++)
        {
            var step = marks[index] - marks[index - 1];

            Assert.True(
                step >= 22 && step <= 24,
                $"между отметками {index - 1} и {index} шаг {step:0.#} — деление потерялось или сдвоилось");

            Assert.Equal(Math.Round(marks[index]), marks[index], 6);
        }

        // ПОСТРОЕНИЕ: подписи — 9, и каждая стоит над своим часом; на экране их тоже видно.
        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), new StubBalance());

        try
        {
            var ticks = window.PeaksTile.GetVisualDescendants().OfType<PeakDayTicks>().SingleOrDefault();

            Assert.True(ticks is not null, "подписей часов нет в плитке Пиков");
            Assert.Equal(9, PeakDayTicks.Labels);
            Assert.Equal(PeakDayTicks.Labels, ticks!.Children.Count);
            Assert.Equal(
                new[] { "00", "03", "06", "09", "12", "15", "18", "21", "24" },
                ticks.Children.Cast<TextBlock>().Select(label => label.Text));

            var labels = ticks.Children.Cast<TextBlock>().ToList();

            for (var index = 0; index < labels.Count; index++)
            {
                // ДОЛЯ ШИРИНЫ — 12,5 %: центр подписи (у крайних — сам край) стоит ровно на своём часе.
                var anchor = index == 0
                    ? labels[index].Bounds.Left
                    : index == labels.Count - 1
                        ? labels[index].Bounds.Right
                        : labels[index].Bounds.Center.X;

                Assert.InRange(anchor, (ticks.Bounds.Width * index / 8) - 1, (ticks.Bounds.Width * index / 8) + 1);
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// «СЕЙЧАС» — ИЗ ДОМЕНА, А НЕ ИЗ КАДРА (круг 13): маркер стоит на доле суток из часов окна,
    /// а плашка над ним — слово владельца `PeakNowTimeFormat` с тем же временем.
    /// Мутация «сдвинуть маркер на фиксированный процент» роняет проверку.
    /// </summary>
    [AvaloniaFact]
    public void Пики_сейчас_из_домена()
    {
        var before = DateTimeOffset.Now;
        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), new StubBalance());
        var after = DateTimeOffset.Now;

        try
        {
            var bar = window.DayBar;

            Assert.NotNull(bar.NowMinutes);

            // МАРКЕР — ПО ЧАСАМ ОКНА: между двумя замерами времени минута могла смениться, и это
            // единственный допустимый зазор (фиксированный процент в него не попадёт).
            var from = (before.Hour * 60) + before.Minute;
            var to = (after.Hour * 60) + after.Minute;
            var minutes = bar.NowMinutes!.Value;

            Assert.True(
                minutes >= from - 1 && minutes <= to + 1,
                $"минуты маркера {minutes} не из часов окна ({from}…{to})");

            Assert.Equal(minutes / 1440.0, bar.NowFraction!.Value, 6);

            // ПЛАШКА: время — то же, что у маркера, слово — из словаря.
            var time = string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", minutes / 60, minutes % 60);

            Assert.Equal(
                string.Format(CultureInfo.CurrentCulture, PanelStrings.PeakNowTimeFormat, time),
                bar.NowLabel);

            Assert.Contains(PanelStrings.PeakNowTimeFormat.Split('{')[0].Trim(), bar.NowLabel!, StringComparison.Ordinal);

            // ВИД: плашка 18 px, маркер 2, точка 8 с кольцом 2 — числа макета, не подобранные.
            Assert.Equal(18, PeakDayBar.PlateHeight);
            Assert.Equal(2, PeakDayBar.NowWidth);
            Assert.Equal(8, PeakDayBar.DotSize);
            Assert.Equal(2, PeakDayBar.DotRing);
            Assert.Equal(6, PeakDayBar.RulerHeight);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ДВЕРЬ «ПИКИ И ТАРИФЫ…» — КНОПКА СО СЛОВАМИ У ПРАВОГО КРАЯ (круги 13–14): 30 px, значок-
    /// столбики 16 px, подпись и подсказка из словаря, правый край — как у шкалы.
    /// Мутация «вернуть значок без подписи» роняет проверку.
    /// </summary>
    [AvaloniaFact]
    public void Пики_дверь_со_словами_у_правого_края()
    {
        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), new StubBalance());

        try
        {
            var button = window.PeakButton;

            Assert.Equal(PanelStrings.PeakButton, PanelTestStand.Label(button));
            Assert.Equal(PanelStrings.PeakButton, AutomationProperties.GetName(button));
            Assert.Equal(PanelStrings.TipPeakButton, ToolTip.GetTip(button) as string);

            // КНОПКА `.btn` 30 px (макет: высота `--control`), а не мелкая дверь 24.
            Assert.Equal(30, button.Bounds.Height, 1);

            // ЗНАЧОК — 16 px: у этой кнопки рядом слово, и столбики 13 не читаются.
            var icon = PanelTestStand.Icon(button);
            Assert.NotNull(icon);
            Assert.Equal(PanelGlyph.PeakDoorIcon, icon!.Width, 1);

            // ПРАВЫЙ КРАЙ — КАК У ШКАЛЫ: дверь стоит там, где кончаются данные.
            var buttonRight = button.TranslatePoint(new Point(button.Bounds.Width, 0), window)!.Value.X;
            var barRight = window.DayBar.TranslatePoint(new Point(window.DayBar.Bounds.Width, 0), window)!.Value.X;

            Assert.Equal(barRight, buttonRight, 1.5);

            // ПЛИТКА НЕ ВЫРОСЛА: 288 px, строки «пн–пт / выходные / проверено» на месте.
            Assert.Equal(288, window.PeaksTile.Bounds.Height, 1);
            Assert.False(string.IsNullOrWhiteSpace(window.PeakWorkWeekText.Text));
            Assert.False(string.IsNullOrWhiteSpace(window.PeakWeekendText.Text));
            Assert.False(string.IsNullOrWhiteSpace(window.PeakScheduleText.Text));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ПОДПИСИ СТРОК ПЛИТКИ «ПИКИ» — С ПРЕФИКСОМ «Пик:» (макет `main-works`, слово владельца
    /// 23.11/28.11.2026): подпись = `PeakRowFormat` + день, а не день сам по себе.
    /// Мутация «убрать префикс» (позвать ключ дня подписью целиком) роняет проверку.
    /// </summary>
    [AvaloniaFact]
    public void Пики_строки_подписаны_через_Пик()
    {
        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)), new StubBalance());

        try
        {
            var labels = window.PeaksTile.GetVisualDescendants().OfType<TextBlock>()
                .Select(text => text.Text ?? string.Empty)
                .ToList();

            var prefix = PanelStrings.PeakRowFormat.Split('{')[0].Trim();

            foreach (var day in new[] { PanelStrings.PeakDaysWorkWeek, PanelStrings.PeakDaysWeekend })
            {
                var expected = string.Format(CultureInfo.CurrentCulture, PanelStrings.PeakRowFormat, day);

                // ПОДПИСЬ ЦЕЛИКОМ — «Пик: <день>»: префикс из словаря и день подстановкой.
                Assert.Contains(expected, labels);
                Assert.StartsWith(prefix + " ", expected, StringComparison.Ordinal);
                Assert.Contains(day, expected, StringComparison.Ordinal);

                // И ГОЛОГО ДНЯ В ПЛИТКЕ БОЛЬШЕ НЕТ — это и было расхождение с макетом.
                Assert.DoesNotContain(day, labels);
            }

            // ВЛЕЗАЕТ НА УЗКОМ МЕСТЕ: подпись и значение стоят в одной строке и не переносятся
            // (плитка 288 px, окно 600; правое значение «09:00–18:00» на месте).
            Assert.False(string.IsNullOrWhiteSpace(window.PeakWorkWeekText.Text));
            Assert.True(
                window.PeakWorkWeekText.Bounds.Height <= 24,
                $"значение строки переносится: высота {window.PeakWorkWeekText.Bounds.Height:0.#}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// МИНИМУМ ОКНА: ниже него содержимое ПРОКРУЧИВАЕТСЯ, а не сжимается (дефект Д2: на
    /// минимальной высоте кнопки уезжали за край и становились недостижимы).
    /// </summary>
    [AvaloniaFact]
    public void Минимум_окна_и_прокрутка_на_месте()
    {
        var window = new MainWindow();

        Assert.Equal(600d, window.Width);
        Assert.Equal(764d, window.Height);
        Assert.Equal(600d, window.MinWidth);
        Assert.Equal(520d, window.MinHeight);

        var scroll = window.FindControl<ScrollViewer>("MainContentScroll");
        Assert.NotNull(scroll);
        Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, scroll!.VerticalScrollBarVisibility);
        Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);

        window.Close();
    }

    /// <summary>
    /// ДВЕРЬ ЖУРНАЛА — ПОСТОЯННАЯ (t86/t87, макеты `main-works`/`main-crash`/`main-error`/`main-empty`):
    /// она есть в плитке в ЛЮБОМ состоянии, а доступна ровно тогда, когда есть файл, который откроет.
    /// Недоступная называет причину и в подсказке, и в доступном имени — серая кнопка без
    /// объяснения это дефект (CODE-RULES §2).
    ///
    /// Мутации, каждая из которых падает НАЗВАННЫМ утверждением:
    /// * «убрать дверь журнала при работающем сервере» — падает на состоянии «сервер отвечает»;
    /// * «показать дверь доступной без файла» — падает на первом же состоянии.
    /// </summary>
    [AvaloniaFact]
    public void Дверь_журнала_постоянна_и_доступна_по_файлу()
    {
        var dir = PanelTestStand.TempDir();
        System.IO.Directory.CreateDirectory(dir);
        var journal = System.IO.Path.Combine(dir, "panel.log");
        System.IO.File.WriteAllText(journal, "2026-11-29 19:40:00.000 I srv.start.ok pid=42" + Environment.NewLine);

        // 1) ФАЙЛА НЕТ: дверь ВИДНА, недоступна, причина — в подсказке и в имени.
        var absent = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)));

        try
        {
            absent.JournalPathForTests = () => System.IO.Path.Combine(dir, "нет-такого-файла.log");
            absent.RefreshNow();
            PanelTestStand.Settle();

            var door = absent.FindControl<Button>("OpenEngineLogButton")!;

            Assert.True(door.IsEffectivelyVisible, "дверь журнала спрятана — она постоянная");
            Assert.False(door.IsEnabled, "дверь журнала доступна, хотя файла журнала нет");
            Assert.Equal(PanelStrings.SrvEngineLogMissingNote, ToolTip.GetTip(door) as string);
            Assert.Equal(
                string.Format(
                    System.Globalization.CultureInfo.CurrentCulture,
                    PanelStrings.AriaSrvEngineOpenLogMissingFormat,
                    PanelStrings.SrvEngineLogMissingNote),
                AutomationProperties.GetName(door));
        }
        finally
        {
            absent.Close();
        }

        // 2) СЕРВЕР ОТВЕЧАЕТ и файл ЕСТЬ: дверь на месте и доступна (мутация «прятать её при
        // работающем сервере» падает здесь).
        var running = Stand(new PanelTestStand.StubServer(new ServerState(
            ServerPresence.Running, 3080, 42, "node", "сервер DSH отвечает на порту 3080")));

        try
        {
            running.JournalPathForTests = () => journal;
            running.RefreshNow();
            PanelTestStand.Settle();

            var door = running.FindControl<Button>("OpenEngineLogButton")!;

            Assert.True(door.IsEffectivelyVisible, "дверь журнала спряталась при работающем сервере");
            Assert.True(door.IsEnabled, "дверь журнала недоступна, хотя файл журнала есть");
            Assert.Equal(PanelStrings.SrvEngineOpenLogButton, ToolTip.GetTip(door) as string);
            Assert.Equal(PanelStrings.SrvEngineOpenLogButton, AutomationProperties.GetName(door));
        }
        finally
        {
            running.Close();
        }

        // 3) ЩЕЛЧОК ОТКРЫВАЕТ ФАЙЛ, КОТОРЫЙ НАЗЫВАЕТ ПЛИТКА: есть улика падения — она, иначе журнал
        // панели. Двух целей у одной двери не бывает молча — правило названо в `JournalFile`.
        var evidenceFile = System.IO.Path.Combine(dir, "engine-42.log");
        System.IO.File.WriteAllText(evidenceFile, "throw err" + Environment.NewLine);

        var crashed = Stand(new PanelTestStand.StubServer(ServerState.Stopped(
            0,
            "Сервер DSH завершился сам: код выхода 1",
            new EngineCrashEvidence(42, 1, false, DateTimeOffset.UtcNow, evidenceFile, true, 9, 1))));

        try
        {
            crashed.JournalPathForTests = () => journal;
            var opened = string.Empty;
            crashed.OpenEngineLogForTests = path => { opened = path ?? string.Empty; return string.Empty; };
            crashed.RefreshNow();
            PanelTestStand.Settle();

            var door = crashed.FindControl<Button>("OpenEngineLogButton")!;
            Assert.True(door.IsEnabled, "дверь журнала недоступна, хотя файл улики есть");

            Click(door);
            Assert.Equal(evidenceFile, opened);
        }
        finally
        {
            crashed.Close();
        }
    }

    /// <summary>
    /// НАЙДЕННЫЙ СЕРВЕР: карточка появляется и предлагает взять под управление. Панель не
    /// встраивается молча (решение владельца 24.09.2026).
    /// </summary>
    [AvaloniaFact]
    public void Найденный_сервер_показан_карточкой_с_кнопкой()
    {
        var server = new PanelTestStand.StubServer(ServerState.Stopped(0))
        {
            Found = new FoundServer(Port: 3099, Pid: 5128, ProcessName: "node"),
        };

        var window = Stand(server);
        window.RefreshNow();
        PanelTestStand.Settle();

        var panel = window.FindControl<Border>("FoundServerPanel");
        Assert.NotNull(panel);
        Assert.True(panel!.IsVisible, "карточка найденного сервера не появилась");

        Assert.True(window.AdoptServerButton.IsEffectivelyVisible, "кнопка «Взять под управление» не видна");
        Assert.False(string.IsNullOrWhiteSpace(window.FoundServerText.Text), "нет слова о находке");

        window.Close();
    }

    /// <summary>
    /// «ОТКРЫТЬ» В ПЛИТКЕ АДРЕСА (t74): доступна только когда сервер отвечает; щелчок отдаёт
    /// связке порт, а не сама открывает браузер. При остановленном — недоступна и молчит.
    /// Мутация: включить кнопку всегда — проверка падает.
    /// </summary>
    [AvaloniaFact]
    public void Открыть_в_адресе_работает_только_при_ответившем_сервере()
    {
        int? opened = null;
        var stopped = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0)));

        try
        {
            stopped.OpenAddressRequested += port => opened = port;
            var button = stopped.FindControl<Button>("OpenAddressButton")!;

            // ДВЕРЬ ЕСТЬ ТОЛЬКО ТАМ, ГДЕ ЕСТЬ ЧТО ОТКРЫВАТЬ (t86, макет): у неответившего
            // сервера её НЕТ вовсе — мутация «показать дверь адреса при неответившем» падает здесь.
            Assert.False(button.IsEffectivelyVisible, "при остановленном сервере дверь «Открыть в браузере» видна");
            Assert.False(button.IsEnabled, "при остановленном сервере «Открыть» доступна");
            Click(button);
            Assert.Null(opened);
        }
        finally
        {
            stopped.Close();
        }

        var running = Stand(new PanelTestStand.StubServer(
            new ServerState(ServerPresence.Running, 3080, 42, "node", "сервер DSH отвечает на порту 3080")));

        try
        {
            running.OpenAddressRequested += port => opened = port;
            var button = running.FindControl<Button>("OpenAddressButton")!;

            Assert.True(button.IsEffectivelyVisible, "при ответившем сервере дверь «Открыть в браузере» не видна");
            Assert.True(button.IsEnabled, "при ответившем сервере «Открыть» недоступна");
            Click(button);
            Assert.Equal(3080, opened);
        }
        finally
        {
            running.Close();
        }
    }
    /// <summary>
    /// ОШИБКА В «АДРЕСЕ» — ОДНА КОРОТКАЯ ПРИЧИНА (t78), полный хвост — в подсказке.
    /// Мутация «вернуть state.Detail в плитку» роняет проверку.
    /// </summary>
    [AvaloniaFact]
    public void Адрес_показывает_короткую_причину_а_полный_лог_в_подсказке()
    {
        var evidence = new EngineCrashEvidence(
            42, 1, false, DateTimeOffset.UtcNow, @"C:\логи\panel.log", true, 4096, 12);
        var tail = "Последнее, что он сказал: " + new string('x', 3000);
        var full = "Сервер DSH завершился сам: код выхода 1 " + tail + Environment.NewLine + "вторая строка";

        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0, full, evidence)));

        try
        {
            var detail = window.FindControl<TextBlock>("AddressDetailText")!;

            Assert.Equal(PanelStrings.DetailsAnswersNo, window.FindControl<TextBlock>("AddressStatusText")!.Text);
            Assert.Equal(PanelStrings.SrvEngineCrashShortFormat.Replace("{0}", "1", StringComparison.Ordinal), detail.Text);
            Assert.DoesNotContain("Последнее", detail.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain(new string('x', 20), detail.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.Contains("Последнее", ToolTip.GetTip(detail) as string ?? string.Empty, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ВЕРДИКТ ПРИ ПАДЕНИИ — ОДНА КОРОТКАЯ ПРИЧИНА, ПОЛНЫЙ ХВОСТ — В ПОДСКАЗКЕ (t85/t86, макет
    /// `main-crash`). Простыни вывода под вердиктом нет — она и была дефектом.
    /// Мутация «вернуть state.Detail под вердикт» роняет проверку.
    /// </summary>
    [AvaloniaFact]
    public void Вердикт_при_падении_короткий_а_полный_хвост_в_подсказке()
    {
        var evidence = new EngineCrashEvidence(
            42, 1, false, DateTimeOffset.UtcNow, @"C:\логи\engine-42.log", true, 4096, 12);

        var tail = string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            PanelStrings.SrvEngineCrashTailFormat,
            new string('x', 3000));

        var full = string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            PanelStrings.SrvEngineCrashFormat,
            1) + " " + tail;

        var window = Stand(new PanelTestStand.StubServer(ServerState.Stopped(0, full, evidence)));

        try
        {
            var say = window.FindControl<TextBlock>("ServerDetailText")!;
            var shortLine = string.Format(
                System.Globalization.CultureInfo.CurrentCulture, PanelStrings.SrvEngineCrashShortFormat, 1);

            Assert.Equal(shortLine, say.Text);

            // БЕЗ ОБРЫВА ПОСРЕДИ СЛОВА: словарь даёт целую фразу, значит многоточия-обрезки быть
            // не может (t78 обрезал по границе слова, и это было видно).
            Assert.DoesNotContain("…", say.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain("Последнее", say.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain(new string('x', 20), say.Text ?? string.Empty, StringComparison.Ordinal);

            // ПОЛНЫЙ ХВОСТ — В ПОДСКАЗКЕ К ПРИЧИНЕ (а в журнал его пишет тот, кто видел падение).
            Assert.Equal(full, ToolTip.GetTip(say) as string);
            Assert.True(ToolTip.GetShowOnDisabled(say), "подсказка причины не показывается");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ДВЕРИ СТОЯТ В УГЛУ ПЛИТКИ И СТРОКИ НЕ СДВИГАЮТ (t86/t87, макет `.tiledoor`): клетка
    /// 26×26, правый нижний угол содержимого, НИЖЕ последней строки плитки.
    /// Мутация «вернуть дверь в шапку плитки» роняет проверку.
    /// </summary>
    [AvaloniaFact]
    public void Двери_стоят_в_углу_плитки_и_строки_не_сдвигают()
    {
        var window = Stand(new PanelTestStand.StubServer(
            new ServerState(ServerPresence.Running, 3080, 42, "node", "сервер DSH отвечает на порту 3080")));

        try
        {
            window.JournalPathForTests = () => System.IO.Path.Combine(PanelTestStand.TempDir(), "panel.log");
            window.RefreshNow();
            PanelTestStand.Settle();

            foreach (var (tileName, doorName, rowName) in new[]
                     {
                         ("AddressTile", "OpenAddressButton", "AddressDetailText"),
                        // СТРОКА ПЛИТКИ ЖУРНАЛА — «Файлов»: после t28 строк стало две, и нижняя из них — эта.
                        ("LogTile", "OpenEngineLogButton", "LogFilesText"),
                     })
            {
                var tile = window.FindControl<Border>(tileName)!;
                var door = window.FindControl<Button>(doorName)!;
                var row = window.FindControl<TextBlock>(rowName)!;

                // КЛЕТКА 26×26 — та же, что у «Обновить баланс» (`panelIcon`).
                Assert.Equal(26, door.Bounds.Width, 1);
                Assert.Equal(26, door.Bounds.Height, 1);

                var doorCorner = door.TranslatePoint(new Point(door.Bounds.Width, door.Bounds.Height), window)!.Value;
                var tileCorner = tile.TranslatePoint(new Point(tile.Bounds.Width, tile.Bounds.Height), window)!.Value;

                // ПРАВЫЙ НИЖНИЙ УГОЛ СОДЕРЖИМОГО: рамка (1) + отступ плитки (роль
                // `PanelCardPadding`), без своих чисел.
                Assert.Equal(tileCorner.X - tile.BorderThickness.Right - tile.Padding.Right, doorCorner.X, 1);
                Assert.Equal(tileCorner.Y - tile.BorderThickness.Bottom - tile.Padding.Bottom, doorCorner.Y, 1);

                // СТРОКИ НЕ СДВИНУТЫ: дверь ЦЕЛИКОМ ниже последней строки плитки.
                var rowBottom = row.TranslatePoint(new Point(0, row.Bounds.Height), window)!.Value;

                Assert.True(
                    doorCorner.Y - door.Bounds.Height >= rowBottom.Y,
                    $"{doorName}: дверь наехала на строку плитки ({doorCorner.Y - door.Bounds.Height:0.#} против {rowBottom.Y:0.#})");
            }
        }
        finally
        {
            window.Close();
        }
    }
}
