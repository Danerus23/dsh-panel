using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using DshPanel.Isolation;
using DshPanel.Shell;
using DshPanel.Server;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ХОСТ ВЫВОДА ДВИЖКА (t32, круг 13) — «сервер падает сам без причины».
///
/// **Причина, которую эти проверки стерегут.** Панель запускала движок с перенаправленными
/// stdout/stderr, и это были ТРУБЫ, привязанные к процессу панели. 29.11.2026 владелец запустил
/// новую сборку панели: прежний процесс завершился (сервер при этом НЕ гасится), труба умерла,
/// движок на следующей записи получил broken pipe и вышел кодом 1 — без возможности сказать
/// причину. В `panel.log` это `srv.exit.self ... tail=0`, последняя строка файла — за 13 минут
/// до смерти.
///
/// **Что доказывается.** Файл пишет ХОСТ (<see cref="EngineHostScript"/>), а не панель; после
/// закрытия читающего конца (панель умерла) движок продолжает писать; формат строки прежний
/// (`дата время.мс out| …`); токен входа в файл не попадает; ротация по размеру живёт; код выхода
/// движка доходит до панели, а хвост при падении читается ИЗ ФАЙЛА.
///
/// ⚠️ Красная линия: настоящий сервер на 3080 не поднимается — только подставные сценарии Node
/// в изолированном корне (<see cref="TempRoots"/>). Нет Node — проверка честно пропускается.
/// </summary>
public class EngineHostTests
{
    private static readonly DateTimeOffset At =
        new(2026, 11, 29, 23, 0, 0, TimeSpan.FromHours(3));

