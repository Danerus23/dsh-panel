using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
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
/// ДВИЖЕНИЕ ПРИ ОСТАНОВКЕ/ПЕРЕЗАПУСКЕ И ПРИ ОБНОВЛЕНИИ БАЛАНСА (t82, решение владельца
/// 05.12.2026) — проверка КАДРОМ И УГЛОМ, а не флагом.
///
/// **Что изменилось против t79/t81.** Владелец видел ДВА индикатора (точку вердикта и вращающийся
/// значок нажатой кнопки) и выбрал один: у вердикта вращается ДУГА 3/4 оборота (16×16,
/// штрих 2), а значки «Остановить»/«Перезапустить» СТАТИЧНЫ — вращения у них больше
/// нет вовсе. Орган дуги — `Shapes.Path`: вращение угла на ЖИВОЙ панели не давало живых
/// перерисовок (замер 05.12.2026: ~80 мс и остановка на 28,4°), поэтому дугу крутит
/// `DispatcherTimer` — тот же шаг, что у жёлтой дужки занятости (настоящая причина —
/// замок контроллера, DEF-253, починено `1e05d3c`). Безоконный кадр
/// этот дефект не ловит: проверка зовёт шаг (`AdvanceVerdictArc`), а не ждёт часы.
/// Значок «Обновить баланс» (t79) продолжает вращаться, и в плитке добавлена ПОЛОСА
/// хода (4 px, сегмент 35 %, 1,4 с ease-in-out) в зарезервированном месте.
///
/// **Почему стенду нужен «блокирующий» сервер.** Мгновенная подстановка заканчивает операцию до
/// первого кадра: кадры одинаковы не потому, что анимации нет, а потому, что операция уже кончилась.
/// </summary>
[Collection(PanelLookCollection.Name)]
public class MainWindowSpinAnimationTests
{
    /// <summary>Сервер работает — тогда «Остановить» и «Перезапустить» доступны.</summary>
    private static readonly ServerState Running =
        new(ServerPresence.Running, 3081, 4242, "node", "сервер отвечает");

    /// <summary>
    /// СЕРВЕР, У КОТОРОГО ОПЕРАЦИЯ ДЛИТСЯ: пока проверка не откроет ворота, `Restart`/`Stop`
    /// не возвращаются — и окно честно остаётся занятым.
    /// </summary>
    private sealed class BlockingServer : IServerControl
    {
        private readonly PanelTestStand.StubServer _inner = new(Running, ServerOwner.Panel);

        public readonly ManualResetEventSlim Gate = new(false);

        public ServerState State => _inner.State;

        public event Action? Changed
        {
            add => _inner.Changed += value;
            remove => _inner.Changed -= value;
        }

        public ServerOwner Owner => _inner.Owner;

        public bool ConsentRemembered => _inner.ConsentRemembered;

        public string EntryLink => string.Empty;

        public ServerState Refresh() => _inner.Refresh();

        public ServerState Start(TimeSpan timeout) => _inner.Start(timeout);

        public ServerState Stop(bool confirmed)
        {
            Gate.Wait(TimeSpan.FromSeconds(30));
            return _inner.Stop(confirmed);
        }

        public ServerState Restart(TimeSpan timeout, bool confirmed)
        {
            Gate.Wait(TimeSpan.FromSeconds(30));
            return _inner.Restart(timeout, confirmed);
        }

        public DiscoveryResult Scan() => _inner.Scan();

        public ServerState Adopt(FoundServer found) => _inner.Adopt(found);

        public ServerState Detach() => _inner.Detach();

        public ServerState RecoverOwnServer(TimeSpan timeout, bool confirmed) =>
            _inner.RecoverOwnServer(timeout, confirmed);

        public ServerState RepairEngine() => _inner.RepairEngine();

        public ServerState StartSharedEngine(TimeSpan timeout) => _inner.StartSharedEngine(timeout);
    }

    /// <summary>Подставной баланс: занятость задаёт проверка, запросов не делает.</summary>
    private sealed class StubBalance : IBalanceControl
    {
        public AgentProfile Agent => AgentCatalog.Find(AgentCatalog.DefaultId);

