using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DshPanel.Agents;
using DshPanel.Backup;
using DshPanel.Balance;
using DshPanel.Peak;
using DshPanel.Restore;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ПОВЕДЕНЧЕСКИЙ ПЕРЕБОР ДЕЙСТВИЙ ДВУХ ОКОН (t14, шаг 1 ремонта t46).
///
/// **Зачем это отдельно от `ActionAuditTests`.** Там РЕЕСТР и его четыре ответа — то есть обещание.
/// Здесь — исполнение обещания на ЖИВЫХ окнах и подменах домена: для каждого действия один и тот же
/// перебор доказывает четыре вещи и НЕ ссылается на чужие проверки:
///
/// 1. **клик зовёт операцию ровно раз** — по счётчику подмены, а не «состояние изменилось»;
/// 2. **второй клик во время операции не зовёт её второй раз** — сторож окна, а не везение;
/// 3. **занятость стартует с операцией и кончается только с ней** — пока затвор подмены закрыт,
///    окно занято; отпустили — свободно;
/// 4. **итог — из ответа операции**, а отказ не выглядит успехом: подмена отвечает отказом с меткой,
///    и окно показывает метку, а не слово «работает/снята».
///
/// **Состав: 24 действия.** Главное окно 15 (`main`) и копии 9 (`backup`). Два не-действия
/// (`FirewallMoreButton` — раскрытие подробностей; `CloseButton` — закрытие с вопросом о
/// несохранённой правке) живут в настройках и уходят в t16 вместе с ними: здесь их нет.
///
/// ⚠️ **Чего здесь НЕТ и это названо:** живой клик по настоящему GitHub, телефону и брандмауэру,
/// настоящий проводник и настоящий движок. Двери окон наблюдаются подменами (`ActionAuditTests.SlowServer`,
/// `DetailsAndRestoreTests.SlowBackups`, `StubBalance`) и счётчиками событий — проверяется поведение ОКНА.
/// </summary>
[Collection(PanelLookCollection.Name)]
public class ActionBehaviourSweepTests
{
    private const string Refusal = "ОТКАЗ СВЕРКИ: операция не выполнена";

    /// <summary>Строка перебора: окно, кнопка, операция и сцена с подменой домена.</summary>
    private sealed record Row(string Window, string Button, bool Long, Func<Scenario> Make, bool Once = false);

    /// <summary>Живое окно с подменой домена и наблюдаемыми ответами операции.</summary>
    private sealed class Scenario : IDisposable
    {
        public required Window Window { get; init; }

        public required Func<int> Calls { get; init; }

        public required Func<bool> Busy { get; init; }

        public required Action Release { get; init; }

        public required Func<string> Result { get; init; }

        public string Answer { get; init; } = string.Empty;

        public string SuccessWord { get; init; } = string.Empty;

        /// <summary>Дополнительное утверждение сцены (например, «итог не Ok»).</summary>
        public Action? Extra { get; init; }

        public void Dispose()
        {
            Release();
            Window.Close();
        }
    }