    private static string Dir(string family)
    {
        var dir = TempRoots.For(family);
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Запустить хост напрямую (как его запускает панель) на подставном «движке».</summary>
    private static Process StartHost(string state, string node, string engineScript, int port,
        long maxBytes, int maxFiles, bool redirect)
    {
        Assert.True(EngineHostScript.Ensure(state), "сценарий хоста не записался — проверять нечего");

        var start = new ProcessStartInfo(node)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = redirect,
            RedirectStandardError = redirect,
        };

        start.ArgumentList.Add(EngineHostScript.PathFor(state));
        start.ArgumentList.Add(state);
        start.ArgumentList.Add(node);
        start.ArgumentList.Add(engineScript);
        start.ArgumentList.Add(port.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add(maxBytes.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add(maxFiles.ToString(CultureInfo.InvariantCulture));

        var process = new Process { StartInfo = start };
        Assert.True(process.Start(), "хост не запустился");


        return process;
    }

    /// <summary>Подождать, пока файл вывода появится и в нём будет хоть одна строка.</summary>
    private static string WaitForLog(string state, TimeSpan limit)
    {
        var deadline = DateTime.UtcNow + limit;

        while (DateTime.UtcNow < deadline)
        {
            var files = Directory.Exists(state)
                ? Directory.GetFiles(state, EngineStderrLog.NamePrefix + "*.log", SearchOption.TopDirectoryOnly)
                : Array.Empty<string>();

            if (files.Length > 0 && new FileInfo(files[0]).Length > 0) return files[0];

            Thread.Sleep(50);
        }

        Assert.Fail("файл вывода движка не появился за отведённое время");
        return string.Empty;
    }

    /// <summary>Убить дерево процесса, не роняя проверку: уборка — не предмет проверки.</summary>
    private static void Kill(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
        catch
        {
            // Процесса уже нет — цель достигнута.
        }
    }

    // ---------------------------------------------------------------- формат файла

    /// <summary>
    /// ФОРМАТ ПРЕЖНИЙ, ХОТЯ ПИШЕТ ХОСТ: первая строка файла — <c>дата время.мс out| строка</c>,
    /// вторая — <c>err|</c>. Метка потока нужна, потому что оба потока идут в ОДИН файл; дата —
    /// потому что файл переживает полночь и перезапуск панели (DEF-243).
    ///
    /// **И токен входа в файл не попадает:** его вырезает хост до записи — файл уезжает в копию
    /// и в отчёт (красная линия 7). Панель при этом видит СЫРУЮ строку и ловит ссылку входа.
    /// </summary>
    [Fact]
    public void Файл_движка_пишется_хостом_с_датой_и_без_токена()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — хост вывода нечем запустить");

        var state = Dir("engine-host-format");

        try
        {
            var stub = Path.Combine(state, "stub.js");
            File.WriteAllText(stub,
                "console.log('вход: http://127.0.0.1:3080/?token=SECRET123');\n"
                + "console.error('err-line: движок сказал');\n");

            using var host = StartHost(state, node!, stub, 46101,
                EngineStderrLog.MaxFileBytes, EngineStderrLog.MaxFiles, redirect: false);

            Assert.True(host.WaitForExit(20_000), "хост не дождался движка");

            var file = WaitForLog(state, TimeSpan.FromSeconds(30));
            var text = File.ReadAllText(file);

            Assert.Matches(
                new System.Text.RegularExpressions.Regex(
                    @"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} out\| "),
                text.Split('\n')[0]);

            Assert.Contains("token=***", text, StringComparison.Ordinal);
            Assert.DoesNotContain("SECRET123", text, StringComparison.Ordinal);
            Assert.Contains("err| err-line: движок сказал", text, StringComparison.Ordinal);

            // ФАЙЛ НАЗВАН НОМЕРОМ ДВИЖКА: по нему его читают запись о падении и дверь «открыть журнал».
            Assert.Matches(new System.Text.RegularExpressions.Regex(@"^engine-\d+\.log$"),
                Path.GetFileName(file));
        }
        finally
        {
            TempRoots.Remove(state);
        }
    }

    /// <summary>
    /// РОТАЦИЯ ПО РАЗМЕРУ ЖИВА И У ХОСТА: <c>maxBytes</c> на файл, <c>maxFiles</c> файлов на запуск,
    /// дальше в файл не пишется. Иначе «вывод в файл вместо трубы» стал бы файлом без предела (t9).
    /// </summary>
    [Fact]
    public void Файл_дорастает_до_предела_и_вывод_уходит_в_следующий()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — хост вывода нечем запустить");

        var state = Dir("engine-host-rotation");

        try
        {
            var stub = Path.Combine(state, "stub.js");
            File.WriteAllText(stub,
                "for (let i = 0; i < 60; i++) console.log('строка-' + i + ' ' + 'x'.repeat(20));\n");

            using var host = StartHost(state, node!, stub, 46103, maxBytes: 512, maxFiles: 3, redirect: false);

            Assert.True(host.WaitForExit(20_000), "хост не дождался движка");

            var files = Directory.GetFiles(state, EngineStderrLog.NamePrefix + "*.log")
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            Assert.InRange(files.Length, 2, 3);
            Assert.True(new FileInfo(files[0]).Length <= 512,
                $"предел файла не соблюдён: {new FileInfo(files[0]).Length}");

            var all = string.Join("\n", files.Select(File.ReadAllText));

            Assert.Contains("строка-0 ", all, StringComparison.Ordinal);
            Assert.Contains("строка-1 ", all, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(state);
        }
    }

    /// <summary>
    /// DEF-251 — ХОСТ НЕ ДЕРЖИТ ЖУРНАЛ ОТКРЫТЫМ. Пока файл открыт на запись, архиватор (и любой
    /// читатель с ограниченным доступом) получает «used by another process». После t32 хост держал
    /// журнал через <c>createWriteStream</c> — и авто-копия падала ровно на файле журнала.
    ///
    /// Проверяются обе стороны: в сценарии нет ни одного <c>createWriteStream</c>, а живой хост
    /// пишет строки так, что файл удаётся открыть НА ЗАПИСЬ В ОДИНОЧКУ (<c>FileShare.None</c>) —
    /// то есть дескриптора на нём не держится.
    ///
    /// **Мутация, которая обязана упасть:** вернуть <c>createWriteStream</c> в <c>open</c>.
    /// </summary>
    [Fact]
    public void Хост_не_держит_журнал_открытым()
    {
        // Часть 1 — текст сценария: писать в файл можно только построчно, открыв и закрыв.
        Assert.DoesNotContain("createWriteStream", EngineHostScript.Text, StringComparison.Ordinal);
        Assert.Contains("appendFileSync", EngineHostScript.Text, StringComparison.Ordinal);

        // Часть 2 — живой хост: между строками файл свободен.
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — живого хоста не из чего поднять");

        var state = Dir("engine-host-not-held");

        try
        {
            var stub = Path.Combine(state, "stub.js");
            File.WriteAllText(stub, "setInterval(() => console.log('живая строка'), 50);\n");

            using var host = StartHost(state, node!, stub, 46111,
                EngineStderrLog.MaxFileBytes, EngineStderrLog.MaxFiles, redirect: false);

            try
            {
                var file = WaitForLog(state, TimeSpan.FromSeconds(30));

                var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
                var free = false;

                while (!free && DateTime.UtcNow < deadline)
                {
                    try
                    {
                        using var probe = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                        free = true;
                    }
                    catch (IOException)
                    {
                        Thread.Sleep(20);
                    }
                }

                Assert.True(free, "хост держит журнал открытым: файл не удалось открыть в одиночку");
            }
            finally
            {
                Kill(host.Id);
            }
        }
        finally
        {
            TempRoots.Remove(state);
        }
    }

    // ---------------------------------------------------------------- смерть панели

    /// <summary>
    /// ГЛАВНАЯ ПРОВЕРКА ПРИЧИНЫ: читающий конец закрыт (панель умерла), а подставной «движок»
    /// ПРОДОЛЖАЕТ писать в файл. На старом коде (панель читает трубы) такой сценарий убивал движок
    /// broken pipe — именно это и происходило у владельца при запуске новой сборки.
    /// </summary>
    [Fact]
    public void Движок_пишет_после_закрытия_читающего_конца()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — хост вывода нечем запустить");

        var state = Dir("engine-host-survives-reader");

        try
        {
            var stub = Path.Combine(state, "stub.js");
            File.WriteAllText(stub,
                "setInterval(() => console.log('капля вывода'), 100);\n");

            using var host = StartHost(state, node!, stub, 46105,
                EngineStderrLog.MaxFileBytes, EngineStderrLog.MaxFiles, redirect: true);

            try
            {
                var file = WaitForLog(state, TimeSpan.FromSeconds(30));
                var before = new FileInfo(file).Length;

                // ЗАКРЫВАЕМ ЧИТАЮЩИЙ КОНЕЦ: это и есть «панель умерла» для хоста.
                host.StandardOutput.Dispose();

                // ЖДЁМ НАБЛЮДАЕМЫЙ РОСТ ФАЙЛА ДО 15 С (DEF-351): под нагрузкой CI
                // 700 мс могли не дать ни одной новой строки — это не отказ записи.
                var deadline = DateTime.UtcNow.AddSeconds(15);
                var after = new FileInfo(file).Length;

                while (after <= before && DateTime.UtcNow < deadline)
                {
                    Thread.Sleep(50);
                    after = new FileInfo(file).Length;
                }

                Assert.True(after > before,
                    $"вывод перестал пополняться после закрытия читающего конца: {before} → {after}");
            }
            finally
            {
                Kill(host.Id);
            }
        }
        finally
        {
            TempRoots.Remove(state);
        }
    }

