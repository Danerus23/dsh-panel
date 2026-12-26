using DshPanel.Headless;
using DshPanel.Localization;

namespace DshPanel;

/// <summary>
/// Разбор режимов запуска — ЧИСТАЯ функция, потому что у неё есть проверка, которая обязана уметь
/// падать, а точка входа <c>Program.Main</c> для тестов недоступна.
///
/// Зачем это вообще. Раньше неизвестный ключ и ключ проверки без обязательного аргумента
/// проваливались мимо всех ветвей и уходили в **обычный запуск** — то есть открывали окно
/// на рабочем столе владельца. Для человека это нормально (он и есть человек), а для скрипта —
/// нет: опечатка в имени проверки («--balans-selftest») выглядела бы как «проверка прошла молча»,
/// а окно появлялось бы у него на экране. Нашёл холодный агент 24.09.2026.
///
/// Отсюда правило: **всё, что начинается с дефиса, обязано быть известно**, иначе — громкий отказ
/// кодом 2 («проверять нечем»). Обычный запуск без аргументов остаётся обычным запуском: это
/// единственный путь, которым идёт человек.
/// </summary>
public static class StartModes
{
    /// <summary>Ключи проверок, ролей и модификаторов. Обычный запуск ключа не имеет вовсе.</summary>
    public static readonly string[] Known = new[]
    {
        "--shot", "--tray-selftest", "--shell-selftest", "--windows-selftest", "--instance-selftest", "--instance-probe",
        "--autostart-selftest", "--settings-selftest", "--balance-selftest", "--server-selftest",
        "--phone-selftest",
        "--backup-selftest", "--isolation-selftest", "--lang-selftest", "--update-selftest",
        "--engine-install-selftest", "--engine-update-selftest", "--engine-rollback-selftest", "--with-my-key", "--run-root",

        // Модификатор языка: сам по себе он не проверка, но и опечаткой быть не обязан —
        // им снимают окна на трёх языках. Снимается до разбора режимов, как и `--run-root`
        // (`LanguageDecisions.WithoutSwitch`), и здесь назван ради строки «известные ключи».
        LanguageDecisions.Switch,
    }
        // Ключи двух режимов без окна (копия и накат) — из ОДНОГО места: их разбирает
        // HeadlessDecisions, и второй список тех же имён здесь однажды разошёлся бы с ним.
        .Concat(HeadlessDecisions.Keys)
        .Concat(new[] { Headless.UpdateHeadless.CheckKey, Headless.UpdateHeadless.PrepareKey })
        .ToArray();

    /// <summary>Имя окна съёмки: раздел «Общее» настроек.</summary>
    public const string ShotSettings = "settings";

    /// <summary>Имя окна съёмки: раздел «Баланс и тариф» настроек (второй кадр того же окна).</summary>
    public const string ShotSettingsBalance = "settings-balance";

    /// <summary>
    /// Имя окна съёмки: раздел «Обновление» настроек (третий кадр того же окна). Появился
    /// 28.09.2026 вместе с самим разделом — кадр нужен и проверяющему, и README.
    /// </summary>
    public const string ShotSettingsUpdate = "settings-update";

    /// <summary>
    /// Имя окна съёмки: раздел «Обновление» в состоянии «ПОДГОТОВЛЕНО» (DEF-009, 2.4.1) — на кадре
    /// видны карточка замены, её кнопка и путь подготовленной сборки, а подготовка уже недоступна.
    ///
    /// **От какого случая.** У состояния «подготовлено» своего имени не было, и снять его было
    /// **нечем**: `settings-update` снимает раздел ДО подготовки, а подставить готовый ответ в обход
    /// шва значило бы показать состояние, которого продукт не производит (урок кадров фазы 3:
    /// витрина показывает вид продукта, а не нашу механику). Имя живёт в ЭТОМ списке, как и все
    /// остальные: описание ключа строится из него, а незнакомое имя отвергается кодом 2 — то есть
    /// кадр по опечатке в README не уедет.
    /// </summary>
    public const string ShotSettingsUpdatePrepared = "settings-update-prepared";

    /// <summary>Имя окна съёмки: раздел «Сервер» настроек — отчёт окружения группами.</summary>
    public const string ShotSettingsServer = "settings-server";

    /// <summary>
    /// Имя окна съёмки: раздел «Телефон» настроек (этап F1.d) — состояние, код сопряжения, список
    /// подключённых и адрес своей сети.
    ///
    /// ⚠️ **Кадр этого раздела обязан быть БЕЗ адреса машины и БЕЗ пропуска** (красная линия 7):
    /// съёмка идёт прогоном проверки, права занять порт у неё нет, файл пропуска ей не выдан,
    /// а адрес показывается только тот, что дало правило выбора. Проверяется это чтением кадра,
    /// а не обещанием.
    /// </summary>
    public const string ShotSettingsPhone = "settings-phone";