        public BalanceResult Result { get; set; } = new(
            Ok: true, Available: true, Total: 12.34m, Currency: "CNY", Summary: "12.34 CNY",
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

    /// <summary>Дать анимации настоящее время: без тактов рендера кадр не меняется ни у кого.</summary>
    private static void Wait(int milliseconds)
    {
        var until = Environment.TickCount64 + milliseconds;
        do
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(10);
        }
        while (Environment.TickCount64 < until);
    }

    /// <summary>Дождаться условия, прокручивая очередь и такты рендера.</summary>
    private static bool WaitUntil(Func<bool> condition, int milliseconds)
    {
        var until = Environment.TickCount64 + milliseconds;
        do
        {
            if (condition()) return true;

            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(10);
        }
        while (Environment.TickCount64 < until);

        return condition();
    }

    // ------------------------------------------------------------------ проверки

    /// <summary>
    /// ОСТАНОВКА: у вердикта вращается ДУГА, значок кнопки СТОИТ (t82).
    ///
    /// Доказательства независимы: (1) кадр области вердикта меняется, (2) угол дуги растёт,
    /// (3) кадр области значка «Остановить» и «Перезапустить» не меняется, (4) у значков нет
    /// вращающегося преобразования. После конца операции дуга скрыта, точка вернулась.
    ///
    /// Мутации: «не показывать дугу» → дуга не видна/не растёт; «вернуть вращение значка» →
    /// угол значка/область значка меняются, проверка краснеет.
    /// </summary>
    [AvaloniaFact]
    public void Остановка_вращает_дугу_вердикта_а_значки_стоят()
    {
        var server = new BlockingServer();
        var window = PanelTestStand.MainWith(server);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var stop = window.FindControl<Button>("StopServerButton")!;
            var restart = window.FindControl<Button>("RestartServerButton")!;
            var stopIcon = PanelTestStand.Icon(stop)!;
            var restartIcon = PanelTestStand.Icon(restart)!;

            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            // ОПЕРАЦИЯ ДЛИТСЯ (BlockingServer) — Settle безопасен: он досчитывает вёрстку,
            // но не отпускает ворота. Без него дуга ещё не разложена и её bounds нулевые.
            PanelTestStand.Settle();
            Assert.True(window.BusyForTests, "остановка уже кончилась — меряется покой, а не движение");
            Assert.True(window.VerdictArcVisible, "дуги у вердикта нет — индикатора нет вовсе");
            Assert.True(window.VerdictArcSpinning, "дуга у вердикта не вращается");
            Assert.False(window.ServerDot.IsVisible, "точка и дуга видны одновременно");
            Assert.False(window.ServerSpinner.IsVisible, "общая дужка и дуга видны одновременно");

            // ОРГАН — ШТРИХОВАЯ ДУГА (утверждённый макет): заливная лента давала 2,32 px.
            Assert.IsType<Avalonia.Controls.Shapes.Path>(window.VerdictArc);

            // ЗНАЧКИ СТАТИЧНЫ: у них нет вращающегося преобразования вовсе.
            Assert.Null(stopIcon.RenderTransform);
            Assert.Null(restartIcon.RenderTransform);

            var arcArea = Area(window, window.VerdictArc, margin: 2);
            var stopArea = Area(window, stopIcon);
            var restartArea = Area(window, restartIcon);
            var arcBefore = RegionHash(window, arcArea);
            var stopBefore = RegionHash(window, stopArea);
            var restartBefore = RegionHash(window, restartArea);
            var windowBefore = PanelTestStand.FrameHash(window);
            var angleBefore = window.VerdictArcAngle;

            // ШАГИ ДУГИ ЗОВЁТ ПРОВЕРКА, А НЕ ЧАСЫ: в безоконном прогоне 50-мс таймер за секунду не
            // даёт ни одного тика (замер t45), поэтому ожидание кадра доказывало бы не движение.
            // Каждый шаг — тот же, что делает тик таймера (`AdvanceVerdictArc`); 5 шагов = 90°.
            for (var i = 0; i < 5; i++) window.AdvanceVerdictArc();

            PanelTestStand.Settle();

            Assert.NotEqual(windowBefore, PanelTestStand.FrameHash(window));
            Assert.NotEqual(arcBefore, RegionHash(window, arcArea));
            Assert.NotEqual(angleBefore, window.VerdictArcAngle);
            Assert.True(
                window.VerdictArcAngle > angleBefore,
                $"угол дуги не вырос: было {angleBefore:0.##}, стало {window.VerdictArcAngle:0.##}");
            Assert.True(window.VerdictArcAngle > 0, "дуга стоит на нуле");
            Assert.Equal(stopBefore, RegionHash(window, stopArea));
            Assert.Equal(restartBefore, RegionHash(window, restartArea));

            Assert.Null(window.LastSpinFailure);

            server.Gate.Set();
            Assert.True(WaitUntil(() => !window.BusyForTests, 4000), "операция не кончилась");
            PanelTestStand.Settle();

            Assert.False(window.VerdictArcVisible, "дуга осталась после операции");
            Assert.False(window.VerdictArcSpinning);
            Assert.Equal(0d, window.VerdictArcAngle, 6);
            Assert.True(window.ServerDot.IsVisible, "точка не вернулась");
        }
        finally
        {
            server.Gate.Set();
            window.Close();
        }
    }

