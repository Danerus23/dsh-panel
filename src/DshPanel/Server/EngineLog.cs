using System.Globalization;
using System.Text.RegularExpressions;
using DshPanel.Shell;

namespace DshPanel.Server;

/// <summary>
/// Что панель записывает в журнал из вывода движка.
///
/// Зачем отдельный класс, а не «пишем строку как есть». Движок печатает ссылку входа
/// со СЛУЧАЙНЫМ ТОКЕНОМ запуска (`dsh web: http://127.0.0.1:…?token=…`, `docs\ENGINE.md` §6),
/// и журнал панели — файл на диске. Токен в файле переживёт сессию и окажется в резервной
/// копии; в v1 такая ссылка лежала в `web-url.txt` и считалась секретом.
///
/// Поэтому в журнал уходит строка с вырезанным токеном, и это МАСКИРОВАНИЕ, а не удаление
/// строки: без вывода движка «сервер не поднялся» объяснить нечем.
/// </summary>
public static class EngineLog
{
    /// <summary>Токен в ссылке: <c>token=…</c> до пробела, амперсанда или кавычки.</summary>
    private static readonly Regex TokenPattern = new(
        @"token=[^\s&""']+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex TokenJsonPattern = new(
        @"""token""\s*:\s*""[^""]*""", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string Redact(string? line)
    {
        if (string.IsNullOrEmpty(line)) return string.Empty;

        var redacted = TokenPattern.Replace(line, "token=***");
        redacted = TokenJsonPattern.Replace(redacted, "\"token\":\"***\"");
        return redacted.TrimEnd();
    }
}

/// <summary>
/// ФАЙЛ ВЫВОДА ДВИЖКА — <c>state\engine-&lt;pid&gt;.log</c> (DEF-186, слово владельца 15.11.2026).
///
/// **ПИШЕТ ЕГО НЕ ПАНЕЛЬ, А ХОСТ ВЫВОДА (t32).** До круга 13 панель запускала движок с
/// <c>RedirectStandardOutput/Error = true</c> и сама писала сюда строки из труб. Труба была
/// привязана к процессу панели: когда панель завершилась (владелец запустил новую сборку —
/// сервер при этом НЕ гасится), труба умерла, и движок на следующей записи в stdout получил
/// broken pipe и вышел кодом 1, не сумев сказать причину. Поэтому теперь файл открывает
/// и ведёт <see cref="EngineHostScript"/> — ребёнок панели, который переживает её выход.
/// Здесь остались: путь файла (одно место), заведение пустого файла на старте, уборка старых
/// файлов и чтение хвоста для записи о падении.
///
/// **Формат файла** (его держит хост, а не панель): <c>дата время.мс out| строка</c> или
/// <c>err| строка</c>. Метка потока нужна, потому что оба потока идут в один файл; дата —
/// потому что файл переживает полночь и перезапуск панели (DEF-243).
///
/// **Пределы названы числами (чтобы <c>state\</c> не рос бесконечно), и числа — из одного места
/// (<see cref="LogHousekeeping"/>, t9):**
/// * одна запись — не больше <see cref="MaxFileBytes"/> (2 МиБ); дошла — следующая идёт в
///   <c>engine-&lt;pid&gt;-2.log</c>, потом <c>-3</c> и так далее, всего не больше
///   <see cref="MaxFiles"/> (5) файлов на один запуск движка (ротацию внутри запуска делает хост);
/// * в каталоге состояния живёт не больше <see cref="MaxFiles"/> файлов <c>engine-*.log</c> ВСЕГО
///   (по всем запускам): при создании нового самые старые удаляются по времени записи;
/// * файл старше <see cref="LogHousekeeping.EngineAgeDays"/> дней убирается независимо от их числа —
///   возраст снимается ЗДЕСЬ ЖЕ (t9), потому что движок может и не запускаться неделями;
/// * худший случай — 5 x 2 МиБ = 10 МиБ на каталог (было 40 МиБ; названная граница, а не «не вырастет»).
///
/// **Секреты.** Строку вывода маскирует хост? Нет — маску ставит <see cref="EngineLog.Redact"/>
/// в двух местах: панель помнит строки (<c>ServerController.Remember</c>) и запись о завершении
/// (<see cref="EngineExitReport"/>). Сам файл — ЛОКАЛЬНЫЕ ДАННЫЕ ВЛАДЕЛЬЦА (<c>state\</c>):
/// в репозиторий и в отчёты он не уезжает, в отчёте называются только путь, числа и факт находки.
/// </summary>
public sealed class EngineStderrLog : IDisposable
{
    /// <summary>Приставка имени файла: <c>engine-</c>.</summary>
    public const string NamePrefix = "engine-";