    /// <summary>Имя окна съёмки: копии и восстановление.</summary>
    public const string ShotBackup = "backup";

    /// <summary>Имя кадра: идёт снятие копии — кнопки заняты, строка хода (макет 04).</summary>
    public const string ShotBackupRunning = "backup-running";

    /// <summary>Имя кадра: копия снята — итог словами и новый список (макет 05).</summary>
    public const string ShotBackupSuccess = "backup-success";

    /// <summary>Имя кадра: копия не снята — причина словами (макет 06).</summary>
    public const string ShotBackupError = "backup-error";

    /// <summary>Имя кадра: накат лёг не полностью — числа и причина (макет 08).</summary>
    public const string ShotBackupPartial = "backup-partial";

    /// <summary>
    /// Имя окна съёмки: раздел «О программе» настроек (u14, 2.4.0).
    ///
    /// ⚠️ **ПРЕЖНЕЕ ИМЯ <c>about</c> УДАЛЕНО, И ЭТО НАЗВАННОЕ ИЗМЕНЕНИЕ КОНТРАКТА.** «О программе»
    /// перестало быть отдельным окном (решение владельца 27.09.2026, `docs\DECISIONS.md:32`):
    /// ответ стал седьмым разделом настроек. Имя «about» больше не значит ничего, и `--shot about`
    /// обязан давать **код 2** со списком известных имён, а не открывать панель молча: опечатка
    /// в скрипте съёмки иначе положила бы в README не тот кадр. Список — тот же
    /// <see cref="ShotWindows"/>, и живых имён-сирот в нём не остаётся.
    /// </summary>
    public const string ShotSettingsAbout = "settings-about";

    /// <summary>Имя окна съёмки: «Пики и тарифы».</summary>
    public const string ShotPeaks = "peaks";

    /// <summary>
    /// Имя окна съёмки: «История цен».
    ///
    /// ⚠️ Это имя появилось из-за НАЗВАННОГО пробела, а не «на всякий случай»: окно истории цен
    /// написал рабочий, и он честно сказал, что **кадра у него нет и глазами его никто не видел** —
    /// своего имени в списке съёмки не было, а --shot с незнакомым именем отвергается громко.
    /// То есть новое окно нельзя было посмотреть ВООБЩЕ. Проверить раскладку без кадра нельзя,
    /// поэтому имя добавлено.
    /// </summary>
    public const string ShotPricingHistory = "pricing-history";

    /// <summary>Имя окна съёмки: «Сообщить о проблеме».</summary>
    public const string ShotIssue = "issue";

    /// <summary>
    /// Имя кадра: отчёт СКОПИРОВАН — плашка удачи в окне отчёта (макет `welcome/05-issue-copied.html`, t19).
    /// </summary>
    public const string ShotIssueCopied = "issue-copied";

    /// <summary>
    /// Имя кадра: буфера обмена НЕТ — плашка причины (макет `welcome/06-issue-clipboard-error.html`, t19).
    /// </summary>
    public const string ShotIssueClipboardError = "issue-clipboard-error";

    /// <summary>
    /// Имя окна съёмки: раздел «Общее» настроек — ТО, ЧТО ЭТО ИМЯ И ОБЕЩАЕТ.
    ///
    /// ⚠️ **От какого случая (фаза 3, решение владельца 12.10.2026).** Имя <c>settings</c> снимало
    /// раздел «Резервное копирование», а «Общего» кадра не было ВООБЩЕ: имя обещало одно, кадр
    /// показывал другое. Теперь у каждого раздела своё имя, а у «Общего» — это.
    /// </summary>
    public const string ShotSettingsGeneral = "settings-general";

    /// <summary>Имя окна съёмки: раздел «Резервное копирование» настроек — то, что снимало `settings`.</summary>
    public const string ShotSettingsBackup = "settings-backup";

    /// <summary>
    /// Имя окна съёмки: подтверждение остановки ВСТРОЕННОГО сервера (`ConfirmStopWindow`).
    ///
    /// ⚠️ Диалоги в списке съёмки появились 12.10.2026 вместе с фазой 3: до этого их **нельзя было
    /// посмотреть вовсе** — ни проверяющему, ни владельцу. А это те окна, где человек принимает
    /// необратимые решения, и слова в них важны не меньше, чем в главном.
    /// </summary>
    public const string ShotConfirmStop = "confirm-stop";

