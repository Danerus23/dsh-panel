using System;
using System.Collections.Generic;
using System.Globalization;
using DshPanel.Localization;
using DshPanel.Shell;

namespace DshPanel.Server;

/// <summary>
/// СВОЙ СЕРВЕР УПАЛ САМ — факты события (DEF-052/053, 2.4.0).
///
/// **От какого случая.** 18.10.2026 сервер DSH на 3080 умер, и панель не сказала об этом
/// человеку: узнать было неоткуда — ни шарика, ни строки «упал сам», ни кода выхода. Журнал
/// получил запись только после отдельной работы над уликами (`EngineExitReport`), и то лишь
/// когда панель заметила, что процесса нет.
///
/// **Что здесь есть.** Только ФАКТЫ падения: номер процесса, код выхода (<c>null</c> — кода нет),
/// момент и хвост вывода, уже прошедший маску (<see cref="EngineLog.Redact"/> делает это в
/// <see cref="EngineExitReport"/>; в событие хвост попадает только маскированным). Никакого
/// процесса и никакого «сейчас» — момент приходит параметром, поэтому событие проверяется на
/// подставных фактах.
/// </summary>
/// <param name="Pid">Номер процесса, который ушёл.</param>
/// <param name="ExitCode">Код выхода; <c>null</c> — кода нет (процесса у панели уже не было).</param>
/// <param name="At">Момент, когда панель увидела уход.</param>
/// <param name="Tail">Последние строки вывода, УЖЕ обезвреженные.</param>
/// <param name="CodeUnknown">
/// Код выхода СПРОСИТЬ НЕ УДАЛОСЬ (DEF-057, 2.4.1): сервер был принят по записи, а дескриптора
/// у панели нет — прав на процесс не дали или он ушёл до подписки. <c>null</c> в <paramref name="ExitCode"/>
/// сам по себе этого не говорит: он значил «кода нет», и человек прочитал бы это как ответ.
/// Флаг отдельный ровно затем, чтобы шарик сказал «неизвестен», а не выдуманный ноль.
/// </param>
public sealed record ServerCrash(
    int Pid,
    int? ExitCode,
    DateTimeOffset At,
    IReadOnlyList<string> Tail,
    bool CodeUnknown = false);

/// <summary>
/// ЧИСТЫЕ РЕШЕНИЯ О ПАДЕНИИ СЕРВЕРА (DEF-052/053, 2.4.0): что считать падением и что сказать
/// человеку шариком.
///
/// ⚠️ **Падение — только СВОЙ сервер и только когда панель его не гасила.** Остановка панелью
/// и остановка человеком идут через <c>ServerController.Stop</c>, выставляют <c>_stoppedByPanel</c>
/// и падением не называются: сказать «сервер упал сам» после «Остановить» значило бы обвинить
/// программу в том, что сделал человек.
///
/// ⚠️ **Авто-подъёма здесь нет и не будет** — решение владельца: панель не поднимает сервер
/// без человека. Поэтому в записи нет ни кнопки, ни поля «поднять»: шарик только сообщает.
/// Стережёт это `ServerCrashTests.Падение_не_поднимает_сервер_само` (счётчик поиска движка
/// остаётся нулём) — мутация «добавить авто» роняет его.
/// </summary>
public static class ServerCrashDecisions
{
    /// <summary>
    /// Падение ли это: свой процесс и НЕ по слову панели (человек нажал «Остановить» — это не падение).
    /// </summary>
    public static bool IsCrash(bool ours, bool stoppedByPanel) => ours && !stoppedByPanel;

