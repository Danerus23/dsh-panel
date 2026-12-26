using System.Globalization;
using DshPanel.Shell;

namespace DshPanel.Server;

/// <summary>
/// ДВЕРИ РАЗДЕЛА ОБНОВЛЕНИЯ ДВИЖКА: чем узнать версии и чем обновить.
///
/// **Зачем дверями, а не прямо.** Тем же правилом, что у установки и у исполнителя: проверки обязаны
/// проходить путь целиком, **не трогая машину** (ни сети, ни npm, ни портов). Здесь двери читают
/// версии и делают работу, а решения блока живут в <see cref="EngineUpdateDecisions"/>.
///
/// <paramref name="Ready"/> — «здесь обновлять вообще можно»: у прогона проверки, у изолированного
/// запуска и там, где своей папки движка нет, двери — <see cref="None"/>, и окно обязано сказать
/// это словами, а не показывать пустые строки.
/// </summary>
public sealed record EngineUpdateSectionDoors(
    Func<EngineHints> ReadHints,
    Func<string> ReadFresh,
    Func<int> OwnPort,
    EngineUpdateDoors Run,
    bool Ready = true)
{
    /// <summary>
    /// ЕСТЬ ЛИ ЗАМОК ДЛЯ ЭТОЙ ВЕРСИИ. Поставить движок панель умеет **только по замку**
    /// (`EngineInstallDecisions.Decide` берёт версию из подсказок и сверяет её с замком), поэтому
    /// «свежая версия» без замка ставится НЕ МОЖЕТ — и панель обязана сказать это **до** нажатия,
    /// а не «поставить» вместо неё проверенную.
    /// </summary>
    public Func<string, bool> HasLockFor { get; init; } = _ => false;

    /// <summary>
    /// ОТКАТ ПО КНОПКЕ (этап E3.3): что стоит сейчас, какие папки версий есть и чем вернуться.
    /// Пусто — отката в этом прогоне нет вовсе (прогон проверки, изоляция), и окно обязано сказать
    /// это словами, а не показывать мёртвую кнопку.
    /// </summary>
    public Func<EngineInstallRecord> ReadRecord { get; init; } = () => EngineInstallRecord.Empty;

    /// <summary>Папки версий, которые есть в папке движка (их читает тот, у кого есть пути).</summary>
    public Func<IReadOnlyList<string>> ReadFolders { get; init; } = () => Array.Empty<string>();

    /// <summary>
    /// ЧТО СТОИТ СЕЙЧАС — своя версия сервера DSH (<c>EngineUpdateNotice.Installed</c>: своя
    /// поставленная, иначе версия общей установки человека). Пусто — не прочитали, и карточка
    /// скажет это словами, а не предложит обновление наугад.
    /// </summary>
    public Func<string> ReadInstalled { get; init; } = () => string.Empty;

    /// <summary>
    /// СЕРВЕР DSH НА МАШИНЕ ЕСТЬ ВООБЩЕ (A5 §7) — отдельный факт присутствия, а не «версия пуста».
    /// Умолчание <c>true</c> выбрано намеренно: «не знаем про присутствие» не должно превращаться
    /// в «сервера нет» и предлагать установку там, где её никто не просил.
    /// </summary>
    public Func<bool> ReadPresent { get; init; } = () => true;

    /// <summary>
    /// СЕРВЕР DSH НЕЗДОРОВ (BAD-DAY A, S15): файлы своего сервера не сошлись с проверенным набором.
    /// Умолчание «здоров» выбрано намеренно: у прогонов проверки и кадров здоровья нет, и гасить их
    /// обновление из-за чужого статического ответа нельзя (на этом уже попались — 8 проверок).
    /// Обычный запуск ставит сюда <see cref="EngineHealth.IsUnhealthy"/>.
    /// </summary>
    public Func<bool> ReadUnhealthy { get; init; } = () => false;

    /// <summary>
    /// РЕМОНТ ТОЙ ЖЕ ВЕРСИИ (A-9/A-10): ставит версию из записи заново по проверенному набору.
    /// <c>null</c> — чинить нечем (нет записи/замка): окно говорит «сверять не с чем».
    /// </summary>
    public Func<EngineInstallResult?> RepairEngine { get; init; } = () => null;

    /// <summary>Двери отката: погасить свой движок, проверить прежнюю версию живьём, переписать запись.</summary>
    public EngineRollbackDoors RollbackDoors { get; init; } = EngineRollbackDoors.None;

    /// <summary>
    /// ЧИСЛА ЖУРНАЛА СЕССИЙ (блок C плана 2.2.0): сколько сессий на диске и в каком они формате.
    ///
    /// Умолчание — <see cref="EngineJournalState.Unexamined"/> («двери нет»), и это НЕ ноль:
    /// предохранитель обязан сказать «узнать не удалось», а не «прятать нечего». Так же ведут себя
    /// прогон проверки и кадр окна — им такой двери не дают вовсе, и в сеть они не ходят.
    /// </summary>
    public Func<EngineJournalState> ReadJournal { get; init; } = () => EngineJournalState.Unexamined;

    /// <summary>Дверей нет: обновлять нечем (прогон проверки, изоляция, нет своей папки движка).</summary>
    public static EngineUpdateSectionDoors None { get; } = new(
        () => EngineHints.Empty,
        () => string.Empty,
        () => 0,
        EngineUpdateDoors.None,
        Ready: false);
}

