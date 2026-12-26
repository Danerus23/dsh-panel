using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using DshPanel.Agents;
using DshPanel.Balance;
using DshPanel.Peak;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ГРАНИЦЫ РЕШЕНИЯ t82 (владелец, 05.12.2026): дуга вердикта принадлежит ТОЛЬКО остановке и
/// перезапуску, общая занятость остаётся со своей жёлтой дужкой; без движения (reduced-motion)
/// форма остаётся, вращения нет; полоса баланса занимает место ВСЕГДА, поэтому не сдвигает
/// ни одной строки.
/// </summary>
[Collection(PanelLookCollection.Name)]
public class MainWindowVerdictArcTests
{
    private static readonly ServerState Running =
        new(ServerPresence.Running, 3081, 4242, "node", "сервер отвечает");

    /// <summary>Подставной баланс: занятость задаёт проверка.</summary>
    private sealed class StubBalance : IBalanceControl
    {
        public AgentProfile Agent => AgentCatalog.Find(AgentCatalog.DefaultId);

        public BalanceResult Result { get; set; } = new(
            Ok: true, Available: true, Total: 2480m, Currency: "CNY", Summary: "2480 CNY",
            Detail: string.Empty, Error: string.Empty, CheckedAt: default, AgentId: AgentCatalog.DefaultId);

        public PeakState Peak { get; set; }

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

        public string DetailText => string.Empty;

        public string PeakText => PanelStrings.PeakOffPeak;

        public string NextText => PanelStrings.PeakNextStartFormat;

        public string PeakCheckedText => string.Format(
            System.Globalization.CultureInfo.CurrentCulture, PanelStrings.PeakCheckedFormat, "19.10.2026");

        public string PeakProfileCheckedText => string.Empty;

        public void Signal() => Changed?.Invoke();
    }

    /// <summary>Дать кадру такт: «нет движения» доказывается тем же ожиданием, что и движение.</summary>
    private static void Wait(int milliseconds)
    {
        var until = Environment.TickCount64 + milliseconds;
        do
        {
            Dispatcher.UIThread.RunJobs();
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            System.Threading.Thread.Sleep(10);
        }
        while (Environment.TickCount64 < until);
    }