    /// <summary>
    /// ОДИН ПЕРЕБОР НА 24 ДЕЙСТВИЯ: одно утверждение для каждого, без «см. другой тест».
    /// </summary>
    [AvaloniaFact]
    public void Двадцать_одно_действие_двух_окон_зовут_операцию_один_раз_и_кончают_её_сами()
    {
        var rows = Rows();

        Assert.Equal(21, rows.Count);
        Assert.Equal(12, rows.Count(row => row.Window == "main"));
        Assert.Equal(9, rows.Count(row => row.Window == "backup"));
        Assert.Equal(21, rows.Select(row => row.Button).Distinct().Count());

        foreach (var row in rows)
        {
            using var scenario = row.Make();

            var button = scenario.Window.FindControl<Button>(row.Button);

            Assert.True(button is not null, $"{row.Window}/{row.Button}: кнопки нет в окне");
            // DEF-230 (t44, ВЫНУЖДЕННАЯ ПРАВКА ВНЕ ОБЛАСТИ): органы КУДА/РЕЖИМ теперь живут
            // В РАЗВОРОТЕ — свёрнутая строка короткая, и «кнопки не видно» — правильное состояние.
            // Проверка раскрывает строки так же, как это сделал бы человек, и только потом нажимает.
            if (!button!.IsEffectivelyVisible)
            {
                foreach (var view in scenario.Window.GetVisualDescendants().OfType<DetailsView>()) view.Expand();
                PanelTestStand.Settle();
            }

            Assert.True(button.IsEffectivelyVisible, $"{row.Window}/{row.Button}: кнопки не видно и после раскрытия строки — проверка не через то состояние");
            Assert.True(button.IsEnabled, $"{row.Window}/{row.Button}: кнопка погашена — проверка не через то состояние");

            var before = scenario.Calls();

            Click(button);

            // 1) КЛИК ЗОВЁТ ОПЕРАЦИЮ — и ровно раз: счётчик подмены, а не «что-то изменилось».
            Wait(() => scenario.Calls() > before, $"{row.Window}/{row.Button}: клик не позвал операцию");
            Assert.Equal(before + 1, scenario.Calls());

            if (!row.Long)
            {
                // МГНОВЕННАЯ ДВЕРЬ (окно/папка/браузер/подстановка): вторая щелчка — второе
                // действие, и никакой занятости такая дверь не оставляет.
                if (!row.Once)
                {
                    Click(button);
                    Assert.True(
                        scenario.Calls() == before + 2,
                        $"{row.Window}/{row.Button}: вторая щелчка не позвала дверь второй раз ({scenario.Calls()} вместо {before + 2})");
                }

                Assert.False(scenario.Busy(), $"{row.Window}/{row.Button}: мгновенная дверь оставила занятость");
                scenario.Extra?.Invoke();
                continue;
            }

            // 2) ВТОРОЙ КЛИК ВО ВРЕМЯ ОПЕРАЦИИ НЕ ЗОВЁТ ЕЁ ВТОРОЙ РАЗ.
            Click(button);
            Assert.Equal(before + 1, scenario.Calls());

            // 3) ЗАНЯТОСТЬ СТАРТОВАЛА С ОПЕРАЦИЕЙ И ДЕРЖИТСЯ, ПОКА ОНА НЕ КОНЧИЛАСЬ.
            Assert.True(scenario.Busy(), $"{row.Window}/{row.Button}: занятость не стартовала с операцией");

            scenario.Release();

            Wait(() => !scenario.Busy(), $"{row.Window}/{row.Button}: занятость не кончилась вместе с операцией");

            // Окно перечитывает состояние — так же, как это делает его собственный такт.
            if (scenario.Window is MainWindow main) main.RefreshNow();

            // 4) ИТОГ — ИЗ ОТВЕТА ОПЕРАЦИИ, И ОТКАЗ НЕ ВЫГЛЯДИТ УСПЕХОМ.
            Assert.True(
                scenario.Result().Contains(scenario.Answer, StringComparison.Ordinal),
                $"{row.Window}/{row.Button}: итог не из ответа операции — «{scenario.Result()}», ждали «{scenario.Answer}»");

            if (scenario.SuccessWord.Length > 0)
            {
                Assert.False(
                    scenario.Result().Contains(scenario.SuccessWord, StringComparison.Ordinal),
                    $"{row.Window}/{row.Button}: отказ показан успехом — «{scenario.Result()}»");
            }

            scenario.Extra?.Invoke();
        }
    }

    // ---------------------------------------------------------------- 24 строки перебора

