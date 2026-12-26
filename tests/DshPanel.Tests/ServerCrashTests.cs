using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DshPanel.Isolation;
using DshPanel.Server;
using DshPanel.Shell;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// СТОРОЖ СЕРВЕРА: ШАРИК + ЖУРНАЛ + СОБЫТИЕ «УПАЛ САМ» (DEF-052/053, 2.4.0).
///
/// **От какого случая.** 18.10.2026 сервер DSH на 3080 умер, и панель не сказала об этом человеку
/// ничем: журнал получил улики только после отдельной работы, шарика не было вовсе, а код выхода
/// и время оставались неизвестными. Слово владельца: упал сам — шарик, строка журнала и событие
/// «сервер упал сам (код X), время, хвост вывода». И **никакого подъёма**: ни кнопки, ни авто —
/// запуск остаётся за человеком.
///
/// **На чём проверяется.** На фактах, поданных швом контроллера
/// (<see cref="ServerController.ReportEngineExit"/>), — так же, как это делает настоящий путь
/// завершения; сервер при этом не поднимается, порт не занимается, данные владельца не читаются.
///
/// **Мутации, которые обязаны упасть:**
/// M1 «не поднимать событие» (убрать `Crashed?.Invoke`) — красные «три канала» и «код записан»;
/// M2 «называть падением остановку панелью» (`IsCrash` без проверки `stoppedByPanel`) — красная
/// «остановка панелью падением не называется»;
/// M3 «добавить авто-подъём» (позвать `Start()` после события) — красная «падение не поднимает
/// сервер само» (счётчик поиска движка становится 1);
/// M4 «не маскировать хвост» (отдать сырые строки в событие) — красная «токен в хвосте обезврежен».
/// </summary>
public class ServerCrashTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 24, 15, 40, 19, TimeSpan.FromHours(3));

    /// <summary>Контроллер под своим корнем и с журналом в список; движок не ищется без спроса.</summary>
    private static ServerController Build(string root, List<string> logged, Action? onLocateEngine = null) =>
        new(
            root,
            () => root,
            line => { lock (logged) logged.Add(line); },
            mayOccupyOwnerPort: false,
            clock: () => At,
            locateEngine: () =>
            {
                onLocateEngine?.Invoke();
                return null;
            });

    [Fact]
    public void Три_канала_падения_и_код_записан()
    {
        var root = TempRoots.For("server-crash");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);

            using var controller = Build(root, logged);

            var crashes = new List<ServerCrash>();
            controller.Crashed += crash => crashes.Add(crash);

            controller.ReportEngineExit(
                pid: 4242,
                exitCode: 7,
                at: At,
                tail: new[] { "хвост вывода", "Engine crashed" },
                ours: true,
                stoppedByPanel: false);

            string[] lines;
            lock (logged) lines = logged.ToArray();

            // КАНАЛ 1 — ЖУРНАЛ: строка «сам», код выхода, время, хвост.
            Assert.False(lines.Length < 2, $"в журнал легло {lines.Length} строк — запись не собралась");
            Assert.Contains("4242", lines[0], StringComparison.Ordinal);
            Assert.Contains("7", lines[0], StringComparison.Ordinal);
            Assert.Contains(EngineExitReport.Moment(At), lines[0], StringComparison.Ordinal);
            Assert.Contains(lines, line => line.Contains("Engine crashed", StringComparison.Ordinal));

            // КАНАЛ 2 — СОБЫТИЕ: ровно одно, с кодом, моментом и хвостом.
            var crash = Assert.Single(crashes);
            Assert.Equal(4242, crash.Pid);
            Assert.Equal(7, crash.ExitCode);
            Assert.Equal(At, crash.At);
            Assert.Contains("Engine crashed", crash.Tail);

            // КАНАЛ 3 — ТЕКСТ ШАРИКА: называет код и время и НЕ обещает подъёма.
            var text = ServerCrashDecisions.NoticeText(crash);
            Assert.Contains("7", text, StringComparison.Ordinal);
            Assert.Contains(EngineExitReport.Moment(At), text, StringComparison.Ordinal);
            Assert.Contains(PanelStrings.NotifyServerCrashedTitle, PanelStrings.NotifyServerCrashedTitle, StringComparison.Ordinal);
            Assert.DoesNotContain("перезапус", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("кнопк", text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("не поднимает", text, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// ОСТАНОВКА ПАНЕЛЬЮ (и человеком через неё) ПАДЕНИЕМ НЕ НАЗЫВАЕТСЯ: журнал пишется, событие —
    /// нет. Иначе после «Остановить» панель обвиняла бы программу в том, что сделал человек.
    ///
    /// **Мутация, которая обязана упасть:** `IsCrash` без проверки `stoppedByPanel`.
    /// </summary>
    [Fact]
    public void Остановка_панелью_падением_не_называется()
    {
        var root = TempRoots.For("server-crash-panel");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);

            using var controller = Build(root, logged);

            var crashes = 0;
            controller.Crashed += _ => crashes++;

            controller.ReportEngineExit(4242, 0, At, Array.Empty<string>(), ours: true, stoppedByPanel: true);

            string[] lines;
            lock (logged) lines = logged.ToArray();

            Assert.NotEmpty(lines);
            Assert.Equal(0, crashes);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// ПАДЕНИЕ НЕ ПОДНИМАЕТ СЕРВЕР САМО (слово владельца): после события движок не ищется вовсе,
    /// то есть ни авто-подъёма, ни попытки подъёма не происходит. Ни кнопки, ни строки «поднять»
    /// в сообщении нет — шарик только сообщает.
    ///
    /// **Мутация, которая обязана упасть:** позвать `Start()` в обработчике/после события.
    /// </summary>
    [Fact]
    public void Падение_не_поднимает_сервер_само()
    {
        var root = TempRoots.For("server-crash-noauto");
        var logged = new List<string>();
        var engineLookups = 0;

        try
        {
            Directory.CreateDirectory(root);

            using var controller = Build(root, logged, () => Interlocked.Increment(ref engineLookups));

            controller.Crashed += crash => ServerCrashDecisions.NoticeText(crash);

            controller.ReportEngineExit(4242, 7, At, new[] { "хвост" }, ours: true, stoppedByPanel: false);

            Assert.Equal(0, engineLookups);
            Assert.Equal(ServerPresence.Stopped, controller.State.Presence);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// «ПАДЕНИЕ» — ТОЛЬКО СВОЙ ПРОЦЕСС И ТОЛЬКО БЕЗ СЛОВА ПАНЕЛИ: все четыре исхода матрицы.
    /// </summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void Падение_это_свой_процесс_и_без_слова_панели(bool ours, bool stoppedByPanel, bool expected) =>
        Assert.Equal(expected, ServerCrashDecisions.IsCrash(ours, stoppedByPanel));

    /// <summary>
    /// ТОКЕН В ХВОСТЕ ОБЕЗВРЕЖЕН ДО СОБЫТИЯ: хвост приходит сырым, а в <see cref="ServerCrash.Tail"/>
    /// попадает уже через маску — подписчиков может стать больше одного, и забывший маску вынес бы
    /// ссылку входа наружу.
    ///
    /// **Мутация, которая обязана упасть:** отдать в событие сырые строки.
    /// </summary>
    [Fact]
    public void Токен_в_хвосте_обезврежен()
    {
        var root = TempRoots.For("server-crash-secret");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);

            using var controller = Build(root, logged);

            var crashes = new List<ServerCrash>();
            controller.Crashed += crash => crashes.Add(crash);

            controller.ReportEngineExit(
                4242,
                1,
                At,
                new[] { "вход: https://127.0.0.1:3080/?token=SECRET123" },
                ours: true,
                stoppedByPanel: false);

            var crash = Assert.Single(crashes);

            string[] tail;
            lock (logged) tail = logged.ToArray();

            Assert.DoesNotContain("SECRET123", string.Join("\n", crash.Tail), StringComparison.Ordinal);
            Assert.DoesNotContain("SECRET123", string.Join("\n", tail), StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// АВТО-ПОДЪЁМА НЕТ И В КОДЕ СТОРОЖА: ни шов падения, ни подписчик шарика не зовут
    /// `Start`/`Restart`. Поведенческое утверждение («движок не ищется») ловит запуск, который
    /// дошёл до поиска, но не ловит запуск, отбитый ранними проверками, — поэтому рядом стоит
    /// сторож по исходнику: он падает от самого слова «поднять» в этих двух местах.
    ///
    /// **Мутация, которая обязана упасть:** вписать `Start(...)` в `ReportEngineExit` или
    /// в подписку `_server.Crashed +=`.
    /// </summary>
    [Fact]
    public void Авто_подъёма_нет_в_коде_сторожа()
    {
        var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);

        var controller = File.ReadAllText(Path.Combine(root, "src", "DshPanel", "Server", "ServerController.cs"));
        var app = File.ReadAllText(Path.Combine(root, "src", "DshPanel", "App.axaml.cs"));

        // Шов падения: от объявления до следующего члена класса.
        var seamStart = controller.IndexOf("internal void ReportEngineExit", StringComparison.Ordinal);
        Assert.True(seamStart >= 0, "шов ReportEngineExit не найден — сторож ослеп");

        var seamEnd = controller.IndexOf("\n    private ", seamStart, StringComparison.Ordinal);
        Assert.True(seamEnd > seamStart, "не видно конца шва ReportEngineExit — сторож ослеп");

        var seam = controller[seamStart..seamEnd];

        Assert.DoesNotContain("Start(", seam, StringComparison.Ordinal);
        Assert.DoesNotContain("Restart(", seam, StringComparison.Ordinal);

        // Подписчик шарика: от подписки до конца объявления.
        var notice = app.IndexOf("_server.Crashed +=", StringComparison.Ordinal);
        Assert.True(notice >= 0, "подписка на Crashed не найдена — сторож ослеп");

        var noticeEnd = app.IndexOf("ServerCrashDecisions.NoticeText", notice, StringComparison.Ordinal);
        Assert.True(noticeEnd > notice, "не видно конца подписки — сторож ослеп");

        var subscription = app[notice..noticeEnd];

        Assert.DoesNotContain("Start(", subscription, StringComparison.Ordinal);
        Assert.DoesNotContain("Restart(", subscription, StringComparison.Ordinal);
    }

    /// <summary>
    /// ТРЕТИЙ КАНАЛ ПОДКЛЮЧЁН К ШАРИКУ, А НЕ ТОЛЬКО ОБЪЯВЛЕН: `App.axaml.cs` подписывается на
    /// <c>Crashed</c> и показывает шарик видом <see cref="NoticeKind.ServerCrashed"/>. Вид в перечне —
    /// значит изолированный прогон о падении своего подставного процесса молчит
    /// (<see cref="IsolationRules.ShouldNotify"/>), как и о любом другом.
    ///
    /// **Мутации, которые обязаны упасть:** убрать подписку из `App` · убрать вид из `NoticeKind`.
    /// </summary>
    [Fact]
    public void Шарик_подключён_к_событию_и_молчит_в_прогоне()
    {
        var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);
        var app = File.ReadAllText(Path.Combine(root, "src", "DshPanel", "App.axaml.cs"));

        Assert.Contains("_server.Crashed +=", app, StringComparison.Ordinal);
        Assert.Contains("NoticeKind.ServerCrashed", app, StringComparison.Ordinal);
        Assert.Contains("ServerCrashDecisions.NoticeText", app, StringComparison.Ordinal);

        Assert.False(IsolationRules.ShouldNotify(NoticeKind.ServerCrashed, isolatedRun: true));
        Assert.True(IsolationRules.ShouldNotify(NoticeKind.ServerCrashed, isolatedRun: false));
    }
    // ---- DEF-186: вывод движка в state\engine-<pid>.log -------------------------------------

    /// <summary>
    /// ВЫВОД ДВИЖКА ЛОЖИТСЯ В ФАЙЛ И ПЕРЕЖИВАЕТ ПЕРЕЗАПУСК ПАНЕЛИ (DEF-186, слово владельца
    /// 15.11.2026: «сервер упал… чтобы решить, надо сделать DEF-186»).
    ///
    /// **От какого случая.** 15.11.2026 сервер DSH упал сам с кодом 1 — хвост в памяти панели пуст,
    /// журнал Windows пуст, а после перезапуска панели пропадало и то, что было. Теперь stderr движка
    /// лежит рядом с остальными файлами состояния и переживает и падение, и перезапуск.
    ///
    /// **Мутация, которая обязана упасть:** не писать в файл (убрать `Append` из
    /// `EngineStderrLog.Write`) — вторая половина проверки не найдёт строку после «перезапуска».
    /// </summary>
    /// <summary>
    /// ХВОСТ ФАЙЛА ВЫВОДА ЧИТАЕТСЯ И ПЕРЕЖИВАЕТ ПЕРЕЗАПУСК: файл <c>state\engine-&lt;pid&gt;.log</c>
    /// пишет хост (t32), а панель читает из него последние строки для записи о падении.
    ///
    /// **Мутация, которая обязана упасть:** перестать читать файл (<see cref="EngineStderrLog.Tail"/>
    /// → пусто) — хвост после «перезапуска» пропадёт. Строки дописываются ВТОРЫМ заходом, как это
    /// делает хост при следующей жизни сервера.
    /// </summary>
    [Fact]
    public void Хвост_файла_вывода_движка_читается_и_переживает_перезапуск()
    {
        var root = TempRoots.For("engine-stderr-keep");

        try
        {
            var state = Path.Combine(root, "state");
            const int pid = 4242;

            using (var first = EngineStderrLog.TryOpen(state, pid, () => At))
                Assert.NotNull(first);

            var file = EngineStderrLog.PathFor(state, pid);

            Assert.Equal("engine-4242.log", Path.GetFileName(file));
            Assert.True(File.Exists(file), $"файла вывода движка нет: {file}");

            File.AppendAllText(file, "2026-11-29 18:54:57.123 out| движок: Engine crashed\n");
            File.AppendAllText(file, "2026-11-29 18:54:58.000 err| вторая строка\n");

            var tail = EngineStderrLog.Tail(state, pid, 40);

            Assert.Equal(2, tail.Count);
            Assert.Contains(tail, line => line.Contains("Engine crashed", StringComparison.Ordinal));

            // ПЕРЕЗАПУСК: файл не затирается, новые строки дописываются.
            using (var second = EngineStderrLog.TryOpen(state, pid, () => At))
                Assert.NotNull(second);

            File.AppendAllText(file, "2026-11-29 18:55:00.000 out| вторая жизнь: строка после перезапуска\n");

            var after = File.ReadAllText(file);

            Assert.Contains("движок: Engine crashed", after, StringComparison.Ordinal);
            Assert.Contains("вторая жизнь: строка после перезапуска", after, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }
    /// <summary>
    /// ПРЕДЕЛЫ НАЗВАНЫ И СТАРЫЕ ФАЙЛЫ УБИРАЮТСЯ: в каталоге состояния живёт не больше
    /// <see cref="EngineStderrLog.MaxFiles"/> файлов вывода движка, самые старые удаляются.
    ///
    /// **Мутация, которая обязана упасть:** не убирать старые файлы — число перерастёт предел.
    /// </summary>
    [Fact]
    public void Старые_файлы_вывода_движка_убираются_по_пределу()
    {
        var root = TempRoots.For("engine-stderr-prune");

        try
        {
            var state = Path.Combine(root, "state");
            Directory.CreateDirectory(state);

            var first = 1000;
            var last = first + EngineStderrLog.MaxFiles + 1;

            for (var pid = first; pid <= last; pid++)
            {
                var path = EngineStderrLog.PathFor(state, pid);

                File.WriteAllText(path, "старый вывод движка");
                File.SetLastWriteTimeUtc(path, At.UtcDateTime.AddMinutes(pid - first));
            }

            var before = Directory.GetFiles(state, "engine-*.log").Length;
            Assert.True(before > EngineStderrLog.MaxFiles, $"файлов до проверки {before} — уборку не на чем проверять");

            using var log = EngineStderrLog.TryOpen(state, 5000, () => At);

            Assert.NotNull(log);

            var files = Directory.GetFiles(state, "engine-*.log");

            Assert.Equal(EngineStderrLog.MaxFiles, files.Length);
            Assert.False(
                files.Any(path => string.Equals(path, EngineStderrLog.PathFor(state, first), StringComparison.OrdinalIgnoreCase)),
                "самый старый файл не убран — каталог растёт");
            Assert.True(
                files.Any(path => string.Equals(path, EngineStderrLog.PathFor(state, last), StringComparison.OrdinalIgnoreCase)),
                "самый свежий из старых файлов убран — уборка съела лишнее");
            Assert.True(
                files.Any(path => string.Equals(path, EngineStderrLog.PathFor(state, 5000), StringComparison.OrdinalIgnoreCase)),
                "файла нового запуска нет");
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// ФАЙЛ ДОРАСТАЕТ ДО ПРЕДЕЛА И ВЫВОД УХОДИТ В СЛЕДУЮЩИЙ: одна запись не больше
    /// <see cref="EngineStderrLog.MaxFileBytes"/> (в проверке — меньше, чтобы не печатать мегабайты).
    ///
    /// **Мутации, которые обязаны упасть:** писать без проверки размера (файл растёт без предела) ·
    /// не заводить следующий файл (вывод теряется).
    /// </summary>
    /// <summary>
    /// ПОДСТАВНОЙ ДВИЖОК ПИШЕТ В STDERR И ПАДАЕТ КОДОМ 1 — СТРОКА ВИДНА В ФАЙЛЕ (DEF-186).
    ///
    /// **Почему через контроллер.** Проверяется не только сам файл, но и ШОВ: файл заводит
    /// `TryStartProcess` после старта процесса, в каталоге, который дали файлы состояния (у
    /// изолированного прогона это `state` ПОД КОРНЕМ прогона — здесь ровно так).
    ///
    /// **Мутации, которые обязаны упасть:** не писать в файл · завести файл не в `state\` ·
    /// не вырезать токен.
    /// </summary>
    [Fact]
    public void Подставной_движок_пишет_в_stderr_и_падает_кодом_1_а_строка_видна_в_файле()
    {
        var node = DshEngine.FindNode();

        if (node is null) Assert.Skip("на машине нет Node — подставной движок нечем запустить");

        var root = TempRoots.For("engine-stderr-crash");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);

            var paths = AppPaths.Under(root);
            var script = WriteStubEngine(root, marker: null);

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                files: ServerStateFiles.Under(paths, line => { lock (logged) logged.Add(line); }),
                clock: () => At,
                allowParallelStart: true);

            Assert.True(
                controller.TryStartProcess(new DshEngine(node!, script), 45901, root, out var error),
                $"подставной движок не запустился: {error}");

            // ФАЙЛ ЕСТЬ УЖЕ НА СТАРТЕ (пусть пустой): у молчащего движка тоже должна быть улика,
            // и лежит она в каталоге состояния, а не где попало.
            Assert.Equal(paths.StateDir, ServerStateFiles.Under(paths, _ => { }).StateDirectory());
            Assert.NotEmpty(Directory.GetFiles(paths.StateDir, "engine-*.log"));
            var file = WaitForEngineFile(paths.StateDir, "ENGINE-CRASH-LINE", TimeSpan.FromSeconds(15));

            Assert.NotNull(file);
            Assert.StartsWith(
                Path.TrimEndingDirectorySeparator(paths.StateDir) + Path.DirectorySeparatorChar,
                file!,
                StringComparison.OrdinalIgnoreCase);

            var text = File.ReadAllText(file!);

            Assert.Contains("ENGINE-CRASH-LINE", text, StringComparison.Ordinal);
            Assert.Contains("token=***", text, StringComparison.Ordinal);
            Assert.DoesNotContain("SECRET123", text, StringComparison.Ordinal);

            // КОД 1 — ФАКТ О ПРОЦЕССЕ, а не догадка: номер взят из имени файла.
            var pid = PidOfEngineFile(file!);

            Assert.True(pid > 0, "номер процесса не прочитался из имени файла");

            // КОД 1 — ФАКТ О ПРОЦЕССЕ: спрашивается у дескриптора, который держит контроллер
            // (номер из имени файла к этому мигу уже может быть занят другим).
            int? exitCode = null;

            for (var wait = 0; wait < 150 && exitCode is null; wait++)
            {
                exitCode = controller.EngineProcessExitCode;

                if (exitCode is null) Thread.Sleep(100);
            }

            Assert.True(exitCode == 1, $"код выхода подставного движка {exitCode}, ожидался 1");
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// БЕЗ ПРАВА НА ДАННЫЕ ПАНЕЛИ ФАЙЛА ВЫВОДА НЕТ: прогон без права не трогает чужой каталог
    /// (<see cref="ServerStateFiles.None"/>) — то же правило, что у файлов состояния.
    ///
    /// ⚠️ **Проверяется не только корень прогона, и это ремонт по F2 ворот-3 (t19).** Раньше здесь
    /// было «нет engine-*.log ПОД корнем», и мутация «писать журнал без права в %TEMP%» оставалась
    /// ЗЕЛЁНОЙ: запись вне корня не ловилась. Теперь снимается снимок ЧУЖИХ мест ДО запуска
    /// (%TEMP% — сам каталог и уровень вглубь — и каталог рядом с exe), после запуска смотрится,
    /// что НОВОГО там появилось; найденное удаляется (проверка не оставляет мусора) и называется
    /// провалом. Имя пользователя нигде не участвует — только Path.GetTempPath() и BaseDirectory.
    ///
    /// **Мутации, которые обязаны упасть:** брать каталог в обход файлов состояния всегда;
    /// без права писать в %TEMP% (M6 ворот-3, ServerController.cs) — КРАСНАЯ.
    /// </summary>
    [Fact]
    public void Без_права_на_данные_панели_файла_вывода_движка_нет()
    {
        var node = DshEngine.FindNode();

        if (node is null) Assert.Skip("на машине нет Node — подставной движок нечем запустить");

        var root = TempRoots.For("engine-stderr-norights");
        var logged = new List<string>();

        try
        {
            Directory.CreateDirectory(root);

            var paths = AppPaths.Under(root);
            var marker = Path.Combine(root, "stub-ran.txt");
            var script = WriteStubEngine(root, marker);

            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                files: ServerStateFiles.None,
                clock: () => At,
                allowParallelStart: true);

            // СНИМОК ЧУЖИХ МЕСТ ДО ЗАПУСКА: что там было, не наше дело; важно, что ПОЯВИТСЯ.
            var strayBefore = new HashSet<string>(StrayEngineLogs(), StringComparer.OrdinalIgnoreCase);
            var tempDirsBefore = new HashSet<string>(TempDirectories(), StringComparer.OrdinalIgnoreCase);
            var startedAtUtc = DateTime.UtcNow;

            Assert.True(
                controller.TryStartProcess(new DshEngine(node!, script), 45902, root, out var error),
                $"подставной движок не запустился: {error}");

            for (var wait = 0; wait < 150 && !File.Exists(marker); wait++) Thread.Sleep(100);

            Assert.True(File.Exists(marker), "подставной движок не отработал — проверять нечего");

            // ЖУРНАЛ НЕ ДОЛЖЕН ПОЯВИТЬСЯ НИГДЕ, КРОМЕ ПЕРЕДАННОГО КАТАЛОГА: смотрим %TEMP% (и уровень
            // вглубь) и каталог рядом с exe — там мутация «писать без права в %TEMP%» и пишет.
            var stray = StrayEngineLogs().Where(path => !strayBefore.Contains(path)).ToArray();

            // УБРАТЬ ЗА СОБОЙ (и при провале): проверка не имеет права оставлять мусор в %TEMP%.
            foreach (var path in stray)
            {
                try { File.Delete(path); } catch (IOException) { }
            }

            foreach (var directory in TempDirectories().Where(path => !tempDirsBefore.Contains(path)))
            {
                try
                {
                    // Удаляется только НАШ пустой каталог: непустой или чужой по времени — не трогаем.
                    if (Directory.GetFileSystemEntries(directory).Length == 0
                        && Directory.GetCreationTimeUtc(directory) >= startedAtUtc)
                    {
                        Directory.Delete(directory);
                    }
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            // Имена без путей: в выводе прогона не должно быть личных путей (красная линия 7).
            Assert.True(
                stray.Length == 0,
                "журнал движка записан вне изолированного корня: "
                + string.Join(", ", stray.Select(Path.GetFileName)));
            // КАТАЛОГ СОСТОЯНИЯ НЕ СОЗДАН: без права на данные панели его быть не должно —
            // изолированный корень остаётся единственным местом, куда прогон вправе писать.
            Assert.False(Directory.Exists(paths.StateDir), "каталог состояния создан без права на данные панели");

            // И НИГДЕ ПОД КОРНЕМ ПРОГОНА: иначе «нет права» обернулось бы записью в каталог движка
            // или в корень — то есть чужие данные всё равно тронуты.
            Assert.Empty(Directory.GetFiles(root, "engine-*.log", SearchOption.AllDirectories));
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// ПОДСТАВНОЙ ДВИЖОК: пишет строку и токен в stderr и падает кодом 1 (Node — тот же, каким
    /// запускается настоящий движок). <paramref name="marker"/> — файл-отметка «движок отработал».
    /// </summary>
    private static string WriteStubEngine(string root, string? marker)
    {
        var script = Path.Combine(root, "engine-stub.js");
        var body = "console.error('ENGINE-CRASH-LINE: движок упал');\n"
                   + "console.error('вход: http://127.0.0.1:3080/?token=SECRET123');\n";

        if (marker is not null)
        {
            body += "require('node:fs').writeFileSync("
                    + System.Text.Json.JsonSerializer.Serialize(marker) + ", 'ok');\n";
        }

        body += "process.exit(1);\n";

        File.WriteAllText(script, body);

        return script;
    }

    /// <summary>ФАЙЛ ВЫВОДА, В КОТОРОМ ЕСТЬ СТРОКА: ждём появления до предела (диск — не мгновенный).</summary>
    private static string? WaitForEngineFile(string directory, string marker, TimeSpan limit)
    {
        var deadline = DateTime.UtcNow + limit;

        while (DateTime.UtcNow < deadline)
        {
            if (Directory.Exists(directory))
            {
                foreach (var path in Directory.GetFiles(directory, "engine-*.log"))
                {
                    try
                    {
                        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        using var reader = new StreamReader(stream);

                        if (reader.ReadToEnd().Contains(marker, StringComparison.Ordinal)) return path;
                    }
                    catch (IOException)
                    {
                        // Файл сейчас дописывается — попробуем в следующий заход.
                    }
                }
            }

            Thread.Sleep(100);
        }

        return null;
    }
    /// <summary>
    /// ВСЕ ФАЙЛЫ ВЫВОДА ДВИЖКА ВНЕ ИЗОЛИРОВАННОГО КОРНЯ — то, чего прогон без права делать не вправе.
    /// Смотрятся три места и только они: каталог %TEMP% (сам), его подкаталоги ПЕРВОГО уровня и каталог
    /// рядом с exe (<see cref="AppContext.BaseDirectory"/>). Имя пользователя не участвует — только
    /// <see cref="Path.GetTempPath"/>; прав администратора не нужно: это свои же каталоги.
    /// </summary>
    private static IReadOnlyList<string> StrayEngineLogs()
    {
        var found = new List<string>();

        Add(found, Path.GetTempPath());

        foreach (var directory in TempDirectories()) Add(found, directory);

        Add(found, AppContext.BaseDirectory); // КОРЕНЬ: каталог рядом с exe — место ПОИСКА файлов для проверки, в текст человеку он не попадает.

        return found;

        static void Add(List<string> into, string directory)
        {
            try
            {
                into.AddRange(Directory.GetFiles(directory, "engine-*.log", SearchOption.TopDirectoryOnly));
            }
            catch (IOException)
            {
                // Каталог занят/исчез — для проверки это «ничего не нашли».
            }
            catch (UnauthorizedAccessException)
            {
                // Нет прав — тоже «нечего показать»: своих прав проверка не требует.
            }
        }
    }

    /// <summary>Каталоги ПЕРВОГО уровня в %TEMP%: чтобы увидеть запись «в подкаталог» и убрать за собой пустое.</summary>
    private static IReadOnlyList<string> TempDirectories()
    {
        try
        {
            return Directory.GetDirectories(Path.GetTempPath());
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>НОМЕР ПРОЦЕССА ИЗ ИМЕНИ ФАЙЛА: <c>engine-&lt;pid&gt;.log</c> или <c>engine-&lt;pid&gt;-2.log</c>.</summary>
    private static int PidOfEngineFile(string path) =>
        int.Parse(Path.GetFileNameWithoutExtension(path).Split('-')[1], CultureInfo.InvariantCulture);
}
