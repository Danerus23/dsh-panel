using System.Globalization;
using DshPanel.Shell;

namespace DshPanel.Backup;

/// <summary>
/// ГОТОВАЯ КОПИЯ В СПИСКЕ — то, что видно в окне «Копии». Перенесено из v1 «как есть»
/// (<c>..\dsh-tray\BackupService.cs:12–41</c>): поля те же.
///
/// Заполняет её перечисление папки (<see cref="BackupFolder"/>), а не движок копии: список — это
/// ВЗГЛЯД на папку, а не часть съёмки. Объявленная раньше кода, она была бы мёртвым объявлением.
///
/// ⚠️ **Строку для человека здесь больше НЕ собирают.** Прежде тут жил <c>Describe()</c> —
/// абзац «дата · вид · размер · файлы · особенности», перенесённый из v1. Владелец, посмотрев
/// панель живьём 28.09.2026, назвал именно его причиной замечания: *«правильно будет сделать
/// правкой строк с имеющимися копиями тоже в виде таблицы… не совсем понятно даже, что это
/// кликабельно»*. Абзац заменён таблицей (<c>Views\BackupTableView.cs</c>), и собирается она
/// ОДНИМ местом — чтобы «как выглядит строка» не решалось в двух местах сразу.
///
/// Пометки «копия панели 1.x» здесь тоже больше нет (решение владельца 28.09.2026): копии прежней
/// панели в список не попадают вовсе, поэтому и помечать в нём нечего.
/// </summary>
public sealed class BackupEntry
{
    public string Path { get; init; } = "";

    public string Name => System.IO.Path.GetFileName(Path);

    public DateTime CreatedAt { get; init; }

    public long Bytes { get; init; }

    public int Files { get; init; }

    public bool WithEngine { get; init; }

    public bool WithSessions { get; init; }

    public bool WithCredentials { get; init; }

    // ---- BAD-DAY B (t6): что список знает про здоровье сервера DSH в копии (S05, S18) ---
    //
    // Это ДАННЫЕ строки, а не её вид: как именно пометка выглядит и где стоит — решает
    // таблица копий. Здесь три разных факта, и сливать их в один нельзя: «снята после
    // поломки» — про сервер, «сервер не проверен» — про источник, «снята на ходу» — про момент.

    /// <summary>Сервер DSH был повреждён, когда снимали копию: это не спасение (S05).</summary>
    public bool EngineBroken { get; init; }

    /// <summary>Сколько пакетов сервера DSH не хватало на момент снятия (причина поломки).</summary>
    public int EngineMissing { get; init; }

    /// <summary>Первый недостающий пакет — чтобы подсказка пометки называла не «что-то».</summary>
    public string EngineFirstMissing { get; init; } = "";

    /// <summary>Сервер DSH в копии — из установки на машине (панель его не проверяла).</summary>
    public bool EngineForeign { get; init; }

    /// <summary>
    /// В копии лежат ПРИВАТНЫЕ КЛЮЧИ из каталогов ключей (разрешение человека, решение владельца
    /// 26.09.2026). Факт берётся из описи — там каталог ключей записан своей группой
    /// (`Kinds` = `key-ring`), — а не из настроек: настройка говорит, что разрешено СЕЙЧАС,
    /// а строка списка — что лежит В ЭТОЙ копии.
    ///
    /// ⚠️ Это НЕ <see cref="WithCredentials"/>: тот — файл ключа доступа (ключ модели), и две вещи
    /// называются по-разному не зря: «с ключом доступа» есть почти всегда, «с приватными
    /// ключами» — только по отдельному разрешению.
    /// </summary>
    public bool WithKeyRing { get; init; }

    /// <summary>Копия снята при работающем сервере DSH («на ходу»).</summary>
    public bool LiveCopy { get; init; }

    public bool Readable { get; init; }

    public string Error { get; init; } = "";

    /// <summary>
    /// Версия движка, которой снята копия (опись, поле <c>Versions["dsh"]</c>), пусто — в описи её нет.
    ///
    /// Зачем это видно человеку: находка В5 (<c>docs\ROADMAP.md</c>) — **копию, снятую одной версией
    /// движка, другая версия может не открыть** (сообщество описало отказы старых поколений сессий
    /// после обновления хоста). Данные для ответа опись уже несёт — недостаёт ПОКАЗА: без этой строки
    /// человек, у которого сессии не открылись, не понимает почему. Показ — строкой версии в плане
    /// восстановления (<c>RestoreEngine.VersionNote</c>).
    /// </summary>
    public string EngineVersion { get; init; } = "";

    /// <summary>
    /// Момент копии для порядка строк в списке — отметка из ИМЕНИ (<see cref="BackupNaming.ListedMoment"/>).
    /// <c>null</c> — имя неразборчиво; такая копия в списке видна, но в «свежие» не примеряется:
    /// даты у неё нет, и выдумывать её нельзя.
    ///
    /// ⚠️ Это НЕ <see cref="BackupNaming.TimeFromName"/>: тот отвечает на другой вопрос — «когда была
    /// прошлая НАША копия» — и потому читает только наши имена (см. его разбор).
    /// </summary>
    public DateTimeOffset? ListMoment => BackupNaming.ListedMoment(Name);

    /// <summary>
    /// ПОМЕТКИ СТРОКИ — словами, а не флагами (S05, S18). Таблица копий берёт их отсюда, а не
    /// решает сама: иначе «снята после поломки» существовала бы в двух видах — в данных и в окне.
    /// Сама СТРОКА (колонки, порядок, ширина) остаётся у таблицы: здесь только то, что надо сказать.
    /// </summary>
    public IReadOnlyList<string> Marks
    {
        get
        {
            var marks = new List<string>();

            if (EngineBroken) marks.Add(PanelStrings.BackupFeatureBroken);
            if (EngineForeign) marks.Add(PanelStrings.BackupFeatureForeign);
            if (LiveCopy) marks.Add(PanelStrings.BackupFeatureLive);
            if (WithKeyRing) marks.Add(PanelStrings.BackupFeaturePrivateKeys);
            return marks;
        }
    }

    /// <summary>
    /// ПРИЧИНА СЛОВАМИ — для подсказки пометки (S05): «не хватает N пакет(ов)» или «сервер из
    /// установки на машине». Сама пометка короткая (место в ячейке), а объяснение живёт подсказкой.
    /// </summary>
    public string HealthNote => EngineBroken
        ? string.Format(CultureInfo.CurrentCulture, PanelStrings.BackupHealthMissingFormat, EngineMissing)
        : EngineForeign
            ? PanelStrings.BackupHealthForeign
            : string.Empty;
}
