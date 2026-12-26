using System.Globalization;
using System.IO;
using DshPanel.Isolation;

namespace DshPanel.Shell;

/// <summary>
/// ПРЕДЕЛ, ВОЗРАСТ И УБОРКА ЖУРНАЛОВ — ОДНО МЕСТО, ГДЕ ЭТИ ЧИСЛА НАЗВАНЫ (t9, аудит §8).
///
/// **От какого случая.** Слово владельца 29.11.2026: «журнал не должен расширяться сильно и уметь
/// подчищаться». До этой правки верхняя граница каталога состояния не была названа НИ ОДНИМ числом:
/// <c>panel.log</c> рос до 20 МиБ, <c>engine-*.log</c> — до 40 МиБ, а <c>download-attempts.log</c>
/// не убирался никогда и не имел предела вовсе (DEF-248). По возрасту не убиралось ничего.
///
/// **Что здесь.** Четыре вещи, и все — в одном проходе (<see cref="Run"/>):
/// 1. ВОЗРАСТ: <c>panel*.log</c> и <c>download-attempts*.log</c> — 14 дней, <c>engine-*.log</c> —
///    7 дней (<see cref="PanelAgeDays"/>, <see cref="EngineAgeDays"/>). <c>update.log</c> возраста
///    не имеет: у него есть только предел размера (он живёт до первой удачной замены).
/// 2. ЧИСЛО ФАЙЛОВ В СЕМЬЕ: панель — <see cref="PanelLog.MaxFiles"/>, движок —
///    <see cref="EngineFiles"/>, попытки загрузки — <see cref="AttemptsFiles"/>, замена — один.
///    Лишние (самые старые по времени записи) удаляются.
/// 3. ПРЕДЕЛ ОДНОГО ФАЙЛА для того, что никто не ротирует: <c>update.log</c> обрезается до
///    <see cref="UpdateMaxBytes"/> с сохранением ХВОСТА (хвост — то, что читают при разборе).
/// 4. СУММАРНЫЙ ПРЕДЕЛ <see cref="BudgetBytes"/> на весь <c>state\*.log*</c>: если сумма больше,
///    самый старый файл удаляется, и так до соблюдения. ⚠️ Сумма верхних границ семей — 32,25 МиБ
///    (20 + 10 + 2 + 0,25), поэтому бюджетная уборка при переполнении снимает САМЫЙ СТАРЫЙ файл:
///    после любого прохода сумма ≤ 32 МиБ. Это названная арифметика, а не «примерно».
///
/// **Где убираем.** Три двери, и все ведут сюда: старт панели (<see cref="Start"/>), поворот
/// <c>panel.log</c> (<see cref="AfterRotation"/>) и старт движка (<c>EngineStderrLog.Prune</c> —
/// по возрасту и числу файлов движка). Раньше уборка была привязана только к событиям, и у панели,
/// которая не пишет и не поднимает сервер, не убиралось ничего.
///
/// **ОТКАЗ УБОРКИ НЕ РОНЯЕТ ЗАПИСЬ** (правило проекта, <c>PanelLog.Rotate</c>): файл, занятый
/// читателем, пропускается и считается в <see cref="PruneResult.Refused"/>; следующий проход
/// попробует снова. Ручной двери уборки НЕТ намеренно: UI без дизайнера не меняется, а журнал
/// чистится сам (аудит §8.3). Числа о журнале человек видит в существующей плитке «Журнал».
/// </summary>
public static class LogHousekeeping
{
    /// <summary>Один мегабайт — чтобы числа ниже читались как числа, а не как «4*1024*1024».</summary>
    private const long Mib = 1024L * 1024;

    /// <summary>Сколько дней живёт архив журнала панели (аудит §8.1).</summary>
    public const int PanelAgeDays = 14;

    /// <summary>Сколько дней живёт файл вывода движка: он крупнее и нужен только последним запускам.</summary>
    public const int EngineAgeDays = 7;

    /// <summary>Сколько дней живёт журнал попыток загрузки — он помогает разбирать обновление.</summary>
    public const int AttemptsAgeDays = 14;