    /// <summary>
    /// ПЕРЕЗАПУСК — зеркальная половина: дуга вердикта вращается, значки кнопок стоят.
    /// </summary>
    [AvaloniaFact]
    public void Перезапуск_вращает_дугу_вердикта_а_значки_стоят()
    {
        var server = new BlockingServer();
        var window = PanelTestStand.MainWith(server);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var stop = window.FindControl<Button>("StopServerButton")!;
            var restart = window.FindControl<Button>("RestartServerButton")!;
            var stopIcon = PanelTestStand.Icon(stop)!;
            var restartIcon = PanelTestStand.Icon(restart)!;

            restart.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PanelTestStand.Settle();
            Assert.True(window.BusyForTests, "перезапуск уже кончился — меряется покой");
            Assert.True(window.VerdictArcVisible, "дуги у вердикта нет");
            Assert.True(window.VerdictArcSpinning, "дуга у вердикта не вращается");
            Assert.False(window.ServerDot.IsVisible);
            Assert.False(window.ServerSpinner.IsVisible);
            Assert.Null(stopIcon.RenderTransform);
            Assert.Null(restartIcon.RenderTransform);

            // ОРГАН — ШТРИХОВАЯ ДУГА (утверждённый макет): заливная лента давала 2,32 px.
            Assert.IsType<Avalonia.Controls.Shapes.Path>(window.VerdictArc);

            var arcArea = Area(window, window.VerdictArc, margin: 2);
            var stopArea = Area(window, stopIcon);
            var restartArea = Area(window, restartIcon);

            var arcBefore = RegionHash(window, arcArea);
            var stopBefore = RegionHash(window, stopArea);
            var restartBefore = RegionHash(window, restartArea);
            var angleBefore = window.VerdictArcAngle;

            // Те же шаги, что у таймера (`AdvanceVerdictArc`): проверка не зависит от реальных часов.
            for (var i = 0; i < 5; i++) window.AdvanceVerdictArc();

            PanelTestStand.Settle();

            Assert.NotEqual(arcBefore, RegionHash(window, arcArea));
            Assert.NotEqual(angleBefore, window.VerdictArcAngle);
            Assert.True(
                window.VerdictArcAngle > angleBefore,
                $"угол дуги не вырос: было {angleBefore:0.##}, стало {window.VerdictArcAngle:0.##}");
            Assert.True(window.VerdictArcAngle > 0);

            Assert.Equal(stopBefore, RegionHash(window, stopArea));
            Assert.Equal(restartBefore, RegionHash(window, restartArea));
            Assert.Null(window.LastSpinFailure);

            server.Gate.Set();
            Assert.True(WaitUntil(() => !window.BusyForTests, 4000), "операция не кончилась");
            PanelTestStand.Settle();

            Assert.False(window.VerdictArcVisible);
            Assert.False(window.VerdictArcSpinning);
            Assert.Equal(0d, window.VerdictArcAngle, 6);
            Assert.True(window.ServerDot.IsVisible);
        }
        finally
        {
            server.Gate.Set();
            window.Close();
        }
    }

    /// <summary>
    /// БАЛАНС (t79 + t82): вращается живой значок, и в зарезервированном месте БЕЖИТ полоса.
    /// После конца операции значок стоит, полоса прозрачна, её фаза снова 0.
    ///
    /// Мутации: «не показывать полосу» → прозрачность 0 в занятости; «не запускать бег» → фаза
    /// не растёт и кадр полосы не меняется.
    /// </summary>
    [AvaloniaFact]
    public void Баланс_вращает_значок_и_бежит_полосой()
    {
        var balance = new StubBalance();
        var window = new MainWindow();
        window.Attach(new PanelTestStand.StubServer(ServerState.Stopped(3081)));
        window.AttachBalance(balance);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var icon = window.RefreshBalanceIcon;
            var iconArea = Area(window, icon);

            // ПОКОЙ: полосы не видно, её фаза 0, значок стоит.
            Assert.Equal(0d, window.BalanceBusyBar.Opacity, 6);
            Assert.Equal(0d, window.BalanceBarPhase, 6);
            Assert.False(window.BalanceBarBusy);

            balance.Busy = true;
            balance.Signal();
            PanelTestStand.Settle();

            Assert.True(window.BalanceIconSpinning, "обновление баланса не просило вращения значка");
            Assert.True(window.BalanceBarBusy, "полоса не запустилась в занятости");
            Assert.True(window.BalanceBarAnimating, "бег полосы не запущен");
            // ОБЛАСТЬ ПОЛОСЫ — СНИМАЕТСЯ В ЗАНЯТОСТИ: в покое она прозрачна, и её прямоугольник
            // был бы вырожденным; меряется движение, а не прозрачность.
            var barArea = Area(window, window.BalanceBusyBar, margin: 1);
            Assert.Equal(1d, window.BalanceBusyBar.Opacity, 6);

            var iconBefore = RegionHash(window, iconArea);
            var barBefore = RegionHash(window, barArea);
            var iconAngleBefore = window.BalanceIconAngle;
            var phaseBefore = window.BalanceBarPhase;

            Wait(160);

            Assert.NotEqual(iconBefore, RegionHash(window, iconArea));
            Assert.True(window.BalanceIconAngle > iconAngleBefore, "угол значка баланса не вырос");

            Assert.NotEqual(barBefore, RegionHash(window, barArea));
            Assert.True(
                window.BalanceBarPhase > phaseBefore,
                $"фаза полосы не выросла: было {phaseBefore:0.###}, стало {window.BalanceBarPhase:0.###}");
            Assert.Null(window.LastSpinFailure);

            balance.Busy = false;
            balance.Signal();
            PanelTestStand.Settle();

            Assert.False(window.BalanceIconSpinning);
            Assert.Equal(0d, window.BalanceIconAngle, 6);
            Assert.False(window.BalanceBarBusy);
            Assert.False(window.BalanceBarAnimating);
            Assert.Equal(0d, window.BalanceBusyBar.Opacity, 6);
            Assert.Equal(0d, window.BalanceBarPhase, 6);

            var stoppedBar = RegionHash(window, barArea);
            Wait(160);
            Assert.Equal(stoppedBar, RegionHash(window, barArea));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ОТКАЗ АНИМАЦИИ ВИДЕН, А НЕ ПРОГЛОЧЕН. Цель, которую Avalonia не может анимировать этим
    /// путём (трансформ вместо значка), обязана дойти до наблюдателя — в бою это строка журнала,
    /// в проверке — <c>LastSpinFailure</c>, но НЕ молчание и не падение окна.
    /// </summary>
    [AvaloniaFact]
    public void Отказ_анимации_виден_а_не_проглочен()
    {
        var animation = new Animation
        {
            Duration = TimeSpan.FromSeconds(1),
            IterationCount = new IterationCount((ulong)long.MaxValue),
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters = { new Setter(RotateTransform.AngleProperty, 0d) },
                },
            },
        };

        Exception? seen = null;

        // `RotateTransform` — не `Visual`, а `TransformAnimator` требует именно `Visual`:
        // это тот самый отказ, который «очевидная» починка «запускать на трансформе» даёт.
        MainWindow.StartSpinAnimation(
            animation, new RotateTransform(), CancellationToken.None, error => seen = error);

        Assert.NotNull(seen);
        Assert.IsType<InvalidCastException>(seen);
    }
}
