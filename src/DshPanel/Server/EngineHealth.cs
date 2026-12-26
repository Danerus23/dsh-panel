using System.Globalization;
using DshPanel.Localization;

namespace DshPanel.Server;

/// <summary>ЧЕМ КОНЧИЛАСЬ СВЕРКА СВОЕГО СЕРВЕРА DSH С ПРОВЕРЕННЫМ НАБОРОМ (S01, BAD-DAY A).</summary>
/// <param name="Checked">Сверять было с чем: запись о версии и проверенный набор нашлись.</param>
/// <param name="Ok">Состав сошёлся.</param>
/// <param name="Version">Версия своего сервера DSH (пусто — сверять нечего).</param>
/// <param name="Missing">Сколько пакетов не хватает.</param>
/// <param name="FirstMissing">Первый недостающий пакет — по имени, а не «что-то не так».</param>
/// <param name="Numbers">Строка чисел сверки для журнала (<see cref="EngineTreeReport.Numbers"/>).</param>
public sealed record EngineHealthReport(
    bool Checked,
    bool Ok,
    string Version,
    int Missing,
    string FirstMissing,
    string Numbers)
{
    /// <summary>
    /// Сколько пакетов сверено с диском (пропущенные не сверялись). Строка отказа в окне называет
    /// ДВА числа — «сверено N, расхождений M»: без первого человек не знает, сколько вообще
    /// проверяли, и «расхождений 1» читается одинаково и при трёх пакетах, и при двухстах.
    /// </summary>
    public int Compared { get; init; }

    /// <summary>Сверять не с чем: это НЕ «сошлось» и НЕ «сломан» (как <see cref="EngineTreeReport.Checked"/>).</summary>
    public static EngineHealthReport Unknown { get; } = new(false, false, string.Empty, 0, string.Empty, string.Empty);

    /// <summary>
    /// ПРОВЕРЕННОГО ДЕРЕВА ПО ЭТОМУ ПУТИ НЕТ (F-605, решение владельца k6=B): сверка была, но ни одного
    /// из нужных путей на месте не нашлось — 0 из <see cref="Compared"/>. Значит каталог занят ДРУГОЙ
    /// установкой, а не «свои файлы сломались»: работающий движок из установки на машине приговором
    /// не является, и называть его повреждённым нельзя.
    /// </summary>
    public bool TreeAbsent => Checked && !Ok && Compared > 0 && Missing >= Compared;

    /// <summary>
    /// Сверка была и не сошлась — своё дерево требует двери ремонта. Это ПОВЕДЕНИЕ, и решение k6=B
    /// его не меняет: меняются СЛОВА и тон (см. <see cref="BrokenText"/>) — отсутствующее дерево
    /// больше не называется «повреждённым», и работающий движок из установки на машине не приговорён.
    /// </summary>
    public bool Broken => Checked && !Ok;

    /// <summary>
    /// Слова о поломке для окна: факт, число и первый пакет (S01). Дерева по этому пути нет — говорим
    /// об этом (F-605), а не приговариваем рабочий движок: «повреждён / работать не будет» остаётся
    /// только тому дереву, которое действительно на месте и разошлось с проверенным набором.
    /// </summary>
    public string BrokenText => TreeAbsent
        ? string.Format(CultureInfo.CurrentCulture, Loc.T("SrvEngineTreeAbsentFormat"), Compared)
        : string.Format(CultureInfo.CurrentCulture, Loc.T("SrvEngineBrokenFormat"), Missing, FirstMissing)
          + " " + Loc.T("SrvEngineBrokenNote");

    /// <summary>Строка журнала о поломке: числа сверки, а не «что-то не так» (S01).</summary>
    public string LogText => string.Format(
        CultureInfo.CurrentCulture, Loc.T("SrvEngineBrokenLogFormat"), Numbers);

    /// <summary>Последний известный ответ — его читают «Обновление» и окно, не трогая диск заново.</summary>
    public static EngineHealthReport Last { get; private set; } = Unknown;

    /// <summary>Запомнить ответ для соседних дверей (обновление, окно).</summary>
    public static void Publish(EngineHealthReport report) => Last = report ?? Unknown;
}

