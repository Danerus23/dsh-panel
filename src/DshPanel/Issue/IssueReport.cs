using System.Globalization;
using System.Text;
using DshPanel.Localization;
using DshPanel.Shell;

namespace DshPanel.Issue;

/// <summary>
/// ЧТО ПАНЕЛЬ ЗНАЕТ О СЕБЕ — ровно те факты, которые уходят в отчёт о проблеме.
///
/// **Зачем отдельный тип, а не готовый текст.** Требование владельца 29.09.2026: отчёт собирается
/// панелью, вычищается и показывается человеку <b>ровно в том виде, в каком уйдёт</b>
/// (<c>DESIGN.md</c> п. 38). Значит текст обязан быть ПОСТРОЕН, а не «собран по дороге»: только
/// так его можно показать до отправки, проверить и повторить. Здесь лежат факты, текст строит
/// <see cref="IssueReport"/>.
///
/// ⚠️ **Чего в этих фактах нет и быть не может:** ключа модели, баланса, ссылки входа
/// (в ней токен), содержимого <c>~/.dsh</c>, настроек человека, имён его копий. Это не «мы
/// постарались не включить» — их здесь НЕТ, и потому они не могут просочиться в текст.
/// </summary>
/// <param name="PanelVersion">Версия панели (<see cref="Shell.AboutInfo.PanelVersion"/>).</param>
/// <param name="Revision">Ревизия сборки — хеш коммита из <c>ProductVersion</c>, если он есть.</param>
/// <param name="System">Версия Windows словами.</param>
/// <param name="EngineVersion">Версия движка DSH; пусто — не узнали.</param>
/// <param name="NodeVersion">Версия Node; пусто — не узнали.</param>
/// <param name="LaunchMode">Как панель запущена (человеком / прогон / изолированный прогон).</param>
/// <param name="ServerState">Состояние сервера: свой, найденный, порт занят, не работает.</param>
/// <param name="ServerPort">Порт сервера.</param>
/// <param name="LogTail">
/// Хвост журнала панели — УЖЕ вычищенный (<see cref="IssueReport"/> ничего не читает с диска;
/// строки приносит тот, у кого есть право читать журнал).
/// </param>
public sealed record IssueFacts(
    string PanelVersion,
    string Revision,
    string System,
    string EngineVersion,
    string NodeVersion,
    string LaunchMode,
    string ServerState,
    int ServerPort,
    IReadOnlyList<string> LogTail,

    /// <summary>
    /// СТРОКА ЗАПУСКА ПАНЕЛИ (`panel.start`) — ОТДЕЛЬНО ОТ ХВОСТА (t19, круг 13).
    ///
    /// **Зачем.** Слово владельца 29.11.2026 и макет `welcome/04-issue.html`: журнальный раздел
    /// отчёта начинается шапкой запуска — с неё видно, какой именно запуск пострадал. В хвосте
    /// из 60 строк её может не быть вовсе (длинный журнал), а выдёргивать её из хвоста — значить
    /// молча потерять шапку. Поэтому она приходит отдельным фактом: пустая строка — шапки нет
    /// (журнал новый или недоступен), и отчёт честно начинает сразу с хвоста.
    /// </summary>
    string PanelStart = "");

/// <summary>
/// ОТЧЁТ О ПРОБЛЕМЕ: собрать, вычистить, показать, отправить по нажатию.
///
/// **Чистое решение, а не окно.** Весь текст — здесь: его можно проверить прогоном (что в нём
/// есть, чего в нём НЕТ), а окно только показывает готовое. Порядок владельца (29.09.2026):
/// собрать → вычистить → показать ровно то, что уйдёт → отправить по нажатию. Панель сама
/// никуда ничего не отправляет: наружу уходит только <see cref="GitHubUrl"/> по щелчку человека.
///
/// ⚠️ **Две чистки, и обе обязательны** (красная линия 7):
/// * путь — <see cref="DisplayMask.Path"/>: каталог пользователя становится <c>~</c>;
/// * токен — здесь своя замена по шаблонам, потому что токенов в журнале может быть больше
///   видов, чем знает конкретный клиент: <c>token=…</c>, <c>key=…</c>, длинные строки вида
///   <c>sk-…</c> и <c>ghp_…</c>. Заменяем на <c>***</c>, а не вырезаем строку: строка журнала
///   нужна целиком, иначе отчёт теряет смысл.
/// </summary>
public static class IssueReport
{
    /// <summary>
    /// Слова: чего в отчёте нет и почему. Печатается рядом с текстом — человеку.
    ///
    /// ⚠️ Прежде это была КОНСТАНТА с русским текстом, и это был дефект, названный владельцем
    /// 29.09.2026: отчёт уезжает наружу, а на английской и китайской панели уезжал по-русски.
    /// Теперь строка живёт в словаре (<see cref="PanelStrings.IssueReportOmittedNote"/>) и берётся
    /// на языке панели; свойство оставлено, чтобы точки вызова не менялись.
    /// </summary>
    public static string OmittedNote => PanelStrings.IssueReportOmittedNote;

