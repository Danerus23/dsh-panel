using DshPanel.Localization;

namespace DshPanel.Server;

/// <summary>
/// УЛИКА ПАДЕНИЯ СЕРВЕРА DSH — ФАКТЫ О ФАЙЛЕ ЖУРНАЛА (BAD-DAY A, F3/F7).
///
/// **Зачем.** «Причина не записалась», «сервер ничего не сказал» и «файла нет» — три разных
/// ответа, и без размера/числа строк их не различить. Окно берёт отсюда дверь «Открыть журнал».
/// </summary>
public sealed record EngineCrashEvidence(
    int Pid,
    int? ExitCode,
    bool CodeUnknown,
    DateTimeOffset At,
    string LogPath,
    bool LogFileExists,
    long LogBytes,
    int LogLines)
{
    /// <summary>Улики ещё не было.</summary>
    public static EngineCrashEvidence None { get; } =
        new(0, null, false, DateTimeOffset.MinValue, string.Empty, false, 0, 0);

    /// <summary>Последняя улика — её читает окно (дверь «Открыть журнал»).</summary>
    public static EngineCrashEvidence Last { get; private set; } = None;

    /// <summary>Запомнить улику (контроллер зовёт при каждом падении).</summary>
    public static void Publish(EngineCrashEvidence evidence) => Last = evidence ?? None;

    /// <summary>Путь маской — для строки человеку (личные каталоги не показываются).</summary>
    public string MaskedPath => LogPath.Length == 0 ? string.Empty : DshPanel.Shell.DisplayMask.Path(LogPath);

    /// <summary>Строка журнала панели с числами улики.</summary>
    public string LogLine => LogFileExists
        ? string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            Loc.T("SrvEngineLogSizeFormat"), LogBytes, LogLines)
        : string.Empty;
}
