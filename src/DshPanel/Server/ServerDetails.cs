namespace DshPanel.Server;

/// <summary>
/// ВСЁ, ЧТО РАСКРЫТИЕ СТРОКИ «СЕРВЕР DSH» ПОКАЗЫВАЕТ О СВОЁМ СЕРВЕРЕ (t45).
///
/// **Зачем отдельная запись, а не десять свойств в двери.** Строка «СЕРВЕР DSH» показывает два
/// раздела: «Сервер DSH» (версия, путь, источник) и «Состояние» (здоровье, проверенный набор,
/// процесс). Данные для них лежат в РАЗНЫХ местах контроллера (последняя сверка состава, путь
/// своего движка, замки движка, запись о своём процессе), и собирать их по одному в окне значило бы
/// дать окну четыре дороги внутрь домена и перепутать их однажды. Здесь — один ответ.
///
/// ⚠️ **Пустые значения — честные.** «Версия не прочитана», «путь неизвестен», «замок свободен» —
/// это разные ответы, и окно называет их словами (`60-states.md` §0/§9: незнание называется,
/// а не выдаётся за порядок). <see cref="Empty"/> — ответ подстановки: она ничего не читает
/// и не имеет права выдумывать.
/// </summary>
/// <param name="Version">Версия своего сервера DSH по последней сверке (пусто — не читали).</param>
/// <param name="Path">Путь к <c>bin.js</c> своего сервера (пусто — неизвестен).</param>
/// <param name="HealthChecked">Сверка состава была: было с чем сверять.</param>
/// <param name="HealthOk">Состав сошёлся.</param>
/// <param name="Compared">Сколько пакетов сверено.</param>
/// <param name="Missing">Сколько пакетов не хватает.</param>
/// <param name="FirstMissing">Первый недостающий пакет — по имени.</param>
/// <param name="LockState">Замок движка в его доме: живой, снятый (мёртвый) или отсутствует.</param>
/// <param name="LockPid">Номер процесса из файла замка (0 — номера нет).</param>
/// <param name="ProcessPid">Номер процесса нашего сервера (0 — процесс не назван).</param>
/// <param name="ProcessStartTicks">Время создания нашего процесса (0 — не названо).</param>
/// <param name="StartLogPath">Файл вывода сервера (журнал запуска); пусто — файла нет.</param>
public sealed record ServerDetails(
    string Version,
    string Path,
    bool HealthChecked,
    bool HealthOk,
    int Compared,
    int Missing,
    string FirstMissing,
    EngineLockState LockState,
    int LockPid,
    int ProcessPid,
    long ProcessStartTicks,
    string StartLogPath)
{
    /// <summary>Ответ подстановки: ничего не читано, ничего не выдумано.</summary>
    public static ServerDetails Empty { get; } = new(
        Version: string.Empty,
        Path: string.Empty,
        HealthChecked: false,
        HealthOk: false,
        Compared: 0,
        Missing: 0,
        FirstMissing: string.Empty,
        LockState: EngineLockState.Missing,
        LockPid: 0,
        ProcessPid: 0,
        ProcessStartTicks: 0,
        StartLogPath: string.Empty);

    /// <summary>Свой сервер повреждён по последней сверке — то же, что <c>EngineBrokenText</c>.</summary>
    public bool Broken => HealthChecked && !HealthOk;
}