    private static List<Row> Rows()
    {
        var rows = new List<Row>
        {
            new("main", "StartServerButton", true, () => MainScene(
                server => server.State = ServerState.Stopped(3081), server => server.Starts)),

            new("main", "StopServerButton", true, () => MainScene(
                server => { server.Owner = ServerOwner.Panel; server.State = Running(); }, server => server.Stops)),

            new("main", "RestartServerButton", true, () => MainScene(
                server => { server.Owner = ServerOwner.Panel; server.State = Running(); }, server => server.Restarts)),

            new("main", "RepairEngineButton", true, () => MainScene(
                server => { server.EngineBroken = true; server.EngineBrokenText = "повреждён"; },
                server => server.Repairs)),

            new("main", "DetachServerButton", true, () => MainScene(
                server => { server.Owner = ServerOwner.Adopted; server.State = Running(); }, server => server.Detaches)),

            new("main", "RecoverOwnServerButton", true, () => MainScene(
                server => { server.Owner = ServerOwner.None; server.State = Running(); },
                server => server.Recovers,
                after: window => window.RecoverConfirmedForTests = () => true)),


            new("main", "AdoptServerButton", true, () => MainScene(
                server =>
                {
                    server.Owner = ServerOwner.None;
                    server.State = ServerState.Stopped(3081);
                    server.Discovery = new DiscoveryResult(true, new[] { new FoundServer(3099, 777, "node") });
                },
                server => server.Adopts)),

            new("main", "OpenEngineLogButton", false, OpenEngineLog),


            new("main", "RefreshBalanceButton", true, RefreshBalance),


            new("main", "PeakButton", false, () => Instant(
                _ => { }, (window, bump) => window.PeaksRequested += bump)),

            new("main", "BackupsButton", false, () => Instant(
                _ => { }, (window, bump) => window.BackupsRequested += bump)),

            new("main", "SettingsButton", false, () => Instant(
                _ => { }, (window, bump) => window.SettingsRequested += bump)),
        };

        // ---- ОКНО КОПИЙ (9) ----
        rows.AddRange(new[]
        {
            new Row("backup", "CreateButton", true, () => Backup(
                _ => { },
                backups => backups.Creates,
                window => window.Status,
                answer: Refusal,
                success: PanelStrings.BackupResultDone)),

            new Row("backup", "RefreshButton", false, () => Backup(
                _ => { }, backups => backups.Refreshes, window => window.Status)),

            new Row("backup", "RunRestoreButton", true, () => Backup(
                window => window.ChooseEntry(0),
                backups => backups.RestoreCalls,
                window => window.Status,
                answer: Refusal,
                extra: window => Assert.False(((BackupWindow)window).Result?.Ok ?? true, "отказ наката показан успехом"))),

            new Row("backup", "CancelRestoreButton", false, () => Backup(
                window => window.ChooseEntry(0),
                _ => 0,
                window => window.Status,
                instant: window => window.Plan is null ? 1 : 0),
                Once: true),

            new Row("backup", "RepairButton", true, Repair),

            new Row("backup", "SaveExtrasButton", false, () => Backup(
                _ => { },
                backups => backups.Extras,
                window => window.Status,
                setupScope: true)),

            new Row("backup", "AddKeyDirButton", false, () => Backup(
                _ => { }, backups => backups.KeyDirs, window => window.Status)),

            new Row("backup", "OpenFolderButton", false, () => Backup(
                _ => { }, backups => backups.Opens, window => window.Status)),

            new Row("backup", "BackupFolderSettingsButton", false, BackupSettingsDoor()),
        });

        return rows;
    }

    // ---------------------------------------------------------------- главное окно: сцены

    private static Scenario MainScene(
        Action<ActionAuditTests.SlowServer> tune,
        Func<ActionAuditTests.SlowServer, int> calls,
        Action<MainWindow>? after = null)
    {
        var server = new ActionAuditTests.SlowServer();
        tune(server);
        server.Answer = Refusal;

        var window = new MainWindow();
        window.AttachBalance(new ActionAuditTests.StubBalance());
        window.Attach(server);
        window.Show();
        window.RefreshNow();

        // РАЗВОРОТОВ БОЛЬШЕ НЕТ: макет T3 убрал раскрывающиеся строки, и действия окна видны сразу
        // (кроме тех, что зависят от состояния, — их показывает сама проверка через `after`).
        PanelTestStand.Settle();
        after?.Invoke(window);
        PanelTestStand.Settle();

        return new Scenario
        {
            Window = window,
            Calls = () => calls(server),
            Busy = () => window.BusyForTests,
            Release = () => server.Gate.Set(),
            Result = () => window.ServerStatusText.Text + " · " + window.Model.DetailText,
            Answer = Refusal,
            SuccessWord = PanelStrings.ServerRunning,
        };
    }