/// <summary>
/// РАЗДЕЛ «ОБНОВЛЕНИЕ ДВИЖКА» СО СТОРОНЫ ДЕЛА (пункты 4–7 плана E3.2): показывает две строки
/// (рекомендуемую и свежую), решает, что делает главная кнопка, и ведёт путь обновления.
///
/// **Три правила, и все три — решения владельца:**
///
/// 1. **Главная кнопка ставит только ПРОВЕРЕННУЮ версию** — ту, что в файле подсказок
///    (<see cref="EngineUpdateDecisions.MainButtonInstallsFresh"/> — `false` навсегда, а не «пока»).
///    Свежая из реестра показывается ОТДЕЛЬНОЙ строкой и ставится только отдельной кнопкой с
///    подтверждением.
/// 2. **Спрашивать ВСЕГДА** перед обновлением (<see cref="EngineUpdatePolicy.AskAlwaysBeforeUpdate"/>):
///    признака «идёт работа» у панели нет, поэтому вопрос задаёт окно, а путь начинается шагом
///    <see cref="EngineUpdateStepKind.AskHuman"/>.
/// 3. **«Полуархива не бывает»**: неудавшаяся предохранительная копия профиля — отказ, и установка
///    не начинается вовсе (<see cref="EngineUpdateRefusal.CopyNotWhole"/>).
///
/// ⚠️ Что здесь НЕ делается: ни одной строки в словаре, ни одного действия с диском. Работу делает
/// исполнитель (<see cref="EngineUpdateRun"/>) через двери, а слова живут в трёх словарях.
/// </summary>
public sealed class EngineUpdateService : IEngineUpdateSection
{
    private readonly EngineUpdateSectionDoors _doors;
    private readonly Action<string>? _log;

    private EngineHints _hints = EngineHints.Empty;
    private string _fresh = string.Empty;
    private string _recommended = string.Empty;
    private string _installed = string.Empty;
    private bool _present = true;

    /// <summary>Последняя операция не сделана — для окна вопроса (см. `IEngineUpdateSection.LastRunFailed`).</summary>
    private bool _lastRunFailed;

    /// <summary>О какой нечитаемой версии уже сказали — чтобы строка в журнале была одна, а не в перерисовку.</summary>
    private string _unreadableLogged = string.Empty;

    public EngineUpdateService(EngineUpdateSectionDoors doors, Action<string>? log = null)
    {
        _doors = doors ?? throw new ArgumentNullException(nameof(doors));
        _log = log;

        Refresh();
    }

    /// <summary>Есть чем обновлять: двери даны, подсказки прочитаны, проверенная версия известна.</summary>
    public bool Available => _doors.Ready && _recommended.Length > 0;

    /// <summary>Последняя операция не сделана — окно вопроса покажет ошибку, а не «готово».</summary>
    public bool LastRunFailed => _lastRunFailed;

    /// <summary>Почему нельзя — ключом словаря; пусто, когда можно.</summary>
    public string RefusalKey => Available
        ? string.Empty
        : _doors.Ready ? EngineUpdateFlow.Words.NoRecommended : EngineInstallRefusals.UpdateUnavailable;