    /// <summary>Имя окна съёмки: подтверждение обновления движка (`ConfirmEngineWindow`).</summary>
    public const string ShotConfirmEngine = "confirm-engine";

    /// <summary>
    /// Имя кадра: то же окно в ходе НАСТОЯЩЕЙ операции — состояние 03 макета T7 (560×320).
    /// Имя названо без общего префикса с `ShotConfirmEngine` НАРОЧНО: проверка ветвей ищет
    /// "StartModes.<константа>" подстрокой, и префикс дал бы ложные срабатывания.
    /// </summary>
    public const string ShotEngineCheck = "confirm-engine-checking";

    /// <summary>Имя кадра: то же окно с причиной отказа — состояние 04 макета T7 (560×360).</summary>
    public const string ShotEngineFailure = "confirm-engine-error";
    /// <summary>Имя окна съёмки: предложение погасить сервер перед копией и накатом (`BackupStopWindow`).</summary>
    public const string ShotBackupStop = "backup-stop";

    /// <summary>Имя окна съёмки: несохранённая правка при закрытии настроек (`UnsavedChangesWindow`).</summary>
    public const string ShotUnsavedChanges = "unsaved-changes";

    /// <summary>
    /// Имя окна съёмки: вопрос при закрытии окна копий на середине копии (`BusyCloseWindow`,
    /// DEF-045, 2.4.0).
    ///
    /// ⚠️ Имя добавлено ВМЕСТЕ с окном: окно, которого нет в списке, нельзя посмотреть вовсе
    /// (`--shot` с незнакомым именем отвергается кодом 2) — и тогда новый вид не увидит ни
    /// проверяющий, ни владелец.
    /// </summary>
    public const string ShotBackupClose = "backup-close";

    /// <summary>
    /// Имя окна съёмки: ОКНО ПЕРВОГО ЗАПУСКА (`FirstRunWindow`, A5).
    ///
    /// ⚠️ Это единственный способ УВИДЕТЬ это окно, не трогая профиль и не притворяясь незнакомцем:
    /// у человека окно показывается один раз, и пути «показать снова» в панели нет (решение A5 §3).
    /// Кадр снимает ХУДШИЙ случай — «ни сервера DSH, ни ключа», — образцовой дверью, а не машиной.
    /// </summary>
    public const string ShotFirstRun = "first-run";

    /// <summary>Имя кадра: первый запуск в ходе настоящей подготовки/старта — 560×360 (макет 02).</summary>
    public const string ShotWelcomePreparing = "first-run-preparing";

    /// <summary>Имя кадра: «Сервер DSH не поднялся» — 560×400 (макет 03).</summary>
    public const string ShotWelcomeError = "first-run-error";

    /// <summary>
    /// Имя кадра: ГЛАВНОЕ ОКНО С ДВУМЯ НАЙДЕННЫМИ СЕРВЕРАМИ.
    ///
    /// ⚠️ **Находки на этом кадре ВЫДУМАНЫ, и это написано прямо.** Настоящая съёмка живых серверов
    /// владельца не показывает вовсе: файлы состояния ей не выданы, права занять порт нет, и в кадр
    /// не может попасть ни его сервер, ни его процессы (см. `Program.Shot`). А решение владельца
    /// 10.10.2026 требует **кадр с двумя найденными серверами** в приёмке: два сервера — обычный
    /// случай для пометок «наш движок (версия)» и «чужой». Поэтому здесь подставлена **проба**
    /// (факты о процессах), а окно, модель и кнопки — настоящие; «наш движок» берётся из НАСТОЯЩЕЙ
    /// папки движка этого прогона и проверенной версии, так что пометка на кадре — та же, что
    /// человек увидит в жизни. Порты 3080 и 3099 и номера процессов — выдуманы.
    /// </summary>
    public const string ShotMainTwoServers = "main-two-servers";

    /// <summary>Имя кадра: главное окно, идёт остановка/запуск — кнопки недоступны, дужка занятости.</summary>
    public const string ShotMainBusy = "main-busy";

    /// <summary>Имя кадра: главное окно, свой сервер DSH повреждён (сверка состава не сошлась).</summary>
    public const string ShotMainError = "main-error";

    /// <summary>Имя кадра: главное окно, сервер ещё не запускался (ни сервера, ни баланса, ни журнала).</summary>
    public const string ShotMainEmpty = "main-empty";

    /// <summary>Имя кадра: главное окно, сервер поднят не панелью (взятый под управление, с согласием).</summary>
    public const string ShotMainOwner = "main-owner";