    // ---------------------------------------------------------------- через контроллер

    /// <summary>
    /// ЧЕРЕЗ КОНТРОЛЛЕР: после <see cref="ServerController.Dispose"/> (панель закрылась) движок
    /// жив и продолжает писать. Это тот же сценарий, что «новая сборка панели при живом сервере»,
    /// но на подставном «движке» и в изолированном корне.
    ///
    /// **Мутация, которая обязана упасть:** вернуть прямой запуск движка с
    /// <c>RedirectStandardOutput = true</c> (без хоста) — подставной движок получит broken pipe
    /// и умрёт вместе с читающим концом.
    /// </summary>
    [Fact]
    public void Сервер_пишет_после_закрытия_панели()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — подставной движок нечем запустить");

        var root = TempRoots.For("engine-host-panel-death");
        var logged = new List<string>();
        var enginePid = 0;

        try
        {
            Directory.CreateDirectory(root);

            var paths = AppPaths.Under(root);
            var stub = Path.Combine(root, "stub.js");
            File.WriteAllText(stub, "setInterval(() => console.log('капля через контроллер'), 100);\n");

            var controller = new ServerController(
                paths.DshHome,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                files: ServerStateFiles.Under(paths, line => { lock (logged) logged.Add(line); }),
                clock: () => At,
                allowParallelStart: true);

            try
            {
                Assert.True(
                    controller.TryStartProcess(new DshEngine(node!, stub), 46107, root, out var error),
                    $"подставной движок не запустился: {error}");

                var file = WaitForLog(paths.StateDir, TimeSpan.FromSeconds(30));
                enginePid = PidOfEngineFile(file);
                Assert.True(enginePid > 0, "номер движка не прочитался из имени файла");

                // РУКОПОЖАТИЕ ПРОЧИТАНО: журнал ОДИН и назван номером ДВИЖКА. Если хост не
                // записал номер (ошибка в его сценарии), панель завела бы второй файл номером
                // ХОСТА и сказала бы в журнал, что номер не назван — это и был бы дефект.
                Assert.Single(Directory.GetFiles(paths.StateDir, EngineStderrLog.NamePrefix + "*.log"));
                Assert.DoesNotContain(logged, line =>
                    line.Contains(PanelStrings.SrvEngineHostNoPidNote, StringComparison.Ordinal));

                var before = new FileInfo(file).Length;

                controller.Dispose();
                // РОСТ ФАЙЛА ЖДЁМ ДО 15 С (DEF-351), а не фиксированные 900 мс.
                var until = DateTime.UtcNow.AddSeconds(15);
                while (new FileInfo(file).Length <= before && DateTime.UtcNow < until) Thread.Sleep(50);

                Assert.True(ProcessFacts.IsAlive(enginePid), "движок умер вместе с панелью");
                Assert.True(new FileInfo(file).Length > before,
                    "вывод движка перестал пополняться после закрытия панели");
            }
            finally
            {
                controller.Dispose();
                if (enginePid > 0) Kill(enginePid);

                // ХОСТ МОГ ОСТАТЬСЯ, если рукопожатие не прочиталось: убиваем и его, чтобы
                // прогон не оставлял за собой живых node (их смерть — не предмет проверки).
                foreach (var handshake in Directory.Exists(paths.StateDir)
                             ? Directory.GetFiles(paths.StateDir, EngineHostScript.HandshakePrefix + "*.txt")
                             : Array.Empty<string>())
                {
                    var hostName = Path.GetFileNameWithoutExtension(handshake);
                    if (int.TryParse(hostName[EngineHostScript.HandshakePrefix.Length..], NumberStyles.Integer,
                            CultureInfo.InvariantCulture, out var hostPid) && hostPid > 0)
                        Kill(hostPid);
                }
            }
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// КОД ВЫХОДА ДВИЖКА ДОХОДИТ ДО ПАНЕЛИ через хост: подставной движок выходит кодом 7, а
    /// контроллер спрашивает код у своего процесса — это код движка, а не обёртки.
    /// </summary>
    [Fact]
    public void Код_выхода_движка_доходит_до_панели()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — подставной движок нечем запустить");

        var root = TempRoots.For("engine-host-exit-code");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);

