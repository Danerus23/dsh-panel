using System.Globalization;
using System.Text;

namespace DshPanel.Shell;

/// <summary>
/// УРОВЕНЬ СТРОКИ ЖУРНАЛА — три и только три (аудит §7.1).
///
/// Почему не больше: журнал читает человек глазами, а разбирает грепом; пять уровней дали бы
/// спор «это warning или error» на каждой строке и ничего не добавили бы к делу.
/// </summary>
public enum LogLevel
{
    /// <summary>Обычное событие: что-то произошло и это правда о работе.</summary>
    Info,

    /// <summary>Внимание: отказ без поломки, сторож, подозрение — читать, но чинить нечего.</summary>
    Warning,

    /// <summary>Поломка: то, из-за чего человек пришёл к журналу.</summary>
    Error,
}

/// <summary>
/// КОДЫ СОБЫТИЙ — ЗАКРЫТЫЙ СПИСОК (аудит §7.2). Латинские, точечные, не переводятся.
///
/// Зачем константы, а не строки на месте: код читает машина (грепом и будущей уборкой), и опечатка
/// в одном месте развела бы «srv.exit.self» на два разных события. Здесь же видно весь состав —
/// и видно, чего в журнале ещё НЕТ.
/// </summary>
public static class LogCode
{
    /// <summary>Панель запущена: версия, режим, корень. Первое событие файла.</summary>
    public const string PanelStart = "panel.start";

    /// <summary>Панель вышла: сколько прожила и почему.</summary>
    public const string PanelExit = "panel.exit";

    /// <summary>Необработанное исключение — строка перед смертью процесса.</summary>
    public const string PanelFatal = "panel.fatal";

    /// <summary>Фоновая операция окна упала: исключение названо, а не проглочено.</summary>
    public const string UiOperationFailed = "ui.op.fail";

    /// <summary>
    /// ВРАЩЕНИЕ ЗНАЧКА: старт и остановка. Заведено 05.12.2026 по живому спору «анимация есть / её не видно»:
    /// без этих двух строк нельзя отличить «остановили» от «крутится, но глазу не видно».
    /// </summary>
    public const string UiSpin = "ui.spin";

    /// <summary>Старт сервера начинается: чем и куда поднимаем.</summary>
    public const string ServerStartTry = "srv.start.try";

    /// <summary>Порт ответил впервые после старта: сколько это заняло.</summary>
    public const string ServerReady = "srv.ready";

    /// <summary>Сервер поднялся и отвечает.</summary>
    public const string ServerStartOk = "srv.start.ok";

    /// <summary>Сервер не поднялся: причина названа ключом, длительность и код приложены.</summary>
    public const string ServerStartFail = "srv.start.fail";

    /// <summary>Порт нельзя занять: кто держит — сказано (никто · номер процесса · неизвестно).</summary>
    public const string ServerBindFail = "srv.bind.fail";

    /// <summary>Смена состояния сервера — не каждый такт, только перемена.</summary>
    public const string ServerProbe = "srv.probe";

    /// <summary>Сервер завершился сам (панель его не гасила).</summary>
    public const string ServerExitSelf = "srv.exit.self";

    /// <summary>Сервер остановила панель: кто и как.</summary>
    public const string ServerExitByPanel = "srv.exit.by-panel";

    /// <summary>Сервер завершился, ничего не сказав: файл вывода есть и пуст.</summary>
    public const string ServerExitSilent = "srv.exit.silent";

    /// <summary>Сервер молчал весь запуск — баннера входа в выводе не было.</summary>
    public const string ServerSilent = "srv.silent";

    /// <summary>Вывод движка свёрнут в счётчик: строк много, улик нет.</summary>
    public const string ServerOutputBulk = "srv.out.bulk";

    /// <summary>Попытка спросить баланс: агент, источник, найден ли ключ.</summary>
    public const string BalanceTry = "bal.try";

    /// <summary>Баланс получен — БЕЗ СУММЫ (деньги в журнал не пишутся вовсе).</summary>
    public const string BalanceOk = "bal.ok";

    /// <summary>Баланс не получен: признак, HTTP-код, длительность, причина.</summary>
    public const string BalanceFail = "bal.fail";

    /// <summary>Баланс ниже порога — БЕЗ СУММЫ.</summary>
    public const string BalanceLow = "bal.low";

    /// <summary>Копия начинается: вид, корни, сколько снимать.</summary>
    public const string BackupStart = "bk.start";

    /// <summary>Шаг копии: где именно она сейчас.</summary>
    public const string BackupStep = "bk.step";

    /// <summary>Копия снята: размеры, файлы, длительность, проверка.</summary>
    public const string BackupOk = "bk.ok";

    /// <summary>Копия не снялась: шаг и причина.</summary>
    public const string BackupFail = "bk.fail";

    /// <summary>Проверка или замена обновления: шаг и код.</summary>
    public const string UpdateStep = "upd.step";

    /// <summary>Итог обновления: применилось, откатилось, не применилось.</summary>
    public const string UpdateOutcome = "upd.outcome";

    /// <summary>Настройки сохранены: какие поля изменились (секретов здесь нет и быть не может).</summary>
    public const string SettingsSaved = "stg.saved";

    /// <summary>Сторож: операция не уложилась в срок и снята, состояние сброшено.</summary>
    public const string WatchdogTimeout = "wd.timeout";

    /// <summary>Сторож: операция идёт дольше срока, но не снимается (копию убивать нельзя).</summary>
    public const string WatchdogSlow = "wd.slow";

    /// <summary>Поворот журнала: файл дорос до предела, старые сдвинуты (t9).</summary>
    public const string LogRotate = "log.rotate";