    /// <summary>Окончание имени файла: <c>.log</c>.</summary>
    public const string NameSuffix = ".log";

    /// <summary>Сколько файлов вывода движка хранится в каталоге состояния (и столько же — на запуск).</summary>
    public const int MaxFiles = LogHousekeeping.EngineFiles;

    /// <summary>Предел одной записи — 2 МиБ (см. объяснение выше).</summary>
    public const long MaxFileBytes = LogHousekeeping.EngineMaxFileBytes;

    private readonly string _directory;
    private readonly int _pid;
    private readonly int _maxFiles;
    private readonly Func<DateTimeOffset> _clock;

    private bool _prepared;

    internal EngineStderrLog(string directory, int pid, int maxFiles, Func<DateTimeOffset> clock)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(clock);

        _directory = directory;
        _pid = pid;
        _maxFiles = Math.Max(1, maxFiles);
        _clock = clock;

        // ФАЙЛ ЗАВОДИТСЯ СРАЗУ, ПУСТЬ ПУСТОЙ: он обязан существовать уже на старте движка,
        // а не только после первой строки — иначе у молчащего движка улики нет вовсе.
        // Отказ (нет прав/диска) не роняет сервер: хост заведёт файл при первой же строке.
        try
        {
            Prepare();
        }
        catch (IOException error)
        {
            // Каталог недоступен — журнал молчит, сервер работает. Но причину ЗАПОМИНАЕМ:
            // окно и журнал панели обязаны назвать её, а не гадать «файла нет» (F5).
            Failure = error.Message;
        }
        catch (UnauthorizedAccessException error)
        {
            Failure = error.Message;
        }
    }

    /// <summary>
    /// ПРИЧИНА ОТКАЗА ЖУРНАЛА (F5): пусто — журнал завёлся; не пусто — почему нет.
    /// Ставится один раз и не затирается успешной строкой: «файл не создался» — событие.
    /// </summary>
    public string? Failure { get; private set; }

    /// <summary>
    /// ОТКРЫТЬ ЖУРНАЛ ДВИЖКА для процесса <paramref name="pid"/> в каталоге данных панели:
    /// убрать старые файлы и завести текущий пустой.
    /// <c>null</c> — каталога нет (прогон без права на данные панели): тогда файла не будет,
    /// и это не ошибка — сам сервер от этого не страдает.
    /// </summary>
    public static EngineStderrLog? TryOpen(string? directory, int pid, Func<DateTimeOffset>? clock = null) =>
        string.IsNullOrWhiteSpace(directory) || pid <= 0
            ? null
            : new EngineStderrLog(directory!, pid, MaxFiles, clock ?? (() => DateTimeOffset.Now));

    /// <summary>Имя записи: <c>engine-&lt;pid&gt;.log</c>, дальше <c>engine-&lt;pid&gt;-2.log</c> и так далее.</summary>
    public static string FileName(int pid, int index = 0) =>
        index <= 0
            ? NamePrefix + pid.ToString(CultureInfo.InvariantCulture) + NameSuffix
            : NamePrefix + pid.ToString(CultureInfo.InvariantCulture) + "-"
              + (index + 1).ToString(CultureInfo.InvariantCulture) + NameSuffix;

    /// <summary>Полный путь записи — ОДНО место, где он собирается.</summary>
    public static string PathFor(string directory, int pid, int index = 0) =>
        System.IO.Path.Combine(directory, FileName(pid, index));

    /// <summary>Куда пишет хост (для журнала проверки, не для человека в окне).</summary>
    public string CurrentPath => PathFor(_directory, _pid, 0);

