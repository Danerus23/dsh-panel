using System.Globalization;
using DshPanel.Backup;
using DshPanel.Isolation;
using DshPanel.Localization;
using DshPanel.Restore;
using DshPanel.Server;
using DshPanel.Settings;
using DshPanel.Shell;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// BAD-DAY B (t6): копия, которой можно верить, и восстановление ПРЕЖНЕГО состояния.
///
/// Проверяется то, что 19.11 стоило владельцу «плохого дня» (..\..\_team\bad-day\scenarii.md):
/// копия, снятая после поломки, выглядела обычной; накат объявлялся успешным без живой проверки;
/// при повреждённом сервере накат не отказывал; полный диск назывался «файлы заняты»; брошенный
/// `.part` жил вечно. Слова сверяются через <see cref="Loc"/> — тест не зависит от языка прогона.
/// </summary>
public class BadDayBTests
{
    // ---- S05: копия после поломки — пометка в описи, в списке и «это не спасение» -----------

    [Fact]
    public void Копия_после_поломки_помечена_в_описи_и_названа_не_спасением()
    {
        var root = TempRoots.For("bad-day-b-broken");

        try
        {
            var (paths, settings) = Fixture(root);
            var session = Path.Combine(paths.DshHome, "sessions", "x", "session.v3.jsonl.zstd");
            Write(session, "{\"turn\":1}\n");

            // Сервер повреждён: запись о версии есть, проверенный набор для неё есть, дерева нет.
            Broken(paths, "0.2.1-rc.2");

            var controller = Controller(paths, settings, engine: null);
            var outcome = controller.CreateCopy(controller.NextArchivePath(), serverRunning: false, shareable: false);

            Assert.True(outcome.Ok, outcome.Summary());

            var manifest = ZipReader.ReadManifestOnly(outcome.Result!.ArchivePath).Manifest;
            Assert.NotNull(manifest);
            Assert.True(manifest!.EngineChecked, "сверка состава не была записана в опись");
            Assert.True(manifest.EngineBroken, "копия после поломки не помечена в описи");
            Assert.True(manifest.EngineMissing > 0);
            Assert.False(string.IsNullOrWhiteSpace(manifest.EngineFirstMissing));

            Assert.Contains(Head("BackupTakenAfterBreakFormat"), outcome.Summary(), StringComparison.Ordinal);
            Assert.Contains(PanelStrings.BackupNotRescueNote, outcome.Summary(), StringComparison.Ordinal);

            // СПИСОК знает те же три факта: по ним таблица копий ставит пометки.
            controller.Refresh();

            var entry = Assert.Single(controller.Entries);
            Assert.True(entry.EngineBroken);
            Assert.True(entry.EngineMissing > 0);

            // ПЛАН при выборе копии говорит прямо: это не спасение, и называет причину.
            // Запись о версии убираем — иначе отказ был бы про НЫНЕШНИЙ повреждённый сервер (S06),
            // а здесь проверяется слово о САМОЙ КОПИИ.
            File.Delete(paths.EngineStateFile);

            var plan = controller.PlanRestore(outcome.Result.ArchivePath, withEngine: false, withPanel: false, withKeys: false);
            Assert.True(plan.Ok, plan.Summary());
            Assert.Contains(plan.Notes, note => note.Contains(Head("BackupTakenAfterBreakFormat"), StringComparison.Ordinal));
            Assert.Contains(PanelStrings.BackupNotRescueNote, plan.Notes);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    [Fact]
    public void Чужой_сервер_помечен_в_описи_и_в_плане()
    {
        var root = TempRoots.For("bad-day-b-foreign");

        try
        {
            var (paths, settings) = Fixture(root);
            Write(Path.Combine(paths.DshHome, "sessions", "x", "session.v3.jsonl.zstd"), "{}\n");

            // Движок лежит ВНЕ папки панели: его ставила не панель и не проверяла.
            var engine = Machine(root, "0.4.0");
            var archive = Path.Combine(
                settings.BackupFolder, BackupNaming.Prefix + "2026-11-19-010000-full.zip");

            var copy = BackupEngine.Run(
                BackupPlanner.Full(paths, settings.ServerWorkingDir, engine),
                new BackupRequest(archive),
                paths,
                engine);

            Assert.True(copy.Ok, copy.Summary());

            var manifest = ZipReader.ReadManifestOnly(archive).Manifest;
            Assert.NotNull(manifest);
            Assert.True(manifest!.EngineForeign, "чужой сервер не помечен в описи");

            var controller = Controller(paths, settings, engine);
            controller.Refresh();
            Assert.True(Assert.Single(controller.Entries).EngineForeign);

            var plan = controller.PlanRestore(archive, withEngine: false, withPanel: false, withKeys: false);
            Assert.Contains(PanelStrings.BackupForeignEngineNote, plan.Notes);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- S06: накат на повреждённом сервере отказывает и не трогает данные -----------------

    [Fact]
    public void Накат_при_повреждённом_сервере_отказывает_и_не_трогает_данные()
    {
        var root = TempRoots.For("bad-day-b-refuse");

        try
        {
            var (paths, settings) = Fixture(root);
            var session = Path.Combine(paths.DshHome, "sessions", "x", "session.v3.jsonl.zstd");
            Write(session, "{\"turn\":1}\n");

            var archive = Path.Combine(settings.BackupFolder, "healthy.zip");
            var copy = BackupEngine.Run(
                BackupPlanner.Full(paths, settings.ServerWorkingDir, engine: null),
                new BackupRequest(archive),
                paths);

            Assert.True(copy.Ok, copy.Summary());

            // Порча: файл сессии удалён, а сервер DSH «повреждён».
            File.Delete(session);
            Broken(paths, "0.2.1-rc.2");

            var plan = RestoreEngine.Plan(archive, paths, settings.ServerWorkingDir, new RestoreOptions());

            Assert.False(plan.Ok, "план собрался на повреждённом сервере");
            Assert.Contains(Head("RestoreEngineBrokenRefusalFormat"), plan.Error, StringComparison.Ordinal);
            Assert.Contains(PanelStrings.RestoreEngineBrokenNote, plan.Notes);

            // ДАННЫЕ НЕ ТРОНУТЫ: план только прочитал архив.
            Assert.False(File.Exists(session), "отказ наката всё-таки записал файл");

            // «После ремонта продолжает»: записи нет — сверять не с чем, и это НЕ повреждение.
            File.Delete(paths.EngineStateFile);

            var after = RestoreEngine.Plan(archive, paths, settings.ServerWorkingDir, new RestoreOptions());
            Assert.True(after.Ok, after.Summary());
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- S07: оборванная копия названа оборванной, а не «не читается» ----------------------

    [Fact]
    public void Оборванная_копия_названа_оборванной()
    {
        var root = TempRoots.For("bad-day-b-truncated");

        try
        {
            var (paths, settings) = Fixture(root);
            Write(Path.Combine(paths.DshHome, "sessions", "x", "session.v3.jsonl.zstd"), "{}\n");

            var archive = Path.Combine(settings.BackupFolder, "cut.zip");
            var copy = BackupEngine.Run(
                BackupPlanner.Full(paths, settings.ServerWorkingDir, engine: null),
                new BackupRequest(archive),
                paths);

            Assert.True(copy.Ok, copy.Summary());

            using (var stream = new FileStream(archive, FileMode.Open, FileAccess.Write))
                stream.SetLength(new FileInfo(archive).Length / 2);

            var plan = RestoreEngine.Plan(archive, paths, settings.ServerWorkingDir, new RestoreOptions());

            Assert.False(plan.Ok);
            Assert.Contains(Head("RestoreArchiveTruncated"), plan.Error, StringComparison.Ordinal);

            var listed = BackupFolder.Inspect(archive);
            Assert.False(listed.Readable);
            Assert.Equal(PanelStrings.RestoreArchiveTruncated, listed.Error);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- S10: брошенный .part назван и убран при чтении папки ------------------------------

    [Fact]
    public void Брошенный_part_назван_и_убран()
    {
        var root = TempRoots.For("bad-day-b-part");

        try
        {
            var (paths, settings) = Fixture(root);

            var name = "dsh2-backup-2026-11-19-010000-full.zip.part";
            var part = Path.Combine(settings.BackupFolder, name);
            Directory.CreateDirectory(settings.BackupFolder);
            File.WriteAllBytes(part, new byte[12345]);

            var controller = Controller(paths, settings, engine: null);
            controller.Refresh();

            Assert.Contains(name, controller.OrphanNote, StringComparison.Ordinal);
            Assert.Contains(BackupFormat.Size(12345), controller.OrphanNote, StringComparison.Ordinal);
            Assert.False(File.Exists(part), "брошенный .part не убран");
            Assert.Empty(controller.Entries);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- S15: живой подъём после наката — три исхода, и «не ответил» не успех ---------------

    [Fact]
    public void Живой_подъём_три_исхода()
    {
        var root = TempRoots.For("bad-day-b-live");

        try
        {
            var (paths, settings) = Fixture(root);
            var (controller, plan) = ReadyToRestore(root, paths, settings);

            // (1) Проба была и сервер не ответил: накат НЕ объявляется успешным.
            controller.LiveCheck = (_, _, _) => new RestoreLiveResult(true, false, 0, "движок молчал");
            var down = controller.RunRestore(plan, false, false, false, serverRunning: false);

            Assert.False(down.Ok, "накат без ответа сервера объявлен успешным");
            Assert.Contains(Head("RestoreDoneServerDownFormat"), down.Error, StringComparison.Ordinal);
            Assert.Contains(PanelStrings.RestoreDoneServerDownNote, down.Result!.Notes);

            // (2) Проба не выполнялась — это отдельный ответ, успех не отменяется.
            controller.LiveCheck = (_, _, _) => RestoreLiveResult.NotAttempted("нет сервера DSH");
            var unverified = controller.RunRestore(plan, false, false, false, serverRunning: false);

            Assert.True(unverified.Ok, unverified.Summary());
            Assert.Contains(PanelStrings.RestoreDoneUnverifiedNote, unverified.Result!.Notes);

            // (3) Ответил — успех называет ВЕРСИЮ сервера, который ответил, а не порт (t7, слова-c:
            // в итоге нужна версия — с ней связано «откроются ли сессии из копии», а номер порта
            // в строке итога ничего не решает).
            controller.LiveCheck = (_, _, _) => new RestoreLiveResult(true, true, 3099, "ответил");
            var up = controller.RunRestore(plan, false, false, false, serverRunning: false);

            Assert.True(up.Ok, up.Summary());

            // Порт в итог больше НЕ попадает — иначе человек прочитал бы его как версию.
            Assert.DoesNotContain(up.Result!.Notes, note => note.Contains("3099", StringComparison.Ordinal));

            // А строка «сервер поднялся и ответил» — есть, и говорит о версии.
            Assert.Contains(
                up.Result!.Notes,
                note => note.Contains("поднялся и ответил", StringComparison.Ordinal));
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- S09: полный диск на накате — своя причина, а не «файлы заняты» --------------------

    [Fact]
    public void Полный_диск_на_накате_называется_своей_причиной()
    {
        var root = TempRoots.For("bad-day-b-nospace");

        try
        {
            var (paths, settings) = Fixture(root);
            var (_, plan) = ReadyToRestore(root, paths, settings);

            // Шов для проверки: настоящее заполнение диска в тесте не изобразить, а код ошибки
            // Windows (112, ERROR_DISK_FULL) — это ровно то, чем кончается запись файла.
            var result = RestoreEngine.Run(
                plan,
                new RestoreOptions(),
                paths,
                engine: null,
                progress: null,
                junction: null,
                createFile: _ => throw new IOException("нет места", unchecked((int)0x80070070)));

            Assert.False(result.Ok);
            Assert.Contains(Head("RestoreNoSpaceFormat"), result.Error, StringComparison.Ordinal);
            Assert.DoesNotContain("держит другая программа", result.Error, StringComparison.Ordinal);

            Assert.True(DiskSpace.IsFull(new IOException("x", unchecked((int)0x80070070))));
            Assert.False(DiskSpace.IsFull(new IOException("x", unchecked((int)0x80070020))));
            Assert.False(DiskSpace.IsFull(new InvalidOperationException()));
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- S08: версия копии не совпала — предлагаем ту же; «нельзя» — словами ---------------

    [Fact]
    public void Версия_копии_не_совпала_и_предлагается_поставить_ту_же()
    {
        var root = TempRoots.For("bad-day-b-version");

        try
        {
            var (paths, settings) = Fixture(root);
            Write(Path.Combine(paths.DshHome, "sessions", "x", "session.v3.jsonl.zstd"), "{}\n");

            var old = Machine(root, "0.1.5-rc.2");
            var archive = Path.Combine(settings.BackupFolder, "old.zip");

            var copy = BackupEngine.Run(
                BackupPlanner.Full(paths, settings.ServerWorkingDir, old),
                new BackupRequest(archive),
                paths,
                old);

            Assert.True(copy.Ok, copy.Summary());

            var fresh = Machine(root, "0.2.1-rc.2");
            var plan = RestoreEngine.Plan(archive, paths, settings.ServerWorkingDir, new RestoreOptions(), fresh);

            Assert.True(plan.VersionDiffers);
            Assert.True(plan.CanInstallCopyVersion, "для 0.1.5-rc.2 есть проверенный набор");
            Assert.Contains(PanelStrings.RestoreVersionInstallNote, plan.Notes);

            // Слова о невидимых сессиях: это главное, чего человек не узнает сам.
            var words = RestoreEngine.VersionNote("0.1.5-rc.2", "0.2.1-rc.2");
            Assert.Contains("прежний сервер DSH может не увидеть", words, StringComparison.OrdinalIgnoreCase);

            // «Нельзя» — тоже причинами: версии 9.9.9 в проверенном наборе нет.
            var strange = Machine(Path.Combine(root, "strange"), "9.9.9");
            var strangeArchive = Path.Combine(settings.BackupFolder, "strange.zip");

            var strangeCopy = BackupEngine.Run(
                BackupPlanner.Full(paths, settings.ServerWorkingDir, strange),
                new BackupRequest(strangeArchive),
                paths,
                strange);

            Assert.True(strangeCopy.Ok, strangeCopy.Summary());

            var strangePlan = RestoreEngine.Plan(
                strangeArchive, paths, settings.ServerWorkingDir, new RestoreOptions(), fresh);

            Assert.False(strangePlan.CanInstallCopyVersion);
            Assert.Contains(PanelStrings.SrvEngineUncheckableNote, strangePlan.Notes);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- S19: «снята, но не проверена» — отдельное слово, и состав сверяется без 7-Zip -----

    [Fact]
    public void Копия_без_7zip_сверена_по_составу_и_не_выдаётся_за_проверенную()
    {
        var root = TempRoots.For("bad-day-b-done");

        try
        {
            var (paths, settings) = Fixture(root);
            Write(Path.Combine(paths.DshHome, "sessions", "x", "session.v3.jsonl.zstd"), "{}\n");

            var archive = Path.Combine(settings.BackupFolder, "unchecked.zip");
            var result = BackupEngine.Run(
                BackupPlanner.Full(paths, settings.ServerWorkingDir, engine: null),
                new BackupRequest(archive, SevenZipPath: ""),
                paths);

            Assert.True(result.Ok, result.Summary());
            Assert.Null(result.Verified);

            // Состав сверен БЕЗ 7-Zip: число файлов в готовом архиве против описи.
            Assert.True(result.CompositionChecked);

            // Сверка — про ДАННЫЕ: столько файлов, сколько записано в описи (сама опись в
            // списке содержимого не значится, хотя лежит записью архива).
            var listed = ZipReader.ReadManifestOnly(archive).Manifest;
            Assert.NotNull(listed);
            Assert.Equal(listed!.Files.Count, result.CompositionFiles);

            // Проверка БЕЗ 7-Zip — это «сверена по составу», а не «проверена»: 7-Zip не было.
            Assert.Contains(Head("BackupDoneCompositionFormat"), result.Summary(), StringComparison.Ordinal);
            Assert.DoesNotContain(Head("BackupDoneCheckedFormat"), result.Summary(), StringComparison.Ordinal);
            Assert.Contains(PanelStrings.BackupNoVerifier, result.Notes);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // Нечего проверять стало и по другой причине — состав не сошёлся: тогда четвёртое слово
    // «Копия снята, но не проверена» и пояснение к нему. Проверяется прямо на записи итога:
    // сборка такого исхода не даёт (свой писатель состав не теряет), а слово обязано быть верным.
    [Fact]
    public void Копия_без_проверки_и_без_состава_говорит_не_проверена()
    {
        var result = new BackupRunResult(
            true, string.Empty, "copy.zip", 10, 3, 10, ZipWriterKind.BuiltIn, "свои",
            TimeSpan.FromSeconds(1), Restricted: false, Verified: null, Notes: Array.Empty<string>());

        Assert.Contains(Head("BackupDoneUncheckedFormat"), result.Summary(), StringComparison.Ordinal);
        Assert.Contains(PanelStrings.BackupDoneUncheckedNote, result.Summary(), StringComparison.Ordinal);
    }

    // ---- S11: вопрос гашения и отказ гашения при накате — свои слова -----------------------

    [Fact]
    public void Вопрос_гашения_при_накате_говорит_про_накат()
    {
        var restore = BackupStopDecisions.Words(BackupPurpose.Restore);

        Assert.Equal(PanelStrings.RestoreStopTitle, restore.Title);
        Assert.Equal(PanelStrings.RestoreStopYes, restore.Stop);
        Assert.Equal(PanelStrings.RestoreStopNo, restore.Live);
        Assert.Equal(PanelStrings.BackupStopCancel, restore.Cancel);
        Assert.Equal(PanelStrings.TipRestoreStopLiveButton, restore.TipLive);

        Assert.Contains("Восстановление не начато", BackupStopDecisions.StopFailedFormat(BackupPurpose.Restore),
            StringComparison.Ordinal);
        Assert.Contains("Копия не снята", BackupStopDecisions.StopFailedFormat(BackupPurpose.Copy),
            StringComparison.Ordinal);

        // Слова копии не подменились: у копии свои подписи.
        var copy = BackupStopDecisions.Words(BackupPurpose.Copy);
        Assert.Equal(PanelStrings.BackupStopTitle, copy.Title);
        Assert.Equal(PanelStrings.BackupStopYes, copy.Stop);
        Assert.NotEqual(restore.Title, copy.Title);
    }

    // ---- helpers ---------------------------------------------------------------------------

    /// <summary>Начало строки словаря без подстановки — тест не зависит от подставленного числа.</summary>
    private static string Head(string key) => Loc.T(key).Split("{0}")[0].Trim();

    private static (AppPaths Paths, PanelSettings Settings) Fixture(string root)
    {
        Directory.CreateDirectory(root);

        var paths = AppPaths.Under(root);
        Directory.CreateDirectory(paths.DshHome);
        Directory.CreateDirectory(paths.StateDir);
        Directory.CreateDirectory(paths.BackupsDir);

        var settings = new PanelSettings
        {
            BackupFolder = Path.Combine(root, "copies"),
            ServerWorkingDir = Path.Combine(root, "projects"),
        };

        Directory.CreateDirectory(settings.BackupFolder);
        Directory.CreateDirectory(settings.ServerWorkingDir);

        return (paths, settings);
    }

    private static BackupController Controller(AppPaths paths, PanelSettings settings, DshEngine? engine) =>
        new(
            paths,
            () => settings,
            allowed: true,
            mayTakeMachineEngineData: true,
            locateEngine: () => engine);

    /// <summary>Копия снята, план собран: с этого места проверяются накат и живой подъём.</summary>
    private static (BackupController Controller, RestorePlan Plan) ReadyToRestore(
        string root, AppPaths paths, PanelSettings settings)
    {
        Write(Path.Combine(paths.DshHome, "sessions", "x", "session.v3.jsonl.zstd"), "{\"turn\":1}\n");
        Write(Path.Combine(paths.DshHome, ".credentials.yaml"), "token: sk-bad-day-b\n");

        var controller = Controller(paths, settings, engine: null);
        var archive = controller.NextArchivePath();
        var copy = controller.CreateCopy(archive, serverRunning: false, shareable: false);

        Assert.True(copy.Ok, copy.Summary());

        // Портим: файл сессии удалён — накату есть что вернуть.
        File.Delete(Path.Combine(paths.DshHome, "sessions", "x", "session.v3.jsonl.zstd"));

        var plan = controller.PlanRestore(archive, withEngine: false, withPanel: false, withKeys: false);
        Assert.True(plan.Ok, plan.Summary());

        return (controller, plan);
    }

    /// <summary>Запись «что стоит» с известной версией, дерева нет: сервер повреждён (S01).</summary>
    private static void Broken(AppPaths paths, string version)
    {
        Directory.CreateDirectory(paths.StateDir);

        var record = new EngineInstallRecord(version, string.Empty, string.Empty, string.Empty, NodeOurs: false);
        Assert.True(record.Write(paths.EngineStateFile, out var why), why);
    }

    /// <summary>Подставной сервер DSH ВНЕ папки панели: версия читается из package.json.</summary>
    private static DshEngine Machine(string root, string version)
    {
        var npm = Path.Combine(root, "machine", "npm");
        var dsh = Path.Combine(npm, "node_modules", "@deepseek-ai", "dsh");

        Write(Path.Combine(dsh, "lib", "bin.js"), "// machine engine\n");
        Write(Path.Combine(dsh, "package.json"), $"{{\"name\":\"@deepseek-ai/dsh\",\"version\":\"{version}\"}}\n");
        Write(Path.Combine(root, "machine", "nodejs", "node.exe"), "MZ\n");

        return new DshEngine(Path.Combine(root, "machine", "nodejs", "node.exe"),
            Path.Combine(dsh, "lib", "bin.js"));
    }

    private static void Write(string path, string text)
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

        File.WriteAllText(path, text);
    }
}
