using System.Globalization;
using DshPanel.Isolation;
using DshPanel.Localization;

namespace DshPanel.Shell;

/// <summary>
/// Журнал панели: строка со временем в файл под корнем прогона.
///
/// Зачем отдельно, а не «просто Console». Панель — приложение без консоли, и её вывод
/// не видит никто. А урок v1 прямой: **подавленное решение обязано быть видно в журнале**,
/// иначе «панель молчала» ничем не объяснить — ни человеку, ни проверке.
///
/// Путь берётся из <see cref="RunContext"/>, поэтому в изолированном прогоне журнал ложится
/// под его корень и чужих файлов не касается.
///
/// **Предел назван числом (BAD-DAY A, S17).** Прежде <c>panel.log</c> рос без предела — и в «плохой
/// день» именно он и был нужен. Теперь ротация: <see cref="MaxFiles"/> файлов по <see cref="MaxBytes"/>.
///
/// **УБОРКА (t9).** Ротация — только по размеру; возраст (14 дней), число файлов в семье и суммарный
/// предел <see cref="LogHousekeeping.BudgetBytes"/> на весь <c>state\</c> проверяет
/// <see cref="LogHousekeeping"/> — при старте панели и сразу после поворота. Поворот и уборка
/// называют себя строками <c>log.rotate</c> / <c>log.prune</c> с числами.
///
/// **ФОРМАТ И МАСКА (t8).** Строка события — <c>дата время.мс уровень код поля | слова</c>
/// (<see cref="LogEvent"/>), а маска путей и секретов стоит в САМОЙ ДВЕРИ (<see cref="LogMask"/>):
/// 282 вызова по-прежнему пишут строку и не знают про личные данные, но на диск личные данные
/// не попадают. Разбор и решения — <c>_team\redesign\LOGGING-AUDIT.md</c> §2, §7.1, §7.3.
///
/// **Отказ записи больше не глотается молча (S16).** Он запоминается в <see cref="Failure"/> —
/// окно и проверка могут его назвать; сама панель из-за журнала не падает.
/// </summary>
public static class PanelLog
{
    /// <summary>Предел одного файла журнала панели — 4 МиБ (как у вывода сервера DSH).</summary>
    public const long MaxBytes = 4L * 1024 * 1024;

    /// <summary>Сколько файлов журнала панели хранится: <c>panel.log</c> и до <see cref="MaxFiles"/>−1 старых.</summary>
    public const int MaxFiles = 5;

    private static readonly object Gate = new();

    /// <summary>
    /// ПОСЛЕДНИЙ ОТКАЗ ЗАПИСИ — строкой для окна; <c>null</c> — писать удаётся.
    /// Ставится один раз и не затирается успехом: «журнал перестал писаться» — событие, а не шум.
    /// </summary>
    public static string? Failure { get; private set; }

    /// <summary>ШОВ ПРОВЕРОК: показать окну отказ записи, не ломая диск. Не для боевого кода.</summary>
    internal static void NoteFailureForTests(string? text) => Failure = text;
    /// <summary>
    /// ЗАПИСАТЬ СТРОКУ — ЕДИНСТВЕННАЯ ДВЕРЬ ФАЙЛА (282 вызова зовут её и не знают про маску).
    /// Маска путей и секретов стоит ЗДЕСЬ, а не у вызывающих: забыть её тогда невозможно
    /// (DEF-241 — ровно про «забыли на одной строке, и она уехала в отчёт»).
    ///
    /// **МЕТКУ ВРЕМЕНИ СТАВИТ РОВНО ОДНО МЕСТО.** Строка события приходит уже с меткой
    /// (<see cref="LogEvent.Format"/> — у неё есть миллисекунды), и вторую ей ставить нельзя:
    /// иначе в журнале было бы «дата время дата время.мс». Признак готовой строки —
    /// <see cref="HasStamp"/>; у обычных текстовых записей его нет, и метка ставится здесь.
    /// </summary>
    public static void Write(string line)
    {
        if (string.IsNullOrEmpty(line)) return;

        var text = LogMask.Line(line);

        Append(HasStamp(text)
            ? text
            : string.Concat(
                DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                " ",
                text));
    }

    /// <summary>
    /// ЗАПИСАТЬ СОБЫТИЕ (t8): время с миллисекундами, уровень, код, поля и слова человеку —
    /// одной строкой (<see cref="LogEvent"/>). Формат проверяется прогоном без диска;
    /// маска применяется к готовой строке — и к полям тоже, на случай секрета в <c>msg=</c>.
    /// </summary>
    public static void Write(LogEvent item)
    {
        ArgumentNullException.ThrowIfNull(item);

        Write(item.Format(DateTimeOffset.Now));
    }