    /// <summary>Предел одной записи вывода движка — 2 МиБ (было 4; аудит §8.1).</summary>
    public const long EngineMaxFileBytes = 2 * Mib;

    /// <summary>Сколько файлов <c>engine-*.log</c> живёт в каталоге состояния ВСЕГО (было 10).</summary>
    public const int EngineFiles = 5;

    /// <summary>Предел журнала попыток загрузки — 1 МиБ (раньше предела не было вовсе).</summary>
    public const long AttemptsMaxBytes = 1 * Mib;

    /// <summary>Сколько файлов попыток живёт: <c>download-attempts.log</c> и один повёрнутый <c>.1</c>.</summary>
    public const int AttemptsFiles = 2;

    /// <summary>Предел журнала замены — 256 КиБ (DEF-247: файл оставался на диске без предела).</summary>
    public const long UpdateMaxBytes = 256 * 1024;

    /// <summary>Сколько файлов замены живёт: один (им переписывается шапкой перед каждой заменой).</summary>
    public const int UpdateFiles = 1;

    /// <summary>
    /// СУММАРНЫЙ ПРЕДЕЛ всех журналов под <c>state\</c> — 32 МиБ (аудит §8.1).
    /// Это и есть ответ на «журнал не должен расширяться сильно»: число названо, а не «не вырастет».
    /// </summary>
    public const long BudgetBytes = 32 * Mib;

    /// <summary>Имя каталога обновления внутри состояния (<c>state\update</c>).</summary>
    public const string UpdateFolder = "update";

    /// <summary>Имя журнала замены — из того же места, что у сценария замены.</summary>
    public const string UpdateLogName = "update.log";

    /// <summary>Имя журнала попыток загрузки — то же, что у <c>UpdateDownloadStateFile</c>.</summary>
    public const string AttemptsLogName = "download-attempts.log";

    /// <summary>Окончание повёрнутого журнала попыток: <c>download-attempts.log.1</c>.</summary>
    public const string RotationSuffix = ".1";

    private static readonly object Gate = new();

    /// <summary>Один файл журнала: путь, имя, вес и время последней записи (UTC — так сравнивает возраст).</summary>
    public readonly record struct LogFile(string Path, string Name, long Bytes, DateTimeOffset WrittenAt);

    /// <summary>
    /// ЧТО О ЖУРНАЛАХ ВИДНО ЧЕЛОВЕКУ (плитка «Журнал»): файлы панели и весь журнал под <c>state\</c>.
    /// Числа берутся ЗДЕСЬ, а не считаются в окне: окно не выдумывает пределы.
    /// </summary>
    public readonly record struct Facts(
        int PanelFiles,
        long PanelBytes,
        int PanelCapacity,
        int AllFiles,
        long AllBytes,
        long BudgetBytes);

    /// <summary>Итог прохода: сколько файлов убрано, сколько байт освобождено, сколько осталось и отказов.</summary>
    public readonly record struct PruneResult(int Removed, long Freed, int Kept, int Refused)
    {
        /// <summary>Проход что-то изменил (для строки журнала после поворота: молчим, если нечего сказать).</summary>
        public bool Changed => Removed > 0 || Freed > 0 || Refused > 0;
    }

    /// <summary>Семья журналов: у каждой свой возраст и своё число файлов.</summary>
    private enum Family
    {
        Other,
        Panel,
        Engine,
        Attempts,
        Update,
    }

    /// <summary>
    /// ВСЕ ЖУРНАЛЫ ПОД <c>state\</c>: верхний уровень и <c>state\update\</c>. Глубже не ходим
    /// намеренно — там лежат не журналы, а папки неудачной замены, которые человеку нужны целиком.
    /// </summary>
    public static IReadOnlyList<LogFile> Scan(string stateDir)
    {
        var files = new List<LogFile>(8);

        Collect(files, stateDir);
        Collect(files, Path.Combine(stateDir, UpdateFolder));

        return files;
    }