    /// <summary>
    /// ВИД ДУГИ — УТВЕРЖДЁННЫЙ ШТРИХ (дизайн-приёмка 05.12.2026, вариант C владельца):
    /// `Shapes.Path` со штрихом 2,00 px и внешним Ø 14,77 px, а не `PathIcon` с залитой
    /// лентой (та давала 2,32 px и Ø 15,92 / 11,27 — формальное расхождение с макетом).
    ///
    /// Орган проверяется по существу: ТИП, толщина, поле, кисть роли хода в ТЕКУЩЕЙ теме,
    /// центр поворота и доступность. Живой дефект «угол считается, а пиксели стоят»
    /// безоконный кадр не ловит (кадр рисуется заново), поэтому его стерегут кадр области
    /// и угол в соседних проверках; здесь — утверждённая форма.
    ///
    /// Мутации: «вернуть `PathIcon` с лентой» роняет `Assert.IsType&lt;Avalonia.Controls.Shapes.Path&gt;`
    /// (и проверку толщины: у `PathIcon` её нет); «взять штрих 2,32» роняет
    /// `Assert.Equal(2d, arc.StrokeThickness)`; «отдать кисть не роли» роняет сверку `Stroke`
    /// с `PanelProgressFillBrush`.
    /// </summary>
    [AvaloniaFact]
    public void Дуга_вердикта_нарисована_утверждённым_штрихом()
    {
        var window = PanelTestStand.MainStand(Running, ServerOwner.Panel);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            // ТИП — через Control: если орган откатят на `PathIcon`, проверка обязана
            // КРАСНЕТЬ, а не ломать сборку всего проекта проверок.
            Control control = window.VerdictArc;
            var arc = Assert.IsType<Avalonia.Controls.Shapes.Path>(control);

            // УТВЕРЖДЁННЫЕ ЧИСЛА: поле 16×16, штрих 2,00, круглые концы и стыки.
            Assert.Equal(16d, arc.Width, 3);
            Assert.Equal(16d, arc.Height, 3);
            Assert.Equal(2d, arc.StrokeThickness, 3);
            Assert.Equal(PenLineCap.Round, arc.StrokeLineCap);
            Assert.Equal(PenLineJoin.Round, arc.StrokeJoin);

            Assert.Equal(RelativePoint.Center, arc.RenderTransformOrigin);
            Assert.False(arc.IsHitTestVisible, "дуга не должна ловить мышь");
            Assert.Equal(AccessibilityView.Raw, AutomationProperties.GetAccessibilityView(arc));
            Assert.IsType<RotateTransform>(arc.RenderTransform);

            // ЦВЕТ — РОЛЬ ХОДА (`PanelProgressFillBrush`) В ТЕКУЩЕЙ ТЕМЕ: та же кисть, что у
            // полосы баланса; иначе дуга подхватила бы не тот оттенок темы.
            var variant = window.ActualThemeVariant;
            Assert.True(
                Application.Current!.TryFindResource(PanelTokens.ProgressFillKey, variant, out var role) &&
                role is ISolidColorBrush,
                $"тема {variant} не отдала кисть «{PanelTokens.ProgressFillKey}» — дуга осталась бы без цвета");

            var expected = (ISolidColorBrush)role!;
            var ink = Assert.IsAssignableFrom<ISolidColorBrush>(arc.Stroke);
            Assert.Equal(expected.Color, ink.Color);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ОБЩАЯ ЗАНЯТОСТЬ НЕ ПОЛУЧАЕТ ДУГУ: запуск, ремонт и обновление остаются со своей жёлтой
    /// дужкой на месте шарика. Дуга — индикатор ТОЛЬКО остановки/перезапуска; это граница
    /// решения, и её легко потерять, показав дугу «на всякую занятость».
    /// </summary>
    [AvaloniaFact]
    public void Общая_занятость_остаётся_с_дужкой_а_не_с_дугой()
    {
        var window = PanelTestStand.MainStand(ServerState.Stopped(3081));
        window.Show();
        PanelTestStand.Settle();

        try
        {
            window.BeginServerStart(PanelStrings.ServerStarting);
            PanelTestStand.Settle();

            Assert.True(window.ServerSpinner.IsVisible, "общая дужка не видна");
            Assert.False(window.ServerDot.IsVisible, "точка не уступила место дужке");
            Assert.False(window.VerdictArcVisible, "дуга показана на общей занятости");
            Assert.False(window.VerdictArcSpinning);
        }
        finally
        {
            window.EndServerStart();
            window.Close();
        }
    }

    /// <summary>
    /// БЕЗ ДВИЖЕНИЯ (системное «Показывать анимацию в Windows» выключено, `prefers-reduced-motion`):
    /// дуга — статичный сектор 3/4, значки стоят. Форма и смысл остаются, движения нет.
    /// </summary>
    [AvaloniaFact]
    public void Без_движения_дуга_стоит_а_не_вращается()
    {
        var wasEnabled = DetailsView.MotionEnabled;

        var window = PanelTestStand.MainStand(Running, ServerOwner.Panel);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            DetailsView.MotionEnabled = false;

            var stop = window.FindControl<Button>("StopServerButton")!;
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Assert.True(window.BusyForTests, "остановка кончилась до замера");
            Assert.True(window.VerdictArcVisible, "без движения дуга обязана остаться видимой");
            Assert.False(window.VerdictArcSpinning, "без движения дуга не должна вращаться");
            Assert.Equal(0d, window.VerdictArcAngle, 6);

            // ЧАСОВ НЕТ — ЖДАТЬ НЕЧЕГО: при выключенном движении таймер не пущен вовсе, поэтому
            // проверка не зависит от реального времени. Кадр досчитывается, угол обязан остаться 0.
            PanelTestStand.Settle();

            Assert.False(window.VerdictArcSpinning);
            Assert.Equal(0d, window.VerdictArcAngle, 6);
        }
        finally
        {
            DetailsView.MotionEnabled = wasEnabled;
            window.EndServerStart();
            window.Close();
        }
    }

