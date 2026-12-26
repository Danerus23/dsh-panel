using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using DshPanel.Backup;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// Проверки копий: показ размера и длительности, правила раскладки архива, поиск 7-Zip.
///
/// Ни одна из них не касается диска владельца: правила раскладки — чистые решения, поиск
/// 7-Zip — на подставных «файл есть» и «переменная среды», а размер и длительность — числа.
/// Настоящая копия и настоящий 7-Zip проверяются отдельно, самотестом на изолированном корне.
/// </summary>
public class BackupTests
{
    // --- показ размера и длительности (первый артефакт этапа 4) --------------
    //
    // ⚠️ ЧИСЛА — КУЛЬТУРОЙ ЯЗЫКА ПАНЕЛИ (DEF-060, 2.4.2; банк §10.3, Р-6). Прогон идёт на языке
    // «ru» (это закреплено `TestLocale`), поэтому разделитель — запятая: «1,0 МБ». До правки здесь
    // стояла инвариантная культура, и русское окно писало «44.7 МБ» с точкой. Мутация «вернуть
    // инвариантную культуру в `BackupFormat`» падает на этих же строках.

    [Theory]
    [InlineData(0, "0 Б")]
    [InlineData(1023, "1023 Б")]
    [InlineData(1024, "1,0 КБ")]
    [InlineData(1048575, "1024,0 КБ")]
    [InlineData(1048576, "1,0 МБ")]
    [InlineData(1073741823, "1024,0 МБ")]
    [InlineData(1073741824, "1,00 ГБ")]
    [InlineData(5915586560, "5,51 ГБ")]
    public void Размер_показывается_по_порогам_как_в_v1(long bytes, string expected) =>
        Assert.Equal(expected, BackupFormat.Size(bytes));

    [Theory]
    [InlineData(0, "0 мс")]
    [InlineData(500, "500 мс")]
    [InlineData(999, "999 мс")]
    [InlineData(1000, "1,0 с")]
    [InlineData(59_900, "59,9 с")]
    [InlineData(60_000, "1,0 мин")]
    [InlineData(150_000, "2,5 мин")]
    public void Длительность_показывается_по_порогам_как_в_v1(int milliseconds, string expected) =>
        Assert.Equal(expected, BackupFormat.Duration(TimeSpan.FromMilliseconds(milliseconds)));

    /// <summary>
    /// ПРАВИЛО ЧИСЕЛ — КУЛЬТУРА ЯЗЫКА, А НЕ МАШИНЫ (банк §10.3, Р-6; DEF-060). Проверяется карта
    /// культур: у каждого языка своя, и прогон не зависит от локали сборочной машины.
    ///
    /// ⚠️ Мутация «взять культуру машины» падает здесь на любом языке, кроме совпавшего с машиной.
    /// </summary>
    [Fact]
    public void Числа_форматируются_культурой_языка_панели()
    {
        Assert.Equal(",", DshPanel.Localization.DateText.Culture("ru").NumberFormat.NumberDecimalSeparator);
        Assert.Equal(".", DshPanel.Localization.DateText.Culture("en").NumberFormat.NumberDecimalSeparator);
        Assert.Equal(".", DshPanel.Localization.DateText.Culture("zh").NumberFormat.NumberDecimalSeparator);

        // Язык прогона закреплён `TestLocale` как «ru» — этим и объясняются запятые выше.
        Assert.Equal(",", DshPanel.Localization.DateText.Culture().NumberFormat.NumberDecimalSeparator);
    }

    // --- правила раскладки архива -------------------------------------------