    /// <summary>
    /// СКОЛЬКО ЗНАКОВ ДОПУСТИМО В АДРЕСЕ GITHUB. Предел измерен случаем, а не выдуман: владелец
    /// 29.09.2026 нажал «Открыть на GitHub» и получил от GitHub «Whoa there! Your request URL is
    /// too long» — отчёт целиком (а в нём 40–60 строк журнала) в адрес не помещается, и кириллица
    /// в percent-кодировке стоит ШЕСТЬ знаков на букву. GitHub отказывает на адресе около 8 КБ,
    /// поэтому здесь запас: 7000.
    /// </summary>
    public const int MaxUrlLength = 7000;

    /// <summary>
    /// ОГРАДА БЛОКА ЖУРНАЛА В ОТЧЁТЕ — ТРИ ОБРАТНЫЕ КАВЫЧКИ (DEF-051).
    ///
    /// **От какого случая.** До 2.4.0 здесь стояла ОДНА кавычка, и кадр `issue` показал её
    /// человеку одинокой строкой «`» в превью «ровно тот текст, который уйдёт». В Markdown одна
    /// кавычка открывает ВСТРОЕННЫЙ код: он не переносит строки, поэтому на GitHub сорок строк
    /// журнала склеивались в один абзац. Три кавычки — блок кода: и строки сохраняются, и в отчёте
    /// стоит то же, что видно в превью.
    /// </summary>
    public const string LogFence = "```";

    /// <summary>
    /// ТЕЛО ОТЧЁТА — И ОНО ЖЕ ТО, ЧТО УХОДИТ В ССЫЛКУ. Поэтому текст сам подбирает, сколько строк
    /// журнала в ссылку помещается, и **НАЗЫВАЕТ сокращение словами**: человек читает ровно то,
    /// что уйдёт (требование владельца, `DESIGN.md` п. 38), а не «примерно такое».
    ///
    /// ⚠️ **Почему порядок перебора именно такой.** Строки журнала отбрасываются С САМОГО СТАРОГО
    /// конца: причину неисправности почти всегда называют последние строки, а первые — это запуск
    /// панели и разведка портов. Свой текст человека не режется, пока в отчёт влезает хоть одна
    /// строка журнала; и только если не влезает даже он, режется и он — с пометкой в тексте.
    ///
    /// ⚠️ Чего здесь НЕ делается: двух текстов. Соблазн был — отдать в ссылку укороченный, а в файл
    /// полный; так текст в окне перестал бы быть тем, что уйдёт, и обещание п. 38 стало бы ложью.
    ///
    /// Тонкая дверь над <see cref="TextIn"/>: язык берётся у панели.
    /// </summary>
    public static string Text(IssueFacts facts, string? message = null) => TextIn(string.Empty, facts, message);

    /// <summary>
    /// ТЕЛО ОТЧЁТА НА НАЗВАННОМ ЯЗЫКЕ. Пустой <paramref name="language"/> — выбранный язык панели;
    /// «ru»/«en»/«zh» — язык явно, НЕ трогая выбор процесса.
    ///
    /// ⚠️ **Зачем отдельная дверь, а не только <see cref="Text"/>.** Отчёт — единственный текст
    /// панели, который уезжает НАРУЖУ (на GitHub, к людям), поэтому «на английском он английский»
    /// обязано быть проверяемым утверждением. А проверка не имеет права менять язык процесса:
    /// xunit гоняет классы параллельно, и выставленный в одном месте «en» покраснил бы соседний
    /// класс (та же беда, из-за которой заведён <c>Loc.TIn</c>). Поэтому язык здесь — ПАРАМЕТР.
    /// </summary>
    public static string TextIn(string? language, IssueFacts facts, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var wanted = language ?? string.Empty;

        for (var take = facts.LogTail.Count; take >= 1; take--)
        {
            var text = Build(wanted, facts, message, take, messageCut: false);
            if (Url(text).Length <= MaxUrlLength) return text;
        }

        // Журнал не помещается вовсе: тогда отчёт строится без его строк, и это тоже сказано.
        var withoutLog = Build(wanted, facts, message, 0, messageCut: false);
        if (Url(withoutLog).Length <= MaxUrlLength) return withoutLog;

        // И даже без журнала не влезает — значит длинный СВОЙ текст человека. Режем его, называя это.
        var said = (message ?? string.Empty).Trim();

        for (var keep = said.Length; keep > 0; keep -= 20)
        {
            // ⚠️ Пометка ставится только тогда, когда текст и вправду урезан: на первой итерации
            // он цел, и сказать «сокращён» значило бы соврать в самом отчёте.
            var cut = keep < said.Length;

            var text = Build(wanted, facts, said[..keep], 0, messageCut: cut);
            if (Url(text).Length <= MaxUrlLength) return text;
        }

        // Вырожденный случай (пустой текст человека тоже не влезает): отчёт отдаётся как есть —
        // его факты одни весят около тысячи знаков, и в предел они укладываются с большим запасом.
        // Что это так, стережёт проверка `Отчёт_без_журнала_и_без_слов_человека_влезает_в_ссылку`.
        return Build(wanted, facts, string.Empty, 0, messageCut: true);
    }