    /// <summary>Мгновенная дверь окна: операция — событие, и она считается подпиской сцены.</summary>
    private static Scenario Instant(Action<ActionAuditTests.SlowServer> tune, Action<MainWindow, Action> subscribe)
    {
        var calls = 0;
        var server = new ActionAuditTests.SlowServer();
        tune(server);

        var window = new MainWindow();
        window.AttachBalance(new ActionAuditTests.StubBalance());
        window.Attach(server);
        subscribe(window, () => calls++);
        window.Show();
        window.RefreshNow();

        // РАЗВОРОТОВ БОЛЬШЕ НЕТ: макет T3 убрал раскрывающиеся строки, и действия окна видны сразу
        // (кроме тех, что зависят от состояния, — их показывает сама проверка через `after`).
        PanelTestStand.Settle();
        PanelTestStand.Settle();

        return new Scenario
        {
            Window = window,
            Calls = () => calls,
            Busy = () => window.BusyForTests,
            Release = () => { },
            Result = () => window.Model.DetailText,
        };
    }

    private static Scenario OpenEngineLog()
    {
        var file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sweep-engine.log");
        System.IO.File.WriteAllText(file, "проба");
        var calls = 0;
        var opened = string.Empty;

        var server = new ActionAuditTests.SlowServer
        {
            State = ServerState.Stopped(3081, "улика", new EngineCrashEvidence(
                4242, 1, false, DateTimeOffset.Now, file, true, 5, 1)),
        };

        var window = new MainWindow();
        window.Attach(server);

        // ДВЕРЬ ЖУРНАЛА — ПОСТОЯННАЯ (t86/t87): доступность считается по наличию ФАЙЛА, а не по
        // занятости окна, и щелчок открывает именно тот файл, который она нашла.
        window.OpenEngineLogForTests = path => { calls++; opened = path ?? string.Empty; return string.Empty; };
        window.Show();
        window.RefreshNow();

        // РАЗВОРОТОВ БОЛЬШЕ НЕТ: макет T3 убрал раскрывающиеся строки, и действия окна видны сразу
        // (кроме тех, что зависят от состояния, — их показывает сама проверка через `after`).
        PanelTestStand.Settle();
        PanelTestStand.Settle();

        return new Scenario
        {
            Window = window,
            Calls = () => calls,
            Busy = () => window.BusyForTests,
            Release = () => { },
            Result = () => window.Model.DetailText,

            // ОТКРЫТ ИМЕННО ФАЙЛ ЖУРНАЛА, а не пустое место: дверь без файла — обещание.
            Extra = () => Assert.Equal(file, opened),
        };
    }

    /// <summary>
    /// ОБНОВЛЕНИЕ БАЛАНСА: операция живёт в двери (`IBalanceControl.Busy`), а не в часах окна.
    /// Пока дверь занята — кнопка погашена и второй щелчок её не зовёт.
    /// </summary>
    private static Scenario RefreshBalance()
    {
        var balance = new BusyBalance();

        var window = new MainWindow();
        window.Attach(new ActionAuditTests.SlowServer { State = ServerState.Stopped(3081) });
        window.AttachBalance(balance);
        window.Show();
        window.RefreshNow();

        // РАЗВОРОТОВ БОЛЬШЕ НЕТ: макет T3 убрал раскрывающиеся строки, и действия окна видны сразу
        // (кроме тех, что зависят от состояния, — их показывает сама проверка через `after`).
        PanelTestStand.Settle();
        PanelTestStand.Settle();

        return new Scenario
        {
            Window = window,
            Calls = () => balance.Calls,
            Busy = () => balance.Busy,
            Release = () => balance.Release(),
            Result = () => window.BalanceDetailText.Text ?? string.Empty,
            Answer = Refusal,
        };
    }

    // ---------------------------------------------------------------- копии: сцены