    /// <summary>Рекомендуемая (проверенная пробой) версия; пусто — нет.</summary>
    public string Recommended => _recommended;

    /// <summary>Своя стоящая версия сервера DSH; пусто — прочитать не удалось.</summary>
    public string Installed => _installed;

    /// <summary>СЕРВЕР DSH ЕСТЬ НА МАШИНЕ ВООБЩЕ — факт присутствия, а не пустая строка версии (A5 §7).</summary>
    public bool EnginePresent => _present;

    /// <summary>Свежая версия из реестра npm; пусто — не узнали.</summary>
    public string Fresh => _fresh;

    /// <summary>Свежая НОВЕЕ рекомендуемой — только тогда её и предлагаем отдельной кнопкой.</summary>
    public bool FreshIsNewer => EngineUpdateDecisions.FreshIsNewer(_fresh, _recommended);

    /// <summary>
    /// МОЖНО ЛИ ПОСТАВИТЬ СВЕЖУЮ. Панель ставит движок **только по замку**: у непроверенной версии
    /// замка нет (замок снимается замером с проверенной версии), поэтому её нельзя не только
    /// «одним щелчком главной кнопки», но и отдельной дверью — <b>пока для неё нет замка</b>.
    /// Раньше панель в этом случае молча ставила ПРОВЕРЕННУЮ версию и объявляла свежую — то есть
    /// говорила неправду; теперь она говорит это ДО нажатия.
    /// </summary>
    public bool FreshInstallable => _fresh.Length > 0 && _doors.HasLockFor(_fresh);

    /// <summary>
    /// СТАВИТЬ: <paramref name="freshWanted"/> = «человек нажал ОТДЕЛЬНУЮ кнопку непроверенной версии»
    /// (главная кнопка всегда идёт с `false`). Отвечает ПОСЛЕДНЕЙ строкой пути — тем, чем кончилось.
    /// </summary>
    public string Run(bool freshWanted)
    {
        if (!_doors.Ready)
        {
            _lastRunFailed = true;
            return EngineInstallPhrases.UpdateRefusal(EngineInstallRefusals.UpdateUnavailable);
        }

        // A-5 (S15): НА НЕЗДОРОВОМ СЕРВЕРЕ ОБНОВЛЕНИЕ НЕ НАЧИНАЕТСЯ. Новая версия проверяется
        // живой пробой, а проверять нечего; причина называется, а не глотается.
        if (_doors.ReadUnhealthy())
        {
            _lastRunFailed = true;
            var refusal = DshPanel.Localization.Loc.T("EngineUpdateUnhealthyNote");
            _log?.Invoke(refusal);
            return refusal;
        }

        // СНАЧАЛА ПЛАН («можно ли вообще»), ПОТОМ ЗАМОК («можно ли ИМЕННО ЭТУ версию»):
        // «свежая не новее» — ответ более точный, чем «замка нет», и человеку нужен он.
        var plan = EngineUpdateFlow.Plan(_hints, _fresh, freshWanted, _doors.OwnPort());

        // НЕПРОВЕРЕННАЯ ВЕРСИЯ БЕЗ ЗАМКА НЕ СТАВИТСЯ — и об этом говорится ДО всякой работы:
        // иначе панель поставила бы по замку другую версию, а сказала бы про эту.
        if (plan.Any && freshWanted && !FreshInstallable)
        {
            _lastRunFailed = true;
            return EngineInstallPhrases.NoLockForVersion(plan.Version);
        }

        var result = EngineUpdateRun.Run(plan, _doors.Run, _log);

        _lastRunFailed = !result.Ok;

        // Список поставленного мог измениться (и подсказки могли обновиться) — перечитываем:
        // окно после работы обязано показывать то же, что покажет следующий запуск панели.
        Refresh();

        return result.Lines.Count > 0 ? result.Lines[^1] : string.Empty;
    }

    /// <summary>
    /// ПОСТАВИТЬ ТУ ЖЕ ВЕРСИЮ ЗАНОВО (S01): дверь ремонта. Версия берётся из записи, а не «новее»;
    /// данные и настройки не трогаются. Отвечает строкой о том, что сделано, — как <see cref="Run"/>.
    /// </summary>
    public string Repair()
    {
        var result = _doors.RepairEngine();

        if (result is null)
        {
            _lastRunFailed = true;
            return DshPanel.Localization.Loc.T("SrvEngineUncheckableNote");
        }

        _lastRunFailed = !result.Ok;

        Refresh();

        if (result.Ok)
            return string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                DshPanel.Localization.Loc.T("SrvEngineRepairDoneFormat"),
                result.Version);

