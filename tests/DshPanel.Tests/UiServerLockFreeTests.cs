using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ЧТЕНИЕ СЕРВЕРА НА НИТКЕ ИНТЕРФЕЙСА НЕ ЖДЁТ ОПЕРАЦИЮ (дефект 05.12.2026).
///
/// **От какого случая.** Владелец нажал «Перезапустить» — окно замерло на всю операцию (живой замер
/// ≈ 4,5 с): ни перерисовки, ни такта `DispatcherTimer`, дуга вердикта сделала ровно один шаг.
/// Причина не в работе (она идёт на фоновой нитке), а в замке: `Restart` держит `_gate` ВСЮ операцию
/// (`Stop` + `Start`, а худший срок старта — 240 с), а нитка интерфейса читает у контроллера то,
/// что берёт тот же замок (порт, ссылку входа, процесс), — и встаёт вместе с операцией.
///
/// **Что доказывает проверка.** Во время НАСТОЯЩЕГО медленного `Restart` (движок ищется 2 секунды —
/// всё это время замок занят) с нитки интерфейса читаются `Port`, `State`, `EntryLink` и вызывается
/// перерисовка окна. Время меряется: до правки/под мутацией «вернуть замок на чтение порта» оно
/// равно оставшейся операции (≈ 2 с и больше), после правки — единицы миллисекунд.
///
/// ⚠️ Проверка не «не упала», а ИМЕННО ВРЕМЯ: без порога 100 мс она зеленела бы и на замершем окне.
/// </summary>
public class UiServerLockFreeTests
{
    /// <summary>Сколько длится перезапуск в проверке: замок контроллера занят всё это время.</summary>
    private const int OperationMilliseconds = 2000;

    /// <summary>Потолок ожидания нитки интерфейса: за ним — уже «окно замерло», а не «быстро».</summary>
    private const int UiThresholdMilliseconds = 100;

    [AvaloniaFact]
    public void Чтение_порта_состояния_и_перерисовка_не_ждут_медленного_перезапуска()
    {
        // ── ДОЛГАЯ РАБОТА ВНУТРИ `Restart`: поиск движка спит 2 с. Замок контроллера в это время
        //    занят (StartCore берёт его до поиска), и это ровно то состояние, в котором окно
        //    владельца замирало на живом перезапуске.
        var inOperation = new ManualResetEventSlim();

        using var server = new ServerController(
            @"C:\Temp\dsh-panel-ui-lock-free-home",
            () => @"C:\Temp",
            _ => { },
            mayOccupyOwnerPort: false,
            locateEngine: () =>
            {
                inOperation.Set();
                Thread.Sleep(OperationMilliseconds);
                return null;
            },
            requestedPort: () => 45901,
            killer: new SilentKiller(),
            probe: new ServerProbe(
                ListenerPid: _ => 0,
                Listeners: () => Array.Empty<PortTable.Listener>(),
                CommandLine: _ => string.Empty,
                ProcessName: _ => string.Empty,
                StartTicks: _ => 0,
                AnswersFingerprint: _ => false),
            stopWait: TimeSpan.Zero,
            scanInterval: TimeSpan.Zero,
            allowParallelStart: true);

        var window = new MainWindow();

        try
        {
            window.Attach(server);
            window.Show();
            Settle();

            var restart = Task.Run(() => server.Restart(TimeSpan.FromSeconds(5), confirmed: true));

            Assert.True(
                inOperation.Wait(TimeSpan.FromSeconds(5)),
                "перезапуск не дошёл до долгой работы — проверка не через то состояние");
            Assert.False(restart.IsCompleted, "перезапуск уже закончился — ждать было нечего");

            var restartButton = window.FindControl<Button>("RestartServerButton");
            Assert.NotNull(restartButton);

            // ── НИТКА ИНТЕРФЕЙСА (AvaloniaFact) ПОКА ИДЁТ ПЕРЕЗАПУСК. Меряется именно ожидание:
            //    чтение состояния и перерисовка обязаны быть мгновенными.
            var clock = Stopwatch.StartNew();

            var port = server.Port;
            var state = server.State;
            var link = server.EntryLink;

            window.BeginServerStart(PanelStrings.ServerRestarting, restartButton);
            window.EndServerStart();

            clock.Stop();

            Assert.True(
                clock.ElapsedMilliseconds < UiThresholdMilliseconds,
                "нитка интерфейса ждала операцию " + clock.ElapsedMilliseconds
                + " мс (порог " + UiThresholdMilliseconds + " мс): окно замерло на замке контроллера. "
                + "Порт=" + port + ", состояние=" + state.Presence
                + ", ссылка входа=" + (link.Length > 0 ? "есть" : "нет"));

            // Замер не обманывает: операция действительно была долгой и действительно шла.
            Assert.True(restart.Wait(TimeSpan.FromSeconds(15)), "перезапуск не завершился");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Дать вёрстке и очереди диспетчера отработать: без этого органы окна не наши.</summary>
    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Убийца, который ничего не убивает: в этой проверке гасить нечего.</summary>
    private sealed class SilentKiller : IProcessKiller
    {
        public bool Kill(int pid, long startedAtTicks, out string error)
        {
            error = string.Empty;
            return true;
        }
    }
}