    /// <summary>
    /// СТРОКА СЛОВАРЯ ПО ИМЕНИ ЧЛЕНА <see cref="PanelStrings"/>: пустой язык — выбранный панелью,
    /// названный — явно и без правки состояния процесса.
    ///
    /// Одна дверь на весь отчёт намеренно: второе место, где строка берётся по-своему, разошлось бы
    /// с первым ровно так же, как разошёлся прежний русский литерал с английским словарём.
    /// </summary>
    private static string S(string language, string key) =>
        language.Length == 0 ? Loc.T(key) : Loc.TIn(language, key);

    /// <summary>
    /// Собрать текст: <paramref name="language"/> — язык отчёта (пусто — язык панели),
    /// <paramref name="take"/> — сколько ПОСЛЕДНИХ строк журнала показать (0 — ни одной),
    /// <paramref name="messageCut"/> — сказать ли, что текст человека сокращён.
    /// </summary>
    private static string Build(string language, IssueFacts facts, string? message, int take, bool messageCut)
    {
        var text = new StringBuilder();

        var said = (message ?? string.Empty).Trim();
        text.AppendLine("### " + S(language, nameof(PanelStrings.IssueReportHeadingWhat)));
        text.AppendLine();

        // ⚠️ ПУСТОЕ ПОЛЕ — ПУСТОЙ РАЗДЕЛ, А НЕ СЛУЖЕБНАЯ ВСТАВКА (DEF-051, кадр `issue`).
        // Прежде сюда подставлялся скрытый комментарий Markdown (`<!-- напишите здесь, что
        // произошло -->`), и он стоял В ТОМ САМОМ тексте, который уходит на GitHub: человек видел
        // «ровно то, что уйдёт» — и это было правдой, только уходил служебный шаблон. Что писать
        // в поле, говорит подсказка самого поля; отчёт не выдумывает за человека ни строки.
        // Раздел при пустом поле остаётся пустым — и это тоже правда о том, что уйдёт.
        if (said.Length > 0)
        {
            text.AppendLine(said);

            if (messageCut) text.AppendLine(S(language, nameof(PanelStrings.IssueMessageTrimmed)));

            text.AppendLine();
        }

        text.AppendLine("### " + S(language, nameof(PanelStrings.IssueReportHeadingPanel)));
        text.AppendLine();
        Line(text, language, S(language, nameof(PanelStrings.IssueReportVersion)), Version(language, facts));
        Line(text, language, "Windows", Clean(facts.System));
        Line(text, language, S(language, nameof(PanelStrings.IssueReportEngine)), Unknown(language, facts.EngineVersion));
        Line(text, language, "Node", Unknown(language, facts.NodeVersion));
        Line(text, language, S(language, nameof(PanelStrings.IssueReportLaunch)), Clean(facts.LaunchMode));
        Line(text, language, S(language, nameof(PanelStrings.IssueReportServer)), Clean(facts.ServerState) +
            (facts.ServerPort > 0
                ? string.Format(
                    CultureInfo.CurrentCulture,
                    S(language, nameof(PanelStrings.IssueReportPortFormat)),
                    facts.ServerPort)
                : string.Empty));

        // === СВОДКА (t19, круг 13) ==========================================================
        //
        // **Зачем.** Аудит `LOGGING-AUDIT.md` §7.6: разбирающему нужно за одну строку видеть,
        // сколько в отчёте беды и сколько строк он смотрит, а не считать это глазами по хвосту.
        // Макет `welcome/04-issue.html`: «### Сводка: ошибок 1, внимания 0, строк 60» и сразу
        // под ней — САМИ бедовые строки (E и W), чтобы не искать их в журнале.
        //
        // ⚠️ ЧИСЛА СЧИТАЮТСЯ ПО ТОМУ ЖЕ НАБОРУ СТРОК, КОТОРЫЙ УЙДЁТ (`lines` ниже), а не по файлу
        // на диске: сводка — это ответ на вопрос «что в отчёте», а не «что в журнале». Отсюда и
        // требование владельца «никаких чисел, которых нет в домене»: другого источника чисел нет.
        //
        // ⚠️ СТРОКИ СТАРОГО ФОРМАТА (до t8) уровня не несут — они не считаются ни ошибкой,
        // ни вниманием. Это не потеря: в сводке стоит ровно то, у чего уровень ЕСТЬ, и «строк K»
        // говорит, сколько строк человек всё равно видит ниже.
        var lines = JournalLines(facts, take);
        var errors = lines.Count(line => LevelOf(line) == 'E');
        var warnings = lines.Count(line => LevelOf(line) == 'W');

        text.AppendLine("### " + S(language, nameof(PanelStrings.IssueReportHeadingSummary)) + ": " +
            string.Format(
                CultureInfo.CurrentCulture,
                S(language, nameof(PanelStrings.IssueReportSummaryFormat)),
                errors,
                warnings,
                lines.Count));

        var notable = lines.Where(line => LevelOf(line) is 'E' or 'W').ToList();

        foreach (var line in notable) text.AppendLine(line);

        text.AppendLine();
        text.AppendLine("### " + S(language, nameof(PanelStrings.IssueReportHeadingLog)));
        text.AppendLine();

        // ⚠️ ОГРАДА — ТРИ ОБРАТНЫЕ КАВЫЧКИ, А НЕ ОДНА (DEF-051, кадр `issue`). Прежде здесь стояла
        // одна, и в превью человек видел одинокую строку «`» — она же уезжала в отчёт. Одна кавычка
        // в Markdown открывает ВСТРОЕННЫЙ код: он не переносит строки, и журнал на GitHub
        // склеивался в один абзац. Три — это настоящий блок кода, и он же ровно то, что уходит.
        text.AppendLine(LogFence);
        var shownCount = lines.Count - (Clean(facts.PanelStart).Length > 0 ? 1 : 0);

        if (lines.Count == 0)
        {
            // Пустой блок ` ` читается как поломка окна. Слова нужны и здесь: «журнал пуст
            // или недоступен» — это ответ, а пустое место — нет. Нашлось на кадре.
            text.AppendLine(S(language, nameof(PanelStrings.IssueNoLog)));
        }
        else
        {
            foreach (var line in lines) text.AppendLine(line);
        }

        if (shownCount < facts.LogTail.Count)
        {
            text.AppendLine(string.Format(
                CultureInfo.CurrentCulture,
                S(language, nameof(PanelStrings.IssueLogTrimmedFormat)),
                shownCount,
                facts.LogTail.Count));
        }

        text.AppendLine(LogFence);

        text.AppendLine();
        text.AppendLine("---");

        // ⚠️ ОГОВОРКА О ЯЗЫКЕ ЖУРНАЛА — на КАЖДОМ языке и ДО слов о том, чего в отчёте нет.
        // Строки журнала панель ведёт по-русски осознанно и не переводит, поэтому отчёт обязан
        // сказать это словами: иначе русские строки на английском отчёте читаются как поломка.
        text.AppendLine(S(language, nameof(PanelStrings.IssueReportLogRussianNote)));
        text.AppendLine(S(language, nameof(PanelStrings.IssueReportOmittedNote)));

        return text.ToString();
    }
    /// <summary>
    /// СКОЛЬКО СТРОК ЖУРНАЛА В ОТЧЁТЕ — 60, И ЭТО ЖЕ ЧИСЛО СТОИТ В СЛОВАХ ОКНА
    /// (`IssueComposePanel`: «60 строк журнала»). Одно число на два места: разойдясь, они
    /// пообещали бы одно, а показали другое.
    /// </summary>
    public const int MaxLogLines = 60;

