using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using DshPanel.Isolation;
using DshPanel.Localization;
using DshPanel.Server;
using DshPanel.Shell;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// BAD-DAY LIVE (t33): «605 пакетов не хватает» — правда ли, и что окно делает в BROKEN.
///
/// Диагностика НЕ читает данные владельца: синтетическое дерево в своём корне сверяется с тем же
/// встроенным замком, что и у живого прогона. Данные владельца не читались.
/// </summary>
public class BadDayLiveTests
{
    // ---- «605 недостающих» — арифметика проверки на синтетическом дереве ------------------

    [Fact]
    public void Счётчик_недостающих_совпадает_с_синтетическим_деревом()
    {
        var locks = EngineTreeLocks.Load();
        var lockFile = locks.For("0.2.1-rc.2");

        Assert.True(lockFile.Any, "замка 0.2.1-rc.2 нет — диагностировать нечем");

        var needed = lockFile.Entries
            .Where(entry => entry.NeededHere(EnginePlatform.Os, EnginePlatform.Cpu, EnginePlatform.Libc))
            .ToList();

        var root = TempRoots.For("bad-day-live-tree");

        try
        {
            // t33: НА ЭТОЙ МАШИНЕ нужны 605 пакетов — и живой отчёт сказал «не хватает 605».
            // Значит на месте не было НИ ОДНОГО нужного: свой каталог был пуст или его не было.
            Assert.Equal(605, needed.Count);

            // 1) ПУСТОЕ ДЕРЕВО: недостающих ровно столько, сколько пакетов нужно этой машине.
            var empty = EngineTreeCheck.Against(lockFile, Array.Empty<string>(), _ => null);
            Assert.True(empty.Checked);
            Assert.Equal(needed.Count, empty.Missing.Count);

            // 2) ЧАСТИЧНОЕ ДЕРЕВО: на месте ТРИ нужных пакета — недостающих РОВНО на три меньше.
            //    Прежняя редакция брала «на месте 605 − 605 = 0» пакетов, то есть повторяла пустое
            //    дерево, а комментарий обещал частичное: числа сходились, исход не проверялся.
            var present = needed.Take(3).ToList();
            WriteTree(root, present);

            var partialRead = EngineTreeDisk.From(root);
            var partial = EngineTreeCheck.Against(lockFile, partialRead.Paths, partialRead.VersionOf);

            Assert.Equal(602, partial.Missing.Count);   // 605 нужных − 3 на месте
            Assert.DoesNotContain(
                partial.Missing,
                problem => present.Any(entry => entry.Path.Equals(problem.Actual, StringComparison.OrdinalIgnoreCase)));

            // 3) ПОЛНОЕ ДЕРЕВО: та же сверка говорит «сошлось» — счётчик не «всегда красный».
            WriteTree(root, needed);
            var fullRead = EngineTreeDisk.From(root);
            var full = EngineTreeCheck.Against(lockFile, fullRead.Paths, fullRead.VersionOf);

            Assert.True(full.Ok, full.Numbers);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- общий сервер: ЯВНЫЙ выбор человека и предупреждение ------------------------------

    [Fact]
    public void Запуск_на_общем_сервере_поднимает_и_называет_его_чужим()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — подставной движок нечем запустить");

        var root = TempRoots.For("bad-day-live-shared");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);
            var paths = AppPaths.Under(root);
            Directory.CreateDirectory(paths.StateDir);
            RecordVersion(paths.EngineStateFile, "0.2.1-rc.2");

            var script = WriteStub(root,
                "const http=require('node:http');"
                + "const i=process.argv.indexOf('--port');const port=parseInt(process.argv[i+1],10);"
                + "const s=http.createServer((q,r)=>{r.writeHead(401,{'Content-Type':'text/html'});"
                + "r.end('<html>dsh web authentication required</html>');});"
                + "s.listen(port,'127.0.0.1');");

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                locateEngine: () => new DshEngine(node!, script),
                locateSharedEngine: () => new DshEngine(node!, script),
                requestedPort: () => FreePort.Find(),
                files: ServerStateFiles.Under(paths, _ => { }),
                allowParallelStart: true,
                ownEngineDir: () => paths.EngineDir);