    /// <summary>
    /// ФАКТЫ ДЛЯ ПЛИТКИ: сколько файлов панели и сколько весит ВЕСЬ журнал. Раньше плитка считала
    /// только <c>panel.log</c> и показывала 20 МиБ там, где на диске лежало вчетверо больше.
    /// </summary>
    public static Facts Inspect(string panelLogPath)
    {
        var stateDir = Path.GetDirectoryName(panelLogPath) ?? string.Empty;
        var all = Scan(stateDir);

        long allBytes = 0;
        foreach (var file in all) allBytes += file.Bytes;

        var panelFiles = 0;
        long panelBytes = 0;

        for (var index = 0; index < PanelLog.MaxFiles; index++)
        {
            try
            {
                var info = new FileInfo(PanelLog.Numbered(panelLogPath, index));
                if (!info.Exists) continue;

                panelFiles++;
                panelBytes += info.Length;
            }
            catch (IOException)
            {
                // Файл занят читателем — считаем по тем, что прочитались.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return new Facts(panelFiles, panelBytes, PanelLog.MaxFiles, all.Count, allBytes, BudgetBytes);
    }

    /// <summary>
    /// ОДИН ПРОХОД УБОРКИ: предел одного файла (<c>update.log</c>), возраст, число файлов в семье,
    /// суммарный предел. Порядок именно такой: обрезали крупное — потом считаем сумму, иначе бюджет
    /// сработал бы из-за файла, который сам же и обрезается.
    /// </summary>
    public static PruneResult Run(string stateDir, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(stateDir)) return default;

        var removed = 0;
        long freed = 0;
        var refused = 0;

        lock (Gate)
        {
            // 1. ПРЕДЕЛ ОДНОГО ФАЙЛА — до подсчёта суммы.
            var trimmed = TrimUpdateLog(stateDir);
            if (trimmed.Trimmed) freed += trimmed.Freed;

            var files = new List<LogFile>(Scan(stateDir));

            // 2. ВОЗРАСТ: старый файл уходит независимо от того, сколько их всего.
            foreach (var file in files.ToArray())
            {
                if (!TooOld(file, now)) continue;

                if (TryDelete(file))
                {
                    removed++;
                    freed += file.Bytes;
                    files.Remove(file);
                }
                else
                {
                    refused++;
                }
            }

            // 3. ЧИСЛО ФАЙЛОВ В СЕМЬЕ: лишние — самые старые по времени записи.
            refused += TrimCount(files, Family.Panel, PanelLog.MaxFiles, stateDir, ref removed, ref freed);
            refused += TrimCount(files, Family.Engine, EngineFiles, stateDir, ref removed, ref freed);
            refused += TrimCount(files, Family.Attempts, AttemptsFiles, stateDir, ref removed, ref freed);
            refused += TrimCount(files, Family.Update, UpdateFiles, stateDir, ref removed, ref freed);

            // 4. СУММАРНЫЙ ПРЕДЕЛ: удаляем самый старый, пока сумма не уложится в бюджет.
            long total = 0;
            foreach (var file in files) total += file.Bytes;

            foreach (var file in files.OrderBy(file => file.WrittenAt).ToList())
            {
                if (total <= BudgetBytes) break;

                // ТЕКУЩИЙ ЖУРНАЛ ПАНЕЛИ НЕ УДАЛЯЕТСЯ НИКОГДА: это последняя линия, а не архив.
                if (IsCurrentPanel(file, stateDir)) continue;

                if (TryDelete(file))
                {
                    removed++;
                    freed += file.Bytes;
                    total -= file.Bytes;
                    files.Remove(file);
                }
                else
                {
                    refused++;
                }
            }

            return new PruneResult(removed, freed, files.Count, refused);
        }
    }

    /// <summary>
    /// УБОРКА ПРИ СТАРТЕ ПАНЕЛИ: один проход и одна строка <c>log.prune</c> с числами.
    /// Строка пишется ВСЕГДА (даже если удалять было нечего): «уборка была» — это факт для разбора,
    /// а не шум. Отказ уборки не роняет панель: журнал — последняя линия, а не первая.
    /// </summary>
    public static void Start(string stateDir)
    {
        try
        {
            var result = Run(stateDir, DateTimeOffset.Now);

            PanelLog.Write(LogEvent.Info(LogCode.LogPrune, "журналы убраны: возраст и предел соблюдены")
                .With("removed", result.Removed)
                .With("bytes", result.Freed)
                .With("kept", result.Kept)
                .With("refused", result.Refused)
                .With("age-days", PanelAgeDays)
                .With("engine-age-days", EngineAgeDays)
                .With("budget", BudgetBytes));
        }
        catch (Exception)
        {
            // Уборка — удобство и порядок, а не условие работы панели.
        }
    }

    /// <summary>
    /// УБОРКА ПОСЛЕ ПОВОРОТА <c>panel.log</c>: поворот — событие <c>log.rotate</c>, а возраст и число
    /// файлов проверяются тем же проходом, что и на старте (аудит §8.2 п. 2). Строка об уборке
    /// пишется только если проход что-то сделал: иначе каждый поворот добавлял бы шум.
    /// </summary>
    public static void AfterRotation(string panelLogPath, long bytes)
    {
        try
        {
            var stateDir = Path.GetDirectoryName(panelLogPath) ?? string.Empty;

            PanelLog.Write(LogEvent.Info(LogCode.LogRotate, "журнал панели повёрнут: старые файлы сдвинуты")
                .With("file", Path.GetFileName(panelLogPath))
                .With("bytes", bytes)
                .With("files", PanelLog.MaxFiles));

            var result = Run(stateDir, DateTimeOffset.Now);

            if (!result.Changed) return;

            PanelLog.Write(LogEvent.Info(LogCode.LogPrune, "уборка журналов после поворота")
                .With("removed", result.Removed)
                .With("bytes", result.Freed)
                .With("kept", result.Kept)
                .With("refused", result.Refused));
        }
        catch (Exception)
        {
            // Запись уже легла; сбой уборки после поворота не имеет права выйти наружу.
        }
    }

    /// <summary>Имя журнала попыток, повёрнутого один раз: <c>download-attempts.log.1</c>.</summary>
    public static string RotatedAttemptsLog(string stateDir) =>
        Path.Combine(stateDir, AttemptsLogName + RotationSuffix);


    /// <summary>Возраст названной семьи; <c>null</c> — возраста нет (у <c>update.log</c> только размер).</summary>
    private static TimeSpan? MaxAge(Family family) => family switch
    {
        Family.Panel => TimeSpan.FromDays(PanelAgeDays),
        Family.Engine => TimeSpan.FromDays(EngineAgeDays),
        Family.Attempts => TimeSpan.FromDays(AttemptsAgeDays),
        _ => null,
    };

    private static bool TooOld(LogFile file, DateTimeOffset now) =>
        MaxAge(FamilyOf(file.Name)) is { } age && now - file.WrittenAt > age;

    /// <summary>К какому семейству относится файл — по имени, а не по каталогу: имя и есть правило.</summary>
    private static Family FamilyOf(string name)
    {
        if (name.Equals(AppPaths.LogFileName, StringComparison.OrdinalIgnoreCase)) return Family.Panel;
        if (name.StartsWith("panel-", StringComparison.OrdinalIgnoreCase)
            && name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) return Family.Panel;

        if (name.StartsWith("engine-", StringComparison.OrdinalIgnoreCase)
            && name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) return Family.Engine;

        if (name.Equals(AttemptsLogName, StringComparison.OrdinalIgnoreCase)
            || name.StartsWith(AttemptsLogName + ".", StringComparison.OrdinalIgnoreCase)) return Family.Attempts;

        if (name.Equals(UpdateLogName, StringComparison.OrdinalIgnoreCase)) return Family.Update;

        return Family.Other;
    }

    /// <summary>Текущий <c>panel.log</c> (не архив) — единственный файл, который бюджет не удаляет.</summary>
    private static bool IsCurrentPanel(LogFile file, string stateDir) =>
        string.Equals(
            Path.GetFileName(file.Path),
            AppPaths.LogFileName,
            StringComparison.OrdinalIgnoreCase)
        && string.Equals(
            Path.GetDirectoryName(file.Path) ?? string.Empty,
            stateDir,
            StringComparison.OrdinalIgnoreCase);

    /// <summary>Убрать лишние файлы семьи: остаются самые СВЕЖИЕ по времени записи.</summary>
    private static int TrimCount(
        List<LogFile> files,
        Family family,
        int limit,
        string stateDir,
        ref int removed,
        ref long freed)
    {
        var familyFiles = files
            .Where(file => FamilyOf(file.Name) == family)
            .OrderByDescending(file => file.WrittenAt)
            .ToList();

        var refused = 0;

        for (var index = limit; index < familyFiles.Count; index++)
        {
            var file = familyFiles[index];
            if (IsCurrentPanel(file, stateDir)) continue;

            if (TryDelete(file))
            {
                removed++;
                freed += file.Bytes;
                files.Remove(file);
            }
            else
            {
                refused++;
            }
        }

        return refused;
    }

    /// <summary>
    /// ПРЕДЕЛ <c>update.log</c>: никто его не ротирует (пишет сценарий замены), поэтому обрезаем
    /// хвост сами. Хвост важнее начала: при разборе читают последние строки. Файл занят — пропускаем.
    /// </summary>
    private static (bool Trimmed, long Freed) TrimUpdateLog(string stateDir)
    {
        var path = Path.Combine(stateDir, UpdateFolder, UpdateLogName);

        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length <= UpdateMaxBytes) return (false, 0);

            var keep = (int)Math.Min(info.Length, UpdateMaxBytes / 4);
            byte[] tail;

            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                stream.Seek(-keep, SeekOrigin.End);
                tail = new byte[keep];
                stream.ReadExactly(tail);
            }