    /// <summary>
    /// СТРОКИ ЖУРНАЛЬНОГО РАЗДЕЛА — ШАПКА ЗАПУСКА ПЕРВОЙ, ЗАТЕМ ХВОСТ (t19, круг 13).
    ///
    /// Всего НЕ БОЛЬШЕ <see cref="MaxLogLines"/>: шапка входит в те же 60, а не добавляется сверх
    /// обещанного — иначе «60 строк» в словах окна и 61 строка в отчёте. Хвост режется С САМОГО
    /// СТАРОГО конца, тем же порядком, что и раньше: причину называют последние строки.
    /// </summary>
    private static List<string> JournalLines(IssueFacts facts, int take)
    {
        var start = Clean(facts.PanelStart);
        var capacity = MaxLogLines - (start.Length > 0 ? 1 : 0);
        var wanted = Math.Min(Math.Max(take, 0), capacity);

        var tail = facts.LogTail;
        var shown = tail.Skip(Math.Max(0, tail.Count - wanted)).ToList();

        var lines = new List<string>(capacity);

        if (start.Length > 0) lines.Add(start);

        lines.AddRange(shown.Select(Clean));

        return lines;
    }

    /// <summary>
    /// УРОВЕНЬ СТРОКИ ЖУРНАЛА — ОДНА БУКВА ИЗ ШАПКИ ФОРМАТА t8 (`дата время.мс уровень код …`).
    ///
    /// `E` — ошибка, `W` — внимание, `I` — сведения; `\0` — строка БЕЗ уровня (старый формат,
    /// до 29.11.2026, или вовсе не строка журнала). Такие не считаются: приписать им уровень
    /// значило бы выдумать число в отчёте, который уезжает наружу.
    /// </summary>
    private static char LevelOf(string line)
    {
        var match = StampWithLevel.Match(line);

        return match.Success ? match.Groups[1].Value[0] : '\0';
    }

