using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Update;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ПРЕДЕЛ, ВОЗРАСТ И УБОРКА ЖУРНАЛОВ (t9, разбор — <c>_team\redesign\LOGGING-AUDIT.md</c> §8).
///
/// **Слово владельца 29.11.2026:** «журнал не должен расширяться сильно и уметь подчищаться».
/// До этой задачи верхняя граница каталога состояния не была названа ни одним числом (DEF-248):
/// <c>panel.log</c> — только по размеру, <c>engine-*.log</c> — только по числу, <c>download-attempts.log</c>
/// — без предела вовсе, по возрасту — ничего.
///
/// **Что доказывается прогоном, и почему именно так.** Проверки идут по настоящим файлам во временном
/// корне (`TempRoots`) и по НАЗВАННЫМ числам домена (<see cref="LogHousekeeping"/>):
/// * ротация держит число файлов — старые сдвигаются, лишний уходит;
/// * возраст снимает 15-дневный файл и оставляет 13-дневный (мутация «убрать возраст» — красная);
/// * суммарный предел укладывает 48 МиБ мусора в 32 МиБ, удаляя САМЫЙ СТАРЫЙ;
/// * отказ уборки (файл занят <c>FileShare.None</c>) не роняет запись: строка ложится, файл цел;
/// * журналы движка, попыток загрузки и замены тоже имеют предел и возраст; шапка замены маскирует пути.
///
/// **Почему отдельный файл.** t8 проверяет ФОРМАТ И МАСКУ; здесь — РОСТ И УБОРКУ. Один файл на одну
/// причину: когда покраснеет, по имени файла видно, что именно сломалось.
/// </summary>
public class LogRetentionTests
{
    private static readonly DateTimeOffset At =
        new(2026, 11, 29, 19, 0, 0, TimeSpan.FromHours(3));