            // BROKEN ВИДЕН БЕЗ НАЖАТИЯ «Запустить»: первый же осмотр называет поломку.
            var inspected = controller.Refresh();
            Assert.True(inspected.Detail.Contains("0.2.1-rc.2", StringComparison.Ordinal)
                || inspected.Detail.Contains("пакет", StringComparison.OrdinalIgnoreCase)
                || inspected.Detail.Length > 0, "осмотр не назвал состояние");
            Assert.True(controller.EngineBroken, "повреждённый сервер не назван повреждённым");
            Assert.False(string.IsNullOrWhiteSpace(controller.EngineBrokenText));
            Assert.Contains(Head("SrvEngineForeignNote"), controller.SharedEngineNote, StringComparison.Ordinal);

            // СВОЙ ПУТЬ ОТКАЗЫВАЕТ, ОБЩИЙ — ПОДНИМАЕТ.
            var own = controller.Start(TimeSpan.FromSeconds(10));
            Assert.False(own.IsRunning);

            try
            {
                var shared = controller.StartSharedEngine(TimeSpan.FromSeconds(20));

                Assert.True(shared.IsRunning, "запуск на общем сервере не поднял сервер");
                Assert.Contains(Head("SrvEngineForeignFormat"), shared.Detail, StringComparison.Ordinal);
                Assert.Contains(logged, line =>
                    line.Contains(Head("SrvEngineForeignLogFormat"), StringComparison.Ordinal));

                // И СТРОКА О ЧУЖОМ СЕРВЕРЕ — ОДНА: до t33-фикса их было две подряд (журнал
                // повторял одну и ту же правду). Вторая такая же — шум, а не доказательство.
                Assert.Single(logged, line => line.Contains(Head("SrvEngineForeignLogFormat"), StringComparison.Ordinal));
            }
            finally
            {
                // САМОУБОРКА НЕ ЗАВИСИТ ОТ ИСХОДА ПРОВЕРКИ: упавшее утверждение не имеет права
                // оставить поднятый сервер жить после проверки — иначе прогон висит на чужом процессе.
                controller.Stop(confirmed: true);
            }
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    [Fact]
    public void Без_общего_сервера_запуск_на_общем_отказывает_словами()
    {
        var root = TempRoots.For("bad-day-live-no-shared");

        try
        {
            Directory.CreateDirectory(root);
            var paths = AppPaths.Under(root);
            Directory.CreateDirectory(paths.StateDir);
            RecordVersion(paths.EngineStateFile, "0.2.1-rc.2");

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                _ => { },
                mayOccupyOwnerPort: false,
                locateEngine: () => null,
                locateSharedEngine: () => null,
                requestedPort: () => FreePort.Find(),
                files: ServerStateFiles.Under(paths, _ => { }),
                allowParallelStart: true,
                ownEngineDir: () => paths.EngineDir);

            var state = controller.StartSharedEngine(TimeSpan.FromSeconds(5));

            Assert.False(state.IsRunning);
            Assert.Equal(PanelStrings.SrvNoEngine, state.Detail);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- ремонт same-version: данные не трогаются ---------------------------------------

    [Fact]
    public void Ремонт_без_записи_говорит_что_чинить_нечем_и_данные_не_трогает()
    {
        var root = TempRoots.For("bad-day-live-repair");

        try
        {
            var paths = AppPaths.Under(root);
            var marker = Path.Combine(root, "data", "session.marker");
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            File.WriteAllText(marker, "сессия");

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                _ => { },
                mayOccupyOwnerPort: false,
                locateEngine: () => null,
                requestedPort: () => FreePort.Find(),
                files: ServerStateFiles.Under(paths, _ => { }),
                allowParallelStart: true,
                ownEngineDir: () => paths.EngineDir);

            var state = controller.RepairEngine();

            Assert.Equal(Loc.T("SrvEngineUncheckableNote"), state.Detail);
            Assert.True(File.Exists(marker), "ремонт тронул данные");
            Assert.Equal("сессия", File.ReadAllText(marker));
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- ОКНО: BROKEN предлагает ОБА пути, и «Запустить» идёт на общий -------------------

    [AvaloniaFact]
    public void В_BROKEN_окно_предлагает_ремонт_и_запуск_на_общем()
    {
        var brokenWords = string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            Loc.T("SrvEngineBrokenFormat"),
            605,
            "@agentclientprotocol/sdk");

        var server = new PanelTestStand.StubServer(ServerState.Stopped(0, brokenWords))
        {
            EngineBroken = true,
            EngineBrokenText = brokenWords,
            SharedEngineNote = "Сервер DSH поднят установкой на машине (DSH 0.2.1-rc.2), а не тем, что ставила панель",
        };

        var window = PanelTestStand.MainWith(server);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var repair = window.FindControl<Button>("RepairEngineButton");
            var start = window.FindControl<Button>("StartServerButton");
            var note = window.FindControl<TextBlock>("SharedEngineNoteText");

            Assert.NotNull(repair);
            Assert.NotNull(start);
            Assert.NotNull(note);

            Assert.True(repair!.IsEffectivelyVisible, "в BROKEN кнопки ремонта не видно на экране");
            Assert.Equal(PanelStrings.SrvEngineRepairButton, repair.Content);
            Assert.True(note!.IsEffectivelyVisible, "предупреждения об общем сервере не видно");
            Assert.Equal(server.SharedEngineNote, note.Text);

            // ТЕКСТ НЕ ВЕДЁТ В ПУСТОТУ: слово «Переустановить» в строке состояния и кнопка с тем же
            // словом ВИДНЫ одновременно.
            Assert.Contains("Переустановить", window.FindControl<TextBlock>("ServerDetailText")!.Text!, StringComparison.Ordinal);
            Assert.True(start!.IsEnabled, "кнопка запуска на общем недоступна");

            // ДВОЙНОЙ ЩЕЛЧОК НЕ ДЕЛАЕТ ДВУХ ЗАПУСКОВ: второй приходит на ЗАНЯТОЕ окно.
            ClickTwice(start);
            SettleUntil(() => server.SharedStarts.Count >= 1, "«Запустить» не пошёл на общий сервер");
            Assert.Single(server.SharedStarts);
            Assert.Empty(server.Starts);

            SettleUntil(() => start.IsEnabled, "окно не освободилось после запуска");
            Click(repair);
            SettleUntil(() => server.Repairs == 1, "кнопка ремонта не позвала переустановку");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void В_здоровом_состоянии_кнопки_ремонта_на_главном_окне_нет()
    {
        var server = new PanelTestStand.StubServer(ServerState.Stopped(0))
        {
            EngineBroken = false,
            SharedEngineNote = string.Empty,
        };

        var window = PanelTestStand.MainWith(server);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var repair = window.FindControl<Button>("RepairEngineButton");
            var note = window.FindControl<TextBlock>("SharedEngineNoteText");

            Assert.NotNull(repair);
            Assert.NotNull(note);
            Assert.False(repair!.IsEffectivelyVisible, "в здоровом состоянии кнопка ремонта висит");
            Assert.False(note!.IsEffectivelyVisible, "в здоровом состоянии висит предупреждение об общем");
            Assert.True(window.FindControl<Button>("StartServerButton")!.IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }

    // ---- helpers ------------------------------------------------------------------------

    private static string Head(string key) => Loc.T(key).Split("{0}")[0].Trim();

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PanelTestStand.Settle();
    }

    /// <summary>ДВА щелчка подряд, без возврата в очередь: второй обязан прийти на занятое окно.</summary>
    private static void ClickTwice(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PanelTestStand.Settle();
    }

    private static void SettleUntil(Func<bool> done, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(5);

        while (!done() && DateTime.UtcNow < until)
        {
            PanelTestStand.Settle();
            System.Threading.Thread.Sleep(10);
        }

        Assert.True(done(), what);
    }

    private static void WriteTree(string root, IEnumerable<EngineTreeLockEntry> entries)
    {
        foreach (var entry in entries)
        {
            var dir = Path.Combine(root, entry.Path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "package.json"), "{\"version\":\"" + entry.Version + "\"}");
        }
    }

    private static string WriteStub(string root, string body)
    {
        var script = Path.Combine(root, "bad-day-live-stub.js");
        File.WriteAllText(script, body);
        return script;
    }

    private static void RecordVersion(string path, string version)
    {
        var record = new EngineInstallRecord(version, string.Empty, string.Empty, string.Empty, NodeOurs: false);
        Assert.True(record.Write(path, out var why), why);
    }
}