    /// <summary>Имя кадра: главное окно, найдено несколько серверов — строки на каждого, без общего текста.</summary>
    public const string ShotMainFoundList = "main-found-list";

    /// <summary>Имя кадра: главное окно, пик идёт — плитка Пиков в тоне внимания.</summary>
    public const string ShotMainInPeak = "main-inpeak";

    /// <summary>Имя кадра: главное окно, идёт разбор пиков — полоса хода, слово «дождитесь ответа».</summary>
    public const string ShotMainPeaksCheck = "main-peaks-check";
    /// <summary>
    /// Имя кадра: главное окно, СЕРВЕР ЗАВЕРШИЛСЯ САМ — под вердиктом одна короткая причина,
    /// полный хвост вывода — в подсказке и в журнале (t85, круг 13).
    ///
    /// ⚠️ Отдельно от `main-error`: там сверка состава не сошлась (движок повреждён), а здесь
    /// сервер работал и ушёл сам — разные состояния, разные слова, разные кнопки.
    /// </summary>
    public const string ShotMainCrash = "main-crash";

    /// <summary>
    /// Имена окон, которые умеет снять <c>--shot</c>: <c>--shot &lt;файл&gt; [имя]</c>.
    /// Пустое имя — главное окно панели, и его в списке нет: это «имя не назвали», а не окно.
    ///
    /// ⚠️ **Список здесь ОДИН на всю панель, и это не украшение.** Прежде имена жили двумя
    /// копиями — в описании ключа (строка «известные ключи») и в разборе съёмки
    /// (<c>Program.Shot</c>), — и они разошлись: описание обещало три имени
    /// (<c>settings|backup|about</c>), а съёмка принимала пять. Человек, набравший
    /// «<c>--shot кадр.png peaks</c>», получал отказ «неизвестное окно», хотя окно есть,
    /// а строка «известные ключи» про него молчала (нашёл разведчик 28.09.2026).
    /// Теперь описание строится ИЗ этого списка, а разбор спрашивает <see cref="KnowsShotWindow"/>;
    /// именами из него названы и ветви самой съёмки, поэтому литерала этих имён в <c>Program</c>
    /// больше нет ни одного.
    ///
    /// ⚠️ Порядок здесь — порядок показа в описании ключа; проверка его не требует, но
    /// переставлять просто так не надо: по нему читают строку отказа.
    ///
    /// ⚠️ **Имени «update» в списке больше НЕТ** (решение владельца 09.10.2026): отдельного окна
    /// «Обновление панели» в панели не стало, и снимать по этому имени нечего. Ответ об обновлении
    /// снимается кадром раздела настроек — `settings-update`. Проверка «имя есть в списке, а окна
    /// в дереве нет» сторожит это отдельно (`ModeTests`): мёртвое имя обещало бы кадр окна, которого
    /// не существует, и человек получил бы отказ уже на съёмке.
    /// </summary>
    public static readonly string[] ShotWindows =
    {
        ShotSettings, ShotSettingsGeneral, ShotSettingsBackup, ShotSettingsBalance, ShotSettingsUpdate,
        ShotSettingsUpdatePrepared,
        ShotSettingsServer, ShotSettingsPhone, ShotSettingsAbout,
        ShotBackup, ShotBackupRunning, ShotBackupSuccess, ShotBackupError, ShotBackupPartial, ShotPeaks,
        ShotPricingHistory, ShotIssue, ShotIssueCopied, ShotIssueClipboardError, ShotMainTwoServers,
        ShotMainBusy, ShotMainError, ShotMainCrash, ShotMainEmpty, ShotMainOwner, ShotMainFoundList, ShotMainInPeak,
        ShotMainPeaksCheck,

        // ДИАЛОГИ (фаза 3, 12.10.2026): у каждого имени обязан быть кадр, и это стережёт прогон,
        // включая три состояния ConfirmEngine (I7): вопрос, ход, ошибка.
        ShotConfirmStop, ShotConfirmEngine, ShotEngineCheck, ShotEngineFailure,
        ShotBackupStop, ShotUnsavedChanges, ShotBackupClose,

        // ОКНО ПЕРВОГО ЗАПУСКА (A5): у человека оно показывается один раз, и увидеть его иначе
        // можно только кадром — поэтому имя живёт в этом же списке, а не в отдельном.
        ShotFirstRun, ShotWelcomePreparing, ShotWelcomeError,
    };