    /// <summary>Временный каталог проверки — свой у каждой (см. TempRoots).</summary>
    private static string Dir(string family)
    {
        var dir = TempRoots.For(family);
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Файл названного веса с названным временем записи: возраст считается по нему.</summary>
    private static void Write(string path, int bytes, DateTimeOffset at)
    {
        File.WriteAllBytes(path, new byte[bytes]);
        File.SetLastWriteTimeUtc(path, at.UtcDateTime);
    }

    // ---------------------------------------------------------------- 1. ротация по размеру

    /// <summary>
    /// РОТАЦИЯ ПО РАЗМЕРУ — КАК СЕЙЧАС (4 МиБ × <see cref="PanelLog.MaxFiles"/>): дорос до предела —
    /// архивы сдвигаются, самый старый уходит, текущий становится <c>panel-1.log</c>.
    /// Поворот возвращает СВОЙ ВЕС: по нему пишется <c>log.rotate</c> с числом.
    /// </summary>
    [Fact]
    public void Ротация_по_размеру_держит_число_файлов()
    {
        var dir = Dir("log-t9-rotate");

        try
        {
            var path = Path.Combine(dir, "panel.log");
            var first = PanelLog.Numbered(path, 1);
            var second = PanelLog.Numbered(path, 2);
            var third = PanelLog.Numbered(path, 3);
            var fourth = PanelLog.Numbered(path, 4);

            Write(path, (int)PanelLog.MaxBytes, At);
            File.WriteAllText(first, "архив-1");
            File.WriteAllText(second, "архив-2");
            File.WriteAllText(third, "архив-3");
            File.WriteAllText(fourth, "архив-4");

            var rotated = PanelLog.Rotate(path);

            Assert.Equal(PanelLog.MaxBytes, rotated);
            Assert.False(File.Exists(path), "текущий файл не сдвинут — ротации нет");
            Assert.Equal(PanelLog.MaxBytes, new FileInfo(first).Length);
            Assert.Equal("архив-1", File.ReadAllText(second));
            Assert.Equal("архив-2", File.ReadAllText(third));
            Assert.Equal("архив-3", File.ReadAllText(fourth));
            Assert.False(File.Exists(PanelLog.Numbered(path, 5)), $"файлов больше, чем {PanelLog.MaxFiles}");
        }
        finally
        {
            TempRoots.Remove(dir);
        }
    }

    // ---------------------------------------------------------------- 2. возраст

    /// <summary>
    /// УБОРКА ПО ВОЗРАСТУ: 15-дневный архив панели и 8-дневный вывод движка уходят, 13-дневный и
    /// 6-дневный — остаются. <c>update.log</c> возраста НЕ имеет (у него только предел размера):
    /// тридцатидневный остаётся — это файл ручного разбора замены.
    ///
    /// **Мутация, которая обязана упасть здесь:** убрать проверку возраста из прохода
    /// (<c>TooOld</c>) — старый файл переживёт уборку, проверка покраснеет.
    /// </summary>
    [Fact]
    public void Уборка_по_возрасту_снимает_старое_и_оставляет_свежее()
    {
        var dir = Dir("log-t9-age");

        try
        {
            var current = Path.Combine(dir, "panel.log");
            var oldPanel = Path.Combine(dir, "panel-1.log");
            var youngPanel = Path.Combine(dir, "panel-2.log");
            var oldEngine = Path.Combine(dir, "engine-100.log");
            var youngEngine = Path.Combine(dir, "engine-200.log");
            var oldAttempts = Path.Combine(dir, "download-attempts.log.1");

            var updateFolder = Path.Combine(dir, "update");
            Directory.CreateDirectory(updateFolder);
            var oldUpdate = Path.Combine(updateFolder, "update.log");

            Write(current, 16, At);
            Write(oldPanel, 16, At.AddDays(-15));
            Write(youngPanel, 16, At.AddDays(-13));
            Write(oldEngine, 16, At.AddDays(-8));
            Write(youngEngine, 16, At.AddDays(-6));
            Write(oldAttempts, 16, At.AddDays(-15));
            Write(oldUpdate, 16, At.AddDays(-30));

            var result = LogHousekeeping.Run(dir, At);

            Assert.False(File.Exists(oldPanel), "архив панели старше 14 дней не убран");
            Assert.True(File.Exists(youngPanel), "13-дневный архив убран — уборка съела лишнее");
            Assert.False(File.Exists(oldEngine), "вывод движка старше 7 дней не убран");
            Assert.True(File.Exists(youngEngine), "6-дневный вывод движка убран — уборка съела лишнее");
            Assert.False(File.Exists(oldAttempts), "журнал попыток старше 14 дней не убран");
            Assert.True(File.Exists(oldUpdate), "у update.log нет возраста — его снимает только предел размера");

            Assert.True(result.Removed >= 3, $"убрано файлов: {result.Removed} — возраст не работает");
            Assert.True(result.Kept >= 3, $"осталось файлов: {result.Kept} — уборка съела лишнее");
        }
        finally
        {
            TempRoots.Remove(dir);
        }
    }

    // ---------------------------------------------------------------- 3. суммарный предел

    /// <summary>
    /// СУММАРНЫЙ ПРЕДЕЛ: 48 МиБ журналов под <c>state\</c> после прохода укладываются в
    /// <see cref="LogHousekeeping.BudgetBytes"/> (32 МиБ). Удаляется САМЫЙ СТАРЫЙ, свежие остаются.
    ///
    /// **Почему имена «чужие».** У известных семей есть ещё число файлов и возраст — они убрали бы
    /// мусор раньше бюджета, и проверка доказывала бы не то. Имена <c>junk-*</c> не принадлежат ни
    /// одной семье: для них действует ровно бюджет, и проверка меряет именно его.
    /// </summary>
    [Fact]
    public void Суммарный_предел_укладывает_сорок_восемь_мегабайт_в_тридцать_два()
    {
        var dir = Dir("log-t9-budget");

        try
        {
            const int size = 6 * 1024 * 1024;

            for (var index = 0; index < 8; index++)
            {
                Write(Path.Combine(dir, "junk-" + index.ToString(CultureInfo.InvariantCulture) + ".log"),
                    size, At.AddHours(index));
            }

            var before = LogHousekeeping.Scan(dir).Sum(file => file.Bytes);
            Assert.True(before > LogHousekeeping.BudgetBytes,
                $"до уборки {before} — предела не на чем проверять");

            var result = LogHousekeeping.Run(dir, At.AddDays(1));

            var after = LogHousekeeping.Scan(dir).Sum(file => file.Bytes);

            Assert.True(after <= LogHousekeeping.BudgetBytes,
                $"после уборки {after} при бюджете {LogHousekeeping.BudgetBytes} — предел не соблюдён");
            Assert.False(File.Exists(Path.Combine(dir, "junk-0.log")), "самый старый файл не убран");
            Assert.True(File.Exists(Path.Combine(dir, "junk-7.log")), "самый свежий файл убран — уборка съела лишнее");
            Assert.True(result.Removed > 0 && result.Freed > 0, "проход не назвал, что убрал");
        }
        finally
        {
            TempRoots.Remove(dir);
        }
    }

    // ---------------------------------------------------------------- 4. отказ уборки

    /// <summary>
    /// ОТКАЗ УБОРКИ НЕ РОНЯЕТ ЗАПИСЬ: самый старый архив занят читателем (<c>FileShare.None</c>),
    /// ротация не может его сдвинуть/удалить — и запись всё равно ложится, а занятый файл цел.
    /// Это правило проекта: журнал — последняя линия, а не первая.
    /// </summary>
    [Fact]
    public void Отказ_уборки_не_роняет_запись()
    {
        var dir = Dir("log-t9-refusal");

        try
        {
            var path = Path.Combine(dir, "panel.log");
            var locked = PanelLog.Numbered(path, PanelLog.MaxFiles - 1);

            Write(path, (int)PanelLog.MaxBytes, At);
            File.WriteAllText(locked, "занят читателем");

            using var hold = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None);

            PanelLog.NoteFailureForTests(null);

            var rotated = PanelLog.AppendAt(path, "2026-11-29 19:00:00.000 I log.prune removed=0 | проверка записи");

            Assert.Equal(0, rotated);
            Assert.Null(PanelLog.Failure);

            Assert.Contains("проверка записи", File.ReadAllText(path), StringComparison.Ordinal);
            Assert.True(File.Exists(locked), "занятый файл исчез — уборка полезла в чужой замок");
        }
        finally
        {
            TempRoots.Remove(dir);
        }
    }