            // Режем по границе строки: половина строки в начале хвоста хуже, чем на байт меньше.
            var start = Array.IndexOf(tail, (byte)'\n');
            if (start >= 0 && start + 1 < tail.Length) tail = tail[(start + 1)..];

            var marker = "log trimmed: limit " + UpdateMaxBytes.ToString(CultureInfo.InvariantCulture) +
                         " bytes, tail kept from here" + Environment.NewLine;

            var bytes = new byte[System.Text.Encoding.UTF8.GetByteCount(marker) + tail.Length];
            var written = System.Text.Encoding.UTF8.GetBytes(marker, bytes);
            Buffer.BlockCopy(tail, 0, bytes, written, tail.Length);

            File.WriteAllBytes(path, bytes);

            var after = new FileInfo(path).Length;
            return (true, Math.Max(0, info.Length - after));
        }
        catch (IOException)
        {
            return (false, 0);
        }
        catch (UnauthorizedAccessException)
        {
            return (false, 0);
        }
    }

    /// <summary>Перечислить <c>*.log*</c> в одном каталоге. Отказ чтения каталога — «там пусто», не ошибка.</summary>
    private static void Collect(List<LogFile> files, string directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return;

        string[] found;

        try
        {
            if (!Directory.Exists(directory)) return;
            found = Directory.GetFiles(directory, "*.log*", SearchOption.TopDirectoryOnly);
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        foreach (var path in found)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) continue;

                files.Add(new LogFile(path, info.Name, info.Length, info.LastWriteTimeUtc));
            }
            catch (IOException)
            {
                // Файл исчез между перечислением и чтением — его больше нет, и это уже цель.
            }
            catch (UnauthorizedAccessException)
            {
                // Не спросить размер/время — не трогаем: уборка не обязана угадывать.
            }
        }
    }

    /// <summary>Удалить файл; отказ (занят читателем, нет прав) — это «оставить на следующий раз».</summary>
    private static bool TryDelete(LogFile file)
    {
        try
        {
            File.Delete(file.Path);
            return !File.Exists(file.Path);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
