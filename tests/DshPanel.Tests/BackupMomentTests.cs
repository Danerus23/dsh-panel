using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using DshPanel.Backup;
using DshPanel.Localization;
using DshPanel.Restore;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// DEF-252: ВРЕМЯ КОПИИ В ПЛАТИКЕ ИТОГА — ТО ЖЕ, ЧТО В СПИСКЕ.
///
/// **От какого случая.** В списке копия называлась временем НаЧАЛА съёмки (05.12.2026 01:00 —
/// опись архива, <see cref="BackupEntry.CreatedAt"/>), а в плашке «Копия снята» — временем файла
/// (01:04, конец записи архива, mtime). Оба числа настоящие, но это два разных момента об одной
/// копии, и владелец видел оба на одном кадре.
///
/// **Что теперь.** Плашка берёт время у ЗАПИСИ КОПИИ — того же <see cref="BackupEntry.CreatedAt"/>
/// из описи, что и список; mtime файла на экран не выходит вовсе. Один источник правды:
/// <see cref="BackupTableView.Moment"/>(entry) — та же строка, что в списке.
///
/// **Мутация H6** «вернуть mtime файла» (плашка снова берёт `FileInfo(archive).LastWriteTime`) —
/// красная: в описи 01:00, у файла 01:04, и строка плашки разойдётся с `Moment(entry)`.
/// </summary>
public sealed class BackupMomentTests
{
    /// <summary>Настоящий zip с описью — иначе проверялось бы чтение несуществующего файла.</summary>
    private static string WriteArchive(string folder, string name, string createdAt)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);

        var manifest = new BackupManifest
        {
            CreatedAt = createdAt,
            WithEngine = true,
            WithSessions = true,
            WithCredentials = true,
            TotalFiles = 12,
            TotalBytes = 4096,
        };

        using var zip = new ZipArchive(File.Open(path, FileMode.Create), ZipArchiveMode.Create);

        var entry = zip.CreateEntry("manifest.json");
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(JsonSerializer.Serialize(manifest, BackupManifest.WriteOptions));

        return path;
    }

    /// <summary>Дождаться состояния, прокручивая очередь диспетчера (без «поспи и проверь»).</summary>
    private static bool WaitFor(Func<bool> condition, int millis = 15_000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(millis);

        while (!condition() && DateTime.UtcNow < until)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        return condition();
    }

    [AvaloniaFact]
    public void DEF252_время_плашки_итога_равно_моменту_записи_копии()
    {
        var root = TempRoots.For("backup-moment");

        try
        {
            Directory.CreateDirectory(root);

            var archive = WriteArchive(root, "dsh2-backup-2026-12-05-010000-full.zip", "2026-12-05 01:00:00");

            // MTOM ФАЙЛА — ДРУГОЙ МОМЕНТ (конец записи архива), как в живом случае 05.12.2026:
            // в описи 01:00, у файла 01:04. Если плашка снова начнёт читать mtime — тест покраснеет.
            var fileTime = new DateTime(2026, 12, 5, 1, 4, 0, DateTimeKind.Local);
            File.SetLastWriteTime(archive, fileTime);
            Assert.Equal(fileTime, File.GetLastWriteTime(archive));

            var entry = BackupFolder.Inspect(archive);
            Assert.Equal(new DateTime(2026, 12, 5, 1, 0, 0), entry.CreatedAt);
            Assert.Equal(archive, entry.Path, StringComparer.OrdinalIgnoreCase);

            var backups = new MomentBackups(root) { Archive = archive };

            var window = new BackupWindow();
            window.Attach(backups);
            window.Show();
            PanelTestStand.Settle();

            try
            {
                window.FindControl<Button>("CreateButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                // ПЛАШКА ИТОГА: ждём видимое состояние (DEF-340), затем сверяем строку.
                Assert.True(
                    WaitFor(() => !window.Busy
                        && window.FindControl<Border>("CopyResultPanel")!.IsVisible
                        && window.CopyResultLine.Length > 0),
                    "плашка итога копии не показана");

                var line = window.CopyResultLine;

                // ВРЕМЯ В ПЛАТИКЕ = ВРЕМЯ В СПИСКЕ: один источник правды — запись копии (опись).
                Assert.Contains(BackupTableView.Moment(entry), line, StringComparison.Ordinal);

                // И ЭТО НЕ MTOM ФАЙЛА: два момента в этом случае действительно разные.
                Assert.NotEqual(BackupTableView.Moment(entry), DateText.DateAndTime(fileTime));
                Assert.DoesNotContain(DateText.DateAndTime(fileTime), line, StringComparison.Ordinal);
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>Подставная дверь копий: папка и список — настоящие (BackupFolder.List), съёмка — нет.</summary>
    private sealed class MomentBackups : IBackupControl
    {
        private readonly string _folder;

        public MomentBackups(string folder) => _folder = folder;

        /// <summary>Путь, который «сняла» копия (настоящий архив с описью в папке).</summary>
        public string Archive { get; set; } = string.Empty;

        public IReadOnlyList<BackupEntry> Entries { get; private set; } = Array.Empty<BackupEntry>();

        public string Folder => _folder;

        public bool FolderFromDefault => true;

        public bool Writable => true;

        public string ListProblem => string.Empty;

        public string OrphanNote => string.Empty;

        public string InstalledEngineVersion => "0.2.1-rc.2";

        public bool WithKeys => false;

        public bool CanChangeComposition => true;

        public BackupScope Scope => BackupScope.Auto;

        public IReadOnlyList<string> ExtraExclusions => Array.Empty<string>();

        public bool SetScope(BackupScope scope) => true;

        public bool SetExtraExclusions(IReadOnlyList<string> names) => true;

        public BackupEstimate Estimate(BackupScope scope) => new(false, 0);

        public bool Busy => false;

        public event Action? Changed { add { } remove { } }

        public IReadOnlyList<string> KeyDirectories => Array.Empty<string>();

        public IReadOnlyList<KeyDirSuggestion> KeySuggestions => Array.Empty<KeyDirSuggestion>();

        public bool SetWithKeys(bool value) => true;

        public bool AddKeyDirectory(string path) => false;

        public void Refresh() => Entries = BackupFolder.List(_folder).Entries;

        public string NextArchivePath() => Archive;

        public CopyOutcome CreateCopy(string archivePath, bool serverRunning, bool shareable, Action<string>? progress = null)
        {
            var run = new BackupRunResult(
                Ok: true,
                Error: string.Empty,
                ArchivePath: Archive,
                Bytes: 4096,
                Files: 12,
                SourceBytes: 4096,
                Writer: ZipWriterKind.SevenZip,
                Reason: "0,1 с",
                Took: TimeSpan.FromSeconds(0.1),
                Restricted: true,
                Verified: true,
                Notes: Array.Empty<string>());

            return new CopyOutcome(true, string.Empty, run);
        }

        public RestorePlan PlanRestore(string archivePath, bool withEngine, bool withPanel, bool withKeys) =>
            new(
                Ok: true,
                Error: string.Empty,
                ArchivePath: archivePath,
                Manifest: new BackupManifest { Machine = "TEST-MACHINE", User = "tester" },
                WorkingDirectory: Folder,
                Groups: Array.Empty<RestoreGroup>(),
                Notes: Array.Empty<string>(),
                UnsafeEntries: 0);

        public RestoreOutcome RunRestore(
            RestorePlan plan,
            bool withEngine,
            bool withPanel,
            bool withKeys,
            bool serverRunning,
            Action<string>? progress = null) =>
            new(true, string.Empty, null);
    }
}