    [Fact]
    public void Имя_папки_берётся_без_пути_и_без_хвостового_разделителя()
    {
        var root = Path.Combine(Path.GetTempPath(), "dsh-layout", ".dsh");
        Assert.Equal(".dsh", ZipLayout.Leaf(root));
        Assert.Equal(".dsh", ZipLayout.Leaf(root + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void У_корня_диска_имени_папки_нет()
    {
        var system = Path.GetPathRoot(Path.GetTempPath())!;
        Assert.Equal(string.Empty, ZipLayout.Leaf(system));
    }

    [Fact]
    public void Семь_зип_годится_когда_имя_группы_совпадает_с_именем_папки()
    {
        var fit = ZipLayout.CanSevenZip(new[]
        {
            new BackupSource(Path.Combine(Path.GetTempPath(), "dsh-home"), "dsh-home"),
            new BackupSource(Path.Combine(Path.GetTempPath(), "Harness"), "Harness"),
        });

        Assert.True(fit.Can);
        Assert.Equal(string.Empty, fit.Reason);
    }

    [Fact]
    public void Своё_имя_группы_закрывает_быстрый_путь_через_семь_зип()
    {
        var fit = ZipLayout.CanSevenZip(new[]
        {
            new BackupSource(Path.Combine(Path.GetTempPath(), ".dsh"), "dsh-home"),
        });

        Assert.False(fit.Can);
        Assert.Contains("dsh-home", fit.Reason);
        Assert.Contains(".dsh", fit.Reason);
    }

    [Fact]
    public void Вложенное_имя_группы_закрывает_быстрый_путь()
    {
        var fit = ZipLayout.CanSevenZip(new[]
        {
            new BackupSource(Path.Combine(Path.GetTempPath(), "keys-01"), "keys/01"),
        });

        Assert.False(fit.Can);
    }

    [Fact]
    public void Две_группы_с_одним_именем_закрывают_быстрый_путь()
    {
        var fit = ZipLayout.CanSevenZip(new[]
        {
            new BackupSource(Path.Combine(Path.GetTempPath(), "one", "keys"), "keys"),
            new BackupSource(Path.Combine(Path.GetTempPath(), "two", "keys"), "keys"),
        });

        Assert.False(fit.Can);
        Assert.Contains("одним именем", fit.Reason);
    }

    [Fact]
    public void Корень_диска_закрывает_быстрый_путь()
    {
        var system = Path.GetPathRoot(Path.GetTempPath())!;
        var fit = ZipLayout.CanSevenZip(new[] { new BackupSource(system, "disk") });

        Assert.False(fit.Can);
    }

    /// <summary>
    /// Регистр сверяется ТОЧНО, и это не придирка: 7-Zip кладёт запись под именем с диска,
    /// а опись ищет группу под своим именем. Расхождение только в регистре потеряло бы
    /// целый корень копии — молча, при «успешной» съёмке.
    /// </summary>
    [Fact]
    public void Регистр_имени_группы_сверяется_точно()
    {
        var fit = ZipLayout.CanSevenZip(new[]
        {
            new BackupSource(Path.Combine(Path.GetTempPath(), "dsh-home"), "DSH-HOME"),
        });

        Assert.False(fit.Can);
    }

    [Fact]
    public void Без_источников_архивировать_нечего()
    {
        var fit = ZipLayout.CanSevenZip(Array.Empty<BackupSource>());
        Assert.False(fit.Can);
    }

    [Fact]
    public void Способ_записи_выбирается_по_наличию_семь_зип_и_по_раскладке()
    {
        var fitting = new[] { new BackupSource(Path.Combine(Path.GetTempPath(), "Harness"), "Harness") };
        var notFitting = new[] { new BackupSource(Path.Combine(Path.GetTempPath(), ".dsh"), "dsh-home") };

        var безSevenZip = ZipLayout.ChooseWriter(fitting, null);
        Assert.Equal(ZipWriterKind.BuiltIn, безSevenZip.Writer);
        Assert.Contains("не найден", безSevenZip.Reason);

        var поРаскладке = ZipLayout.ChooseWriter(notFitting, @"C:\Program Files\7-Zip\7z.exe");
        Assert.Equal(ZipWriterKind.BuiltIn, поРаскладке.Writer);

        var быстрый = ZipLayout.ChooseWriter(fitting, @"C:\Program Files\7-Zip\7z.exe");
        Assert.Equal(ZipWriterKind.SevenZip, быстрый.Writer);
    }

    /// <summary>
    /// ВЛОЖЕННОЕ ИМЯ ГРУППЫ закрывает быстрый путь через 7-Zip, и архив пишет САМА ПАНЕЛЬ.
    /// Так зовутся каталоги ключей (<c>keys/1-ssh</c>) — имена взяты у 1.x намеренно, и этот
    /// случай НОРМАЛЬНЫЙ, а не потеря.
    ///
    /// ⚠️ **Слова причины — замечание владельца 09.10.2026.** В журнале он увидел прежнюю строку
    /// («имя группы «keys/1-ssh» вложенное — 7-Zip так не умеет») и прочитал её как поломку копии,
    /// хотя копия снялась верно. Проверка держит обе половины: причина называет группу и говорит,
    /// что архив пишет панель, — и не обвиняет 7-Zip в том, чего он не делал.
    /// </summary>
    [Fact]
    public void Вложенное_имя_группы_пишется_своими_силами_и_сказано_как_норма()
    {
        var keys = new[] { new BackupSource(Path.Combine(Path.GetTempPath(), "1-ssh"), "keys/1-ssh") };

        var choice = ZipLayout.ChooseWriter(keys, @"C:\Program Files\7-Zip\7z.exe");

        Assert.Equal(ZipWriterKind.BuiltIn, choice.Writer);
        Assert.Contains("keys/1-ssh", choice.Reason, StringComparison.Ordinal);
        Assert.Contains("сама панель", choice.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("не умеет", choice.Reason, StringComparison.Ordinal);
    }

    // --- поиск 7-Zip --------------------------------------------------------

    private static Func<string, string?> Env(params (string Name, string Value)[] values)
    {
        var map = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in values) map[name] = value;
        return name => map.TryGetValue(name, out var value) ? value : null;
    }

    /// <summary>
    /// Тот самый случай, ради которого поиск идёт по кандидатам: 7-Zip УСТАНОВЛЕН, но в PATH
    /// его нет. Проверено на этой машине 25.09.2026 — `Get-Command 7z` пусто, а файл на месте.
    /// </summary>
    [Fact]
    public void Семь_зип_находится_когда_его_нет_в_PATH()
    {
        var expected = @"C:\Program Files\7-Zip\7z.exe";

        var found = SevenZip.Find(
            fileExists: path => string.Equals(path, expected, StringComparison.OrdinalIgnoreCase),
            environment: Env(("ProgramFiles", @"C:\Program Files")),
            pathDirectories: () => Array.Empty<string>());

        Assert.Equal(expected, found);
    }

    [Fact]
    public void Подмена_пути_к_семь_зип_идёт_первой()
    {
        var expected = @"D:\portable\7z.exe";
        var обычный = @"C:\Program Files\7-Zip\7z.exe";

        // Существуют ОБА: иначе проверка утверждала бы «нашёл подмену», ничего не говоря
        // о порядке. А порядок здесь и есть предмет проверки — подмена главнее установки.
        var found = SevenZip.Find(
            fileExists: path =>
                string.Equals(path, expected, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, обычный, StringComparison.OrdinalIgnoreCase),
            environment: Env(
                (SevenZip.EnvOverride, expected),
                ("ProgramFiles", @"C:\Program Files")),
            pathDirectories: () => Array.Empty<string>());

        Assert.Equal(expected, found);
    }

    [Fact]
    public void PATH_просматривается_последним()
    {
        var изPATH = @"C:\tools\7z.exe";
        var обычный = @"C:\Program Files\7-Zip\7z.exe";

        // Оба на месте — проверяем именно ПОРЯДОК: известное место главнее PATH.
        var found = SevenZip.Find(
            fileExists: path =>
                string.Equals(path, изPATH, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, обычный, StringComparison.OrdinalIgnoreCase),
            environment: Env(("ProgramFiles", @"C:\Program Files")),
            pathDirectories: () => new[] { @"C:\ничего", @"C:\tools" });

        Assert.Equal(обычный, found);
    }

    [Fact]
    public void Семь_зип_находится_в_PATH_когда_известных_мест_нет()
    {
        var изPATH = @"C:\tools\7z.exe";

        var found = SevenZip.Find(
            fileExists: path => string.Equals(path, изPATH, StringComparison.OrdinalIgnoreCase),
            environment: Env(("ProgramFiles", @"C:\Program Files")),
            pathDirectories: () => new[] { @"C:\ничего", @"C:\tools" });

        Assert.Equal(изPATH, found);
    }

    [Fact]
    public void Когда_семь_зип_нигде_нет_ответ_пустой()
    {
        var found = SevenZip.Find(
            fileExists: _ => false,
            environment: Env(("ProgramFiles", @"C:\Program Files")),
            pathDirectories: () => new[] { @"C:\tools" });

        Assert.Null(found);
    }

    [Fact]
    public void Строка_о_семь_зип_не_выносит_имя_пользователя()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var path = Path.Combine(profile, "scoop", "shims", "7z.exe");

        var text = SevenZip.Describe(path);

        Assert.Contains("~", text);
        Assert.DoesNotContain(profile, text);
    }

    // --- запись архива: оба способа обязаны дать одно и то же дерево ---------

    /// <summary>
    /// Стенд: вложенность, скрытый файл, ПУСТОЙ файл и САМОССЫЛАЮЩИЙСЯ junction — ровно та
    /// ловушка, что лежит в пакете движка (`docs\ARCHIVE-MEASUREMENT.md`, находка 1).
    /// Junction делает сама Windows: воспроизвести эту ловушку иначе нечем.
    /// </summary>
    private static string CreateFixture()
    {
        var root = Path.Combine(Path.GetTempPath(), "dsh-zip-" + Guid.NewGuid().ToString("N")[..8]);
        var source = Path.Combine(root, "src");

        Directory.CreateDirectory(Path.Combine(source, "sub"));
        File.WriteAllText(Path.Combine(source, "a.txt"), "A");
        File.WriteAllText(Path.Combine(source, "sub", "b.txt"), "B");
        File.WriteAllText(Path.Combine(source, ".hidden"), "H");
        File.WriteAllBytes(Path.Combine(source, "empty.bin"), Array.Empty<byte>());

        var link = Path.Combine(source, "self");
        var start = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{source}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        };

        using var process = Process.Start(start);
        process?.WaitForExit();

        return root;
    }

    /// <summary>
    /// Уборка снимает junction ЗВЕНОМ, а не деревом: рекурсивное удаление по каталогу со ссылкой
    /// внутри — известный способ снести не то, что собирался (в v1 это записано отдельным правилом).
    /// </summary>
    private static void Cleanup(string root)
    {
        try
        {
            var link = Path.Combine(root, "src", "self");
            if (Directory.Exists(link)) Directory.Delete(link);
        }
        catch
        {
            // Ссылки может уже не быть — это не повод падать в уборке.
        }

        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
        catch
        {
            // Временный каталог в %TEMP% — если не убрался, это не провал проверки.
        }
    }

    private static string[] FilesInside(string archive)
    {
        using var zip = ZipFile.OpenRead(archive);

        return zip.Entries
            .Select(entry => entry.FullName.Replace('\\', '/'))
            .Where(name => !name.EndsWith('/'))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Распаковка средствами .NET — так же, как это будет делать накат: без 7-Zip.</summary>
    private static SortedDictionary<string, byte[]> Unpack(string archive, string target)
    {
        ZipFile.ExtractToDirectory(archive, target, overwriteFiles: true);

        var map = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories))
        {
            map[Path.GetRelativePath(target, file).Replace('\\', '/')] = File.ReadAllBytes(file);
        }

        return map;
    }

