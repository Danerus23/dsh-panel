using DshPanel.Backup;
using DshPanel.Headless;
using DshPanel.Isolation;
using DshPanel.Restore;
using DshPanel.Server;
using DshPanel.Settings;
using DshPanel.Shell;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ИЗОЛЯЦИЯ НАКАТА И МЕЛОЧИ СТЕНДА t24 (t26): F1 — рабочая папка и каталоги ключей вне корня;
/// F2 — не-zip человеческими словами; F3 — версия без движка в копии; F4 — код отказа политики;
/// F5 — headless-режимы ищут движок той же дверью, что окно.
///
/// Живое доказательство F1 до правки (..\..\_team\bad-day\bad-day-run.md §4): `--run-root …\wf-restore
/// --restore` разложил `wf\projects` по пути ИЗ ОПИСИ, вне корня. Здесь тот же случай проверяется
/// без окна и без диска владельца: два временных корня, копия из первого, накат во второй.
/// </summary>
public class IsolationRepairTests
{
    // ---- F1: рабочая папка ----------------------------------------------------------------

    [Fact]
    public void Изолированный_накат_не_пишет_рабочую_папку_вне_корня()
    {
        var source = TempRoots.For("bad-day-f1-src");
        var isolated = TempRoots.For("bad-day-f1-iso");

        try
        {
            var (sourcePaths, sourceWork, archive) = CopyWithWorkingFolder(source);
            var outside = sourceWork; // записанный в описи путь — вне корня изолированного прогона

            var (isoPaths, isoWork) = Isolated(isolated, "проекты-прогона");
            var options = new RestoreOptions(ConfineToRunRoot: true);

            var plan = RestoreEngine.Plan(archive, isoPaths, isoWork, options);
            Assert.True(plan.Ok, plan.Summary());

            var group = plan.Groups.Single(g => g.Kind == BackupRootKinds.WorkingFolder);
            Assert.False(group.Selected, "изолированный накат выбрал рабочую папку вне корня");
            Assert.Contains(OutsideRootHead, group.Note, StringComparison.Ordinal);

            // Снаружи НИЧЕГО не создаётся: рабочую папку источника убираем и смотрим, что она не вернулась.
            Directory.Delete(outside, recursive: true);

            var result = RestoreEngine.Run(plan, options, isoPaths);

            Assert.True(result.Ok, result.Summary());
            Assert.False(Directory.Exists(outside), "изолированный накат создал рабочую папку вне корня");
            Assert.NotEmpty(result.Restored);

            // Внутри корня данные легли: отказ касается только цели вне корня.
            Assert.True(File.Exists(Path.Combine(isoPaths.DshHome, "sessions", "x", "session.v3.jsonl.zstd")));
        }
        finally
        {
            TempRoots.Remove(source);
            TempRoots.Remove(isolated);
        }
    }