    /// <summary>
    /// ХВОСТ ФАЙЛА ВЫВОДА — последние строки для записи о падении.
    ///
    /// **Зачем.** В журнале владельца 29.11.2026 событие падения сказало <c>tail=0</c> при файле
    /// 42 КБ: панель помнила только то, что успела услышать из трубы, а труба к тому времени уже
    /// умерла. Теперь, если памяти нет, хвост читается ИЗ ФАЙЛА — он и есть улика.
    /// Пустой список — файла нет, он пуст или прочитать не удалось.
    /// </summary>
    public static IReadOnlyList<string> Tail(string? directory, int pid, int maxLines)
    {
        if (string.IsNullOrWhiteSpace(directory) || pid <= 0 || maxLines <= 0)
            return Array.Empty<string>();

        var path = PathFor(directory!, pid);

        try
        {
            if (!File.Exists(path)) return Array.Empty<string>();

            var lines = File.ReadAllLines(path);
            var tail = new List<string>(Math.Min(maxLines, lines.Length));

            for (var index = lines.Length - 1; index >= 0 && tail.Count < maxLines; index--)
            {
                if (lines[index].Trim().Length == 0) continue;
                tail.Add(lines[index]);
            }

            tail.Reverse();
            return tail;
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

    /// <summary>
    /// Файл открытым не держится: строки в него пишет хост, а панель только читает. Метод оставлен,
    /// чтобы у вызывающих было одно место «закончить журнал» — и оно ничего не ломает.
    /// </summary>
    public void Dispose()
    {
    }

    /// <summary>Первый раз: каталог есть, старые файлы убраны, пустой файл этого запуска заведён.</summary>
    private void Prepare()
    {
        if (_prepared) return;

        Directory.CreateDirectory(_directory);

        Prune();

        // ПУСТОЙ ФАЙЛ ЗАВОДИТСЯ ЗДЕСЬ ЖЕ: он должен существовать уже на старте движка, а не только
        // после первой строки (у молчащего движка иначе не было бы ни одной улики).
        Touch(CurrentPath);

        _prepared = true;
    }

    /// <summary>Завести файл, если его нет (открыть на дописывание и закрыть: ноль байт).</summary>
    private static void Touch(string path)
    {
        using var stream = new FileStream(
            path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.None);
    }

    /// <summary>
    /// УБРАТЬ ЛИШНИЕ ФАЙЛЫ ВЫВОДА: в каталоге живёт не больше <see cref="MaxFiles"/> файлов
    /// <c>engine-*.log</c>, и ни один не старше <see cref="LogHousekeeping.EngineAgeDays"/> дней (t9).
    /// Самые старые по времени записи удаляются первыми.
    /// </summary>
    private void Prune()
    {
        string[] files;

        try
        {
            files = Directory.GetFiles(_directory, NamePrefix + "*" + NameSuffix);
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        var others = new List<(string Path, DateTime At)>(files.Length);

        foreach (var file in files)
        {
            // СВОЙ файл не трогаем: он дописывается (и может быть ещё пуст).
            if (string.Equals(file, CurrentPath, StringComparison.OrdinalIgnoreCase)) continue;

            try
            {
                others.Add((file, File.GetLastWriteTimeUtc(file)));
            }
            catch (IOException)
            {
                // Файл исчез между перечислением и чтением — его больше нет, и это уже цель.
            }
            catch (UnauthorizedAccessException)
            {
                // Не спросить время — считаем старым? Нет: не трогаем чужое, если не знаем.
            }
        }

        others.Sort((left, right) => right.At.CompareTo(left.At));

        var cutoff = _clock().UtcDateTime - TimeSpan.FromDays(LogHousekeeping.EngineAgeDays);

        for (var index = 0; index < others.Count; index++)
        {
            // ВОЗРАСТ СИЛЬНЕЕ ЧИСЛА: файл старше срока уходит, даже если по счёту он бы ещё влез.
            var keep = index < _maxFiles - 1 && others[index].At >= cutoff;
            if (keep) continue;

            try
            {
                File.Delete(others[index].Path);
            }
            catch (IOException)
            {
                // Занятый файл переживёт этот запуск — уберётся в следующий раз.
            }
            catch (UnauthorizedAccessException)
            {
                // Нет прав — то же самое: не наша беда в этот миг.
            }
        }
    }
}