    [Fact]
    public void Свой_обход_кладёт_дерево_и_не_уходит_в_самоссылку()
    {
        var root = CreateFixture();
        try
        {
            var source = Path.Combine(root, "src");
            var archive = Path.Combine(root, "built-in.zip");

            var result = ZipWriter.Write(archive, new[] { new BackupSource(source, "src") });

            Assert.True(result.Ok, result.Error);
            Assert.Equal(ZipWriterKind.BuiltIn, result.Writer);

            // Ровно четыре файла: junction в обход не пошёл. Пойди он туда — файлов были бы сотни.
            Assert.Equal(4, result.Files);
            Assert.Equal(
                new[] { "src/.hidden", "src/a.txt", "src/empty.bin", "src/sub/b.txt" },
                FilesInside(archive));

            var tree = Unpack(archive, Path.Combine(root, "out"));
            Assert.Equal("A", System.Text.Encoding.UTF8.GetString(tree["src/a.txt"]));
            Assert.Empty(tree["src/empty.bin"]);

            // Разделитель в записях — прямая косая черта: так требует формат zip, и по этому
            // соглашению опись и накат ищут группы внутри архива.
            using (var zip = ZipFile.OpenRead(archive))
            {
                Assert.All(zip.Entries, entry => Assert.DoesNotContain("\\", entry.FullName));
            }
        }
        finally
        {
            Cleanup(root);
        }
    }
    /// <summary>
    /// DEF-251 — ЖИВОЙ ПИСАТЕЛЬ НЕ ЛОМАЕТ КОПИЮ. 3.12.2026 авто-копия падала на
    /// <c>state/engine-6168.log</c>: <c>ZipWriter</c> открывал каждый файл через <c>File.OpenRead</c>,
    /// то есть <c>FileShare.Read</c>, а журнал с t32 держит открытым на запись сценарий-хост.
    /// Отсюда <c>IOException … used by another process</c> — и весь архив не снимался.
    ///
    /// **Чем эмулирован живой писатель.** Дескриптор на запись с
    /// <c>FileShare.ReadWrite | FileShare.Delete</c> — ровно так файл открывает libuv/Node
    /// (так его держит хост). <c>FileShare.None</c> здесь не годится: он запрещает ЛЮБОЕ чтение,
    /// включая исправленное, и проверка была бы красной при зелёном коде.
    ///
    /// **Мутация, которая обязана упасть:** вернуть <c>File.OpenRead</c> (<c>FileShare.Read</c>).
    /// </summary>
    [Fact]
    public void Заблокированный_на_запись_файл_попадает_в_архив()
    {
        var root = TempRoots.For("zip-live-writer");
        try
        {
            var source = Path.Combine(root, "src");
            Directory.CreateDirectory(source);

            var journal = Path.Combine(source, "engine-6168.log");
            var content = System.Text.Encoding.UTF8.GetBytes(
                "2026-12-03 23:00:00.000 out| строка, которую дописывает хост\n");
            File.WriteAllBytes(journal, content);

            var archive = Path.Combine(root, "copy.zip");

            // Живой писатель: дескриптор открыт на запись и не закрывается, пока идёт копия.
            using (var writer = new FileStream(journal, FileMode.Open, FileAccess.Write,
                       FileShare.ReadWrite | FileShare.Delete))
            {
                writer.Write(content, 0, content.Length);
                writer.Flush();

                var result = ZipWriter.Write(archive, new[] { new BackupSource(source, "src") });

                Assert.True(result.Ok, result.Error);
                Assert.Equal(1, result.Files);
            }

            byte[] read;
            using (var zip = ZipFile.OpenRead(archive))
            {
                var entry = Assert.Single(zip.Entries, item => item.FullName == "src/engine-6168.log");
                using var stream = entry.Open();
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                read = memory.ToArray();
            }

            // Байты сверены: файл попал в архив ЦЕЛИКОМ, а не пропущен и не урезан.
            Assert.Equal(content, read);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    [Fact]
    public void Мусор_в_копию_не_попадает()
    {
        var root = CreateFixture();
        try
        {
            var source = Path.Combine(root, "src");
            Directory.CreateDirectory(Path.Combine(source, "bin"));
            Directory.CreateDirectory(Path.Combine(source, "node_modules"));
            File.WriteAllText(Path.Combine(source, "bin", "мусор.dll"), "мусор");
            File.WriteAllText(Path.Combine(source, "node_modules", "мусор.js"), "мусор");

            var archive = Path.Combine(root, "skip.zip");
            var result = ZipWriter.Write(archive, new[] { new BackupSource(source, "src") });

            Assert.True(result.Ok, result.Error);
            Assert.DoesNotContain(FilesInside(archive), name => name.Contains("мусор"));

            // А корень, который обходится ЦЕЛИКОМ (движок, Node), тот же node_modules кладёт:
            // там он и есть содержимое, и выбрасывать его нельзя.
            var whole = Path.Combine(root, "whole.zip");
            var complete = ZipWriter.Write(whole, new[] { new BackupSource(source, "src", Everything: true) });

            Assert.True(complete.Ok, complete.Error);
            Assert.Contains(FilesInside(whole), name => name.Contains("мусор"));
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// Главная проверка решения владельца: оба способа — быстрый через 7-Zip и свой — кладут ОДНО
    /// дерево, и накат средствами .NET возвращает его одинаково. Плюс архив своего обхода проходит
    /// стороннюю проверку `7z t`: встроенный распаковщик контрольных сумм НЕ сверяет, и поломку
    /// видит только чужой валидатор (<c>docs\ARCHIVE-MEASUREMENT.md</c>, разбор пустых файлов).
    /// </summary>
    [Fact]
    public void Оба_способа_кладут_одно_и_то_же_дерево()
    {
        var sevenZip = SevenZip.Find();
        Assert.SkipWhen(sevenZip is null, "7-Zip на этой машине не найден — быстрый путь проверить нечем");

        var root = CreateFixture();
        try
        {
            var source = Path.Combine(root, "src");
            var sources = new[] { new BackupSource(source, "src") };
            var slow = Path.Combine(root, "slow.zip");
            var quick = Path.Combine(root, "quick.zip");

            var builtIn = ZipWriter.Write(slow, sources);
            var fast = ZipWriter.Write(quick, sources, sevenZipPath: sevenZip);

            Assert.True(builtIn.Ok, builtIn.Error);
            Assert.True(fast.Ok, fast.Error);
            Assert.Equal(ZipWriterKind.BuiltIn, builtIn.Writer);
            Assert.Equal(ZipWriterKind.SevenZip, fast.Writer);
            Assert.Equal(builtIn.Files, fast.Files);

            var left = Unpack(slow, Path.Combine(root, "out-slow"));
            var right = Unpack(quick, Path.Combine(root, "out-quick"));

            Assert.Equal(
                new[] { "src/.hidden", "src/a.txt", "src/empty.bin", "src/sub/b.txt" },
                left.Keys.ToArray());
            Assert.Equal(left.Keys, right.Keys);
            foreach (var name in left.Keys) Assert.Equal(left[name], right[name]);

            var verify = SevenZip.Verify(sevenZip!, slow);
            Assert.True(verify.Ok, "7-Zip нашёл поломку в архиве, снятом своими силами: " + verify.Output);
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// 7-Zip нашёлся, но подвёл: копия всё равно обязана сняться. Проверяем на заведомо негодном
    /// пути к программе — так же ведёт себя сломанная или чужой версии установка.
    /// </summary>
    [Fact]
    public void Если_семь_зип_подвёл_копия_всё_равно_снимается()
    {
        var root = CreateFixture();
        try
        {
            var source = Path.Combine(root, "src");
            var archive = Path.Combine(root, "fallback.zip");

            var result = ZipWriter.Write(
                archive,
                new[] { new BackupSource(source, "src") },
                sevenZipPath: Path.Combine(root, "нет-такой-программы", "7z.exe"));

            Assert.True(result.Ok, result.Error);
            Assert.Equal(ZipWriterKind.BuiltIn, result.Writer);
            Assert.Contains("не справился", result.Reason);
            Assert.Equal(4, result.Files);
        }
        finally
        {
            Cleanup(root);
        }
    }
    // ---- DEF-095: кэши плагинов в копию не идут ----------------------------------------------

    /// <summary>
    /// ДЕРЕВО ДОМАШНЕГО КАТАЛОГА ДВИЖКА с кэшами плагинов: то, на чём падала автокопия.
    /// `runtime/<профиль>/hash-store.sqlite` держит живой процесс плагина.
    /// </summary>
    private static string CreateEngineHome()
    {
        var root = Path.Combine(Path.GetTempPath(), "dsh-def095-" + Guid.NewGuid().ToString("N")[..8]);
        var dsh = Path.Combine(root, "dsh-home");

        Directory.CreateDirectory(Path.Combine(dsh, "plugins", "p1", "runtime", "default"));
        Directory.CreateDirectory(Path.Combine(dsh, "plugins", "p2"));
        Directory.CreateDirectory(Path.Combine(dsh, "sessions", "s1"));

        File.WriteAllText(Path.Combine(dsh, "plugins", "p1", "runtime", "default", "hash-store.sqlite"), "LOCKED");
        File.WriteAllText(Path.Combine(dsh, "plugins", "p1", "config.json"), "{}");
        File.WriteAllText(Path.Combine(dsh, "plugins", "p2", "notes.txt"), "keep");
        File.WriteAllText(Path.Combine(dsh, "sessions", "s1", "log.txt"), "keep");

        return root;
    }

    /// <summary>
    /// ПЛАНИРОВЩИК НАЗЫВАЕТ КЭШИ ПЛАГИНОВ: `plugins/<плагин>/runtime` — и только те, что есть.
    ///
    /// Мутации: вернуть список пустым · исключать по имени `runtime` (тогда правило задело бы
    /// любой `runtime` в домашнем каталоге движка, а не только кэш плагина).
    /// </summary>
    [Fact]
    public void Планировщик_исключает_кэши_плагинов()
    {
        var root = CreateEngineHome();
        try
        {
            var dsh = Path.Combine(root, "dsh-home");

            var skips = BackupPlanner.PluginRuntimeSkips(dsh);

            // РОВНО ОДИН путь: у p1 кэш есть, у p2 его нет — и выдумывать его нельзя.
            Assert.Equal(new[] { "plugins/p1/runtime" }, skips);

            // Нет каталога плагинов или нет корня — пусто, а не исключение.
            Assert.Empty(BackupPlanner.PluginRuntimeSkips(Path.Combine(root, "нет-такого")));
            Assert.Empty(BackupPlanner.PluginRuntimeSkips(null));
        }
        finally
        {
            Cleanup(root);
        }
    }

    /// <summary>
    /// DEF-095: КОПИЯ НЕ ПАДАЕТ НА ЗАНЯТОМ ФАЙЛЕ ПЛАГИНА.
    ///
    /// **Что было.** Автокопия падала на `~/.dsh/plugins/dsh-better-edit/runtime/<профиль>/
    /// hash-store.sqlite`: файл держит живой процесс плагина, и чтение под блокировкой — отказ
    /// ВСЕЙ копии. Это кэш, а не данные: плагин строит его заново.
    ///
    /// **Чем доказано.** Файл держится ОТКРЫТЫМ с `FileShare.None` всё время копии: попытка его
    /// прочитать не «вернула бы мусор», а уронила бы копию — то есть успех и есть доказательство,
    /// что обход в него не заходил. Копия снимается, в ней — остальные файлы плагина и сессии.
    /// Мутация «снять путёвой пропуск» — красная (копия отказывает).
    /// </summary>
    [Fact]
    public void Занятый_файл_плагина_не_роняет_копию()
    {
        var root = CreateEngineHome();
        try
        {
            var dsh = Path.Combine(root, "dsh-home");
            var locked = Path.Combine(dsh, "plugins", "p1", "runtime", "default", "hash-store.sqlite");
            var archive = Path.Combine(root, "engine.zip");

            // ДЕРЖИМ ФАЙЛ ЗАПЕРТЫМ, как это делает живой плагин.
            using (var hold = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var source = new BackupSource(
                    dsh, "dsh-home", SkipRelativePaths: BackupPlanner.PluginRuntimeSkips(dsh));

                var result = ZipWriter.Write(archive, new[] { source });

                Assert.True(result.Ok, result.Error);

                var names = FilesInside(archive);

                Assert.Contains("dsh-home/plugins/p1/config.json", names);
                Assert.Contains("dsh-home/plugins/p2/notes.txt", names);
                Assert.Contains("dsh-home/sessions/s1/log.txt", names);
                Assert.DoesNotContain(names, name => name.Contains("runtime", StringComparison.Ordinal));
                Assert.DoesNotContain(names, name => name.Contains("hash-store", StringComparison.Ordinal));

                hold.Dispose();
            }
        }
        finally
        {
            Cleanup(root);
        }
    }
    /// <summary>
    /// DEF-095 НА БЫСТРОМ ПУТИ: 7-Zip тоже не заходит в кэш плагина.
    ///
    /// Проверка отдельная, потому что путь ДРУГОЙ: свой обход читает файлы сам, а 7-Zip получает
    /// список исключений ключом <c>-xr!</c>. Пропуск задан ПУТЁМ (`dsh-home\plugins\p1\runtime`) —
    /// и это замер: шаблон с разделителями 7-Zip сравнивает с путём записи (31.10.2026).
    /// Без 7-Zip на машине — `SkipWhen`, а не зелёное «ничего не проверили».
    /// </summary>
    [Fact]
    public void Быстрый_путь_тоже_не_берёт_кэш_плагина()
    {
        var sevenZip = SevenZip.Find();
        Assert.SkipWhen(sevenZip is null, "7-Zip на этой машине не найден — быстрый путь проверить нечем");

        var root = CreateEngineHome();
        try
        {
            var dsh = Path.Combine(root, "dsh-home");
            var archive = Path.Combine(root, "engine-fast.zip");
            var locked = Path.Combine(dsh, "plugins", "p1", "runtime", "default", "hash-store.sqlite");

            using var hold = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            var source = new BackupSource(
                dsh, "dsh-home", SkipRelativePaths: BackupPlanner.PluginRuntimeSkips(dsh));

            var result = ZipWriter.Write(archive, new[] { source }, sevenZipPath: sevenZip);

            Assert.True(result.Ok, result.Error);
            Assert.Equal(ZipWriterKind.SevenZip, result.Writer);

            var names = FilesInside(archive);

            Assert.Contains("dsh-home/plugins/p1/config.json", names);
            Assert.Contains("dsh-home/sessions/s1/log.txt", names);
            Assert.DoesNotContain(names, name => name.Contains("runtime", StringComparison.Ordinal));
        }
        finally
        {
            Cleanup(root);
        }
    }
}