    /// <summary>
    /// ОТКУДА ДАННЫЕ НА КАДРЕ. Два случая, и оба названы: образцовые (выдуманные и обезличенные)
    /// — для всех кадров, кроме одного; настоящие (проба процессов) — для кадра «два найденных
    /// сервера», где дело именно в пометках «наш движок (версия)» и «чужой».
    ///
    /// ⚠️ Отдельным перечислением, а не `bool`: у значения два СМЫСЛА, и `true`/`false` на месте
    /// вызова не читается («sample = false» — это «настоящие» или «не образцовые»?). Решение
    /// принимает <c>Program.ShotDoorSource</c>, и его проверяет прогон.
    /// </summary>
    public enum ShotDoors
    {
        /// <summary>Образцовые данные съёмки: выдуманные, обезличенные, ничего не читают.</summary>
        Sample,

        /// <summary>Настоящая модель окна (с подставленной пробой процессов) — только «две находки».</summary>
        Real,
    }

    /// <summary>
    /// Знает ли панель такое имя окна съёмки. Спрашивает РАЗБОР (<c>Program.Shot</c>), а список —
    /// тот же, из которого строится описание ключа. Незнакомое имя остаётся громким отказом
    /// кодом 2: это по-прежнему важно (в скриптах съёмки опечатка положила бы в README не тот кадр).
    /// </summary>
    public static bool KnowsShotWindow(string kind) =>
        kind is not null && Array.IndexOf(ShotWindows, kind) >= 0;

    /// <summary>
    /// Почему этот набор аргументов запускать НЕЛЬЗЯ. <c>null</c> — можно, и это ровно два случая:
    /// аргументов нет вовсе (обычный запуск — то есть человек) либо первый аргумент не ключ
    /// (его разбирает платформа).
    ///
    /// Всё, что начинается с дефиса, — отказ, потому что известные режимы до этого рубежа
    /// **не доживают**: каждый опознаётся и возвращает результат раньше, а <c>--run-root</c>
    /// снимается разбором просьбы (<c>RunRequest.WithoutRootSwitch</c>) ещё до режимов.
    /// Значит здесь остаётся одно из трёх: опечатка в имени проверки, ключ-модификатор без режима
    /// либо ключ, который забыли обработать выше. Все три обязаны быть громкими.
    /// </summary>
    public static string? Refuse(string[] rest)
    {
        ArgumentNullException.ThrowIfNull(rest);

        if (rest.Length == 0) return null;

        // Не ключ — не наше дело: аргумент без дефиса разбирает платформа.
        if (!rest[0].StartsWith('-')) return null;

        // Ключ проверки без обязательного аргумента: снимать некуда.
        if (rest[0] == "--shot" && rest.Length < 2)
            return "SHOT ПРОВАЛ: ключ «--shot» указан без имени файла — снимать некуда.";

        // Режимы без окна отвечают на этот вопрос сами: у них обязательный аргумент — ПУТЬ,
        // и отказ «это модификатор, а не проверка» был бы про них неправдой. Спрашиваем их разбор,
        // чтобы текст отказа существовал в ОДНОМ месте.
        if (HeadlessDecisions.IsMode(rest[0]))
        {
            var headless = HeadlessDecisions.Parse(rest);
            return headless is null || headless.Ok ? null : headless.Refusal;
        }

        if (Known.Contains(rest[0]))
        {
            return $"КЛЮЧ БЕЗ РЕЖИМА: «{rest[0]}» — это модификатор, а не проверка. " +
                   "Укажите, что именно делать (например «--isolation-selftest»).";
        }

        return $"НЕИЗВЕСТНЫЙ КЛЮЧ: «{rest[0]}» — такой проверки нет. Известные: " +
               string.Join(", ", Known.Select(Describe)) + ".";
    }

    /// <summary>
    /// Ключ так, как его пишут в командной строке: у трёх ключей обязательный аргумент, и без него
    /// строка «известные ключи» выглядела бы как совет, который не работает. Имена окон съёмки
    /// берутся из <see cref="ShotWindows"/> — второй их копии в панели нет (и не должно быть:
    /// разошедшись, описание обещало бы не то, что принимает разбор).
    /// </summary>
    private static string Describe(string key) => key switch
    {
        "--shot" => "--shot <файл> [" + string.Join("|", ShotWindows) + "]",
        LanguageDecisions.Switch => LanguageDecisions.Switch + " <ru|en|zh>",
        HeadlessDecisions.BackupKey => HeadlessDecisions.BackupKey + " <папка>",
        HeadlessDecisions.RestoreKey => HeadlessDecisions.RestoreKey + " <архив>",
        _ => key,
    };
}