    [Fact]
    public void Изолированный_накат_раскладывает_рабочую_папку_внутри_корня()
    {
        var root = TempRoots.For("bad-day-f1-inside");

        try
        {
            var (paths, work, archive) = CopyWithWorkingFolder(root);
            var file = Path.Combine(work, "proj", "src", "a.txt");
            Assert.True(File.Exists(file));

            File.Delete(file);
            Directory.Delete(work, recursive: true);

            var options = new RestoreOptions(ConfineToRunRoot: true);
            var plan = RestoreEngine.Plan(archive, paths, work, options);

            var group = plan.Groups.Single(g => g.Kind == BackupRootKinds.WorkingFolder);
            Assert.True(group.Selected, "цель внутри корня обязана раскладываться: " + group.Note);

            var result = RestoreEngine.Run(plan, options, paths);

            Assert.True(result.Ok, result.Summary());
            Assert.True(File.Exists(file), "рабочая папка внутри корня не вернулась");
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    [Fact]
    public void Изолированный_накат_не_пишет_ключи_вне_корня()
    {
        var source = TempRoots.For("bad-day-f1-keys-src");
        var isolated = TempRoots.For("bad-day-f1-keys-iso");

        try
        {
            var (sourcePaths, sourceWork) = Fixture(source, "проекты-источника");
            var outsideKeys = Path.Combine(source, "outside-keys");
            Write(Path.Combine(outsideKeys, "secret.txt"), "ключ\n");

            var archive = Path.Combine(source, "keys.zip");
            var plan = BackupPlanner.Full(
                sourcePaths, sourceWork, withKeys: true, keyDirectories: new[] { outsideKeys });

            var copy = BackupEngine.Run(plan, new BackupRequest(archive), sourcePaths);
            Assert.True(copy.Ok, copy.Summary());

            var (isoPaths, isoWork) = Isolated(isolated, "проекты-прогона");
            var options = new RestoreOptions(WithKeys: true, ConfineToRunRoot: true);

            var restorePlan = RestoreEngine.Plan(archive, isoPaths, isoWork, options);
            var group = restorePlan.Groups.Single(g => g.Kind == BackupRootKinds.KeyRing);

            Assert.False(group.Selected, "изолированный накат выбрал каталог ключей вне корня");
            Assert.Contains(OutsideRootHead, group.Note, StringComparison.Ordinal);

            File.Delete(Path.Combine(outsideKeys, "secret.txt"));
            var result = RestoreEngine.Run(restorePlan, options, isoPaths);

            Assert.True(result.Ok, result.Summary());
            Assert.False(File.Exists(Path.Combine(outsideKeys, "secret.txt")),
                "изолированный накат записал ключи вне корня");
        }
        finally
        {
            TempRoots.Remove(source);
            TempRoots.Remove(isolated);
        }
    }

    // ---- F2: не-zip человеческими словами -------------------------------------------------

    [Fact]
    public void Не_zip_называется_человеческими_словами()
    {
        var root = TempRoots.For("bad-day-f2");

        try
        {
            var (paths, work) = Fixture(root, "проекты");
            var notArchive = Path.Combine(root, "not-a-copy.zip");
            File.WriteAllText(notArchive, "это текст, а не архив\n");

            var plan = RestoreEngine.Plan(notArchive, paths, work, new RestoreOptions());

            Assert.False(plan.Ok);

            // Человеческие слова из словаря: «архив без списка содержимого копии панели — «файл»».
            // Технической причины (имени исключения) в строке быть не должно.
            var head = PanelStrings.RestoreManifestMissingFormat.Split("{0}")[0].Trim();
            Assert.Contains(head, plan.Error, StringComparison.Ordinal);
            Assert.DoesNotContain("InvalidData", plan.Error, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("End of Central Directory", plan.Error, StringComparison.OrdinalIgnoreCase);

            // Тот же класс — в списке копий, а не техническая причина.
            var listed = BackupFolder.Inspect(notArchive);
            Assert.Contains(head, listed.Error, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- F3: версия без движка в копии -----------------------------------------------------

    [Fact]
    public void Копия_без_движка_не_пишет_версию_движка()
    {
        var root = TempRoots.For("bad-day-f3");
        var machine = TempRoots.For("bad-day-f3-machine");

        try
        {
            var (paths, work) = Fixture(root, "проекты");
            var engine = MachineEngine(machine, "0.2.1-rc.2");

            // Машинная установка без права: движка в копии не будет, а версия его — была бы ложью.
            var plan = BackupPlanner.Full(paths, work, engine, mayTakeMachineEngineData: false);
            var archive = Path.Combine(root, "thin.zip");
            var copy = BackupEngine.Run(plan, new BackupRequest(archive), paths, engine);

            Assert.True(copy.Ok, copy.Summary());

            var manifest = ZipReader.ReadManifestOnly(archive).Manifest;
            Assert.NotNull(manifest);
            Assert.False(manifest!.WithEngine, "движок попал в копию без права");
            Assert.False(manifest.Versions.ContainsKey("dsh"), "версия движка записана, хотя движка в копии нет");

            // Накат читает «движка в копии нет», а не «та же версия, что стоит сейчас».
            var copyVersion = manifest.Versions.TryGetValue("dsh", out var version) ? version : string.Empty;
            Assert.Equal(PanelStrings.RestoreVersionUnknown, RestoreEngine.VersionNote(copyVersion, "0.2.1-rc.2"));
        }
        finally
        {
            TempRoots.Remove(root);
            TempRoots.Remove(machine);
        }
    }

    // ---- F4: отказ политики — код 2, а не 1 ------------------------------------------------

    [Fact]
    public void Отказ_политики_в_headless_отдаёт_код_2_и_ничего_не_создаёт()
    {
        var root = TempRoots.For("bad-day-f4");

        try
        {
            var (paths, _) = Fixture(root, "проекты");
            var store = new SettingsStore(paths.SettingsFile);
            var settings = SettingsStore.Clean(store.Load().Settings);
            settings.BackupWithKeys = true;
            Assert.True(store.Save(settings));

            var context = RunContext.Create(RunRequest.Parse(new[] { "--run-root", root }, _ => null));
            var folder = Path.Combine(root, "copies-shareable");

            var code = HeadlessRun.Run(new[] { "--backup", folder, "--shareable" }, context: context);

            Assert.Equal(2, code);
            Assert.False(Directory.Exists(folder), "отказ политики создал папку копий");
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- F5: headless ищет движок той же дверью, что окно ----------------------------------

    [Fact]
    public void Headless_копия_видит_свой_движок_под_корнем()
    {
        var root = TempRoots.For("bad-day-f5");

        try
        {
            var (paths, work) = Fixture(root, "проекты");
            var engine = OwnEngineUnder(paths, "0.2.1-rc.2");

            Assert.True(BackupPlanner.IsInside(engine.BinPath, paths.Root));

            var context = RunContext.Create(RunRequest.Parse(new[] { "--run-root", root }, _ => null));
            var folder = Path.Combine(root, "copies");

            var output = new StringWriter();
            var console = Console.Out;
            Console.SetOut(output);
            int code;
            try { code = HeadlessRun.Run(new[] { "--backup", folder }, context: context); }
            finally { Console.SetOut(console); }

            Assert.True(code == 0, "headless-копия отказала: " + output);

            var archive = Assert.Single(Directory.GetFiles(folder, "*.zip"));
            var manifest = ZipReader.ReadManifestOnly(archive).Manifest;

            Assert.NotNull(manifest);
            Assert.True(manifest!.WithEngine, "свой движок под корнем не попал в копию");
            Assert.False(manifest.EngineForeign, "свой движок назван чужим");
            Assert.Equal("0.2.1-rc.2", manifest.Versions["dsh"]);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    [Fact]
    public void Headless_дверь_движка_та_же_что_у_окна()
    {
        var root = TempRoots.For("bad-day-f5-door");

        try
        {
            var (paths, _) = Fixture(root, "проекты");
            var expected = OwnEngineUnder(paths, "0.2.1-rc.2");

            var found = HeadlessRun.LocateEngine(paths);

            Assert.NotNull(found);
            Assert.Equal(expected.BinPath, found!.BinPath);
            Assert.True(BackupPlanner.IsInside(found.BinPath, paths.Root),
                "headless нашёл движок вне корня — значит смотрел машинной дверью");
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// СЛОВАРИ РАЗБИРАЮТСЯ СТРОГИМ ЧТЕНИЕМ (t26): лояльный разбор в проверке пропустил
    /// висячую запятую в конце файла, и в собранной панели ВСЕ строки стали именами ключей
    /// (`--lang-selftest` показал 0 ключей). Строгий System.Text.Json ловит это до прогона.
    /// </summary>
    [Fact]
    public void Словари_разбираются_строгим_чтением()
    {
        var folder = Path.Combine(RepositoryRoot(), "src", "DshPanel", "Localization");

        foreach (var language in new[] { "ru", "en", "zh" })
        {
            var path = Path.Combine(folder, language + ".json");
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            Assert.True(document.RootElement.EnumerateObject().Count() > 1000,
                $"{language}.json разобрался в пустой словарь");
        }
    }
    // ---- F-a: слово о двух именах групп ----------------------------------------------------

    [Fact]
    public void Слово_о_двух_именах_групп_говорит_про_хвост_а_не_про_переименование()
    {
        foreach (var language in DshPanel.Localization.Loc.Known)
        {
            var text = DshPanel.Localization.Loc.TIn(language, "BackupSameGroupNameFormat");

            Assert.Contains("-2", text, StringComparison.Ordinal);
            Assert.DoesNotContain("переимен", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("renam", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("重命名", text, StringComparison.Ordinal);
            Assert.DoesNotContain("смеш", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("mix", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("混", text, StringComparison.Ordinal);
        }
    }

    // ---- F-b: изоляция не опрашивает порт владельца ----------------------------------------

    [Fact]
    public void Порт_владельца_в_изоляции_заменяется_свободным()
    {
        var freed = 0;

        Assert.NotEqual(ServerDecisions.OwnerPort, ServerDecisions.ProbePort(ServerDecisions.OwnerPort, isolated: true, () => 45678));
        Assert.Equal(45678, ServerDecisions.ProbePort(ServerDecisions.OwnerPort, isolated: true, () => 45678));
        Assert.Equal(45678, ServerDecisions.ProbePort(0, isolated: true, () => 45678));

        // Свой порт (не порт владельца) остаётся как есть — в изоляции он тоже свой.
        Assert.Equal(3081, ServerDecisions.ProbePort(3081, isolated: true, () => freed++));

        // Обычный запуск не трогаем: там порт владельца законен.
        Assert.Equal(ServerDecisions.OwnerPort, ServerDecisions.ProbePort(ServerDecisions.OwnerPort, isolated: false, () => 45678));
    }

    [Fact]
    public void Изолированная_копия_не_опрашивает_порт_владельца()
    {
        var root = TempRoots.For("bad-day-f-b");

        try
        {
            var (paths, work) = Fixture(root, "проекты");

            // Проба отвечает «на 3080 работает сервер». Если бы изоляция спрашивала 3080,
            // копия получила бы оговорку «снята на ходу» — это и есть дефект F-b.
            var probe = new ServerProbe(
                ListenerPid: _ => 4242,
                Listeners: () => new[] { new PortTable.Listener(ServerDecisions.OwnerPort, 4242) },
                // Командная строка — настоящая форма DSH: разведка признаёт только её
                // (имя образа node + путь `@deepseek-ai/dsh/lib/bin.js` + порт).
                CommandLine: port =>
                    $"node C:\\npm\\node_modules\\@deepseek-ai\\dsh\\lib\\bin.js --port {port}",
                ProcessName: _ => "node",
                StartTicks: _ => 1,
                AnswersFingerprint: _ => true);

            var context = RunContext.Create(RunRequest.Parse(new[] { "--run-root", root }, _ => null));
            var folder = Path.Combine(root, "copies");

            var output = new StringWriter();
            var console = Console.Out;
            Console.SetOut(output);
            int code;
            try { code = HeadlessRun.Run(new[] { "--backup", folder }, probe, context: context); }
            finally { Console.SetOut(console); }

            Assert.True(code == 0, "headless-копия отказала: " + output);

            // ГЛАВНОЕ ДОКАЗАТЕЛЬСТВО — САМ ОТЧЁТ: прогон обязан назвать, что порт владельца
            // не опрашивается, и спросить СВОЙ порт. Прежде здесь было «порт этого прогона: 3080»
            // и копия помечалась «снята на ходу» ответом чужого сервера (t29, F-b).
            var text = output.ToString();
            Assert.Contains("не опрашивается", text, StringComparison.Ordinal);
            Assert.Contains($"порт владельца ({ServerDecisions.OwnerPort}", text, StringComparison.Ordinal);

            var portLine = text.Split('\n').First(line => line.Contains("порт этого прогона", StringComparison.Ordinal));
            Assert.DoesNotContain($": {ServerDecisions.OwnerPort} ", portLine, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }
    // ---- DEF-214/217/212 (волна «долги + баланс») --------------------------------------

    [Fact]
    public void Имя_архива_следует_составу_копии()
    {
        var root = TempRoots.For("bad-day-214-name");

        try
        {
            var (paths, work) = Fixture(root, "проекты");
            var settings = new PanelSettings
            {
                BackupFolder = paths.BackupsDir,
                ServerWorkingDir = work,
            };

            BackupController Controller(Func<DshEngine?> engine) => new(
                paths, () => settings, allowed: true, mayTakeMachineEngineData: false,
                locateEngine: engine,
                clock: () => new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.Zero),
                confineToRunRoot: true);

            // ДВИЖКА НЕТ — копия тонкая, и имя обязано сказать «тонкая», а не «-full» (DEF-214).
            var thin = Controller(() => null).NextArchivePath();
            Assert.Equal("dsh2-backup-2026-11-19-100000-thin.zip", Path.GetFileName(thin));

            // СВОЙ движок под корнем — копия с движком, имя «-full»: одно правило, два исхода.
            var engine = OwnEngineUnder(paths, "0.2.1-rc.2");
            var full = Controller(() => engine).NextArchivePath();
            Assert.Equal("dsh2-backup-2026-11-19-100000-full.zip", Path.GetFileName(full));
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    [Fact]
    public void Встроенный_движок_в_группе_панели_пишет_версию_из_замка()
    {
        var root = TempRoots.For("bad-day-217-panel-engine");
        var machine = TempRoots.For("bad-day-217-node");
        var archiveRoot = TempRoots.For("bad-day-217-copy");

        try
        {
            var (paths, work) = Fixture(root, "проекты");
            const string version = "0.2.1-rc.2";

            // СВОЙ движок лежит ВНУТРИ корня (группа панели), а Node — ВНЕ корня: машинный без
            // права не берётся, поэтому отдельной группы движка в плане НЕТ (как в S01 bad-day).
            var dsh = Path.Combine(
                OwnEngine.VersionDir(paths.EngineDir, version), "node_modules", "@deepseek-ai", "dsh");
            Write(Path.Combine(dsh, "lib", "bin.js"), "// own\n");

            // Version in package.json is deliberately wrong: the version must come from the LOCK.
            Write(Path.Combine(dsh, "package.json"), "{\"version\":\"9.9.9\"}\n");
            var node = Path.Combine(machine, "node.exe");
            Write(node, "MZ\n");
            var engine = new DshEngine(node, Path.Combine(dsh, "lib", "bin.js"));

            var plan = BackupPlanner.Full(paths, work, engine, mayTakeMachineEngineData: false);
            Assert.DoesNotContain(plan.Roots, root => BackupRootKinds.IsEngine(root.Kind));

            var archive = Path.Combine(archiveRoot, "embedded.zip");
            var copy = BackupEngine.Run(plan, new BackupRequest(archive), paths, engine);
            Assert.True(copy.Ok, copy.Summary());

            var manifest = ZipReader.ReadManifestOnly(archive).Manifest;
            Assert.NotNull(manifest);
            // Отдельной группы движка нет (флаг WithEngine — про группу), но файлы движка в копии
            // есть: версия обязана быть в описи (DEF-217).
            Assert.Equal(version, manifest.Versions["dsh"]);

            // Накат читает ту же версию и говорит «та же», а не «не записана».
            Assert.Equal(
                string.Format(
                    System.Globalization.CultureInfo.CurrentCulture,
                    PanelStrings.RestoreVersionSameFormat, version),
                RestoreEngine.VersionNote(manifest.Versions["dsh"], version));
        }
        finally
        {
            TempRoots.Remove(root);
            TempRoots.Remove(machine);
            TempRoots.Remove(archiveRoot);
        }
    }

    [Fact]
    public void Headless_копия_называет_и_убирает_брошенный_part()
    {
        var root = TempRoots.For("bad-day-f6-part");

        try
        {
            _ = Fixture(root, "проекты");
            var context = RunContext.Create(RunRequest.Parse(new[] { "--run-root", root }, _ => null));
            var folder = Path.Combine(root, "copies");
            Directory.CreateDirectory(folder);

            var stray = Path.Combine(folder, "dsh2-backup-2026-11-19-100000-full.zip.part");
            File.WriteAllText(stray, "недоделанная копия\n");

            var probe = new ServerProbe(
                ListenerPid: _ => 0,
                Listeners: () => Array.Empty<PortTable.Listener>(),
                CommandLine: _ => string.Empty,
                ProcessName: _ => string.Empty,
                StartTicks: _ => 0,
                AnswersFingerprint: _ => false);

            var output = new StringWriter();
            var console = Console.Out;
            int code;
            Console.SetOut(output);
            try { code = HeadlessRun.Run(new[] { "--backup", folder }, probe, context: context); }
            finally { Console.SetOut(console); }

            var text = output.ToString();
            Assert.True(code == 0, "headless-копия отказала: " + text);

            // БРОШЕННЫЙ .part НАЗВАН В ОТЧЁТЕ (журнал) И УБРАН ДО НАЧАЛА КОПИИ (DEF-212).
            Assert.Contains(Path.GetFileName(stray), text, StringComparison.Ordinal);
            Assert.False(File.Exists(stray), "брошенный .part остался на диске");
            Assert.Empty(Directory.GetFiles(folder, "*.part"));
            Assert.Single(Directory.GetFiles(folder, "*.zip"));
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// ГАРД ИЗОЛЯЦИИ ПОСЛЕ ИНЦИДЕНТА t14: headless-копия зовёт Refresh/SweepParts ТОЛЬКО по
    /// пути `--backup`; папка копий из настроек (sentinel) НЕ читается и НЕ трогается.
    ///
    /// Sentinel — подставной каталог под ВРЕМЕННЫМ корнем прогона (не живые «Документы»
    /// владельца): в нём лежит `.part`-маркер и чужая копия. Если бы `Refresh` шёл по
    /// `settings.BackupFolder`, маркер был бы назван в отчёте и убран; тест требует обратного —
    /// маркер цел, содержимое и список файлов не изменились, отчёт его не называет, а
    /// `.part` пути `--backup` назван и убран. Мутация «вернуть Refresh по настройке» красна.
    /// </summary>
    [Fact]
    public void Headless_копия_чистит_только_путь_backup_а_папку_из_настроек_не_читает()
    {
        var root = TempRoots.For("bad-day-t20-guard");

        try
        {
            var (paths, work) = Fixture(root, "проекты");

            // SENTINEL — ПОДСТАВНАЯ папка копий, НЕ «Документы» владельца: всё под временным
            // корнем прогона, сносится TempRoots.Remove. В ней два маркера: .part и архив.
            var sentinel = Path.Combine(root, "sentinel-owner-backups");
            Directory.CreateDirectory(sentinel);
            var sentinelPart = Path.Combine(sentinel, "owner-sentinel.zip.part");
            const string marker = "чужой .part: его нельзя ни называть, ни убирать\n";
            File.WriteAllText(sentinelPart, marker);
            var sentinelArchive = Path.Combine(sentinel, "старая-копия.zip");
            File.WriteAllText(sentinelArchive, "чужая копия\n");
            var sentinelSeenAt = Directory.GetLastWriteTimeUtc(sentinel);
            var sentinelFiles = Directory.GetFiles(sentinel).OrderBy(x => x, StringComparer.Ordinal).ToArray();

            // НАСТРОЙКИ ПРОГОНА: папка копий по умолчанию — sentinel (как у владельца — его папка).
            var store = new SettingsStore(paths.SettingsFile);
            Assert.True(
                store.Save(new PanelSettings { BackupFolder = sentinel, ServerWorkingDir = work }),
                "настройки прогона не записались");
            var loaded = new SettingsStore(paths.SettingsFile).Load();
            Assert.True(loaded.Ok);
            Assert.Equal(sentinel, loaded.Settings.BackupFolder);

            var context = RunContext.Create(RunRequest.Parse(new[] { "--run-root", root }, _ => null));
            var folder = Path.Combine(root, "copies");
            Directory.CreateDirectory(folder);
            var stray = Path.Combine(folder, "dsh2-backup-2026-11-19-100000-full.zip.part");
            File.WriteAllText(stray, "недоделанная копия\n");

            var probe = new ServerProbe(
                ListenerPid: _ => 0,
                Listeners: () => Array.Empty<PortTable.Listener>(),
                CommandLine: _ => string.Empty,
                ProcessName: _ => string.Empty,
                StartTicks: _ => 0,
                AnswersFingerprint: _ => false);

            var output = new StringWriter();
            var console = Console.Out;
            int code;
            Console.SetOut(output);
            try { code = HeadlessRun.Run(new[] { "--backup", folder }, probe, context: context); }
            finally { Console.SetOut(console); }

            var text = output.ToString();
            Assert.True(code == 0, "headless-копия отказала: " + text);

            // ПУТЬ `--backup` ОБСЛУЖЕН: свой .part назван и убран, копия легла туда же.
            Assert.Contains(Path.GetFileName(stray), text, StringComparison.Ordinal);
            Assert.False(File.Exists(stray), "брошенный .part пути --backup остался");
            Assert.Empty(Directory.GetFiles(folder, "*.part"));
            Assert.Single(Directory.GetFiles(folder, "*.zip"));

            // ПАПКА ИЗ НАСТРОЕК НЕ ЧИТАЛАСЬ И НЕ ТРОГАЛАСЬ: маркеры целы, список тот же,
            // время каталога то же, отчёт её не называет.
            Assert.True(File.Exists(sentinelPart), "sentinel .part убран: Refresh/SweepParts шёл по settings.BackupFolder");
            Assert.Equal(marker, File.ReadAllText(sentinelPart));
            Assert.True(File.Exists(sentinelArchive), "sentinel-архив исчез");
            Assert.Equal(sentinelFiles, Directory.GetFiles(sentinel).OrderBy(x => x, StringComparer.Ordinal).ToArray());
            Assert.Equal(sentinelSeenAt, Directory.GetLastWriteTimeUtc(sentinel));
            Assert.DoesNotContain(Path.GetFileName(sentinelPart), text, StringComparison.Ordinal);
            Assert.DoesNotContain(sentinelArchive, text, StringComparison.Ordinal);
            Assert.DoesNotContain(sentinel, text, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }


    // ---- helpers ---------------------------------------------------------------------------

    private static (AppPaths Paths, string Work) Fixture(string root, string workName)
    {
        Directory.CreateDirectory(root);

        var paths = AppPaths.Under(root);
        Directory.CreateDirectory(paths.DshHome);
        Directory.CreateDirectory(paths.StateDir);

        var work = Path.Combine(root, workName);
        Directory.CreateDirectory(work);

        Write(Path.Combine(paths.DshHome, "sessions", "x", "session.v3.jsonl.zstd"), "{\"turn\":1}\n");
        Write(Path.Combine(work, "proj", "src", "a.txt"), "alpha\n");

        return (paths, work);
    }

    /// <summary>Корень изолированного прогона: свои пути и своя рабочая папка.</summary>
    private static (AppPaths Paths, string Work) Isolated(string root, string workName)
    {
        var (paths, work) = Fixture(root, workName);
        Directory.CreateDirectory(paths.BackupsDir);
        return (paths, work);
    }

    /// <summary>Копия, в описи которой рабочая папка лежит по записанному пути.</summary>
    private static (AppPaths Paths, string Work, string Archive) CopyWithWorkingFolder(string root)
    {
        var (paths, work) = Isolated(root, "wf\\projects");
        var archive = Path.Combine(root, "copy.zip");

        var copy = BackupEngine.Run(BackupPlanner.Full(paths, work), new BackupRequest(archive), paths);
        Assert.True(copy.Ok, copy.Summary());

        return (paths, work, archive);
    }

    /// <summary>Подставной движок ВНЕ корня прогона: версия читается из package.json.</summary>
    private static DshEngine MachineEngine(string root, string version)
    {
        var npm = Path.Combine(root, "machine", "npm");
        var dsh = Path.Combine(npm, "node_modules", "@deepseek-ai", "dsh");

        Write(Path.Combine(dsh, "lib", "bin.js"), "// machine\n");
        Write(Path.Combine(dsh, "package.json"), $"{{\"version\":\"{version}\"}}\n");
        Write(Path.Combine(root, "machine", "nodejs", "node.exe"), "MZ\n");

        return new DshEngine(Path.Combine(root, "machine", "nodejs", "node.exe"),
            Path.Combine(dsh, "lib", "bin.js"));
    }

    /// <summary>СВОЙ движок под корнем прогона + запись state\engine.json (как у панели).</summary>
    private static DshEngine OwnEngineUnder(AppPaths paths, string version)
    {
        var folder = OwnEngine.VersionDir(paths.EngineDir, version);
        var dsh = Path.Combine(folder, "node_modules", "@deepseek-ai", "dsh");

        Write(Path.Combine(dsh, "lib", "bin.js"), "// own\n");
        Write(Path.Combine(dsh, "package.json"), $"{{\"version\":\"{version}\"}}\n");

        // СВОЙ Node — тоже под корнем: машинный («C:\Program Files\nodejs») законно не берётся
        // в изолированную копию, и тогда движок не попал бы в неё по правилу, а не по дефекту.
        var node = Path.Combine(paths.NodeDir, version, "node.exe");
        Write(node, "MZ\n");
        Directory.CreateDirectory(paths.StateDir);

        var record = new EngineInstallRecord(version, string.Empty, string.Empty, node, NodeOurs: true);
        Assert.True(record.Write(paths.EngineStateFile, out var why), why);

        var bin = OwnEngine.BinPath(paths.EngineDir, version);
        return new DshEngine(node, bin);
    }

    /// <summary>Начало строки «цель вне корня» без подстановки — тест не зависит от языка прогона.</summary>
    private static string OutsideRootHead => PanelStrings.RestoreEngineOutsideRootFormat.Split("{0}")[0].Trim();

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DshPanel.slnx")))
            directory = directory.Parent;

        Assert.NotNull(directory);
        return directory!.FullName;
    }

    private static void Write(string path, string text)
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

        File.WriteAllText(path, text);
    }
}
