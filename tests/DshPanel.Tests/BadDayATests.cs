using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using DshPanel.Isolation;
using DshPanel.Localization;
using DshPanel.Server;
using DshPanel.Shell;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// BAD-DAY A: ПАДЕНИЕ ДВИЖКА, ЗДОРОВЬЕ, ЖУРНАЛЫ (t5).
///
/// Проверяется то, что 19.11 стоило владельцу «плохого дня» (..\..\_team\bad-day\crash-19-11.md):
/// панель вставала намертво, причина падения не доходила до окна, «файла нет» не отличалось от
/// «файл пуст», здоровье сервера DSH не сверялось, журнал панели рос без предела.
///
/// Слова сверяются через <see cref="Loc"/> — тест не зависит от языка прогона.
/// </summary>
public class BadDayATests
{
    private static readonly DateTimeOffset At = new(2026, 11, 19, 0, 35, 39, TimeSpan.FromHours(3));

    // ---- DEF-057: три состояния кода выхода не сливаются -------------------------------

    [Fact]
    public void Код_выхода_три_состояния_не_сливаются()
    {
        var hasCode = ServerCrashText.CodeLine(new ServerCrash(42, 7, At, Array.Empty<string>()));
        var noCode = ServerCrashText.CodeLine(new ServerCrash(42, null, At, Array.Empty<string>()));
        var unknown = ServerCrashText.CodeLine(new ServerCrash(42, null, At, Array.Empty<string>(), CodeUnknown: true));

        Assert.Contains("7", hasCode, StringComparison.Ordinal);
        Assert.Equal(Loc.T("SrvEngineCrashNoCode"), noCode);
        Assert.Equal(Loc.T("SrvEngineCrashCodeUnknown"), unknown);
        Assert.NotEqual(noCode, unknown);
        Assert.DoesNotContain("0", noCode, StringComparison.Ordinal);
    }

    // ---- DEF-198: 403 называется вместо хвоста, и обе строки не печатаются разом ---------

    [Fact]
    public void Падение_403_называет_вход_а_не_хвост()
    {
        var tail = new[]
        {
            "[deepseek-account] request failed: GET /auth-api/v0/users/current status: 403, errorCode: 'network'",
        };

        var crash = new ServerCrash(42, 1, At, tail);
        var text = ServerCrashText.WindowText(crash);

        Assert.True(ServerCrashText.IsAuthRefused(tail));
        Assert.Contains(Head("SrvEngineAuthRefusedFormat"), text, StringComparison.Ordinal);
        Assert.DoesNotContain(Head("SrvEngineCrashTailFormat"), text, StringComparison.Ordinal);
        Assert.Contains(Head("SrvEngineCrashFormat"), text, StringComparison.Ordinal);
    }

    [Fact]
    public void Падение_без_403_называет_хвост()
    {
        var tail = new[] { "engine: fatal: account not confirmed" };
        var crash = new ServerCrash(42, 1, At, tail);

        Assert.False(ServerCrashText.IsAuthRefused(tail));
        Assert.Contains(Head("SrvEngineCrashTailFormat"), ServerCrashText.WindowText(crash), StringComparison.Ordinal);
    }

    [Fact]
    public void Падение_без_вывода_говорит_что_сервер_молчал()
    {
        var crash = new ServerCrash(42, 1, At, Array.Empty<string>());

        Assert.Contains(Loc.T("SrvEngineCrashSilent"), ServerCrashText.WindowText(crash), StringComparison.Ordinal);
    }

    // ---- A-5/S04: «файла нет» и «файл пуст» — разные ответы -----------------------------

    [Fact]
    public void Файла_нет_и_файл_пуст_разные_слова()
    {
        var missing = ServerCrashText.LogEvidence(42, fileExists: false, fileEmpty: false);
        var empty = ServerCrashText.LogEvidence(42, fileExists: true, fileEmpty: true);
        var present = ServerCrashText.LogEvidence(42, fileExists: true, fileEmpty: false);

        Assert.NotEqual(missing, empty);
        Assert.Contains(Head("SrvEngineLogUnwrittenFormat"), missing, StringComparison.Ordinal);
        Assert.Contains(Head("SrvEngineLogEmptyFormat"), empty, StringComparison.Ordinal);
        Assert.Contains(Head("SrvEngineCrashWhereNote"), present, StringComparison.Ordinal);
    }