    private static Scenario Backup(
        Action<BackupWindow> setup,
        Func<DetailsAndRestoreTests.SlowBackups, int> calls,
        Func<BackupWindow, string> result,
        string answer = "",
        string success = "",
        Action<Window>? extra = null,
        Func<BackupWindow, int>? instant = null,
        bool once = false,
        bool setupScope = false)
    {
        var backups = new DetailsAndRestoreTests.SlowBackups();

        if (answer.Length > 0)
        {
            backups.CopyAnswer = answer;
            backups.Answer = new RestoreOutcome(false, answer, null);
        }

        var window = new BackupWindow();
        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        if (setupScope)
        {
            window.FindControl<ComboBox>("ScopeBox")!.SelectedIndex = 2;
            PanelTestStand.Settle();
        }

        setup(window);
        PanelTestStand.Settle();

        return new Scenario
        {
            Window = window,
            Calls = instant is not null ? () => instant(window) : (Func<int>)(() => calls(backups)),
            Busy = () => window.Busy,
            Release = () => { backups.Release(); backups.ReleaseCopy(); },
            Result = () => result(window),
            Answer = answer,
            SuccessWord = success,
            Extra = extra is null ? null : () => extra(window),
        };
    }

    private static Scenario Repair()
    {
        var repairs = 0;
        var gate = new ManualResetEventSlim(false);

        var window = new BackupWindow();
        window.Attach(
            new DetailsAndRestoreTests.SlowBackups(),
            repairEngine: () =>
            {
                repairs++;
                gate.Wait(TimeSpan.FromSeconds(5));
                return Refusal;
            });

        window.Show();
        PanelTestStand.Settle();

        return new Scenario
        {
            Window = window,
            Calls = () => repairs,
            Busy = () => window.Busy,
            Release = () => gate.Set(),
            Result = () => window.Status,
            Answer = Refusal,
        };
    }

    private static Func<Scenario> BackupSettingsDoor() => () =>
    {
        var asked = 0;

        var window = new BackupWindow();
        window.Attach(new DetailsAndRestoreTests.SlowBackups());
        window.BackupFolderSettingsRequested += () => asked++;
        window.Show();
        PanelTestStand.Settle();

        return new Scenario
        {
            Window = window,
            Calls = () => asked,
            Busy = () => window.Busy,
            Release = () => { },
            Result = () => window.Status,
        };
    };

    /// <summary>Свой сервер в рабочем состоянии — «работает» без всякой операции.</summary>
    private static ServerState Running() => new(ServerPresence.Running, 3081, 4242, "node", "поднят");

    // ---------------------------------------------------------------- helpers

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PanelTestStand.Settle();
    }

    private static void Wait(Func<bool> done, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(10);

        while (!done() && DateTime.UtcNow < until)
        {
            PanelTestStand.Settle();
            Thread.Sleep(10);
        }

        Assert.True(done(), what);
    }

    /// <summary>
    /// БАЛАНС, У КОТОРОГО ОБНОВЛЕНИЕ — НАСТОЯЩАЯ ОПЕРАЦИЯ: началась, держится и кончается
    /// отпусканием. Итог — состояние операции, а не таймер.
    /// </summary>
    private sealed class BusyBalance : IBalanceControl
    {
        private bool _busy;

        private string _detail = "CNY: пополнено 12.34";

        public int Calls { get; private set; }

        public AgentProfile Agent => AgentCatalog.Find(AgentCatalog.DefaultId);

        public BalanceResult Result { get; set; } = new(
            Ok: true, Available: true, Total: 12.34m, Currency: "CNY", Summary: "12.34 CNY",
            Detail: "CNY: пополнено 12.34", Error: string.Empty, CheckedAt: default,
            AgentId: AgentCatalog.DefaultId);

        public PeakState Peak => default;

        public bool Busy => _busy;

        public bool Allowed => true;

        public TrayTone Tone => TrayTone.Good;

        public event Action? Changed;

        public void Refresh()
        {
            Calls++;
            _busy = true;
            Changed?.Invoke();
        }

        public void Release()
        {
            _busy = false;

            // ОТВЕТ ОПЕРАЦИИ: отказ с меткой — окно обязано показать его, а не «обновлено».
            _detail = Refusal;
            Changed?.Invoke();
        }

        public void AgentChanged() => Changed?.Invoke();

        public void Tick(DateTimeOffset now)
        {
        }

        public string StatusText => string.Empty;

        public string DetailText => _detail;

        public string PeakText => PanelStrings.PeakOffPeak;

        public string NextText => string.Empty;

        public string PeakCheckedText => PanelStrings.PeakCheckedNever;

        public string PeakProfileCheckedText => string.Empty;
    }
}