    /// <summary>
    /// ПОЛОСА БАЛАНСА НЕ СДВИГАЕТ НИЧЕГО — независимая мерка второго вида: X и Y числа,
    /// «обновлено» и кнопки, плюс высота плитки, снятые в покое, занятости и после.
    ///
    /// Мутация «убрать зарезервированный слот и показать полосу только в занятости» сдвигает
    /// строки на 4 + 4 px и роняет эту проверку (и соседнюю в `MainWindowTilesTests`).
    /// </summary>
    [AvaloniaFact]
    public void Полоса_баланса_не_сдвигает_ни_одной_строки()
    {
        var balance = new StubBalance();
        var window = PanelTestStand.MainStand(ServerState.Stopped(3081));
        window.AttachBalance(balance);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var button = window.FindControl<Button>("RefreshBalanceButton")!;
            var bar = window.BalanceBusyBar;

            (double X, double Y) Point(Control control) =>
                (control.TranslatePoint(default, window)?.X ?? double.NaN,
                 control.TranslatePoint(default, window)?.Y ?? double.NaN);

            (double NumberX, double NumberY, double CheckedX, double CheckedY, double ButtonX, double ButtonY)
                Baseline() => (
                    Point(window.BalanceStatusText).X,
                    Point(window.BalanceStatusText).Y,
                    Point(window.BalanceCheckedText).X,
                    Point(window.BalanceCheckedText).Y,
                    Point(button).X,
                    Point(button).Y);

            var idle = Baseline();
            var idleTile = window.BalanceTile.Bounds.Height;
            // РАЗМЕР ПЛИТКИ НЕ МЕНЯЕТСЯ (макет: 184×150): слот полосы встал в её запас.
            Assert.Equal(150d, idleTile, 3);
            var idleBarTop = Point(bar).Y;

            Assert.True(bar.IsVisible, "слот полосы обязан быть в потоке и в покое");
            Assert.Equal(4d, bar.Bounds.Height, 3);
            Assert.Equal(0d, bar.Opacity, 6);

            balance.Busy = true;
            balance.Signal();
            PanelTestStand.Settle();

            var busy = Baseline();

            Assert.Equal(idle.NumberX, busy.NumberX, 6);
            Assert.Equal(idle.NumberY, busy.NumberY, 6);
            Assert.Equal(idle.CheckedX, busy.CheckedX, 6);
            Assert.Equal(idle.CheckedY, busy.CheckedY, 6);
            Assert.Equal(idle.ButtonX, busy.ButtonX, 6);
            Assert.Equal(idle.ButtonY, busy.ButtonY, 6);
            Assert.Equal(idleTile, window.BalanceTile.Bounds.Height, 6);
            Assert.Equal(idleBarTop, Point(bar).Y, 6);

            Assert.True(window.BalanceBarBusy);
            Assert.Equal(1d, bar.Opacity, 6);

            balance.Busy = false;
            balance.Signal();
            PanelTestStand.Settle();

            var after = Baseline();

            Assert.Equal(idle.NumberX, after.NumberX, 6);
            Assert.Equal(idle.NumberY, after.NumberY, 6);
            Assert.Equal(idle.CheckedX, after.CheckedX, 6);
            Assert.Equal(idle.CheckedY, after.CheckedY, 6);
            Assert.Equal(idle.ButtonX, after.ButtonX, 6);
            Assert.Equal(idle.ButtonY, after.ButtonY, 6);
            Assert.Equal(idleTile, window.BalanceTile.Bounds.Height, 6);
            Assert.Equal(0d, bar.Opacity, 6);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// БЕЗ ДВИЖЕНИЯ ПОЛОСА БАЛАНСА — статичный сегмент 35 % у левого края (фаза 0,25),
    /// без бега; в покое её всё равно не видно. Форма остаётся, движения нет.
    /// </summary>
    [AvaloniaFact]
    public void Без_движения_полоса_стоит_статичным_сегментом()
    {
        var wasEnabled = DetailsView.MotionEnabled;
        var balance = new StubBalance();
        var window = PanelTestStand.MainStand(ServerState.Stopped(3081));
        window.AttachBalance(balance);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            DetailsView.MotionEnabled = false;

            balance.Busy = true;
            balance.Signal();
            PanelTestStand.Settle();

            Assert.Equal(1d, window.BalanceBusyBar.Opacity, 6);
            Assert.True(window.BalanceBarBusy, "в занятости полоса видна");
            Assert.False(window.BalanceBarAnimating, "без движения бег полосы не запускается");
            Assert.Equal(0.25d, window.BalanceBarPhase, 6);

            Wait(160);

            Assert.True(window.BalanceBarBusy);
            Assert.False(window.BalanceBarAnimating);
            Assert.Equal(0.25d, window.BalanceBarPhase, 6);

            balance.Busy = false;
            balance.Signal();
            PanelTestStand.Settle();

            Assert.Equal(0d, window.BalanceBusyBar.Opacity, 6);
            Assert.Equal(0d, window.BalanceBarPhase, 6);
        }
        finally
        {
            DetailsView.MotionEnabled = wasEnabled;
            window.Close();
        }
    }