    /// <summary>
    /// СТРОКА НАЧИНАЕТСЯ С МЕТКИ ВРЕМЕНИ — значит она уже собрана <see cref="LogEvent"/>.
    /// Отдельной дверью, потому что это решение, и оно проверяется прогоном (а не гаданием
    /// по длине строки).
    /// </summary>
    internal static bool HasStamp(string? line) =>
        !string.IsNullOrEmpty(line) && StampPrefix.IsMatch(line);

    private static readonly System.Text.RegularExpressions.Regex StampPrefix = new(
        @"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} ",
        System.Text.RegularExpressions.RegexOptions.Compiled);


    /// <summary>
    /// Дописать готовую строку в файл под корнем прогона: поворот, запись, уборка после поворота.
    /// Контекста прогона нет (окно съёмки, проверка без панели) — писать некуда и незачем.
    /// </summary>
    private static void Append(string stamped)
    {
        string path;

        try
        {
            path = RunContext.Current.Paths.LogFile;
        }
        catch (InvalidOperationException)
        {
            // Контекста прогона нет вовсе (окно съёмки, проверка без панели): это НЕ «журнал
            // перестал писаться». Писать сюда нечего и незачем — и тревога была бы ложной.
            return;
        }

        var rotated = AppendAt(path, stamped);

        // ПОВОРОТ НАЗЫВАЕТ СЕБЯ И УБИРАЕТ СТАРОЕ (t9, аудит §8.2). Уборка стоит ПОСЛЕ записи
        // и вне замка: строка уже на диске, а отказ уборки не имеет права её отменить.
        if (rotated > 0) LogHousekeeping.AfterRotation(path, rotated);
    }

    /// <summary>
    /// ЗАПИСЬ В НАЗВАННЫЙ ФАЙЛ — шов проверок: окно и проверка без контекста прогона пишут сюда.
    /// Возвращает вес повёрнутого файла; 0 — поворота не было.
    /// </summary>
    internal static long AppendAt(string path, string stamped)
    {
        var rotated = 0L;

        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            lock (Gate)
            {
                rotated = Rotate(path);

                File.AppendAllText(path, stamped + Environment.NewLine);
            }
        }
        catch (Exception)
        {
            // Журнал не имеет права уронить панель: он последняя линия, а не первая.
            // Но и молчать об отказе больше нельзя — иначе в «плохой день» разбираться не по чему.
            Failure ??= string.Format(
                CultureInfo.CurrentCulture,
                Loc.T("PanelLogWriteFailedFormat"),
                SafeStateFolder());

            return 0;
        }

        return rotated;
    }

    /// <summary>
    /// РОТАЦИЯ: файл дорос до предела — старые сдвигаются, текущий становится <c>panel-1.log</c>.
    /// Ошибки уборки не роняют запись: не убрали — попробуем в следующий раз.
    /// Возвращает вес повёрнутого файла (0 — поворота не было): по нему пишется событие
    /// <c>log.rotate</c> с числом, а не «что-то повернулось».
    /// </summary>
    internal static long Rotate(string path)
    {
        long size = 0;

        try
        {
            var current = new FileInfo(path);
            if (!current.Exists || current.Length < MaxBytes) return 0;

            size = current.Length;

            var oldest = Numbered(path, MaxFiles - 1);
            if (File.Exists(oldest)) File.Delete(oldest);

            for (var index = MaxFiles - 2; index >= 1; index--)
            {
                var from = Numbered(path, index);
                if (File.Exists(from)) File.Move(from, Numbered(path, index + 1), overwrite: true);
            }

            File.Move(path, Numbered(path, 1), overwrite: true);
        }
        catch (IOException)
        {
            // Файл занят читателем — запись продолжается, уборка подождёт.
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }

        return size;
    }

    /// <summary>Имя архивного файла: <c>panel-1.log</c>, <c>panel-2.log</c>…</summary>
    public static string Numbered(string path, int index)
    {
        var dir = Path.GetDirectoryName(path) ?? string.Empty;
        var name = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);

        return Path.Combine(dir, index <= 0 ? name + extension : name + "-" + index.ToString(CultureInfo.InvariantCulture) + extension);
    }

    private static string SafeStateFolder()
    {
        try
        {
            return DisplayMask.Path(Path.GetDirectoryName(RunContext.Current.Paths.LogFile) ?? string.Empty);
        }
        catch
        {
            return string.Empty;
        }
    }
}