            var paths = AppPaths.Under(root);
            var stub = Path.Combine(root, "stub.js");
            File.WriteAllText(stub, "console.log('выхожу кодом 7'); process.exit(7);\n");

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                files: ServerStateFiles.Under(paths, line => { lock (logged) logged.Add(line); }),
                clock: () => At,
                allowParallelStart: true);

            Assert.True(
                controller.TryStartProcess(new DshEngine(node!, stub), 46109, root, out var error),
                $"подставной движок не запустился: {error}");

            int? exitCode = null;

            for (var wait = 0; wait < 300 && exitCode is null; wait++)
            {
                exitCode = controller.EngineProcessExitCode;
                if (exitCode is null) Thread.Sleep(100);
            }

            Assert.True(exitCode == 7, $"код выхода подставного движка {exitCode}, ожидался 7");
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// ХВОСТ ПРИ ПАДЕНИИ ЧИТАЕТСЯ ИЗ ФАЙЛА, а не только из памяти: у сервера, поднятого прежней
    /// панелью, памяти нет вовсе. В журнале владельца 29.11.2026 было <c>tail=0</c> при файле 42 КБ —
    /// теперь событие называет последние слова из файла.
    /// </summary>
    [Fact]
    public void Хвост_падения_читается_из_файла_и_попадает_в_событие()
    {
        var root = TempRoots.For("engine-host-tail-file");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);

            var paths = AppPaths.Under(root);
            Directory.CreateDirectory(paths.StateDir);

            var file = EngineStderrLog.PathFor(paths.StateDir, 4242);

            File.WriteAllText(file,
                "2026-11-29 22:50:30.000 out| предсмертные слова сервера\n"
                + "2026-11-29 22:50:40.000 err| вторая строка хвоста\n");

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                files: ServerStateFiles.Under(paths, line => { lock (logged) logged.Add(line); }),
                clock: () => At,
                allowParallelStart: true);

            controller.JournalEngineExit(4242, 7, stoppedByPanel: false);

            string[] lines;
            lock (logged) lines = logged.ToArray();

            var exit = Assert.Single(lines, line => line.Contains("srv.exit.self", StringComparison.Ordinal));

            Assert.Contains("pid=4242", exit, StringComparison.Ordinal);
            Assert.Contains("code=7", exit, StringComparison.Ordinal);
            Assert.Contains("tail=2", exit, StringComparison.Ordinal);

            Assert.Contains(lines, line => line.Contains("предсмертные слова сервера", StringComparison.Ordinal));
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>Номер процесса из имени файла <c>engine-&lt;pid&gt;.log</c>.</summary>
    private static int PidOfEngineFile(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var dash = name.IndexOf('-', StringComparison.Ordinal);

        return dash >= 0 && int.TryParse(name[(dash + 1)..], NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var pid)
            ? pid
            : 0;
    }
}