    // ---------------------------------------------------------------- 5. движок: возраст и число

    /// <summary>
    /// ВЫВОД ДВИЖКА УБИРАЕТСЯ ПО ВОЗРАСТУ (7 дней), а не только по числу файлов: движок может
    /// не запускаться неделями, и тогда старый файл лежал бы вечно.
    /// </summary>
    [Fact]
    public void Журнал_движка_убирается_по_возрасту()
    {
        var dir = Dir("log-t9-engine");

        try
        {
            var old = EngineStderrLog.PathFor(dir, 100);
            var young = EngineStderrLog.PathFor(dir, 200);

            File.WriteAllText(old, "старый вывод движка");
            File.SetLastWriteTimeUtc(old, At.AddDays(-8).UtcDateTime);

            File.WriteAllText(young, "свежий вывод движка");
            File.SetLastWriteTimeUtc(young, At.AddDays(-6).UtcDateTime);

            using var log = EngineStderrLog.TryOpen(dir, 300, () => At);
            Assert.NotNull(log);


            Assert.False(File.Exists(old), "файл вывода движка старше 7 дней не убран");
            Assert.True(File.Exists(young), "свежий файл вывода движка убран — уборка съела лишнее");
        }
        finally
        {
            TempRoots.Remove(dir);
        }
    }

    // ---------------------------------------------------------------- 6. попытки загрузки