        return result.Detail.Length > 0
            ? result.Detail
            : EngineInstallPhrases.UpdateRefusal(result.RefusalKey);
    }

    /// <summary>Повреждён ли свой сервер DSH по последней сверке (S01).</summary>
    public bool Unhealthy => _doors.ReadUnhealthy();

    /// <summary>Слова о повреждении для карточки (число пакетов и первый недостающий).</summary>
    public string HealthText => DshPanel.Server.EngineHealthReport.Last.BrokenText;

    /// <summary>
    /// ВЕРНУТЬСЯ К ПРЕЖНЕЙ ВЕРСИИ (этап E3.3): можно ли и на какую. Пустая цель — возвращаться
    /// некуда, и окно говорит об этом словами, а не показывает мёртвую кнопку.
    /// </summary>
    public EngineRollbackPlan RollbackPlan() =>
        EngineRollbackDecisions.Decide(_doors.ReadRecord(), _doors.ReadFolders());

    /// <summary>Есть куда возвращаться: прежняя версия, которую ставила панель, лежит на диске.</summary>
    public bool RollbackAvailable => RollbackPlan().Any;

    /// <summary>Куда вернёмся — версия; пусто, когда возвращаться некуда (ею подписана кнопка).</summary>
    public string RollbackTarget => RollbackPlan().Target;

    /// <summary>
    /// ВЫЖИМКА ПРО ВЕРСИИ: заметки и беды из файла подсказок на языке панели — строками для своего
    /// поля. Пусто — окно говорит словами, что заметок нет (а не показывает пустое поле).
    /// </summary>
    public IReadOnlyList<string> Notes =>
        EngineLines.Digest(_hints, _recommended, _fresh, FreshIsNewer, Localization.Loc.Language);

    /// <summary>
    /// АДРЕС ВЫПУСКОВ ДВИЖКА для ссылки. Он ОДИН и не зависит от того, что прочиталось: адрес —
    /// не факт машины, а место, куда панель ведёт человека за подробностями (замер 11.10.2026).
    /// </summary>
    public string ReleasesAddress => ProductLinks.EngineReleasesUrl;

    /// <summary>Вопрос перед обновлением: показывается ВСЕГДА, даже когда обновлять нечем (слова отказа).</summary>
    public PanelQuestion UpdateQuestion => UpdateQuestionFor(freshWanted: false);

    /// <summary>
    /// ВОПРОС ПОД ТУ ВЕРСИЮ, КОТОРУЮ ПОСТАВЯТ (блок C плана 2.2.0): к обычному вопросу добавляется
    /// последствие для журнала сессий — **с числом, снятым с диска**, а не общими словами.
    ///
    /// **Зачем это здесь, а не в окне.** Окно складывало фразу само, и у отдельной кнопки
    /// непроверенной версии текст терял всё, что добавляла дверь (находка блока C). Теперь слово
    /// ОДНО и оно тут: версия, которую поставим, и что станется с журналом.
    ///
    /// ⚠️ **Почему предупреждение обязательно и для проверенной версии тоже.** Миграция журнала
    /// **ленивая**: сессия переезжает в v4 в момент ОТКРЫТИЯ под 0.2.x, а не в момент установки
    /// (замер `l2`: 197 → 196 после одного открытия). Значит «поставим проверенную» не значит
    /// «ничего не случится с журналом» — случится при первом же открытии сессии.
    /// </summary>
    public PanelQuestion UpdateQuestionFor(bool freshWanted)
    {
        var version = VersionFor(freshWanted);

        var text = Available
            ? string.Format(CultureInfo.CurrentCulture, PanelStrings.EngineUpdateAskFormat, version)
            : EngineInstallPhrases.UpdateRefusal(RefusalKey);

        if (Available && version.Length > 0)
            text = Join(text, EngineJournalPhrases.Sentence(EngineJournalFuse.ForUpdate(Journal(), version)));

        return new PanelQuestion(
            PanelStrings.EngineUpdateAskTitle,
            text,
            PanelStrings.EngineUpdateAskYes,
            PanelStrings.EngineUpdateAskNo,
            PanelStrings.TipEngineUpdateAskYes,
            PanelStrings.TipEngineUpdateAskNo);
    }

    /// <summary>
    /// Вопрос перед откатом: **последствие для журнала сессий — словами И числом** (требование
    /// владельца, блок C). Число снимается с диска в момент вопроса: «сколько именно исчезнет
    /// из списка прежнего движка» — это факт машины, а не общее предупреждение.
    /// </summary>
    public PanelQuestion RollbackQuestion
    {
        get
        {
            var plan = RollbackPlan();

            var text = plan.Any
                ? string.Format(CultureInfo.CurrentCulture, PanelStrings.EngineRollbackAskFormat, plan.Current, plan.Target)
                : EngineInstallPhrases.UpdateRefusal(plan.RefusalKey);

            if (plan.Any)
                text = Join(text, EngineJournalPhrases.Sentence(EngineJournalFuse.ForRollback(Journal(), plan.Target)));

            return new PanelQuestion(
                PanelStrings.EngineRollbackAskTitle,
                text,
                PanelStrings.EngineRollbackAskYes,
                PanelStrings.EngineRollbackAskNo,
                PanelStrings.TipEngineRollbackYes,
                PanelStrings.TipEngineRollbackNo);
        }
    }

    /// <summary>
    /// ВЕРНУТЬСЯ: исполняет откат и отвечает последней строкой — тем, чем кончилось. Отказ «некуда»
    /// не трогает машину вовсе.
    ///
    /// **«НЕ ОТКАТЫВАТЬ МОЛЧА» — здесь вторая половина предохранителя.** Движок о спрятанных сессиях
    /// не скажет никогда (замер `l2`: 197 → 196 без поля и без слова), поэтому панель говорит это
    /// сама и ПОСЛЕ дела: в итоговой строке названо, сколько сессий прежний сервер DSH не видит,
    /// что история цела и каким одним шагом видимость возвращается.
    /// </summary>
    public string Rollback()
    {
        var plan = RollbackPlan();

        if (!plan.Any)
        {
            _lastRunFailed = true;
            return EngineInstallPhrases.UpdateRefusal(plan.RefusalKey);
        }

        // ЧИСЛА — ОДНИ И ТЕ ЖЕ ДО И ПОСЛЕ: откат ничего не меняет на диске (файлы журнала остаются
        // как были), поэтому состояние снимается один раз, а фраз до/после — две.
        var journal = Journal();
        var hidden = EngineJournalFuse.ForRollback(journal, plan.Target);

        var result = EngineRollbackRun.Run(plan, _doors.OwnPort(), _doors.RollbackDoors, _log);

        _lastRunFailed = !result.Ok;

        Refresh();

        var last = result.Lines.Count > 0 ? result.Lines[^1] : string.Empty;

        // ОТКАТ НЕ СОСТОЯЛСЯ — говорить про «не видит сессии» нечего: на машине ничего не изменилось.
        if (!result.Ok || !hidden.Hides) return last;

        var after = EngineJournalPhrases.Sentence(EngineJournalFuse.ForRollback(journal, plan.Target, after: true));

        if (after.Length == 0) return last;

        _log?.Invoke(after);

        return Join(last, after);
    }

    /// <summary>ЗАНОВО СПРОСИТЬ ВЕРСИИ: подсказки (наш файл) и свежую (реестр npm).</summary>
    public void Refresh()
    {
        // ДВЕРЕЙ НЕТ — В СЕТЬ НЕ ИДЁМ ВОВСЕ: в прогоне проверки и в кадре окна обновление движка
        // недоступно, и читать ради двух строк, которые всё равно не показываются, незачем.
        if (!_doors.Ready)
        {
            _hints = EngineHints.Empty;
            _fresh = string.Empty;
            _recommended = string.Empty;
            _installed = string.Empty;
            _present = true;
            return;
        }

        try
        {
            _installed = (_doors.ReadInstalled() ?? string.Empty).Trim();
            _present = _doors.ReadPresent();
        }
        catch (Exception error)
        {
            // Версию читает диск; окно не должно падать из-за чужой беды, но и молчать о ней нельзя.
            _installed = string.Empty;
            _log?.Invoke(PanelStrings.EngineUpdateInstalledUnavailableLog + " " + error.GetType().Name);
        }

        try
        {
            _hints = _doors.ReadHints() ?? EngineHints.Empty;
        }
        catch (Exception error)
        {
            // Чтение подсказок исключений не бросает, но окно не должно падать из-за чужой беды.
            _hints = EngineHints.Empty;
            _log?.Invoke(PanelStrings.EngineHintsUnavailableLog + " " + error.GetType().Name);
        }

        try
        {
            _fresh = (_doors.ReadFresh() ?? string.Empty).Trim();
        }
        catch (Exception error)
        {
            _fresh = string.Empty;
            _log?.Invoke(PanelStrings.EngineUpdateFreshUnavailableLog + " " + error.GetType().Name);
        }

        _recommended = EngineUpdateDecisions.Recommended(_hints);

        LogUnreadableVersions();
    }

    /// <summary>
    /// МУСОР ВМЕСТО ВЕРСИИ — СКАЗАТЬ СЛОВАМИ (задача F-1b, слово владельца 20.10.2026).
    ///
    /// **От какого случая.** Правило показа кнопки непроверенной версии сравнивает её со стоящей;
    /// если одна из строк — не версия («не прочиталась», «unknown», обрезанная запись), кнопки нет.
    /// Молчать об этом нельзя: человек видит, что свежая версия в реестре есть, а кнопки нет, —
    /// и не знает почему. Строка журнала называет версию и причину.
    ///
    /// ⚠️ **Одна строка на значение, а не на перерисовку:** `Refresh` зовётся окном часто, и без
    /// этой памяти журнал забился бы одинаковыми строками.
    /// </summary>
    private void LogUnreadableVersions()
    {
        if (_log is null) return;

        var pair = _fresh + "|" + _installed;

        if (string.Equals(pair, _unreadableLogged, StringComparison.Ordinal)) return;

        var format = string.Empty;
        var value = string.Empty;

        if (_fresh.Length > 0 && !EngineVersionOrder.IsVersion(_fresh))
        {
            format = PanelStrings.EngineUpdateFreshUnreadableLogFormat;
            value = _fresh;
        }
        else if (_installed.Length > 0 && !EngineVersionOrder.IsVersion(_installed))
        {
            format = PanelStrings.EngineUpdateInstalledUnreadableLogFormat;
            value = _installed;
        }

        if (format.Length == 0) return;

        _unreadableLogged = pair;

        _log(string.Format(System.Globalization.CultureInfo.CurrentCulture, format, value));
    }

    /// <summary>
    /// КАКАЯ ВЕРСИЯ БУДЕТ ПОСТАВЛЕНА — ТЕМ ЖЕ РЕШЕНИЕМ, ЧТО И У ПУТИ (`Run`): свежая только когда
    /// её просили отдельной кнопкой И она новее рекомендованной, иначе рекомендованная. Вопрос
    /// обязан называть ту же версию, которую поставит работа, — иначе человек подтверждает одно,
    /// а получает другое.
    /// </summary>
    private string VersionFor(bool freshWanted) =>
        freshWanted && EngineUpdateDecisions.MayInstallFresh(_fresh, _recommended)
            ? _fresh
            : _recommended;

    /// <summary>
    /// ЧИСЛА ЖУРНАЛА ЧЕРЕЗ ДВЕРЬ, БЕЗ ПРАВА УРОНИТЬ ОКНО. Чужая беда (нет доступа, каталог занят)
    /// становится ответом «узнать не удалось» с названной причиной — и человек увидит это словами,
    /// а не пустое место там, где ждал предупреждение.
    /// </summary>
    private EngineJournalState Journal()
    {
        try
        {
            return _doors.ReadJournal() ?? EngineJournalState.Unexamined;
        }
        catch (Exception error)
        {
            _log?.Invoke(PanelStrings.EngineJournalUnavailableLog + " " + error.GetType().Name);

            return EngineJournalState.Unknown(error.GetType().Name);
        }
    }

    /// <summary>Склеить две фразы: пустое не добавляет ни пробела, ни пустой строки.</summary>
    private static string Join(string first, string second) =>
        second.Length == 0 ? first : first.Length == 0 ? second : first + " " + second;
}