    /// <summary>Уборка журналов: возраст, число файлов и суммарный предел (t9, аудит §8.2).</summary>
    public const string LogPrune = "log.prune";
}

/// <summary>
/// ОДНО СОБЫТИЕ ЖУРНАЛА — то, что <see cref="PanelLog.Write(LogEvent)"/> превращает в одну строку.
///
/// **Формат строки** (аудит §7.1):
/// <code>
/// 2026-11-29 18:54:57.123 I srv.start.ok pid=8123 port=3080 dur=4211ms | Сервер DSH запущен
/// </code>
/// * дата и время с миллисекундами — по ним видно порядок и длительность;
/// * уровень <c>I</c>/<c>W</c>/<c>E</c>;
/// * код события из <see cref="LogCode"/>;
/// * поля <c>ключ=значение</c> — машиночитаемая часть;
/// * <c> | </c> и русская фраза — человеческая часть; после разделителя машина не разбирает ничего.
///
/// **Почему поля и слова вместе, а не что-то одно.** Отчёт «Сообщить о проблеме» показывает
/// человеку ровно строки журнала — если убрать слова, человек перестанет понимать свой журнал;
/// если убрать поля, разбор снова станет чтением прозы. Прецедент полей в проекте уже был:
/// журнал попыток загрузки (`Update\UpdateDownloadState.cs`).
///
/// **Одна строка — одно событие.** Значения с переводом строки сводятся в одну строку, длинные
/// значения не режутся (обрежет отчёт, если не влезет в ссылку).
/// </summary>
public sealed class LogEvent
{
    private readonly List<KeyValuePair<string, string>> _fields = new(6);

    private LogEvent(string code, LogLevel level, string text)
    {
        Code = code;
        Level = level;
        Text = text ?? string.Empty;
    }

    /// <summary>Код события: только из <see cref="LogCode"/>.</summary>
    public string Code { get; }

    /// <summary>Уровень строки.</summary>
    public LogLevel Level { get; }

    /// <summary>Слова для человека (по-русски — журнал не переводится, см. оговорку в отчёте).</summary>
    public string Text { get; private set; }

    /// <summary>Поля события в порядке добавления.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Fields => _fields;

    public static LogEvent Info(string code, string text) => new(code, LogLevel.Info, text);

    public static LogEvent Warning(string code, string text) => new(code, LogLevel.Warning, text);

    public static LogEvent Error(string code, string text) => new(code, LogLevel.Error, text);

    /// <summary>Дописать слова человеку, если их ещё нет (код события несёт смысл, слова — уточняют).</summary>
    public LogEvent Says(string? text)
    {
        if (!string.IsNullOrWhiteSpace(text)) Text = text!;
        return this;
    }

    /// <summary>Поле строкой. Пустое значение не пишется вовсе: «ключ=» читается как ошибка.</summary>
    public LogEvent With(string name, string? value)
    {
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(value)) return this;

        _fields.Add(new KeyValuePair<string, string>(name, value!));
        return this;
    }

    public LogEvent With(string name, int value) =>
        With(name, value.ToString(CultureInfo.InvariantCulture));

    public LogEvent With(string name, long value) =>
        With(name, value.ToString(CultureInfo.InvariantCulture));

    public LogEvent With(string name, bool value) => With(name, value ? "yes" : "no");

    /// <summary>Длительность — всегда в миллисекундах и всегда числом: <c>dur=4211ms</c>.</summary>
    public LogEvent With(string name, TimeSpan value) =>
        With(name, Millis(value) + "ms");

    /// <summary>Сколько миллисекунд в промежутке; отрицательное время — это ноль, а не минус.</summary>
    public static long Millis(TimeSpan value) =>
        (long)Math.Round(value <= TimeSpan.Zero ? 0 : value.TotalMilliseconds, MidpointRounding.AwayFromZero);

    /// <summary>
    /// СОБРАТЬ СТРОКУ ФАЙЛА. Чистая функция: момент приходит доводом, поэтому формат проверяется
    /// прогоном без часов и без диска.
    /// </summary>
    public string Format(DateTimeOffset at)
    {
        var text = new StringBuilder(96);

        text.Append(at.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
        text.Append(' ').Append(Letter(Level));
        text.Append(' ').Append(Code);

        foreach (var field in _fields)
        {
            text.Append(' ').Append(field.Key).Append('=').Append(Value(field.Value));
        }

        if (Text.Length > 0)
        {
            text.Append(" | ").Append(OneLine(Text));
        }

        return text.ToString();
    }

    /// <summary>Буква уровня — одна, как в формате строки.</summary>
    public static char Letter(LogLevel level) => level switch
    {
        LogLevel.Warning => 'W',
        LogLevel.Error => 'E',
        _ => 'I',
    };

    /// <summary>
    /// Значение поля: без пробелов оно стоит как есть, с пробелами — в кавычках. Кавычки внутри
    /// значения заменяются одинарными: строка журнала не JSON, экранировать нечем.
    /// </summary>
    private static string Value(string value)
    {
        var one = OneLine(value).Replace('"', '\'');

        if (one.Length == 0) return "\"\"";

        var needsQuotes = false;

        foreach (var symbol in one)
        {
            if (char.IsWhiteSpace(symbol) || symbol == '|' || symbol == '=')
            {
                needsQuotes = true;
                break;
            }
        }

        return needsQuotes ? "\"" + one + "\"" : one;
    }

    /// <summary>Свести значение в одну строку: переводы строк — разделителем, табуляция — пробелом.</summary>
    private static string OneLine(string value) =>
        value.Replace("\r\n", " · ", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace('\t', ' ')
            .Trim();
}