    /// <summary>
    /// ЖУРНАЛ ПОПЫТОК ЗАГРУЗКИ ИМЕЕТ ПРЕДЕЛ: дошёл до <see cref="LogHousekeeping.AttemptsMaxBytes"/> —
    /// сдвигается в <c>download-attempts.log.1</c>, новая строка идёт в свежий файл. Раньше он не
    /// убирался никогда и предела не имел вовсе (DEF-248).
    /// </summary>
    [Fact]
    public void Журнал_попыток_загрузки_ротируется_по_пределу()
    {
        var dir = Dir("log-t9-attempts");

        try
        {
            var path = UpdateDownloadStateFile.LogOf(dir);
            var rotated = LogHousekeeping.RotatedAttemptsLog(dir);

            File.WriteAllText(path, new string('x', (int)LogHousekeeping.AttemptsMaxBytes));

            UpdateDownloadStateFile.Append(dir, "2026-11-29T16:00:00.0000000Z chunk=1 attempt=1 got=8192 outcome=ok");

            Assert.True(File.Exists(rotated), "переполненный журнал не сдвинут — предела нет");
            Assert.Equal(LogHousekeeping.AttemptsMaxBytes, new FileInfo(rotated).Length);
            Assert.True(new FileInfo(path).Length < LogHousekeeping.AttemptsMaxBytes,
                "свежий журнал начинается не с нуля");
            Assert.Contains("outcome=ok", File.ReadAllText(path), StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(dir);
        }
    }

    // ---------------------------------------------------------------- 7. журнал замены: предел и маска

    /// <summary>
    /// ЖУРНАЛ ЗАМЕНЫ ДЕРЖИТ 256 КиБ и сохраняет ХВОСТ: при разборе читают последние строки, а не
    /// начало. Начало заменяется строкой об обрезке — это честно, а не «файл сам стал короче».
    /// </summary>
    [Fact]
    public void Журнал_замены_держит_предел_и_оставляет_хвост()
    {
        var dir = Dir("log-t9-update");

        try
        {
            var folder = Path.Combine(dir, LogHousekeeping.UpdateFolder);
            Directory.CreateDirectory(folder);

            var path = Path.Combine(folder, LogHousekeeping.UpdateLogName);

            var body = new StringBuilder();
            for (var index = 0; index < 800; index++)
            {
                body.Append("строка журнала замены номер ").Append(index.ToString(CultureInfo.InvariantCulture))
                    .Append(' ').Append('x', 500).Append('\n');
            }

            File.WriteAllText(path, body.ToString());
            Assert.True(new FileInfo(path).Length > LogHousekeeping.UpdateMaxBytes,
                "журнал замены не дорос до предела — обрезать нечего");

            LogHousekeeping.Run(dir, At);

            var after = new FileInfo(path);
            var text = File.ReadAllText(path);

            Assert.True(after.Length <= LogHousekeeping.UpdateMaxBytes,
                $"предел замены не соблюдён: {after.Length} при {LogHousekeeping.UpdateMaxBytes}");
            Assert.Contains("log trimmed", text, StringComparison.Ordinal);
            Assert.Contains("номер 799", text, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(dir);
        }
    }

    /// <summary>
    /// ШАПКА ЖУРНАЛА ЗАМЕНЫ МАСКИРУЕТ ПУТИ (DEF-247): в <c>update.log</c> прежде ложились полные
    /// пути владельца, а файл остаётся на диске при неудачной замене. Каталог профиля → <c>~</c>.
    /// </summary>
    [Fact]
    public void Шапка_журнала_замены_маскирует_пути()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.False(string.IsNullOrWhiteSpace(profile), "без профиля проверять нечего");

        var header = UpdateScript.LogHeader(
            Path.Combine(profile, "AppData", "Local", "Programs", "DSH Panel"),
            Path.Combine(profile, "AppData", "Local", "Temp", "dsh-stage"),
            "2.6.0",
            string.Empty,
            At);

        Assert.DoesNotContain(profile, header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("target: ~", header, StringComparison.Ordinal);
        Assert.Contains("staged: ~", header, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- 8. строка и подключение

    /// <summary>
    /// СТРОКА УБОРКИ НЕСЁТ ЧИСЛА (аудит §8.2): <c>removed</c>, <c>bytes</c>, <c>kept</c>,
    /// <c>age-days</c>, <c>budget</c> — по ним видно, что проход был и сколько он снял.
    /// </summary>
    [Fact]
    public void Строка_уборки_несёт_числа()
    {
        var line = LogEvent.Info(LogCode.LogPrune, "журналы убраны")
            .With("removed", 3)
            .With("bytes", 1024)
            .With("kept", 5)
            .With("age-days", LogHousekeeping.PanelAgeDays)
            .With("budget", LogHousekeeping.BudgetBytes)
            .Format(At);

        Assert.Contains("log.prune", line, StringComparison.Ordinal);
        Assert.Contains("removed=3", line, StringComparison.Ordinal);
        Assert.Contains("kept=5", line, StringComparison.Ordinal);
        Assert.Contains("age-days=14", line, StringComparison.Ordinal);
        Assert.Contains("budget=33554432", line, StringComparison.Ordinal);
        Assert.Equal("log.rotate", LogCode.LogRotate);
    }

    /// <summary>
    /// УБОРКА ПОДКЛЮЧЕНА К ДВУМ ДВЕРЯМ, и обе названы в коде: старт панели
    /// (<c>App.StartPanel</c>) и поворот <c>panel.log</c> (<see cref="PanelLog"/>). Возраст не
    /// «где-то есть», а стоит в проходе — мутация «убрать возраст» проверяется прогоном выше.
    /// </summary>
    [Fact]
    public void Уборка_подключена_к_старту_и_повороту()
    {
        var panel = File.ReadAllText(SourceFile("src", "DshPanel", "Shell", "PanelLog.cs"));
        var housekeeping = File.ReadAllText(SourceFile("src", "DshPanel", "Shell", "LogHousekeeping.cs"));
        var app = File.ReadAllText(SourceFile("src", "DshPanel", "App.axaml.cs"));

        Assert.Contains("LogHousekeeping.AfterRotation", panel, StringComparison.Ordinal);
        Assert.Contains("LogHousekeeping.Start", app, StringComparison.Ordinal);
        Assert.Contains("LogCode.LogRotate", housekeeping, StringComparison.Ordinal);
        Assert.Contains("LogCode.LogPrune", housekeeping, StringComparison.Ordinal);
        Assert.Contains("TooOld(", housekeeping, StringComparison.Ordinal);
    }

    /// <summary>Корень репозитория — тот же способ, что у остальных проверок исходников.</summary>
    private static string SourceFile(params string[] parts)
    {
        var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);

        Assert.False(string.IsNullOrEmpty(root), "не нашёл корень репозитория");

        return Path.Combine(new[] { root! }.Concat(parts).ToArray());
    }
}