    /// <summary>
    /// Тело шарика: код выхода и время. Слово «сам» живёт в заголовке
    /// (<see cref="PanelStrings.NotifyServerCrashedTitle"/>), а не дублируется в теле.
    ///
    /// ⚠️ **ТРИ РАЗНЫХ ОТВЕТА, И ПУТАТЬ ИХ НЕЛЬЗЯ (DEF-057):** код ЕСТЬ · кода НЕТ (у панели не было
    /// дескриптора вовсе) · код СПРОСИТЬ НЕ УДАЛОСЬ (<see cref="ServerCrash.CodeUnknown"/>). Третий
    /// говорит «неизвестен», а не подставляет ноль: ноль — это тоже код, и человек прочитал бы его
    /// как «вышел чисто».
    /// </summary>
    public static string NoticeText(ServerCrash crash) =>
        string.Format(
            CultureInfo.CurrentCulture,
            PanelStrings.NotifyServerCrashedFormat,
            crash.ExitCode is { } code
                ? code.ToString(CultureInfo.InvariantCulture)
                : crash.CodeUnknown
                    ? PanelStrings.SrvEngineExitCodeUnknownLog
                    : PanelStrings.SrvEngineExitNoCodeLog,
            EngineExitReport.Moment(crash.At));

    /// <summary>
    /// Хвост, каким он уходит в событие: каждая строка через маску, пустые выбрасываются.
    ///
    /// ⚠️ Маска — ЗДЕСЬ, а не у получателя события: подписчиков может стать больше одного
    /// (шарик, отчёт, будущий экран), и каждый забывший маску вынес бы токен входа наружу.
    /// </summary>
    public static IReadOnlyList<string> MaskedTail(IEnumerable<string>? tail)
    {
        var masked = new List<string>();

        if (tail is null) return masked;

        foreach (var line in tail)
        {
            var redacted = EngineLog.Redact(line);
            if (redacted.Length > 0) masked.Add(redacted);
        }

        return masked;
    }
}