    /// <summary>
    /// ШАПКА СТРОКИ ЖУРНАЛА С УРОВНЕМ. Один шаблон на обе задачи — счёт сводки и (в проверках)
    /// раскладку строки: разойдясь, они дали бы разные ответы на один вопрос.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex StampWithLevel = new(
        @"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} ([IWE]) ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Ссылка на страницу НОВОГО выпуска проблемы с заполненным текстом. Адрес — тот же
    /// репозиторий продукта (<see cref="ProductLinks"/>), не второй.
    ///
    /// Текст берётся у <see cref="Text"/> — то есть тот самый, что человек видит в предпросмотре:
    /// ссылка и окно не могут разойтись по построению.
    /// </summary>
    public static string GitHubUrl(IssueFacts facts, string? message = null) => Url(Text(facts, message));

    /// <summary>Адрес страницы нового выпуска с этим телом — одна дверь на все случаи.</summary>
    private static string Url(string body) =>
        ProductLinks.IssuesNewUrl + "?body=" + Uri.EscapeDataString(body);

    /// <summary>
    /// ВЫЧИСТИТЬ ОДНУ СТРОКУ — ЗДЕСЬ ТЕПЕРЬ ТОЛЬКО ДВЕРЬ (t8). Реализация переехала в
    /// <see cref="LogMask"/>: та же маска работает НА ЗАПИСИ в журнал (DEF-241), и второй
    /// реализации чистки быть не должно — разойдясь, они дали бы две правды об одном.
    ///
    /// ⚠️ С 29.11.2026 файл на диске уже без имён и токенов, но чистка ОСТАЁТСЯ: старые журналы
    /// (до этой правки) лежат с путями, и отчёт собирается и из них тоже.
    /// </summary>
    public static string Clean(string? line) => LogMask.Line(line);


    /// <summary>Версия панели с ревизией, если ревизия известна.</summary>
    private static string Version(string language, IssueFacts facts) =>
        facts.Revision.Length > 0
            ? facts.PanelVersion + " (" + facts.Revision + ")"
            : facts.PanelVersion.Length > 0
                ? facts.PanelVersion
                : S(language, nameof(PanelStrings.IssueReportVersionUnknown));

    /// <summary>
    /// Пустая версия — НЕ пустое место, а сказанный словами ответ: «не удалось узнать» на языке
    /// отчёта. Пустое место человек прочитал бы как «движка нет вовсе» и пошёл бы искать не то.
    /// </summary>
    private static string Unknown(string language, string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? S(language, nameof(PanelStrings.IssueReportUnknown))
            : Clean(value);

    /// <summary>
    /// Одна строка раздела «Панель»: подпись, двоеточие и значение. Пустое значение заменяется
    /// знаком из словаря, а не выдуманным текстом — и тоже на языке отчёта.
    /// </summary>
    private static void Line(StringBuilder text, string language, string what, string value) =>
        text.AppendLine("- **" + what + ":** " +
            (value.Length > 0 ? value : S(language, nameof(PanelStrings.IssueReportEmptyValue))));
}