/// <summary>
/// ЗДОРОВЬЕ СВОЕГО СЕРВЕРА DSH — на старте, перед копией и перед накатом (BAD-DAY A, S01/S02).
///
/// **От какого случая.** 17.11 и 18.11 панель поднимала сервер, не сверяя, что его файлы целы:
/// сверка состава была, но её звал только установщик (`EngineInstaller.cs:432`). Повреждённый сервер
/// падал «сам», причина не называлась, кнопки починки не было. Здесь одна дверь: прочитать запись
/// «что стоит», найти проверенный набор ЭТОЙ версии, сверить состав и назвать числа.
///
/// **Три ответа, и путать их нельзя.** Сверка была и сошлась · сверка была и не сошлась (повреждён) ·
/// сверять не с чем (нет записи или проверенного набора). Третий ответ окно называет словами
/// (`SrvEngineUncheckableNote`) и не выдаёт за «цел».
///
/// ⚠️ Ничего не создаёт и не удаляет: ремонт — отдельная дверь <see cref="Repair"/>.
/// </summary>
public static class EngineHealth
{
    /// <summary>Имя файла записи «что стоит сейчас» в каталоге состояния (как <c>AppPaths.EngineStateFile</c>).</summary>
    public const string RecordFileName = "engine.json";

    /// <summary>Сверить свой сервер DSH. Каталогов нет — «сверять не с чем», а не исключение.</summary>
    public static EngineHealthReport Check(string? engineDir, string? stateDir)
    {
        if (string.IsNullOrWhiteSpace(engineDir) || string.IsNullOrWhiteSpace(stateDir))
        {
            EngineHealthReport.Publish(EngineHealthReport.Unknown);
            return EngineHealthReport.Unknown;
        }

        var record = EngineInstallRecord.Read(Path.Combine(stateDir.Trim(), RecordFileName));
        if (!record.Any || record.EngineVersion.Length == 0)
        {
            EngineHealthReport.Publish(EngineHealthReport.Unknown);
            return EngineHealthReport.Unknown;
        }

        var locks = EngineTreeLocks.Load();
        var expected = locks.For(record.EngineVersion);
        if (!expected.Any)
        {
            EngineHealthReport.Publish(EngineHealthReport.Unknown);
            return EngineHealthReport.Unknown;
        }

        var installDir = OwnEngine.VersionDir(engineDir, record.EngineVersion);
        var read = EngineTreeDisk.From(installDir);
        var tree = EngineTreeCheck.Against(expected, read.Paths, read.VersionOf);

        var first = tree.Missing.Count > 0 ? tree.Missing[0].Name : string.Empty;

        var report = new EngineHealthReport(
            Checked: true,
            Ok: tree.Ok,
            Version: record.EngineVersion,
            Missing: tree.Missing.Count,
            FirstMissing: first,
            Numbers: tree.Numbers)
        {
            // Сколько сверяли — для строки «проверка состава» в окне (t7).
            Compared = tree.Compared,
        };

        EngineHealthReport.Publish(report);
        return report;
    }

    /// <summary>
    /// ПОСТАВИТЬ ТУ ЖЕ ВЕРСИЮ ЗАНОВО (дверь ремонта, S01): берётся версия из записи, а не «новее».
    /// Возвращает <c>null</c>, когда ставить нечего (нет записи или проверенного набора): окно тогда
    /// говорит «сверять не с чем», а не делает вид, что починило.
    /// </summary>
    public static EngineInstallResult? Repair(string? engineDir, string? stateDir, Action<string>? log = null)
    {
        if (string.IsNullOrWhiteSpace(engineDir) || string.IsNullOrWhiteSpace(stateDir)) return null;

        var record = EngineInstallRecord.Read(Path.Combine(stateDir.Trim(), RecordFileName));
        if (!record.Any || record.EngineVersion.Length == 0) return null;

        var locks = EngineTreeLocks.Load();
        if (!locks.Has(record.EngineVersion)) return null;

        var node = record.NodePath.Length > 0 && File.Exists(record.NodePath)
            ? record.NodePath
            : DshEngine.FindNode();

        return EngineInstaller.Install(
            locks.For(record.EngineVersion),
            hints: null,
            engineDir,
            node,
            npmPath: null,
            EngineInstallDoors.Real,
            log,
            recordPath: Path.Combine(stateDir.Trim(), RecordFileName),
            locks: locks,
            requested: record.EngineVersion);
    }

    /// <summary>Нездоров ли сервер по последнему ответу. «Не знаем» нездоровьем не считается.</summary>
    public static bool IsUnhealthy => EngineHealthReport.Last.Broken;
}