/// <summary>
/// СЛОВА ПАДЕНИЯ ДЛЯ ОКНА (DEF-198/201, BAD-DAY A-2/A-3): код + причина + куда смотреть.
///
/// **От какого случая.** Окно говорило «Сервер DSH завершился, не начав отвечать» — не называя ни кода,
/// ни причины (403 терялся), а после следующего опроса и это затёрлось на «порт свободен».
/// Здесь ОДНО место, где факты становятся словами, и три состояния кода не сливаются (DEF-057).
///
/// **Одна причина, не две.** Хвост печатается, только если 403 не распознан: два сообщения об одном
/// падении — шум, а не правда. Токен в хвосте уже вырезан (<see cref="EngineLog.Redact"/>).
/// </summary>
public static class ServerCrashText
{
    /// <summary>Признак проверки входа: 403 на auth-api/current — не «сеть вообще», а отказ входа.</summary>
    public static bool IsAuthRefused(IReadOnlyList<string>? tail)
    {
        if (tail is null) return false;

        foreach (var line in tail)
        {
            if (line.Contains("403", StringComparison.Ordinal)
                && (line.Contains("auth-api", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("users/current", StringComparison.OrdinalIgnoreCase)))
                return true;
        }

        return false;
    }

    /// <summary>Строка кода: код есть / кода нет / узнать не удалось — три разных ответа, не один.</summary>
    public static string CodeLine(ServerCrash crash) => crash.ExitCode is { } code
        ? string.Format(CultureInfo.CurrentCulture, Loc.T("SrvEngineCrashFormat"), code)
        : crash.CodeUnknown
            ? Loc.T("SrvEngineCrashCodeUnknown")
            : Loc.T("SrvEngineCrashNoCode");

    /// <summary>КОРОТКАЯ причина для плитки «Адрес» (t78): код без хвоста и без «где улика».</summary>
    public static string ShortCodeLine(EngineCrashEvidence evidence) => evidence.ExitCode is { } code
        ? string.Format(CultureInfo.CurrentCulture, PanelStrings.SrvEngineCrashShortFormat, code)
        : evidence.CodeUnknown
            ? PanelStrings.SrvEngineCrashShortCodeUnknown
            : PanelStrings.SrvEngineCrashShortNoCode;
    /// <summary>Строка причины: распознанный 403 ИЛИ последняя строка хвоста ИЛИ «ничего не сказал».</summary>
    public static string ReasonLine(ServerCrash crash)
    {
        if (IsAuthRefused(crash.Tail)) return Loc.T("SrvEngineAuthRefusedFormat");

        return crash.Tail.Count > 0
            ? string.Format(CultureInfo.CurrentCulture, Loc.T("SrvEngineCrashTailFormat"), crash.Tail[^1])
            : Loc.T("SrvEngineCrashSilent");
    }

    /// <summary>Строка окна целиком: что случилось, почему, где улика.</summary>
    public static string WindowText(ServerCrash crash, string? fileNote = null) =>
        CodeLine(crash) + " " + ReasonLine(crash) + " "
        + (fileNote ?? string.Format(CultureInfo.CurrentCulture, Loc.T("SrvEngineCrashWhereNote"), LogName(crash.Pid)));

    /// <summary>
    /// ПОЧЕМУ ЖУРНАЛА НЕТ — ЧЕТЫРЕ РАЗНЫХ ОТВЕТА (F4): не поднимала эта панель · каталог состояния
    /// недоступен · запись не удалась · файл есть. «Полный вывод» при отсутствии файла не пишется.
    /// </summary>
    public static string WindowNote(
        int pid, EngineLogAbsence absence, bool exists, bool empty, string maskedPath)
    {
        if (exists)
        {
            var text = string.Format(
                CultureInfo.CurrentCulture,
                empty ? Loc.T("SrvEngineLogEmptyFormat") : Loc.T("SrvEngineCrashWhereNote"),
                LogName(pid));

            return maskedPath.Length > 0 ? text + " (" + maskedPath + ")" : text;
        }

        return absence switch
        {
            EngineLogAbsence.NotStartedByPanel => Loc.T("SrvEngineLogOtherRunNote"),
            EngineLogAbsence.StateUnavailable => Loc.T("SrvEngineLogNoStateNote"),
            _ => string.Format(CultureInfo.CurrentCulture, Loc.T("SrvEngineLogUnwrittenFormat"), LogName(pid)),
        };
    }

    /// <summary>УЛИКА С ЧИСЛАМИ (F7): размер и число строк файла — в журнал панели.</summary>
    public static string EvidenceLine(int pid, bool exists, bool empty, long bytes, int lines, EngineLogAbsence absence) =>
        !exists || empty
            ? WindowNote(pid, absence, exists, empty, string.Empty)
            : string.Format(CultureInfo.CurrentCulture, Loc.T("SrvEngineLogSizeFormat"), bytes, lines);

    /// <summary>
    /// УЛИКА О ФАЙЛЕ — в журнал (S04): «файла нет» (наша авария записи) и «файл пуст» (сервер молчал)
    /// разные ответы и оба называются вслух.
    /// </summary>
    public static string LogEvidence(int pid, bool fileExists, bool fileEmpty)
    {
        var name = LogName(pid);
        if (!fileExists) return string.Format(CultureInfo.CurrentCulture, Loc.T("SrvEngineLogUnwrittenFormat"), name);
        if (fileEmpty) return string.Format(CultureInfo.CurrentCulture, Loc.T("SrvEngineLogEmptyFormat"), name);
        return string.Format(CultureInfo.CurrentCulture, Loc.T("SrvEngineCrashWhereNote"), name);
    }

    /// <summary>Имя файла журнала: <c>engine-&lt;pid&gt;</c>; слово «engine» — в подстановке, не в словаре.</summary>
    private static string LogName(int pid) => "engine-" + pid.ToString(CultureInfo.InvariantCulture);
}

/// <summary>ПОЧЕМУ ФАЙЛА ЖУРНАЛА НЕТ (F4): четыре разных ответа, не один «файла нет».</summary>
public enum EngineLogAbsence
{
    /// <summary>Файл есть (или был должен быть): причина в самом файле.</summary>
    None,

    /// <summary>Сервер поднят не этой панелью — журнала этого запуска у неё нет.</summary>
    NotStartedByPanel,

    /// <summary>Каталог состояния недоступен — путь файла неизвестен.</summary>
    StateUnavailable,

    /// <summary>Свой процесс был, а файла нет: запись не удалась или файл убран.</summary>
    WriteFailed,
}
