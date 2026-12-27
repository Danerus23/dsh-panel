using DshPanel.Localization;

namespace DshPanel.Shell;

/// <summary>
/// Строки интерфейса панели — в одном месте, по одной на КЛЮЧ СЛОВАРЯ.
///
/// Здесь нет ни одного текста: имя члена и есть ключ, а сам текст лежит в
/// <c>Localization\ru.json</c> (и в двух соседних словарях). Поэтому «строка в коде напрямую»
/// больше не существует как вид: чтобы показать человеку что-то, надо завести член здесь
/// и запись в словаре, и разойтись им уже нечем.
///
/// **Имя члена = ключ словаря.** Это правило, а не совпадение: ключи берутся у этого типа
/// отражением (<c>--lang-selftest</c>, <c>tests\DshPanel.Tests\LocalizationTests.cs</c>),
/// и так видны обе беды сразу — член без записи в словаре и запись без члена. В v1 такого
/// правила не было, и человек однажды прочитал в окне имя ключа <c>about.noLink</c> вместо
/// объяснения, почему ссылка не открылась.
///
/// Точки вызова (<c>PanelStrings.ServerRunning</c>) при переносе на словари НЕ менялись:
/// их около трёхсот, и переписывать их значило бы смешать перенос строк с правкой логики.
/// </summary>
public static class PanelStrings
{
    /// <summary>Подсказка значка в трее.</summary>
    public static string TrayToolTip => Loc.T(nameof(TrayToolTip));

    // --- состояние в меню значка (три строки шапки) --------------------------

    /// <summary>Строка состояния: сервер работает (поднят панелью или взят ею под управление).</summary>
    public static string TrayStatusServerRunningFormat => Loc.T(nameof(TrayStatusServerRunningFormat));

    /// <summary>Строка состояния: сервер работает, но поднят НЕ панелью.</summary>
    public static string TrayStatusServerForeignFormat => Loc.T(nameof(TrayStatusServerForeignFormat));

    /// <summary>Строка состояния: порт свободен, сервера нет.</summary>
    public static string TrayStatusServerStopped => Loc.T(nameof(TrayStatusServerStopped));

    /// <summary>Строка состояния: на порту кто-то есть, но это не DSH.</summary>
    public static string TrayStatusServerBusy => Loc.T(nameof(TrayStatusServerBusy));

    /// <summary>Строка состояния: панель сервера не знает вовсе.</summary>
    public static string TrayStatusServerUnbound => Loc.T(nameof(TrayStatusServerUnbound));

    /// <summary>Строка состояния: активный агент и его баланс.</summary>
    public static string TrayStatusAgentFormat => Loc.T(nameof(TrayStatusAgentFormat));

    /// <summary>Агент не выбран — вместо имени в строке состояния.</summary>
    public static string TrayStatusNoAgent => Loc.T(nameof(TrayStatusNoAgent));

    /// <summary>Баланса нет — вместо суммы в строке состояния (короче, чем у подсказки значка).</summary>
    public static string TrayStatusNoBalance => Loc.T(nameof(TrayStatusNoBalance));

    /// <summary>
    /// Текст шарика самотеста трея. Именно из словаря, а не литералом: шарик — то, что человек
    /// видит на своём рабочем столе, и русский текст на китайской панели был бы дефектом.
    /// </summary>
    public static string TraySelfTestBalloonText => Loc.T(nameof(TraySelfTestBalloonText));

    /// <summary>Пункт меню значка: показать окно панели.</summary>
    public static string ShowPanelText => Loc.T(nameof(ShowPanelText));

    /// <summary>Пункт меню значка: завершить панель целиком.</summary>
    public static string ExitText => Loc.T(nameof(ExitText));

    /// <summary>Строка журнала: окно показано.</summary>
    public static string WindowShownLog => Loc.T(nameof(WindowShownLog));

    /// <summary>Строка журнала: окно спрятано в трей.</summary>
    public static string WindowHiddenLog => Loc.T(nameof(WindowHiddenLog));

    /// <summary>Строка журнала: показывать окно в этом прогоне нельзя.</summary>
    public static string WindowSuppressedLog => Loc.T(nameof(WindowSuppressedLog));

    /// <summary>Строка журнала: пришла просьба от второго запуска ярлыка.</summary>
    public static string ShowFromSignalLog => Loc.T(nameof(ShowFromSignalLog));

    // --- сервер -------------------------------------------------------------

    /// <summary>Состояние: сервер отвечает.</summary>
    public static string ServerRunning => Loc.T(nameof(ServerRunning));

    /// <summary>Состояние: на порту никого.</summary>
    public static string ServerStopped => Loc.T(nameof(ServerStopped));

    /// <summary>Состояние: порт слушает чужая программа.</summary>
    public static string ServerForeign => Loc.T(nameof(ServerForeign));

    /// <summary>Состояние: панель ещё не связана с сервером (окно без контроллера).</summary>
    public static string ServerUnbound => Loc.T(nameof(ServerUnbound));

    /// <summary>Кнопка «Запустить».</summary>
    public static string StartButton => Loc.T(nameof(StartButton));

    /// <summary>Кнопка «Остановить».</summary>
    public static string StopButton => Loc.T(nameof(StopButton));

    /// <summary>
    /// Кнопка остановки ВСТРОЕННОГО сервера. Многоточие здесь — не украшение: оно честно
    /// говорит, что кнопка сначала спросит подтверждение, а не остановит сразу.
    /// </summary>
    public static string StopButtonAsks => Loc.T(nameof(StopButtonAsks));

    /// <summary>
    /// Найден работающий сервер DSH, который панель не поднимала. Панель обязана его показать
    /// и спросить — это первый шаг встраивания (решение владельца 24.09.2026).
    /// </summary>
    public static string FoundServerFormat => Loc.T(nameof(FoundServerFormat));

    /// <summary>
    /// Дописано, когда найденный сервер стоит на порту владельца: это не мелочь, а прямое
    /// предупреждение о том, через что идёт его текущая работа.
    /// </summary>
    public static string FoundServerOwnerPortSuffix => Loc.T(nameof(FoundServerOwnerPortSuffix));

    /// <summary>
    /// Найденный сервер поднят **НАШИМ** движком (этап E3) — порт, процесс и версия. Отдельно от
    /// <see cref="FoundServerFormat"/>: «поднят не панелью» про свой же движок — неправда.
    /// </summary>
    public static string FoundServerOursFormat => Loc.T(nameof(FoundServerOursFormat));

    /// <summary>
    /// НАЙДЕНО НЕСКОЛЬКО: строка на каждого — порт, процесс и ПОМЕТКА, чей это движок
    /// («наш движок (версия)» или «чужой»). Один найденный сервер показывается прежней строкой:
    /// обычный случай менять нечем.
    /// </summary>
    public static string FoundServerListFormat => Loc.T(nameof(FoundServerListFormat));

    /// <summary>Пометка найденного сервера: поднят НАШИМ движком, в скобках версия.</summary>
    public static string FoundServerOwnMarkFormat => Loc.T(nameof(FoundServerOwnMarkFormat));

    /// <summary>Пометка найденного сервера: движок чужой (установка человека).</summary>
    public static string FoundServerForeignMark => Loc.T(nameof(FoundServerForeignMark));

    /// <summary>
    /// Подпись кнопки «взять под управление», когда найденных серверов НЕСКОЛЬКО: без порта
    /// человек не знает, какой именно берёт. Один сервер — прежняя подпись без порта.
    /// </summary>
    public static string AdoptButtonPortFormat => Loc.T(nameof(AdoptButtonPortFormat));

    /// <summary>Порты посмотреть не удалось — это НЕ «серверов нет», и говорить так нельзя.</summary>
    public static string FoundTableUnreadable => Loc.T(nameof(FoundTableUnreadable));

    /// <summary>
    /// Кнопка «Взять под управление»: взять найденный сервер под управление, своего не поднимая.
    ///
    /// До 26.09.2026 подпись была «Встроиться». Слово заменено вместе с решением владельца
    /// «спросить ОДИН раз и запомнить ответ»: кнопка теперь не подключает панель на сеанс,
    /// а берёт сервер в свои — панель запоминает согласие и больше не переспрашивает.
    /// </summary>
    public static string AdoptButton => Loc.T(nameof(AdoptButton));

    /// <summary>
    /// Пояснение к кнопке. Обязано СЛОВАМИ сказать, что именно панель берёт: что она будет
    /// считать этот сервер своим и сможет гасить его одной кнопкой, и что отвязаться можно
    /// кнопкой «Отвязаться» — сервер при этом продолжит работу (решение владельца 26.09.2026).
    /// </summary>
    public static string AdoptNote => Loc.T(nameof(AdoptNote));

    /// <summary>
    /// Отказ поднять СВОЙ сервер, когда рядом уже работает найденный DSH. Панель не поднимает
    /// второй движок на тех же данных — так закрыта находка 25.09.2026: кнопка «Запустить» была
    /// заряжена в профиль владельца (свой порт свободен, а `DSH_HOME` тот же самый).
    /// </summary>
    public static string ParallelStartRefusedFormat => Loc.T(nameof(ParallelStartRefusedFormat));

    /// <summary>
    /// Отказ поднять свой сервер, когда на порту уже работает НАШ движок ДРУГОЙ версии
    /// (этап E3). Прежние слова («поднят не панелью, возьмите под управление») про свой же движок
    /// были бы неправдой, а «взять под управление» предлагало бы человеку взять то, что и так наше,
    /// вместо «остановите старое». Две версии на одном профиле пишут в одни файлы — это опаснее
    /// чужого сервера, и правило названо прямо.
    /// </summary>
    public static string ParallelStartOwnVersionRefusedFormat => Loc.T(nameof(ParallelStartOwnVersionRefusedFormat));

    // ---- УСТАНОВКА СВОЕГО ДВИЖКА (этап E3.1): отказы СЛОВАМИ, а не молчание ----
    //
    // Строки живут в трёх словарях, а имена — в `Server\EngineInstallRefusals.cs`: решение
    // «какую версию ставить» отдаёт КЛЮЧ, и человек читает причину, а не пустое место.

    /// <summary>Установка: замка проверенного набора нет — ставить не по чему.</summary>
    public static string EngineInstallNoLock => Loc.T(nameof(EngineInstallNoLock));

    /// <summary>Установка: подсказок о проверенных версиях нет — а версия берётся из них.</summary>
    public static string EngineInstallNoHints => Loc.T(nameof(EngineInstallNoHints));

    /// <summary>Установка: ни одна версия не отмечена проверенной.</summary>
    public static string EngineInstallNotVerified => Loc.T(nameof(EngineInstallNotVerified));

    /// <summary>Установка: подсказки и замок говорят о РАЗНЫХ версиях — две правды об одном дереве.</summary>
    public static string EngineInstallMismatch => Loc.T(nameof(EngineInstallMismatch));

    /// <summary>Установка: в замке пакет не с официального реестра — набор подменён.</summary>
    public static string EngineInstallForeignSource => Loc.T(nameof(EngineInstallForeignSource));

    /// <summary>Установка: замок обрезан ИЛИ без сумм — записей меньше объявленного, либо суммы нет.</summary>
    public static string EngineInstallIncomplete => Loc.T(nameof(EngineInstallIncomplete));

    /// <summary>Установка: Node не нашёлся (установка идёт через npm, а он часть Node).</summary>
    public static string EngineInstallNodeMissing => Loc.T(nameof(EngineInstallNodeMissing));

    /// <summary>Установка: Node старше порога 20 — под старый Node движок не ставится.</summary>
    public static string EngineInstallNodeOld => Loc.T(nameof(EngineInstallNodeOld));

    /// <summary>Установка: npm не нашёлся ни рядом с Node, ни в PATH.</summary>
    public static string EngineInstallNpmMissing => Loc.T(nameof(EngineInstallNpmMissing));

    /// <summary>Установка: npm отказал — код возврата и последняя сказанная строка.</summary>
    public static string EngineInstallNpmFailed => Loc.T(nameof(EngineInstallNpmFailed));

    /// <summary>Установка: не уложилась в срок и снята.</summary>
    public static string EngineInstallTooLong => Loc.T(nameof(EngineInstallTooLong));

    /// <summary>Установка: папку версии не завести или файлы замка не записать.</summary>
    public static string EngineInstallNoPlace => Loc.T(nameof(EngineInstallNoPlace));

    /// <summary>Установка: поставленное дерево разошлось с проверенным набором.</summary>
    public static string EngineInstallTreeWrong => Loc.T(nameof(EngineInstallTreeWrong));

    /// <summary>Установка: официальный файл сумм Node не прочитался.</summary>
    public static string EngineInstallNodeSourceFailed => Loc.T(nameof(EngineInstallNodeSourceFailed));

    /// <summary>Установка: нашего архива Node нет в официальном файле сумм.</summary>
    public static string EngineInstallNodeSumMissing => Loc.T(nameof(EngineInstallNodeSumMissing));

    /// <summary>Установка: официальная сумма Node и закреплённая в сборке разошлись.</summary>
    public static string EngineInstallNodeSumMismatch => Loc.T(nameof(EngineInstallNodeSumMismatch));

    /// <summary>Установка: архив Node не скачался.</summary>
    public static string EngineInstallNodeDownloadFailed => Loc.T(nameof(EngineInstallNodeDownloadFailed));

    /// <summary>Установка: архив Node не распаковался.</summary>
    public static string EngineInstallNodeUnpackFailed => Loc.T(nameof(EngineInstallNodeUnpackFailed));

    /// <summary>Установка: распакованный Node не запускается или моложе порога.</summary>
    public static string EngineInstallNodeBroken => Loc.T(nameof(EngineInstallNodeBroken));

    /// <summary>Журнал: свой Node понадобился, качаем официальный выпуск.</summary>
    public static string EngineInstallNodeDownloadingFormat => Loc.T(nameof(EngineInstallNodeDownloadingFormat));

    /// <summary>Журнал: качаем архив Node.</summary>
    public static string EngineInstallNodeFetchingFormat => Loc.T(nameof(EngineInstallNodeFetchingFormat));

    /// <summary>Журнал: свой Node скачан, распакован и проверен.</summary>
    public static string EngineInstallNodeReadyFormat => Loc.T(nameof(EngineInstallNodeReadyFormat));

    /// <summary>Откат: установка не удалась, папка версии убрана, панель осталась на прежней, и предупреждение про сессии.</summary>
    public static string EngineInstallRolledBackFormat => Loc.T(nameof(EngineInstallRolledBackFormat));

    /// <summary>Журнал: сколько ненужных версий движка убрано.</summary>
    public static string EngineInstallRemovedFormat => Loc.T(nameof(EngineInstallRemovedFormat));

    /// <summary>Предупреждение перед гашением СВОЕГО сервера: порт и что прервётся.</summary>
    public static string ServerStopWarningOwnFormat => Loc.T(nameof(ServerStopWarningOwnFormat));

    /// <summary>Предупреждение перед гашением ВЗЯТОГО сервера: порт и что прервётся.</summary>
    public static string ServerStopWarningAdoptedFormat => Loc.T(nameof(ServerStopWarningAdoptedFormat));

    /// <summary>Подсказка главной кнопки блока движка.</summary>
    public static string TipEngineUpdateButton => Loc.T(nameof(TipEngineUpdateButton));

    /// <summary>
    /// ПОДПИСЬ ГЛАВНОЙ КНОПКИ В СОСТОЯНИИ «СЕРВЕРА DSH НЕТ» (A5 §7): «Установить», а не «Обновить» —
    /// обновлять нечего, и подпись обязана называть то, что произойдёт.
    /// </summary>
    public static string EngineInstallButton => Loc.T(nameof(EngineInstallButton));

    /// <summary>Подсказка той же кнопки: поставится проверенная версия и, если нужно, Node.</summary>
    public static string TipEngineInstallButton => Loc.T(nameof(TipEngineInstallButton));

    /// <summary>
    /// ПОДСКАЗКА КАРТОЧКИ ДВИЖКА ПО СОСТОЯНИЮ (находка F-1): в состоянии «сервера DSH нет» кнопка
    /// подписана «Установить», и подсказка обязана называть ТУ ЖЕ кнопку, а не «Обновить».
    /// </summary>
    public static string EngineInstallHint => Loc.T(nameof(EngineInstallHint));

    /// <summary>Подсказка отдельной кнопки непроверенной версии.</summary>
    public static string TipEngineInstallFreshButton => Loc.T(nameof(TipEngineInstallFreshButton));

    /// <summary>Блок движка: вторая нажимка — подтверждение непроверенной версии.</summary>
    public static string EngineUpdateFreshConfirmButton => Loc.T(nameof(EngineUpdateFreshConfirmButton));

    /// <summary>Копия профиля: дома движка нет.</summary>
    public static string EngineProfileCopyNoProfile => Loc.T(nameof(EngineProfileCopyNoProfile));

    /// <summary>Копия профиля: место не подготовилось.</summary>
    public static string EngineProfileCopyNoPlace => Loc.T(nameof(EngineProfileCopyNoPlace));

    /// <summary>Блок движка: заголовок карточки.</summary>
    public static string EngineBlockTitle => Loc.T(nameof(EngineBlockTitle));

    /// <summary>Блок движка: главная кнопка — ставит проверенную версию.</summary>
    public static string EngineUpdateButton => Loc.T(nameof(EngineUpdateButton));

    /// <summary>Блок движка: подсказка, что делает главная кнопка.</summary>
    public static string EngineUpdateMainHint => Loc.T(nameof(EngineUpdateMainHint));

    /// <summary>Блок движка: подсказка про отдельную дверь непроверенной версии.</summary>
    public static string EngineUpdateFreshHint => Loc.T(nameof(EngineUpdateFreshHint));
    /// <summary>Исполнитель: движок погашен.</summary>
    public static string EngineUpdateStopped => Loc.T(nameof(EngineUpdateStopped));

    /// <summary>Исполнитель: погасить движок не удалось.</summary>
    public static string EngineUpdateStopFailed => Loc.T(nameof(EngineUpdateStopFailed));

    /// <summary>Исполнитель: копия профиля снята.</summary>
    public static string EngineUpdateCopied => Loc.T(nameof(EngineUpdateCopied));

    /// <summary>Исполнитель: проба прошла.</summary>
    public static string EngineUpdateProbed => Loc.T(nameof(EngineUpdateProbed));

    /// <summary>Исполнитель: проба не прошла.</summary>
    public static string EngineUpdateProbeFailed => Loc.T(nameof(EngineUpdateProbeFailed));

    /// <summary>Исполнитель: обновление состоялось.</summary>
    public static string EngineUpdateDone => Loc.T(nameof(EngineUpdateDone));
    /// <summary>Путь обновления: обновляться некуда (нет проверенной версии).</summary>
    public static string EngineUpdateNoRecommended => Loc.T(nameof(EngineUpdateNoRecommended));

    /// <summary>Путь обновления: свежая не новее проверенной.</summary>
    public static string EngineUpdateFreshNotNewer => Loc.T(nameof(EngineUpdateFreshNotNewer));

    /// <summary>Путь обновления: предохранительная копия не снялась — обновление не начинается.</summary>
    public static string EngineUpdateCopyNotWhole => Loc.T(nameof(EngineUpdateCopyNotWhole));

    /// <summary>Путь обновления: спросить человека (всегда).</summary>
    public static string EngineUpdateAskHuman => Loc.T(nameof(EngineUpdateAskHuman));

    /// <summary>Путь обновления: предупредить и погасить свой движок.</summary>
    public static string EngineUpdateWarnStopOwnEngineFormat => Loc.T(nameof(EngineUpdateWarnStopOwnEngineFormat));

    /// <summary>Путь обновления: снять предохранительную копию профиля.</summary>
    public static string EngineUpdateCopyProfileFormat => Loc.T(nameof(EngineUpdateCopyProfileFormat));

    /// <summary>Путь обновления: поставить по замку.</summary>
    public static string EngineUpdateInstallByLockFormat => Loc.T(nameof(EngineUpdateInstallByLockFormat));

    /// <summary>Путь обновления: проба на поставленном движке.</summary>
    public static string EngineUpdateProbeFormat => Loc.T(nameof(EngineUpdateProbeFormat));

    /// <summary>Путь обновления: записать, что стоит сейчас.</summary>
    public static string EngineUpdateWriteRecordFormat => Loc.T(nameof(EngineUpdateWriteRecordFormat));

    /// <summary>Блок сервера DSH, первая строка: СВОЯ версия — «У вас: DSH 0.1.5-rc.2».</summary>
    public static string EngineOwnVersionFormat => Loc.T(nameof(EngineOwnVersionFormat));

    /// <summary>Свою версию прочитать не удалось — сказано словами, а не пустой строкой.</summary>
    public static string EngineOwnVersionUnknown => Loc.T(nameof(EngineOwnVersionUnknown));

    /// <summary>
    /// СЕРВЕРА DSH НЕТ ВОВСЕ — отдельный факт, а не «версию прочитать не удалось» (A5 §7):
    /// панель говорит «не найден», потому что «не установлен» она знать не может.
    /// </summary>
    public static string EngineOwnVersionAbsent => Loc.T(nameof(EngineOwnVersionAbsent));

    /// <summary>Блок сервера DSH: своя версия И ЕСТЬ рекомендуемая — обновлять нечего.</summary>
    public static string EngineUpdateSameLine => Loc.T(nameof(EngineUpdateSameLine));

    /// <summary>Своя версия НОВЕЕ рекомендуемой: панель свою не понижает — это решение владельца.</summary>
    public static string EngineUpdateNewerFormat => Loc.T(nameof(EngineUpdateNewerFormat));

    /// <summary>Блок движка: рекомендуемая (проверенная) версия.</summary>
    public static string EngineUpdateRecommendedFormat => Loc.T(nameof(EngineUpdateRecommendedFormat));

    /// <summary>Блок движка: свежая версия — «новее, но нами не проверена».</summary>
    public static string EngineUpdateFreshLineFormat => Loc.T(nameof(EngineUpdateFreshLineFormat));

    /// <summary>Блок движка: свежая версия есть, но ЗАМКА для неё нет — поставить её нельзя.</summary>
    public static string EngineUpdateFreshNoLockFormat => Loc.T(nameof(EngineUpdateFreshNoLockFormat));

    /// <summary>Журнал: свою версию сервера DSH прочитать не удалось.</summary>
    public static string EngineUpdateInstalledUnavailableLog => Loc.T(nameof(EngineUpdateInstalledUnavailableLog));

    /// <summary>Установка: замка для запрошенной версии нет — поставить её нельзя (ставим только по замку).</summary>
    public static string EngineInstallNoLockForVersionFormat => Loc.T(nameof(EngineInstallNoLockForVersionFormat));

    /// <summary>Откат: кнопка «вернуться к версии {0}…».</summary>
    public static string EngineRollbackButtonFormat => Loc.T(nameof(EngineRollbackButtonFormat));

    /// <summary>Откат: заголовок вопроса.</summary>
    public static string EngineRollbackAskTitle => Loc.T(nameof(EngineRollbackAskTitle));

    /// <summary>Откат: вопрос с последствием для сессий — СЛОВАМИ.</summary>
    public static string EngineRollbackAskFormat => Loc.T(nameof(EngineRollbackAskFormat));

    /// <summary>Откат: кнопка «да».</summary>
    public static string EngineRollbackAskYes => Loc.T(nameof(EngineRollbackAskYes));

    /// <summary>Откат: кнопка «нет».</summary>
    public static string EngineRollbackAskNo => Loc.T(nameof(EngineRollbackAskNo));

    /// <summary>Откат: подсказка кнопки «да».</summary>
    public static string TipEngineRollbackYes => Loc.T(nameof(TipEngineRollbackYes));

    /// <summary>Откат: подсказка кнопки «нет».</summary>
    public static string TipEngineRollbackNo => Loc.T(nameof(TipEngineRollbackNo));

    /// <summary>Откат: записи нет — возвращаться некуда.</summary>
    public static string EngineRollbackNoRecord => Loc.T(nameof(EngineRollbackNoRecord));

    /// <summary>Откат: прежней версии на диске нет.</summary>
    public static string EngineRollbackNoPrevious => Loc.T(nameof(EngineRollbackNoPrevious));

    /// <summary>Откат: поднимаю прежний движок на свободном порту.</summary>
    public static string EngineRollbackProbeFormat => Loc.T(nameof(EngineRollbackProbeFormat));

    /// <summary>Откат: прежний движок не прошёл пробу — остаёмся на текущей версии.</summary>
    public static string EngineRollbackProbeFailedFormat => Loc.T(nameof(EngineRollbackProbeFailedFormat));

    /// <summary>Откат: переписываю запись «стоит сейчас».</summary>
    public static string EngineRollbackRecordFormat => Loc.T(nameof(EngineRollbackRecordFormat));

    /// <summary>Откат: запись не переписалась.</summary>
    public static string EngineRollbackRecordFailedFormat => Loc.T(nameof(EngineRollbackRecordFailedFormat));

    /// <summary>Откат: одна строка после дела — куда вернулись и про сессии.</summary>
    public static string EngineRollbackDoneFormat => Loc.T(nameof(EngineRollbackDoneFormat));

    /// <summary>Откат: сервер поднят заново уже на прежней версии.</summary>
    public static string EngineRollbackStartedAgainFormat => Loc.T(nameof(EngineRollbackStartedAgainFormat));

    // --- предохранитель журнала сессий (блок C плана 2.2.0) --------------------
    //
    // ⚠️ Ключи заведены здесь, а не в разделе отката, потому что говорит ими не только откат:
    // об одном и том же («сколько сессий исчезнет из списка прежнего движка») панель говорит
    // в вопросе перед обновлением, в вопросе перед откатом и в строке после отката.

    /// <summary>Журнал: перед откатом — сколько сессий прежний сервер DSH не увидит, с числом.</summary>
    public static string EngineJournalRollbackHiddenFormat => Loc.T(nameof(EngineJournalRollbackHiddenFormat));

    /// <summary>Журнал: после отката — то же в прошедшем времени («не видит N из M»).</summary>
    public static string EngineJournalRollbackHiddenAfterFormat => Loc.T(nameof(EngineJournalRollbackHiddenAfterFormat));

    /// <summary>Журнал: прятать нечего — сервер увидит все сессии.</summary>
    public static string EngineJournalNothingHiddenFormat => Loc.T(nameof(EngineJournalNothingHiddenFormat));

    /// <summary>Журнал: сессий на диске нет вовсе — честный ноль, а не «не знаю».</summary>
    public static string EngineJournalNoSessions => Loc.T(nameof(EngineJournalNoSessions));

    /// <summary>Журнал: числа узнать не удалось (причина в скобках) — «не знаю» словами.</summary>
    public static string EngineJournalUnknownFormat => Loc.T(nameof(EngineJournalUnknownFormat));

    /// <summary>Журнал: перед обновлением — сколько сессий переедет в новый формат при открытии.</summary>
    public static string EngineJournalUpdateMigratesFormat => Loc.T(nameof(EngineJournalUpdateMigratesFormat));

    /// <summary>Журнал: перед обновлением — все сессии уже в новом формате.</summary>
    public static string EngineJournalUpdateNothingFormat => Loc.T(nameof(EngineJournalUpdateNothingFormat));

    /// <summary>Журнал: выбранная версия нового формата не читает — сколько сессий она не увидит.</summary>
    public static string EngineJournalTargetOldFormatFormat => Loc.T(nameof(EngineJournalTargetOldFormatFormat));

    /// <summary>Журнал: числа журнала прочитать не удалось (в журнал панели — с причиной).</summary>
    public static string EngineJournalUnavailableLog => Loc.T(nameof(EngineJournalUnavailableLog));

    /// <summary>Выжимка: заголовок поля с заметками про версии движка.</summary>
    /// <summary>Ссылка карточки движка: раскрыть или свернуть выжимку про версии.</summary>
    public static string EngineNotesShowAll => Loc.T(nameof(EngineNotesShowAll));

    public static string EngineNotesTitle => Loc.T(nameof(EngineNotesTitle));

    /// <summary>Выжимка: заметок нет — говорим это словами, а не пустым полем.</summary>
    public static string EngineNotesEmpty => Loc.T(nameof(EngineNotesEmpty));

    /// <summary>Выжимка: подпись «про версию {0}».</summary>
    public static string EngineNotesForFormat => Loc.T(nameof(EngineNotesForFormat));

    /// <summary>Выжимка: подпись «известные беды».</summary>
    public static string EngineNotesTroubles => Loc.T(nameof(EngineNotesTroubles));

    /// <summary>Ссылка на выпуски движка — тихой строкой, открывается только по щелчку человека.</summary>
    public static string EngineReleasesLink => Loc.T(nameof(EngineReleasesLink));

    /// <summary>Подсказка ссылки: что откроется и что панель сама никуда не ходит.</summary>
    public static string TipEngineReleasesLink => Loc.T(nameof(TipEngineReleasesLink));
    /// <summary>Обновление: неудачная попытка проверки — когда и чем кончилась.</summary>
    public static string UpdateAttemptFailedFormat => Loc.T(nameof(UpdateAttemptFailedFormat));

    /// <summary>Обновление: попытка упёрлась в лимит запросов — причина и когда попробуем снова.</summary>
    public static string UpdateAttemptRateLimitedFormat => Loc.T(nameof(UpdateAttemptRateLimitedFormat));

    /// <summary>Журнал: панель молчит из-за отступа после отказа по числу запросов — до какого времени.</summary>
    public static string UpdateAttemptWaitingLogFormat => Loc.T(nameof(UpdateAttemptWaitingLogFormat));

    /// <summary>Блок движка: кнопка отдельной двери для непроверенной версии.</summary>
    public static string EngineUpdateFreshButton => Loc.T(nameof(EngineUpdateFreshButton));

    /// <summary>Блок движка: подтверждение перед постановкой непроверенной версии (с последствием для сессий).</summary>
    public static string EngineUpdateFreshWarningFormat => Loc.T(nameof(EngineUpdateFreshWarningFormat));

    /// <summary>Блок движка: обновление здесь недоступно (прогон проверки, изоляция, нет своей папки).</summary>
    public static string EngineUpdateUnavailable => Loc.T(nameof(EngineUpdateUnavailable));

    /// <summary>Журнал: свежую версию из реестра узнать не удалось.</summary>
    public static string EngineUpdateFreshUnavailableLog => Loc.T(nameof(EngineUpdateFreshUnavailableLog));

    /// <summary>
    /// Журнал: СВЕЖАЯ строка — не версия (F-1b). Кнопки непроверенной версии нет, и причина
    /// названа словами: молчать значило бы оставить человека без кнопки и без объяснения.
    /// </summary>
    public static string EngineUpdateFreshUnreadableLogFormat => Loc.T(nameof(EngineUpdateFreshUnreadableLogFormat));

    /// <summary>Журнал: СТОЯЩАЯ строка — не версия (F-1b). Та же причина, другая сторона сравнения.</summary>
    public static string EngineUpdateInstalledUnreadableLogFormat => Loc.T(nameof(EngineUpdateInstalledUnreadableLogFormat));

    /// <summary>Вопрос перед обновлением: панель спрашивает ВСЕГДА (решение владельца 10.10.2026).</summary>
    public static string EngineUpdateAskFormat => Loc.T(nameof(EngineUpdateAskFormat));

    /// <summary>Заголовок вопроса перед обновлением движка.</summary>
    public static string EngineUpdateAskTitle => Loc.T(nameof(EngineUpdateAskTitle));

    /// <summary>Кнопка вопроса: да, обновляемся.</summary>
    public static string EngineUpdateAskYes => Loc.T(nameof(EngineUpdateAskYes));

    /// <summary>Кнопка вопроса: нет, не сейчас.</summary>
    public static string EngineUpdateAskNo => Loc.T(nameof(EngineUpdateAskNo));

    /// <summary>Строка состояния после отказа человека: обновление отменено, всё осталось как было.</summary>
    public static string EngineUpdateAskCancelled => Loc.T(nameof(EngineUpdateAskCancelled));

    /// <summary>Подсказка кнопки «да»: что произойдёт по нажатию.</summary>
    public static string TipEngineUpdateAskYes => Loc.T(nameof(TipEngineUpdateAskYes));

    /// <summary>Подсказка кнопки «нет»: что произойдёт по нажатию.</summary>
    public static string TipEngineUpdateAskNo => Loc.T(nameof(TipEngineUpdateAskNo));

    /// <summary>Строка состояния, пока обновление идёт: это минуты, а не мгновение.</summary>
    public static string EngineUpdateWorking => Loc.T(nameof(EngineUpdateWorking));

    /// <summary>Журнал: какой системный Node нашёлся перед обновлением движка.</summary>
    public static string EngineUpdateNodeCheckLogFormat => Loc.T(nameof(EngineUpdateNodeCheckLogFormat));

    /// <summary>Журнал: гасить чужой сервер панель не станет — обновление останавливается.</summary>
    public static string EngineUpdateStopForeignLog => Loc.T(nameof(EngineUpdateStopForeignLog));

    /// <summary>Журнал: движка поставленной версии нет на месте — проверять нечего.</summary>
    public static string EngineUpdateProbeNoEngineLogFormat => Loc.T(nameof(EngineUpdateProbeNoEngineLogFormat));

    /// <summary>Журнал: Node не нашёлся вовсе — живую пробу поднять нечем.</summary>
    public static string EngineUpdateProbeNoNode => Loc.T(nameof(EngineUpdateProbeNoNode));

    /// <summary>Журнал: свой сервер поднят заново на новой версии — панель работает как работала.</summary>
    public static string EngineUpdateEngineStartedAgain => Loc.T(nameof(EngineUpdateEngineStartedAgain));

    /// <summary>Журнал: движок поставлен и проверен, но поднять его заново не удалось.</summary>
    public static string EngineUpdateEngineStartFailed => Loc.T(nameof(EngineUpdateEngineStartFailed));

    /// <summary>Журнал: обновление не началось — прежний движок поднят заново, панель работает как работала.</summary>
    public static string EngineUpdateEngineRestoredLog => Loc.T(nameof(EngineUpdateEngineRestoredLog));

    /// <summary>Заголовок шарика: для движка есть проверенная версия поновее.</summary>
    public static string NotifyEngineUpdateTitle => Loc.T(nameof(NotifyEngineUpdateTitle));

    /// <summary>Слова шарика: какая версия нашлась и где её ставить.</summary>
    public static string EngineUpdateNoticeFormat => Loc.T(nameof(EngineUpdateNoticeFormat));
    /// <summary>Заголовок сообщения о гашении сервера.</summary>
    public static string NotifyServerStopTitle => Loc.T(nameof(NotifyServerStopTitle));

    /// <summary>
    /// ШАРИК «СВОЙ СЕРВЕР УПАЛ САМ» (DEF-052/053, решение владельца 22.10.2026). Заголовок называет
    /// то, чем падение отличается от остановки панелью — слово «сам» (в журнале то же:
    /// `SrvEngineExitItselfLogFormat` = «завершился САМ»). Слова журнала и шарика — одни и те же:
    /// человек видит одно событие в двух местах и не должен решать, об одном ли речь.
    /// ⚠️ **Кнопки подъёма нет и не будет, авто-подъём запрещён владельцем**: поэтому тело говорит
    /// «не поднимает» прямо, а не намекает.
    /// </summary>
    public static string NotifyServerCrashedTitle => Loc.T(nameof(NotifyServerCrashedTitle));

    /// <summary>
    /// Тело того же шарика: код выхода, время и честное «панель не поднимает» (`{0}` — код или
    /// «нет кода», `{1}` — время). Обещания перезапуска здесь нет намеренно: его не будет.
    /// </summary>
    public static string NotifyServerCrashedFormat => Loc.T(nameof(NotifyServerCrashedFormat));

    /// <summary>
    /// ШАРИК «ОБНОВЛЕНИЕ СКАЧИВАЕТСЯ» (u2, решение капитана): ОДИН шарик на попытку, без чисел
    /// и процентов — ход виден в разделе «Обновление». Заголовок называет, что идёт.
    /// </summary>
    public static string NotifyUpdatePreparingTitle => Loc.T(nameof(NotifyUpdatePreparingTitle));

    /// <summary>Тело того же шарика: что панель делает и где смотреть ход. Без процентов — нарочно.</summary>
    public static string NotifyUpdatePreparingText => Loc.T(nameof(NotifyUpdatePreparingText));

    /// <summary>Журнал: запись «что стоит сейчас» не удалась.</summary>
    public static string EngineInstallRecordFailedFormat => Loc.T(nameof(EngineInstallRecordFailedFormat));

    /// <summary>Установка: npm молчал — так и говорим, а не показываем пустоту.</summary>
    public static string EngineInstallOutputSilent => Loc.T(nameof(EngineInstallOutputSilent));

    /// <summary>Журнал: ставлю движок такой-то версии в такую-то папку.</summary>
    public static string EngineInstallStartedFormat => Loc.T(nameof(EngineInstallStartedFormat));

    /// <summary>Журнал: движок поставлен, сверка с проверенным набором — числами.</summary>
    public static string EngineInstallDoneFormat => Loc.T(nameof(EngineInstallDoneFormat));

    /// <summary>Сверка: числа — нет пакетов, других версий, лишних, не нужных этой машине.</summary>
    public static string EngineTreeNumbersFormat => Loc.T(nameof(EngineTreeNumbersFormat));

    /// <summary>Сверка: пакета из замка в дереве нет.</summary>
    public static string EngineTreeProblemMissingFormat => Loc.T(nameof(EngineTreeProblemMissingFormat));

    /// <summary>Сверка: у пакета другая версия.</summary>
    public static string EngineTreeProblemVersionFormat => Loc.T(nameof(EngineTreeProblemVersionFormat));

    /// <summary>Сверка: в дереве есть пакет, которого в замке нет.</summary>
    public static string EngineTreeProblemExtraFormat => Loc.T(nameof(EngineTreeProblemExtraFormat));

    /// <summary>Сверка: сколько расхождений осталось за названными поимённо.</summary>
    public static string EngineTreeProblemsMoreFormat => Loc.T(nameof(EngineTreeProblemsMoreFormat));

    /// <summary>Журнал: согласие на найденный сервер запомнено — спрашивать больше не будем.</summary>
    public static string AdoptedConsentSavedLogFormat => Loc.T(nameof(AdoptedConsentSavedLogFormat));

    /// <summary>Журнал: согласие забыто (кнопка «Отвязаться»). Порт не называется: сервер жив.</summary>
    public static string AdoptedConsentForgottenLog => Loc.T(nameof(AdoptedConsentForgottenLog));

    /// <summary>Журнал: согласие было запомнено раньше — панель взяла сервер сама, не спрашивая.</summary>
    public static string AdoptedConsentRestoredLogFormat => Loc.T(nameof(AdoptedConsentRestoredLogFormat));

    /// <summary>Кнопка «Отвязаться»: перестать управлять найденным сервером, не гася его.</summary>
    public static string DetachButton => Loc.T(nameof(DetachButton));

    // --- подтверждение остановки встроенного сервера ------------------------

    /// <summary>Заголовок окна подтверждения.</summary>
    public static string ConfirmStopTitle => Loc.T(nameof(ConfirmStopTitle));

    /// <summary>
    /// Текст подтверждения. Он называет порт, процесс и прямо говорит, что может оборваться:
    /// подтверждение спрашивается КАЖДЫЙ раз (решение владельца 24.09.2026).
    /// </summary>
    public static string ConfirmStopFormat => Loc.T(nameof(ConfirmStopFormat));

    /// <summary>Кнопка, которая действительно гасит. Слово на ней — про действие, а не про «ОК».</summary>
    public static string ConfirmStopYes => Loc.T(nameof(ConfirmStopYes));

    /// <summary>Кнопка отказа. Не «Нет», а «Отмена»: человек должен видеть, что ничего не произошло.</summary>
    public static string ConfirmStopNo => Loc.T(nameof(ConfirmStopNo));

    /// <summary>
    /// Состояние на время запуска: «Сервер запускается…» — БЕЗ обещания первого запуска.
    ///
    /// **От какого случая (слово владельца 18.10.2026).** Здесь стояло «первый запуск достраивает
    /// профиль, это до минуты» — и это была неправда на каждом обычном подъёме: профиль панель
    /// не пересоздаёт. Обещание осталось, но переехало в
    /// <see cref="ServerStartingFirstRun"/> и говорится только тогда, когда оно верно —
    /// признак считает <see cref="Server.EngineFirstRun.Looks"/>.
    /// </summary>
    public static string ServerStarting => Loc.T(nameof(ServerStarting));

    /// <summary>Состояние на время ПЕРВОГО запуска: профиля движка ещё нет, ждать до минуты.</summary>
    public static string ServerStartingFirstRun => Loc.T(nameof(ServerStartingFirstRun));

    /// <summary>Состояние на время остановки.</summary>
    public static string ServerStopping => Loc.T(nameof(ServerStopping));

    /// <summary>Состояние на время встраивания в найденный сервер.</summary>
    public static string ServerAdopting => Loc.T(nameof(ServerAdopting));

    /// <summary>Состояние на время отвязки от найденного сервера.</summary>
    public static string ServerDetaching => Loc.T(nameof(ServerDetaching));

    // --- автозапуск ---------------------------------------------------------

    /// <summary>Подпись галочки автозапуска.</summary>
    public static string AutostartCheck => Loc.T(nameof(AutostartCheck));

    /// <summary>Записи автозапуска нет.</summary>
    public static string AutostartOff => Loc.T(nameof(AutostartOff));

    /// <summary>Запись ведёт на эту копию.</summary>
    public static string AutostartSelfFormat => Loc.T(nameof(AutostartSelfFormat));

    /// <summary>Запись есть, но файла по её пути нет. Панель переведёт её на себя при старте.</summary>
    public static string AutostartMissingFormat => Loc.T(nameof(AutostartMissingFormat));

    /// <summary>Запись ведёт на другую живую копию панели 2.0 — её панель не трогает.</summary>
    public static string AutostartOtherFormat => Loc.T(nameof(AutostartOtherFormat));

    /// <summary>Реестр не читается: состояние неизвестно, панель не трогает ничего.</summary>
    public static string AutostartUnknown => Loc.T(nameof(AutostartUnknown));

    /// <summary>Окно открыто без автозапуска (так его снимает --shot и так его видят тесты).</summary>
    public static string AutostartUnbound => Loc.T(nameof(AutostartUnbound));

    /// <summary>Дописано к состоянию, когда прогон проверки читает запись, но менять её не имеет права.</summary>
    public static string AutostartLockedSuffix => Loc.T(nameof(AutostartLockedSuffix));

    /// <summary>Изменить автозапуск не удалось — так и говорим, а не «включено».</summary>
    public static string AutostartFailed => Loc.T(nameof(AutostartFailed));

    /// <summary>Строка журнала: автозапуск включён.</summary>
    public static string AutostartOnLog => Loc.T(nameof(AutostartOnLog));

    /// <summary>Строка журнала: автозапуск выключен.</summary>
    public static string AutostartOffLog => Loc.T(nameof(AutostartOffLog));

    /// <summary>Строка журнала: изменить запись не удалось (с путём хранилища).</summary>
    public static string AutostartFailedLogFormat => Loc.T(nameof(AutostartFailedLogFormat));

    /// <summary>Строка журнала: прогон проверки машинную запись не меняет.</summary>
    public static string AutostartLockedLogFormat => Loc.T(nameof(AutostartLockedLogFormat));

    /// <summary>Строка журнала: стартовая сверка перевела запись на эту копию.</summary>
    public static string AutostartRepairedLogFormat => Loc.T(nameof(AutostartRepairedLogFormat));

    /// <summary>Строка журнала: сверка при старте менять ничего не стала.</summary>
    public static string AutostartKeptLogFormat => Loc.T(nameof(AutostartKeptLogFormat));

    /// <summary>Короткое описание состояния — для журнала, а не для окна.</summary>
    public static string AutostartWhereOffLog => Loc.T(nameof(AutostartWhereOffLog));

    public static string AutostartWhereSelfLog => Loc.T(nameof(AutostartWhereSelfLog));

    public static string AutostartWhereMissingLogFormat => Loc.T(nameof(AutostartWhereMissingLogFormat));

    public static string AutostartWhereOtherLogFormat => Loc.T(nameof(AutostartWhereOtherLogFormat));

    public static string AutostartWhereUnknownLog => Loc.T(nameof(AutostartWhereUnknownLog));

    // --- настройки ----------------------------------------------------------

    /// <summary>Заголовок окна настроек.</summary>
    public static string SettingsTitle => Loc.T(nameof(SettingsTitle));

    /// <summary>Раздел «Общее».</summary>
    public static string SettingsGeneral => Loc.T(nameof(SettingsGeneral));

    /// <summary>Раздел «Сервер».</summary>
    public static string SettingsServerSection => Loc.T(nameof(SettingsServerSection));

    /// <summary>Пункт меню значка и кнопка в окне панели.</summary>
    public static string SettingsMenuText => Loc.T(nameof(SettingsMenuText));

    /// <summary>Строка журнала: окно настроек открыто.</summary>
    public static string SettingsOpenedLog => Loc.T(nameof(SettingsOpenedLog));

    /// <summary>Строка журнала: окно настроек уже было открыто — вывели его на передний план.</summary>
    public static string SettingsRaisedLog => Loc.T(nameof(SettingsRaisedLog));

    /// <summary>Подпись поля рабочей папки.</summary>
    public static string SettingsWorkDirLabel => Loc.T(nameof(SettingsWorkDirLabel));

    /// <summary>Подсказка внутри поля, когда оно пустое.</summary>
    public static string SettingsWorkDirPlaceholder => Loc.T(nameof(SettingsWorkDirPlaceholder));

    /// <summary>Откуда взято предложение рабочей папки.</summary>
    public static string WorkDirSourcePreviousPanel => Loc.T(nameof(WorkDirSourcePreviousPanel));

    /// <summary>Рабочая папка не задана: сервер поднимается из папки панели.</summary>

    /// <summary>Рабочая папка задана человеком.</summary>

    /// <summary>Предложение рабочей папки, которую человек уже использует.</summary>
    public static string SettingsSuggestFormat => Loc.T(nameof(SettingsSuggestFormat));

    public static string SettingsSuggestButton => Loc.T(nameof(SettingsSuggestButton));

    /// <summary>Подпись списка тем.</summary>
    public static string SettingsThemeLabel => Loc.T(nameof(SettingsThemeLabel));

    public static string SettingsThemeSystem => Loc.T(nameof(SettingsThemeSystem));

    public static string SettingsThemeLight => Loc.T(nameof(SettingsThemeLight));

    public static string SettingsThemeDark => Loc.T(nameof(SettingsThemeDark));

    public static string SettingsCheckEnvironment => Loc.T(nameof(SettingsCheckEnvironment));

    public static string SettingsSave => Loc.T(nameof(SettingsSave));

    public static string SettingsSaved => Loc.T(nameof(SettingsSaved));

    public static string SettingsSaveFailed => Loc.T(nameof(SettingsSaveFailed));

    /// <summary>Почему настройки показаны умолчаниями.</summary>
    public static string SettingsReadOnlyNote => Loc.T(nameof(SettingsReadOnlyNote));

    /// <summary>Заголовок вопроса о несохранённой правке (жалоба владельца, п. 16 `DESIGN.md`).</summary>
    public static string SettingsUnsavedTitle => Loc.T(nameof(SettingsUnsavedTitle));

    /// <summary>Сам вопрос: параметры изменены — сохранить их перед закрытием?</summary>
    public static string SettingsUnsavedQuestion => Loc.T(nameof(SettingsUnsavedQuestion));

    /// <summary>Кнопка «выйти без сохранения»: правка пропадёт, и человек сказал это сам.</summary>
    public static string SettingsUnsavedDiscard => Loc.T(nameof(SettingsUnsavedDiscard));

    /// <summary>Кнопка «Отмена»: окно остаётся открытым. Отдельная строка от гашения сервера —
    /// там «Отмена» значит «не гасить», и связывать эти два решения ключом нельзя.</summary>
    public static string SettingsUnsavedCancel => Loc.T(nameof(SettingsUnsavedCancel));

    /// <summary>Строка журнала перед причиной, по которой настройки не разобрались.</summary>
    public static string SettingsLoadLog => Loc.T(nameof(SettingsLoadLog));

    /// <summary>Строка журнала: прогон проверки настройки не меняет.</summary>
    public static string SettingsLockedLog => Loc.T(nameof(SettingsLockedLog));

    /// <summary>Строка журнала: сохранить не удалось (с путём хранилища).</summary>
    public static string SettingsSaveFailedLog => Loc.T(nameof(SettingsSaveFailedLog));

    /// <summary>Строка журнала: настройки сохранены.</summary>
    public static string SettingsSavedLogFormat => Loc.T(nameof(SettingsSavedLogFormat));

    /// <summary>
    /// Строка журнала: настройки УЖЕ сохранены, а тему применить не удалось (причина — двумя
    /// подстановками). Отдельная строка, а не молчание и не «не сохранилось»: файл к этому
    /// мгновению записан, и объявить запись неудачной значило бы соврать — ровно это и вышло
    /// у владельца 26.09.2026 в 23:10:12, когда встраивание шло в фоновой нитке.
    /// </summary>
    public static string SettingsThemeFailedLogFormat => Loc.T(nameof(SettingsThemeFailedLogFormat));

    /// <summary>Короткое обещание: когда применится рабочая папка.</summary>
    public static string SettingsWorkDirAppliesNextStart => Loc.T(nameof(SettingsWorkDirAppliesNextStart));

    /// <summary>Подпись поля порта.</summary>
    public static string SettingsPortLabel => Loc.T(nameof(SettingsPortLabel));

    /// <summary>
    /// КОРОТКАЯ подсказка ПОД полем порта — одна фраза без точки (норма GOV.UK: «Keep hint text
    /// to a single short sentence, without any full stops»; `40-forms.md` §3 и §11(б) п. 3).
    ///
    /// ⚠️ До 12.10.2026 здесь стояли ТРИ предложения с тремя точками, и читалка читала их целиком
    /// при каждом входе в поле. Числа и обещания никуда не делись — они переехали в
    /// <see cref="SettingsPortExplain"/> НАД полем.
    /// </summary>
    public static string SettingsPortHint => Loc.T(nameof(SettingsPortHint));

    /// <summary>
    /// Пояснение к порту НАД полем — обычным текстом, а не подсказкой: длинное место подсказки —
    /// над полем, короткое — под ним (`40-forms.md` §3, §11(б) п. 3). Здесь прямо сказано и про
    /// умолчание, и про то, что панель не съезжает на другой порт молча: обещать «порт найдётся
    /// сам» нельзя.
    /// </summary>
    public static string SettingsPortExplain => Loc.T(nameof(SettingsPortExplain));

    /// <summary>
    /// Человек набрал порт, который панель занять не может. Говорим это СРАЗУ и называем,
    /// что будет вместо него: узнать о подмене после сохранения — значит искать сервер не там.
    /// </summary>
    public static string SettingsPortForbiddenFormat => Loc.T(nameof(SettingsPortForbiddenFormat));

    // --- что панель видит вокруг -------------------------------------------
    //
    // ⚠️ ЧЕТЫРЁХ СТРОК ЗДЕСЬ БОЛЬШЕ НЕТ (14.10.2026): «сервер: не запущен», «сервер: работает
    // на порту {0}, поднят панелью/не панелью» и «сервер: порт {0} занят другой программой» были
    // фразами СТРОКИ ОТЧЁТА о порте. Отчёт теперь показывает номер порта сам, а рядом — короткое
    // «свободен / занят своим сервером» (`EnvPort*`), поэтому целые фразы стали мёртвыми, и это
    // названо проверкой `SourceStringsTests.Каждая_строка_панели_где_то_используется`.

    /// <summary>Панель встроилась в найденный сервер — это отдельное состояние, не «поднят не панелью».</summary>
    public static string ServerAdoptedFormat => Loc.T(nameof(ServerAdoptedFormat));

    // --- длительность словами (ОБЩИЕ строки панели) -------------------------
    //
    // ⚠️ Эти строки — НЕ «пиковые», хотя и родились вместе с окнами пика: это слова о
    // ДЛИТЕЛЬНОСТИ, и говорит их вся панель. Второго набора таких же слов быть не должно —
    // два одинаковых текста начинают жить своей жизнью и однажды расходятся (переводчик поймал
    // ровно это 26.09.2026: у часов автокопии завелись дословные двойники этих трёх строк).
    // Поэтому имя у них общее — <c>Span…</c>, без «пика»: пики такие же потребители, как расписание.

    /// <summary>Меньше минуты — «меньше минуты»: ноль минут звучал бы как ошибка счёта.</summary>
    public static string SpanLessMinute => Loc.T(nameof(SpanLessMinute));

    /// <summary>Длительность: только минуты — «40 мин».</summary>
    public static string SpanMinutesFormat => Loc.T(nameof(SpanMinutesFormat));

    /// <summary>Длительность: ровное число часов — «25 ч».</summary>
    public static string SpanHoursFormat => Loc.T(nameof(SpanHoursFormat));

    /// <summary>Длительность: часы и минуты — «3 ч 5 мин».</summary>
    public static string SpanHoursMinutesFormat => Loc.T(nameof(SpanHoursMinutesFormat));

    // --- окна пика ----------------------------------------------------------

    /// <summary>Сейчас полная цена.</summary>
    public static string PeakInPeak => Loc.T(nameof(PeakInPeak));

    /// <summary>Сейчас вдвое дешевле.</summary>
    public static string PeakOffPeak => Loc.T(nameof(PeakOffPeak));

    /// <summary>Когда начнётся пик: «Пик начнётся через 2 ч 15 мин (13:00)».</summary>
    public static string PeakNextStartFormat => Loc.T(nameof(PeakNextStartFormat));

    /// <summary>Когда пик кончится.</summary>
    public static string PeakNextEndFormat => Loc.T(nameof(PeakNextEndFormat));

    /// <summary>Строка расписания с источником и датой проверки.</summary>
    public static string PeakScheduleSourceFormat => Loc.T(nameof(PeakScheduleSourceFormat));

    /// <summary>
    /// Заголовок таблицы окон по дням недели. Подставляется название часового пояса: окна
    /// в профиле агента лежат в UTC, а человек читает их по своим часам — и без пояса
    /// «04:00» читалось бы как «на твоих часах».
    /// </summary>
    public static string PeakTableHeadingFormat => Loc.T(nameof(PeakTableHeadingFormat));

    /// <summary>День, в котором окон пика нет вовсе: цена вне пика держится круглые сутки.</summary>
    public static string PeakTableOffPeakAllDay => Loc.T(nameof(PeakTableOffPeakAllDay));

    public static string PeakDaysDaily => Loc.T(nameof(PeakDaysDaily));

    public static string PeakDaysWorkWeek => Loc.T(nameof(PeakDaysWorkWeek));

    public static string PeakDaysWeekend => Loc.T(nameof(PeakDaysWeekend));

    /// <summary>
    /// ПОДПИСЬ СТРОКИ ПЛИТКИ «ПИКИ»: «Пик: {0}» (t24, круг 13; слово владельца 23.11/28.11.2026,
    /// макет `main-works`). Подстановка — день (`PeakDaysWorkWeek`/`PeakDaysWeekend`), а не
    /// подпись целиком: слово одно, день меняется.
    /// </summary>
    public static string PeakRowFormat => Loc.T(nameof(PeakRowFormat));

    public static string PeakDaySunday => Loc.T(nameof(PeakDaySunday));
    public static string PeakDayMonday => Loc.T(nameof(PeakDayMonday));
    public static string PeakDayTuesday => Loc.T(nameof(PeakDayTuesday));
    public static string PeakDayWednesday => Loc.T(nameof(PeakDayWednesday));
    public static string PeakDayThursday => Loc.T(nameof(PeakDayThursday));
    public static string PeakDayFriday => Loc.T(nameof(PeakDayFriday));
    public static string PeakDaySaturday => Loc.T(nameof(PeakDaySaturday));

    /// <summary>
    /// СЕГОДНЯШНИЙ ДЕНЬ В ТАБЛИЦЕ ПИКОВ: «чт · сегодня» (DEF-049, WCAG 1.4.1 «Use of Color»).
    /// День недели остаётся, «сегодня» — ДОБАВКА, а не замена: цвет строки остаётся один и не
    /// может быть единственным носителем смысла. Формат ставит таблица, литерала слова в коде нет.
    /// </summary>
    public static string PeakDayTodayFormat => Loc.T(nameof(PeakDayTodayFormat));

    // --- баланс -------------------------------------------------------------

    public static string BalanceTitle => Loc.T(nameof(BalanceTitle));

    /// <summary>Баланс ещё не спрашивали.</summary>
    public static string BalanceNotRequested => Loc.T(nameof(BalanceNotRequested));

    /// <summary>Ключа нет в файле ключей: имя ключа и путь (путь маскированный).</summary>
    public static string BalanceNoKeyFormat => Loc.T(nameof(BalanceNoKeyFormat));

    /// <summary>
    /// Запрос баланса не удался, и это НЕ про ключ: причину называет строка подробностей
    /// («Баланс не получен: HTTP 500 …»). Отдельно от «ещё не запрашивали» — это разные состояния.
    /// </summary>
    public static string BalanceFailed => Loc.T(nameof(BalanceFailed));

    /// <summary>Запрос не удался.</summary>
    public static string BalanceFailedFormat => Loc.T(nameof(BalanceFailedFormat));

    /// <summary>
    /// Ответ есть, но счёт недоступен: у DeepSeek это <c>is_available: false</c> — ИСЧЕРПАННЫЕ
    /// ДЕНЬГИ, а не отвергнутый ключ (находка владельца 30.09.2026: на счёте −0.01 панель
    /// показывала «ключ не принят»). Сумма приходит подстановкой — человек должен видеть цифру.
    /// </summary>
    public static string BalanceUnavailableFormat => Loc.T(nameof(BalanceUnavailableFormat));

    /// <summary>Ответ есть, но суммы в нём нет: счёт недоступен, а назвать число нечем.</summary>
    public static string BalanceUnavailable => Loc.T(nameof(BalanceUnavailable));

    /// <summary>
    /// КОРОТКОЕ «Счёт недоступен» — для строки баланса, когда сервер ОТВЕРГ ключ модели.
    ///
    /// **Зачем отдельная строка** (t45, слово владельца R4: «„ключ не принят“ — красный шарик +
    /// короткое „Счёт недоступен“»). Готовая <see cref="BalanceKeyRejected"/> — это ИНСТРУКЦИЯ
    /// на две фразы («…впишите его там, панель его не хранит»), и в крупной строке она читалась бы
    /// как абзац. Инструкция не потеряна: она осталась подсказкой и подробностью.
    /// </summary>
    public static string BalanceUnavailableShort => Loc.T(nameof(BalanceUnavailableShort));

    /// <summary>
    /// ЖЁЛТАЯ ПОМЕТКА «ниже порога» — числом и кодом валюты как отдал сервер (R4–R6).
    /// Тон пометки — внимание (#A87A08/#FDF3DC по камере `t39-fix-broken.png`), не авария:
    /// сумма есть, просто её мало.
    /// </summary>
    public static string BalanceBelowThresholdFormat => Loc.T(nameof(BalanceBelowThresholdFormat));

    /// <summary>Строка хода «Обновить баланс»: операция идёт, и это ВИДНО, а не «кнопка погасла молча».</summary>
    public static string BalanceRefreshRunning => Loc.T(nameof(BalanceRefreshRunning));
    /// <summary>Сервер ОТВЕРГ ключ (401/403) — это про ключ, а не про деньги.</summary>
    public static string BalanceKeyRejected => Loc.T(nameof(BalanceKeyRejected));

    /// <summary>В ответе не оказалось ни одной суммы.</summary>
    public static string BalanceNoData => Loc.T(nameof(BalanceNoData));

    /// <summary>
    /// ИСТОЧНИК БАЛАНСА: цифра получена по аккаунту DeepSeek (основной путь — ROADMAP §«Баланс
    /// через аккаунт»). Мелкая подпись рядом с числом: человек видит, откуда цифра.
    ///
    /// Слова заведены словами волны 26.12.2026 (t2); показывает их код трека 2 (t16). До него
    /// член назван в `StagedForNextWindows` (SourceStringsTests).
    /// </summary>
    public static string BalanceSourceAccount => Loc.T(nameof(BalanceSourceAccount));

    /// <summary>ИСТОЧНИК БАЛАНСА: цифра получена по ключу модели из `.credentials.yaml` (запасной путь).</summary>
    public static string BalanceSourceKey => Loc.T(nameof(BalanceSourceKey));

    /// <summary>
    /// ПРИЧИНА, КОГДА ОБА ИСТОЧНИКА НЕДОСТУПНЫ: аккаунта нет или вход истёк — «войдите в
    /// аккаунт». Второй половины пары достаточно, чтобы человек знал, что сделать.
    /// </summary>
    public static string BalanceAccountSignedOut => Loc.T(nameof(BalanceAccountSignedOut));

    /// <summary>ПРИЧИНА, КОГДА ОБА ИСТОЧНИКА НЕДОСТУПНЫ: ключ модели не найден — «ключ не найден».</summary>
    public static string BalanceKeyNotFound => Loc.T(nameof(BalanceKeyNotFound));

    /// <summary>Когда баланс обновлён.</summary>
    public static string BalanceCheckedFormat => Loc.T(nameof(BalanceCheckedFormat));

    public static string BalanceRefreshButton => Loc.T(nameof(BalanceRefreshButton));

    /// <summary>
    /// Дверь «Изменить в настройках» рядом с балансом (t45, слово владельца R5: «маленькая кнопка
    /// с значком, чтобы было понятно, что ты откроешь окно более явно»).
    ///
    /// ⚠️ **Почему не готовая <see cref="BackupFolderSettingsButton"/></b>:** та говорит «СМЕНИТЬ
    /// в настройках» про папку копий. Здесь меняют ключ и порог, и «сменить» без имени
    /// было бы вторым именем для другого действия.
    /// <summary>Подсказка этой двери: куда именно она уведёт (раздел «Баланс»).</summary>
    public static string BalanceToppedUpFormat => Loc.T(nameof(BalanceToppedUpFormat));

    public static string BalanceGrantedFormat => Loc.T(nameof(BalanceGrantedFormat));

    /// <summary>
    /// ПОДПИСЬ ГРУППЫ ПОДРОБНОСТЕЙ ВАЛЮТОЙ (задача F-4, слово владельца 20.10.2026): «USD: пополнено …».
    /// Ставится у КАЖДОЙ группы и ВСЕГДА — и при одной валюте тоже, чтобы правило не зависело от их
    /// числа. Знак и порядок одинаковы во всех трёх языках: это не фраза, а подпись-разделитель.
    /// </summary>
    public static string BalanceCurrencyDetailsFormat => Loc.T(nameof(BalanceCurrencyDetailsFormat));

    /// <summary>Прогон проверки не читает ключ и не ходит в сеть.</summary>
    public static string BalanceLocked => Loc.T(nameof(BalanceLocked));


    /// <summary>
    /// Строка журнала: автоматическое сообщение НЕ показано, и вот причина (2.2.1). Подстановки:
    /// что показывали, тип исключения, текст исключения.
    /// </summary>
    public static string NotifyFailedLogFormat => Loc.T(nameof(NotifyFailedLogFormat));

    /// <summary>Строка журнала: автоматическое сообщение показано.</summary>
    public static string NotifyShownLogFormat => Loc.T(nameof(NotifyShownLogFormat));

    /// <summary>Причина отказа в журнале, когда показывать нечем: значок не построен.</summary>
    public static string NotifyNoTrayReason => Loc.T(nameof(NotifyNoTrayReason));

    /// <summary>Строка журнала: автоматическое сообщение подавлено изоляцией.</summary>
    public static string NotifySuppressedLogFormat => Loc.T(nameof(NotifySuppressedLogFormat));

    // --- блок «Сообщить о проблеме» (требование владельца 29.09.2026, DESIGN.md п. 38) ----

    /// <summary>Заголовок окна сообщения о проблеме.</summary>
    public static string IssueTitle => Loc.T(nameof(IssueTitle));

    /// <summary>Заголовок внутри окна.</summary>
    public static string IssueHeading => Loc.T(nameof(IssueHeading));

    /// <summary>Подзаголовок: что делает это окно и чего оно не делает.</summary>
    public static string IssueSubtitle => Loc.T(nameof(IssueSubtitle));

    /// <summary>Подпись поля «что случилось».</summary>
    public static string IssueMessageLabel => Loc.T(nameof(IssueMessageLabel));

    /// <summary>Подсказка в пустом поле «что случилось».</summary>
    public static string IssueMessageWatermark => Loc.T(nameof(IssueMessageWatermark));

    /// <summary>Подпись над текстом, который уйдёт.</summary>
    public static string IssuePreviewLabel => Loc.T(nameof(IssuePreviewLabel));

    /// <summary>
    /// Окно отчёта: чего панель НЕ знает и просит дописать словами (t19, макет `welcome/04-issue.html`).
    /// Имени агента в журнале нет — об этом честно говорит само окно, а не догадка человека.
    /// </summary>
    public static string IssueMissingNote => Loc.T(nameof(IssueMissingNote));

    /// <summary>
    /// Окно отчёта: тихий список того, ЧТО ПАНЕЛЬ ПРИЛОЖИТ САМА (t19, аудит `LOGGING-AUDIT.md` §7.6).
    /// Обещание поштучное: человек видит, из чего состоит отчёт, до того как нажмёт.
    /// </summary>
    public static string IssueComposePanel => Loc.T(nameof(IssueComposePanel));

    /// <summary>Окно отчёта: единственное, что пишет человек — свои слова о случившемся.</summary>
    public static string IssueComposeMe => Loc.T(nameof(IssueComposeMe));

    /// <summary>Кнопка: открыть страницу нового сообщения в браузере.</summary>
    public static string IssueOpenButton => Loc.T(nameof(IssueOpenButton));

    /// <summary>Кнопка: скопировать текст в буфер.</summary>
    public static string IssueCopyButton => Loc.T(nameof(IssueCopyButton));

    /// <summary>Кнопка: сохранить текст в файл.</summary>
    public static string IssueSaveButton => Loc.T(nameof(IssueSaveButton));

    /// <summary>Кнопка: закрыть окно.</summary>
    public static string IssueCloseButton => Loc.T(nameof(IssueCloseButton));

    /// <summary>Строка состояния: текст скопирован.</summary>
    public static string IssueCopied => Loc.T(nameof(IssueCopied));

    /// <summary>Строка состояния: буфера обмена нет.</summary>
    public static string IssueClipboardUnavailable => Loc.T(nameof(IssueClipboardUnavailable));

    /// <summary>Заголовок окна выбора файла для сохранения отчёта.</summary>
    public static string IssueSaveTitle => Loc.T(nameof(IssueSaveTitle));

    /// <summary>Название типа файла в окне сохранения.</summary>
    public static string IssueSaveFileType => Loc.T(nameof(IssueSaveFileType));

    /// <summary>Строка состояния: отчёт сохранён (подставляется имя файла).</summary>
    public static string IssueSavedFormat => Loc.T(nameof(IssueSavedFormat));

    /// <summary>Отчёт: журнал пуст или недоступен — слова вместо пустого блока.</summary>
    public static string IssueNoLog => Loc.T(nameof(IssueNoLog));

    /// <summary>Слова о том, что журнал сокращён: в ссылку GitHub помещаются не все строки.</summary>
    public static string IssueLogTrimmedFormat => Loc.T(nameof(IssueLogTrimmedFormat));

    /// <summary>Слова о том, что сокращён СВОЙ текст человека — он длиннее, чем влезает в ссылку.</summary>
    public static string IssueMessageTrimmed => Loc.T(nameof(IssueMessageTrimmed));

    /// <summary>
    /// Строка окна истории: панель ещё НИ РАЗУ не читала цены (первой цены нет вовсе).
    /// Это другое состояние, чем «первая цена есть, а изменений не было»: там человек видит дату
    /// и цены, а здесь показывать нечего.
    /// </summary>
    public static string PricingHistoryNeverChecked => Loc.T(nameof(PricingHistoryNeverChecked));

    /// <summary>Как панель запущена: обычный запуск человеком.</summary>
    public static string EnvLaunchHuman => Loc.T(nameof(EnvLaunchHuman));

    /// <summary>Как панель запущена: прогон проверки (не изолированный).</summary>
    public static string EnvLaunchCheck => Loc.T(nameof(EnvLaunchCheck));

    /// <summary>Как панель запущена: изолированный прогон.</summary>
    public static string EnvLaunchIsolated => Loc.T(nameof(EnvLaunchIsolated));

    /// <summary>Строка журнала: окно «Сообщить о проблеме» открыто.</summary>
    public static string IssueOpenedLog => Loc.T(nameof(IssueOpenedLog));

    /// <summary>Строка журнала: окно уже было открыто — вывели на передний план.</summary>
    public static string IssueRaisedLog => Loc.T(nameof(IssueRaisedLog));

    /// <summary>Строка журнала: просьба открыть отчёт, а окна у панели нет.</summary>
    public static string PanelLogIssueUnavailable => Loc.T(nameof(PanelLogIssueUnavailable));

    /// <summary>Подпись двери в окне «О программе».</summary>
    public static string AboutIssueButton => Loc.T(nameof(AboutIssueButton));

    /// <summary>Заголовок блока о сообщении о проблеме в окне «О программе».</summary>
    public static string AboutIssueHeading => Loc.T(nameof(AboutIssueHeading));

    /// <summary>Пояснение к блоку: что произойдёт и чего не произойдёт.</summary>
    public static string AboutIssueNote => Loc.T(nameof(AboutIssueNote));
    /// <summary>Подсказка двери: что произойдёт по щелчку.</summary>
    public static string TipAboutIssueButton => Loc.T(nameof(TipAboutIssueButton));

    public static string TipIssueOpenButton => Loc.T(nameof(TipIssueOpenButton));
    public static string TipIssueCopyButton => Loc.T(nameof(TipIssueCopyButton));
    public static string TipIssueSaveButton => Loc.T(nameof(TipIssueSaveButton));
    public static string TipIssueCloseButton => Loc.T(nameof(TipIssueCloseButton));

    // --- ТЕЛО ОТЧЁТА О ПРОБЛЕМЕ: слова, которые уезжают наружу --------------------
    //
    // ⚠️ Здесь был ДЕФЕКТ, и назвал его владелец 29.09.2026: текст отчёта собирался русскими
    // литералами прямо в `Issue\IssueReport.cs`. Значит на английской и китайской панели отчёт
    // уезжал на GitHub по-русски — при том, что всё остальное окно было переведено. Поэтому
    // каждый заголовок, каждая подпись и каждая оговорка тела отчёта живут здесь, а не в коде:
    // разъехаться им больше нечем (сторожит `IssueReportTests.В_исходнике_отчёта_нет_русского_литерала`).

    /// <summary>Отчёт: заголовок раздела «что случилось» (печатается как заголовок Markdown).</summary>
    public static string IssueReportHeadingWhat => Loc.T(nameof(IssueReportHeadingWhat));

    /// <summary>Отчёт: заголовок раздела с версиями и состоянием панели.</summary>
    public static string IssueReportHeadingPanel => Loc.T(nameof(IssueReportHeadingPanel));

    /// <summary>Отчёт: заголовок раздела с хвостом журнала панели.</summary>
    public static string IssueReportHeadingLog => Loc.T(nameof(IssueReportHeadingLog));

    /// <summary>
    /// Отчёт: заголовок раздела «Сводка» (t19). Печатается вместе с числами — строкой
    /// «### Сводка: ошибок N, внимания M, строк K» — ровно как в макете `welcome/04-issue.html`.
    /// </summary>
    public static string IssueReportHeadingSummary => Loc.T(nameof(IssueReportHeadingSummary));

    /// <summary>
    /// Отчёт: числа сводки. Три подстановки — ошибки, внимание, строки в журнальном разделе.
    /// Считаются по тому же хвосту, который уйдёт: чисел, которых нет в отчёте, здесь быть не может.
    /// </summary>
    public static string IssueReportSummaryFormat => Loc.T(nameof(IssueReportSummaryFormat));

    /// <summary>Отчёт: подпись строки «версия панели».</summary>
    public static string IssueReportVersion => Loc.T(nameof(IssueReportVersion));

    /// <summary>Отчёт: подпись строки «движок DSH».</summary>
    public static string IssueReportEngine => Loc.T(nameof(IssueReportEngine));

    /// <summary>Отчёт: подпись строки «как панель запущена».</summary>
    public static string IssueReportLaunch => Loc.T(nameof(IssueReportLaunch));

    /// <summary>Отчёт: подпись строки «состояние сервера».</summary>
    public static string IssueReportServer => Loc.T(nameof(IssueReportServer));

    /// <summary>Отчёт: порт сервера в скобках после состояния (подстановка — номер порта).</summary>
    public static string IssueReportPortFormat => Loc.T(nameof(IssueReportPortFormat));

    /// <summary>Отчёт: «не удалось узнать» — ответ вместо пустого места, когда факта нет.</summary>
    public static string IssueReportUnknown => Loc.T(nameof(IssueReportUnknown));

    /// <summary>Отчёт: «неизвестна» — версия панели, которую прочитать не удалось.</summary>
    public static string IssueReportVersionUnknown => Loc.T(nameof(IssueReportVersionUnknown));

    /// <summary>Отчёт: чем заменяется пустое значение в строке отчёта.</summary>
    public static string IssueReportEmptyValue => Loc.T(nameof(IssueReportEmptyValue));

    /// <summary>
    /// Отчёт: слова о том, чего в нём НЕТ и почему. Печатается рядом с текстом — человеку,
    /// который решает, отправлять ли отчёт (требование владельца, `DESIGN.md` п. 38).
    /// </summary>
    public static string IssueReportOmittedNote => Loc.T(nameof(IssueReportOmittedNote));

    /// <summary>
    /// Отчёт: оговорка о ЯЗЫКЕ ЖУРНАЛА. Хвост журнала панель ведёт по-русски осознанно (для
    /// владельца) и не переводит, поэтому строка нужна НА КАЖДОМ языке: без неё человек на
    /// английском отчёте читает русские строки и считает, что панель сломала язык.
    ///
    /// ⚠️ Это ровно тот случай, который просил назвать владелец: русский текст журнала уезжает
    /// наружу вместе с отчётом, и молчать об этом в отчёте нельзя.
    /// </summary>
    public static string IssueReportLogRussianNote => Loc.T(nameof(IssueReportLogRussianNote));

    // --- шарик о запуске панели (требование владельца 29.09.2026) ----------

    /// <summary>Заголовок шарика «панель запущена».</summary>
    public static string NotifyPanelStartedTitle => Loc.T(nameof(NotifyPanelStartedTitle));

    /// <summary>
    /// Текст шарика «панель запущена»: что панель работает и где её искать.
    /// Ни версии, ни порта, ни пути, ни ссылки входа — в шарике о запуске нет ни одной
    /// подробности, которая не нужна, чтобы понять «панель жива, она в трее».
    /// </summary>
    public static string NotifyPanelStartedText => Loc.T(nameof(NotifyPanelStartedText));

    // --- ОКНО ПЕРВОГО ЗАПУСКА (A5, находка C1 N-01) ------------------------
    //
    // Слова — из таблицы `_team\c2\a5-slova.md` §2.1–§2.4 (три языка, смысл один). Своего здесь
    // не сочиняется: строка человека — не работа инженера.
    //
    // ⚠️ Ни одна строка не говорит «не установлен»: поиск сервера DSH пуст и когда пакет есть,
    // а Node нет (`Server\DshEngine.cs`), поэтому и слова — «не найден».

    /// <summary>Заголовок окна: «что нужно для работы», а не «добро пожаловать».</summary>
    public static string FirstRunTitle => Loc.T(nameof(FirstRunTitle));

    /// <summary>
    /// КОРОТКИЙ ЗАГОЛОВОК СОДЕРЖИМОГО — слово владельца 28.11.2026: «Что нужно для работы»,
    /// без «— DSH Panel». Заголовок ОКНА остаётся <see cref="FirstRunTitle"/>.
    /// </summary>
    public static string FirstRunHeading => Loc.T(nameof(FirstRunHeading));

    /// <summary>Первая строка тела: панель уже работает и живёт в трее, ниже — чего не хватает.</summary>
    public static string FirstRunIntro => Loc.T(nameof(FirstRunIntro));

    /// <summary>Заголовок строки 1: сервера DSH нет (не «не установлен» — панель не ставит диагноз).</summary>
    public static string FirstRunServerMissingEngineTitle => Loc.T(nameof(FirstRunServerMissingEngineTitle));

    /// <summary>Тело строки 1: что из этого следует для человека.</summary>
    public static string FirstRunServerMissingEngineBody => Loc.T(nameof(FirstRunServerMissingEngineBody));

    /// <summary>Подсказка строки 1: что произойдёт после установки (та же фраза годится и для Node).</summary>
    public static string FirstRunServerMissingEngineHint => Loc.T(nameof(FirstRunServerMissingEngineHint));

    /// <summary>Заголовок строки 1, когда сервер DSH есть, а подняться не смог.</summary>
    public static string FirstRunServerNotStartedTitle => Loc.T(nameof(FirstRunServerNotStartedTitle));

    /// <summary>Причина «сервер не поднялся» — фразой из закрытого списка, а не кодом.</summary>
    public static string FirstRunServerNotStartedReasonFormat => Loc.T(nameof(FirstRunServerNotStartedReasonFormat));

    /// <summary>Заголовок строки 2: ключа модели нет.</summary>
    public static string FirstRunKeyMissingTitle => Loc.T(nameof(FirstRunKeyMissingTitle));

    /// <summary>Тело строки 2: что без ключа не работает.</summary>
    public static string FirstRunKeyMissingBody => Loc.T(nameof(FirstRunKeyMissingBody));

    /// <summary>Подсказка строки 2: ключ задаётся в DSH, панель его не заводит и не хранит.</summary>
    public static string FirstRunKeyMissingHint => Loc.T(nameof(FirstRunKeyMissingHint));

    /// <summary>Заголовок строки 2, когда файл ключа есть, а прочитать не вышло.</summary>
    public static string FirstRunKeyUnreadableTitle => Loc.T(nameof(FirstRunKeyUnreadableTitle));

    /// <summary>Тело строки 2 в том же случае: причина и что сделать.</summary>
    public static string FirstRunKeyUnreadableBody => Loc.T(nameof(FirstRunKeyUnreadableBody));

    /// <summary>Дверь в раздел «Обновление» — кнопка называет то, что сделает.</summary>
    public static string FirstRunDoorUpdate => Loc.T(nameof(FirstRunDoorUpdate));

    /// <summary>Кнопка «Проверить снова».</summary>
    public static string FirstRunRecheckButton => Loc.T(nameof(FirstRunRecheckButton));

    /// <summary>Результат проверки: ничего не изменилось.</summary>
    public static string FirstRunRecheckSameLine => Loc.T(nameof(FirstRunRecheckSameLine));

    /// <summary>Результат проверки: всё на месте.</summary>
    public static string FirstRunRecheckOkLine => Loc.T(nameof(FirstRunRecheckOkLine));

    /// <summary>Правая (безопасная) кнопка окна.</summary>
    public static string FirstRunCloseButton => Loc.T(nameof(FirstRunCloseButton));

    /// <summary>Подсказка двери в раздел «Обновление».</summary>
    public static string TipFirstRunDoorUpdate => Loc.T(nameof(TipFirstRunDoorUpdate));

    /// <summary>Подсказка двери «Показать панель».</summary>
    public static string TipFirstRunDoorPanel => Loc.T(nameof(TipFirstRunDoorPanel));

    /// <summary>Подсказка «Проверить снова».</summary>
    public static string TipFirstRunRecheck => Loc.T(nameof(TipFirstRunRecheck));

    /// <summary>Подсказка «Закрыть».</summary>
    public static string TipFirstRunClose => Loc.T(nameof(TipFirstRunClose));

    /// <summary>Строка журнала: окно первого запуска показано, с чем (без путей и значений).</summary>
    public static string FirstRunShownLogFormat => Loc.T(nameof(FirstRunShownLogFormat));

    /// <summary>Причина «сервера нет»: порт панели занят другой программой.</summary>
    public static string FirstRunReasonPortBusy => Loc.T(nameof(FirstRunReasonPortBusy));

    /// <summary>Причина «сервера нет»: система не дала запустить программу.</summary>
    public static string FirstRunReasonStartRefused => Loc.T(nameof(FirstRunReasonStartRefused));

    /// <summary>Причина «сервера нет»: программа завершилась, не начав отвечать.</summary>
    public static string FirstRunReasonExitedSilent => Loc.T(nameof(FirstRunReasonExitedSilent));

    /// <summary>Причина «сервера нет»: подробности в окне панели (машинный текст в окно не идёт).</summary>
    public static string FirstRunReasonUnknown => Loc.T(nameof(FirstRunReasonUnknown));

    /// <summary>Что нужно до запуска: сеть и Node 20 или новее (свой Node панель скачает сама).</summary>
    public static string FirstRunNeedsNote => Loc.T(nameof(FirstRunNeedsNote));

    // --- сообщения о балансе и пике ----------------------------------------

    public static string NotifyLowBalanceTitle => Loc.T(nameof(NotifyLowBalanceTitle));

    /// <summary>Текст шарика о низком балансе: баланс, валюта и порог.</summary>
    public static string NotifyLowBalanceFormat => Loc.T(nameof(NotifyLowBalanceFormat));

    public static string NotifyPeakSoonTitle => Loc.T(nameof(NotifyPeakSoonTitle));

    /// <summary>Текст шарика о приближении пика: через сколько и во сколько.</summary>
    public static string NotifyPeakSoonFormat => Loc.T(nameof(NotifyPeakSoonFormat));

    // --- подсказка значка ---------------------------------------------------

    /// <summary>Подсказка значка: агент, баланс, тариф.</summary>
    public static string TrayToolTipFormat => Loc.T(nameof(TrayToolTipFormat));

    /// <summary>В подсказке значка баланса пока нет.</summary>
    public static string TrayToolTipNoBalance => Loc.T(nameof(TrayToolTipNoBalance));

    // --- раздел настроек «Баланс и тариф» ----------------------------------

    public static string SettingsBalanceSection => Loc.T(nameof(SettingsBalanceSection));

    public static string SettingsActiveAgentLabel => Loc.T(nameof(SettingsActiveAgentLabel));

    public static string SettingsActiveAgentNote => Loc.T(nameof(SettingsActiveAgentNote));



    public static string SettingsBalanceWarn => Loc.T(nameof(SettingsBalanceWarn));

    public static string SettingsBalanceThresholdLabel => Loc.T(nameof(SettingsBalanceThresholdLabel));



    /// <summary>

    /// <summary>
    /// РАЗДЕЛ «ОБНОВЛЕНИЕ» В НАСТРОЙКАХ (решение владельца 28.09.2026): «это будет просто
    /// нормальный пункт меню как и остальные во вкладке настройки, может быть просто „обновления“».
    /// </summary>
    public static string UpdateSectionTitle => Loc.T(nameof(UpdateSectionTitle));

    /// <summary>Подзаголовок раздела «Обновление»: что именно здесь видно и что можно сделать.</summary>
    public static string UpdateSectionSubtitle => Loc.T(nameof(UpdateSectionSubtitle));

    /// <summary>
    /// РАЗДЕЛ «ТЕЛЕФОН» В НАСТРОЙКАХ (этап F1.d). Решение владельца 10.10.2026: состояние телефона
    /// живёт строкой в меню значка и разделом здесь, а **главное окно не трогается**.
    /// </summary>
    public static string PhoneSectionTitle => Loc.T(nameof(PhoneSectionTitle));

    /// <summary>Подзаголовок раздела «Телефон»: что именно здесь видно и что можно сделать.</summary>
    public static string PhoneSectionSubtitle => Loc.T(nameof(PhoneSectionSubtitle));

    /// <summary>
    /// СЛОВА-ОГРАНИЧИТЕЛЬ ТЕЛЕФОНА (решение владельца 17.10.2026; формулировка 2.5.0 — t22/t23,
    /// 14.11.2026): «работает в своей сети: вход по коду и QR; список сессий, лента, вопросы,
    /// задачи, очередь; наружу не выходит, трафик по HTTP без шифрования».
    ///
    /// ⚠️ ОДНА строка на ДВА места — раздел «Телефон» в настройках И страницу телефона (вход по QR
    /// и страница вопроса): это одна и та же мысль, и разными словами в двух местах она разошлась бы.
    /// Чего нельзя терять при переводе (все пять фактов): (а) только своя сеть; (б) вход по коду
    /// и QR; (в) список сессий, лента, вопросы, задачи и очередь; (г) наружу не выходит;
    /// (д) трафик по HTTP без шифрования. Ослабить или усилить любое из них — соврать человеку.
    ///
    /// ⚠️ Прежняя редакция говорила «постановка задачи и управление агентами — в разработке»;
    /// после 2.5.0 это НЕПРАВДА (телефон эти задачи умеет), и слово снято вместе со строкой.
    /// </summary>
    public static string PhoneLimits => Loc.T(nameof(PhoneLimits));

    // --- отчёт окружения (раздел «Сервер»): карточки, строки находок и метки состояния ---------

    /// <summary>Карточка «Что найдено на этой машине» — имя блока находок (решение владельца 14.10.2026).</summary>
    public static string EnvFoundTitle => Loc.T(nameof(EnvFoundTitle));

    /// <summary>Пояснение под ним: одна строка, что именно в этом списке.</summary>
    public static string EnvFoundSubtitle => Loc.T(nameof(EnvFoundSubtitle));

    /// <summary>Заголовок карточки проверок в разделе «Сервер» — слово макета 04 (t72).</summary>
    public static string EnvChecksTitle => Loc.T(nameof(EnvChecksTitle));

    /// <summary>Пояснение под списком умений: что панель уже спрашивала у сервера DSH.</summary>
    public static string EnvSkillsSubtitle => Loc.T(nameof(EnvSkillsSubtitle));

    /// <summary>Строка «Живая проба умений» — она и отвечает на вопрос «а это про сейчас?».</summary>
    public static string EnvSkillsProbe => Loc.T(nameof(EnvSkillsProbe));

    /// <summary>Версия не прочиталась — «не прочитана» жёлтой меткой, а не красной бедой.</summary>
    public static string EnvSkillVersionUnread => Loc.T(nameof(EnvSkillVersionUnread));

    public static string EnvDshHome => Loc.T(nameof(EnvDshHome));
    public static string EnvSettingsFile => Loc.T(nameof(EnvSettingsFile));
    public static string EnvWorkDir => Loc.T(nameof(EnvWorkDir));

    /// <summary>Путь и откуда он взялся: «~\\Harness — задана в настройках».</summary>
    public static string EnvValueDetailFormat => Loc.T(nameof(EnvValueDetailFormat));

    /// <summary>Порт и его состояние: «3080 — занят своим сервером».</summary>
    public static string EnvServerPort => Loc.T(nameof(EnvServerPort));
    public static string EnvFromSetting => Loc.T(nameof(EnvFromSetting));
    public static string EnvFromPanel => Loc.T(nameof(EnvFromPanel));

    /// <summary>Состояние своего порта словами — по строке на каждый из четырёх случаев.</summary>
    public static string EnvPortOwn => Loc.T(nameof(EnvPortOwn));
    public static string EnvPortTaken => Loc.T(nameof(EnvPortTaken));
    public static string EnvPortOther => Loc.T(nameof(EnvPortOther));
    public static string EnvPortFree => Loc.T(nameof(EnvPortFree));
    public static string EnvPortUnbound => Loc.T(nameof(EnvPortUnbound));

    /// <summary>Подпись журнала: рабочая папка не задана, взята папка панели.</summary>
    public static string WorkDirFromPanel => Loc.T(nameof(WorkDirFromPanel));

    public static string EnvNode => Loc.T(nameof(EnvNode));
    public static string EnvNpm => Loc.T(nameof(EnvNpm));
    public static string EnvPnpm => Loc.T(nameof(EnvPnpm));

    /// <summary>pnpm панели не нужен — так и сказано рядом с «не найден».</summary>
    public static string EnvPnpmUnused => Loc.T(nameof(EnvPnpmUnused));

    public static string EnvEngine => Loc.T(nameof(EnvEngine));

    /// <summary>«Найден» без версии, «не найден» и «версия не прочитана» — три разных ответа.</summary>
    public static string EnvFound => Loc.T(nameof(EnvFound));
    public static string EnvNotFound => Loc.T(nameof(EnvNotFound));

    /// <summary>Тот же «найден», но по-русски согласованный с именем строки: папка — «найдена», данные — «найдены».</summary>
    public static string EnvFoundF => Loc.T(nameof(EnvFoundF));
    public static string EnvFoundP => Loc.T(nameof(EnvFoundP));

    public static string EnvValueUnknown => Loc.T(nameof(EnvValueUnknown));

    /// <summary>Подробность находки с версией: «версия 22.11.0».</summary>
    public static string EnvVersionFormat => Loc.T(nameof(EnvVersionFormat));

    /// <summary>Действие строки: открыть папку, в которой лежит найденное.</summary>
    public static string EnvOpenFolderButton => Loc.T(nameof(EnvOpenFolderButton));

    /// <summary>Подсказка кнопки строки: говорит, что произойдёт по нажатию.</summary>
    public static string TipEnvOpenFolder => Loc.T(nameof(TipEnvOpenFolder));

    // --- копии (этап 4) -----------------------------------------------------

    /// <summary>Единицы размера. Числа подставляются с точкой (<c>InvariantCulture</c>) — как в v1.</summary>
    public static string BackupUnitGb => Loc.T(nameof(BackupUnitGb));

    public static string BackupUnitMb => Loc.T(nameof(BackupUnitMb));

    public static string BackupUnitKb => Loc.T(nameof(BackupUnitKb));

    public static string BackupUnitB => Loc.T(nameof(BackupUnitB));

    /// <summary>Длительность: миллисекунды, секунды, минуты — по тому же правилу, что в v1.</summary>
    public static string BackupTookMs => Loc.T(nameof(BackupTookMs));

    public static string BackupTookSec => Loc.T(nameof(BackupTookSec));

    public static string BackupTookMin => Loc.T(nameof(BackupTookMin));

    // --- окно «Копии» (этап 4) ----------------------------------------------
    //
    // Правило для НОВЫХ экранов (названо 25.09.2026 в AGENTS.md): подписи кнопок, заголовки,
    // вопросы согласий и строки отчёта живут ЗДЕСЬ, а не в разметке. Разметка скелета писалась
    // до этого правила, и тексты в ней ещё есть — этап локализации их заберёт.

    /// <summary>Строка списка, когда время копии не удалось выяснить ни из описи, ни из файла.</summary>
    public static string BackupTimeUnknown => Loc.T(nameof(BackupTimeUnknown));

    /// <summary>
    /// Подписи КОЛОНОК таблицы готовых копий (замечание владельца 28.09.2026: строки читались
    /// абзацем, и было непонятно, что по ним можно щёлкнуть). Колонок пять, и каждая отвечает
    /// на свой вопрос: когда снята, что внутри, сколько весит, сколько в ней файлов, что в ней есть.
    ///
    /// ⚠️ «Как называется» из подписей УШЛО (t7, вид В): «Тип» читался как выбор человека, и его
    /// место заняло «Что внутри» — тот же факт словами, а слова «полная/тонкая» живут объяснением
    /// под таблицей (`BackupKindExplanation`).
    ///
    /// ⚠️ ЧТО УБРАНО ИЗ ЭТОГО БЛОКА В t7 (членов здесь больше нет):
    /// • `BackupTableKind` («Тип») — его место у колонки «Что внутри»;
    /// • `BackupWithEngine` («с сервером DSH») — тот же факт теперь называет `BackupInsideServerFormat`;
    /// • `BackupWithSessions` («с сессиями») — пометка стояла в КАЖДОЙ строке и ничего не помечала,
    ///   а «данные» в «Что внутри» говорят именно о них.
    /// `BackupWithKey` («с ключом доступа») ОСТАЛОСЬ: оно про ДРУГУЮ вещь — файл ключа модели,
    /// а не приватные ключи.
    /// </summary>
    public static string BackupTableSize => Loc.T(nameof(BackupTableSize));


    public static string BackupTableFeatures => Loc.T(nameof(BackupTableFeatures));

    public static string BackupFilesFormat => Loc.T(nameof(BackupFilesFormat));

    public static string BackupWithKey => Loc.T(nameof(BackupWithKey));

    public static string BackupManifestBrokenFormat => Loc.T(nameof(BackupManifestBrokenFormat));

    public static string BackupUnknown => Loc.T(nameof(BackupUnknown));

    /// <summary>Заголовок окна копий.</summary>
    public static string BackupWindowTitle => Loc.T(nameof(BackupWindowTitle));

    public static string BackupHeading => Loc.T(nameof(BackupHeading));

    /// <summary>Заголовок раздела в настройках и подпись поля.</summary>
    public static string BackupSectionTitle => Loc.T(nameof(BackupSectionTitle));

    public static string BackupFolderLabel => Loc.T(nameof(BackupFolderLabel));

    /// <summary>Пустая настройка — это умолчание v1, и оно называется целиком, а не подразумевается.</summary>
    public static string BackupFolderHintFormat => Loc.T(nameof(BackupFolderHintFormat));

    public static string BackupFolderCustomNote => Loc.T(nameof(BackupFolderCustomNote));

    public static string BackupCreateButton => Loc.T(nameof(BackupCreateButton));

    public static string BackupRefreshButton => Loc.T(nameof(BackupRefreshButton));

    public static string BackupListCountFormat => Loc.T(nameof(BackupListCountFormat));

    public static string BackupListEmpty => Loc.T(nameof(BackupListEmpty));

    public static string BackupListMissingFolderFormat => Loc.T(nameof(BackupListMissingFolderFormat));

    /// <summary>Причина, по которой список может быть неполным. Путь показывается через маску.</summary>
    public static string BackupFolderUnreadableFormat => Loc.T(nameof(BackupFolderUnreadableFormat));

    // --- дверь «открыть папку копий проводником» (п. 31 `docs\DESIGN.md`) ----
    //
    // Слова владельца: *«Во вкладке копии и восстановление добавить возможность открыть папку
    // через проводник рядом с указанием пути для быстрого перехода»*. Форма двери — та же, что
    // у каталога настроек (`AgentBrowser.TryOpenFolder`), а СЛОВА свои: человек читает про папку
    // КОПИЙ, а не про каталог настроек, — иначе отказ назвал бы не то место.

    /// <summary>Кнопка рядом с путём папки копий: показать папку в проводнике.</summary>
    public static string BackupOpenFolderButton => Loc.T(nameof(BackupOpenFolderButton));

    /// <summary>Подсказка кнопки: что именно откроется.</summary>
    public static string TipBackupOpenFolderButton => Loc.T(nameof(TipBackupOpenFolderButton));

    /// <summary>Строка журнала: папка копий открыта по щелчку человека.</summary>
    public static string BackupFolderOpenedLog => Loc.T(nameof(BackupFolderOpenedLog));

    /// <summary>Строка журнала: папку копий не открываем — это прогон проверки (красная линия 8: он не показывает окон).</summary>
    public static string BackupFolderRefusedLog => Loc.T(nameof(BackupFolderRefusedLog));

    /// <summary>Отказ: открывать нечего — папки копий ещё нет (до первой копии её не бывает).</summary>
    public static string BackupFolderMissing => Loc.T(nameof(BackupFolderMissing));

    /// <summary>Отказ открыть папку копий — с причиной от оболочки.</summary>
    public static string BackupFolderFailedFormat => Loc.T(nameof(BackupFolderFailedFormat));

    // --- согласие про сервер перед копией и накатом --------------------------
    //
    // Решение владельца 26.09.2026: панель ПРЕДЛАГАЕТ погасить сервер; свой сервер гасит
    // по согласию, найденный и взятый под управление — только по отдельному подтверждению
    // (это правило уже действует, вопрос 3). Копия «на ходу» возможна, но допущение называется.

    public static string BackupStopTitle => Loc.T(nameof(BackupStopTitle));

    public static string BackupStopQuestionFormat => Loc.T(nameof(BackupStopQuestionFormat));

    public static string BackupStopYes => Loc.T(nameof(BackupStopYes));

    public static string BackupStopNo => Loc.T(nameof(BackupStopNo));

    public static string BackupStopFailedFormat => Loc.T(nameof(BackupStopFailedFormat));

    public static string BackupRunning => Loc.T(nameof(BackupRunning));

    /// <summary>Итог снятия копии — заголовок плашки (макет backup/05).</summary>
    public static string BackupResultDone => Loc.T(nameof(BackupResultDone));

    /// <summary>Правда о копии на ходу — подпись под полосой хода (макет backup/04).</summary>
    public static string BackupCopyLiveNote => Loc.T(nameof(BackupCopyLiveNote));

    public static string BackupFailedFormat => Loc.T(nameof(BackupFailedFormat));

    public static string BackupFileFormat => Loc.T(nameof(BackupFileFormat));

    // --- накат из окна копий ------------------------------------------------

    // ⚠️ `RestorePlanHeadingFormat` («Что вернёт копия «…»») ушёл в t7: его роль взяли
    // заголовок вкладки (`RestorePageHeading`) и поле выбора копии.

    /// <summary>Панель читает архив заранее и ничего не меняет — и говорит это прямо.</summary>
    public static string RestoreReadOnlyNote => Loc.T(nameof(RestoreReadOnlyNote));

    public static string RestoreEngineCheck => Loc.T(nameof(RestoreEngineCheck));

    public static string RestorePanelCheck => Loc.T(nameof(RestorePanelCheck));

    public static string RestoreConsentNote => Loc.T(nameof(RestoreConsentNote));

    public static string RestoreRunButton => Loc.T(nameof(RestoreRunButton));

    public static string RestoreCancelButton => Loc.T(nameof(RestoreCancelButton));

    public static string RestoreRunning => Loc.T(nameof(RestoreRunning));

    public static string RestoreDoneFormat => Loc.T(nameof(RestoreDoneFormat));

    /// <summary>
    /// Данные легли, но накат неполный (находка В6: на exFAT не создаются ссылки). «Не сделано»
    /// здесь — прямая ложь, а «разложена» — тоже: часть профиля движка не заработает.
    /// </summary>
    public static string RestoreIncompleteFormat => Loc.T(nameof(RestoreIncompleteFormat));

    public static string RestoreFailedFormat => Loc.T(nameof(RestoreFailedFormat));

    /// <summary>Находка В5: версия движка, которой снята копия, показывается человеку ДО наката.</summary>
    public static string RestoreVersionSameFormat => Loc.T(nameof(RestoreVersionSameFormat));

    public static string RestoreVersionDiffersFormat => Loc.T(nameof(RestoreVersionDiffersFormat));

    /// <summary>
    /// Третий ответ находки В5 (дефект Д3): версия копии есть, а нынешняя НЕИЗВЕСТНА — движка
    /// на машине нет вовсе. До 26.09.2026 здесь стоял второй ответ, и человек на чистой машине
    /// читал «той же версии, что стоит сейчас», хотя не стоит ничего. Тексты о версии лежат
    /// рядом и читаются вместе: два из них уже были, третий появился из живого прогона наката.
    /// </summary>
    public static string RestoreVersionNoEngineFormat => Loc.T(nameof(RestoreVersionNoEngineFormat));

    public static string RestoreVersionUnknown => Loc.T(nameof(RestoreVersionUnknown));

    // --- исход создания ссылки (находка В6) ----------------------------------
    //
    // ⚠️ Тексты, которые нужны для дела, живут ЗДЕСЬ, а не в документах: `docs\*`, `AGENTS.md`
    // и `README.md` — территория дирижёра. Проба носителя (VHDX, отформатирован в гостя как exFAT)
    // дала дословный ответ Windows: «Для завершения операции требуются локальные тома NTFS.»
    // (код 1 у `mklink /J`). До 26.09.2026 этот ответ читался и ВЫБРАСЫВАЛСЯ, поэтому на каждую
    // из 482 ссылок отчёт писал одинаковое «создать не удалось» без причины.

    /// <summary>Ответ Windows про ссылки — дословно: он и есть причина, названная словами.</summary>
    public static string JunctionWindowsFormat => Loc.T(nameof(JunctionWindowsFormat));

    /// <summary>Читаемый довод, когда видно, что том не NTFS (exFAT / FAT32 и прочие).</summary>
    public static string JunctionNotNtfsFormat => Loc.T(nameof(JunctionNotNtfsFormat));

    /// <summary>Ответа нет вовсе — так тоже бывает, и об этом говорим, а не молчим.</summary>
    public static string JunctionNoAnswer => Loc.T(nameof(JunctionNoAnswer));

    /// <summary>Что делать человеку — одной строкой, потому что в отчёте таких строк ровно одна.</summary>
    public static string JunctionAdvice => Loc.T(nameof(JunctionAdvice));

    // --- накат: сведение отказов ссылок в одну строку (находка В6) ------------

    /// <summary>
    /// Единственная строка отчёта про нелёгшие ссылки: причина словами и ЧИСЛО. Отдельные имена
    /// идут следом и не больше четырёх — пример, а не 482 одинаковые строки.
    /// </summary>
    public static string RestoreLinksFailedFormat => Loc.T(nameof(RestoreLinksFailedFormat));

    /// <summary>Первые имена нелёгших ссылок (не больше четырёх) и «и ещё N» вместо остальных.</summary>
    public static string RestoreLinksFailedNamesFormat => Loc.T(nameof(RestoreLinksFailedNamesFormat));

    public static string RestoreLinksFailedMoreFormat => Loc.T(nameof(RestoreLinksFailedMoreFormat));

    /// <summary>Отметка в итоге наката: ссылки не легли, и успешным такой накат не выглядит.</summary>
    public static string RestoreLinksNotCreatedFormat => Loc.T(nameof(RestoreLinksNotCreatedFormat));

    /// <summary>
    /// Почему группа движка или Node НЕ раскладывается в изолированном прогоне: её цель — место
    /// на ЭТОЙ машине, а оно лежит вне корня прогона (`Restore\RestoreConfine.cs`). Сказать об этом
    /// обязательно: пропуск, о котором молчат, человек читает как потерю данных.
    /// </summary>
    public static string RestoreEngineOutsideRootFormat => Loc.T(nameof(RestoreEngineOutsideRootFormat));

    /// <summary>Кнопка в главном окне: дверь в окно копий.</summary>
    public static string BackupsButton => Loc.T(nameof(BackupsButton));

    /// <summary>Подсказка под списком: как вернуть данные.</summary>
    public static string BackupListSelectNote => Loc.T(nameof(BackupListSelectNote));

    /// <summary>Строка журнала: окно копий открыто.</summary>
    public static string BackupsOpenedLog => Loc.T(nameof(BackupsOpenedLog));

    /// <summary>Строка журнала: окно копий уже открыто — подняли его на передний план.</summary>
    public static string BackupsRaisedLog => Loc.T(nameof(BackupsRaisedLog));

    /// <summary>Отказ прогона проверки: копии в нём не снимаются и не раскладываются (красная линия 5).</summary>
    public static string BackupNotAllowed => Loc.T(nameof(BackupNotAllowed));

    public static string BackupStopCancel => Loc.T(nameof(BackupStopCancel));

    // --- ключи в копии (решение владельца 26.09.2026: «как в v1») ---------------------------

    /// <summary>Галочка состава копии: класть ли в неё приватные ключи. По умолчанию НЕТ.</summary>
    public static string BackupKeysCheck => Loc.T(nameof(BackupKeysCheck));

    /// <summary>
    /// Предупреждение рядом с галочкой. Оно обязано быть: включённое разрешение означает, что
    /// архив САМ становится ключом доступа, и человеку об этом говорят до, а не после.
    /// </summary>
    public static string BackupKeysWarning => Loc.T(nameof(BackupKeysWarning));

    /// <summary>Заголовок списка каталогов, которые попадут в копию.</summary>
    public static string BackupKeysLabel => Loc.T(nameof(BackupKeysLabel));

    /// <summary>Разрешение выключено — говорим словами, что ни один каталог не поедет.</summary>
    public static string BackupKeysOff => Loc.T(nameof(BackupKeysOff));

    /// <summary>Разрешение включено, а существующих каталогов нет.</summary>
    public static string BackupKeysEmpty => Loc.T(nameof(BackupKeysEmpty));

    /// <summary>Строка списка: имя группы в архиве и каталог, откуда она взята.</summary>
    public static string BackupKeysItemFormat => Loc.T(nameof(BackupKeysItemFormat));

    /// <summary>Кнопка для найденного у человека каталога: предлагаем кнопкой, не подставляем молча.</summary>
    public static string BackupKeysAddFormat => Loc.T(nameof(BackupKeysAddFormat));

    /// <summary>Строка журнала и отчёта: решение о ключах в прогоне проверки менять нельзя.</summary>
    public static string BackupKeysLockedLog => Loc.T(nameof(BackupKeysLockedLog));

    /// <summary>Строка журнала: решение о ключах изменено и сохранено.</summary>
    public static string BackupKeysSavedLogFormat => Loc.T(nameof(BackupKeysSavedLogFormat));

    /// <summary>Замечание описи: что именно поехало в копию и чем от этого становится архив.</summary>
    public static string BackupKeysIncludedFormat => Loc.T(nameof(BackupKeysIncludedFormat));

    /// <summary>Каталог, названный человеком, на диске не найден. Молчать нельзя: он его назвал.</summary>
    public static string BackupKeyDirMissingFormat => Loc.T(nameof(BackupKeyDirMissingFormat));

    /// <summary>Замечание описи, когда разрешения нет: человек не должен думать, что «унёс всё».</summary>
    public static string BackupKeysNotIncluded => Loc.T(nameof(BackupKeysNotIncluded));

    /// <summary>Третье согласие наката: ключи возвращаются только по нему.</summary>
    public static string RestoreKeysCheck => Loc.T(nameof(RestoreKeysCheck));

    public static string RestoreKeysNeedConsent => Loc.T(nameof(RestoreKeysNeedConsent));

    /// <summary>Отчёт: ключи легли туда, откуда взяты (копия снята на этой машине этим пользователем).</summary>
    public static string RestoreKeysToOwnCopy => Loc.T(nameof(RestoreKeysToOwnCopy));

    /// <summary>Отчёт: каталог SSH вернулся в свой <c>.ssh</c> (у каждого пользователя он свой).</summary>
    public static string RestoreKeysToCurrentSsh => Loc.T(nameof(RestoreKeysToCurrentSsh));

    /// <summary>Отказ: незнакомый чужой каталог ключей не восстанавливается, и это названо словами.</summary>
    public static string RestoreKeysForeignFormat => Loc.T(nameof(RestoreKeysForeignFormat));

    /// <summary>То же, но в описи и пути нет: сказать всё равно надо, а назвать нечего.</summary>
    public static string RestoreKeysForeignNoPath => Loc.T(nameof(RestoreKeysForeignNoPath));

    /// <summary>
    /// Каталог ключей закрыть на владельца не удалось — об этом говорим, а не молчим. Второе место
    /// подстановки — ПРИЧИНА (дефект Д8): «не удалось» без неё не говорит человеку, что поправить.
    /// </summary>
    public static string RestoreKeysNotTightenedFormat => Loc.T(nameof(RestoreKeysNotTightenedFormat));

    /// <summary>Раздел настроек: состав копии.</summary>
    public static string SettingsKeysSection => Loc.T(nameof(SettingsKeysSection));



    // --- «эта копия — для передачи» (решения владельца 26.09.2026 и 27.09.2026) ---------------
    //
    // Довод владельца: копией делятся с другим человеком, и ключ модели уехал бы вместе с ней.
    // Поэтому файл ключей доступа в такой архив НЕ кладётся вовсе — не бланкируется: пустое
    // значение в нём роняет движок целиком («the value for … is empty; remove the key instead»).
    //
    // ⚠️ Решением владельца 27.09.2026 (п. 11 `docs\DESIGN.md`) это РАЗОВОЕ действие на ОДНУ
    // копию, а не настройка: галочка живёт в окне копий, снимается сама после копии, а ночные
    // копии передаваемыми не бывают никогда. Сочетание с приватными ключами запрещено
    // (п. 12, 29.09.2026) — словами отказа служит `BackupShareableWithKeysRefused`.

    /// <summary>Галочка в окне копий: «эта копия — для передачи», без ключей доступа.</summary>
    public static string BackupShareableCheck => Loc.T(nameof(BackupShareableCheck));

    /// <summary>Слово о СВОЕЙ копии в журнале: она снимается со всем, включая ключ доступа.</summary>
    public static string BackupShareableOff => Loc.T(nameof(BackupShareableOff));

    /// <summary>Предупреждение — видно, когда галочка стоит; говорит и то, что она снимется сама.</summary>
    public static string BackupShareableWarning => Loc.T(nameof(BackupShareableWarning));

    /// <summary>Пояснение, когда галочка снята: это своя копия, и передавать её нельзя.</summary>
    public static string BackupShareableOffNote => Loc.T(nameof(BackupShareableOffNote));

    /// <summary>Отказ от сочетания «приватные ключи + копия для передачи»: называет ОБА переключателя и что сделать.</summary>
    public static string BackupShareableWithKeysRefused => Loc.T(nameof(BackupShareableWithKeysRefused));

    /// <summary>Замечание в отчёте о снятии копии: файла ключей в архиве нет — и почему.</summary>
    public static string BackupShareableNote => Loc.T(nameof(BackupShareableNote));

    // --- три режима объёма копии (v2.2, `PROJECT.md` §3.3) -------------------
    //
    // Формулировка владельца: «автоматический — всё нужное без восстановимого мусора, `.git`
    // остаётся; полный — всё как есть, ничего не пропускать; свой фильтр — названные лишние имена
    // сверх автоматического списка». Режим выбирается в ОКНЕ КОПИЙ (решение владельца: настройка —
    // настройкой, действие — действием), а значение живёт в файле настроек.

    /// <summary>Подпись списка режимов объёма в окне копий.</summary>
    public static string BackupScopeLabel => Loc.T(nameof(BackupScopeLabel));

    /// <summary>Режим «автоматический» — умолчание и поведение прежних версий.</summary>
    public static string BackupScopeAuto => Loc.T(nameof(BackupScopeAuto));

    /// <summary>Режим «полный»: всё как есть, ничего не пропускать.</summary>
    public static string BackupScopeFull => Loc.T(nameof(BackupScopeFull));

    /// <summary>Режим «свой фильтр»: автоматический плюс названные человеком лишние имена.</summary>
    public static string BackupScopeCustom => Loc.T(nameof(BackupScopeCustom));

    /// <summary>Пояснение к автоматическому режиму — видно, когда он выбран.</summary>
    public static string BackupScopeAutoNote => Loc.T(nameof(BackupScopeAutoNote));

    /// <summary>
    /// Предупреждение к полному режиму: он снимает ВСЁ, включая восстановимый мусор, и потому
    /// копия бывает в разы больше. Сказано ДО начала копии — это требование решения владельца.
    /// </summary>
    public static string BackupScopeFullWarning => Loc.T(nameof(BackupScopeFullWarning));

    /// <summary>Пояснение к своему фильтру — что именно он делает с автоматическим списком.</summary>
    public static string BackupScopeCustomNote => Loc.T(nameof(BackupScopeCustomNote));

    /// <summary>Свой фильтр без названных имён: работает как автоматический, и это сказано словами.</summary>
    public static string BackupScopeCustomEmpty => Loc.T(nameof(BackupScopeCustomEmpty));

    /// <summary>Сколько примерно займут данные копии в выбранном режиме.</summary>
    public static string BackupScopeEstimateFormat => Loc.T(nameof(BackupScopeEstimateFormat));

    /// <summary>Размер считается в фоне: обход дерева небыстрый, и окно не должно замирать.</summary>
    public static string BackupScopeEstimateRunning => Loc.T(nameof(BackupScopeEstimateRunning));

    /// <summary>Подпись поля с лишними именами папок.</summary>
    public static string BackupScopeExtraLabel => Loc.T(nameof(BackupScopeExtraLabel));

    /// <summary>Как заполнять поле лишних имён и на что они действуют.</summary>
    public static string BackupScopeExtraNote => Loc.T(nameof(BackupScopeExtraNote));

    /// <summary>Кнопка сохранения списка лишних имён.</summary>
    public static string BackupScopeExtraSave => Loc.T(nameof(BackupScopeExtraSave));

    /// <summary>Журнал: режим объёма сохранён в настройки.</summary>
    public static string BackupScopeSavedLogFormat => Loc.T(nameof(BackupScopeSavedLogFormat));

    /// <summary>Журнал: список лишних имён сохранён (сколько и какие).</summary>
    public static string BackupScopeExtraSavedLogFormat => Loc.T(nameof(BackupScopeExtraSavedLogFormat));

    /// <summary>Замечание в отчёте: копия снята полным режимом — ничего не пропускалось.</summary>
    public static string BackupScopeFullNote => Loc.T(nameof(BackupScopeFullNote));

    /// <summary>Замечание в отчёте: что именно не попало в копию по своему фильтру.</summary>
    public static string BackupScopeCustomNoteFormat => Loc.T(nameof(BackupScopeCustomNoteFormat));

    /// <summary>
    /// Полный режим и названные лишние имена вместе: фильтр не действует, и об этом сказано —
    /// иначе выключенный фильтр выглядел бы забытым.
    /// </summary>
    public static string BackupScopeExtrasIgnored => Loc.T(nameof(BackupScopeExtrasIgnored));

    // --- расписание автокопий и ротация (v2.2) -------------------------------
    //
    // Решение владельца: копия снимается каждые N часов, панель смотрит, сколько прошло с прошлой,
    // и догоняет пропущенное при запуске. Работающий сервер ради копии НЕ гасится (решение
    // 26.09.2026: «агент у пользователя живёт постоянно, как ассистент») — копия снимается
    // на ходу, и человек об этом предупреждается. Прежнее требование аудита «перед копированием
    // останавливать сервер» (находка В2) этим отменено.

    /// <summary>Причина часов: расписание выключено человеком.</summary>
    public static string BackupScheduleOff => Loc.T(nameof(BackupScheduleOff));

    /// <summary>Причина часов: копий ещё не было — снимаем первую.</summary>
    public static string BackupScheduleNoCopies => Loc.T(nameof(BackupScheduleNoCopies));

    /// <summary>Причина часов: пора — сколько прошло из интервала.</summary>
    public static string BackupScheduleDueFormat => Loc.T(nameof(BackupScheduleDueFormat));

    /// <summary>Причина часов: рано — сколько прошло из интервала.</summary>
    public static string BackupScheduleEarlyFormat => Loc.T(nameof(BackupScheduleEarlyFormat));

    /// <summary>
    /// Причина часов: прошлая копия помечена будущим временем (часы переводили) — ждать нельзя,
    /// иначе копия не снимется вовсе.
    /// </summary>
    public static string BackupScheduleFutureFormat => Loc.T(nameof(BackupScheduleFutureFormat));

    /// <summary>Причина часов: после неудачной попытки ждём сторож, а не долбим диск.</summary>
    public static string BackupScheduleRetryFormat => Loc.T(nameof(BackupScheduleRetryFormat));

    /// <summary>Дописано к причине на первом такте после запуска: панель догоняет пропущенное.</summary>
    public static string BackupScheduleStartedSuffix => Loc.T(nameof(BackupScheduleStartedSuffix));

    /// <summary>Строка журнала: решение часов автокопии с причиной словами.</summary>
    public static string BackupScheduleLogFormat => Loc.T(nameof(BackupScheduleLogFormat));

    /// <summary>Журнал: часы автокопии запущены.</summary>
    public static string BackupScheduleClockLog => Loc.T(nameof(BackupScheduleClockLog));

    /// <summary>
    /// Журнал: автокопия подавлена — фоновая работа в изолированном прогоне не делается.
    /// Подавленное решение обязано быть названо, иначе «панель молчала» ничем не объяснить.
    /// </summary>
    public static string BackupScheduleSuppressedLog => Loc.T(nameof(BackupScheduleSuppressedLog));

    /// <summary>Журнал: копия по расписанию снята.</summary>
    public static string BackupScheduleDoneFormat => Loc.T(nameof(BackupScheduleDoneFormat));

    /// <summary>Журнал и сообщение: копия по расписанию не снята.</summary>
    public static string BackupScheduleFailedFormat => Loc.T(nameof(BackupScheduleFailedFormat));

    /// <summary>Сообщение человеку: копия по расписанию снята на ходу, целостности она не даёт.</summary>
    public static string NotifyLiveCopyTitle => Loc.T(nameof(NotifyLiveCopyTitle));

    /// <summary>Текст сообщения о копии на ходу: что именно произошло и что делать для целостной копии.</summary>
    public static string NotifyLiveCopyFormat => Loc.T(nameof(NotifyLiveCopyFormat));

    /// <summary>Сообщение человеку: копия не снялась (человека у окна нет, иначе он не узнает).</summary>
    public static string NotifyBackupFailedTitle => Loc.T(nameof(NotifyBackupFailedTitle));

    /// <summary>Текст сообщения о неудачной копии: причина.</summary>
    public static string NotifyBackupFailedFormat => Loc.T(nameof(NotifyBackupFailedFormat));

    /// <summary>Отказ панели: идёт другая работа с копиями — второй не начинаем.</summary>
    public static string BackupBusy => Loc.T(nameof(BackupBusy));

    /// <summary>
    /// ВОПРОС ПРИ ЗАКРЫТИИ ОКНА КОПИЙ НА СЕРЕДИНЕ КОПИИ (DEF-045). Заголовок — ВОПРОС, тело
    /// на него отвечает и заголовок не повторяет (норма та же, что у `BackupStopTitle`).
    /// ⚠️ Отмены у домена НЕТ (`IBackupControl` без `CancellationToken`), поэтому вопрос не
    /// «прервать ли копию», а «закрыть ли окно»: копия доделается в фоне.
    /// </summary>
    public static string BackupBusyCloseTitle => Loc.T(nameof(BackupBusyCloseTitle));

    /// <summary>Тело вопроса: что будет с копией после закрытия окна и где искать итог.</summary>
    public static string BackupBusyCloseQuestion => Loc.T(nameof(BackupBusyCloseQuestion));

    /// <summary>Ответ «да»: окно закрывается, копия остаётся в фоне и доделывается.</summary>
    public static string BackupBusyCloseYes => Loc.T(nameof(BackupBusyCloseYes));

    /// <summary>Ответ «нет» (безопасный, он же `Esc`): закрытия не будет, человек возвращается в окно.</summary>
    public static string BackupBusyCloseNo => Loc.T(nameof(BackupBusyCloseNo));

    /// <summary>Журнал ротации: удалять нечего — сколько копий и сколько храним.</summary>
    public static string BackupRotationNothingFormat => Loc.T(nameof(BackupRotationNothingFormat));

    /// <summary>Журнал ротации: копий столько, храним столько, удаляем перечисленное.</summary>
    public static string BackupRotationPlanFormat => Loc.T(nameof(BackupRotationPlanFormat));

    /// <summary>Одна удаляемая копия в причине ротации: имя и размер.</summary>
    public static string BackupRotationItemFormat => Loc.T(nameof(BackupRotationItemFormat));

    /// <summary>Журнал ротации: предохранительные копии перед накатом не трогаем (сколько их).</summary>
    public static string BackupRotationSafetyKeptFormat => Loc.T(nameof(BackupRotationSafetyKeptFormat));

    /// <summary>
    /// Журнал ротации: копии панели 1.x не удаляем и не считаем своими (сколько их). Отдельная строка,
    /// а не молчание: папка копий общая, и человек, видящий чужой архив в списке, обязан понимать,
    /// почему тот не убирается.
    /// </summary>
    public static string BackupRotationLegacyKeptFormat => Loc.T(nameof(BackupRotationLegacyKeptFormat));

    /// <summary>Журнал ротации: копии без разборчивого времени в имени не удаляем (какие).</summary>
    public static string BackupRotationUndatedFormat => Loc.T(nameof(BackupRotationUndatedFormat));

    /// <summary>Журнал и окно: ротация удалила столько копий и освободила столько.</summary>
    public static string BackupRotationDoneFormat => Loc.T(nameof(BackupRotationDoneFormat));

    /// <summary>Итог ротации с отказами: удалено, освобождено и что не отдалось.</summary>
    public static string BackupRotationFailedFormat => Loc.T(nameof(BackupRotationFailedFormat));

    /// <summary>Один не удалённый файл: имя и тип ошибки.</summary>
    public static string BackupRotationFailedItemFormat => Loc.T(nameof(BackupRotationFailedItemFormat));

    // --- раздел настроек «Копии»: расписание и хранение (v2.2) ---------------

    /// <summary>Галочка: снимать копии автоматически (умолчание — включено, как было в v1).</summary>

    /// <summary>Подпись поля периодичности автокопии.</summary>

    /// <summary>Подпись поля, сколько копий хранить.</summary>
    public static string SettingsBackupKeepLabel => Loc.T(nameof(SettingsBackupKeepLabel));

    /// <summary>Как работает расписание: «каждые N часов» и догон пропущенного при запуске.</summary>

    /// <summary>Как работает хранение: лишние удаляются, свежая и предохранительные — нет.</summary>
    public static string SettingsBackupKeepNote => Loc.T(nameof(SettingsBackupKeepNote));

    /// <summary>
    /// Строка-совет в разделе настроек: автокопия снимается НА ХОДУ, сервер и агент не
    /// прерываются; целостную копию снимают вручную, когда работа не идёт. Решение владельца
    /// 26.09.2026 — человек обязан узнать это там, где включает расписание.
    /// </summary>

    /// <summary>Та же правда в окне копий: копию можно снять на ходу, но целостной она не будет.</summary>
    public static string BackupLiveAdvice => Loc.T(nameof(BackupLiveAdvice));

    // --- добавлено переносом строк на словари (этап 5) ---

    /// <summary>
    /// Короткое имя РАЗДЕЛА «О программе» (u14, 2.4.0) — то, что стоит в списке разделов слева
    /// и заголовком справа. Без имени продукта: раздел уже внутри панели, а длинная подпись
    /// не влезает в колонку 240 (`SettingsSectionsTests.Подпись_раздела_влезает_в_колонку_целиком`).
    /// </summary>
    public static string AboutSectionTitle => Loc.T(nameof(AboutSectionTitle));
    /// <summary>Пункт меню значка и кнопка: открыть окно «О программе». Многоточие — как у настроек: за кнопкой окно, а не действие.</summary>
    public static string AboutButton => Loc.T(nameof(AboutButton));

    /// <summary>Подзаголовок раздела «Что делает панель».</summary>
    public static string AboutPurposeHeading => Loc.T(nameof(AboutPurposeHeading));

    /// <summary>Одна фраза о том, зачем панель нужна.</summary>
    public static string AboutPurpose => Loc.T(nameof(AboutPurpose));

    /// <summary>Строка версии панели.</summary>
    public static string AboutVersionFormat => Loc.T(nameof(AboutVersionFormat));

    /// <summary>Лицензия продукта. Решение владельца 26.09.2026.</summary>
    public static string AboutLicense => Loc.T(nameof(AboutLicense));

    /// <summary>Автор продукта. Имя — не перевод: оно одинаково во всех трёх словарях.</summary>
    public static string AboutCopyright => Loc.T(nameof(AboutCopyright));

    /// <summary>Подзаголовок раздела ссылок.</summary>
    public static string AboutLinksHeading => Loc.T(nameof(AboutLinksHeading));

    /// <summary>Подпись ссылки на репозиторий.</summary>
    public static string AboutRepoLink => Loc.T(nameof(AboutRepoLink));

    /// <summary>Подпись ссылки на донаты.</summary>
    public static string AboutDonateLink => Loc.T(nameof(AboutDonateLink));

    /// <summary>Пояснение про донаты: почему просят и на что идёт.</summary>
    public static string AboutDonateNote => Loc.T(nameof(AboutDonateNote));

    /// <summary>Честная строка про качество переводов.</summary>
    public static string AboutTranslationNote => Loc.T(nameof(AboutTranslationNote));

    /// <summary>Пустой адрес ссылки. Ровно этот случай в v1 показывал имя ключа вместо объяснения.</summary>
    public static string AboutNoLink => Loc.T(nameof(AboutNoLink));

    /// <summary>Открыть ссылку не вышло — с причиной.</summary>
    public static string AboutLinkFailedFormat => Loc.T(nameof(AboutLinkFailedFormat));

    /// <summary>Кнопка закрытия окна «О программе».</summary>
    public static string AboutCloseButton => Loc.T(nameof(AboutCloseButton));

    /// <summary>Подпись списка выбора языка.</summary>
    public static string SettingsLanguageLabel => Loc.T(nameof(SettingsLanguageLabel));

    /// <summary>Значение «язык как в системе».</summary>
    public static string SettingsLanguageAuto => Loc.T(nameof(SettingsLanguageAuto));

    /// <summary>Название языка — на нём самом, во всех трёх словарях одинаково.</summary>
    public static string SettingsLanguageRussian => Loc.T(nameof(SettingsLanguageRussian));

    /// <summary>Название языка — на нём самом, во всех трёх словарях одинаково.</summary>
    public static string SettingsLanguageEnglish => Loc.T(nameof(SettingsLanguageEnglish));

    /// <summary>Название языка — на нём самом, во всех трёх словарях одинаково.</summary>
    public static string SettingsLanguageChinese => Loc.T(nameof(SettingsLanguageChinese));

    /// <summary>Решение дирижёра: язык применяется при следующем запуске, и человеку об этом сказано словами.</summary>
    public static string SettingsLanguageAppliesNextStart => Loc.T(nameof(SettingsLanguageAppliesNextStart));

    /// <summary>
    /// Пояснение к языку НАД полем — по тому же правилу, что у порта: подсказка под полем это одна
    /// короткая фраза без точки, всё длинное живёт над полем (`40-forms.md` §3, §11(б) п. 3).
    /// Здесь сказано, что выбранное применится после перезапуска, — а не «когда-нибудь».
    /// </summary>
    public static string SettingsLanguageExplain => Loc.T(nameof(SettingsLanguageExplain));

    /// <summary>Имя продукта: заголовок главного окна. Не переводится.</summary>
    public static string AppName => Loc.T(nameof(AppName));

    /// <summary>
    /// ЗАГОЛОВОК ГЛАВНОГО ОКНА по утверждённому макету T3c: «DSH Panel 2.0» (t42). Имя
    /// продукта в трее и уведомлениях остаётся <see cref="AppName"/> — там «2.0» не пишется.
    /// </summary>
    public static string MainWindowTitle => Loc.T(nameof(MainWindowTitle));



    /// <summary>Заголовок окна настроек в разметке.</summary>
    public static string SettingsWindowTitle => Loc.T(nameof(SettingsWindowTitle));

    /// <summary>Пояснение под строкой состояния, пока сервер поднимается: окно обязано остаться живым.</summary>
    public static string ServerStartingDetail => Loc.T(nameof(ServerStartingDetail));

    /// <summary>Пояснение, когда окно построено без контроллера сервера.</summary>
    public static string ServerUnboundDetail => Loc.T(nameof(ServerUnboundDetail));

    /// <summary>Строка журнала: значок трея поставлен.</summary>
    public static string PanelLogTrayPlaced => Loc.T(nameof(PanelLogTrayPlaced));

    /// <summary>Строка журнала: просьба открыть настройки, а окна у панели нет.</summary>
    public static string PanelLogSettingsUnavailable => Loc.T(nameof(PanelLogSettingsUnavailable));

    /// <summary>Строка журнала: просьба открыть копии, а окна у панели нет.</summary>
    public static string PanelLogBackupsUnavailable => Loc.T(nameof(PanelLogBackupsUnavailable));

    /// <summary>Строка журнала: панель завершается.</summary>
    /// <summary>
    /// Строка журнала: какое место окна панель ПРИМЕНИЛА при старте. Числа: X, Y, ширина, высота,
    /// состояние окна, масштаб экрана, рабочие области. Заведена 30.09.2026 по находке владельца
    /// («после полной перезагрузки окно разворачивается очень широко, а после обычного перезапуска
    /// нормально»): без записи догадку нечем сменить на факт.
    /// </summary>
    public static string PanelLogWindowPlacementApplied => Loc.T(nameof(PanelLogWindowPlacementApplied));

    /// <summary>Строка журнала: какое место окна панель ЗАПИСАЛА (те же числа). Слово «записала», а не
    /// «при завершении»: запись идёт и при скрытии окна в трей — это не завершение работы панели.</summary>
    public static string PanelLogWindowPlacementSaved => Loc.T(nameof(PanelLogWindowPlacementSaved));


    /// <summary>Строка журнала: часы обновления баланса запущены.</summary>
    public static string PanelLogBalanceClock => Loc.T(nameof(PanelLogBalanceClock));

    /// <summary>
    /// Строка журнала: часов нет, потому что у этого прогона нет нитки интерфейса. Не «поломка»,
    /// а честный ответ: `new DispatcherTimer` на нитке без диспетчера создал бы его и забрал
    /// нитку интерфейса у прогона проверок (см. <see cref="UiThread"/>).
    /// </summary>
    public static string PanelLogClockNoUiThread => Loc.T(nameof(PanelLogClockNoUiThread));

    /// <summary>Строка журнала: значок не встал — тип ошибки и её текст.</summary>
    public static string PanelLogTrayIconFailedFormat => Loc.T(nameof(PanelLogTrayIconFailedFormat));

    /// <summary>Значок трея взят из сборки — что именно собралось.</summary>
    public static string TrayIconOwnFormat => Loc.T(nameof(TrayIconOwnFormat));

    /// <summary>Свой значок не собрался, стоит системный запасной — с причиной.</summary>
    public static string TrayIconFallbackFormat => Loc.T(nameof(TrayIconFallbackFormat));

    /// <summary>Причина: файла значка в сборке нет.</summary>
    public static string TrayIconNoResource => Loc.T(nameof(TrayIconNoResource));

    /// <summary>Причина: байты значка не читаются как .ico.</summary>
    public static string TrayIconBytesBroken => Loc.T(nameof(TrayIconBytesBroken));

    /// <summary>Причина: в значке нет ни одного размера.</summary>
    public static string TrayIconNoFrames => Loc.T(nameof(TrayIconNoFrames));

    /// <summary>Причина: Windows не собрала значок из кадра — размер и объём кадра.</summary>
    public static string TrayIconBuildFailedFormat => Loc.T(nameof(TrayIconBuildFailedFormat));

    /// <summary>Дописано к причине, когда Windows назвала код ошибки.</summary>
    public static string TrayIconBuildFailedCodeFormat => Loc.T(nameof(TrayIconBuildFailedCodeFormat));

    /// <summary>Что получилось: кадр источника, размер и число кадров.</summary>
    public static string TrayIconFrameFormat => Loc.T(nameof(TrayIconFrameFormat));

    /// <summary>
    /// Строка журнала: огонёк состояния на значке не собрался — с причиной. Отступление, а не
    /// ошибка: значок при этом остаётся прежним (без огонька), и трей продолжает работать.
    /// </summary>
    public static string TrayIconDotFailedFormat => Loc.T(nameof(TrayIconDotFailedFormat));

    /// <summary>Причина: у значка нет основы — класть огонёк не на что.</summary>
    public static string TrayIconDotNoBase => Loc.T(nameof(TrayIconDotNoBase));

    /// <summary>Причина: точки значка не читаются — с кодом ошибки Windows.</summary>
    public static string TrayIconDotNoPixelsFormat => Loc.T(nameof(TrayIconDotNoPixelsFormat));

    /// <summary>Причина: у значка нет канала прозрачности (форму задаёт маска, а не точки).</summary>
    public static string TrayIconDotNoAlpha => Loc.T(nameof(TrayIconDotNoAlpha));

    /// <summary>Причина: Windows не собрала значок с огоньком — с кодом ошибки.</summary>
    public static string TrayIconDotBuildFailedFormat => Loc.T(nameof(TrayIconDotBuildFailedFormat));

    /// <summary>Строка окна настроек. Перенесено из Settings\SettingsStore.cs.</summary>
    public static string SettingsBadFileEmpty => Loc.T(nameof(SettingsBadFileEmpty));

    /// <summary>Строка окна настроек. Перенесено из Settings\SettingsStore.cs.</summary>
    public static string SettingsBadFileFormat => Loc.T(nameof(SettingsBadFileFormat));

    /// <summary>
    /// ОДНА строка о значениях из более новой версии панели (дефект живого прогона 11.10.2026:
    /// прежде здесь была простыня «не применены: {имена}; панель понимает: {все имена панели}» —
    /// тридцать шесть имён, из которых человек не понимал, что делать). Показывается в окне
    /// настроек; перечень имён уходит в журнал (<see cref="SettingsNewerVersionLogFormat"/>).
    /// </summary>
    public static string SettingsNewerVersionNote => Loc.T(nameof(SettingsNewerVersionNote));

    /// <summary>Строка журнала: имена непринятых ключей через запятую ({0}). На экран не попадает.</summary>
    public static string SettingsNewerVersionLogFormat => Loc.T(nameof(SettingsNewerVersionLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string KeyDirAndroid => Loc.T(nameof(KeyDirAndroid));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string KeyDirAndroidByVariableFormat => Loc.T(nameof(KeyDirAndroidByVariableFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string KeyDirAndroidNearProfile => Loc.T(nameof(KeyDirAndroidNearProfile));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string KillAnotherProcessFormat => Loc.T(nameof(KillAnotherProcessFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string KillNoPid => Loc.T(nameof(KillNoPid));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string KillNoStartTime => Loc.T(nameof(KillNoStartTime));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptedExitedFormat => Loc.T(nameof(SrvAdoptedExitedFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptedLogFormat => Loc.T(nameof(SrvAdoptedLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptedNeedsConfirmFormat => Loc.T(nameof(SrvAdoptedNeedsConfirmFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptedStopFailedFormat => Loc.T(nameof(SrvAdoptedStopFailedFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptedStopFailedLogFormat => Loc.T(nameof(SrvAdoptedStopFailedLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptedStopped => Loc.T(nameof(SrvAdoptedStopped));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptedStoppedPortBusyFormat => Loc.T(nameof(SrvAdoptedStoppedPortBusyFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptedStoppedPortFreeFormat => Loc.T(nameof(SrvAdoptedStoppedPortFreeFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptedStopUnconfirmedLogFormat => Loc.T(nameof(SrvAdoptedStopUnconfirmedLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptGoneFormat => Loc.T(nameof(SrvAdoptGoneFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptNoProcessInfo => Loc.T(nameof(SrvAdoptNoProcessInfo));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptNoStartTimeFormat => Loc.T(nameof(SrvAdoptNoStartTimeFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAdoptNothingFormat => Loc.T(nameof(SrvAdoptNothingFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAlreadyManagedFormat => Loc.T(nameof(SrvAlreadyManagedFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAnswersAdoptedFormat => Loc.T(nameof(SrvAnswersAdoptedFormat));


    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvAnswersFormat => Loc.T(nameof(SrvAnswersFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvDetachedFormat => Loc.T(nameof(SrvDetachedFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvDetachedLogFormat => Loc.T(nameof(SrvDetachedLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvEngineExited => Loc.T(nameof(SrvEngineExited));

    /// <summary>Запись журнала: процесс движка остановила ПАНЕЛЬ (человек нажал «Остановить»).</summary>
    public static string SrvEngineExitByPanelLogFormat => Loc.T(nameof(SrvEngineExitByPanelLogFormat));

    /// <summary>Запись журнала: процесс движка завершился САМ (падение, чужой kill, конец работы).</summary>
    public static string SrvEngineExitItselfLogFormat => Loc.T(nameof(SrvEngineExitItselfLogFormat));

    /// <summary>Слова вместо кода выхода: у процесса, которого у панели уже нет дескриптора, кода не спросить.</summary>
    public static string SrvEngineExitNoCodeLog => Loc.T(nameof(SrvEngineExitNoCodeLog));

    /// <summary>
    /// Слова вместо кода выхода, когда код СПРОСИТЬ НЕ УДАЛОСЬ (DEF-057): принятый по записи сервер
    /// ушёл, а дескриптор не открылся или прав на процесс не дали. Это не «нет кода» и уж точно
    /// не ноль — панель честно говорит «неизвестен».
    /// </summary>
    public static string SrvEngineExitCodeUnknownLog => Loc.T(nameof(SrvEngineExitCodeUnknownLog));

    /// <summary>Слова вместо хвоста: движок ничего не напечатал.</summary>
    public static string SrvEngineExitNoTailLog => Loc.T(nameof(SrvEngineExitNoTailLog));

    /// <summary>Сколько строк хвоста попало в запись.</summary>
    public static string SrvEngineExitTailCountLogFormat => Loc.T(nameof(SrvEngineExitTailCountLogFormat));

    /// <summary>Префикс строки хвоста в записи о завершении (чтобы не путать с живым выводом).</summary>
    public static string SrvEngineExitTailLineLogFormat => Loc.T(nameof(SrvEngineExitTailLineLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvEngineLineLogFormat => Loc.T(nameof(SrvEngineLineLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvEngineLineSuffixFormat => Loc.T(nameof(SrvEngineLineSuffixFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvEngineStartedLogFormat => Loc.T(nameof(SrvEngineStartedLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvEngineStartFailedFormat => Loc.T(nameof(SrvEngineStartFailedFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvEngineStartRefused => Loc.T(nameof(SrvEngineStartRefused));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvEngineStillStartingFormat => Loc.T(nameof(SrvEngineStillStartingFormat));

    /// <summary>
    /// То же состояние, но профиль движка строится ВПЕРВЫЕ — здесь обещание минуты уместно.
    /// Выбор между двумя строками — <see cref="Server.EngineFirstRun.StillStartingDetail"/>.
    /// </summary>
    public static string SrvEngineStillStartingFirstRunFormat => Loc.T(nameof(SrvEngineStillStartingFirstRunFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvForeignRunningFormat => Loc.T(nameof(SrvForeignRunningFormat));

    /// <summary>
    /// Сервер на порту — ПОДНЯТ НЕ ПАНЕЛЬЮ, и это сказано человеку ОТДЕЛЬНО от «взятого чужого»
    /// (решение владельца 13.10.2026, ответ 1: различать словами и кнопкой).
    ///
    /// ⚠️ Разница по существу, а не по словам: «взятый чужой» — человек САМ нажал «Взять под
    /// управление», и панель им управляет; «поднят не панелью» — панель этим сервером НЕ управляет,
    /// своей ссылки входа у неё нет, вопросы агента на телефон не придут, а обновить сервер DSH
    /// из панели нельзя. Прежняя общая строка («сервер поднят не панелью — панель им не управляет»)
    /// не говорила ни того, что за этим следует, ни одного пути назад.
    /// </summary>
    public static string SrvNotStartedByPanelTitle => Loc.T(nameof(SrvNotStartedByPanelTitle));

    /// <summary>Что за этим следует для человека: телефон и обновление сервера DSH.</summary>
    public static string SrvNotStartedByPanelNote => Loc.T(nameof(SrvNotStartedByPanelNote));

    /// <summary>Кнопка «поднять свой сервер заново» — единственный путь назад.</summary>
    public static string SrvRecoverButton => Loc.T(nameof(SrvRecoverButton));

    /// <summary>Заголовок окна вопроса у этого действия: оно НЕ «остановить сервер».</summary>
    public static string SrvRecoverTitle => Loc.T(nameof(SrvRecoverTitle));

    /// <summary>Ответ «да» в том же окне: «поднять свой сервер».</summary>
    public static string SrvRecoverButtonYes => Loc.T(nameof(SrvRecoverButtonYes));

    /// <summary>Подсказка кнопки «поднять свой сервер заново»: что произойдёт по нажатию.</summary>
    public static string TipRecoverOwnServerButton => Loc.T(nameof(TipRecoverOwnServerButton));

    /// <summary>
    /// Строка устройства, у которого «подключился» и «видели» — ОДИН миг (находка владельца
    /// 14.10.2026): две одинаковые отметки рядом читались бы как две разные величины.
    /// </summary>
    public static string PhoneDeviceOneMomentFormat => Loc.T(nameof(PhoneDeviceOneMomentFormat));

    /// <summary>Вопрос перед этим действием: через найденный сервер может идти работа человека.</summary>
    public static string SrvRecoverConfirmFormat => Loc.T(nameof(SrvRecoverConfirmFormat));

    /// <summary>Журнал: остановил найденный сервер, поднимаю свой.</summary>
    public static string SrvRecoverStoppedLogFormat => Loc.T(nameof(SrvRecoverStoppedLogFormat));

    /// <summary>Найденного сервера уже нет — поднимать свой на его место нечего.</summary>
    public static string SrvRecoverGoneFormat => Loc.T(nameof(SrvRecoverGoneFormat));

    /// <summary>Найденный сервер не остановлен — свой заново не поднят, и это сказано словами.</summary>
    public static string SrvRecoverRefusedFormat => Loc.T(nameof(SrvRecoverRefusedFormat));

    /// <summary>
    /// Раздел «Обновление»: почему обновить сервер DSH нельзя и куда идти (решение владельца
    /// 13.10.2026, ответ 3: сказать словами и предложить тот же путь).
    /// </summary>
    public static string EngineUpdateNoOwnServer => Loc.T(nameof(EngineUpdateNoOwnServer));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvGoneNothingToStopFormat => Loc.T(nameof(SrvGoneNothingToStopFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvListenerUnknownFormat => Loc.T(nameof(SrvListenerUnknownFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvNoEngine => Loc.T(nameof(SrvNoEngine));
    /// <summary>
    /// ЖУРНАЛ: ГДЕ ИСКАЛИ СЕРВЕР DSH (S-11, пачка B). Слова человеку о поиске больше не говорят —
    /// «PATH, %APPDATA%\npm, Program Files» ушли сюда, в журнал: без них отказ нечем разобрать.
    /// </summary>
    public static string SrvNoEngineWhereLogFormat => Loc.T(nameof(SrvNoEngineWhereLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvNothingToStopLogFormat => Loc.T(nameof(SrvNothingToStopLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvNotStartedYet => Loc.T(nameof(SrvNotStartedYet));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvPortBusyFormat => Loc.T(nameof(SrvPortBusyFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvPortBusyStartFormat => Loc.T(nameof(SrvPortBusyStartFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvPortFree => Loc.T(nameof(SrvPortFree));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvPortFreeFormat => Loc.T(nameof(SrvPortFreeFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvPortLeftBusyFormat => Loc.T(nameof(SrvPortLeftBusyFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvPortReplacedLogFormat => Loc.T(nameof(SrvPortReplacedLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvPortStillBusyFormat => Loc.T(nameof(SrvPortStillBusyFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvProcessUnknown => Loc.T(nameof(SrvProcessUnknown));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvRememberFailedFormat => Loc.T(nameof(SrvRememberFailedFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvStopEngineFailedLogFormat => Loc.T(nameof(SrvStopEngineFailedLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvStopped => Loc.T(nameof(SrvStopped));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvStoppedPortFreeLog => Loc.T(nameof(SrvStoppedPortFreeLog));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvStoppingAdoptedLogFormat => Loc.T(nameof(SrvStoppingAdoptedLogFormat));

    /// <summary>Строка сервера: состояние, отказ или строка журнала панели.</summary>
    public static string SrvStoppingEngineLogFormat => Loc.T(nameof(SrvStoppingEngineLogFormat));

    // --- автоподъём сервера при старте панели (решение владельца 26.09.2026) ----

    /// <summary>Строка журнала: автоподъём включён, панель поднимает свой сервер сама.</summary>
    public static string AutoStartEnabledLog => Loc.T(nameof(AutoStartEnabledLog));

    /// <summary>Строка журнала: у этого прогона нет права поднимать сервер — с причиной.</summary>
    public static string AutoStartRefusedLogFormat => Loc.T(nameof(AutoStartRefusedLogFormat));

    /// <summary>Причина отказа автоподъёма: прогон изолированный.</summary>
    public static string AutoStartRefusedIsolatedLog => Loc.T(nameof(AutoStartRefusedIsolatedLog));

    /// <summary>Причина отказа автоподъёма: это прогон проверки, а не запуск человеком.</summary>
    public static string AutoStartRefusedCheckRun => Loc.T(nameof(AutoStartRefusedCheckRun));

    /// <summary>Строка журнала: файлы состояния сервера в этом прогоне не читаются и не пишутся.</summary>
    public static string ServerStateFilesSuppressedLog => Loc.T(nameof(ServerStateFilesSuppressedLog));

    /// <summary>Строка журнала: опись поставленного на машину записана (сколько строк в ней).</summary>
    public static string InstalledInventoryWrittenLog => Loc.T(nameof(InstalledInventoryWrittenLog));

    /// <summary>Строка журнала: опись поставленного на машину записать не удалось (тип ошибки).</summary>
    public static string InstalledInventoryFailedFormat => Loc.T(nameof(InstalledInventoryFailedFormat));

    /// <summary>Строка журнала: права «только владелец» на файл ссылки поставить не удалось.</summary>
    public static string SrvEntryLinkRightsFailedFormat => Loc.T(nameof(SrvEntryLinkRightsFailedFormat));

    /// <summary>Строка журнала: автоподъём решил поднимать.</summary>
    public static string AutoStartStartingLog => Loc.T(nameof(AutoStartStartingLog));

    /// <summary>Строка журнала: автоподъём пропущен — рядом работает найденный DSH (замок от второго движка).</summary>
    public static string AutoStartSkipForeignFormat => Loc.T(nameof(AutoStartSkipForeignFormat));

    /// <summary>Строка журнала: автоподъём пропущен — панель уже управляет сервером.</summary>
    public static string AutoStartSkipManagedLog => Loc.T(nameof(AutoStartSkipManagedLog));

    /// <summary>Строка журнала: автоподъём пропущен — на порту уже кто-то отвечает.</summary>
    public static string AutoStartSkipBusyFormat => Loc.T(nameof(AutoStartSkipBusyFormat));

    // --- ссылка входа и кнопка «Открыть панель» ------------------------------
    //
    // ⚠️ Ни одна из этих строк НЕ СОДЕРЖИТ САМОЙ ССЫЛКИ и не принимает её подстановкой:
    // в ссылке токен, и показывать её человеку нельзя ни текстом, ни подсказкой.

    /// <summary>Подпись кнопки и пункта меню: открыть работу агента в браузере.</summary>
    public static string OpenAgentButton => Loc.T(nameof(OpenAgentButton));

    /// <summary>Кнопка «Открыть» в плитке «Адрес»: панель DSH в браузере (t74).</summary>
    public static string MainOpenAddressButton => Loc.T(nameof(MainOpenAddressButton));

    public static string TipMainOpenAddressButton => Loc.T(nameof(TipMainOpenAddressButton));

    public static string MainOpenAddressFailedTitle => Loc.T(nameof(MainOpenAddressFailedTitle));

    /// <summary>Подсказка под доступной кнопкой: работа агента откроется в браузере по щелчку человека.</summary>
    public static string OpenAgentReadyNote => Loc.T(nameof(OpenAgentReadyNote));

    /// <summary>Подсказка под недоступной кнопкой: сервер не работает.</summary>
    public static string OpenAgentNoServerNote => Loc.T(nameof(OpenAgentNoServerNote));

    /// <summary>Подсказка под недоступной кнопкой: ссылка входа ещё неизвестна.</summary>
    public static string OpenAgentNoLinkNote => Loc.T(nameof(OpenAgentNoLinkNote));

    /// <summary>Заголовок сообщения: открыть агента не удалось.</summary>
    public static string OpenAgentFailedTitle => Loc.T(nameof(OpenAgentFailedTitle));

    /// <summary>Заголовок сообщения: ссылка входа неизвестна.</summary>
    public static string OpenAgentNoLinkTitle => Loc.T(nameof(OpenAgentNoLinkTitle));

    /// <summary>Строка журнала: работа агента открыта в браузере по щелчку человека.</summary>
    public static string OpenAgentOpenedLog => Loc.T(nameof(OpenAgentOpenedLog));

    /// <summary>Строка журнала: открыть агента в браузере не удалось — с причиной.</summary>
    public static string OpenAgentOpenFailedLogFormat => Loc.T(nameof(OpenAgentOpenFailedLogFormat));

    /// <summary>Строка журнала: браузер не открываем — это прогон проверки, а не запуск человеком.</summary>
    public static string AgentBrowserSuppressedLog => Loc.T(nameof(AgentBrowserSuppressedLog));

    /// <summary>Строка журнала: ссылку входа сохранить не удалось — с причиной.</summary>
    public static string SrvEntryLinkSaveFailedLogFormat => Loc.T(nameof(SrvEntryLinkSaveFailedLogFormat));

    /// <summary>Строка журнала: ссылка входа получена и сохранена (в самой строке токена нет).</summary>
    public static string SrvEntryLinkFoundLogFormat => Loc.T(nameof(SrvEntryLinkFoundLogFormat));

    /// <summary>Строка журнала: ссылка входа получена и живёт только в памяти — писать её некуда.</summary>
    public static string SrvEntryLinkFoundInMemoryLogFormat => Loc.T(nameof(SrvEntryLinkFoundInMemoryLogFormat));

    /// <summary>Строка журнала: ссылка входа взята у панели 1.x (в самой строке токена нет).</summary>
    public static string SrvEntryLinkFromV1LogFormat => Loc.T(nameof(SrvEntryLinkFromV1LogFormat));

    /// <summary>Строка журнала: ссылка входа забыта — своего сервера больше нет.</summary>
    public static string SrvEntryLinkClearedLog => Loc.T(nameof(SrvEntryLinkClearedLog));

    // --- свой сервер, узнанный после перезапуска панели -----------------------

    /// <summary>Строка журнала: свой сервер записан на диск (порт и процесс).</summary>
    public static string SrvOwnServerRecordedLogFormat => Loc.T(nameof(SrvOwnServerRecordedLogFormat));

    /// <summary>Строка журнала: запись о своём сервере не сохранилась — с причиной.</summary>
    public static string SrvOwnServerRecordFailedLogFormat => Loc.T(nameof(SrvOwnServerRecordFailedLogFormat));

    /// <summary>Строка журнала: время создания своего процесса не прочитать — записывать нечего.</summary>
    public static string SrvOwnServerNoStartTimeLog => Loc.T(nameof(SrvOwnServerNoStartTimeLog));

    /// <summary>Строка журнала: свой сервер узнан по записи после перезапуска панели.</summary>
    public static string SrvOwnServerRestoredLogFormat => Loc.T(nameof(SrvOwnServerRestoredLogFormat));

    /// <summary>Запись о своём сервере: каким движком он поднят (путь и версия).</summary>
    public static string SrvOwnServerEngineLogFormat => Loc.T(nameof(SrvOwnServerEngineLogFormat));

    /// <summary>Свой сервер узнан по ПУТИ ДВИЖКА (третья примета владения, этап E3).</summary>
    public static string SrvOwnServerRestoredByEngineLogFormat => Loc.T(nameof(SrvOwnServerRestoredByEngineLogFormat));

    /// <summary>Строка журнала: запись о своём сервере устарела и снята.</summary>
    public static string SrvOwnServerStaleLogFormat => Loc.T(nameof(SrvOwnServerStaleLogFormat));

    /// <summary>
    /// Слова человеку (и строка журнала): устаревшую запись о своём сервере НЕ удаётся убрать —
    /// файл занят или закрыт правами. Говорится ОДИН раз после лимита попыток, а не каждую секунду:
    /// осмотр идёт раз в секунду, и повторять это значило бы утопить в себе журнал.
    /// </summary>
    public static string SrvOwnServerForgetRefusedFormat => Loc.T(nameof(SrvOwnServerForgetRefusedFormat));

    /// <summary>Строка журнала: запись о своём сервере снята при остановке.</summary>
    public static string SrvOwnServerClearedLogFormat => Loc.T(nameof(SrvOwnServerClearedLogFormat));

    /// <summary>Отказ: записи о своём сервере нет — гасить по ней нечем.</summary>
    public static string SrvOwnRecordMissingLog => Loc.T(nameof(SrvOwnRecordMissingLog));

    /// <summary>Отказ: своего сервера на порту уже нет — гасить нечего.</summary>
    public static string SrvOwnGoneNothingToStopFormat => Loc.T(nameof(SrvOwnGoneNothingToStopFormat));

    // --- замки движка (разведка этапа B, 10.10.2026) --------------------------

    /// <summary>Строка журнала: мёртвый замок движка убран — путь и номер мёртвого процесса.</summary>
    public static string EngineLockStaleRemovedLogFormat => Loc.T(nameof(EngineLockStaleRemovedLogFormat));

    /// <summary>Строка журнала: мёртвый замок назван, но убрать его не удалось.</summary>
    public static string EngineLockStaleKeptLogFormat => Loc.T(nameof(EngineLockStaleKeptLogFormat));

    /// <summary>Строка журнала: замок ЖИВОГО владельца — не тронут (путь и номер процесса).</summary>
    public static string EngineLockLiveLogFormat => Loc.T(nameof(EngineLockLiveLogFormat));

    /// <summary>Строка журнала: в замке не номер процесса — владельца не проверить, не тронуто.</summary>
    public static string EngineLockUnreadableLogFormat => Loc.T(nameof(EngineLockUnreadableLogFormat));

    /// <summary>Строка журнала: у прогона нет права на данные панели — замки не трогаются вовсе.</summary>
    public static string EngineLockNoRightLog => Loc.T(nameof(EngineLockNoRightLog));

    /// <summary>Строка журнала: гашу свой сервер по записи — процесс, PID и порт.</summary>
    public static string SrvStoppingOwnByRecordLogFormat => Loc.T(nameof(SrvStoppingOwnByRecordLogFormat));

    /// <summary>Строка журнала: гашение своего сервера по записи не удалось — с причиной.</summary>
    public static string SrvOwnStopFailedLogFormat => Loc.T(nameof(SrvOwnStopFailedLogFormat));

    /// <summary>Состояние: свой сервер погасить не удалось — порт и причина.</summary>
    public static string SrvOwnStopFailedFormat => Loc.T(nameof(SrvOwnStopFailedFormat));

    /// <summary>Строка журнала: порт стал нашим — прежнее согласие на найденный сервер забыто.</summary>
    public static string SrvConsentForgottenOwnPortFormat => Loc.T(nameof(SrvConsentForgottenOwnPortFormat));

    /// <summary>Замечание плана копии: файл ссылки входа в «копию для передачи» не кладётся.</summary>
    public static string BackupEntryLinkNote => Loc.T(nameof(BackupEntryLinkNote));

    /// <summary>Замечание в настройках: порт из файла — умолчание прежней версии панели и заменён.</summary>
    public static string SettingsPortMigratedFormat => Loc.T(nameof(SettingsPortMigratedFormat));

    /// <summary>Замечание плана: архив лежит в корне копируемого дерева.</summary>
    public static string BackupArchiveInRootFormat => Loc.T(nameof(BackupArchiveInRootFormat));

    /// <summary>Отчёт копии: путь архива не разобран — с причиной.</summary>
    public static string BackupArchivePathBrokenFormat => Loc.T(nameof(BackupArchivePathBrokenFormat));

    /// <summary>Отчёт копии: план не собрался — с причиной.</summary>
    public static string BackupCannotBuildFormat => Loc.T(nameof(BackupCannotBuildFormat));

    /// <summary>Строка отчёта: копия снята — объём, число файлов, время и чем снята.</summary>
    public static string BackupEngineDoneFormat => Loc.T(nameof(BackupEngineDoneFormat));

    /// <summary>Замечание описи: копия снята на работающем сервере, и это не «застывшее» состояние.</summary>
    public static string BackupEngineLiveCopyNote => Loc.T(nameof(BackupEngineLiveCopyNote));

    /// <summary>Замечание плана: движка и Node нет — копия несамодостаточна.</summary>
    public static string BackupEngineNotFound => Loc.T(nameof(BackupEngineNotFound));

    /// <summary>
    /// ОТКАЗ ПЛАНА: машинная установка движка не берётся — она вне корня прогона, а права нет
    /// (находка C1 CH-08). Это НЕ «движка нет»: он найден и не положен, и слова у факта свои.
    /// </summary>
    public static string BackupEngineOutsideRunRoot => Loc.T(nameof(BackupEngineOutsideRunRoot));

    /// <summary>
    /// ОТКАЗ ПЛАНА: рабочая папка вне корня прогона не берётся (находка C1 CH-11): в изолированный
    /// корень её может положить накат настроек из архива, и это данные человека, а не объём.
    /// </summary>
    public static string BackupWorkingFolderOutsideRunRootFormat =>
        Loc.T(nameof(BackupWorkingFolderOutsideRunRootFormat));

    /// <summary>
    /// ОТКАЗ ПЛАНА: каталог ключей вне корня прогона не берётся (находка C1 CH-11) — ключи вне
    /// своего корня не «ключи прогона», и отказ называется, а не выдаётся за «ключей нет».
    /// </summary>
    public static string BackupKeyDirOutsideRunRootFormat => Loc.T(nameof(BackupKeyDirOutsideRunRootFormat));

    /// <summary>Замечание плана: один корень содержит другой.</summary>
    public static string BackupFolderContainsFormat => Loc.T(nameof(BackupFolderContainsFormat));

    /// <summary>Замечание плана: папка копий внутри копируемого дерева — иначе копия росла бы вдвое.</summary>
    public static string BackupFolderInsideRootFormat => Loc.T(nameof(BackupFolderInsideRootFormat));

    /// <summary>Замечание плана: один корень лежит внутри другого.</summary>
    public static string BackupFolderNestedFormat => Loc.T(nameof(BackupFolderNestedFormat));

    /// <summary>Замечание плана: каталог ключей оказался корнем диска, имени для группы у него нет.</summary>
    public static string BackupKeyDirIsDriveRootFormat => Loc.T(nameof(BackupKeyDirIsDriveRootFormat));

    /// <summary>Одно место на всю панель: слова про пустой план (чистая машина, терять нечего).</summary>
    public static string BackupNothingToLose => Loc.T(nameof(BackupNothingToLose));

    /// <summary>Отчёт копии: снять не удалось — с причиной.</summary>
    public static string BackupNotTakenFormat => Loc.T(nameof(BackupNotTakenFormat));

    /// <summary>Замечание описи: проверить архив нечем, и ложного «проверено» не будет.</summary>
    public static string BackupNoVerifier => Loc.T(nameof(BackupNoVerifier));

    /// <summary>Замечание плана: каталог глобальных пакетов не определён по пути движка.</summary>
    public static string BackupNpmDirUnknownFormat => Loc.T(nameof(BackupNpmDirUnknownFormat));

    /// <summary>Отказ: по пути нет ни файла, ни каталога.</summary>
    public static string BackupPathMissing => Loc.T(nameof(BackupPathMissing));

    /// <summary>Отказ: путь не задан.</summary>
    public static string BackupPathNotSet => Loc.T(nameof(BackupPathNotSet));

    /// <summary>Строка отчёта плана: собрать копию нельзя — с причиной.</summary>
    public static string BackupPlanCannotBuildFormat => Loc.T(nameof(BackupPlanCannotBuildFormat));

    /// <summary>Отказ без причины: пустой план обязан быть назван словами (дефект Д2).</summary>
    public static string BackupPlanEmptyNoReason => Loc.T(nameof(BackupPlanEmptyNoReason));

    /// <summary>Замечание плана: названного каталога ключей нет на диске — с назначением.</summary>
    public static string BackupPlanKeyDirMissingFormat => Loc.T(nameof(BackupPlanKeyDirMissingFormat));

    /// <summary>Подстановка причины, когда её нет: пустое место хуже честного «не названа».</summary>
    public static string BackupReasonUnnamed => Loc.T(nameof(BackupReasonUnnamed));

    /// <summary>Замечание описи: права архива закрыть не удалось — с причиной от Windows.</summary>
    public static string BackupRightsNotRestrictedFormat => Loc.T(nameof(BackupRightsNotRestrictedFormat));

    /// <summary>Дописано к отчёту: права закрыть не удалось, и это прямо названо.</summary>
    public static string BackupRightsOpenWarning => Loc.T(nameof(BackupRightsOpenWarning));

    /// <summary>Дописано к отчёту: права архива закрыты на владельца.</summary>
    public static string BackupRightsOwnerOnly => Loc.T(nameof(BackupRightsOwnerOnly));

    /// <summary>Что кладёт в копию корень домашнего каталога движка.</summary>
    public static string BackupRootDshHome => Loc.T(nameof(BackupRootDshHome));

    /// <summary>Что кладёт в копию корень глобальных пакетов npm.</summary>
    public static string BackupRootEnginePackages => Loc.T(nameof(BackupRootEnginePackages));

    /// <summary>Что кладёт в копию корень каталога приватных ключей.</summary>
    public static string BackupRootKeys => Loc.T(nameof(BackupRootKeys));

    /// <summary>Что кладёт в копию корень Node.</summary>
    public static string BackupRootNode => Loc.T(nameof(BackupRootNode));

    /// <summary>Что кладёт в копию корень папки панели.</summary>
    public static string BackupRootPanel => Loc.T(nameof(BackupRootPanel));

    /// <summary>
    /// Замечание в отчёте копии (2.2.1): собственный журнал панели в копию не берётся — это не
    /// данные человека, и после наката история журнала начинается заново.
    /// </summary>
    public static string BackupPanelLogNotCopiedNote => Loc.T(nameof(BackupPanelLogNotCopiedNote));

    /// <summary>Строка отчёта плана: сколько корней и что в них.</summary>
    public static string BackupRootsFormat => Loc.T(nameof(BackupRootsFormat));

    /// <summary>Что кладёт в копию корень рабочей папки.</summary>
    public static string BackupRootWorkingFolder => Loc.T(nameof(BackupRootWorkingFolder));

    /// <summary>Замечание плана: два корня оказались одной папкой.</summary>
    public static string BackupSameFolderFormat => Loc.T(nameof(BackupSameFolderFormat));

    /// <summary>Отказ плана: две группы с одним именем — записи смешались бы. Здесь не замечание, а отказ.</summary>
    public static string BackupSameGroupNameFormat => Loc.T(nameof(BackupSameGroupNameFormat));

    /// <summary>Отказ: текущего пользователя определить не удалось.</summary>
    public static string BackupUserUnknown => Loc.T(nameof(BackupUserUnknown));

    /// <summary>Отказ копии: валидатор нашёл поломку, архив оставлен для разбора и копией не считается.</summary>
    public static string BackupVerifyFailedFormat => Loc.T(nameof(BackupVerifyFailedFormat));

    /// <summary>Замечание плана: рабочая папка не задана, и это не «тихая потеря».</summary>
    public static string BackupWorkDirNotSet => Loc.T(nameof(BackupWorkDirNotSet));

    /// <summary>Дописано к отчёту: валидатор нашёл поломку.</summary>
    public static string BackupZipBroken => Loc.T(nameof(BackupZipBroken));


    /// <summary>Дописано к отчёту: сторонний валидатор архив принял.</summary>
    public static string BackupZipVerified => Loc.T(nameof(BackupZipVerified));

    /// <summary>Отчёт: 7-Zip не найден, копия делается своими силами.</summary>
    public static string SevenZipMissing => Loc.T(nameof(SevenZipMissing));

    /// <summary>Отказ 7-Zip: добавлять нечего — путь пуст.</summary>
    public static string SevenZipNothingToAdd => Loc.T(nameof(SevenZipNothingToAdd));

    /// <summary>Отказ 7-Zip: процесс не запустился.</summary>
    public static string SevenZipNotStarted => Loc.T(nameof(SevenZipNotStarted));

    /// <summary>Отказ 7-Zip: у корня нет имени папки.</summary>
    public static string SevenZipRootHasNoName => Loc.T(nameof(SevenZipRootHasNoName));

    /// <summary>Отказ 7-Zip: у корня нет родительского каталога.</summary>
    public static string SevenZipRootHasNoParent => Loc.T(nameof(SevenZipRootHasNoParent));

    /// <summary>Отказ 7-Zip: не уложился в срок — срок назван.</summary>
    public static string SevenZipTimeoutFormat => Loc.T(nameof(SevenZipTimeoutFormat));

    /// <summary>Отказ чтения: архива нет по пути (путь под маской).</summary>
    public static string ZipArchiveMissingFormat => Loc.T(nameof(ZipArchiveMissingFormat));

    /// <summary>Отказ чтения: путь к архиву не задан.</summary>
    public static string ZipArchivePathNotSet => Loc.T(nameof(ZipArchivePathNotSet));

    /// <summary>Отказ: в архиве нет ни одного файла.</summary>
    public static string ZipCreatedEmpty => Loc.T(nameof(ZipCreatedEmpty));

    /// <summary>Отказ: архив создан, но не читается — копией не считается.</summary>
    public static string ZipCreatedUnreadable => Loc.T(nameof(ZipCreatedUnreadable));

    /// <summary>Отказ записи: архив не создать по пути (путь под маской) — с причиной.</summary>
    public static string ZipCreateFailedFormat => Loc.T(nameof(ZipCreateFailedFormat));

    /// <summary>Отказ: записи архива не перечислить — описи не собрать.</summary>
    public static string ZipEntriesUnreadableFormat => Loc.T(nameof(ZipEntriesUnreadableFormat));

    /// <summary>Отказ: файл не прочитан — имя, путь под маской, тип ошибки и её слова.</summary>
    public static string ZipFileUnreadableFormat => Loc.T(nameof(ZipFileUnreadableFormat));

    /// <summary>Строка группы архива: пусто без причины.</summary>
    public static string ZipGroupEmptyFormat => Loc.T(nameof(ZipGroupEmptyFormat));

    /// <summary>Строка группы архива: пусто, и названа причина.</summary>
    public static string ZipGroupEmptyWithNoteFormat => Loc.T(nameof(ZipGroupEmptyWithNoteFormat));

    /// <summary>Отказ поиска группы: записей нет.</summary>
    public static string ZipGroupEntriesMissing => Loc.T(nameof(ZipGroupEntriesMissing));

    /// <summary>Строка группы архива: имя группы и число файлов.</summary>
    public static string ZipGroupFilesFormat => Loc.T(nameof(ZipGroupFilesFormat));

    /// <summary>Отказ поиска группы: записи лежат под другими именами — они названы.</summary>
    public static string ZipGroupForeignNamesFormat => Loc.T(nameof(ZipGroupForeignNamesFormat));

    /// <summary>Отказ поиска группы: имя не задано.</summary>
    public static string ZipGroupNameNotSet => Loc.T(nameof(ZipGroupNameNotSet));

    /// <summary>Отказ раскладки: две группы с одним именем.</summary>
    public static string ZipLayoutDuplicateGroupFormat => Loc.T(nameof(ZipLayoutDuplicateGroupFormat));

    /// <summary>Отказ раскладки: имя группы не совпало с именем папки на диске.</summary>
    public static string ZipLayoutGroupMismatchFormat => Loc.T(nameof(ZipLayoutGroupMismatchFormat));

    /// <summary>
    /// Причина раскладки: имя группы ВЛОЖЕННОЕ (так зовутся каталоги ключей — <c>keys/1-ssh</c>),
    /// и потому архив пишет сама панель. Это НОРМА, а не отказ продукта: каталоги ключей носят
    /// имена 1.x намеренно, чтобы человек читал архив как привык.
    ///
    /// ⚠️ Слова причины — по замечанию владельца 09.10.2026: прежняя редакция («имя группы «{0}»
    /// вложенное — 7-Zip так не умеет») читалась как поломка копии, хотя копия снялась верно.
    /// </summary>
    public static string ZipLayoutNestedGroupFormat => Loc.T(nameof(ZipLayoutNestedGroupFormat));

    /// <summary>Отказ раскладки: у источника нет имени папки — это корень диска.</summary>
    public static string ZipLayoutNoFolderNameFormat => Loc.T(nameof(ZipLayoutNoFolderNameFormat));

    /// <summary>Решение раскладки: 7-Zip нет, архивируем встроенным писателем.</summary>
    public static string ZipLayoutNoSevenZip => Loc.T(nameof(ZipLayoutNoSevenZip));

    /// <summary>Отказ раскладки: источников нет.</summary>
    public static string ZipLayoutNoSources => Loc.T(nameof(ZipLayoutNoSources));

    /// <summary>Отказ раскладки: у источника нет имени группы.</summary>
    public static string ZipLayoutSourceNoGroupFormat => Loc.T(nameof(ZipLayoutSourceNoGroupFormat));

    /// <summary>Отказ чтения описи: архива нет по пути (путь под маской).</summary>
    public static string ZipManifestArchiveMissingFormat => Loc.T(nameof(ZipManifestArchiveMissingFormat));

    /// <summary>Отказ чтения описи: она пуста.</summary>
    public static string ZipManifestEmpty => Loc.T(nameof(ZipManifestEmpty));

    /// <summary>Отказ чтения описи: записи описи в архиве нет — это не наша копия.</summary>
    public static string ZipManifestEntryMissingFormat => Loc.T(nameof(ZipManifestEntryMissingFormat));

    /// <summary>Замечание: опись чужого вида — это не копия панели.</summary>
    public static string ZipManifestForeignKindFormat => Loc.T(nameof(ZipManifestForeignKindFormat));

    /// <summary>Находка: опись лежит под другим именем — оно названо.</summary>
    public static string ZipManifestFoundUnderFormat => Loc.T(nameof(ZipManifestFoundUnderFormat));

    /// <summary>Отказ чтения описи: ошибка JSON — названа строка.</summary>
    public static string ZipManifestJsonErrorFormat => Loc.T(nameof(ZipManifestJsonErrorFormat));

    /// <summary>Состояние описи: её нет.</summary>
    public static string ZipManifestMissing => Loc.T(nameof(ZipManifestMissing));

    /// <summary>Отказ чтения описи: не читается — с типом ошибки.</summary>
    public static string ZipManifestNotReadableFormat => Loc.T(nameof(ZipManifestNotReadableFormat));

    /// <summary>Отказ: опись не легла в архив — тип ошибки и её слова.</summary>
    public static string ZipManifestNotWrittenFormat => Loc.T(nameof(ZipManifestNotWrittenFormat));

    /// <summary>Отказ чтения описи: путь к архиву не задан.</summary>
    public static string ZipManifestPathNotSet => Loc.T(nameof(ZipManifestPathNotSet));

    /// <summary>Состояние описи: прочитана.</summary>
    public static string ZipManifestRead => Loc.T(nameof(ZipManifestRead));

    /// <summary>Состояние описи: не разбирается.</summary>
    public static string ZipManifestUnreadable => Loc.T(nameof(ZipManifestUnreadable));

    /// <summary>Замечание: версия описи новее той, что понимает панель.</summary>
    public static string ZipManifestVersionFormat => Loc.T(nameof(ZipManifestVersionFormat));

    /// <summary>Строка отчёта: архив не создан — с причиной.</summary>
    public static string ZipNotCreatedFormat => Loc.T(nameof(ZipNotCreatedFormat));

    /// <summary>Строка отчёта: архив не читается — с причиной.</summary>
    public static string ZipNotReadableFormat => Loc.T(nameof(ZipNotReadableFormat));

    /// <summary>Строка отчёта: архив читается — число файлов и состояние описи.</summary>
    public static string ZipReadSummaryFormat => Loc.T(nameof(ZipReadSummaryFormat));

    /// <summary>Подстановка причины, когда её нет.</summary>
    public static string ZipReasonUnnamed => Loc.T(nameof(ZipReasonUnnamed));

    /// <summary>Замечание: 7-Zip не справился, переходим на встроенный писатель.</summary>
    public static string ZipSevenZipFailedFormat => Loc.T(nameof(ZipSevenZipFailedFormat));

    /// <summary>Строка отчёта: копия снята — объём, число файлов, время и чем снята (встроенный писатель).</summary>
    public static string ZipSummaryDoneFormat => Loc.T(nameof(ZipSummaryDoneFormat));

    /// <summary>Дописано к отчёту: сколько записей с выходом за каталог.</summary>
    public static string ZipUnsafeEntriesFormat => Loc.T(nameof(ZipUnsafeEntriesFormat));

    // --- накат: строки движка Restore\RestoreEngine.cs (перенос на словари, этап 5) -----------
    //
    // Строки, которые человек читает в ПЛАНЕ наката, в его ИТОГЕ и в отказах ссылок — то есть
    // в окне копий и в режиме наката без окна (`--restore`). Перенесены ДОСЛОВНО: на этих текстах
    // стоят проверки (`tests\DshPanel.Tests\RestoreTests.cs`, `BackupJunctionTests.cs`,
    // `BackupKeyTests.cs`, `RestoreEmptyMachineTests.cs`), и пересказ сломал бы не перевод,
    // а доказательство.
    //
    // Имя говорит, ЧТО в строке: оно и есть то, что человек увидит при пропаже перевода
    // (`docs\LOCALIZATION.md` §8), а «Rest01» ему не скажет ничего. Строка с подстановками
    // оканчивается на `Format`.
    //
    // ⚠️ Разделители (« · », «; », отступ в два пробела) ключами НЕ стали: букв в них нет,
    // и переводить их нечего — так же сделано в `Backup\ZipReader.cs` и `Backup\BackupPlan.cs`.
    //
    // ⚠️ Итог наката и строка окна — РАЗНЫЕ строки, и это не разнобой: движок говорит
    // «накат сделан / накат НЕПОЛНЫЙ / накат не сделан» (с числами и причиной), а окно добавляет
    // к этому «Копия разложена…» (`RestoreDoneFormat`, `RestoreIncompleteFormat`,
    // `RestoreFailedFormat`). Путать их нельзя: первое — отчёт движка, второе — подпись окна.

    /// <summary>Строка группы в плане и в отчёте о раскладке: имя группы, цель под маской, число файлов. Одна на две точки — человек видит одно и то же до наката и после.</summary>
    public static string RestoreGroupLandsFormat => Loc.T(nameof(RestoreGroupLandsFormat));

    /// <summary>Группа, которая НЕ раскладывается, и причина словами. Пустая цель — решение человека, а не ошибка: молчание о ней человек прочитал бы как потерю данных.</summary>
    public static string RestoreGroupNotLaidOutFormat => Loc.T(nameof(RestoreGroupNotLaidOutFormat));

    /// <summary>План не собрался: причина названа прямо, потому что «накат невозможен» без «почему» — отписка.</summary>
    public static string RestorePlanImpossibleFormat => Loc.T(nameof(RestorePlanImpossibleFormat));

    /// <summary>План собрался: сколько файлов, в скольких группах и что за группы. Это ответ на «что именно я собираюсь наложить».</summary>
    public static string RestorePlanReadyFormat => Loc.T(nameof(RestorePlanReadyFormat));

    /// <summary>Дописано к плану, когда в архиве есть записи с выходом за каталог: пропуск обязан быть виден, а не выглядеть тихой потерей.</summary>
    public static string RestorePlanUnsafeSkippedFormat => Loc.T(nameof(RestorePlanUnsafeSkippedFormat));

    // --- таблица «что вернём» (п. 32 `docs\DESIGN.md`) ----------------------
    //
    // Слова владельца: *«Что вернём, копия? Текст очень неструктурированный, просто сплошной,
    // и читать невозможно»*. Приём тот же, что у таблицы копий (п. 29): группы и строки, а не
    // абзац. Подписи колонок называют то, что человек и спрашивает: что за группа, куда ляжет,
    // сколько в ней файлов и что с ней будет.

    /// <summary>Заголовок колонки: что за группа и что с ней будет — ДВЕ колонки плана (t7, вид В).</summary>
    public static string RestoreTableWhat => Loc.T(nameof(RestoreTableWhat));

    /// <summary>Заголовок второй колонки: вернётся или почему нет.</summary>
    public static string RestoreTableOutcome => Loc.T(nameof(RestoreTableOutcome));

    /// <summary>Состояние группы: она раскладывается.</summary>
    public static string RestoreTableLands => Loc.T(nameof(RestoreTableLands));

    /// <summary>Состояние группы, которая не раскладывается и причины не назвала: молчащая клетка читалась бы как «всё в порядке».</summary>
    public static string RestoreTableNotLands => Loc.T(nameof(RestoreTableNotLands));

    /// <summary>
    /// Итоговая строка под таблицей: сколько файлов и в скольких группах вернётся. Короткая —
    /// подробности стоят в строках.
    ///
    /// ⚠️ Число файлов — только по ВЫБРАННЫМ группам («к восстановлению»), а не по всему архиву:
    /// иначе счётчик спорил бы со строками таблицы, где у группы стоит «не вернётся».
    /// </summary>
    public static string RestoreTableSummaryFormat => Loc.T(nameof(RestoreTableSummaryFormat));

    /// <summary>Итог наката, которому показывать больше нечего: не легло ничего. Коротко — но с причиной, а не просто «не сделано».</summary>
    public static string RestoreNotDoneFormat => Loc.T(nameof(RestoreNotDoneFormat));

    /// <summary>Итог удачного наката: число файлов, объём и время. Слово «сделан» здесь не украшение — им человек отличается от «НЕПОЛНЫЙ».</summary>
    public static string RestoreDoneSummaryFormat => Loc.T(nameof(RestoreDoneSummaryFormat));

    /// <summary>Итог НЕПОЛНОГО наката (находка В6): данные легли, но не все, и причина названа. «Не сделано» здесь — ложь, а «сделано» — тоже.</summary>
    public static string RestoreIncompleteSummaryFormat => Loc.T(nameof(RestoreIncompleteSummaryFormat));

    /// <summary>Дописано к итогу, когда ссылки созданы: число нужно, потому что без ссылок часть профиля движка не заработает.</summary>
    public static string RestoreLinksCreatedFormat => Loc.T(nameof(RestoreLinksCreatedFormat));

    /// <summary>Дописано к итогу: куда легла предохранительная копия. Это путь назад, и человек должен знать, где он лежит.</summary>
    public static string RestoreSafetyCopyPathFormat => Loc.T(nameof(RestoreSafetyCopyPathFormat));

    /// <summary>Дописано к итогу: что пропущено — одним перечислением через точку с запятой.</summary>
    public static string RestoreSkippedFormat => Loc.T(nameof(RestoreSkippedFormat));

    /// <summary>Отказ: накат без явного пути к архиву не делается — иначе панель угадывала бы, что раскладывать.</summary>
    public static string RestoreArchivePathNotSet => Loc.T(nameof(RestoreArchivePathNotSet));

    /// <summary>Отказ: «архив без нашей описи», и подстановкой идёт то, чего именно не хватает (слова уже сказаны чтением архива).</summary>
    public static string RestoreManifestMissingFormat => Loc.T(nameof(RestoreManifestMissingFormat));

    /// <summary>Отказ: опись чужого вида — это не копия панели. Вид назван: по нему человек поймёт, что за архив ему попался.</summary>
    public static string RestoreForeignKindFormat => Loc.T(nameof(RestoreForeignKindFormat));

    /// <summary>Отказ: опись новее понимаемой. Названы обе версии и что делать: молчаливая раскладка такого архива разошлась бы с замыслом.</summary>
    public static string RestoreManifestNewerFormat => Loc.T(nameof(RestoreManifestNewerFormat));

    /// <summary>Замечание группе: в описи не записан путь источника, значит раскладывать её не по чему. Это названная причина, а не пустая группа.</summary>
    public static string RestoreSourcePathNotRecorded => Loc.T(nameof(RestoreSourcePathNotRecorded));

    /// <summary>Отказ: в описи нет ни одной группы — раскладывать нечего.</summary>
    public static string RestoreNoGroups => Loc.T(nameof(RestoreNoGroups));

    /// <summary>Отказ: записи архива не попали ни в одну группу описи — так выглядит копия ПРЕЖНЕЙ панели (у v1 имена понятий не совпадали с именами папок). Разложить её «по догадке» значит потерять данные.</summary>
    public static string RestoreOldPanelArchive => Loc.T(nameof(RestoreOldPanelArchive));

    /// <summary>Замечание плана: сколько в архиве записей с выходом за каталог. Они не будут разложены, и об этом говорят ДО наката.</summary>
    public static string RestoreUnsafeEntriesFormat => Loc.T(nameof(RestoreUnsafeEntriesFormat));

    /// <summary>Замечание плана: сколько в описи ссылок-джункций. Архив их содержимым не несёт — они создаются заново после раскладки.</summary>
    public static string RestoreLinksInManifestFormat => Loc.T(nameof(RestoreLinksInManifestFormat));

    /// <summary>Замечание плана: движок и Node в копии есть, но по умолчанию не возвращаются, и причина сказана — подмена работающего движка копией ломает то, что уже работает.</summary>
    public static string RestoreEngineNotReturned => Loc.T(nameof(RestoreEngineNotReturned));

    /// <summary>Замечание плана: ключи в копии есть, а согласия на них нет. Подстановкой идёт само правило (<c>RestoreKeysNeedConsent</c>): одно правило — один текст, а не два похожих.</summary>
    public static string RestoreKeysNotReturnedFormat => Loc.T(nameof(RestoreKeysNotReturnedFormat));

    /// <summary>Замечание плана про файл ключей движка: пустой файл ключа роняет движок целиком, поэтому такой файл не возвращается.</summary>
    public static string RestoreCredentialsFileNote => Loc.T(nameof(RestoreCredentialsFileNote));

    /// <summary>Причина отказа плана: ни одна группа не выбрана к раскладке. Это не «план не собрался», а решение человека — и названо оно отдельно.</summary>
    public static string RestoreNoGroupSelected => Loc.T(nameof(RestoreNoGroupSelected));

    /// <summary>Отказ наката: он не начат, потому что не собрался план. Причина плана идёт подстановкой, а не пересказом.</summary>
    public static string RestoreNotStartedFormat => Loc.T(nameof(RestoreNotStartedFormat));

    /// <summary>Замечание наката на работающем сервере: живой движок держит файлы сессий и дописывает их. Допущение «на ходу» называется словами, а не подразумевается.</summary>
    public static string RestoreServerRunningNote => Loc.T(nameof(RestoreServerRunningNote));

    /// <summary>Строка хода работы: снимается предохранительная копия. Человек видит, что панель не молчит перед первой записью.</summary>
    public static string RestoreProgressSafetyCopy => Loc.T(nameof(RestoreProgressSafetyCopy));

    /// <summary>Замечание наката на пустой машине (дефект Д1): предохранительная копия не нужна, потому что терять нечего. Слова про пустой план идут подстановкой — они одни на всю панель (<c>BackupPlan.NothingToLoseText</c>).</summary>
    public static string RestoreSafetyCopyNotNeededFormat => Loc.T(nameof(RestoreSafetyCopyNotNeededFormat));

    /// <summary>Отказ: предохранительную копию снять не удалось, и накат без пути назад не начинается вовсе. Причина копии — подстановкой.</summary>
    public static string RestoreSafetyCopyFailedFormat => Loc.T(nameof(RestoreSafetyCopyFailedFormat));

    /// <summary>
    /// Отказ наката, когда ссылки не легли: число из общего, а причина — в строке пропущенных.
    ///
    /// ⚠️ Это НЕ <c>RestoreLinksNotCreatedFormat</c> («ссылок не легло»): там ЗАМЕЧАНИЕ, здесь
    /// ПРИЧИНА ОТКАЗА, и на разные формулировки стоят разные проверки
    /// (`BackupJunctionTests.Ссылки_не_легли_накат_неполный_и_данные_на_месте` считает вхождения
    /// «создать не удалось»). Слить их значило бы сломать проверку, а не убрать повтор.
    /// </summary>
    public static string RestoreLinksCreateFailedFormat => Loc.T(nameof(RestoreLinksCreateFailedFormat));

    /// <summary>Строка пропущенных: сколько записей с выходом за каталог не разложено.</summary>
    public static string RestoreSkippedUnsafeEntriesFormat => Loc.T(nameof(RestoreSkippedUnsafeEntriesFormat));

    /// <summary>Строка пропущенных: сколько записей шло сквозь junction-ссылку — такая запись переписала бы ГЛОБАЛЬНЫЙ движок вместо копии.</summary>
    public static string RestoreSkippedThroughLinkFormat => Loc.T(nameof(RestoreSkippedThroughLinkFormat));

    /// <summary>Строка пропущенных: файл ключа, который не хранит ни одного ключа, — на нём движок падает целиком, и сервер не поднимается вовсе.</summary>
    public static string RestoreSkippedEmptyCredentials => Loc.T(nameof(RestoreSkippedEmptyCredentials));

    /// <summary>Строка пропущенных: записи БЕЗ ГРУППЫ в описи — настоящий сигнал (вида у них нет вовсе). Отличается от невыбранных групп намеренно (дефект Д5).</summary>
    public static string RestoreUnmatchedEntriesFormat => Loc.T(nameof(RestoreUnmatchedEntriesFormat));

    /// <summary>Пример записи без группы. Не больше двух имён — иначе настоящий сигнал тонет в списке.</summary>
    public static string RestoreUnmatchedEntryFormat => Loc.T(nameof(RestoreUnmatchedEntryFormat));

    /// <summary>Строка пропущенных: записи НЕВЫБРАННЫХ групп. Группа в описи есть, просто человек её не выбрал, — и это не потеря (дефект Д5).</summary>
    public static string RestoreUnselectedEntriesFormat => Loc.T(nameof(RestoreUnselectedEntriesFormat));

    /// <summary>Пример записи невыбранной группы — как и у записей без группы, не больше двух имён.</summary>
    public static string RestoreUnselectedEntryFormat => Loc.T(nameof(RestoreUnselectedEntryFormat));

    /// <summary>Строка пропущенных: сколько файлов было занято. «Легло всё» и «легло почти всё» — разные вещи, и молчать об этом нельзя.</summary>
    public static string RestoreLockedFilesFormat => Loc.T(nameof(RestoreLockedFilesFormat));

    /// <summary>Отказ: ни один файл не лёг на место. Показывать больше нечего, поэтому строка короткая — в отличие от неполного наката.</summary>
    public static string RestoreNothingLanded => Loc.T(nameof(RestoreNothingLanded));

    /// <summary>Причина отказа наката: занятые файлы. Данные при этом легли не целиком, и это сказано прямо, а не умолчано.</summary>
    public static string RestoreLockedFilesFailedFormat => Loc.T(nameof(RestoreLockedFilesFailedFormat));

    /// <summary>Причина, по которой группа панели не раскладывается: настройки и состояние возвращаются только по отдельному согласию, и это правило v1.</summary>
    public static string RestorePanelNeedsConsent => Loc.T(nameof(RestorePanelNeedsConsent));

    /// <summary>Причина: в описи нет пути рабочей папки — группу проектов раскладывать не по чему.</summary>
    public static string RestoreWorkingFolderPathEmpty => Loc.T(nameof(RestoreWorkingFolderPathEmpty));

    /// <summary>Находка В3: копия снята с другой рабочей папкой, чем нынешняя. Названы оба пути и то, что поправить в настройках: сессии движка привязаны к пути.</summary>
    public static string RestoreWorkingFolderDiffersFormat => Loc.T(nameof(RestoreWorkingFolderDiffersFormat));

    /// <summary>Причина, по которой группа движка не раскладывается: движок и Node возвращаются только по отдельному согласию.</summary>
    public static string RestoreEngineNeedsConsent => Loc.T(nameof(RestoreEngineNeedsConsent));

    /// <summary>Причина: в описи нет пути движка — раскладывать не по чему.</summary>
    public static string RestoreEnginePathEmpty => Loc.T(nameof(RestoreEnginePathEmpty));

    /// <summary>Ответ-причина: движка на этой машине нет, значит раскладываем по записанному в описи пути.</summary>
    public static string RestoreEngineAbsentUsesRecordedPath => Loc.T(nameof(RestoreEngineAbsentUsesRecordedPath));

    /// <summary>Ответ-причина: движок на этой машине уже есть, значит раскладываем по ЕГО месту, а не по чужому пути из описи.</summary>
    public static string RestoreEnginePresentUsesOwnPath => Loc.T(nameof(RestoreEnginePresentUsesOwnPath));

    /// <summary>Причина: вид группы в описи не записан (опись писала не эта панель), и пути тоже нет — раскладывать не по чему.</summary>
    public static string RestoreKindUnrecordedPathEmpty => Loc.T(nameof(RestoreKindUnrecordedPathEmpty));

    /// <summary>Ответ-причина: вид группы не записан, поэтому раскладываем по записанному пути с заменой чужого профиля на свой.</summary>
    public static string RestoreKindUnrecordedUsesRecordedPath => Loc.T(nameof(RestoreKindUnrecordedUsesRecordedPath));

    /// <summary>Пропуск ссылки: её путь выходит за свою группу. Такая ссылка завела бы файлы наружу, и об этом говорится словами.</summary>
    public static string RestoreLinkOutsideRootFormat => Loc.T(nameof(RestoreLinkOutsideRootFormat));

    /// <summary>Пропуск ссылки: цели на этой машине нет. Мёртвая ссылка хуже отсутствующей, поэтому она не создаётся — и причина названа вместе с путём под маской.</summary>
    public static string RestoreLinkTargetMissingFormat => Loc.T(nameof(RestoreLinkTargetMissingFormat));

    /// <summary>Пропуск ссылки: на её месте непустой каталог. Данные важнее красоты — каталог не трогаем.</summary>
    public static string RestoreLinkFolderNotEmptyFormat => Loc.T(nameof(RestoreLinkFolderNotEmptyFormat));

    /// <summary>Строка хода работы: создаётся ссылка, названо её имя внутри группы.</summary>
    public static string RestoreProgressLinkFormat => Loc.T(nameof(RestoreProgressLinkFormat));

    /// <summary>Причина отказа ссылки: <c>mklink</c> не ответил за 15 секунд — процесс снят. Это ответ ПАНЕЛИ, а не Windows, и он тоже обязан быть произносимым.</summary>
    public static string JunctionMklinkTimeout => Loc.T(nameof(JunctionMklinkTimeout));

    /// <summary>
    /// Замечание плана: копия снята на другой машине или другим пользователем.
    /// Имена машины и человека здесь НЕ называются (красная линия 7) — назван только факт,
    /// по которому видно, почему путям из описи верить нельзя.
    /// </summary>
    public static string RestoreOtherMachineNote => Loc.T(nameof(RestoreOtherMachineNote));

    // --- подсказки кнопок (ToolTip) -----------------------------------------
    //
    // Решение владельца 27.09.2026, шаг 1 «живости вида»: подсказка обязана быть у КАЖДОЙ кнопки
    // панели, и она говорит две вещи — что произойдёт по нажатию и, где кнопка бывает недоступна,
    // ПОЧЕМУ она недоступна. Второе — не украшение: недоступная кнопка без причины читается
    // как поломка панели, и человек ищет дефект там, где его нет.
    //
    // ⚠️ Почему подсказок нет у пунктов меню значка: это меню рисует Windows (`TrackPopupMenu`),
    // и нативных подсказок у его пунктов не бывает вовсе. Подсказка есть у САМОГО значка
    // (`TrayToolTipFormat`) — она показывает агента, баланс и тариф.
    //
    // ⚠️ Строки, которые уже сказаны человеку рядом с кнопкой (например `AdoptNote` или
    // `OpenAgentReadyNote`), здесь НЕ повторяются: подсказка берёт ту же строку. Двойник
    // разошёлся бы с ней на первом же изменении.

    /// <summary>Кнопка «Запустить»: что произойдёт.</summary>
    public static string TipStartServerButton => Loc.T(nameof(TipStartServerButton));

    /// <summary>Почему «Запустить» недоступна: сервер уже отвечает.</summary>
    public static string TipStartServerRunning => Loc.T(nameof(TipStartServerRunning));

    /// <summary>Почему «Запустить» недоступна: порт занят чужой программой.</summary>
    public static string TipStartServerPortBusy => Loc.T(nameof(TipStartServerPortBusy));

    /// <summary>Почему кнопка сервера недоступна: идёт запуск, остановка или встраивание.</summary>
    public static string TipServerBusy => Loc.T(nameof(TipServerBusy));

    /// <summary>Почему кнопки сервера недоступны: окно построено без связи с сервером.</summary>
    public static string TipServerUnbound => Loc.T(nameof(TipServerUnbound));

    /// <summary>Почему «Остановить» недоступна: панель этим сервером не управляет.</summary>
    public static string TipStopServerNotMine => Loc.T(nameof(TipStopServerNotMine));

    /// <summary>Кнопка «Остановить»: что произойдёт.</summary>
    public static string TipStopServerButton => Loc.T(nameof(TipStopServerButton));

    /// <summary>Кнопка «Остановить» у найденного сервера: сначала будет вопрос.</summary>
    public static string TipStopServerAsks => Loc.T(nameof(TipStopServerAsks));

    /// <summary>Почему «Остановить» недоступна: сервер не работает.</summary>
    public static string TipStopServerNothing => Loc.T(nameof(TipStopServerNothing));

    /// <summary>Почему «Остановить» недоступна: на порту чужая программа.</summary>
    public static string TipStopServerForeign => Loc.T(nameof(TipStopServerForeign));

    /// <summary>Кнопка «Отвязаться»: что произойдёт и что будет с сервером.</summary>
    public static string TipDetachServerButton => Loc.T(nameof(TipDetachServerButton));

    /// <summary>Кнопка «Настройки…» в шапке главного окна.</summary>
    public static string TipSettingsButton => Loc.T(nameof(TipSettingsButton));

    /// <summary>Кнопка «Копии…» в шапке главного окна.</summary>
    public static string TipBackupsButton => Loc.T(nameof(TipBackupsButton));

    /// <summary>Кнопка обновления баланса: что произойдёт.</summary>
    public static string TipRefreshBalanceButton => Loc.T(nameof(TipRefreshBalanceButton));

    /// <summary>Почему обновление баланса недоступно: прогон проверки.</summary>
    public static string TipRefreshBalanceLocked => Loc.T(nameof(TipRefreshBalanceLocked));

    /// <summary>Почему обновление баланса недоступно: запрос уже идёт.</summary>
    public static string TipRefreshBalanceBusy => Loc.T(nameof(TipRefreshBalanceBusy));

    /// <summary>Кнопка-предложение рабочей папки в настройках.</summary>
    public static string TipSuggestWorkDirButton => Loc.T(nameof(TipSuggestWorkDirButton));

    /// <summary>Кнопка «Проверить окружение» в настройках.</summary>
    public static string TipCheckEnvironmentButton => Loc.T(nameof(TipCheckEnvironmentButton));

    /// <summary>Кнопка «Сохранить» в настройках и в вопросе о несохранённой правке.</summary>
    public static string TipSaveSettingsButton => Loc.T(nameof(TipSaveSettingsButton));

    /// <summary>Кнопка «Создать копию» в окне копий.</summary>
    public static string TipCreateBackupButton => Loc.T(nameof(TipCreateBackupButton));

    /// <summary>Кнопка обновления списка копий.</summary>
    public static string TipRefreshBackupsButton => Loc.T(nameof(TipRefreshBackupsButton));

    /// <summary>Кнопка-предложение найденного каталога ключей.</summary>
    public static string TipAddKeyDirButton => Loc.T(nameof(TipAddKeyDirButton));

    /// <summary>Кнопка сохранения списка лишних имён своего фильтра.</summary>
    public static string TipSaveExtrasButton => Loc.T(nameof(TipSaveExtrasButton));

    /// <summary>Кнопка «Восстановить» в плане наката.</summary>
    public static string TipRunRestoreButton => Loc.T(nameof(TipRunRestoreButton));

    /// <summary>Кнопка «Отмена» в плане наката: убрать план и ничего не менять.</summary>
    public static string TipCancelRestoreButton => Loc.T(nameof(TipCancelRestoreButton));

    /// <summary>Почему кнопка копий недоступна: идёт копия или накат.</summary>
    public static string TipBackupBusy => Loc.T(nameof(TipBackupBusy));

    /// <summary>Почему кнопка копий недоступна: этот прогон копии не снимает.</summary>
    public static string TipBackupNotAllowed => Loc.T(nameof(TipBackupNotAllowed));

    /// <summary>Почему состав копии недоступен: в этом прогоне он не меняется.</summary>
    public static string TipBackupCompositionLocked => Loc.T(nameof(TipBackupCompositionLocked));

    /// <summary>Кнопка «Закрыть» в окне «О программе».</summary>
    public static string TipCloseAboutButton => Loc.T(nameof(TipCloseAboutButton));

    /// <summary>Ссылка на страницу проекта в окне «О программе».</summary>
    public static string TipRepoLinkButton => Loc.T(nameof(TipRepoLinkButton));

    /// <summary>Ссылка на поддержку проекта в окне «О программе».</summary>
    public static string TipDonateLinkButton => Loc.T(nameof(TipDonateLinkButton));

    /// <summary>Кнопка подтверждения остановки встроенного сервера.</summary>
    public static string TipConfirmStopYesButton => Loc.T(nameof(TipConfirmStopYesButton));

    /// <summary>Кнопка отказа в окне подтверждения остановки.</summary>
    public static string TipConfirmStopNoButton => Loc.T(nameof(TipConfirmStopNoButton));

    /// <summary>Кнопка «Выйти без сохранения» в вопросе о несохранённой правке.</summary>
    public static string TipUnsavedDiscardButton => Loc.T(nameof(TipUnsavedDiscardButton));

    /// <summary>Кнопка «Отмена» в вопросе о несохранённой правке.</summary>
    public static string TipUnsavedCancelButton => Loc.T(nameof(TipUnsavedCancelButton));

    /// <summary>Кнопка «Отмена» в вопросе о гашении сервера перед копией.</summary>
    public static string TipBackupStopCancelButton => Loc.T(nameof(TipBackupStopCancelButton));

    /// <summary>Кнопка «Продолжить на ходу»: копия без остановки сервера.</summary>
    public static string TipBackupStopLiveButton => Loc.T(nameof(TipBackupStopLiveButton));

    /// <summary>Кнопка «Погасить и продолжить»: целостная копия.</summary>
    public static string TipBackupStopStopButton => Loc.T(nameof(TipBackupStopStopButton));

    // --- перезапуск сервера (запрос владельца 27.09.2026) -------------------
    //
    // Кнопка встаёт МЕЖДУ «Запустить» и «Остановить»: перезапуск — это ровно те два действия
    // подряд, и стоять он обязан там, где человек их и ищет. Для найденного (взятого под
    // управление) сервера кнопка спрашивает ТО ЖЕ подтверждение, что «Остановить»: гасится
    // чужой процесс, через который может идти текущая работа человека.

    /// <summary>Кнопка перезапуска: погасить и поднять заново.</summary>
    public static string RestartButton => Loc.T(nameof(RestartButton));

    /// <summary>
    /// Кнопка перезапуска у НАЙДЕННОГО сервера: многоточие честно говорит, что кнопка сначала
    /// спросит подтверждение (то же правило, что у «Остановить»).
    /// </summary>
    public static string RestartButtonAsks => Loc.T(nameof(RestartButtonAsks));

    /// <summary>Состояние на время перезапуска: панель занята, кнопки сервера заблокированы.</summary>
    public static string ServerRestarting => Loc.T(nameof(ServerRestarting));

    /// <summary>Подсказка «Перезапустить»: что произойдёт по нажатию.</summary>
    public static string TipRestartServerButton => Loc.T(nameof(TipRestartServerButton));

    /// <summary>Подсказка «Перезапустить» у найденного сервера: сначала будет вопрос.</summary>
    public static string TipRestartServerAsks => Loc.T(nameof(TipRestartServerAsks));

    /// <summary>Почему «Перезапустить» недоступна: на порту чужая программа.</summary>
    public static string TipRestartServerForeign => Loc.T(nameof(TipRestartServerForeign));

    /// <summary>Почему «Перезапустить» недоступна: панель этим сервером не управляет.</summary>
    public static string TipRestartServerNotMine => Loc.T(nameof(TipRestartServerNotMine));

    /// <summary>Почему «Перезапустить» недоступна: сервер не работает.</summary>
    public static string TipRestartServerNothing => Loc.T(nameof(TipRestartServerNothing));

    // --- пики и тарифы: короткая строка в главном окне и ОТДЕЛЬНОЕ окно -----
    //
    // Слова владельца 27.09.2026: «Там где написано „окна пика“, проверено и дата с временем
    // нужно… остальная информация не нужна в принципе». Поэтому в главном окне остаётся одна
    // строка — когда окна проверены, — а всё остальное (по дням недели, цены, переключение,
    // откуда взяты окна) живёт в своём окне, куда ведёт кнопка рядом с «Обновить баланс».

    /// <summary>Короткая строка главного окна: «Пики: проверено 24.09.2026, 19:40».</summary>
    public static string PeakCheckedFormat => Loc.T(nameof(PeakCheckedFormat));

    /// <summary>
    /// Своей проверки цен ещё не было: «Пики: не проверяли». Подставлять вместо неё дату из профиля
    /// движка нельзя — это дата ЧУЖОЙ проверки (замечание владельца 20.10.2026, F-5).
    /// </summary>
    public static string PeakCheckedNever => Loc.T(nameof(PeakCheckedNever));

    /// <summary>
    /// Дата проверки цен из профиля СЕРВЕРА DSH — ОТДЕЛЬНОЙ строкой и с подписью источника:
    /// «дата из профиля сервера DSH: 24.09.2026». Это не дата проверки панели, и путать их нельзя.
    ///
    /// ⚠️ Слово «движок» в подписи не стоит: решение владельца 13.10.2026 — это жаргон, замена —
    /// «Сервер DSH», и словарные строки для человека стережёт `WordingRulesTests`.
    /// </summary>
    public static string PeakProfileCheckedFormat => Loc.T(nameof(PeakProfileCheckedFormat));

    /// <summary>Кнопка-дверь в окно «Пики и тарифы».</summary>
    public static string PeakButton => Loc.T(nameof(PeakButton));

    /// <summary>Подсказка двери: что человек увидит в окне.</summary>
    public static string TipPeakButton => Loc.T(nameof(TipPeakButton));

    /// <summary>
    /// Кнопка окна «Пики и тарифы»: разобрать страницу цен ЗАНОВО, вручную.
    ///
    /// Зачем отдельная дверь. Автоматический разбор идёт при запуске панели и не чаще раза
    /// в сутки (решение владельца 27.09.2026), а человеку иногда нужно «прямо сейчас»: он увидел
    /// на странице другую цену и хочет проверить. Кнопка и есть этот повод — и он же служит
    /// ПОДТВЕРЖДЕНИЕМ для окон пика со страницы (правило панели 1.x: окна — по подтверждению).
    /// </summary>
    public static string PeakRefreshButton => Loc.T(nameof(PeakRefreshButton));

    /// <summary>Подсказка кнопки: что она сделает.</summary>
    public static string TipPeakRefreshButton => Loc.T(nameof(TipPeakRefreshButton));

    /// <summary>Подсказка кнопки в прогоне проверки: сети у панели здесь нет.</summary>
    public static string TipPeakRefreshLocked => Loc.T(nameof(TipPeakRefreshLocked));

    /// <summary>Подсказка кнопки, пока разбор уже идёт.</summary>
    public static string TipPeakRefreshBusy => Loc.T(nameof(TipPeakRefreshBusy));

    /// <summary>Заголовок окна «Пики и тарифы».</summary>
    public static string PeakWindowTitle => Loc.T(nameof(PeakWindowTitle));

    /// <summary>Крупный заголовок внутри окна.</summary>
    public static string PeakWindowHeading => Loc.T(nameof(PeakWindowHeading));

    /// <summary>Серый подзаголовок: про что это окно.</summary>
    public static string PeakWindowSubtitle => Loc.T(nameof(PeakWindowSubtitle));


    /// <summary>
    /// Заголовок ПЕРВОЙ таблицы — «График пиков»: по дням недели, где дорогое время, а где дешёвое.
    ///
    /// ⚠️ Название таблицы — решение дирижёра, названное владельцу вместе с отчётом (замечание
    /// владельца 27.09.2026: «табличка пиков собрана неверно»). Таблиц теперь ДВЕ, и у каждой
    /// своё имя: «График пиков» отвечает на «когда дешевле», «Стоимость» — на «сколько стоит».
    /// Прежде одна таблица отвечала на оба вопроса сразу и не отвечала ни на один.
    /// </summary>
    public static string PeakTableTitle => Loc.T(nameof(PeakTableTitle));

    /// <summary>Заголовок колонки первой таблицы: окна ДОРОГОГО времени этого дня.</summary>
    public static string PeakTableColumnPeak => Loc.T(nameof(PeakTableColumnPeak));

    /// <summary>
    /// Заголовок колонки первой таблицы: окна ДЕШЁВОГО времени этого дня — обратная сторона пика.
    ///
    /// Отдельной колонкой, а не «всё прочее»: владелец смотрел панель живьём и жаловался, что
    /// «текст сливается в строку». Окна пика и окна дешёвого времени — два разных ответа,
    /// и человеку нужны оба: по первому он ждёт, по второму работает.
    /// </summary>
    public static string PeakTableColumnOffPeak => Loc.T(nameof(PeakTableColumnOffPeak));

    /// <summary>Ячейка колонки «Пик» у дня, в котором пика нет вовсе: «нет», а не пустое место.</summary>
    public static string PeakTableNoPeak => Loc.T(nameof(PeakTableNoPeak));

    /// <summary>
    /// Короткая строка ПОД таблицей графика: «сейчас: вне пика, до 04:00» — где человек находится
    /// прямо сейчас и до каких пор. Подстановки: состояние и местное время переключения.
    /// </summary>
    public static string PeakNowLineFormat => Loc.T(nameof(PeakNowLineFormat));

    /// <summary>
    /// Та же строка, когда переключения впереди нет вовсе: «сейчас: вне пика». Выдумать час было бы
    /// хуже, чем сказать «сейчас» без «до».
    /// </summary>
    public static string PeakNowLineNoTimeFormat => Loc.T(nameof(PeakNowLineNoTimeFormat));

    /// <summary>
    /// ПЛАШКА НА ШКАЛЕ СУТОК: «сейчас 21:48» (макет `main-works`, круг 13; слово владельца
    /// 29.11.2026). Подстановка — местное время суток, а не состояние: у `PeakNowLineNoTimeFormat`
    /// подставляется пик/вне пика, и путать эти две строки нельзя.
    /// </summary>
    public static string PeakNowTimeFormat => Loc.T(nameof(PeakNowTimeFormat));
    /// <summary>Короткое слово состояния для строки «сейчас»: «пик».</summary>
    public static string PeakShortInPeak => Loc.T(nameof(PeakShortInPeak));

    /// <summary>Короткое слово состояния для строки «сейчас»: «вне пика».</summary>
    public static string PeakShortOffPeak => Loc.T(nameof(PeakShortOffPeak));

    // --- ВТОРАЯ таблица: цена за единицу -------------------------------------
    //
    // Замечание владельца 27.09.2026: табличка пиков собрана неверно — в ней смешались расписание
    // и цена. Теперь цена живёт СВОЕЙ таблицей, а данные для неё даёт страница цен: ввод с
    // попаданием в кэш, ввод с промахом и вывод.

    /// <summary>Заголовок второй таблицы, когда модель со страницы ещё неизвестна: «Стоимость».</summary>
    public static string PriceTableTitle => Loc.T(nameof(PriceTableTitle));

    /// <summary>Тот же заголовок с именем модели: «Стоимость — deepseek-flash».</summary>
    public static string PriceTableTitleFormat => Loc.T(nameof(PriceTableTitleFormat));

    /// <summary>Заголовок колонки второй таблицы: за какую единицу напечатана цена.</summary>
    public static string PriceTableColumnItem => Loc.T(nameof(PriceTableColumnItem));

    /// <summary>Цены нет: страница не напечатала её для этого тарифа. Знак, а не пустое место.</summary>
    public static string PriceValueMissing => Loc.T(nameof(PriceValueMissing));

    /// <summary>Отказ разбора: страница пришла пустой.</summary>
    public static string PricePageEmpty => Loc.T(nameof(PricePageEmpty));

    /// <summary>Отказ разбора: на странице не нашлось таблицы с ценами.</summary>
    public static string PriceTableMissing => Loc.T(nameof(PriceTableMissing));

    /// <summary>
    /// Отказ разбора (DEF-056): сайт отдал ОБОЛОЧКУ — корневую страницу вместо страницы цен.
    /// Это не «цены пусты» и не «нет модели»: таблицы цен нет вовсе, и человеку сказано, что
    /// панель повторит попытку позже (норма `60-states.md`: «не прочиталось ≠ нет»).
    /// </summary>
    public static string PricePageShell => Loc.T(nameof(PricePageShell));

    /// <summary>
    /// Отказ разбора (DEF-056): модели из профиля агента на странице цен нет. Чужие цены панель
    /// не подставляет — иначе человек считал бы свои пики по цене другой модели.
    /// </summary>
    public static string PriceModelMissingFormat => Loc.T(nameof(PriceModelMissingFormat));

    /// <summary>
    /// Откуда взяты цены: адрес страницы, когда проверено и КОД валюты (<c>USD</c>/<c>CNY</c>,
    /// DEF-041). Код стоит рядом с числами потому, что знак сам по себе не говорит, ЧЬЯ это
    /// валюта: у двух страниц цен она разная, пересчёта нет, и юань не должен сходить за доллар.
    /// </summary>
    public static string PriceSourceFormat => Loc.T(nameof(PriceSourceFormat));

    /// <summary>Цен ещё не читали и причин не читать нет.</summary>
    public static string PriceNeverRead => Loc.T(nameof(PriceNeverRead));

    /// <summary>Цены не читались: это прогон проверки — в сеть панель не ходит.</summary>
    public static string PriceLocked => Loc.T(nameof(PriceLocked));

    /// <summary>Цены прочитать не удалось — с причиной.</summary>
    public static string PriceFailedFormat => Loc.T(nameof(PriceFailedFormat));

    /// <summary>Строка журнала об исходе разбора: сколько строк цены прочитано или почему нет.</summary>
    public static string PriceLogFormat => Loc.T(nameof(PriceLogFormat));

    /// <summary>Вторая половина строки журнала: сколько строк цены прочитано.</summary>
    public static string PriceLogRowsFormat => Loc.T(nameof(PriceLogRowsFormat));

    /// <summary>Строка журнала: часы разбора страницы цен включены.</summary>
    public static string PanelLogPricingClock => Loc.T(nameof(PanelLogPricingClock));

    /// <summary>Строка журнала: разбор страницы цен в этом прогоне не делается (нет права).</summary>
    public static string PanelLogPricingLocked => Loc.T(nameof(PanelLogPricingLocked));

    /// <summary>Строка журнала: окно «Пики и тарифы» открыто.</summary>
    public static string PeakOpenedLog => Loc.T(nameof(PeakOpenedLog));

    /// <summary>Строка журнала: окно «Пики и тарифы» уже открыто — вывели на передний план.</summary>
    public static string PeakRaisedLog => Loc.T(nameof(PeakRaisedLog));

    /// <summary>Строка журнала: просьба открыть пики, а окна у панели нет (так бывает у прогонов).</summary>
    public static string PanelLogPeaksUnavailable => Loc.T(nameof(PanelLogPeaksUnavailable));

    // --- окно настроек: вид «как в harness» (запрос владельца 27.09.2026) ---
    //
    // Вторичная кнопка справа сверху — дверь в каталог настроек панели, и ✕ рядом с ней.
    // ✕ закрывает окно ТЕМ ЖЕ путём, что крестик окна: несохранённую правку панель не теряет,
    // а спрашивает (п. 16 `docs\DESIGN.md`) — поэтому у кнопки своя строка журнала и своя
    // подсказка, а не подпись «Закрыть» от окна «О программе».

    /// <summary>Вторичная кнопка окна настроек: открыть каталог настроек панели.</summary>
    /// <summary>Подсказка вторичной кнопки: что откроется.</summary>
    /// <summary>Строка журнала: каталог настроек открыт по щелчку человека.</summary>
    public static string SettingsFolderOpenedLog => Loc.T(nameof(SettingsFolderOpenedLog));

    /// <summary>Строка журнала: каталог настроек не открываем — это прогон проверки.</summary>
    public static string SettingsFolderRefusedLog => Loc.T(nameof(SettingsFolderRefusedLog));

    /// <summary>Отказ: открывать нечего — каталог настроек неизвестен.</summary>
    public static string SettingsFolderMissing => Loc.T(nameof(SettingsFolderMissing));

    /// <summary>Отказ открыть каталог настроек — с причиной от оболочки.</summary>
    public static string SettingsFolderFailedFormat => Loc.T(nameof(SettingsFolderFailedFormat));

    /// <summary>Серый подзаголовок раздела «Общее»: что здесь настраивается.</summary>
    public static string SettingsGeneralSubtitle => Loc.T(nameof(SettingsGeneralSubtitle));

    /// <summary>Серый подзаголовок раздела «Резервное копирование».</summary>
    public static string BackupSectionSubtitle => Loc.T(nameof(BackupSectionSubtitle));

    /// <summary>Серый подзаголовок раздела «Баланс и тариф».</summary>
    public static string BalanceSectionSubtitle => Loc.T(nameof(BalanceSectionSubtitle));

    // ⚠️ ПОДЗАГОЛОВКА РАЗДЕЛА «СЕРВЕР» ЗДЕСЬ БОЛЬШЕ НЕТ (решение владельца 14.10.2026: он
    // спросил «зачем этот текст?», и ответа не было). Пояснение переехало ПОД СВОЙ СПИСОК —
    // там оно объясняет, о чём список, а над разделом объясняло сам раздел.

    // --- обновление панели: проверка выпусков и извещение (первый срез) -------
    //
    // ⚠️ Здесь ТОЛЬКО те строки, которые ядро действительно показывает. Пункт меню, шарик
    // и окно «Доступно обновление» собирает дирижёр — и свои подписи заводит тогда же:
    // мёртвая строка (объявлена, переведена и никем не вызвана) ловится проверкой
    // `tests\DshPanel.Tests\SourceStringsTests.cs`.
    //
    // Ни скачивания, ни замены файлов в строках нет намеренно: их делает второй срез.

    /// <summary>Состояние: выпуск новее этой панели — «Доступна версия {0}».</summary>
    public static string UpdateAvailableFormat => Loc.T(nameof(UpdateAvailableFormat));

    /// <summary>Состояние: новее ничего нет — «Последняя версия».</summary>
    public static string UpdateLatest => Loc.T(nameof(UpdateLatest));

    /// <summary>Состояние: человек сказал «пропустить эту версию» — и панель об этом говорит.</summary>
    public static string UpdateSkippedFormat => Loc.T(nameof(UpdateSkippedFormat));

    /// <summary>Когда проверяли в последний раз: «проверено 28.09.2026, 14:32».</summary>
    public static string UpdateCheckedFormat => Loc.T(nameof(UpdateCheckedFormat));

    /// <summary>Выпуски ещё не спрашивали и причин не спрашивать нет.</summary>
    public static string UpdateNeverChecked => Loc.T(nameof(UpdateNeverChecked));

    /// <summary>Проверка не делалась: это прогон проверки — в сеть панель не ходит.</summary>
    public static string UpdateLocked => Loc.T(nameof(UpdateLocked));

    /// <summary>Проверить не удалось — с причиной.</summary>
    public static string UpdateFailedFormat => Loc.T(nameof(UpdateFailedFormat));

    /// <summary>Отказ GitHub по числу запросов (403/429) — это лимит, а не поломка.</summary>
    public static string UpdateRateLimited => Loc.T(nameof(UpdateRateLimited));

    /// <summary>Отказ GitHub: выпусков у репозитория ещё нет.</summary>
    public static string UpdateNoRelease => Loc.T(nameof(UpdateNoRelease));

    /// <summary>Отказ GitHub: ответ пришёл, но тега выпуска в нём нет.</summary>
    public static string UpdateNoTag => Loc.T(nameof(UpdateNoTag));

    /// <summary>Ответ GitHub не разобрался как JSON.</summary>
    public static string UpdateBadJson => Loc.T(nameof(UpdateBadJson));

    /// <summary>GitHub ответил отказом, который не назван выше, — с кодом ответа.</summary>
    public static string UpdateHttpFailedFormat => Loc.T(nameof(UpdateHttpFailedFormat));

    /// <summary>
    /// НЕТ СВЯЗИ (u2, DEF-007): человеку — причина и выход, а не тип исключения. Прежде на этом
    /// месте в строку раздела попадала техстрока «HttpRequestException: …» — она ничего не говорит
    /// тому, кто читает окно, и выглядит как поломка панели, хотя чинится сетью.
    /// </summary>
    public static string UpdateNetworkError => Loc.T(nameof(UpdateNetworkError));

    /// <summary>Та же беда — в журнал, с технической подробностью (<c>{0}</c> = тип и сообщение).</summary>
    public static string UpdateNetworkErrorLogFormat => Loc.T(nameof(UpdateNetworkErrorLogFormat));

    /// <summary>
    /// СТРОКА ЖУРНАЛА О НЕУДАВШЕМСЯ СКАЧИВАНИИ (DEF-059, 2.4.2): <c>{0}</c> — версия выпуска,
    /// <c>{1}</c> — технический след (тип исключения и сообщение, ПУТИ ЗАМАСКИРОВАНЫ).
    ///
    /// Зачем отдельная строка: человеку теперь уходит ключ причины словами, и если бы след не
    /// писался в журнал вовсе, разбирать неудачу стало бы нечем. Место следа — журнал, и только он.
    /// </summary>
    public static string UpdateDownloadFailedLogFormat => Loc.T(nameof(UpdateDownloadFailedLogFormat));

    /// <summary>Строка журнала об исходе проверки: какая версия увиделась или почему её нет.</summary>
    public static string UpdateLogFormat => Loc.T(nameof(UpdateLogFormat));

    /// <summary>Строка журнала: часы проверки выпусков включены.</summary>
    public static string PanelLogUpdateClock => Loc.T(nameof(PanelLogUpdateClock));

    /// <summary>Строка журнала: проверка выпусков в этом прогоне не делается (нет права).</summary>
    public static string PanelLogUpdateLocked => Loc.T(nameof(PanelLogUpdateLocked));

    // --- обновление панели: ВИДИМАЯ часть — меню, строка состояния, окно (третий шаг) ---
    //
    // ⚠️ Здесь ТОЛЬКО то, что панель действительно показывает. Каждая строка обязана иметь
    // вызов в продукте: объявленная, переведённая и никем не вызванная строка — мёртвая,
    // и её ловит `tests\DshPanel.Tests\SourceStringsTests.cs`.
    //
    // ⚠️ Имена ключей отказа, итога и этапов — НЕ выдуманы здесь: их отдаёт ядро
    // (`UpdateRefusals.Key`, `UpdateOutcomes.ReasonKey`), а `Update\UpdatePhrases.cs` переводит
    // ключ в строку. Сторожит это `UpdatePhrasesTests`: «у каждого значения ядра есть строка
    // в словаре» — проверка, которая обязана уметь падать.

    /// <summary>Пункт меню значка: проверить выпуски сразу, не дожидаясь суточного гейта.</summary>
    public static string CheckUpdateMenuText => Loc.T(nameof(CheckUpdateMenuText));

    /// <summary>
    /// Пункт меню значка: открыть РАЗДЕЛ «Обновление» окна настроек. Прежнее имя было
    /// <c>UpdateWindowMenuText</c> — отдельного окна обновления в панели больше нет
    /// (решение владельца 09.10.2026), и имя, оставшееся «про окно», врало бы о том, куда
    /// ведёт пункт.
    /// </summary>
    public static string UpdateSectionMenuText => Loc.T(nameof(UpdateSectionMenuText));

    /// <summary>
    /// Строка состояния обновления, когда всё в порядке: «Обновление: проверено 28.09.2026, 14:32».
    /// Отдельно от <see cref="UpdateCheckedFormat"/>: в меню значка строка читается сама по себе,
    /// и без слова «Обновление» она выглядела бы датой без хозяина.
    /// </summary>
    public static string UpdateTrayCheckedFormat => Loc.T(nameof(UpdateTrayCheckedFormat));

    /// <summary>
    /// Решение о версиях, когда выпуск НЕ новее установленной панели: «У вас последняя версия 2.0.2 —
    /// обновляться не нужно». Замечание владельца 09.10.2026: до этой строки панель показывала
    /// только «Последняя версия», и человек не понимал, надо ли что-то делать и зачем рядом
    /// доступна кнопка «Пропустить эту версию». Строку показывает РАЗДЕЛ «Обновление» настроек
    /// (`Update\UpdateLines.VerdictLine`) — отдельного окна у неё больше нет.
    /// </summary>
    public static string UpdateWindowLatestFormat => Loc.T(nameof(UpdateWindowLatestFormat));

    /// <summary>Кнопка «Проверить сейчас» — щелчок человека, мимо суточного гейта.</summary>
    public static string UpdateCheckNowButton => Loc.T(nameof(UpdateCheckNowButton));

    /// <summary>Подсказка кнопки «Проверить сейчас».</summary>
    public static string TipUpdateCheckNowButton => Loc.T(nameof(TipUpdateCheckNowButton));

    /// <summary>Что стоит сейчас: «Установлено: 2.0.0».</summary>
    public static string UpdateCurrentFormat => Loc.T(nameof(UpdateCurrentFormat));

    /// <summary>Что лежит на GitHub: «На GitHub: v2.1.0».</summary>
    public static string UpdateOnGithubFormat => Loc.T(nameof(UpdateOnGithubFormat));

    /// <summary>На GitHub данных нет: ещё не проверяли, не вышло или прогон без права.</summary>
    public static string UpdateOnGithubUnknown => Loc.T(nameof(UpdateOnGithubUnknown));

    /// <summary>Дата выпуска: «Выпущен: 27.09.2026».</summary>
    public static string UpdatePublishedFormat => Loc.T(nameof(UpdatePublishedFormat));

    /// <summary>Дата выпуска не разобралась — панель говорит «неизвестна», а не выдумывает её.</summary>
    public static string UpdatePublishedUnknown => Loc.T(nameof(UpdatePublishedUnknown));

    /// <summary>Заголовок раздела заметок к выпуску.</summary>
    public static string UpdateNotesTitle => Loc.T(nameof(UpdateNotesTitle));

    /// <summary>Заметок нет: сказать это словами, а не пустым местом.</summary>
    public static string UpdateNotesEmpty => Loc.T(nameof(UpdateNotesEmpty));

    /// <summary>Кнопка «Открыть на GitHub» — открывает страницу выпуска в браузере человека.</summary>
    public static string UpdateOpenGithubButton => Loc.T(nameof(UpdateOpenGithubButton));

    /// <summary>Подсказка кнопки «Открыть на GitHub».</summary>
    public static string TipUpdateOpenGithubButton => Loc.T(nameof(TipUpdateOpenGithubButton));

    /// <summary>Кнопка «Пропустить эту версию» — ответ человека, о ней больше не напоминаем.</summary>
    public static string UpdateSkipButton => Loc.T(nameof(UpdateSkipButton));

    /// <summary>Подсказка кнопки «Пропустить эту версию».</summary>
    public static string TipUpdateSkipButton => Loc.T(nameof(TipUpdateSkipButton));

    /// <summary>Подсказка НЕДОСТУПНОЙ кнопки «Пропустить эту версию»: пропускать нечего.</summary>
    public static string TipUpdateSkipNothingNew => Loc.T(nameof(TipUpdateSkipNothingNew));

    /// <summary>Подсказка недоступной кнопки «Пропустить эту версию», когда выпуски не проверены.</summary>
    public static string TipUpdateSkipNothingToSkip => Loc.T(nameof(TipUpdateSkipNothingToSkip));

    /// <summary>Ответ после пропуска: что именно произошло, словами.</summary>
    public static string UpdateSkipDoneFormat => Loc.T(nameof(UpdateSkipDoneFormat));

    /// <summary>Пропуск не запомнился (настройки недоступны на запись) — об этом человеку.</summary>
    public static string UpdateSkipFailed => Loc.T(nameof(UpdateSkipFailed));

    /// <summary>Кнопка «Скачать и подготовить»: скачать, сверить сумму, распаковать, снять копию.</summary>
    public static string UpdatePrepareButton => Loc.T(nameof(UpdatePrepareButton));

    /// <summary>Кнопка на время подготовки.</summary>
    public static string UpdatePreparingButton => Loc.T(nameof(UpdatePreparingButton));

    /// <summary>
    /// ОТКАЗ ВТОРОГО СТАРТА ПОДГОТОВКИ СЛОВАМИ (DEF-058/059, 2.4.2). Единственная дверь старта —
    /// <c>PanelUpdateState.TryBegin</c>: второй вызов возвращает <c>false</c> и говорит эту строку.
    /// </summary>
    public static string UpdatePreparationBusy => Loc.T(nameof(UpdatePreparationBusy));

    /// <summary>
    /// ПОДСКАЗКА КНОПКИ, КОГДА ИДЁТ ПОДГОТОВКА: короткая дверь отказа («нажать нельзя»). Полная
    /// причина (<see cref="UpdatePreparationBusy"/>) на экран рядом с подписью кнопки не встаёт —
    /// одна фраза об одном, а не две (W0, 2.4.2).
    /// </summary>
    public static string TipUpdatePrepareBusy => Loc.T(nameof(TipUpdatePrepareBusy));

    /// <summary>Подсказка кнопки «Скачать и подготовить»: что она делает и чего НЕ делает.</summary>
    public static string TipUpdatePrepareButton => Loc.T(nameof(TipUpdatePrepareButton));

    /// <summary>Пояснение под кнопками: замена файлов сама не запускается.</summary>
    public static string UpdatePrepareNote => Loc.T(nameof(UpdatePrepareNote));

    /// <summary>Адреса вложений панель узнаёт при проверке — что делать, если данных нет.</summary>
    public static string UpdateNeedCheckNote => Loc.T(nameof(UpdateNeedCheckNote));

    /// <summary>Прогон проверки замену файлов не готовит вовсе.</summary>
    public static string UpdateInstallUnavailable => Loc.T(nameof(UpdateInstallUnavailable));

    /// <summary>Где лежит подготовленная сборка.</summary>
    public static string UpdatePreparedStagedFormat => Loc.T(nameof(UpdatePreparedStagedFormat));

    /// <summary>Кнопка «Обновить и перезапустить панель» — отдельное нажатие, самое рискованное.</summary>
    public static string UpdateReplaceButton => Loc.T(nameof(UpdateReplaceButton));

    /// <summary>Подсказка кнопки замены: что она сделает с панелью.</summary>
    public static string TipUpdateReplaceButton => Loc.T(nameof(TipUpdateReplaceButton));

    /// <summary>Сценарий замены не запустился — причина словами, а не молчанием.</summary>
    public static string UpdateLaunchFailedFormat => Loc.T(nameof(UpdateLaunchFailedFormat));

    /// <summary>Система не создала процесс сценария — тоже названная причина.</summary>
    public static string UpdateLaunchNotStarted => Loc.T(nameof(UpdateLaunchNotStarted));

    /// <summary>
    /// ХОД СКАЧИВАНИЯ ОБЪЁМОМ, СКОРОСТЬЮ И ОСТАТКОМ (DEF-060, 2.4.2): «скачано {0} из {1} ·
    /// {2} · осталось ~{3}». <c>{0}</c>/<c>{1}</c> — размеры (<c>BackupFormat.Size</c>),
    /// <c>{2}</c> — скорость (<see cref="UpdateSpeedFormat"/>), <c>{3}</c> — длительность
    /// (<c>BackupFormat.Duration</c>). Процентов одного файла здесь больше нет: они не говорили
    /// ни общего объёма, ни скорости, ни того, сколько ждать.
    /// </summary>
    public static string UpdateProgressBytesFormat => Loc.T(nameof(UpdateProgressBytesFormat));

    /// <summary>Скорость в строке хода: «{0}/с» (единица — из языка панели).</summary>
    public static string UpdateSpeedFormat => Loc.T(nameof(UpdateSpeedFormat));

    /// <summary>
    /// Ход скачивания, когда СКОРОСТИ ЕЩЁ НЕТ: «скачано {0} из {1} · осталось ~{2}» (остаток —
    /// объёмом: время посчитать нечем, и «0,0 МБ/с» было бы выдумкой).
    /// </summary>
    public static string UpdateProgressNoSpeedFormat => Loc.T(nameof(UpdateProgressNoSpeedFormat));

    /// <summary>
    /// Ход подготовки у этапа БЕЗ объёма: «этап: Сценарий замены». Размера файла здесь нет —
    /// у сверки суммы, распаковки, страховочной копии и записи сценария его не бывает.
    /// </summary>
    public static string UpdateProgressStageFormat => Loc.T(nameof(UpdateProgressStageFormat));

    /// <summary>
    /// Ход скачивания, когда размер файла сервер не назвал: «скачано {0} · размер файла сервер
    /// не назвал, поэтому остатка не посчитать». Процент и остаток были бы выдумкой.
    /// </summary>
    public static string UpdateProgressUnknownFormat => Loc.T(nameof(UpdateProgressUnknownFormat));

    /// <summary>Строка журнала: человек пропустил версию.</summary>
    public static string UpdateSkipSavedLogFormat => Loc.T(nameof(UpdateSkipSavedLogFormat));

    /// <summary>Строка журнала: подготовка обновления началась.</summary>
    public static string UpdatePrepareStartedLogFormat => Loc.T(nameof(UpdatePrepareStartedLogFormat));

    /// <summary>Строка журнала: обновление подготовлено (версия и папка сборки).</summary>
    public static string UpdatePreparedDoneLogFormat => Loc.T(nameof(UpdatePreparedDoneLogFormat));

    /// <summary>Строка журнала: сценарий замены запущен по щелчку человека.</summary>
    public static string UpdateLaunchLogFormat => Loc.T(nameof(UpdateLaunchLogFormat));

    /// <summary>Строка журнала: сценарий замены запустить не удалось.</summary>
    public static string UpdateLaunchFailedLogFormat => Loc.T(nameof(UpdateLaunchFailedLogFormat));

    /// <summary>Строка журнала: замена файлов состоялась — при следующем запуске.</summary>
    public static string UpdateAppliedLogFormat => Loc.T(nameof(UpdateAppliedLogFormat));

    /// <summary>Заголовок сообщения о неудавшемся обновлении.</summary>
    public static string UpdateNoticeTitle => Loc.T(nameof(UpdateNoticeTitle));

    /// <summary>Текст сообщения: до какой версии не применилось и почему (причина — по ключу ядра).</summary>
    public static string UpdateNoticeFailedFormat => Loc.T(nameof(UpdateNoticeFailedFormat));

    // --- причины отказа движка установки (ключи отдаёт `UpdateRefusals.Key`) ---
    //
    // ⚠️ ПО СТРОКЕ НА КАЖДЫЙ РАЗЛИЧИМЫЙ СЛУЧАЙ, а не «на тему». Пока пять причин распаковки
    // делили один ключ, слова причины приходилось класть в `UpdatePreparation.Detail` — русским
    // литералом из движка, — и на английском и китайском внутри чужой фразы стоял русский текст
    // («Could not download the release file: файл сумм: …»). Дефект найден 29.09.2026.

    /// <summary>Отказ: у прогона нет права готовить замену файлов.</summary>
    public static string UpdateRefusedLocked => Loc.T(nameof(UpdateRefusedLocked));

    /// <summary>Отказ: выпуск не новее установленной панели.</summary>
    public static string UpdateAlreadyLatest => Loc.T(nameof(UpdateAlreadyLatest));

    /// <summary>Отказ: номер версии выпуска не разобран.</summary>
    public static string UpdateNoReleaseVersion => Loc.T(nameof(UpdateNoReleaseVersion));

    /// <summary>Отказ: не названа папка панели, которую надо заменить.</summary>
    public static string UpdateRefusedNoTarget => Loc.T(nameof(UpdateRefusedNoTarget));

    /// <summary>Отказ: в выпуске нет архива панели.</summary>
    public static string UpdateNoArchive => Loc.T(nameof(UpdateNoArchive));

    /// <summary>Отказ: в выпуске нет файла контрольных сумм.</summary>
    public static string UpdateNoSums => Loc.T(nameof(UpdateNoSums));

    /// <summary>
    /// Отказ: СЕРВЕР ОТВЕТИЛ ОТКАЗОМ на запрос файла выпуска (значение — код ответа).
    /// Отдельно от «нет связи»: ответ пришёл, и 403/404 говорят человеку разное (DEF-059).
    /// </summary>
    public static string UpdateDownloadRefusedFormat => Loc.T(nameof(UpdateDownloadRefusedFormat));

    /// <summary>Отказ: сервер не назвал размер файла — без размера панель файл не скачивает.</summary>
    public static string UpdateDownloadNoLength => Loc.T(nameof(UpdateDownloadNoLength));

    /// <summary>Отказ: записать скачанный файл не удалось (диск, права, занятый файл).</summary>
    public static string UpdateDownloadWriteFailed => Loc.T(nameof(UpdateDownloadWriteFailed));

    /// <summary>Отказ: файл сумм пуст или не разобрался ни на одну строку.</summary>
    public static string UpdateSumsUnreadable => Loc.T(nameof(UpdateSumsUnreadable));

    /// <summary>Отказ: суммы для архива в файле нет (значение — имя файла).</summary>
    public static string UpdateArchiveSumMissingFormat => Loc.T(nameof(UpdateArchiveSumMissingFormat));

    /// <summary>Отказ: сумма архива не сошлась (значения — ожидаемое и полученное).</summary>
    public static string UpdateArchiveSumMismatchFormat => Loc.T(nameof(UpdateArchiveSumMismatchFormat));

    /// <summary>Отказ: скачанного архива нет там, где его ждут.</summary>
    public static string UpdateArchiveMissing => Loc.T(nameof(UpdateArchiveMissing));

    /// <summary>Отказ: не названа папка, в которую распаковывать архив.</summary>
    public static string UpdateUnpackFolderMissing => Loc.T(nameof(UpdateUnpackFolderMissing));

    /// <summary>
    /// Отказ: папку обновления занять не удалось — на её месте лежит файл. Предмет сообщения —
    /// ПУТЬ, а не архив (архив цел), и слова свои, а не чужая фраза внутри русского текста.
    /// </summary>
    public static string UpdateUnpackFolderOccupied => Loc.T(nameof(UpdateUnpackFolderOccupied));

    /// <summary>Отказ: архив не читается.</summary>
    public static string UpdateArchiveUnreadable => Loc.T(nameof(UpdateArchiveUnreadable));

    /// <summary>Отказ: архив читается, но файлов в нём нет.</summary>
    public static string UpdateArchiveEmpty => Loc.T(nameof(UpdateArchiveEmpty));

    /// <summary>Отказ: в архиве есть записи мимо каталога распаковки (значение — сколько их).</summary>
    public static string UpdateArchiveUnsafeFormat => Loc.T(nameof(UpdateArchiveUnsafeFormat));

    /// <summary>Отказ: разобрать архив не удалось (значение — причина от исключения).</summary>
    public static string UpdateArchiveBrokenFormat => Loc.T(nameof(UpdateArchiveBrokenFormat));

    /// <summary>Отказ: в распакованном архиве нет собранной панели.</summary>
    public static string UpdateNoExe => Loc.T(nameof(UpdateNoExe));

    /// <summary>Отказ: версия внутри архива не совпала с версией выпуска (значения — внутри и ожидалось).</summary>
    public static string UpdateVersionMismatchFormat => Loc.T(nameof(UpdateVersionMismatchFormat));

    /// <summary>Отказ: страховочную копию прежней панели снять не удалось.</summary>
    public static string UpdateNoBackup => Loc.T(nameof(UpdateNoBackup));

    /// <summary>Отказ: сценарий замены или шапку журнала записать не удалось (значение — причина от исключения).</summary>
    public static string UpdateWriteFailedFormat => Loc.T(nameof(UpdateWriteFailedFormat));

    /// <summary>
    /// ОТКАЗ УБОРКИ: папка обновления осталась на диске (значение — причина от среды).
    /// Строка нужна и рядом с отказом движка, и рядом с итогом замены: уборка может не удаться
    /// и после удачного обновления.
    /// </summary>
    public static string UpdateCleanupFailedFormat => Loc.T(nameof(UpdateCleanupFailedFormat));

    /// <summary>Отказ, которого панель не знает: причина не названа (журнал правили руками).</summary>
    public static string UpdateRefusedUnknown => Loc.T(nameof(UpdateRefusedUnknown));

    // --- причины итога замены (ключи отдаёт `UpdateOutcomes.ReasonKeyFor`) ---

    /// <summary>Итог: файлы заменены, но панель всё ещё работает прежней версией.</summary>
    public static string UpdateReasonStillOld => Loc.T(nameof(UpdateReasonStillOld));

    /// <summary>Итог: файлы заменены, но панель из своей папки не поднялась.</summary>
    public static string UpdateReasonNoPanel => Loc.T(nameof(UpdateReasonNoPanel));

    /// <summary>Итог: замена не удалась, прежняя версия возвращена из страховочной копии.</summary>
    public static string UpdateReasonRolledBack => Loc.T(nameof(UpdateReasonRolledBack));

    /// <summary>Итог: вернуть прежнюю версию не удалось.</summary>
    public static string UpdateReasonRestoreFailed => Loc.T(nameof(UpdateReasonRestoreFailed));

    /// <summary>Итог: откатываться было некуда — годной страховочной копии нет.</summary>
    public static string UpdateReasonNoBackup => Loc.T(nameof(UpdateReasonNoBackup));

    /// <summary>Итог: панель не вышла вовремя — файлы не трогали.</summary>
    public static string UpdateReasonPanelRunning => Loc.T(nameof(UpdateReasonPanelRunning));

    /// <summary>Итог: работала вторая копия панели — файлы не трогали.</summary>
    public static string UpdateReasonMutexBusy => Loc.T(nameof(UpdateReasonMutexBusy));

    /// <summary>Итог: замок одной копии не удалось проверить — файлы не трогали.</summary>
    public static string UpdateReasonMutexUnknown => Loc.T(nameof(UpdateReasonMutexUnknown));

    /// <summary>Итог, которого панель не знает: журнал замены правили руками.</summary>
    public static string UpdateReasonUnknown => Loc.T(nameof(UpdateReasonUnknown));

    // --- этапы подготовки (значения отдаёт `UpdateStage`) ---

    /// <summary>Этап: скачивается файл контрольных сумм.</summary>
    public static string UpdateStageSums => Loc.T(nameof(UpdateStageSums));

    /// <summary>Этап: скачивается архив панели — единственный файл выпуска (DEF-060).</summary>
    public static string UpdateStageArchive => Loc.T(nameof(UpdateStageArchive));

    /// <summary>Этап: сверяется SHA-256 скачанного.</summary>
    public static string UpdateStageVerify => Loc.T(nameof(UpdateStageVerify));

    /// <summary>Этап: архив распаковывается и сверяется версия внутри.</summary>
    public static string UpdateStageUnpack => Loc.T(nameof(UpdateStageUnpack));

    /// <summary>Этап: снимается страховочная копия прежней панели.</summary>
    public static string UpdateStageBackup => Loc.T(nameof(UpdateStageBackup));

    /// <summary>Этап: пишется сценарий замены и шапка журнала.</summary>
    public static string UpdateStageScript => Loc.T(nameof(UpdateStageScript));

    // --- ИСТОРИЯ ЦЕН: точки изменения и своё окно ----------------------------
    //
    // Требование владельца 28.09.2026 (п. 26 `docs\DESIGN.md`): хранить не каждую проверку,
    // а ТОЧКИ ИЗМЕНЕНИЯ, и о смене тарифа ПРЕДУПРЕЖДАТЬ шариком, называя ЧТО именно изменилось.
    // Записи лежат структурой, а слова собираются при показе — поэтому все строки ниже живут
    // здесь и читаются в момент, когда человек смотрит окно или приходит шарик.

    /// <summary>Заголовок шарика: тариф на странице изменился.</summary>
    public static string NotifyPricingChangedTitle => Loc.T(nameof(NotifyPricingChangedTitle));

    /// <summary>Шарик, строка про цены: «цены изменились: {0}» — модель и сами строки цены.</summary>
    public static string NotifyPricingPricesFormat => Loc.T(nameof(NotifyPricingPricesFormat));

    /// <summary>Одна строка цены в шарике: «{0} {1}: {2} → {3}» — строка, тариф, было, стало.</summary>
    public static string NotifyPricingPriceRowFormat => Loc.T(nameof(NotifyPricingPriceRowFormat));

    /// <summary>
    /// Шарик, строка про окна пика: «на странице цены окна пика изменились: было {0}, стало {1}».
    /// Сказано именно «на странице цены»: расписание панели эти окна не меняют — их применяет
    /// подтверждение человека (правило панели 1.x).
    /// </summary>
    public static string NotifyPricingWindowsFormat => Loc.T(nameof(NotifyPricingWindowsFormat));

    /// <summary>Дверь в окно истории — рядом с «Обновить информацию» в окне «Пики и тарифы».</summary>
    public static string PricingHistoryButton => Loc.T(nameof(PricingHistoryButton));

    /// <summary>Подсказка двери: что человек увидит в окне истории.</summary>
    public static string TipPricingHistoryButton => Loc.T(nameof(TipPricingHistoryButton));

    /// <summary>Заголовок окна истории.</summary>
    public static string PricingHistoryWindowTitle => Loc.T(nameof(PricingHistoryWindowTitle));

    /// <summary>Крупный заголовок внутри окна истории.</summary>
    public static string PricingHistoryHeading => Loc.T(nameof(PricingHistoryHeading));

    /// <summary>Серый подзаголовок окна истории: про что оно.</summary>
    public static string PricingHistorySubtitle => Loc.T(nameof(PricingHistorySubtitle));

    /// <summary>Подпись самой свежей записи в списке слева: «{0} — текущие».</summary>
    public static string PricingHistoryEntryCurrentFormat => Loc.T(nameof(PricingHistoryEntryCurrentFormat));

    /// <summary>С чем сравнивается выбранная запись: «к предыдущей записи ({0})».</summary>
    public static string PricingHistoryComparedFormat => Loc.T(nameof(PricingHistoryComparedFormat));

    /// <summary>
    /// С чем сравнивается ПЕРВАЯ ТОЧКА ИЗМЕНЕНИЯ: «к первой цене ({0})». Слова человека, а не
    /// разбора: «якорь» и «базовая точка» — внутренний язык, и показывать его нельзя.
    /// </summary>
    public static string PricingHistoryAgainstAnchorFormat => Loc.T(nameof(PricingHistoryAgainstAnchorFormat));

    /// <summary>
    /// ПЕРВАЯ СТРОКА СПИСКА: «{0} — первая цена». Слова владельца 29.09.2026 (п. 39
    /// <c>docs\DESIGN.md</c>): список не пуст, как только панель хоть раз прочитала цены.
    /// </summary>
    public static string PricingHistoryFirstPriceFormat => Loc.T(nameof(PricingHistoryFirstPriceFormat));

    /// <summary>
    /// Пояснение к первой цене, когда изменения уже были: когда панель её получила. Сравнивать её
    /// не с чем — она первая, и это сказано человеку прямо.
    /// </summary>
    public static string PricingHistoryFirstPriceNoteFormat => Loc.T(nameof(PricingHistoryFirstPriceNoteFormat));

    /// <summary>
    /// Изменений ещё не было: «это первая цена, которую панель получила: {0}; с тех пор цены
    /// не менялись». Тот же случай, что и <see cref="PricingHistoryFirstPriceFormat"/>, но с ответом
    /// на вопрос «а сейчас сколько?»: сейчас — столько же.
    /// </summary>
    public static string PricingHistoryEmptyFormat => Loc.T(nameof(PricingHistoryEmptyFormat));

    /// <summary>Самая старая запись ушла за предел: «хранятся последние {0} изменений: …».</summary>
    public static string PricingHistoryDroppedFormat => Loc.T(nameof(PricingHistoryDroppedFormat));

    /// <summary>Заголовок таблицы цен выбранной записи.</summary>
    public static string PricingHistoryPricesHeading => Loc.T(nameof(PricingHistoryPricesHeading));

    /// <summary>В этой записи цены не менялись — только окна пика.</summary>
    public static string PricingHistoryPricesUnchanged => Loc.T(nameof(PricingHistoryPricesUnchanged));

    /// <summary>Заголовок таблицы окон пика выбранной записи.</summary>
    public static string PricingHistoryWindowsHeading => Loc.T(nameof(PricingHistoryWindowsHeading));

    /// <summary>В этой записи окна пика не менялись — только цены.</summary>
    public static string PricingHistoryWindowsUnchanged => Loc.T(nameof(PricingHistoryWindowsUnchanged));

    /// <summary>Заголовок колонки «изменение к предыдущей записи».</summary>
    public static string PricingHistoryColumnChange => Loc.T(nameof(PricingHistoryColumnChange));

    /// <summary>Строка таблицы окон: какими они были в предыдущей записи.</summary>
    public static string PricingHistoryColumnBefore => Loc.T(nameof(PricingHistoryColumnBefore));

    /// <summary>Строка таблицы окон: какими они стали в выбранной записи.</summary>
    public static string PricingHistoryColumnAfter => Loc.T(nameof(PricingHistoryColumnAfter));

    /// <summary>Стрелка подорожания. Знак, а не слово: он одинаков на трёх языках.</summary>
    public static string PricingHistoryArrowUp => Loc.T(nameof(PricingHistoryArrowUp));

    /// <summary>Стрелка удешевления.</summary>
    public static string PricingHistoryArrowDown => Loc.T(nameof(PricingHistoryArrowDown));

    /// <summary>Сравнивать не с чем: цены на одной из сторон нет вовсе.</summary>
    public static string PricingHistoryArrowNone => Loc.T(nameof(PricingHistoryArrowNone));

    /// <summary>Строка журнала: записана молчаливая базовая точка истории.</summary>
    public static string PricingHistoryAnchorLogFormat => Loc.T(nameof(PricingHistoryAnchorLogFormat));

    /// <summary>Строка журнала: записано изменение тарифа, всего записей столько-то.</summary>
    public static string PricingHistorySavedLogFormat => Loc.T(nameof(PricingHistorySavedLogFormat));

    /// <summary>Строка журнала: самая старая запись ушла за предел хранения.</summary>
    public static string PricingHistoryDroppedLogFormat => Loc.T(nameof(PricingHistoryDroppedLogFormat));

    /// <summary>Строка журнала: истории сохранить некуда — у прогона нет права писать файлы состояния.</summary>
    public static string PricingHistoryUnsavedLog => Loc.T(nameof(PricingHistoryUnsavedLog));

    /// <summary>Строка журнала: окно истории открыто.</summary>
    public static string PricingHistoryOpenedLog => Loc.T(nameof(PricingHistoryOpenedLog));

    /// <summary>Строка журнала: окно истории уже открыто — вывели на передний план.</summary>
    public static string PricingHistoryRaisedLog => Loc.T(nameof(PricingHistoryRaisedLog));

    /// <summary>Строка журнала: просьба открыть историю, а окна у панели нет (так бывает у прогонов).</summary>
    public static string PanelLogPricingHistoryUnavailable => Loc.T(nameof(PanelLogPricingHistoryUnavailable));

    // ---- УМЕНИЯ ПАНЕЛИ С ЭТИМ ДВИЖКОМ (этап E2): имена, вердикты, способы проверки, причины ----

    /// <summary>Умения: строка по ключу «EnvSkillsTitle».</summary>
    public static string EnvSkillsTitle => Loc.T(nameof(EnvSkillsTitle));

    /// <summary>Умения: строка по ключу «EnvSkillValueFormat».</summary>
    public static string EnvSkillValueFormat => Loc.T(nameof(EnvSkillValueFormat));

    /// <summary>Умения: строка по ключу «EnvSkillsSummaryLabel».</summary>
    public static string EnvSkillsSummaryLabel => Loc.T(nameof(EnvSkillsSummaryLabel));

    /// <summary>Умения: строка по ключу «EnvSkillVersionsLabel».</summary>
    public static string EnvSkillVersionsLabel => Loc.T(nameof(EnvSkillVersionsLabel));

    /// <summary>Умения: строка по ключу «EnvSkillVersionsValueFormat».</summary>
    public static string EnvSkillVersionsValueFormat => Loc.T(nameof(EnvSkillVersionsValueFormat));

    /// <summary>Умения: строка по ключу «EnvSkillVersionsNone».</summary>
    public static string EnvSkillVersionsNone => Loc.T(nameof(EnvSkillVersionsNone));

    /// <summary>Умения: строка по ключу «EnvSkillsSummaryFormat».</summary>
    public static string EnvSkillsSummaryFormat => Loc.T(nameof(EnvSkillsSummaryFormat));

    /// <summary>Умения: момент пробы — «смотрено сейчас: {0} (это про этот сервер, а не запись о версии)».</summary>
    public static string EnvSkillsMomentFormat => Loc.T(nameof(EnvSkillsMomentFormat));

    /// <summary>Умения: пробы не было — «панель сейчас не спрашивала этот сервер DSH».</summary>
    public static string EnvSkillsMomentNotAsked => Loc.T(nameof(EnvSkillsMomentNotAsked));

    /// <summary>Журнал: проба умений не дошла до вердиктов — вход в сервер DSH не состоялся.</summary>
    public static string EnvSkillsProbeNoFactsLog => Loc.T(nameof(EnvSkillsProbeNoFactsLog));

    /// <summary>
    /// Журнал: ЖИВАЯ ПРОБА НЕ НАЗВАЛА ПРОЦЕСС СВОЕГО СЕРВЕРА (задача F-2) — ключом стала ссылка
    /// входа. Строка нужна потому, что это ЗАПАСНОЙ путь: в обычной жизни процесс известен
    /// (PID и время старта), и молчать о том, что его не узнали, значило бы скрыть причину,
    /// по которой проба после перезапуска может не повториться.
    /// </summary>
    public static string EnvSkillsProbeNoProcessLog => Loc.T(nameof(EnvSkillsProbeNoProcessLog));

    /// <summary>Журнал: проба умений не вышла — таблица остаётся без свежего ответа.</summary>
    public static string EnvSkillsProbeFailedLogFormat => Loc.T(nameof(EnvSkillsProbeFailedLogFormat));

    /// <summary>Умения: строка по ключу «EnvSkillHowLive».</summary>
    public static string EnvSkillHowLive => Loc.T(nameof(EnvSkillHowLive));

    /// <summary>Умения: строка по ключу «EnvSkillHowDeclared».</summary>
    public static string EnvSkillHowDeclared => Loc.T(nameof(EnvSkillHowDeclared));

    /// <summary>Умения: строка по ключу «EnvSkillHowFile».</summary>
    public static string EnvSkillHowFile => Loc.T(nameof(EnvSkillHowFile));

    /// <summary>Умения: строка по ключу «EnvSkillHowVersion».</summary>
    public static string EnvSkillHowVersion => Loc.T(nameof(EnvSkillHowVersion));

    /// <summary>Умения: строка по ключу «EnvSkillEntryLink».</summary>
    public static string EnvSkillEntryLink => Loc.T(nameof(EnvSkillEntryLink));

    /// <summary>Умения: строка по ключу «EnvSkillSessionList».</summary>
    public static string EnvSkillSessionList => Loc.T(nameof(EnvSkillSessionList));

    /// <summary>Умения: строка по ключу «EnvSkillTaskPrompt».</summary>
    public static string EnvSkillTaskPrompt => Loc.T(nameof(EnvSkillTaskPrompt));

    /// <summary>Умения: строка по ключу «EnvSkillTaskCancel».</summary>
    public static string EnvSkillTaskCancel => Loc.T(nameof(EnvSkillTaskCancel));

    /// <summary>Умения: строка по ключу «EnvSkillQuestionAnswer».</summary>
    public static string EnvSkillQuestionAnswer => Loc.T(nameof(EnvSkillQuestionAnswer));

    /// <summary>Умения: строка по ключу «EnvSkillModelKey».</summary>
    public static string EnvSkillModelKey => Loc.T(nameof(EnvSkillModelKey));

    /// <summary>Умения: строка по ключу «EnvSkillBackupLayout».</summary>
    public static string EnvSkillBackupLayout => Loc.T(nameof(EnvSkillBackupLayout));

    /// <summary>Умения: строка по ключу «EnvSkillEngineVersion».</summary>
    public static string EnvSkillEngineVersion => Loc.T(nameof(EnvSkillEngineVersion));

    /// <summary>Умения: строка по ключу «EnvSkillEntryLinkNo».</summary>
    public static string EnvSkillEntryLinkNo => Loc.T(nameof(EnvSkillEntryLinkNo));

    /// <summary>Умения: строка по ключу «EnvSkillSessionListNo».</summary>
    public static string EnvSkillSessionListNo => Loc.T(nameof(EnvSkillSessionListNo));

    /// <summary>Умения: строка по ключу «EnvSkillTaskPromptNo».</summary>
    public static string EnvSkillTaskPromptNo => Loc.T(nameof(EnvSkillTaskPromptNo));

    /// <summary>Умения: строка по ключу «EnvSkillTaskCancelNo».</summary>
    public static string EnvSkillTaskCancelNo => Loc.T(nameof(EnvSkillTaskCancelNo));

    /// <summary>Умения: строка по ключу «EnvSkillQuestionAnswerNoChannel».</summary>
    public static string EnvSkillQuestionAnswerNoChannel => Loc.T(nameof(EnvSkillQuestionAnswerNoChannel));

    /// <summary>Умения: строка по ключу «EnvSkillQuestionAnswerNoStream».</summary>
    public static string EnvSkillQuestionAnswerNoStream => Loc.T(nameof(EnvSkillQuestionAnswerNoStream));

    /// <summary>Умения: строка по ключу «EnvSkillModelKeyNo».</summary>
    public static string EnvSkillModelKeyNo => Loc.T(nameof(EnvSkillModelKeyNo));

    /// <summary>Умения: строка по ключу «EnvSkillBackupLayoutNo».</summary>
    public static string EnvSkillBackupLayoutNo => Loc.T(nameof(EnvSkillBackupLayoutNo));

    /// <summary>Умения: строка по ключу «EnvSkillEngineVersionNo».</summary>
    public static string EnvSkillEngineVersionNo => Loc.T(nameof(EnvSkillEngineVersionNo));

    // ---- ГЕЙТ ПО УМЕНИЯМ (этап E2): функции и отказ словами ----

    /// <summary>Гейт умений: строка по ключу «SkillGateRefusedFormat».</summary>
    public static string SkillGateRefusedFormat => Loc.T(nameof(SkillGateRefusedFormat));

    /// <summary>Гейт умений: строка по ключу «PanelFunctionBalance».</summary>
    public static string PanelFunctionBalance => Loc.T(nameof(PanelFunctionBalance));

    /// <summary>Гейт умений: строка по ключу «PanelFunctionCopies».</summary>
    public static string PanelFunctionCopies => Loc.T(nameof(PanelFunctionCopies));

    /// <summary>Гейт умений: строка по ключу «PanelFunctionPhone».</summary>
    public static string PanelFunctionPhone => Loc.T(nameof(PanelFunctionPhone));

    /// <summary>Гейт умений: строка по ключу «PanelFunctionEngineUpdate».</summary>
    public static string PanelFunctionEngineUpdate => Loc.T(nameof(PanelFunctionEngineUpdate));

    /// <summary>Гейт умений: строка по ключу «PanelFunctionTray».</summary>
    public static string PanelFunctionTray => Loc.T(nameof(PanelFunctionTray));

    // ---- состояния умений (этап E2, шаг 3): проверена · не проверялась · известна беда ----

    /// <summary>Умения: строка по ключу «EnvSkillLineBareFormat».</summary>
    public static string EnvSkillLineBareFormat => Loc.T(nameof(EnvSkillLineBareFormat));

    /// <summary>Умения: строка по ключу «EnvSkillChecked».</summary>
    public static string EnvSkillChecked => Loc.T(nameof(EnvSkillChecked));

    /// <summary>Умения: строка по ключу «EnvSkillNotChecked».</summary>
    public static string EnvSkillNotChecked => Loc.T(nameof(EnvSkillNotChecked));

    /// <summary>Умения: строка по ключу «EnvSkillTrouble».</summary>
    public static string EnvSkillTrouble => Loc.T(nameof(EnvSkillTrouble));

    /// <summary>
    /// Умения: строка по ключу «EnvSkillNotDeclared» — беда НЕ в поломке, а в том, что сервер DSH
    /// такого вызова не объявляет (DEF-048, D-9). Прежде и здесь стояло «не работает», и человек
    /// читал «сломано» там, где верно «этого у сервера нет».
    /// </summary>
    public static string EnvSkillNotDeclared => Loc.T(nameof(EnvSkillNotDeclared));

    /// <summary>Умения: строка по ключу «EnvSkillReasonNotChecked».</summary>
    public static string EnvSkillReasonNotChecked => Loc.T(nameof(EnvSkillReasonNotChecked));

    /// <summary>Умения: строка по ключу «EnvSkillsUncheckedFormat».</summary>
    public static string EnvSkillsUncheckedFormat => Loc.T(nameof(EnvSkillsUncheckedFormat));

    /// <summary>Умения: строка по ключу «EnvSkillVersionsFormat».</summary>
    public static string EnvSkillVersionsFormat => Loc.T(nameof(EnvSkillVersionsFormat));

    /// <summary>Умения: строка по ключу «EnvSkillVersionUnknown».</summary>
    public static string EnvSkillVersionUnknown => Loc.T(nameof(EnvSkillVersionUnknown));

    /// <summary>Подсказки о версиях: строка по ключу «EnvSkillNotes».</summary>
    public static string EnvSkillNotes => Loc.T(nameof(EnvSkillNotes));

    /// <summary>Подсказки о версиях: строка по ключу «EnvSkillTroubles».</summary>
    public static string EnvSkillTroubles => Loc.T(nameof(EnvSkillTroubles));

    /// <summary>Подсказки о версиях: строка журнала по ключу «EngineHintsLoadedLog».</summary>
    public static string EngineHintsLoadedLog => Loc.T(nameof(EngineHintsLoadedLog));

    /// <summary>Подсказки о версиях: строка журнала по ключу «EngineHintsUnavailableLog».</summary>
    public static string EngineHintsUnavailableLog => Loc.T(nameof(EngineHintsUnavailableLog));

    // ---- ТЕЛЕФОН (этап F1, фундамент): состояния, код сопряжения, отказы, адрес ----
    //
    // Здесь только те строки, которые НУЖНЫ ЭТОМУ КУСКУ: состояния строки в меню значка,
    // код сопряжения, слова отказов (белый список, лимит попыток, срок кода) и выбор адреса
    // для QR. Раздел «Телефон» в настройках — отдельный шаг, и его строки заведутся там же,
    // где появится сам раздел: строка, за которой нет вызова, — мёртвая (стережёт
    // `SourceStringsTests.Каждая_строка_панели_где_то_используется`).

    /// <summary>Строка в меню значка: телефон подключён.</summary>
    public static string PhoneTrayConnected => Loc.T(nameof(PhoneTrayConnected));

    /// <summary>Строка в меню значка: телефон разрешён, но никто не подключён.</summary>
    public static string PhoneTrayWaiting => Loc.T(nameof(PhoneTrayWaiting));

    /// <summary>Код сопряжения крупно, с объяснением и сроком жизни: «{0}» и «{1}» минут.</summary>
    public static string PhonePairingCodeFormat => Loc.T(nameof(PhonePairingCodeFormat));

    /// <summary>Отказ: такого вызова телефону нельзя — с названным именем вызова и причиной.</summary>
    public static string PhoneCallRefusedFormat => Loc.T(nameof(PhoneCallRefusedFormat));

    /// <summary>Причина отказа: вызов не назван вовсе.</summary>
    public static string PhoneCallNoName => Loc.T(nameof(PhoneCallNoName));

    /// <summary>Причина отказа: имени нет в белом списке того, что телефону можно.</summary>
    public static string PhoneCallOutsideList => Loc.T(nameof(PhoneCallOutsideList));

    /// <summary>Отказ: с этого адреса неудачных попыток слишком много.</summary>
    public static string PhoneTooManyFromAddress => Loc.T(nameof(PhoneTooManyFromAddress));

    /// <summary>Отказ: неудачных попыток слишком много всего.</summary>
    public static string PhoneTooManyTotal => Loc.T(nameof(PhoneTooManyTotal));

    /// <summary>Отказ с паузой: попробуйте позже, через «{0}» минут.</summary>
    public static string PhoneTryLaterFormat => Loc.T(nameof(PhoneTryLaterFormat));

    /// <summary>Адрес для телефона найден: сам адрес и признак «подсеть on-link» — «{0}», «{1}».</summary>
    public static string PhoneAddressOneFormat => Loc.T(nameof(PhoneAddressOneFormat));

    /// <summary>Подходящих адресов несколько — пусть выберет человек: их «{0}».</summary>
    public static string PhoneAddressManyFormat => Loc.T(nameof(PhoneAddressManyFormat));

    /// <summary>Ни одного подходящего адреса — телефону показывать нечего.</summary>
    public static string PhoneAddressNone => Loc.T(nameof(PhoneAddressNone));

    /// <summary>Признак адреса: его подсеть ведёт на этот адаптер напрямую.</summary>
    public static string PhoneAddressOnLink => Loc.T(nameof(PhoneAddressOnLink));

    /// <summary>Признак адреса: подсеть on-link не подтвердилась.</summary>
    public static string PhoneAddressNotOnLink => Loc.T(nameof(PhoneAddressNotOnLink));

    // ---- ТЕЛЕФОН (этап F1, кусок «слушатель калитки»): запуск, страница входа, отказы, вопрос ----
    //
    // Здесь всё, что калитка ГОВОРИТ: слова запуска и остановки, страница входа (на трёх языках —
    // её смотрит телефон, и язык у него свой), отказы сопряжения, отказы белого списка и слова
    // вокруг вопроса агента. Раздел «Телефон» в настройках (F1.d) и страница телефона (F2)
    // заведут здесь своё — строка, за которой нет вызова, мёртвая (стережёт
    // `SourceStringsTests.Каждая_строка_панели_где_то_используется`).

    /// <summary>Отказ запуска: калитку открывает только обычный запуск человеком и только при
    /// включённом телефоне. Это и причина, и слова — они же уходят в журнал прогона проверки.</summary>
    public static string PhoneGateNoRightLog => Loc.T(nameof(PhoneGateNoRightLog));

    /// <summary>Отказ запуска: названный порт — порт сервера панели («{0}»), калитка его не занимает.</summary>
    public static string PhoneGatePortServerLogFormat => Loc.T(nameof(PhoneGatePortServerLogFormat));

    /// <summary>Отказ запуска: названное число («{0}») — не порт вовсе.</summary>
    public static string PhoneGatePortWrongLogFormat => Loc.T(nameof(PhoneGatePortWrongLogFormat));

    /// <summary>Отказ запуска: адреса в своей сети нет — открывать нечего.</summary>
    public static string PhoneGateNoAddressLog => Loc.T(nameof(PhoneGateNoAddressLog));

    /// <summary>Отказ запуска: назван ВСЕСЕТЕВОЙ адрес («0.0.0.0» / «::») — калитка на нём не встаёт (B-04).</summary>
    public static string PhoneGateAnyAddressLogFormat => Loc.T(nameof(PhoneGateAnyAddressLogFormat));

    /// <summary>Ответ телефона: движок его НЕ принял (конверт без ошибки, но `value:false`) — вопрос открыт.</summary>
    public static string PhoneGateAnswerNotTaken => Loc.T(nameof(PhoneGateAnswerNotTaken));

    /// <summary>Журнал: сколько подчинённых сессий убрано из списка телефона (и из скольких).</summary>
    public static string PhoneSessionsHiddenLogFormat => Loc.T(nameof(PhoneSessionsHiddenLogFormat));

    /// <summary>
    /// Журнал: ответ `session/list` не той формы — телефону отказ 502, ответ движка наружу не отдан.
    ///
    /// ⚠️ Прежний текст обещал «отдан телефону как есть, подчинённые не отфильтрованы» — это было
    /// НЕПРАВДОЙ: путь при такой форме отвечает `502` и ничего не отдаёт (находка t7, N-3).
    /// </summary>
    public static string PhoneSessionsShapeLogFormat => Loc.T(nameof(PhoneSessionsShapeLogFormat));

    /// <summary>Отказ запуска: порт «{0}» занят, а молчаливого переезда у панели нет.</summary>
    public static string PhoneGatePortBusyFormat => Loc.T(nameof(PhoneGatePortBusyFormat));

    /// <summary>Калитка открыта: адрес «{0}» и порт «{1}».</summary>
    public static string PhoneGateOpenedLogFormat => Loc.T(nameof(PhoneGateOpenedLogFormat));

    /// <summary>Калитка закрыта, порт освобождён.</summary>
    public static string PhoneGateStoppedLog => Loc.T(nameof(PhoneGateStoppedLog));

    /// <summary>Калитка не открылась — и вот причина словами: «{0}».</summary>
    public static string PhoneGateRefusedLogFormat => Loc.T(nameof(PhoneGateRefusedLogFormat));

    /// <summary>Двери к потоку событий нет — вопрос агента показать нечем.</summary>
    public static string PhoneEventDoorsMissing => Loc.T(nameof(PhoneEventDoorsMissing));

    /// <summary>Поток событий движка отказал («{0}») — подписка будет переоткрыта.</summary>
    public static string PhoneEventBrokenLogFormat => Loc.T(nameof(PhoneEventBrokenLogFormat));

    /// <summary>Входа в движок нет — подписку на события открыть нечем.</summary>
    public static string PhoneEventNoEngine => Loc.T(nameof(PhoneEventNoEngine));

    /// <summary>Подписка на события движка не открылась («{0}» — вид беды).</summary>
    public static string PhoneEventOpenFailedFormat => Loc.T(nameof(PhoneEventOpenFailedFormat));

    /// <summary>Подписка на события движка оборвалась — калитка переоткрывает её.</summary>
    public static string PhoneEventLostLog => Loc.T(nameof(PhoneEventLostLog));

    /// <summary>Cookie движка не приложилась к подписке на события.</summary>
    public static string PhoneEventCookieFailed => Loc.T(nameof(PhoneEventCookieFailed));

    /// <summary>Отказ: запрос телефон не разобран.</summary>
    public static string PhoneGateBadRequest => Loc.T(nameof(PhoneGateBadRequest));

    /// <summary>Отказ: запрос больше предела калитки («{0}» КиБ).</summary>
    public static string PhoneGateTooBigFormat => Loc.T(nameof(PhoneGateTooBigFormat));

    /// <summary>Отказ: по этому пути у калитки ничего нет («{0}»).</summary>
    public static string PhoneGateNotFoundFormat => Loc.T(nameof(PhoneGateNotFoundFormat));

    /// <summary>Отказ: этот путь не принимает такой метод — метод «{0}», путь «{1}».</summary>
    public static string PhoneGateBadMethodFormat => Loc.T(nameof(PhoneGateBadMethodFormat));

    /// <summary>Отказ: запрос пришёл не на имя своей двери (`Host`) или не со своей страницы
    /// (`Origin`, в том числе `null`) — сверка двери, B-03.</summary>
    public static string PhoneGateForeignDoor => Loc.T(nameof(PhoneGateForeignDoor));

    /// <summary>Отказ сопряжения: код — ровно шесть цифр.</summary>
    public static string PhoneGateCodeWrongShape => Loc.T(nameof(PhoneGateCodeWrongShape));

    /// <summary>Отказ сопряжения: в панели сейчас нет выпущенного кода.</summary>
    public static string PhoneGateNoCode => Loc.T(nameof(PhoneGateNoCode));

    /// <summary>Отказ сопряжения: код истёк.</summary>
    public static string PhoneGateCodeExpired => Loc.T(nameof(PhoneGateCodeExpired));

    /// <summary>Отказ сопряжения: код не подошёл.</summary>
    public static string PhoneGateBadCode => Loc.T(nameof(PhoneGateBadCode));

    /// <summary>Отказ сопряжения: пропуск не записался на диск.</summary>
    public static string PhoneGatePassNotSaved => Loc.T(nameof(PhoneGatePassNotSaved));

    /// <summary>Сопряжение прошло — телефону можно закрыть страницу.</summary>
    public static string PhoneGatePaired => Loc.T(nameof(PhoneGatePaired));

    /// <summary>Отказ: телефон не сопряжён (нет cookie или подпись чужая).</summary>
    public static string PhoneGateUnauthorized => Loc.T(nameof(PhoneGateUnauthorized));

    /// <summary>Вопрос снят: на него уже ответили (с компьютера или с другого устройства).</summary>
    public static string PhoneGateQuestionCancelled => Loc.T(nameof(PhoneGateQuestionCancelled));

    /// <summary>Вопрос снят по пределу ожидания: ответа не было «{0}» мин. — ход агента отменён
    /// (B-05, предел — <c>PhoneGate.QuestionWaitLimit</c>).</summary>
    public static string PhoneGateQuestionNoAnswerFormat => Loc.T(nameof(PhoneGateQuestionNoAnswerFormat));

    /// <summary>Вопросов к человеку сейчас нет.</summary>
    public static string PhoneGateNoQuestionNow => Loc.T(nameof(PhoneGateNoQuestionNow));

    /// <summary>Отказ ответа: вопроса сейчас нет.</summary>
    public static string PhoneGateNoQuestion => Loc.T(nameof(PhoneGateNoQuestion));

    /// <summary>Отказ ответа: этот вопрос уже снят или не наш.</summary>
    public static string PhoneGateStaleQuestion => Loc.T(nameof(PhoneGateStaleQuestion));

    /// <summary>Отказ ответа: канал событий движка не открыт — ответ отправить нечем.</summary>
    public static string PhoneGateNoChannel => Loc.T(nameof(PhoneGateNoChannel));

    /// <summary>Отказ: движок не ответил («{0}» — вид беды).</summary>
    public static string PhoneGateEngineSilentFormat => Loc.T(nameof(PhoneGateEngineSilentFormat));

    /// <summary>Отказ: движок отказал (код «{0}»).</summary>
    public static string PhoneGateEngineRefusedFormat => Loc.T(nameof(PhoneGateEngineRefusedFormat));

    /// <summary>Ответ на вопрос агента отправлен.</summary>
    public static string PhoneGateAnswerSent => Loc.T(nameof(PhoneGateAnswerSent));

    /// <summary>Калитка не открыта: сначала нужно узкое правило брандмауэра.</summary>
    public static string PhoneGateBlockedByFirewall => Loc.T(nameof(PhoneGateBlockedByFirewall));

    /// <summary>Журнал: телефон сопряжён (устройство «{0}», адрес «{1}»).</summary>
    public static string PhoneGatePairedLogFormat => Loc.T(nameof(PhoneGatePairedLogFormat));

    /// <summary>Журнал: файл пропуска не записался («{0}» — вид отказа и код, БЕЗ пути).</summary>
    public static string PhonePassSaveFailedLogFormat => Loc.T(nameof(PhonePassSaveFailedLogFormat));

    /// <summary>Журнал: файл пропуска не прочитался («{0}» — вид отказа и код, БЕЗ пути).</summary>
    public static string PhonePassReadFailedLogFormat => Loc.T(nameof(PhonePassReadFailedLogFormat));

    /// <summary>Вид отказа: файл держит другой процесс (журнальная часть строки причины).</summary>
    public static string PhonePassBusyLogReason => Loc.T(nameof(PhonePassBusyLogReason));

    /// <summary>Вид отказа: прав на файл нет (журнальная часть строки причины).</summary>
    public static string PhonePassNoRightsLogReason => Loc.T(nameof(PhonePassNoRightsLogReason));

    /// <summary>Журнал: вопрос агента показан телефону (событие «{0}», вопросов «{1}»).</summary>
    public static string PhoneGateQuestionLogFormat => Loc.T(nameof(PhoneGateQuestionLogFormat));

    /// <summary>Журнал: ответ телефона ушёл в движок (событие «{0}», устройство «{1}»).</summary>
    public static string PhoneGateAnswerLogFormat => Loc.T(nameof(PhoneGateAnswerLogFormat));

    /// <summary>Журнал: ответ телефона не ушёл («{0}» — короткая причина).</summary>
    public static string PhoneGateAnswerRefusedLogFormat => Loc.T(nameof(PhoneGateAnswerRefusedLogFormat));

    /// <summary>Журнал: ход агента отменён с телефона (событие «{0}», устройство «{1}»).</summary>
    public static string PhoneGateCancelledLogFormat => Loc.T(nameof(PhoneGateCancelledLogFormat));

    /// <summary>Журнал: новый вопрос агента заменил прежний, ход прежнего отменён
    /// (прежнее событие «{0}», новое «{1}») — B-05: слот один, но затирать молча нельзя.</summary>
    public static string PhoneGateQuestionReplacedLogFormat => Loc.T(nameof(PhoneGateQuestionReplacedLogFormat));

    /// <summary>Журнал: ответа не было «{0}» мин. — вопрос снят, ход агента отменён
    /// (событие «{1}») — B-05: предел ожидания <c>PhoneGate.QuestionWaitLimit</c>.</summary>
    public static string PhoneGateQuestionNoAnswerLogFormat => Loc.T(nameof(PhoneGateQuestionNoAnswerLogFormat));

    /// <summary>Журнал: отменить ход агента не удалось («{0}» — причина) — вопрос снят без отмены
    /// (событие «{1}»); «сняли» и «отменили» — разные ответы.</summary>
    public static string PhoneGateCancelFailedLogFormat => Loc.T(nameof(PhoneGateCancelFailedLogFormat));

    /// <summary>Отказ: поток одиночным запросом не зовётся — названо имя («{0}»).</summary>
    public static string PhoneGateStreamRefusedFormat => Loc.T(nameof(PhoneGateStreamRefusedFormat));

    /// <summary>Отказ списку: ответ движка не прочитался (код — только в журнал, не телефону).</summary>
    public static string PhoneWebListUnreadable => Loc.T(nameof(PhoneWebListUnreadable));

    /// <summary>Отказ живому потоку: открыто больше четырёх экранов.</summary>
    public static string PhoneWebTooManyScreens => Loc.T(nameof(PhoneWebTooManyScreens));

    /// <summary>Отказ живому потоку: адрес сессии пуст или не той формы.</summary>
    public static string PhoneWebSessionMissing => Loc.T(nameof(PhoneWebSessionMissing));

    /// <summary>Живой поток оборвался: телефону говорят это СЛОВАМИ и он переподключается сам.</summary>
    public static string PhoneWebLiveLost => Loc.T(nameof(PhoneWebLiveLost));

    /// <summary>
    /// Кнопка «Переподключиться» — СЛОВО ВЛАДЕЛЬЦА (D1, `d1-slova-vid.md` §2). Показывается только
    /// при живом статусе <c>lost|error</c>: там, где связь есть, кнопки нет.
    /// </summary>
    public static string PhoneWebReconnect => Loc.T(nameof(PhoneWebReconnect));

    /// <summary>Заголовок панели «Ждут ответа» (D1 §2) — h2 панели, не колокольчик.</summary>
    public static string PhoneWebWaitingTitle => Loc.T(nameof(PhoneWebWaitingTitle));

    /// <summary>Панель «Ждут ответа» пуста: никого не ждёт — сказано словами, а не пустотой.</summary>
    public static string PhoneWebWaitingEmpty => Loc.T(nameof(PhoneWebWaitingEmpty));

    /// <summary>Доступное имя колокольчика «Ждут ответа: {0}» (D1 §2) — печатается цифра, не фраза.</summary>
    public static string PhoneWebWaitingCountFormat => Loc.T(nameof(PhoneWebWaitingCountFormat));

    /// <summary>
    /// Доступное имя органа «к последнему сообщению» при счёте 0 (хвост S4a, P2 §2): видимого слова
    /// на кнопке нет — имя несёт только иконка, и оно обязано быть словом, а не именем ключа.
    /// </summary>
    public static string PhoneWebToLast => Loc.T(nameof(PhoneWebToLast));

    /// <summary>
    /// Имя того же органа при новых сообщениях («{0}» — их число) и текст строки <c>role="status"</c>:
    /// цифра в значке <c>aria-hidden</c>, поэтому счёт обязан прозвучать словами.
    /// </summary>
    public static string PhoneWebToLastCountFormat => Loc.T(nameof(PhoneWebToLastCountFormat));

    /// <summary>
    /// Доступное имя органа «к началу разговора» (D1 §1, §9). Новый ключ 11.11.2026: видимого слова
    /// на кнопке нет — имя несёт только иконка, и оно обязано быть словом, а не именем ключа.
    /// Печатает его веб-пульт (пара «вверх/вниз», W2); член нужен, чтобы у записи словаря был хозяин.
    /// </summary>
    public static string PhoneWebToTop => Loc.T(nameof(PhoneWebToTop));
    /// <summary>Кнопка меню в шапке списка.</summary>
    public static string PhoneWebMenu => Loc.T(nameof(PhoneWebMenu));

    /// <summary>Приглашение установки PWA: заголовок.</summary>
    public static string PhoneInstallWizTitle => Loc.T(nameof(PhoneInstallWizTitle));

    public static string PhoneInstallWizStep1 => Loc.T(nameof(PhoneInstallWizStep1));

    public static string PhoneInstallWizStep2 => Loc.T(nameof(PhoneInstallWizStep2));

    public static string PhoneInstallWizStep3 => Loc.T(nameof(PhoneInstallWizStep3));

    public static string PhoneInstallWizStepsAria => Loc.T(nameof(PhoneInstallWizStepsAria));

    public static string PhoneInstallWizName1 => Loc.T(nameof(PhoneInstallWizName1));

    public static string PhoneInstallWizName2 => Loc.T(nameof(PhoneInstallWizName2));

    public static string PhoneInstallWizName3 => Loc.T(nameof(PhoneInstallWizName3));

    public static string PhoneInstallWizBannerUnverified => Loc.T(nameof(PhoneInstallWizBannerUnverified));

    public static string PhoneInstallWizBannerCert => Loc.T(nameof(PhoneInstallWizBannerCert));

    public static string PhoneInstallWizBannerDone => Loc.T(nameof(PhoneInstallWizBannerDone));

    public static string PhoneInstallWizCertTitle => Loc.T(nameof(PhoneInstallWizCertTitle));

    public static string PhoneInstallWizCertBody => Loc.T(nameof(PhoneInstallWizCertBody));

    public static string PhoneInstallWizFile => Loc.T(nameof(PhoneInstallWizFile));

    public static string PhoneInstallWizAddr => Loc.T(nameof(PhoneInstallWizAddr));

    public static string PhoneInstallWizDownload => Loc.T(nameof(PhoneInstallWizDownload));

    public static string PhoneInstallWizOpenCert => Loc.T(nameof(PhoneInstallWizOpenCert));

    public static string PhoneInstallWizOpenNote => Loc.T(nameof(PhoneInstallWizOpenNote));

    public static string PhoneInstallWizAndroidWarnTitle => Loc.T(nameof(PhoneInstallWizAndroidWarnTitle));

    public static string PhoneInstallWizAndroidWarnBody => Loc.T(nameof(PhoneInstallWizAndroidWarnBody));

    public static string PhoneInstallWizCheckTitle => Loc.T(nameof(PhoneInstallWizCheckTitle));

    public static string PhoneInstallWizCheck => Loc.T(nameof(PhoneInstallWizCheck));

    public static string PhoneInstallWizCheckNote => Loc.T(nameof(PhoneInstallWizCheckNote));

    public static string PhoneInstallWizChecking => Loc.T(nameof(PhoneInstallWizChecking));

    public static string PhoneInstallWizCheckingSub => Loc.T(nameof(PhoneInstallWizCheckingSub));

    public static string PhoneInstallWizTrusted => Loc.T(nameof(PhoneInstallWizTrusted));

    public static string PhoneInstallWizTrustedNote => Loc.T(nameof(PhoneInstallWizTrustedNote));

    public static string PhoneInstallWizNext => Loc.T(nameof(PhoneInstallWizNext));

    public static string PhoneInstallWizFailTitle => Loc.T(nameof(PhoneInstallWizFailTitle));

    public static string PhoneInstallWizFailIntro => Loc.T(nameof(PhoneInstallWizFailIntro));

    public static string PhoneInstallWizFailReason1 => Loc.T(nameof(PhoneInstallWizFailReason1));

    public static string PhoneInstallWizFailReason2 => Loc.T(nameof(PhoneInstallWizFailReason2));

    public static string PhoneInstallWizFailReason3 => Loc.T(nameof(PhoneInstallWizFailReason3));

    public static string PhoneInstallWizFailReason4 => Loc.T(nameof(PhoneInstallWizFailReason4));

    public static string PhoneInstallWizRetry => Loc.T(nameof(PhoneInstallWizRetry));

    public static string PhoneInstallWizHowInstall => Loc.T(nameof(PhoneInstallWizHowInstall));

    public static string PhoneInstallWizOpenHttps => Loc.T(nameof(PhoneInstallWizOpenHttps));

    public static string PhoneInstallWizHttpsNote => Loc.T(nameof(PhoneInstallWizHttpsNote));

    public static string PhoneInstallWizFallbackTitle => Loc.T(nameof(PhoneInstallWizFallbackTitle));

    public static string PhoneInstallWizFallback1 => Loc.T(nameof(PhoneInstallWizFallback1));

    public static string PhoneInstallWizFallback2 => Loc.T(nameof(PhoneInstallWizFallback2));

    public static string PhoneInstallWizFallback3 => Loc.T(nameof(PhoneInstallWizFallback3));

    public static string PhoneInstallWizFallback4 => Loc.T(nameof(PhoneInstallWizFallback4));

    public static string PhoneInstallWizFallback5 => Loc.T(nameof(PhoneInstallWizFallback5));

    public static string PhoneInstallWizFallbackNote => Loc.T(nameof(PhoneInstallWizFallbackNote));

    public static string PhoneInstallWizOnceNote => Loc.T(nameof(PhoneInstallWizOnceNote));

    public static string PhoneInstallWizAppTitle => Loc.T(nameof(PhoneInstallWizAppTitle));

    public static string PhoneInstallWizAppBody => Loc.T(nameof(PhoneInstallWizAppBody));

    public static string PhoneInstallWizInstall => Loc.T(nameof(PhoneInstallWizInstall));

    public static string PhoneInstallWizChromeNote => Loc.T(nameof(PhoneInstallWizChromeNote));

    public static string PhoneInstallWizStandaloneWarnTitle => Loc.T(nameof(PhoneInstallWizStandaloneWarnTitle));

    public static string PhoneInstallWizStandaloneWarnBody => Loc.T(nameof(PhoneInstallWizStandaloneWarnBody));

    public static string PhoneInstallWizAfterTitle => Loc.T(nameof(PhoneInstallWizAfterTitle));

    public static string PhoneInstallWizKvIcon => Loc.T(nameof(PhoneInstallWizKvIcon));

    public static string PhoneInstallWizKvIconV => Loc.T(nameof(PhoneInstallWizKvIconV));

    public static string PhoneInstallWizKvLaunch => Loc.T(nameof(PhoneInstallWizKvLaunch));

    public static string PhoneInstallWizKvLaunchV => Loc.T(nameof(PhoneInstallWizKvLaunchV));

    public static string PhoneInstallWizKvOffline => Loc.T(nameof(PhoneInstallWizKvOffline));

    public static string PhoneInstallWizKvOfflineV => Loc.T(nameof(PhoneInstallWizKvOfflineV));

    public static string PhoneInstallWizCacheNote => Loc.T(nameof(PhoneInstallWizCacheNote));

    public static string PhoneInstallWizDone => Loc.T(nameof(PhoneInstallWizDone));

    public static string PhoneInstallWizDoneTitle => Loc.T(nameof(PhoneInstallWizDoneTitle));

    public static string PhoneInstallWizDoneBody => Loc.T(nameof(PhoneInstallWizDoneBody));

    public static string PhoneInstallWizKvApp => Loc.T(nameof(PhoneInstallWizKvApp));

    public static string PhoneInstallWizKvAppV => Loc.T(nameof(PhoneInstallWizKvAppV));

    public static string PhoneInstallWizKvCache => Loc.T(nameof(PhoneInstallWizKvCache));

    public static string PhoneInstallWizKvCacheV => Loc.T(nameof(PhoneInstallWizKvCacheV));

    public static string PhoneInstallWizKvClear => Loc.T(nameof(PhoneInstallWizKvClear));

    public static string PhoneInstallWizKvClearV => Loc.T(nameof(PhoneInstallWizKvClearV));

    public static string PhoneInstallWizOpenSessions => Loc.T(nameof(PhoneInstallWizOpenSessions));

    public static string PhoneInstallWizAgain => Loc.T(nameof(PhoneInstallWizAgain));

    public static string PhoneInstallWizOnceNote2 => Loc.T(nameof(PhoneInstallWizOnceNote2));

    public static string PhoneInstallWizBackLater => Loc.T(nameof(PhoneInstallWizBackLater));

    public static string PhoneInstallWizBackCert => Loc.T(nameof(PhoneInstallWizBackCert));

    public static string PhoneInstallWizPromptFailTitle => Loc.T(nameof(PhoneInstallWizPromptFailTitle));

    public static string PhoneInstallWizPromptFailBody => Loc.T(nameof(PhoneInstallWizPromptFailBody));

    public static string PhoneInstallWizNoEventTitle => Loc.T(nameof(PhoneInstallWizNoEventTitle));

    public static string PhoneInstallWizNoEventBody => Loc.T(nameof(PhoneInstallWizNoEventBody));

    public static string PhoneInstallWizYandexNote => Loc.T(nameof(PhoneInstallWizYandexNote));

    // Встроенный браузер приложения Яндекс (DEF-267, вердикт владельца 13.12): note + no-event.
    public static string PhoneInstallWizYandexInappNote => Loc.T(nameof(PhoneInstallWizYandexInappNote));

    public static string PhoneInstallWizOtherNote => Loc.T(nameof(PhoneInstallWizOtherNote));

    public static string PhoneInstallWizYandexNoEvent => Loc.T(nameof(PhoneInstallWizYandexNoEvent));

    public static string PhoneInstallWizYandexInappNoEvent => Loc.T(nameof(PhoneInstallWizYandexInappNoEvent));

    public static string PhoneInstallWizOtherNoEvent => Loc.T(nameof(PhoneInstallWizOtherNoEvent));

    public static string PhoneInstallWizSamsungNote => Loc.T(nameof(PhoneInstallWizSamsungNote));

    public static string PhoneInstallWizSamsungNoEvent => Loc.T(nameof(PhoneInstallWizSamsungNoEvent));

    public static string PhoneInstallWizOperaNote => Loc.T(nameof(PhoneInstallWizOperaNote));

    public static string PhoneInstallWizOperaNoEvent => Loc.T(nameof(PhoneInstallWizOperaNoEvent));

    public static string PhoneInstallWizEdgeNote => Loc.T(nameof(PhoneInstallWizEdgeNote));

    public static string PhoneInstallWizEdgeNoEvent => Loc.T(nameof(PhoneInstallWizEdgeNoEvent));

    public static string PhoneInstallWizFirefoxNote => Loc.T(nameof(PhoneInstallWizFirefoxNote));

    public static string PhoneInstallWizFirefoxNoEvent => Loc.T(nameof(PhoneInstallWizFirefoxNoEvent));

    public static string PhoneInstallWizShortcutWarn => Loc.T(nameof(PhoneInstallWizShortcutWarn));

    public static string PhoneWebQuestionLater => Loc.T(nameof(PhoneWebQuestionLater));
    /// <summary>Журнал: список сессий не прочитан («{0}» — код движка, без тела и путей).</summary>
    public static string PhoneListFailedLogFormat => Loc.T(nameof(PhoneListFailedLogFormat));

    /// <summary>Журнал: телефону не показаны записи («{0}» из «{1}») — белый список отбросил.</summary>
    public static string PhoneRecordsDroppedLogFormat => Loc.T(nameof(PhoneRecordsDroppedLogFormat));

    /// <summary>
    /// Журнал: телефону не показаны АРХИВНЫЕ сессии («{0}» из «{1}»). Только счёт: ни имён, ни
    /// путей — архив приходит из `workspace/follow` набором адресов, и наружу уходит лишь число
    /// (слово владельца 11.11.2026, R1 §3.2).
    /// </summary>
    public static string PhoneSessionsArchivedLogFormat => Loc.T(nameof(PhoneSessionsArchivedLogFormat));

    /// <summary>
    /// Журнал: архив не прочитан («{0}» — машинная причина без имён и путей) — СПИСОК ОТДАН БЕЗ
    /// ФИЛЬТРА. Молчать об этом нельзя: человек увидел бы архивные строки, не зная почему (R1 §3.2).
    /// </summary>
    public static string PhoneWorkspaceFailedLogFormat => Loc.T(nameof(PhoneWorkspaceFailedLogFormat));

    /// <summary>
    /// Журнал: живая очередь молчит («{0}» — машинная причина) — лента работает без неё. Один раз
    /// на причину: поток `session/control` мог не открыться, и обещать очередь было бы ложью.
    /// </summary>
    public static string PhoneLiveQueueSilentLogFormat => Loc.T(nameof(PhoneLiveQueueSilentLogFormat));

    /// <summary>
    /// Журнал: живая очередь отбросила чужие кадры («{0}») — чужая сессия или чужая проекция.
    /// Считается числом и БЕЗ имён: в кадре мог быть `workingDirectory` (путь) и тексты ходов.
    /// </summary>
    public static string PhoneLiveQueueDroppedLogFormat => Loc.T(nameof(PhoneLiveQueueDroppedLogFormat));

    /// <summary>Журнал: список сессий урезан под размер ответа («{0}» урезано, показано «{1}»).</summary>
    public static string PhoneListTrimmedLogFormat => Loc.T(nameof(PhoneListTrimmedLogFormat));

    /// <summary>Отказ: телефону открыты только обычные сессии (подчинённую не открываем).</summary>
    public static string PhoneWebSubagentRefused => Loc.T(nameof(PhoneWebSubagentRefused));

    /// <summary>Отказ догону: страница движка не прочиталась или не уложилась в пределы.</summary>
    public static string PhoneWebOlderFailed => Loc.T(nameof(PhoneWebOlderFailed));

    /// <summary>Журнал: вопрос агента не показан телефону («{0}» — почему, без текста вопроса).</summary>
    public static string PhoneQuestionUnreadableLogFormat => Loc.T(nameof(PhoneQuestionUnreadableLogFormat));

    /// <summary>Журнал: доводы догона не приняты («{0}» — что именно не так, без тела).</summary>
    public static string PhoneOlderArgsLogFormat => Loc.T(nameof(PhoneOlderArgsLogFormat));

    // ---- СЛОВА ПУЛЬТА S1+S2 (t11): члены по именам словарей -------------------------------------------------
    //
    // ⚠️ Их зовёт не C#-окно, а `PhoneWebWords` (boot.words пульта): тексты живут в JSON, здесь —
    // только имена. Без члена `--lang-selftest` говорит «записей словаря без члена», а пульт
    // показывает имя ключа вместо слов (так было с t5 до t11).

    /// <summary>Пульт: заголовок списка сессий.</summary>
    public static string PhoneWebListTitle => Loc.T(nameof(PhoneWebListTitle));

    /// <summary>Пульт: число сессий («Сессий: {0}»).</summary>
    public static string PhoneWebListCountFormat => Loc.T(nameof(PhoneWebListCountFormat));

    /// <summary>Пульт: «показаны последние {0} из {1}».</summary>
    public static string PhoneWebListShownFormat => Loc.T(nameof(PhoneWebListShownFormat));

    /// <summary>Пульт: заголовок пустого списка.</summary>
    public static string PhoneWebListEmptyTitle => Loc.T(nameof(PhoneWebListEmptyTitle));

    /// <summary>Пульт: объяснение пустого списка.</summary>
    public static string PhoneWebListEmpty => Loc.T(nameof(PhoneWebListEmpty));

    /// <summary>Пульт: состояние строки — ждёт ответа.</summary>
    public static string PhoneWebStateWaiting => Loc.T(nameof(PhoneWebStateWaiting));

    /// <summary>Пульт: состояние строки — работает.</summary>
    public static string PhoneWebStateRunning => Loc.T(nameof(PhoneWebStateRunning));

    /// <summary>Пульт: состояние строки — закончила.</summary>
    public static string PhoneWebStateDone => Loc.T(nameof(PhoneWebStateDone));

    /// <summary>Пульт: состояние строки — ещё не было задачи.</summary>
    public static string PhoneWebStateBlank => Loc.T(nameof(PhoneWebStateBlank));

    /// <summary>Пульт: состояние строки без подтверждённой панели — «Работает» не факт (DEF-315).</summary>
    public static string PhoneWebStateUnknown => Loc.T(nameof(PhoneWebStateUnknown));

    /// <summary>Пульт: сессия без названия.</summary>
    public static string PhoneWebUntitled => Loc.T(nameof(PhoneWebUntitled));

    /// <summary>Пульт: «в очереди: {0}».</summary>
    public static string PhoneWebInboxFormat => Loc.T(nameof(PhoneWebInboxFormat));

    /// <summary>Пульт: «ходов: {0}».</summary>
    public static string PhoneWebStatsFormat => Loc.T(nameof(PhoneWebStatsFormat));

    /// <summary>Пульт: к списку сессий.</summary>
    public static string PhoneWebBackToList => Loc.T(nameof(PhoneWebBackToList));

    /// <summary>Пульт: обновить.</summary>
    public static string PhoneWebRefresh => Loc.T(nameof(PhoneWebRefresh));

    /// <summary>Пульт: заголовок «сессия не открылась».</summary>
    public static string PhoneWebSessionMissingTitle => Loc.T(nameof(PhoneWebSessionMissingTitle));

    /// <summary>Пульт: заголовок «пока пусто» в сессии.</summary>
    public static string PhoneWebSessionEmptyTitle => Loc.T(nameof(PhoneWebSessionEmptyTitle));

    /// <summary>Пульт: объяснение «в сессии ещё нет переписки».</summary>
    public static string PhoneWebSessionEmpty => Loc.T(nameof(PhoneWebSessionEmpty));

    /// <summary>Пульт: «подключаюсь к сессии…».</summary>
    public static string PhoneWebLiveConnecting => Loc.T(nameof(PhoneWebLiveConnecting));

    /// <summary>Пульт: кнопка «показать раньше».</summary>
    public static string PhoneWebShowEarlier => Loc.T(nameof(PhoneWebShowEarlier));

    /// <summary>Пульт: разделитель хода «ход {0}».</summary>
    public static string PhoneWebTurnFormat => Loc.T(nameof(PhoneWebTurnFormat));

    /// <summary>Пульт: «ход закончился ошибкой».</summary>
    public static string PhoneWebTurnError => Loc.T(nameof(PhoneWebTurnError));

    /// <summary>Пульт: «выполняет: {0}».</summary>
    public static string PhoneWebToolRunningFormat => Loc.T(nameof(PhoneWebToolRunningFormat));

    /// <summary>Пульт: «{0} — готово».</summary>
    public static string PhoneWebToolDoneFormat => Loc.T(nameof(PhoneWebToolDoneFormat));

    /// <summary>Пульт: «{0} — не вышло».</summary>
    public static string PhoneWebToolFailedFormat => Loc.T(nameof(PhoneWebToolFailedFormat));

    /// <summary>Пульт: «вложение — посмотрите на компьютере».</summary>
    public static string PhoneWebAttachmentNote => Loc.T(nameof(PhoneWebAttachmentNote));

    /// <summary>Пульт: «другой агент ждёт ответа».</summary>
    public static string PhoneWebQuestionElsewhere => Loc.T(nameof(PhoneWebQuestionElsewhere));

    /// <summary>Пульт: кнопка «открыть».</summary>
    public static string PhoneWebOpen => Loc.T(nameof(PhoneWebOpen));

    /// <summary>Пульт: «спрашивает подчинённый агент».</summary>
    public static string PhoneWebFromSubagent => Loc.T(nameof(PhoneWebFromSubagent));

    /// <summary>Пульт: «отправляю ответ…».</summary>
    public static string PhoneWebAnswerSending => Loc.T(nameof(PhoneWebAnswerSending));

    /// <summary>Пульт: заголовок «нужен JavaScript».</summary>
    public static string PhoneWebNoScriptTitle => Loc.T(nameof(PhoneWebNoScriptTitle));

    /// <summary>Пульт: объяснение без JavaScript.</summary>
    public static string PhoneWebNoScript => Loc.T(nameof(PhoneWebNoScript));

    /// <summary>Пульт: «если это сообщение не исчезло — обновите страницу».</summary>
    public static string PhoneWebBootFallback => Loc.T(nameof(PhoneWebBootFallback));

    /// <summary>Пульт: «загружаю пульт…».</summary>
    public static string PhoneWebLoading => Loc.T(nameof(PhoneWebLoading));

    /// <summary>Пульт: «пульт не запустился».</summary>
    public static string PhoneWebCrash => Loc.T(nameof(PhoneWebCrash));

    /// <summary>Пульт: кнопка «да, отменить ход».</summary>
    public static string PhonePageCancelYes => Loc.T(nameof(PhonePageCancelYes));

    /// <summary>Пульт: кнопка «нет, оставить».</summary>
    public static string PhonePageCancelNo => Loc.T(nameof(PhonePageCancelNo));

    /// <summary>Пульт: подпись «свой ответ», когда вариантов нет.</summary>
    public static string PhonePageOwnLabelRequired => Loc.T(nameof(PhonePageOwnLabelRequired));

    /// <summary>Отказ: это служебная дверь движка — телефон отвечает своей дверью.</summary>
    public static string PhoneGateInternalRefused => Loc.T(nameof(PhoneGateInternalRefused));

    /// <summary>Отказ: доводы не присланы — этот вызов ждёт объект «{0}» внутри args.</summary>
    public static string PhoneGateNoArgumentsFormat => Loc.T(nameof(PhoneGateNoArgumentsFormat));

    /// <summary>Отказ: ссылки входа в движок не нашлось.</summary>
    public static string PhoneGateNoEngine => Loc.T(nameof(PhoneGateNoEngine));

    /// <summary>Отказ: вход в движок не состоялся (код «{0}»).</summary>
    public static string PhoneGateLoginFailedFormat => Loc.T(nameof(PhoneGateLoginFailedFormat));

    /// <summary>Движок не принял вход (код «{0}») — панель войдёт заново.</summary>
    public static string PhoneGateLoginStaleFormat => Loc.T(nameof(PhoneGateLoginStaleFormat));

    /// <summary>Заголовок страницы входа.</summary>
    public static string PhonePageTitle => Loc.T(nameof(PhonePageTitle));

    /// <summary>Объяснение на странице входа: что за код и откуда его взять.</summary>
    public static string PhonePageIntro => Loc.T(nameof(PhonePageIntro));

    /// <summary>Подпись поля кода на странице входа.</summary>
    public static string PhonePageCodeLabel => Loc.T(nameof(PhonePageCodeLabel));

    /// <summary>Кнопка страницы входа.</summary>
    public static string PhonePageSubmit => Loc.T(nameof(PhonePageSubmit));

    /// <summary>Страница входа: запрос не ушёл вовсе (нет сети, страница устарела).</summary>
    public static string PhonePageError => Loc.T(nameof(PhonePageError));

    // ---- ТЕЛЕФОН (этап F1.d): РАЗДЕЛ «ТЕЛЕФОН» В ОКНЕ НАСТРОЕК --------------------------------
    //
    // Здесь всё, что говорит САМ РАЗДЕЛ: состояние и согласие, порт калитки, код сопряжения,
    // список подключённых и адрес своей сети. Слова отказов и состояния страницы входа живут
    // выше — они принадлежат калитке, а не окну.
    //
    // ⚠️ Ни одной строки «за компанию»: за каждой стоит вызов в `Views\SettingsWindow.axaml.cs`
    // или `Shell\PhoneSection.cs`, и это стережёт
    // `SourceStringsTests.Каждая_строка_панели_где_то_используется`.

    /// <summary>Заголовок карточки доступа (k1 = C): «Доступ с телефона», не «калитка».</summary>
    public static string PhoneAccessTitle => Loc.T(nameof(PhoneAccessTitle));

    /// <summary>Состояние доступа (k1 = C): «Доступ с телефона открыт».</summary>
    public static string PhoneAccessOpen => Loc.T(nameof(PhoneAccessOpen));

    /// <summary>Рубильник: разрешить телефону подключаться к этой панели.</summary>
    public static string PhoneAllowedCheck => Loc.T(nameof(PhoneAllowedCheck));


    /// <summary>ОДНА строка доступа (t77): открыт и адрес:порт.</summary>
    public static string PhoneAccessOpenFormat => Loc.T(nameof(PhoneAccessOpenFormat));

    /// <summary>ОДНА строка доступа (t77): закрыт — без перечня причин на виду.</summary>
    public static string PhoneAccessClosed => Loc.T(nameof(PhoneAccessClosed));


    /// <summary>Когда человек разрешил телефон: «{0}» — та же отметка времени, что у цен.</summary>
    public static string PhoneConsentFormat => Loc.T(nameof(PhoneConsentFormat));

    /// <summary>Причина закрытой двери: правило есть и оно наше, а подключение всё равно не открылось.</summary>
    public static string PhoneClosedRuleReady => Loc.T(nameof(PhoneClosedRuleReady));

    /// <summary>Причина закрытой двери: прочитать правило не удалось — и это НЕ «правила нет».</summary>
    public static string PhoneClosedUnread => Loc.T(nameof(PhoneClosedUnread));

    /// <summary>Причина закрытой двери: телефон вообще не разрешён — открывать нечего.</summary>
    public static string PhoneClosedOff => Loc.T(nameof(PhoneClosedOff));
    /// <summary>Телефоном в этом прогоне не управляют: двери к калитке нет вовсе.</summary>
    public static string PhoneNoDoor => Loc.T(nameof(PhoneNoDoor));


    /// <summary>Та же кнопка, когда код уже выпущен: показать его снова, а не взять новый.</summary>

    /// <summary>Заметка под кодом: код выпущен только что.</summary>
    public static string PhoneCodeFresh => Loc.T(nameof(PhoneCodeFresh));

    /// <summary>Заметка под кодом: это тот же код, что показывали.</summary>
    public static string PhoneCodeShownAgain => Loc.T(nameof(PhoneCodeShownAgain));

    /// <summary>Код показать не удалось: калитка закрыта — брать код неоткуда.</summary>
    public static string PhoneCodeFailed => Loc.T(nameof(PhoneCodeFailed));

    /// <summary>Заголовок списка подключённых.</summary>
    public static string PhoneDevicesTitle => Loc.T(nameof(PhoneDevicesTitle));


    /// <summary>DEF-271: «Подключено телефонов: {0} · сеансов браузеров: {1}».</summary>
    public static string PhoneDevicesSummaryFormat => Loc.T(nameof(PhoneDevicesSummaryFormat));

    /// <summary>DEF-271: «Отвязать телефон» — убирает все сеансы этого телефона.</summary>
    public static string PhoneDevicesForgetPhoneButton => Loc.T(nameof(PhoneDevicesForgetPhoneButton));

    /// <summary>DEF-271: note про cookie — сеанс внутри телефона, а не новый телефон.</summary>
    public static string PhoneDevicesCookieNote => Loc.T(nameof(PhoneDevicesCookieNote));

    /// <summary>DEF-271: имена сеансов браузеров внутри карточки телефона.</summary>
    public static string PhoneDeviceSessionYandexInapp => Loc.T(nameof(PhoneDeviceSessionYandexInapp));

    /// <summary>DEF-271: сеанс «Яндекс Браузер».</summary>
    public static string PhoneDeviceSessionYandex => Loc.T(nameof(PhoneDeviceSessionYandex));

    /// <summary>DEF-271: сеанс «Chrome».</summary>
    public static string PhoneDeviceSessionChrome => Loc.T(nameof(PhoneDeviceSessionChrome));

    /// <summary>DEF-271: сеанс нераспознанного браузера — честно «браузер телефона».</summary>
    public static string PhoneDeviceSessionOther => Loc.T(nameof(PhoneDeviceSessionOther));

    /// <summary>DEF-271: отметки сеанса, один миг: «подключился и уже виден: {0}».</summary>
    public static string PhoneDeviceStampsOneMomentFormat => Loc.T(nameof(PhoneDeviceStampsOneMomentFormat));

    /// <summary>DEF-271: отметки сеанса, два мига: «подключился: {0} · виден: {1}».</summary>
    public static string PhoneDeviceStampsFormat => Loc.T(nameof(PhoneDeviceStampsFormat));

    /// <summary>Устройств нет вовсе: телефон ещё не подключался.</summary>
    public static string PhoneDevicesEmpty => Loc.T(nameof(PhoneDevicesEmpty));

    /// <summary>Строка устройства: «{0}» — имя, «{1}» — когда подключился, «{2}» — когда видели.</summary>
    public static string PhoneDeviceFormat => Loc.T(nameof(PhoneDeviceFormat));

    /// <summary>Кнопка «Отвязать» у одного устройства.</summary>
    public static string PhoneForgetDeviceButton => Loc.T(nameof(PhoneForgetDeviceButton));

    /// <summary>Отвязать устройство не удалось: запись не сохранилась.</summary>
    public static string PhoneForgetFailed => Loc.T(nameof(PhoneForgetFailed));

    /// <summary>Заголовок блока адреса: по какому адресу телефон найдёт эту панель.</summary>
    public static string PhoneAddressTitle => Loc.T(nameof(PhoneAddressTitle));

    /// <summary>Замечание про смену адреса: он выдан по DHCP и может измениться.</summary>
    public static string PhoneAddressNote => Loc.T(nameof(PhoneAddressNote));

    /// <summary>Ни одного подходящего адреса: телефону показывать нечего.</summary>
    public static string PhoneAddressNoAddresses => Loc.T(nameof(PhoneAddressNoAddresses));

    /// <summary>Адрес ВЫБРАН человеком: среди нескольких подходящих он назвал этот — «{0}».</summary>
    public static string PhoneAddressPickedFormat => Loc.T(nameof(PhoneAddressPickedFormat));

    /// <summary>Выбор адреса запомнить не удалось: панель его не знает.</summary>
    public static string PhoneAddressFailed => Loc.T(nameof(PhoneAddressFailed));

    /// <summary>Когда телефон выходил на связь: «{0}» — та же отметка времени, что у цен.</summary>
    public static string PhoneSeenFormat => Loc.T(nameof(PhoneSeenFormat));

    /// <summary>Телефон на связь не выходил ни разу.</summary>
    public static string PhoneSeenNever => Loc.T(nameof(PhoneSeenNever));

    /// <summary>Заголовок блока QR: код, который человек наводит камерой телефона.</summary>
    public static string PhoneQrTitle => Loc.T(nameof(PhoneQrTitle));

    /// <summary>Слова про QR: в нём ТОЛЬКО адрес, шесть цифр человек вводит руками.</summary>
    public static string PhoneQrNote => Loc.T(nameof(PhoneQrNote));

    /// <summary>Адреса нет — значит и QR рисовать не с чего.</summary>
    public static string PhoneQrNoAddress => Loc.T(nameof(PhoneQrNoAddress));

    /// <summary>QR нарисовать не удалось: адрес не закодировался.</summary>
    public static string PhoneQrFailed => Loc.T(nameof(PhoneQrFailed));

    /// <summary>
    /// Прогон съёмки: адрес под маской, и QR кадра нарисован ИЗ НЕЁ, а не из настоящего адреса, —
    /// поэтому человеку и сказано, что код здесь **образец** (кадр уезжает в README).
    /// </summary>
    public static string PhoneQrMasked => Loc.T(nameof(PhoneQrMasked));

    /// <summary>Рубильник не записался: телефон остался как был.</summary>
    public static string PhoneToggleFailed => Loc.T(nameof(PhoneToggleFailed));

    /// <summary>Журнал: при выключении телефона устройства отвязать не удалось.</summary>
    public static string PhoneForgetAllFailedLog => Loc.T(nameof(PhoneForgetAllFailedLog));


    /// <summary>
    /// Подсказка погашенной кнопки кода, когда дверь закрыта: кнопка остаётся на месте (орган либо
    /// виден, либо объясняет, почему его нет), а причина сказана словами, а не отказом по нажатию.
    /// </summary>
    public static string TipPhoneShowCodeClosed => Loc.T(nameof(TipPhoneShowCodeClosed));

    /// <summary>Подсказка кнопки «Отвязать» у устройства.</summary>
    public static string TipPhoneForgetDeviceButton => Loc.T(nameof(TipPhoneForgetDeviceButton));

    /// <summary>Состояние: правило на порт есть.</summary>
    public static string FirewallStateReadyFormat => Loc.T(nameof(FirewallStateReadyFormat));

    /// <summary>Состояние: правила нет.</summary>
    public static string FirewallStateAbsent => Loc.T(nameof(FirewallStateAbsent));

    /// <summary>Состояние: правило с именем панели есть, но указывает на ДРУГУЮ копию панели.</summary>
    public static string FirewallStateOtherPath => Loc.T(nameof(FirewallStateOtherPath));

    /// <summary>Состояние: правило с именем панели есть, но открыто для ДРУГОГО порта.</summary>
    public static string FirewallStateOtherPort => Loc.T(nameof(FirewallStateOtherPort));

    /// <summary>Состояние: правил с именем панели несколько.</summary>
    public static string FirewallStateSeveral => Loc.T(nameof(FirewallStateSeveral));

    /// <summary>Состояние брандмауэра прочитать не удалось.</summary>
    public static string FirewallStateUnknownFormat => Loc.T(nameof(FirewallStateUnknownFormat));

    /// <summary>Правило есть, но проверить его не удалось («{0}» — причина).</summary>
    public static string FirewallStateUnverifiedFormat => Loc.T(nameof(FirewallStateUnverifiedFormat));

    /// <summary>Этому прогону брандмауэр не подчиняется.</summary>
    public static string FirewallNoDoor => Loc.T(nameof(FirewallNoDoor));

    /// <summary>Кнопка «Разрешить подключение с телефона».</summary>
    public static string FirewallAllowButton => Loc.T(nameof(FirewallAllowButton));

    /// <summary>Предупреждение перед ДОБАВЛЕНИЕМ правила, когда правила нет.</summary>
    public static string FirewallBeforeAddFormat => Loc.T(nameof(FirewallBeforeAddFormat));

    /// <summary>
    /// Предупреждение перед ПОЧИНКОЙ: правило с именем панели есть, но не наше (другая сборка или
    /// другой порт). Слова ДО называют и уборку, и постановку — потому что нажатие одно.
    /// </summary>
    public static string FirewallBeforeRepairFormat => Loc.T(nameof(FirewallBeforeRepairFormat));

    /// <summary>Предупреждение перед снятием правила.</summary>
    public static string FirewallBeforeRemove => Loc.T(nameof(FirewallBeforeRemove));

    /// <summary>Ожидание подтверждения Windows.</summary>
    public static string FirewallWorking => Loc.T(nameof(FirewallWorking));

    /// <summary>
    /// Итог починки: подключение ОТКРЫТО. Слова про дверь, а не про команду: успех решён по
    /// «калитка слушает», а не по коду возврата netsh.
    /// </summary>
    public static string FirewallDoneOpenedFormat => Loc.T(nameof(FirewallDoneOpenedFormat));

    /// <summary>Итог починки: правило встало, а дверь не открылась — причина названа журналом.</summary>
    public static string FirewallDoneNotOpened => Loc.T(nameof(FirewallDoneNotOpened));

    /// <summary>Итог: правило убрано.</summary>
    public static string FirewallDoneRemove => Loc.T(nameof(FirewallDoneRemove));

    /// <summary>Итог: подтверждения Windows не было, ничего не изменено.</summary>
    public static string FirewallRefused => Loc.T(nameof(FirewallRefused));

    /// <summary>Итог: изменение не удалось, ничего не изменено.</summary>
    public static string FirewallFailedFormat => Loc.T(nameof(FirewallFailedFormat));

    /// <summary>Убрать правило не удалось: оно на месте.</summary>
    public static string FirewallNotRemoved => Loc.T(nameof(FirewallNotRemoved));

    /// <summary>Для этого порта правило не ставится.</summary>
    public static string FirewallPortUnusableFormat => Loc.T(nameof(FirewallPortUnusableFormat));

    /// <summary>Подсказка кнопки изменения правила брандмауэра.</summary>
    public static string FirewallTipButton => Loc.T(nameof(FirewallTipButton));

    /// <summary>Журнал: правило брандмауэра добавлено.</summary>
    public static string FirewallAddedLogFormat => Loc.T(nameof(FirewallAddedLogFormat));

    /// <summary>Журнал: правило панели убрано.</summary>
    public static string FirewallRemovedLog => Loc.T(nameof(FirewallRemovedLog));

    /// <summary>Журнал: изменение правил отменено.</summary>
    public static string FirewallRefusedLog => Loc.T(nameof(FirewallRefusedLog));

    /// <summary>Журнал: правилом не управляем — прогону не разрешено.</summary>
    public static string FirewallNoRightLog => Loc.T(nameof(FirewallNoRightLog));

    /// <summary>Страница телефона: вопросов нет.</summary>
    public static string PhonePageWaiting => Loc.T(nameof(PhonePageWaiting));

    /// <summary>Страница телефона: заголовок ожидающего вопроса.</summary>
    public static string PhonePageQuestionTitle => Loc.T(nameof(PhonePageQuestionTitle));

    /// <summary>Страница телефона: кнопка ответа.</summary>
    public static string PhonePageAnswerButton => Loc.T(nameof(PhonePageAnswerButton));

    /// <summary>
    /// Страница телефона: главная кнопка многошагового вопроса, пока есть неотвеченные (D11 §5.2,
    /// DEF-146). Когда отвечено всё, кнопка снова зовётся <see cref="PhonePageAnswerButton"/>.
    /// </summary>
    public static string PhonePageNextButton => Loc.T(nameof(PhonePageNextButton));

    /// <summary>Страница телефона: просьба ответить на каждый вопрос.</summary>
    public static string PhonePageChooseAll => Loc.T(nameof(PhonePageChooseAll));

    /// <summary>Страница телефона: ответ отправлен.</summary>
    public static string PhonePageAnswered => Loc.T(nameof(PhonePageAnswered));

    /// <summary>Страница телефона: ответ уже отправлен.</summary>
    public static string PhonePageAnsweredAgain => Loc.T(nameof(PhonePageAnsweredAgain));

    /// <summary>Страница телефона: вопрос уже не ждёт.</summary>
    public static string PhonePageTaken => Loc.T(nameof(PhonePageTaken));

    /// <summary>Страница телефона: ход агента отменён.</summary>
    public static string PhonePageCancelled => Loc.T(nameof(PhonePageCancelled));

    /// <summary>Страница телефона: кнопка отмены хода агента.</summary>
    public static string PhonePageCancelButton => Loc.T(nameof(PhonePageCancelButton));

    /// <summary>Страница телефона: предупреждение перед отменой хода.</summary>
    public static string PhonePageCancelWarning => Loc.T(nameof(PhonePageCancelWarning));

    /// <summary>Страница телефона: отменить не удалось.</summary>
    public static string PhonePageCancelFailedFormat => Loc.T(nameof(PhonePageCancelFailedFormat));

    /// <summary>Страница телефона: вопрос не разобран.</summary>
    public static string PhonePageUnreadable => Loc.T(nameof(PhonePageUnreadable));

    /// <summary>Страница телефона: вопроса сейчас нет.</summary>
    public static string PhonePageNoQuestion => Loc.T(nameof(PhonePageNoQuestion));

    /// <summary>Страница телефона: номер вопроса из общего числа.</summary>
    public static string PhonePageQuestionCountFormat => Loc.T(nameof(PhonePageQuestionCountFormat));


    /// <summary>Страница телефона: кнопка-ссылка «проверить» (работает и без скрипта).</summary>
    public static string PhonePageCheckButton => Loc.T(nameof(PhonePageCheckButton));


    /// <summary>Страница телефона: путь из беды — «повторить».</summary>
    public static string PhonePageRepeatButton => Loc.T(nameof(PhonePageRepeatButton));

    /// <summary>Страница телефона: подпись поля «свой ответ».</summary>
    public static string PhonePageOwnLabel => Loc.T(nameof(PhonePageOwnLabel));

    /// <summary>Страница телефона: короткая подсказка внутри поля «свой ответ».</summary>
    public static string PhonePageOwnPlaceholder => Loc.T(nameof(PhonePageOwnPlaceholder));

    /// <summary>Страница телефона: объяснение под полем «свой ответ».</summary>

    /// <summary>Страница телефона: ответ не отправлен.</summary>
    public static string PhonePageAnswerFailedFormat => Loc.T(nameof(PhonePageAnswerFailedFormat));

    /// <summary>Страница телефона: каким устройством человек вошёл ({0} — phone-N).</summary>
    public static string PhonePageDeviceFormat => Loc.T(nameof(PhonePageDeviceFormat));

    /// <summary>
    /// ЧЕСТНОЕ «телефон» — когда телефон себя не назвал (решение владельца 12.10.2026): имя разобрано
    /// из <c>User-Agent</c>, и незнакомая строка даёт пустоту, а не выдуманное имя. Внутренний
    /// `phone-N` человеку не показывается: он остался в записи панели и в cookie.
    /// </summary>
    public static string PhonePageDeviceFallback => Loc.T(nameof(PhonePageDeviceFallback));

    /// <summary>
    /// ЗАГОЛОВОК ЭКРАНА ОЖИДАНИЯ (решение владельца 12.10.2026). ⚠️ Отдельно от
    /// <see cref="PhonePageQuestionTitle"/>: «Агент ждёт ответа» — правда **только** там, где вопрос
    /// есть; у ожидания она была бы ложью, и человек ждал бы ответа на вопрос, которого нет.
    /// </summary>
    public static string PhonePageWaitingTitle => Loc.T(nameof(PhonePageWaitingTitle));

    /// <summary>Что делать, если ничего не происходит (четвёртый вопрос ожидания) — тихой строкой.</summary>
    public static string PhonePageWaitingNext => Loc.T(nameof(PhonePageWaitingNext));

    /// <summary>
    /// ЗАГОЛОВОК СОСТОЯНИЯ «СВЯЗИ С СЕРВЕРОМ DSH НЕТ» (решение владельца 13.10.2026, вариант «а»).
    ///
    /// ⚠️ Отдельно от <see cref="PhonePageWaitingTitle"/>, и это не украшение: ожидание ОБЕЩАЕТ,
    /// что вопрос придёт сам, а при отсутствии связи приходить ему неоткуда. Прежняя страница
    /// в этом положении говорила «панель на связи и ждёт вопроса от агента» — то есть обещала
    /// то, чего не будет.
    /// </summary>
    public static string PhonePageNoEngineTitle => Loc.T(nameof(PhonePageNoEngineTitle));

    /// <summary>Сама правда для телефона: связи с сервером DSH нет — вопрос показать нечем.</summary>
    public static string PhonePageNoEngine => Loc.T(nameof(PhonePageNoEngine));

    /// <summary>Что человеку делать: посмотреть на компьютер (сервер не поднят или не отвечает).</summary>
    public static string PhonePageNoEngineNext => Loc.T(nameof(PhonePageNoEngineNext));

    /// <summary>
    /// ТО ЖЕ САМОЕ В РАЗДЕЛЕ «ТЕЛЕФОН» на компьютере: связи с сервером DSH нет, вопросы агента
    /// на телефон не придут. Одна правда — и на телефоне, и на компьютере, но разными словами:
    /// на компьютере человек может это починить, с телефона — нет.
    /// </summary>
    public static string PhoneSectionNoEngine => Loc.T(nameof(PhoneSectionNoEngine));

    /// <summary>Заголовок беды: коротко «не получилось», причина — телом рядом (`Ш-31`).</summary>
    public static string PhonePageProblemTitle => Loc.T(nameof(PhonePageProblemTitle));

    /// <summary>Что дальше после отправленного ответа — «что мне теперь делать».</summary>
    public static string PhonePageAnsweredNext => Loc.T(nameof(PhonePageAnsweredNext));

    /// <summary>Что дальше, когда вопрос сняли не мной.</summary>
    public static string PhonePageTakenNext => Loc.T(nameof(PhonePageTakenNext));

    /// <summary>Что дальше, когда ход отменён.</summary>
    public static string PhonePageCancelledNext => Loc.T(nameof(PhonePageCancelledNext));

    // DEF-274 (остаток): PhoneTaskAccepted убран — ответ калитки больше не содержит слова
    // (веб его не показывает; машине достаточно accepted/state).

    /// <summary>Слова D2: задача создана и принята.</summary>
    public static string PhoneTaskNewAccepted => Loc.T(nameof(PhoneTaskNewAccepted));

    /// <summary>Отказ D1/D2: отправка уже идёт (защёлка).</summary>
    public static string PhoneTaskBusy => Loc.T(nameof(PhoneTaskBusy));

    /// <summary>Отказ D1/D2: пустой текст задачи.</summary>
    public static string PhoneTaskEmpty => Loc.T(nameof(PhoneTaskEmpty));

    /// <summary>Отказ D1/D2: текст длиннее {0} знаков.</summary>
    public static string PhoneTaskTooLongFormat => Loc.T(nameof(PhoneTaskTooLongFormat));

    /// <summary>Отказ D1/D2/D5: тело не разобрано.</summary>
    public static string PhoneTaskBadRequest => Loc.T(nameof(PhoneTaskBadRequest));

    /// <summary>Отказ D1–D5: адрес сессии не по форме.</summary>
    public static string PhoneTaskBadSession => Loc.T(nameof(PhoneTaskBadSession));

    /// <summary>Отказ D1/D2: сессии больше нет.</summary>
    public static string PhoneTaskSessionGone => Loc.T(nameof(PhoneTaskSessionGone));

    /// <summary>Отказ D1/D2: движок не принял задачу ({0} — причина словами).</summary>
    public static string PhoneTaskNotTakenFormat => Loc.T(nameof(PhoneTaskNotTakenFormat));

    /// <summary>Отказ D2: разговор не создался ({0} — причина словами).</summary>
    public static string PhoneTaskNewFailedFormat => Loc.T(nameof(PhoneTaskNewFailedFormat));

    /// <summary>Слова D3: ход остановлен, задачи в очереди остались.</summary>
    public static string PhoneStopDone => Loc.T(nameof(PhoneStopDone));

    /// <summary>Слова D3: останавливать нечего.</summary>
    public static string PhoneStopIdle => Loc.T(nameof(PhoneStopIdle));

    /// <summary>Отказ D3: остановить не удалось ({0} — причина словами).</summary>
    public static string PhoneStopFailedFormat => Loc.T(nameof(PhoneStopFailedFormat));

    /// <summary>Отказ D4: очередь не прочиталась.</summary>
    public static string PhoneQueueUnreadable => Loc.T(nameof(PhoneQueueUnreadable));

    /// <summary>D4: сессия не открыта — очередь неизвестна.</summary>
    public static string PhoneQueueNoLive => Loc.T(nameof(PhoneQueueNoLive));

    /// <summary>Отказ D4 (429): слишком частые обновления.</summary>
    public static string PhoneQueueBusy => Loc.T(nameof(PhoneQueueBusy));

    /// <summary>Слова D5: пункт убран.</summary>
    public static string PhoneQueueRemoved => Loc.T(nameof(PhoneQueueRemoved));

    /// <summary>Слова D5: пункта уже нет (это не ошибка).</summary>
    public static string PhoneQueueAlreadyGone => Loc.T(nameof(PhoneQueueAlreadyGone));

    /// <summary>Отказ D5: убрать не удалось ({0} — причина словами).</summary>
    public static string PhoneQueueRemoveFailedFormat => Loc.T(nameof(PhoneQueueRemoveFailedFormat));

    /// <summary>Отказ S3 (401): телефон не сопряжён (F-1: полная фраза, а не обрывок входа).</summary>
    public static string PhoneTaskUnauthorized => Loc.T(nameof(PhoneTaskUnauthorized));

    /// <summary>Отказ S3 (403): чужая дверь (F-1: полная фраза).</summary>
    public static string PhoneTaskForeignDoor => Loc.T(nameof(PhoneTaskForeignDoor));

    /// <summary>Отказ S3 (413): тело больше предела (F-1: без «КиБ» и без «запроса»).</summary>
    public static string PhoneTaskTooBig => Loc.T(nameof(PhoneTaskTooBig));

    /// <summary>Отказ S3 (405): действие не принято — обновить страницу (F-1: полная фраза).</summary>
    public static string PhoneTaskNotAccepted => Loc.T(nameof(PhoneTaskNotAccepted));

    /// <summary>Причина для {0}: сервер не ответил вовремя (F-2: без числа).</summary>
    public static string PhoneTaskReasonTimeout => Loc.T(nameof(PhoneTaskReasonTimeout));

    /// <summary>Причина для {0}: сервер отказал в приёме (F-2: без числа).</summary>
    public static string PhoneTaskReasonRefused => Loc.T(nameof(PhoneTaskReasonRefused));

    /// <summary>Причина для {0}: связи нет (F-2: без числа).</summary>
    public static string PhoneTaskReasonNoConnection => Loc.T(nameof(PhoneTaskReasonNoConnection));

    /// <summary>Журнал: действие с телефона «{0}», текста {1} знаков, ответ {2}, исход {3}.</summary>
    public static string PhoneTaskLogFormat => Loc.T(nameof(PhoneTaskLogFormat));

    /// <summary>Журнал: очередь прочитана — живых сессий {0}, пунктов {1}, отброшено {2}.</summary>
    public static string PhoneQueueReadLogFormat => Loc.T(nameof(PhoneQueueReadLogFormat));

    /// <summary>Журнал: текст в событии ленты урезан до потолка 64 КиБ — событий {0} (DEF-071).</summary>
    public static string PhoneLiveTrimmedLogFormat => Loc.T(nameof(PhoneLiveTrimmedLogFormat));

    /// <summary>Экран задачи: заголовок раздела.</summary>
    public static string PhoneWebTaskTitle => Loc.T(nameof(PhoneWebTaskTitle));

    /// <summary>Подпись поля задачи.</summary>
    public static string PhoneWebTaskLabel => Loc.T(nameof(PhoneWebTaskLabel));

    /// <summary>Что уходит с телефона: текст уйдёт на компьютер.</summary>
    public static string PhoneWebTaskHint => Loc.T(nameof(PhoneWebTaskHint));

    /// <summary>Счётчик поля задачи: {0} из 4000.</summary>
    public static string PhoneWebTaskCounterFormat => Loc.T(nameof(PhoneWebTaskCounterFormat));

    /// <summary>Кнопка отправки задачи.</summary>
    public static string PhoneWebTaskSend => Loc.T(nameof(PhoneWebTaskSend));

    /// <summary>Кнопка «Новая задача» в списке.</summary>
    public static string PhoneWebTaskNew => Loc.T(nameof(PhoneWebTaskNew));

    /// <summary>Что произойдёт: новый разговор, папку выбирают на компьютере.</summary>
    public static string PhoneWebTaskNewNote => Loc.T(nameof(PhoneWebTaskNewNote));

    /// <summary>Черновик восстановлен (без точки — стоит в ряду с кнопкой).</summary>
    public static string PhoneWebDraftRestored => Loc.T(nameof(PhoneWebDraftRestored));

    /// <summary>Кнопка «Убрать черновик».</summary>
    public static string PhoneWebDraftDiscard => Loc.T(nameof(PhoneWebDraftDiscard));

    /// <summary>Хранилище недоступно: черновик не сохранится, отправка работает.</summary>
    public static string PhoneWebDraftUnavailable => Loc.T(nameof(PhoneWebDraftUnavailable));

    /// <summary>Раздел «Очередь».</summary>
    public static string PhoneWebQueueTitle => Loc.T(nameof(PhoneWebQueueTitle));

    /// <summary>Очередь пуста.</summary>
    public static string PhoneWebQueueEmpty => Loc.T(nameof(PhoneWebQueueEmpty));

    /// <summary>Показаны первые {0} из {1}.</summary>
    public static string PhoneWebQueueMoreFormat => Loc.T(nameof(PhoneWebQueueMoreFormat));

    /// <summary>Кнопка «Убрать» у пункта.</summary>
    public static string PhoneWebQueueRemove => Loc.T(nameof(PhoneWebQueueRemove));

    /// <summary>Вопрос подтверждения: убрать задачу из очереди?</summary>
    public static string PhoneWebQueueRemoveAsk => Loc.T(nameof(PhoneWebQueueRemoveAsk));

    /// <summary>Цена ответа: задача не начнётся, вернуть нельзя.</summary>
    public static string PhoneWebQueueRemoveCost => Loc.T(nameof(PhoneWebQueueRemoveCost));

    /// <summary>Безопасный ответ подтверждения.</summary>
    public static string PhoneWebQueueKeep => Loc.T(nameof(PhoneWebQueueKeep));

    /// <summary>Необратимый ответ подтверждения.</summary>
    public static string PhoneWebQueueRemoveYes => Loc.T(nameof(PhoneWebQueueRemoveYes));

    /// <summary>Место пункта: ждёт следующего хода.</summary>
    public static string PhoneWebPlacementQueued => Loc.T(nameof(PhoneWebPlacementQueued));

    /// <summary>Место пункта: пойдёт в текущий ход.</summary>
    public static string PhoneWebPlacementSteering => Loc.T(nameof(PhoneWebPlacementSteering));

    /// <summary>Кнопка «Остановить».</summary>
    public static string PhoneWebStop => Loc.T(nameof(PhoneWebStop));

    // DEF-275: PhoneWebStopWarning убран — постоянной подсказки перед stop больше нет
    // (её слова владелец назвал избыточными; исход стопа — краткий тост, ключи PhoneStopDone/Idle).
    // ---- S3b: вложение (фото) и вклинивание в ход --------------------------------------
    //
    // Слова сняты с контракта t1 (§2.5, §7) и файла слов t2 (`..\_team\s3b\w1-slova.md`,
    // ключи 11–18). ВАЖНО ПРО МЕСТА: 15 экранных и ПЕРВЫЕ ТРИ отказа идут в пульт через
    // `PhoneWeb.Keys` (их печатает телефон ДО отправки); остальные пять отказа и журнальный
    // ключ печатает ТОЛЬКО калитка — они в `Keys` не идут, иначе паритет с `i18n.ts` потребовал бы
    // их и на телефоне.

    /// <summary>Отказ (400): картинка больше предела движка; {0} — ГОТОВАЯ строка размера.</summary>
    public static string PhoneTaskImageTooBigFormat => Loc.T(nameof(PhoneTaskImageTooBigFormat));

    /// <summary>Отказ (400): сигнатура не PNG/JPEG/WebP/GIF; СЮДА ЖЕ — байты не картинка (ред. 3, ключ №16).</summary>
    public static string PhoneTaskImageBadType => Loc.T(nameof(PhoneTaskImageBadType));

    /// <summary>Отказ (429): другое фото уже в полёте — один фото-запрос на всю калитку.</summary>
    public static string PhoneTaskImageBusy => Loc.T(nameof(PhoneTaskImageBusy));

    /// <summary>Отказ (413): тело больше СВОЕГО потолка двери с вложением.</summary>
    public static string PhoneTaskImageBodyTooBig => Loc.T(nameof(PhoneTaskImageBodyTooBig));

    /// <summary>Отказ (502): движок не принял картинку по прочим причинам (без машинной причины в лицо).</summary>
    public static string PhoneTaskImageNotAccepted => Loc.T(nameof(PhoneTaskImageNotAccepted));

    /// <summary>Отказ (400): режим не queue и не steer.</summary>
    public static string PhoneTaskBadMode => Loc.T(nameof(PhoneTaskBadMode));

    /// <summary>Отказ (502): выбранная на компьютере модель не умеет смотреть фото.</summary>
    public static string PhoneTaskModelNoImages => Loc.T(nameof(PhoneTaskModelNoImages));

    /// <summary>Журнал фото: текста {1}, фото {2} Б ({3}), режим {4}, ответ {5}, исход {6} — без значений.</summary>
    public static string PhoneTaskImageLogFormat => Loc.T(nameof(PhoneTaskImageLogFormat));

    /// <summary>Журнал: пределов фото движок не объявил, взят запасной набор (число байт) — ОДНА строка.</summary>
    public static string PhoneImageLimitsFallbackLogFormat => Loc.T(nameof(PhoneImageLimitsFallbackLogFormat));

    /// <summary>Имя органа вложения (только читалка: значок скрепки в листе ввода).</summary>
    public static string PhoneWebPhotoAttach => Loc.T(nameof(PhoneWebPhotoAttach));

    /// <summary>Имя крестика у фото в ленте и корзины в просмотре: «Убрать фото» (предмет в имени — WCAG 2.5.3).</summary>
    public static string PhoneWebPhotoRemove => Loc.T(nameof(PhoneWebPhotoRemove));
    /// <summary>Строка состояния полосы ввода: фото отправляется.</summary>
    public static string PhoneWebPhotoSending => Loc.T(nameof(PhoneWebPhotoSending));

    /// <summary>Имя стрелки вклинивания (только читалка; видимого слова нет — решение владельца 10.11.2026).</summary>
    public static string PhoneWebSteer => Loc.T(nameof(PhoneWebSteer));

    /// <summary>Описание стрелки для читалки: текущий ответ не прервётся, сообщение увидит следующий шаг.</summary>
    public static string PhoneWebSteerNote => Loc.T(nameof(PhoneWebSteerNote));

    /// <summary>Строка состояния: фото готовится (сжатие/перекодировка).</summary>
    public static string PhoneWebPhotoPreparing => Loc.T(nameof(PhoneWebPhotoPreparing));

    /// <summary>Фото на телефоне не прочиталось — выбрать другое.</summary>
    public static string PhoneWebPhotoUnreadable => Loc.T(nameof(PhoneWebPhotoUnreadable));

    // ---- S3b-UI: замороженный вид вложения и очереди (14.11.2026) ---------------------------
    //
    // Слова — из `..\_team\s3b-ui\w1-slova.md` (18 ключей ред. 1 + 2 ключа t15), таблица §2.1.
    //
    // ⚠️ ЧЕГО ЗДЕСЬ ПОКА НЕТ: часть имён ещё не в `PhoneWeb.Keys`, и это НАРОЧНО. Список слов пульта
    // сверяется с `src\web\src\i18n.ts` один-в-один (`PhoneWebTests`), а сборка веба лежит
    // в `src/DshPanel/WebAssets`: слово переезжает в `Keys` и в `i18n.ts` ОДНИМ изменением с
    // пересборкой `WebAssets` (t7 сделал это для просмотра и ленты: Close/Prev/Next/Counter/
    // UpTo/Limit), t8 — имя группы чата и два слова отказа двери чтения, t9 — всю очередь
    // («Следующее», действия, лист правки и t15). Список ждущих слов (`PhoneWeb.PendingS3bUi`)
    // опустел и снят: все имена S3b-UI теперь зовёт пульт. Семь мёртвых ключей S3b сняты t7
    // вместе с листом «Откуда фото» и отдельной строкой вложения (`w1-slova.md` §4.2).
    /// <summary>Очередь, пункт без текста: подпись рядом с миниатюрой 44 — «Фото».</summary>
    public static string PhoneWebQueuePhoto => Loc.T(nameof(PhoneWebQueuePhoto));

    /// <summary>Просмотр: имя крестика в шапке (чат и композер), только читалка.</summary>
    public static string PhoneWebPhotoClose => Loc.T(nameof(PhoneWebPhotoClose));

    /// <summary>Просмотр: имя стрелки «предыдущий кадр» серии, только читалка.</summary>
    public static string PhoneWebPhotoPrev => Loc.T(nameof(PhoneWebPhotoPrev));

    /// <summary>Просмотр: имя стрелки «следующий кадр» серии, только читалка.</summary>
    public static string PhoneWebPhotoNext => Loc.T(nameof(PhoneWebPhotoNext));

    /// <summary>Просмотр: счётчик серии «{0} из {1}»; при N = 1 не печатается (t4 §2).</summary>
    public static string PhoneWebPhotoCounterFormat => Loc.T(nameof(PhoneWebPhotoCounterFormat));

    /// <summary>Лента композера: ёмкость плитки-«+» — «до {0} фото» (не подсказка жеста, t4 §2).</summary>
    public static string PhoneWebPhotoUpToFormat => Loc.T(nameof(PhoneWebPhotoUpToFormat));

    /// <summary>Лента полна или система вернула больше пяти: «Добавлено {0} из {1} — больше не добавить.»</summary>
    public static string PhoneWebPhotoLimitFormat => Loc.T(nameof(PhoneWebPhotoLimitFormat));

    /// <summary>Имя группы в чате для читалки: «{0} фото» (на экране — 64 + «+N»).</summary>
    public static string PhoneWebPhotoGroupFormat => Loc.T(nameof(PhoneWebPhotoGroupFormat));

    /// <summary>Закреплённая строка внизу очереди: «Следующее» — пункт, который уйдёт первым.</summary>
    public static string PhoneWebQueueNext => Loc.T(nameof(PhoneWebQueueNext));

    /// <summary>Чип очереди (B 14.12 ~21:38, DEF-298): подпись «В очереди»; число — бейджем рядом.</summary>
    public static string PhoneWebQueueChip => Loc.T(nameof(PhoneWebQueueChip));

    /// <summary>Действие пункта очереди: карандаш — «Изменить» (только читалка).</summary>
    public static string PhoneWebQueueEdit => Loc.T(nameof(PhoneWebQueueEdit));

    /// <summary>Лист правки: подпись режима — «Правка пункта» (не второе имя действия, t4 §2).</summary>
    public static string PhoneWebQueueEditLabel => Loc.T(nameof(PhoneWebQueueEditLabel));

    /// <summary>Лист правки: главная кнопка — «Сохранить».</summary>
    public static string PhoneWebQueueSave => Loc.T(nameof(PhoneWebQueueSave));

    /// <summary>Лист правки: тихая кнопка слева — «Отмена» (явный отказ, второго вопроса нет).</summary>
    public static string PhoneWebQueueCancel => Loc.T(nameof(PhoneWebQueueCancel));

    // ── ВОЛНА 8 (6.1): swipe-строка архива + undo и меню строки (макет утверждён 15.12) ────────
    /// <summary>Видимая подпись кнопки за строкой (96 px) — «Архив».</summary>
    public static string PhoneWebArchiveAction => Loc.T(nameof(PhoneWebArchiveAction));

    /// <summary>Пункт меню строки — «В архив».</summary>
    public static string PhoneWebArchive => Loc.T(nameof(PhoneWebArchive));

    /// <summary>aria-label кнопки: «В архив: {0}» — имя строки обязательно (у кнопки есть подпись «Архив»).</summary>
    public static string PhoneWebArchiveLabelFormat => Loc.T(nameof(PhoneWebArchiveLabelFormat));

    /// <summary>Тост после архива — «Сессия в архиве».</summary>
    public static string PhoneWebArchived => Loc.T(nameof(PhoneWebArchived));

    /// <summary>Единственное действие undo-тоста — «Вернуть».</summary>
    public static string PhoneWebArchiveUndo => Loc.T(nameof(PhoneWebArchiveUndo));

    /// <summary>Отказ архива без слов калитки: «Архивировать не удалось: {0}. Попробуйте ещё раз.»</summary>
    public static string PhoneWebArchiveFailedFormat => Loc.T(nameof(PhoneWebArchiveFailedFormat));

    /// <summary>Отказ возврата без слов калитки: «Вернуть не удалось: {0}. Попробуйте ещё раз.»</summary>
    public static string PhoneWebUnarchiveFailedFormat => Loc.T(nameof(PhoneWebUnarchiveFailedFormat));

    /// <summary>Имя меню строки для читалки — «Действия с сессией».</summary>
    public static string PhoneWebSessionActions => Loc.T(nameof(PhoneWebSessionActions));

    /// <summary>
    /// Лист правки: успех. Печатает КАЛИТКА (t6), как `PhoneQueueRemoved`: экран показывает без пересказа.
    /// </summary>
    public static string PhoneQueueSaved => Loc.T(nameof(PhoneQueueSaved));

    /// <summary>Лист правки: отказ движка — «Сохранить не удалось: {0}. Попробуйте ещё раз.» (печатает калитка).</summary>
    public static string PhoneQueueEditFailedFormat => Loc.T(nameof(PhoneQueueEditFailedFormat));

    /// <summary>
    /// Успех правки фото-пункта (вариант B): старого пункта нет, новый в очереди — со своим временем
    /// и теми же фото. Печатает КАЛИТКА в строку исхода под очередью (t2 §2.1 №1).
    /// </summary>
    public static string PhoneQueueEditPhotoSaved => Loc.T(nameof(PhoneQueueEditPhotoSaved));

    /// <summary>
    /// Отказ пересоздать фото-пункт (вариант B): <c>{0}</c> — причина СЛОВАМИ, старый пункт на месте.
    /// Печатает калитка в слот листа правки, лист остаётся открытым (t2 §2.1 №2).
    /// </summary>
    public static string PhoneQueueEditPhotoFailedFormat => Loc.T(nameof(PhoneQueueEditPhotoFailedFormat));

    /// <summary>
    /// Фото пункта не прочиталось — правка не применилась, пункт прежний; слово без «сохранено»
    /// (t2 §2.1 №3).
    /// </summary>
    public static string PhoneQueueEditPhotoUnreadable => Loc.T(nameof(PhoneQueueEditPhotoUnreadable));

    /// <summary>
    /// Новый пункт встал, старый остался — очередь показывает оба, человеку сказано убрать старый
    /// (t2 §2.1 №4, честный частичный исход).
    /// </summary>
    public static string PhoneQueueEditPhotoTwoItems => Loc.T(nameof(PhoneQueueEditPhotoTwoItems));

    /// <summary>
    /// Дверь чтения вложения: <c>404</c> — «вложения нет, оно чужое или id поддельный» ОДНИМ словом
    /// (t4 §2.1: разные слова были бы оракулом для перебора). Окончательный ответ, путь один.
    /// </summary>
    public static string PhoneTaskAttachmentGone => Loc.T(nameof(PhoneTaskAttachmentGone));

    /// <summary>Дверь чтения вложения: <c>502</c> — «не открылось», временно, действие одно — повторить.</summary>
    public static string PhoneTaskAttachmentUnreadable => Loc.T(nameof(PhoneTaskAttachmentUnreadable));

    /// <summary>Лист правки: вопрос при НЕЯВНОМ закрытии с изменениями (t15) — «Выйти без сохранения?».</summary>
    public static string PhoneWebEditDiscardAsk => Loc.T(nameof(PhoneWebEditDiscardAsk));

    /// <summary>Лист правки: опасный ответ на вопрос о выходе (t15) — «Выйти»; рядом — «Отмена».</summary>
    public static string PhoneWebEditDiscardYes => Loc.T(nameof(PhoneWebEditDiscardYes));

    /// <summary>
    /// Журнал двери вложения: байты, тип, вид кадра, код ответа и исход — БЕЗ ЗНАЧЕНИЙ
    /// (ни id вложения, ни адреса сессии, ни имени файла; модель угроз §4).
    /// </summary>
    public static string PhoneAttachmentLogFormat => Loc.T(nameof(PhoneAttachmentLogFormat));

    // ---- S3b-UI: серия фото и действия очереди (t6) -----------------------------------------

    /// <summary>
    /// Отказ двери: фото в серии больше НАШЕГО предела (5) — числом, а не словом «много».
    /// Один ключ на два случая (6-е фото и массив в одиночном поле `image`): действие у человека одно.
    /// </summary>
    public static string PhoneTaskImageManyFormat => Loc.T(nameof(PhoneTaskImageManyFormat));

    /// <summary>
    /// Журнал: у скольких пунктов очереди НЕ ИЗВЕСТНО время (в движке его нет — замер t2 §4).
    /// Число, а не «не получилось»: не выдумывать время — правило, и оно видно счётом.
    /// </summary>
    public static string PhoneQueueTimeLogFormat => Loc.T(nameof(PhoneQueueTimeLogFormat));

    // ---- S6: группы и рабочие пространства (16.11.2026, слова — `_team\s6\t2-slova.md` §2) ----
    //
    // ⚠️ Здесь ВСЕ ключи S6, и экранные тоже: слова живут в одном месте (словари), а свойства —
    // по одному на ключ. Иначе `--lang-selftest` объявил бы запись без члена `PanelStrings`
    // «лишней» — и был бы прав: список слов без своего места в коде — это забытая строка.

    /// <summary>Заголовок псевдогруппы: сессии, которые ни в одном пространстве («Без группы»).</summary>
    public static string PhoneWebGroupUngrouped => Loc.T(nameof(PhoneWebGroupUngrouped));

    /// <summary>Сводка группы: хоть одна сессия ждёт ответа (вопрос сильнее работы — тот же порядок, что у строки).</summary>
    public static string PhoneWebGroupStateWaiting => Loc.T(nameof(PhoneWebGroupStateWaiting));

    /// <summary>Сводка группы: хоть одна сессия работает.</summary>
    public static string PhoneWebGroupStateRunning => Loc.T(nameof(PhoneWebGroupStateRunning));

    /// <summary>Сводка группы: все закончили (зелёная галочка).</summary>
    public static string PhoneWebGroupStateDone => Loc.T(nameof(PhoneWebGroupStateDone));

    /// <summary>Скрытая фраза к сумме очереди группы (вариант «только знак» читается и без зрения).</summary>
    public static string PhoneWebGroupQueuedHiddenFormat => Loc.T(nameof(PhoneWebGroupQueuedHiddenFormat));

    /// <summary>Заголовок шторки выбора пространства при создании.</summary>
    public static string PhoneWebWorkspacesTitle => Loc.T(nameof(PhoneWebWorkspacesTitle));

    /// <summary>Пустое состояние той же шторки: пространств нет.</summary>
    public static string PhoneWebWorkspacesEmptyTitle => Loc.T(nameof(PhoneWebWorkspacesEmptyTitle));

    /// <summary>Пояснение под пустым состоянием: где создать пространство.</summary>
    public static string PhoneWebWorkspacesEmpty => Loc.T(nameof(PhoneWebWorkspacesEmpty));

    /// <summary>Пункт шторки «⋮» у пространства.</summary>
    public static string PhoneWebRename => Loc.T(nameof(PhoneWebRename));

    /// <summary>Имя карандаша в шапке сессии и заголовок её шторки.</summary>
    public static string PhoneWebRenameSession => Loc.T(nameof(PhoneWebRenameSession));

    /// <summary>Заголовок шторки переименования пространства.</summary>
    public static string PhoneWebRenameWorkspace => Loc.T(nameof(PhoneWebRenameWorkspace));

    /// <summary>Подпись поля имени в обеих шторках.</summary>
    public static string PhoneWebRenameLabel => Loc.T(nameof(PhoneWebRenameLabel));

    /// <summary>Подсказка предела — числом из кода (!): слова числа не держат.</summary>
    public static string PhoneWebRenameLimitHintFormat => Loc.T(nameof(PhoneWebRenameLimitHintFormat));

    /// <summary>Счётчик знаков: только подстановки и разделитель, слов нет.</summary>
    public static string PhoneWebRenameCounterFormat => Loc.T(nameof(PhoneWebRenameCounterFormat));

    /// <summary>Главная кнопка шторки (справа).</summary>
    public static string PhoneWebRenameSave => Loc.T(nameof(PhoneWebRenameSave));

    /// <summary>Тихая кнопка шторки (слева).</summary>
    public static string PhoneWebRenameCancel => Loc.T(nameof(PhoneWebRenameCancel));

    /// <summary>Движок укоротил имя сам: показать ПРИНЯТОЕ и сказать об этом.</summary>
    public static string PhoneWebRenameCutFormat => Loc.T(nameof(PhoneWebRenameCutFormat));

    /// <summary>Имя органа «⋮» у заголовка группы.</summary>
    public static string PhoneWebWorkspaceActionsFormat => Loc.T(nameof(PhoneWebWorkspaceActionsFormat));

    /// <summary>Подпись строки выбора пространства над полем «Что сделать».</summary>
    public static string PhoneWebTaskSpaceLabel => Loc.T(nameof(PhoneWebTaskSpaceLabel));

    /// <summary>Тихая пометка «по умолчанию» у первого в реестре пространства (слово t15, кадр r2b).</summary>
    public static string PhoneWebWorkspaceDefault => Loc.T(nameof(PhoneWebWorkspaceDefault));

    /// <summary>
    /// Пункт «Новое пространство…» — СЛОВО БЕЗ ПОТРЕБИТЕЛЯ В S6: дверь `workspace/create` отложена
    /// (правка капитана по отчёту t4, P-4). Слово живёт в словаре нарочно: его вернёт S6b — и его
    /// одно имя, а не новое слово, которое назовёт ту же вещь иначе.
    /// </summary>
    public static string PhoneWebWorkspaceNew => Loc.T(nameof(PhoneWebWorkspaceNew));

    /// <summary>Значение строки композера до выбора И отказ двери создания `400` — одно слово.</summary>
    public static string PhoneTaskWorkspaceRequired => Loc.T(nameof(PhoneTaskWorkspaceRequired));

    /// <summary>Отказ создания `409`: пространство исчезло, пока человек выбирал.</summary>
    public static string PhoneTaskWorkspaceGone => Loc.T(nameof(PhoneTaskWorkspaceGone));

    /// <summary>
    /// Отказ создания `502` при `session/workspace-attach-failed`: говорит «СЕССИЯ СОЗДАНА, но в
    /// пространство не попала» — а не «не удалось»: иначе человек создал бы второй разговор.
    /// </summary>
    public static string PhoneTaskAttachFailed => Loc.T(nameof(PhoneTaskAttachFailed));

    /// <summary>Отказ переименования `400`: имя пустое после нормализации.</summary>
    public static string PhoneRenameEmpty => Loc.T(nameof(PhoneRenameEmpty));

    /// <summary>Отказ переименования `400`: имя длиннее предела — числом, а не «слишком длинно».</summary>
    public static string PhoneRenameTooLongFormat => Loc.T(nameof(PhoneRenameTooLongFormat));

    /// <summary>Отказ переименования пространства `409`: имя занято другой записью реестра.</summary>
    public static string PhoneRenameTaken => Loc.T(nameof(PhoneRenameTaken));

    /// <summary>Отказ переименования `404`: сессии больше нет.</summary>
    public static string PhoneRenameSessionGone => Loc.T(nameof(PhoneRenameSessionGone));

    /// <summary>Отказ переименования `404`: пространства больше нет.</summary>
    public static string PhoneRenameWorkspaceGone => Loc.T(nameof(PhoneRenameWorkspaceGone));

    /// <summary>Отказ переименования `429`: второе действие того же устройства в полёте.</summary>
    public static string PhoneRenameBusy => Loc.T(nameof(PhoneRenameBusy));

    /// <summary>Отказ переименования `502`: причина — из существующих `PhoneTaskReason*`.</summary>
    public static string PhoneRenameFailedFormat => Loc.T(nameof(PhoneRenameFailedFormat));

    /// <summary>Отказ переименования `403`: подчинённую сессию с телефона не переименовать.</summary>
    public static string PhoneRenameSubagent => Loc.T(nameof(PhoneRenameSubagent));

    /// <summary>
    /// Журнал переименования: КТО (сессия/пространство), ДЛИНА имени, ответ движка и исход.
    /// Ни имени, ни адреса — журнал читают люди, а имя — данные владельца.
    /// </summary>
    public static string PhoneRenameLogFormat => Loc.T(nameof(PhoneRenameLogFormat));

    // ── ВОЛНА 8 (6.1): АРХИВ СЕССИИ И ВОЗВРАТ ИЗ НЕГО ────────────────────────────────────────
    // Слова дверей `/api/phone/session/archive|unarchive`. Телефону — слова, код движка — только в журнал.
    /// <summary>Отказ архива `409`: сессия ещё работает — её ход не останавливается молча.</summary>
    public static string PhoneArchiveActive => Loc.T(nameof(PhoneArchiveActive));

    /// <summary>Отказ `429`: архив/возврат того же устройства уже в полёте.</summary>
    public static string PhoneArchiveBusy => Loc.T(nameof(PhoneArchiveBusy));

    /// <summary>Отказ архива `502`: причина — из существующих `PhoneTaskReason*`.</summary>
    public static string PhoneArchiveFailedFormat => Loc.T(nameof(PhoneArchiveFailedFormat));

    /// <summary>Отказ архива `404`: сессии больше нет на компьютере.</summary>
    public static string PhoneArchiveSessionGone => Loc.T(nameof(PhoneArchiveSessionGone));

    /// <summary>Отказ возврата `502`: причина — из существующих `PhoneTaskReason*`.</summary>
    public static string PhoneUnarchiveFailedFormat => Loc.T(nameof(PhoneUnarchiveFailedFormat));

    /// <summary>Отказ возврата `404`: сессии больше нет на компьютере.</summary>
    public static string PhoneUnarchiveSessionGone => Loc.T(nameof(PhoneUnarchiveSessionGone));

    /// <summary>Журнал архива: действие (archive/unarchive), ответ движка и исход — БЕЗ id и названия.</summary>
    public static string PhoneArchiveLogFormat => Loc.T(nameof(PhoneArchiveLogFormat));

    /// <summary>Журнал группировки: сколько пространств и сколько адресов членства — ЧИСЛАМИ.</summary>
    public static string PhoneSessionsGroupsLogFormat => Loc.T(nameof(PhoneSessionsGroupsLogFormat));

    /// <summary>
    /// Отказ D2, когда РАЗГОВОР УЖЕ СОЗДАН, а задача не принята (t12, K4): говорит это прямо, а не
    /// «не удалось» — иначе человек создал бы второй разговор. Обещания «уйдёт в эту же сессию»
    /// в словах НЕТ: карта `requestId` живёт 10 мин/64 записи, и позже такое обещание было бы ложью.
    /// </summary>
    public static string PhoneTaskNewNotTakenFormat => Loc.T(nameof(PhoneTaskNewNotTakenFormat));

    // --- DEF-202: копирование текста на телефоне (слово владельца 17–18.11.2026) -------------
    //
    // У блока кода в ленте агента появился значок-орган БЕЗ подписи — названное отступление №40
    // (`_design-library\90-our-deviations.md`): видимого текста у него нет вовсе, и потому оба
    // слова несут то, что раньше несла подпись, — имя органа для читалки и факт копирования.
    // Одна вещь — одно имя: ту же пару слов зовёт и e2e, и живой экран, второго набора не заводим.

    /// <summary>Доступное имя значка копирования у блока кода: глагол действия, как у прочих органов.</summary>
    public static string PhoneWebCopyLabel => Loc.T(nameof(PhoneWebCopyLabel));

    /// <summary>
    /// Объявление для читалки после копирования (`role="status"`, видимого текста нет): факт
    /// в прошедшем времени, без «в буфер обмена» — куда легла копия, человеку знать не нужно.
    /// </summary>
    public static string PhoneWebCopied => Loc.T(nameof(PhoneWebCopied));

    /// <summary>Волна 8 (трек B): действие контекст-меню «Копировать текст» (длинное нажатие).</summary>
    public static string PhoneWebCopyText => Loc.T(nameof(PhoneWebCopyText));

    /// <summary>Волна 8 (трек B): тост отказа буфера обмена после действия «Копировать текст».</summary>
    public static string PhoneWebCopyFailed => Loc.T(nameof(PhoneWebCopyFailed));

    /// <summary>Волна 8 (трек B): имя контекст-меню сообщения (читалка).</summary>
    public static string PhoneWebMessageActions => Loc.T(nameof(PhoneWebMessageActions));

    /// <summary>Волна 8 (трек B): имя контекст-меню задачи в очереди (читалка).</summary>
    public static string PhoneWebTaskActions => Loc.T(nameof(PhoneWebTaskActions));

    // ---- Волна 2: редизайн ядра (связь с ПК, день, срок вопроса) ---------------------------------

    /// <summary>Имя листа «Связь с ПК» и подпись значка в шапке.</summary>
    public static string PhoneWebConnectionTitle => Loc.T(nameof(PhoneWebConnectionTitle));

    /// <summary>Состояние связи для читалки — значок без видимой подписи (`aria-label`).</summary>
    public static string PhoneWebConnectionOn => Loc.T(nameof(PhoneWebConnectionOn));

    /// <summary>Что означает эта связь, словами в листе.</summary>
    public static string PhoneWebConnectionBody => Loc.T(nameof(PhoneWebConnectionBody));

    // ---- DEF-309 (волна 7): живой значок связи — текст по состоянию (макет `icon-states.html`) ----

    /// <summary>ONLINE: заголовок состояния и доступное имя значка.</summary>
    public static string PhoneWebConnOnlineTitle => Loc.T(nameof(PhoneWebConnOnlineTitle));

    public static string PhoneWebConnOnlineBody => Loc.T(nameof(PhoneWebConnOnlineBody));

    /// <summary>PANEL_LOST: сеть есть, панель недоступна.</summary>
    public static string PhoneWebConnLostTitle => Loc.T(nameof(PhoneWebConnLostTitle));

    public static string PhoneWebConnLostBody => Loc.T(nameof(PhoneWebConnLostBody));

    /// <summary>OFFLINE: сети нет.</summary>
    public static string PhoneWebConnOfflineTitle => Loc.T(nameof(PhoneWebConnOfflineTitle));

    public static string PhoneWebConnOfflineBody => Loc.T(nameof(PhoneWebConnOfflineBody));

    /// <summary>PROBING: проба идёт, состояние ещё не определено.</summary>
    public static string PhoneWebConnProbingTitle => Loc.T(nameof(PhoneWebConnProbingTitle));

    public static string PhoneWebConnProbingBody => Loc.T(nameof(PhoneWebConnProbingBody));

    public static string PhoneWebConnLastReply => Loc.T(nameof(PhoneWebConnLastReply));

    public static string PhoneWebConnJustNow => Loc.T(nameof(PhoneWebConnJustNow));

    public static string PhoneWebConnLastConnected => Loc.T(nameof(PhoneWebConnLastConnected));

    // ---- DEF-309 (часть 2): офлайн-очередь — предложение сверки (вердикт владельца №1) ----

    public static string PhoneWebOfflineQueueCountFormat => Loc.T(nameof(PhoneWebOfflineQueueCountFormat));

    public static string PhoneWebOfflineQueueSend => Loc.T(nameof(PhoneWebOfflineQueueSend));

    public static string PhoneWebOfflineQueueView => Loc.T(nameof(PhoneWebOfflineQueueView));

    public static string PhoneWebOfflineQueueDismiss => Loc.T(nameof(PhoneWebOfflineQueueDismiss));

    public static string PhoneWebClose => Loc.T(nameof(PhoneWebClose));

    public static string PhoneWebDayToday => Loc.T(nameof(PhoneWebDayToday));

    public static string PhoneWebDayYesterday => Loc.T(nameof(PhoneWebDayYesterday));

    /// <summary>«ждёт ещё {0} мин» — срок в свёрнутой карточке вопроса.</summary>
    public static string PhoneWebQuestionWaitFormat => Loc.T(nameof(PhoneWebQuestionWaitFormat));
    // ---- BAD-DAY A: падение сервера DSH, здоровье, журналы (t5) ----------------------

    public static string SrvEngineBrokenFormat => Loc.T(nameof(SrvEngineBrokenFormat));
    public static string SrvEngineBrokenNote => Loc.T(nameof(SrvEngineBrokenNote));

    /// <summary>
    /// ПРОВЕРЕННОГО ДЕРЕВА ПО ЭТОМУ ПУТИ НЕТ (F-605, решение владельца k6=B). Это НЕ «сервер
    /// повреждён»: каталог занят другой установкой, и работающий движок из неё — не приговор.
    /// </summary>
    public static string SrvEngineTreeAbsentFormat => Loc.T(nameof(SrvEngineTreeAbsentFormat));

    // ⏹ СТРОК КАРТОЧКИ «ОКНО КОПИЙ» ЗДЕСЬ БОЛЬШЕ НЕТ (t17, круг 11, слово владельца 29.11.2026:
    // «выглядит очень нелепо как отдельный пункт в настройках»; вариант А — `02-settings-copies.html`):
    // вместе с карточкой ушли `SettingsCopiesWindowTitle`, `SettingsCopiesRowLabel`,
    // `SettingsCopiesRowNote`, `SettingsOpenCopiesButton`, `TipOpenCopiesButton` — ни одно из этих
    // слов больше не показывается (вход в окно копий один: кнопка «Резервное копирование…»
    // в главном окне). Мёртвые строки не держим: их ищет `SourceStringsTests`.
    public static string SrvEngineBrokenLogFormat => Loc.T(nameof(SrvEngineBrokenLogFormat));
    public static string SrvEngineUncheckableNote => Loc.T(nameof(SrvEngineUncheckableNote));
    public static string SrvEngineForeignFormat => Loc.T(nameof(SrvEngineForeignFormat));
    public static string SrvEngineForeignNote => Loc.T(nameof(SrvEngineForeignNote));
    public static string SrvEngineForeignLogFormat => Loc.T(nameof(SrvEngineForeignLogFormat));
    public static string SrvEngineCrashFormat => Loc.T(nameof(SrvEngineCrashFormat));
    public static string SrvEngineCrashNoCode => Loc.T(nameof(SrvEngineCrashNoCode));
    public static string SrvEngineCrashCodeUnknown => Loc.T(nameof(SrvEngineCrashCodeUnknown));

    /// <summary>Короткая причина падения для плитки «Адрес» (t78): только код, без хвоста.</summary>
    public static string SrvEngineCrashShortFormat => Loc.T(nameof(SrvEngineCrashShortFormat));

    public static string SrvEngineCrashShortNoCode => Loc.T(nameof(SrvEngineCrashShortNoCode));

    public static string SrvEngineCrashShortCodeUnknown => Loc.T(nameof(SrvEngineCrashShortCodeUnknown));
    public static string SrvEngineCrashTailFormat => Loc.T(nameof(SrvEngineCrashTailFormat));
    public static string SrvEngineAuthRefusedFormat => Loc.T(nameof(SrvEngineAuthRefusedFormat));
    public static string SrvEngineCrashSilent => Loc.T(nameof(SrvEngineCrashSilent));
    public static string SrvEngineLogUnwrittenFormat => Loc.T(nameof(SrvEngineLogUnwrittenFormat));
    public static string SrvEngineLogEmptyFormat => Loc.T(nameof(SrvEngineLogEmptyFormat));
    public static string SrvEngineCrashWhereNote => Loc.T(nameof(SrvEngineCrashWhereNote));
    public static string PanelLogWriteFailedFormat => Loc.T(nameof(PanelLogWriteFailedFormat));
    public static string EngineUpdateUnhealthyNote => Loc.T(nameof(EngineUpdateUnhealthyNote));
    public static string SrvEngineRepairButton => Loc.T(nameof(SrvEngineRepairButton));

    /// <summary>
    /// КОРОТКАЯ КРАСНАЯ ПОМЕТКА «повреждён» для строки «СЕРВЕР DSH» (t45, камера
    /// `t39-fix-broken.png`). Готовая <see cref="SrvEngineBrokenFormat"/> — это ИНСТРУКЦИЯ
    /// («…Нажмите „Переустановить“…»), и в крупной строке окна она была бы абзацем; здесь —
    /// одно слово рядом с красным шариком, как требует слово владельца R5–R6.
    /// </summary>
    public static string SrvEngineBrokenMark => Loc.T(nameof(SrvEngineBrokenMark));

    public static string TipSrvEngineRepairButton => Loc.T(nameof(TipSrvEngineRepairButton));

    /// <summary>
    /// ПОДСКАЗКА СТРОКИ «ПЕРЕУСТАНОВИТЬ» (t17, макет `17-settings-server-repair.html`): чем кончится
    /// починка. Слова макета — свои (длиннее подсказки кнопки): строка объясняет последствия,
    /// а подсказка кнопки говорит, что она делает.
    /// </summary>
    public static string SettingsServerRepairNote => Loc.T(nameof(SettingsServerRepairNote));
    public static string SrvEngineRepairDoneFormat => Loc.T(nameof(SrvEngineRepairDoneFormat));

    // ---- BAD-DAY B: копия после поломки, отказ наката, живой подъём, .part (t6) ----
    public static string BackupFeatureBroken => Loc.T(nameof(BackupFeatureBroken));
    public static string BackupFeatureForeign => Loc.T(nameof(BackupFeatureForeign));
    public static string BackupFeatureLive => Loc.T(nameof(BackupFeatureLive));
    public static string BackupTakenAfterBreakFormat => Loc.T(nameof(BackupTakenAfterBreakFormat));
    public static string BackupHealthMissingFormat => Loc.T(nameof(BackupHealthMissingFormat));
    public static string BackupHealthForeign => Loc.T(nameof(BackupHealthForeign));
    public static string BackupNotRescueNote => Loc.T(nameof(BackupNotRescueNote));
    public static string BackupForeignEngineNote => Loc.T(nameof(BackupForeignEngineNote));
    public static string RestoreEngineBrokenRefusalFormat => Loc.T(nameof(RestoreEngineBrokenRefusalFormat));
    public static string RestoreEngineBrokenNote => Loc.T(nameof(RestoreEngineBrokenNote));
    public static string RestoreArchiveTruncated => Loc.T(nameof(RestoreArchiveTruncated));
    public static string RestoreVersionInstallButton => Loc.T(nameof(RestoreVersionInstallButton));
    public static string RestoreVersionInstallNote => Loc.T(nameof(RestoreVersionInstallNote));
    public static string BackupNoSpaceFormat => Loc.T(nameof(BackupNoSpaceFormat));
    public static string RestoreNoSpaceFormat => Loc.T(nameof(RestoreNoSpaceFormat));
    public static string BackupScopeFreeFormat => Loc.T(nameof(BackupScopeFreeFormat));
    public static string BackupOrphanPartFormat => Loc.T(nameof(BackupOrphanPartFormat));
    public static string BackupOrphanPartRemoveButton => Loc.T(nameof(BackupOrphanPartRemoveButton));
    public static string BackupOrphanPartRemovedFormat => Loc.T(nameof(BackupOrphanPartRemovedFormat));
    public static string BackupOrphanPartRemoveFailedFormat => Loc.T(nameof(BackupOrphanPartRemoveFailedFormat));
    public static string RestoreStopTitle => Loc.T(nameof(RestoreStopTitle));
    public static string RestoreStopQuestionFormat => Loc.T(nameof(RestoreStopQuestionFormat));
    public static string RestoreStopYes => Loc.T(nameof(RestoreStopYes));
    public static string RestoreStopNo => Loc.T(nameof(RestoreStopNo));
    public static string TipRestoreStopCancelButton => Loc.T(nameof(TipRestoreStopCancelButton));
    public static string TipRestoreStopLiveButton => Loc.T(nameof(TipRestoreStopLiveButton));
    public static string TipRestoreStopStopButton => Loc.T(nameof(TipRestoreStopStopButton));
    public static string RestoreDoneServerUpFormat => Loc.T(nameof(RestoreDoneServerUpFormat));
    public static string RestoreDoneServerDownFormat => Loc.T(nameof(RestoreDoneServerDownFormat));
    public static string RestoreDoneServerDownNote => Loc.T(nameof(RestoreDoneServerDownNote));
    public static string RestoreDoneUnverifiedNote => Loc.T(nameof(RestoreDoneUnverifiedNote));
    public static string BackupDoneCheckedFormat => Loc.T(nameof(BackupDoneCheckedFormat));
    public static string BackupDoneUncheckedFormat => Loc.T(nameof(BackupDoneUncheckedFormat));
    public static string BackupDoneUncheckedNote => Loc.T(nameof(BackupDoneUncheckedNote));
    public static string BackupDoneCompositionFormat => Loc.T(nameof(BackupDoneCompositionFormat));
    public static string RestoreStopFailedFormat => Loc.T(nameof(RestoreStopFailedFormat));

    // ---- BAD-DAY A repair 2: журнал сервера (t16) ----------------------------------
    public static string SrvEngineLogStartedFormat => Loc.T(nameof(SrvEngineLogStartedFormat));
    public static string SrvEngineHostNoPidNote => Loc.T(nameof(SrvEngineHostNoPidNote));
    public static string SrvEngineLogUnavailableNote => Loc.T(nameof(SrvEngineLogUnavailableNote));
    public static string SrvEngineLogWriteFailedFormat => Loc.T(nameof(SrvEngineLogWriteFailedFormat));
    public static string SrvEngineLogOtherRunNote => Loc.T(nameof(SrvEngineLogOtherRunNote));
    public static string SrvEngineLogNoStateNote => Loc.T(nameof(SrvEngineLogNoStateNote));

    /// <summary>
    /// ПОЧЕМУ ДВЕРЬ ЖУРНАЛА НЕДОСТУПНА: файла этого запуска нет (t86; макет `main-empty`).
    /// Второй ответ — <see cref="SrvEngineLogNoStateNote"/>: нет вовсе каталога состояния.
    /// </summary>
    public static string SrvEngineLogMissingNote => Loc.T(nameof(SrvEngineLogMissingNote));

    /// <summary>
    /// ДОСТУПНОЕ ИМЯ НЕДОСТУПНОЙ ДВЕРИ ЖУРНАЛА: «Открыть журнал: {0}» (макет, `aria-label`).
    /// Имя называет и действие, и причину: серая кнопка без объяснения — дефект.
    /// </summary>
    public static string AriaSrvEngineOpenLogMissingFormat => Loc.T(nameof(AriaSrvEngineOpenLogMissingFormat));
    public static string SrvEngineLogSizeFormat => Loc.T(nameof(SrvEngineLogSizeFormat));
    public static string SrvEngineOpenLogButton => Loc.T(nameof(SrvEngineOpenLogButton));

    // ---- BAD-DAY C: окно «Резервное копирование» — две вкладки (t7) ----------------
    //
    // Слова взяты из `words-c.md` (t4) ДОСЛОВНО: там же у каждой строки названо место в окне
    // и причина, а расхождение с `words-a.md` сверено машинно. Имена — по тому, ЧТО это за
    // строка: `*Tab` — подпись вкладки, `*Heading` — заголовок в теле, `*Note`/`Tip*` —
    // пояснение (с точкой), `*Format` — есть подстановки.
    //
    // ⚠️ Двух строк из заказа здесь НЕТ, и это названо, а не забыто:
    //   * `BackupMarkVerified` / `BackupMarkUnverified` — в описи копии нет поля «проверялась ли»
    //     (`Verified` живёт только в отчёте в момент снятия), и пометка сказала бы неправду;
    //   * `BackupFileBusyFormat` — домен не отличает «файл занят» от прочей ошибки чтения, а имя
    //     занятого файла из отказа не приходит.

    /// <summary>Подпись вкладки «Копии» — слово владельца 19.11.2026 («две вкладки»).</summary>
    public static string BackupTabCopies => Loc.T(nameof(BackupTabCopies));

    /// <summary>Подпись вкладки «Восстановление»: «накат» в интерфейсе запрещён.</summary>
    public static string BackupTabRestore => Loc.T(nameof(BackupTabRestore));

    /// <summary>Заголовок в теле вкладки «Восстановление» — говорит дело, а не имя вкладки.</summary>
    public static string RestorePageHeading => Loc.T(nameof(RestorePageHeading));

    /// <summary>Свободное место прочитать не удалось — это не «места нет» (нужно карточке состава).</summary>
    public static string BackupReadyPlaceUnknown => Loc.T(nameof(BackupReadyPlaceUnknown));
    /// <summary>Карточка создания: что именно попадёт в копию — до нажатия.</summary>
    public static string BackupWillContainFormat => Loc.T(nameof(BackupWillContainFormat));

    /// <summary>Состав копии словами: данные.</summary>
    public static string BackupInsideData => Loc.T(nameof(BackupInsideData));

    /// <summary>Состав копии словами: сервер DSH такой-то версии.</summary>
    public static string BackupInsideServerFormat => Loc.T(nameof(BackupInsideServerFormat));

    /// <summary>Состав копии словами: сервера DSH в копии нет.</summary>
    public static string BackupInsideNoServer => Loc.T(nameof(BackupInsideNoServer));

    /// <summary>Состав копии словами: приватные ключи в копии есть.</summary>
    public static string BackupInsideKeysYes => Loc.T(nameof(BackupInsideKeysYes));

    /// <summary>Состав копии словами: приватных ключей в копии нет.</summary>
    public static string BackupInsideKeysNo => Loc.T(nameof(BackupInsideKeysNo));

    /// <summary>Заголовок колонки «Что внутри» — заменил «Тип» (S05).</summary>
    public static string BackupTableInside => Loc.T(nameof(BackupTableInside));

    /// <summary>Пометка строки: в копии лежат приватные ключи (S12).</summary>
    public static string BackupFeaturePrivateKeys => Loc.T(nameof(BackupFeaturePrivateKeys));

    /// <summary>Почему «полная/тонкая» не в списке: объяснение под таблицей копий.</summary>
    public static string BackupKindExplanation => Loc.T(nameof(BackupKindExplanation));

    /// <summary>Подпись поля выбора копии на вкладке восстановления.</summary>
    public static string BackupPickCopyLabel => Loc.T(nameof(BackupPickCopyLabel));

    public static string BackupChooseCopyButton => Loc.T(nameof(BackupChooseCopyButton));

    /// <summary>Подсказка у поля выбора копии: другую можно выбрать здесь же.</summary>
    public static string BackupPickCopyHint => Loc.T(nameof(BackupPickCopyHint));

    /// <summary>Заголовок карточки итога восстановления: итог стоит там, где сделано.</summary>
    public static string RestoreResultHeading => Loc.T(nameof(RestoreResultHeading));

    /// <summary>Путь назад после наката: предохранительная копия и где она останется.</summary>
    public static string RestoreGuardCopyNoteFormat => Loc.T(nameof(RestoreGuardCopyNoteFormat));

    /// <summary>Вкладка восстановления при пустой папке: возвращать нечего и что делать.</summary>
    public static string RestoreNoCopiesNote => Loc.T(nameof(RestoreNoCopiesNote));

    /// <summary>Почему кнопка «Восстановить» выключена при пустой папке копий.</summary>
    public static string TipRestoreRunNoCopies => Loc.T(nameof(TipRestoreRunNoCopies));

    /// <summary>Строка отказа «сначала ремонт»: сверка состава — числами, а не «что-то не так».</summary>
    public static string BackupCompositionCheckFormat => Loc.T(nameof(BackupCompositionCheckFormat));

    // ---- C2-a: «Подробности» строк, двери копий и ход восстановления (t44) ----
    // Ключи words-c2.md (64) плюс три слова, которых там нет: ход наката и занятость ремонта.
    public static string DetailsHeading => Loc.T(nameof(DetailsHeading));
    public static string DetailsExpand => Loc.T(nameof(DetailsExpand));
    public static string DetailsCollapse => Loc.T(nameof(DetailsCollapse));
    public static string TipDetailsExpand => Loc.T(nameof(TipDetailsExpand));
    public static string TipDetailsCollapse => Loc.T(nameof(TipDetailsCollapse));
    public static string DetailsVersionLabel => Loc.T(nameof(DetailsVersionLabel));
    public static string DetailsPathLabel => Loc.T(nameof(DetailsPathLabel));
    public static string DetailsLockLabel => Loc.T(nameof(DetailsLockLabel));
    public static string DetailsLockLiveFormat => Loc.T(nameof(DetailsLockLiveFormat));
    public static string DetailsLockFree => Loc.T(nameof(DetailsLockFree));
    public static string DetailsLockStale => Loc.T(nameof(DetailsLockStale));
    public static string DetailsHealthLabel => Loc.T(nameof(DetailsHealthLabel));
    public static string DetailsHealthCheckedFormat => Loc.T(nameof(DetailsHealthCheckedFormat));
    public static string DetailsHealthProblemFormat => Loc.T(nameof(DetailsHealthProblemFormat));
    public static string DetailsHealthUnchecked => Loc.T(nameof(DetailsHealthUnchecked));
    public static string DetailsAnswersYes => Loc.T(nameof(DetailsAnswersYes));
    public static string DetailsAnswersNo => Loc.T(nameof(DetailsAnswersNo));
    public static string DetailsAnswerLabel => Loc.T(nameof(DetailsAnswerLabel));
    /// <summary>Подпись строки «Размер» в плитке «Журнал» (макет, две строки ключ-значение).</summary>
    public static string DetailsLogSizeLabel => Loc.T(nameof(DetailsLogSizeLabel));

    /// <summary>Подпись строки «Файлов» в плитке «Журнал» (макет, две строки ключ-значение).</summary>
    public static string DetailsLogFilesLabel => Loc.T(nameof(DetailsLogFilesLabel));

    /// <summary>
    /// ЗНАЧЕНИЕ СТРОКИ «ФАЙЛОВ»: «{0} из {1}» — без слова «файл(ов)», потому что его называет
    /// подпись строки (макет: «Файлов  3 из 3»); прежний `DetailsLogFilesFormat` с повтором слова
    /// снят — он был один и тот же факт двумя строками.
    /// </summary>
    public static string DetailsLogFilesRowFormat => Loc.T(nameof(DetailsLogFilesRowFormat));
    public static string DetailsLogTotalFormat => Loc.T(nameof(DetailsLogTotalFormat));
    public static string DetailsKeyLabel => Loc.T(nameof(DetailsKeyLabel));
    public static string DetailsKeyMissing => Loc.T(nameof(DetailsKeyMissing));
    public static string DetailsKeyRejected => Loc.T(nameof(DetailsKeyRejected));

    /// <summary>
    /// Порог предупреждения о низком балансе — строкой в подробностях баланса (t45).
    /// ⚠️ **Слова в `words-c2.md` §3.4 нет** — названное добавление t45: без него у второй секции
    /// строки «БАЛАНС» нет ни одного факта в здоровом состоянии, а порог — единственное число,
    /// которое окно действительно знает (из настроек).
    /// </summary>
    public static string DetailsThresholdLabel => Loc.T(nameof(DetailsThresholdLabel));
    public static string DetailsDefaultLabel => Loc.T(nameof(DetailsDefaultLabel));
    public static string DetailsFolderDefault => Loc.T(nameof(DetailsFolderDefault));
    public static string DetailsFolderCustom => Loc.T(nameof(DetailsFolderCustom));
    public static string DetailsFolderContentsFormat => Loc.T(nameof(DetailsFolderContentsFormat));
    public static string BackupFolderSettingsButton => Loc.T(nameof(BackupFolderSettingsButton));
    public static string TipBackupFolderSettingsButton => Loc.T(nameof(TipBackupFolderSettingsButton));
    public static string DetailsScopeSkipsLabel => Loc.T(nameof(DetailsScopeSkipsLabel));
    public static string DetailsScopeExtraLabel => Loc.T(nameof(DetailsScopeExtraLabel));
    public static string DetailsScopeEstimateFormat => Loc.T(nameof(DetailsScopeEstimateFormat));
    public static string DetailsCopyVersionFormat => Loc.T(nameof(DetailsCopyVersionFormat));
    public static string DetailsCopyVersionUnknown => Loc.T(nameof(DetailsCopyVersionUnknown));
    public static string DetailsCheckLabel => Loc.T(nameof(DetailsCheckLabel));
    public static string BackupCopyOpenFolderButton => Loc.T(nameof(BackupCopyOpenFolderButton));
    public static string TipBackupCopyOpenFolderButton => Loc.T(nameof(TipBackupCopyOpenFolderButton));
    public static string MainSharedEngineButton => Loc.T(nameof(MainSharedEngineButton));
    public static string TipMainSharedEngineButton => Loc.T(nameof(TipMainSharedEngineButton));

    /// <summary>
    /// ПОДПИСИ СТРОК ГЛАВНОГО ОКНА — ТРИ СЛОВА, КОТОРЫХ В СЛОВАРЕ НЕ БЫЛО (t45).
    ///
    /// ⚠️ **Названное добавление.** words-c2.md §3 назвал ФАКТЫ раскрытий, а сами строки
    /// («СЕРВЕР DSH», «АДРЕС», «ЖУРНАЛ», «БАЛАНС», «ПИКИ») считались готовыми. Готовыми оказались
    /// только два: «Сервер DSH» (DetailsSectionEngine) и «Баланс» (BalanceTitle). Для трёх
    /// остальных слова не нашлось — а литерал в коде запрещён, и заголовок секции («Порт и ответ»)
    /// подписью строки не является: строка называется по вещи, секция — по фактам внутри.
    /// </summary>
    public static string MainRowAddress => Loc.T(nameof(MainRowAddress));

    /// <summary>Строка «Журнал» главного окна (файл журнала — в её раскрытии).</summary>
    public static string MainRowLog => Loc.T(nameof(MainRowLog));

    /// <summary>Строка «Пики» главного окна (окна пика — в её раскрытии).</summary>
    public static string MainRowPeaks => Loc.T(nameof(MainRowPeaks));
    public static string DetailsSectionState => Loc.T(nameof(DetailsSectionState));
    public static string DetailsSectionInside => Loc.T(nameof(DetailsSectionInside));
    public static string RestoreUnpackProgressFormat => Loc.T(nameof(RestoreUnpackProgressFormat));
    public static string RestoreUnpackIndeterminate => Loc.T(nameof(RestoreUnpackIndeterminate));
    public static string EngineRepairWorking => Loc.T(nameof(EngineRepairWorking));

    // ---- t46: настройки S1 (C2-c) ----------------------------------------------------
    // Сервер: значения только для чтения — ТЕКСТОМ (слово владельца 22:47:10), дверь установки,
    // занятость «проверить окружение» и блок умений с итогом.
    public static string SettingsInstallFolderButton => Loc.T(nameof(SettingsInstallFolderButton));
    public static string TipSettingsInstallFolderButton => Loc.T(nameof(TipSettingsInstallFolderButton));

    /// <summary>
    /// КОРОТКОЕ СЛОВО КНОПКИ «ОТКРЫТЬ» (t17, макет `04-settings-server.html`). Полный смысл
    /// «Открыть папку установки» остаётся подписью строки и подсказкой кнопки: в колонке действия
    /// 208 px длинная подпись — это и было замечание владельца (кнопка ломала колонку).
    /// </summary>
    public static string SettingsOpenButton => Loc.T(nameof(SettingsOpenButton));
    public static string SettingsEnvRunning => Loc.T(nameof(SettingsEnvRunning));
    public static string SettingsEnvCheckedFormat => Loc.T(nameof(SettingsEnvCheckedFormat));
    public static string SettingsSkillsTotalFormat => Loc.T(nameof(SettingsSkillsTotalFormat));
    public static string SettingsSkillsCheckButton => Loc.T(nameof(SettingsSkillsCheckButton));
    public static string TipSettingsSkillsCheckButton => Loc.T(nameof(TipSettingsSkillsCheckButton));
    public static string SettingsSkillsRunning => Loc.T(nameof(SettingsSkillsRunning));
    public static string SettingsSkillsResultFormat => Loc.T(nameof(SettingsSkillsResultFormat));
    public static string SettingsSkillsNoDoor => Loc.T(nameof(SettingsSkillsNoDoor));

    // Телефон: код генерирует ПАНЕЛЬ и он всегда на виду (слово владельца 22:56:30).
    public static string PhoneCodeTitle => Loc.T(nameof(PhoneCodeTitle));
    public static string PhoneCodeLifeNoteFormat => Loc.T(nameof(PhoneCodeLifeNoteFormat));
    public static string PhoneCodeRefreshButton => Loc.T(nameof(PhoneCodeRefreshButton));
    public static string TipPhoneCodeRefreshButton => Loc.T(nameof(TipPhoneCodeRefreshButton));

    /// <summary>Идёт выпуск кода — слова ожидания под кнопкой (S1: «Обновить код» с анимацией).</summary>
    public static string PhoneCodeWorking => Loc.T(nameof(PhoneCodeWorking));
    public static string PhoneStepsText => Loc.T(nameof(PhoneStepsText));
    public static string PhoneGateOpenFormat => Loc.T(nameof(PhoneGateOpenFormat));
    public static string FirewallBrokenPlate => Loc.T(nameof(FirewallBrokenPlate));
    public static string FirewallRepairButton => Loc.T(nameof(FirewallRepairButton));
    public static string TipFirewallRepairButton => Loc.T(nameof(TipFirewallRepairButton));

    // О программе: дверь «текст лицензии» и нижняя строка «Закрыть».
    public static string AboutLicenseDoorButton => Loc.T(nameof(AboutLicenseDoorButton));
    public static string TipAboutLicenseDoor => Loc.T(nameof(TipAboutLicenseDoor));
    public static string SettingsClose => Loc.T(nameof(SettingsClose));
    public static string TipSettingsClose => Loc.T(nameof(TipSettingsClose));

    // ================================================================ СЛОВА РЕДИЗАЙНА (T26)
    //
    // Утверждены владельцем 28.11.2026 вместе с макетами (T3–T9) и вносятся ОДНИМ шагом до кода
    // окон — чтобы код не изобрёл своё. Пока их не показывает ни одно окно: `ru.json` — источник
    // слов, а место показа приходит со своим окном (t11 настройки, t12 копии, t14 история цен).
    // «Мёртвыми» их держит названный список в `SourceStringsTests` — и он же падает, если слово
    // начнут показывать, а из списка не уберут.

    /// <summary>Название раздела копий: что это и что из него возвращают.</summary>
    public static string BackupDataSectionTitle => Loc.T(nameof(BackupDataSectionTitle));

    /// <summary>Подпись «куда» — место, куда ляжет копия.</summary>
    public static string BackupWhereLabel => Loc.T(nameof(BackupWhereLabel));

    /// <summary>Подпись группы разрешений копии.</summary>
    public static string BackupConsentsLabel => Loc.T(nameof(BackupConsentsLabel));

    /// <summary>Подпись итога восстановления: что именно вернулось на место.</summary>
    public static string BackupRestoredLabel => Loc.T(nameof(BackupRestoredLabel));

    /// <summary>Копия читается, а разложить её нельзя — говорим прямо, а не «ошибка».</summary>
    public static string BackupUnreadableNote => Loc.T(nameof(BackupUnreadableNote));

    /// <summary>Название раздела настроек, где сервер DSH чинят.</summary>
    public static string SettingsRepairSectionTitle => Loc.T(nameof(SettingsRepairSectionTitle));

    /// <summary>Название раздела настроек: вид и язык.</summary>
    public static string SettingsLookAndLanguageTitle => Loc.T(nameof(SettingsLookAndLanguageTitle));

    /// <summary>Название раздела настроек: папка и хранение копий.</summary>
    public static string SettingsFolderAndStorageTitle => Loc.T(nameof(SettingsFolderAndStorageTitle));

    /// <summary>Заголовок группы «Общее»: папка сервера и его порт (утверждён владельцем 29.11.2026).</summary>
    public static string SettingsServerWorkTitle => Loc.T(nameof(SettingsServerWorkTitle));


    /// <summary>Заголовок группы «Баланс»: выбор агента.</summary>
    public static string SettingsAgentGroupTitle => Loc.T(nameof(SettingsAgentGroupTitle));

    /// <summary>Заголовок группы «Баланс»: предупреждение о низком балансе.</summary>
    public static string SettingsBalanceWarnGroupTitle => Loc.T(nameof(SettingsBalanceWarnGroupTitle));

    /// <summary>Что происходит с правкой: применяется сразу, без кнопки «сохранить».</summary>
    public static string SettingsAppliesAtOnceNote => Loc.T(nameof(SettingsAppliesAtOnceNote));

    /// <summary>Строка «что исправлено» в описании выпуска.</summary>
    public static string AboutCodeButtonFixedNote => Loc.T(nameof(AboutCodeButtonFixedNote));

    /// <summary>Счётчик записей истории цен: «Записи · 4».</summary>
    public static string PricingHistoryCountFormat => Loc.T(nameof(PricingHistoryCountFormat));

    /// <summary>Строка цены: токены входа и объём («Токенов входа, 1 млн»).</summary>
    public static string PricingTokensInFormat => Loc.T(nameof(PricingTokensInFormat));

    /// <summary>Строка цены: токены выхода и объём («Токенов выхода, 1 млн»).</summary>
    public static string PricingTokensOutFormat => Loc.T(nameof(PricingTokensOutFormat));

    /// <summary>Пометка у текущей записи истории: цены выросли на входе.</summary>
    public static string PricingChangeCurrentNote => Loc.T(nameof(PricingChangeCurrentNote));

    /// <summary>Кнопка «показать все» — когда устройств больше трёх.</summary>
    public static string PhoneShowAllButton => Loc.T(nameof(PhoneShowAllButton));

    // --- aria-valuetext (отчёт T9, §10 п. 8): что диктор говорит вместо «полоса идёт».
    // Раньше эти пять строк жили только в макетах, и экранный диктор говорил непереводимым.

    /// <summary>Полоса хода: идёт операция, вид её ещё не назван.</summary>
    public static string AriaOperationRunning => Loc.T(nameof(AriaOperationRunning));

    /// <summary>Полоса хода: снимается копия.</summary>
    public static string AriaCopyRunning => Loc.T(nameof(AriaCopyRunning));

    /// <summary>Полоса хода: идёт обновление панели.</summary>
    public static string AriaUpdateRunning => Loc.T(nameof(AriaUpdateRunning));

    /// <summary>Полоса хода: идёт проверка версии.</summary>
    public static string AriaVersionCheckRunning => Loc.T(nameof(AriaVersionCheckRunning));

    /// <summary>Полоса хода: идёт разбор страницы цен.</summary>
    public static string AriaPricingParseRunning => Loc.T(nameof(AriaPricingParseRunning));
}