    /// <summary>
    /// ДУГА ВЕРДИКТА ДВИЖЕТСЯ ШАГОМ ТАЙМЕРА, А НЕ ЧАСАМИ (измерено владельцем 05.12.2026).
    ///
    /// Анимация угла на этом органе на ЖИВОЙ панели отработала ~80 мс и замерла (0 → 28,4°), а
    /// кадр движения не видел; шаг таймера жёлтой дужки занятости на том же окне виден. Поэтому
    /// проверка не ждёт реальных часов, а зовёт тот же шаг, что делает тик (`AdvanceVerdictArc`):
    /// угол обязан измениться И пиксели области дуги — тоже (SHA-256 области).
    ///
    /// Мутация «пустой шаг» (тик ничего не делает) роняет обе проверки: угол остаётся 0,
    /// отпечаток области — прежним.
    /// </summary>
    [AvaloniaFact]
    public void Дуга_вердикта_движется_шагом_таймера_а_не_часами()
    {
        var window = PanelTestStand.MainStand(Running, ServerOwner.Panel);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            // Персональная занятость — без настоящей операции: та же ветка `RenderBusy`, что и у
            // щелчка «Остановить», только без фоновой работы, чей конец гонялся бы с замером.
            var stop = window.FindControl<Button>("StopServerButton")!;
            window.BeginServerStart(PanelStrings.ServerStopping, stop);
            PanelTestStand.Settle();

            Assert.True(window.BusyForTests, "персональная занятость не встала — дуги не будет");
            Assert.True(window.VerdictArcVisible, "дуги у вердикта нет");
            Assert.True(window.VerdictArcSpinning, "таймер дуги не пущен — движения не будет");

            var arcArea = Area(window, window.VerdictArc, margin: 2);
            var arcBefore = RegionHash(window, arcArea);
            var angleBefore = window.VerdictArcAngle;

            for (var i = 0; i < 5; i++) window.AdvanceVerdictArc();
            PanelTestStand.Settle();

            Assert.NotEqual(angleBefore, window.VerdictArcAngle);
            Assert.True(
                window.VerdictArcAngle > angleBefore,
                $"угол дуги не вырос: было {angleBefore:0.##}, стало {window.VerdictArcAngle:0.##}");
            Assert.NotEqual(arcBefore, RegionHash(window, arcArea));
        }
        finally
        {
            window.EndServerStart();
            window.Close();
        }
    }

    // ------------------------------------------------------------------ оснастка кадра

    /// <summary>Прямоугольник органа в точках окна, с запасом.</summary>
    private static Rect Area(Window window, Control control, double margin = 8)
    {
        var origin = control.TranslatePoint(new Point(0, 0), window);
        Assert.True(origin.HasValue, "орган не переводится в координаты окна");
        return new Rect(
            origin!.Value.X - margin,
            origin.Value.Y - margin,
            control.Bounds.Width + (2 * margin),
            control.Bounds.Height + (2 * margin));
    }

    /// <summary>
    /// ОТПЕЧАТОК ОБЛАСТИ КАДРА — та же техника, что у <see cref="PanelTestStand.FrameHash"/>
    /// (SHA-256 по пикселям), только по прямоугольнику: «вот эта область изменилась».
    /// </summary>
    private static string RegionHash(Window window, Rect area)
    {
        var frame = window.CaptureRenderedFrame();
        Assert.True(frame is not null, "кадр не снят");

        var width = frame!.PixelSize.Width;
        var height = frame.PixelSize.Height;

        var left = Math.Clamp((int)Math.Floor(area.X), 0, width - 1);
        var top = Math.Clamp((int)Math.Floor(area.Y), 0, height - 1);
        var right = Math.Clamp((int)Math.Ceiling(area.Right), left + 1, width);
        var bottom = Math.Clamp((int)Math.Ceiling(area.Bottom), top + 1, height);

        var w = right - left;
        var h = bottom - top;
        var stride = w * 4;
        var buffer = new byte[stride * h];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);

        try
        {
            frame.CopyPixels(new PixelRect(left, top, w, h), handle.AddrOfPinnedObject(), buffer.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        return Convert.ToHexString(SHA256.HashData(buffer));
    }
}