    // ---- A-6 (BLOCKER 19.11): напечатал и умер — старт возвращается, улики на месте -------

    [Fact]
    public void Движок_напечатал_и_умер_старт_возвращается_и_хвост_в_файле()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — подставной движок нечем запустить");

        var root = TempRoots.For("bad-day-a-deadlock");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);
            var paths = AppPaths.Under(root);
            var script = WriteStub(root, "console.error('BAD-DAY-A-LINE: 403 users/current'); process.exit(1);");

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                locateEngine: () => new DshEngine(node!, script),
                requestedPort: () => FreePort.Find(),
                files: ServerStateFiles.Under(paths, _ => { }),
                allowParallelStart: true);

            var started = Stopwatch.StartNew();
            var state = controller.Start(TimeSpan.FromSeconds(20));
            started.Stop();

            Assert.False(state.IsRunning);
            Assert.True(started.Elapsed < TimeSpan.FromSeconds(5),
                $"порог A-6: Start вернулся за {started.Elapsed.TotalSeconds:F1} с (нужно ≤5)");

            // ЗАМОК ОТПУЩЕН: опрос состояния и кнопки снова работают.
            Assert.True(controller.TryRefresh(out _), "замок контроллера не отпущен — панель встала");

            // СТРОКА ДВИЖКА ДОШЛА и до памяти, и до файла.
            Assert.Contains(controller.EngineTail(), line => line.Contains("BAD-DAY-A-LINE", StringComparison.Ordinal));

            var file = WaitForEngineLog(paths.StateDir, "BAD-DAY-A-LINE", TimeSpan.FromSeconds(15));
            Assert.Contains("BAD-DAY-A-LINE", File.ReadAllText(file), StringComparison.Ordinal);

            // F7: УЛИКА О ФАЙЛЕ — В ЖУРНАЛЕ ПАНЕЛИ (размер и число строк).
            Assert.Contains(logged, line => line.Contains(Head("SrvEngineLogSizeFormat"), StringComparison.Ordinal));
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// F7 (DEF-213): `--server-selftest` пишет собственный журнал панели `panel.log` под корнем
    /// прогона. Прежде улика «панель написала в журнал» на артефакте была только у
    /// `--isolation-selftest`. Здесь — та же дверь и та же маска, что у панели; настоящий сервер
    /// не поднимается (подставная дверь движка), достаточен честный код 2 и начало журнала.
    /// </summary>
    [Fact]
    public void Самотест_сервера_пишет_panel_log_под_корнем_прогона()
    {
        var root = TempRoots.For("bad-day-a-selftest-log");

        try
        {
            Directory.CreateDirectory(root);
            var context = RunContext.Create(RunRequest.Parse(new[] { "--run-root", root }, _ => null));

            var code = ServerSelfTest.Run(TimeSpan.FromSeconds(1), context, () => null);

            Assert.Equal(2, code); // движка нет — «неприменимо», а не «панель сломана»

            var log = context.Paths.LogFile;
            var rootWithSeparator = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
            Assert.StartsWith(rootWithSeparator, Path.GetFullPath(log), StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(log), "panel.log под корнем прогона не создан");
            Assert.Contains("самотест сервера", File.ReadAllText(log), StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- A-9/S01: повреждённый сервер назван числом и первым пакетом --------------------

    [Fact]
    public void Повреждённый_сервер_назван_числом_и_первым_пакетом()
    {
        var root = TempRoots.For("bad-day-a-health");

        try
        {
            var paths = AppPaths.Under(root);
            Directory.CreateDirectory(paths.StateDir);
            RecordVersion(paths.EngineStateFile, "0.2.1-rc.2");

            var report = EngineHealth.Check(paths.EngineDir, paths.StateDir);

            Assert.True(report.Checked);
            Assert.True(report.Broken);
            Assert.True(report.Missing > 0);
            Assert.False(string.IsNullOrWhiteSpace(report.FirstMissing));

            // F-605, k6=B: ЭТО ПУСТОЕ ДЕРЕВО (каталог свой, а файлов нет) — 0 из N. Отвечать именем
            // пакета значило бы выдумать улику: пакета нет не потому, что он «другой версии», а потому,
            // что по этому пути нет ни одного нужного файла. Слова — честные, числа — на месте.
            Assert.True(report.TreeAbsent);
            Assert.Contains("проверенного дерева по этому пути нет", report.BrokenText, StringComparison.Ordinal);
            Assert.Contains(report.Compared.ToString(System.Globalization.CultureInfo.InvariantCulture), report.BrokenText, StringComparison.Ordinal);
            Assert.DoesNotContain(report.FirstMissing, report.BrokenText, StringComparison.Ordinal);

            // Числа сверки журнал называет всегда — по ним и видно «0 из N».
            Assert.Contains(report.Numbers, report.LogText, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    [Fact]
    public void Сверять_не_с_чем_это_не_повреждён()
    {
        var root = TempRoots.For("bad-day-a-unchecked");

        try
        {
            var paths = AppPaths.Under(root);
            var report = EngineHealth.Check(paths.EngineDir, paths.StateDir);

            Assert.False(report.Checked);
            Assert.False(report.Broken);
            Assert.False(EngineHealth.IsUnhealthy);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- A-10: старт на повреждённом сервере отказывает словами и не поднимает ----------

    [Fact]
    public void Старт_на_повреждённом_сервере_отказывает_до_запуска()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — подставной движок нечем запустить");

        var root = TempRoots.For("bad-day-a-refuse");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);
            var paths = AppPaths.Under(root);
            Directory.CreateDirectory(paths.StateDir);
            RecordVersion(paths.EngineStateFile, "0.2.1-rc.2");

            var script = WriteStub(root, "process.exit(0);");
            var expected = EngineHealth.Check(paths.EngineDir, paths.StateDir);

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                locateEngine: () => new DshEngine(node!, script),
                requestedPort: () => FreePort.Find(),
                files: ServerStateFiles.Under(paths, _ => { }),
                allowParallelStart: true,
                ownEngineDir: () => paths.EngineDir);

            var state = controller.Start(TimeSpan.FromSeconds(20));

            Assert.False(state.IsRunning);
            Assert.Equal(expected.BrokenText, state.Detail);
            Assert.Contains(logged, line => line.Contains(expected.Numbers, StringComparison.Ordinal));
            Assert.Empty(Directory.Exists(paths.StateDir)
                ? Directory.GetFiles(paths.StateDir, "engine-*.log")
                : Array.Empty<string>());
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- A-5/S15: обновление на нездоровом сервере не начинается -----------------------

    [Fact]
    public void Обновление_на_нездоровом_сервере_не_начинается()
    {
        var service = new EngineUpdateService(
            new EngineUpdateSectionDoors(
                () => EngineHints.Empty,
                () => "0.2.1-rc.2",
                () => 0,
                EngineUpdateDoors.None)
            {
                ReadUnhealthy = () => true,
            });

        var answer = service.Run(freshWanted: false);

        Assert.Equal(Loc.T("EngineUpdateUnhealthyNote"), answer);
    }

    // ---- A-4/S17: журнал панели ротируется по названному пределу ------------------------

    [Fact]
    public void Журнал_панели_ротируется_по_пределу()
    {
        var root = TempRoots.For("bad-day-a-panellog");

        try
        {
            Directory.CreateDirectory(root);
            var path = Path.Combine(root, "panel.log");
            File.WriteAllBytes(path, new byte[PanelLog.MaxBytes]);

            PanelLog.Rotate(path);

            Assert.False(File.Exists(path));
            Assert.True(File.Exists(PanelLog.Numbered(path, 1)));
            Assert.Equal(PanelLog.MaxBytes, new FileInfo(PanelLog.Numbered(path, 1)).Length);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- A-9/S01: дверь ремонта той же версии ------------------------------------------

    [Fact]
    public void Дверь_ремонта_ставит_ту_же_версию_и_называет_её()
    {
        var calls = 0;

        var service = new EngineUpdateService(
            new EngineUpdateSectionDoors(
                () => EngineHints.Empty,
                () => "0.2.1-rc.2",
                () => 0,
                EngineUpdateDoors.None)
            {
                RepairEngine = () =>
                {
                    calls++;
                    return new EngineInstallResult(
                        EngineInstallOutcome.Installed, "0.2.1-rc.2", string.Empty, string.Empty, string.Empty, null);
                },
            });

        var answer = service.Repair();

        Assert.Equal(1, calls);
        Assert.Contains("0.2.1-rc.2", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Дверь_ремонта_без_записи_говорит_что_чинить_нечем()
    {
        var service = new EngineUpdateService(
            new EngineUpdateSectionDoors(
                () => EngineHints.Empty,
                () => "0.2.1-rc.2",
                () => 0,
                EngineUpdateDoors.None));

        Assert.Equal(Loc.T("SrvEngineUncheckableNote"), service.Repair());
    }

    // ---- F1: падение отвечавшего движка видно на СЛЕДУЮЩЕМ Refresh --------------------

    [Fact]
    public void После_падения_отвечавшего_движка_следующий_Refresh_держит_код_и_причину()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — подставной движок нечем запустить");

        var root = TempRoots.For("bad-day-a-sticky-crash");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);
            var paths = AppPaths.Under(root);
            var script = WriteStub(root,
                // ДВИЖОК ЖИВЁТ ДО СИГНАЛА ПРОВЕРКИ, А НЕ 1,2 С (DEF-350): под нагрузкой CI
                // таймер обвала успевал убить его раньше первого пробного ответа Start.
                "const http=require('node:http');const fs=require('node:fs');const path=require('node:path');"
                + "const i=process.argv.indexOf('--port');const port=parseInt(process.argv[i+1],10);"
                + "const flag=path.join(__dirname,'bad-day-a-crash.flag');"
                + "const s=http.createServer((q,r)=>{r.writeHead(401,{'Content-Type':'text/html'});"
                + "r.end('<html>dsh web authentication required</html>');});"
                + "s.listen(port,'127.0.0.1',()=>{const t=setInterval(()=>{if(fs.existsSync(flag)){clearInterval(t);"
                + "console.error('LIVE-TAIL: 403 /auth-api/v0/users/current');process.exit(1);}},50);});");

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                locateEngine: () => new DshEngine(node!, script),
                requestedPort: () => FreePort.Find(),
                files: ServerStateFiles.Under(paths, _ => { }),
                allowParallelStart: true);

            var started = Started(controller);
            Assert.True(started.IsRunning, "подставной движок не ответил — проверять нечего");

            // ТЕПЕРЬ ОБВАЛ — ПО СИГНАЛУ ПРОВЕРКИ: движок уже ответил, гонки старта нет.
            File.WriteAllText(Path.Combine(root, "bad-day-a-crash.flag"), "1");

            var deadline = DateTime.UtcNow.AddSeconds(20);
            var state = started;

            while (DateTime.UtcNow < deadline)
            {
                state = controller.Refresh();

                if (state.Detail.Contains(Head("SrvEngineCrashFormat"), StringComparison.Ordinal)) break;

                System.Threading.Thread.Sleep(200);
            }

            Assert.Contains(Head("SrvEngineCrashFormat"), state.Detail, StringComparison.Ordinal);
            Assert.Contains(Head("SrvEngineAuthRefusedFormat"), state.Detail, StringComparison.Ordinal);
            Assert.DoesNotContain(Head("SrvPortFreeFormat"), state.Detail, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- F2: stdout не теряется ---------------------------------------------------------

    [Fact]
    public void Stdout_попадает_в_журнал_с_пометкой_потока()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — подставной движок нечем запустить");

        var root = TempRoots.For("bad-day-a-stdout");

        try
        {
            Directory.CreateDirectory(root);
            var paths = AppPaths.Under(root);
            var script = WriteStub(root, "console.log('OUT-MARK: сказано в stdout'); process.exit(1);");

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                _ => { },
                mayOccupyOwnerPort: false,
                locateEngine: () => new DshEngine(node!, script),
                requestedPort: () => FreePort.Find(),
                files: ServerStateFiles.Under(paths, _ => { }),
                allowParallelStart: true);

            controller.Start(TimeSpan.FromSeconds(30));

            // ФАЙЛ И СТРОКА ЖДУТСЯ ДО 20 С (DEF-351): под нагрузкой CI процесс успевает
            // написать вывод уже после возврата Start; мгновенный GetFiles ловил пустоту.
            var file = WaitForEngineLog(paths.StateDir, "OUT-MARK", TimeSpan.FromSeconds(20));
            Assert.Contains("out| OUT-MARK", File.ReadAllText(file), StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- F4: три ответа «почему файла нет» ---------------------------------------------

    [Fact]
    public void Три_ответа_о_файле_различаются()
    {
        var other = ServerCrashText.WindowNote(42, EngineLogAbsence.NotStartedByPanel, false, false, string.Empty);
        var noState = ServerCrashText.WindowNote(42, EngineLogAbsence.StateUnavailable, false, false, string.Empty);
        var failed = ServerCrashText.WindowNote(42, EngineLogAbsence.WriteFailed, false, false, string.Empty);
        var present = ServerCrashText.WindowNote(42, EngineLogAbsence.None, true, false, "~\\state\\engine-42.log");

        Assert.NotEqual(other, noState);
        Assert.NotEqual(noState, failed);
        Assert.DoesNotContain(Head("SrvEngineCrashWhereNote"), other, StringComparison.Ordinal);
        Assert.DoesNotContain(Head("SrvEngineCrashWhereNote"), noState, StringComparison.Ordinal);
        Assert.DoesNotContain(Head("SrvEngineCrashWhereNote"), failed, StringComparison.Ordinal);
        Assert.Contains(Head("SrvEngineCrashWhereNote"), present, StringComparison.Ordinal);
        Assert.Contains("~\\state\\engine-42.log", present, StringComparison.Ordinal);
    }

    // ---- F5: путь журнала на старте -----------------------------------------------------

    [Fact]
    public void Старт_пишет_путь_журнала_в_маске()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — подставной движок нечем запустить");

        var root = TempRoots.For("bad-day-a-log-start");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);
            var paths = AppPaths.Under(root);
            var script = WriteStub(root, "process.exit(1);");

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                locateEngine: () => new DshEngine(node!, script),
                requestedPort: () => FreePort.Find(),
                files: ServerStateFiles.Under(paths, _ => { }),
                allowParallelStart: true);

            controller.Start(TimeSpan.FromSeconds(20));

            Assert.Contains(logged, line =>
                line.Contains(Head("SrvEngineLogStartedFormat"), StringComparison.Ordinal)
                && line.Contains("engine-", StringComparison.Ordinal)
                && line.Contains(".log", StringComparison.Ordinal));
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- F6: отказ старта липкий --------------------------------------------------------

    [Fact]
    public void Отказ_старта_липкий_до_новой_попытки()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — подставной движок нечем запустить");

        var root = TempRoots.For("bad-day-a-sticky-refusal");

        try
        {
            Directory.CreateDirectory(root);
            var paths = AppPaths.Under(root);
            Directory.CreateDirectory(paths.StateDir);
            RecordVersion(paths.EngineStateFile, "0.2.1-rc.2");

            var script = WriteStub(root, "process.exit(0);");
            var expected = EngineHealth.Check(paths.EngineDir, paths.StateDir);

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                _ => { },
                mayOccupyOwnerPort: false,
                locateEngine: () => new DshEngine(node!, script),
                requestedPort: () => FreePort.Find(),
                files: ServerStateFiles.Under(paths, _ => { }),
                allowParallelStart: true,
                ownEngineDir: () => paths.EngineDir);

            Assert.Equal(expected.BrokenText, controller.Start(TimeSpan.FromSeconds(10)).Detail);
            Assert.Equal(expected.BrokenText, controller.Refresh().Detail);
            Assert.Equal(expected.BrokenText, controller.Refresh().Detail);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- A-4/S16: отказ журнала — строкой в окне ----------------------------------------

    [AvaloniaFact]
    public void Отказ_журнала_панели_виден_строкой_в_окне()
    {
        const string words = "журнал панели не пишется: проверка";
        PanelLog.NoteFailureForTests(words);

        try
        {
            var window = PanelTestStand.MainWith(new PanelTestStand.StubServer(ServerState.Stopped(0)));

            try
            {
                var line = window.FindControl<Avalonia.Controls.TextBlock>("PanelLogFailureText");

                Assert.NotNull(line);
                Assert.True(line!.IsVisible, "отказ журнала есть, а строки в окне нет");
                Assert.Equal(words, line.Text);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            PanelLog.NoteFailureForTests(null);
        }
    }

    // ---- helpers ------------------------------------------------------------------------
    /// <summary>Начало строки словаря без подстановки — тест не зависит от подставленного числа.</summary>
    private static string Head(string key) => Loc.T(key).Split("{0}")[0].Trim();

    /// <summary>
    /// ДОЖДАТЬСЯ ОТВЕТИВШЕГО ПОДСТАВНОГО ДВИЖКА (DEF-350, образец DEF-339 Started wait).
    /// Мгновенный <c>Start().IsRunning</c> под параллельной нагрузкой CI ловил гонку старта; теперь
    /// ждём наблюдаемое «работает» до 30 с, повторяя ТОЛЬКО незапуск (уже поднятый процесс второй
    /// сервер не плодит: <c>StartCore</c> возвращает <c>Refresh</c>, если процесс жив).
    /// Утверждения проверки не ослаблены: без работающего движка проверять нечего.
    /// </summary>
    private static ServerState Started(ServerController controller)
    {
        var until = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var left = until - DateTime.UtcNow;
            if (left <= TimeSpan.Zero) return controller.Refresh();

            var started = controller.Start(left < TimeSpan.FromSeconds(10) ? left : TimeSpan.FromSeconds(10));
            if (started.IsRunning) return started;
            if (DateTime.UtcNow >= until) return started;

            System.Threading.Thread.Sleep(50);
        }
    }


    /// <summary>
    /// ДОЖДАТЬСЯ ФАЙЛА ВЫВОДА ДВИЖКА С НУЖНОЙ СТРОКОЙ (DEF-351, образец DEF-339/t28):
    /// под нагрузкой CI процесс пишет вывод уже после возврата Start, и мгновенный
    /// <c>GetFiles</c> видел пустоту. Ждём наблюдаемый факт «файл есть и строка в нём есть».
    /// Утверждения о содержимом остаются на месте.
    /// </summary>
    private static string WaitForEngineLog(string stateDir, string mustContain, TimeSpan limit)
    {
        var deadline = DateTime.UtcNow + limit;

        while (DateTime.UtcNow < deadline)
        {
            var files = Directory.Exists(stateDir)
                ? Directory.GetFiles(stateDir, "engine-*.log", SearchOption.TopDirectoryOnly)
                : Array.Empty<string>();

            foreach (var file in files)
            {
                try
                {
                    if (File.ReadAllText(file).Contains(mustContain, StringComparison.Ordinal)) return file;
                }
                catch (IOException)
                {
                    // Файл ещё пишется — следующий круг.
                }
            }

            System.Threading.Thread.Sleep(50);
        }

        Assert.Fail($"файл вывода движка не появился или не содержит «{mustContain}» за отведённое время");
        return string.Empty;
    }


    private static string WriteStub(string root, string body)
    {
        var script = Path.Combine(root, "bad-day-a-stub.js");
        File.WriteAllText(script, body);
        return script;
    }

    private static void RecordVersion(string path, string version)
    {
        var record = new EngineInstallRecord(version, string.Empty, string.Empty, string.Empty, NodeOurs: false);
        Assert.True(record.Write(path, out var why), why);
    }
}
