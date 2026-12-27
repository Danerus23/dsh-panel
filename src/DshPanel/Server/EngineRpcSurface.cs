namespace DshPanel.Server;

/// <summary>Как движок объявил метод: одиночный вызов или поток (у потока свой канал, `/api/remote.mux`).</summary>
public enum EngineRpcMode
{
    Unary,
    Stream,
}

/// <summary>
/// Один метод поверхности RPC: имя, вид вызова и признак «только чтение» (для отчёта и для
/// будущей калитки телефона: писать через неё можно не всё).
/// </summary>
public sealed record EngineRpcMethod(string Endpoint, EngineRpcMode Mode, bool ReadOnly);

/// <summary>
/// ПОВЕРХНОСТЬ RPC НАШЕГО ДВИЖКА — ЗАКРЕПЛЁННЫЙ СПИСОК, ОДНО МЕСТО НА ВСЮ ПАНЕЛЬ.
///
/// **Зачем список вообще.** Панель перед выпуском обязана заметить, что движок сменил имена
/// или форму вызова, — ДО людей, а не после. Способ один: держать список того, на что панель
/// опирается, и **падать**, когда движка он больше не устраивает. Тот же список — будущий
/// контракт калитки телефона (этап F): мобильная поверхность опирается на те же имена, и
/// второго списка быть не должно.
///
/// ⚠️ **СПИСОК СНЯТ НА НАШЕЙ ВЕРСИИ, А НЕ ВЗЯТ У СОСЕДЕЙ.** У соседей движок `0.2.0-rc.2`,
/// и их список для нас не источник вовсе. Наш замер — 10.10.2026, на установленном пакете
/// `@deepseek-ai/dsh` **<see cref="MeasuredOnVersion"/>** (тот, который находит
/// <see cref="DshEngine.Locate"/>). Снят ТРЕМЯ источниками, которые сошлись посимвольно:
/// объявления, которые движок генерирует у себя (`lib/typert.remote-client.d.ts` в пятнадцати
/// пакетах), реестр дескрипторов в `dsh-api-remotes`, и **живая проба каждого имени** на
/// настоящем движке — **84 из 84 ответили `200` с конвертом, ни одного `404`**, а из 56
/// выдуманных и похожих имён отказ получили 55 (единственное попадание — настоящее
/// `pluginInventory/list`).
///
/// ⚠️ **Имена у НАШЕЙ версии — со СЛЭШЕМ** (`session/list`), а не через точку: это ровно тот
/// переезд, о котором предупреждали соседи («методы переехали на `&lt;namespace&gt;/&lt;method&gt;`
/// целиком»). Прежняя запись в `docs\ENGINE.md` (§8) говорила `session.*` — она этому замеру
/// больше не соответствует и поправлена.
///
/// **Линия 0.2.x — второй снимок, а не второй список.** Панель 2.2.0 переезжает на 0.2.x, и её
/// проба обязана отличать «движок стал другим и это беда» от «движок стал другим, и мы это знали»:
/// у `0.2.1-rc.2` объявлено 144 имени — 77 наших были живы на том снимке, 7 сняты с надобности
/// (`Retired`, живьём не зовутся), 67 новых (`KnownAdded`, панели не нужны). Проверяется ЖИВЬЁМ
/// только `Required` (тогда 77; с третьим снимком — 73, см. ниже), отсутствие снятых законно,
/// а НЕЗНАКОМОЕ имя — по-прежнему провал. Замер, числа и правило —
/// в блоке констант ниже и в `docs\ENGINE.md`; отчёт замера — `_team\220\a-poverhnost-imen.md`.
///
/// **Линия 0.3.x — третий снимок (волна 9, замер 19.12.2026).** У `0.3.0-rc.4` объявлено 328 имён:
/// 73 нужных панели живы, 11 сняты с надобности (7 прежних у 0.2.x + 4 новых у 0.3.x), 263 знакомых
/// новых в 44 семействах (67 от 0.2.1 и 196 новых у 0.3.0). Проверяется ЖИВЬЁМ только `Required`
/// (73): пропажа любого нужного имени — провал, незнакомое имя — провал, отсутствие снятых законно.
/// Числа, списки и правило — ниже и в `docs\ENGINE.md`, разведка — `_gate-runs\wave9\recon`.
///

/// **Что здесь НЕ утверждается.** Список говорит «эти имена у движка ЕСТЬ», и ничего про то,
/// что каждое из них панель уже использует. Сегодня панель зовёт RPC ТОЛЬКО для баланса по
/// аккаунту (`account/getBalance`, `<c>BalanceAccountWire</c>`, t16); остальные имена —
/// договор на будущее и сторож на сегодня. Список поверхности ради одного вызова не
/// пересматривается: `account/getBalance` уже лежит в знакомых новых и пробу устраивает.
/// </summary>
public static class EngineRpcSurface
{
    /// <summary>Версия движка, на которой список снят замером (установленный пакет).</summary>
    public const string MeasuredOnVersion = "0.1.5-rc.2";

    /// <summary>Когда снят замер.</summary>
    public const string MeasuredOn = "10.10.2026";

    /// <summary>
    /// Сколько имён в списке на момент замера. Число сторожит ПОПОЛНЕНИЕ И ПРОПАЖУ: список,
    /// из которого молча вычеркнули строку, перестал бы её и проверять.
    /// </summary>
    public const int MeasuredCount = 84;

    // ---------------------------------------------------------------------------------------
    // ВТОРОЙ СНИМОК ПОВЕРХНОСТИ — ЛИНИЯ 0.2.x (замер 18.10.2026, задача t3 плана 2.2.0)
    //
    // Зачем второй снимок. Панель 2.2.0 переезжает на движок 0.2.x, а её закреплённый список
    // снят на 0.1.5-rc.2. Без второго снимка проба на 0.2.x честно кричала бы «поверхность
    // изменилась» — и действительно менялась бы, но не в ту сторону, которая ломает панель.
    //
    // Что измерено (своим разбором объявлений движка, 29 файлов `typert.remote-client.d.ts`,
    // сошлось с разведкой E4 до единицы):
    //   * у `0.2.1-rc.2` объявлено 144 имени: 77 наших живы, 7 наших пропали, 67 новых в 16 семействах;
    //   * 7 пропавших — ТОЛЬКО в каталоге панели, живьём ни одно из них не зовётся (разведка E4 §5:
    //     каждое встречается в `src` ровно один раз — в этом файле), поэтому потеря ничего не ломает;
    //   * 67 новых панели НЕ НУЖНЫ — они названы затем, чтобы «поверхность изменилась» было
    //     посчитанным фактом, а не тревогой с чужого слова.
    //
    // Отсюда правило пробы (см. `EngineRpcProbe`): обязательны нужные имена (`Required`; на втором
    // снимке это 77, на третьем — 73), отсутствие снятых с надобности (`Retired`) — законно, а
    // НЕЗНАКОМОЕ имя у движка —
    // по-прежнему тревога: следующая версия обязана быть замечена до людей.
    // ---------------------------------------------------------------------------------------

    /// <summary>Версия движка, на которой снят второй снимок (линия 0.2.x).</summary>
    public const string KnownOnVersion = "0.2.1-rc.2";

    /// <summary>Когда снят второй снимок.</summary>
    public const string KnownOn = "18.10.2026";

    /// <summary>Сколько имён объявляет `0.2.1-rc.2`: 144 = 77 нужных на том снимке + 67 знакомых новых.</summary>
    public const int KnownOnDeclaredCount = 144;

    /// <summary>Сколько знакомых новых имён у линии 0.2.x — тех, что панели не нужны, — 67.</summary>
    public const int KnownAddedCountOnKnown = 67;

    /// <summary>Сколько семейств у этих 67 новых имён 0.2.x — 16.</summary>
    public const int KnownAddedFamiliesOnKnown = 16;

    /// <summary>Сколько наших имён живо у линии 0.2.x (и обязаны быть живы), — 77.</summary>
    public const int RequiredCountOnKnown = 77;

    // ---------------------------------------------------------------------------------------
    // ТРЕТИЙ СНИМОК ПОВЕРХНОСТИ — ЛИНИЯ 0.3.x (замер 19.12.2026, трек A волны 9)
    //
    // Зачем третий снимок. Волна 9 переезжает на 0.3.0-rc.4. У неё объявлено 328 имён: 73 наших живы,
    // 4 наших пропали (и сняты с надобности), 255 знакомых новых. Восемь из 67 знакомых новых 0.2.x
    // эта версия больше не объявляет, зато 196 имён появились впервые — и все 196 нам не нужны.
    //
    // Считаем честно, чтобы «поверхность изменилась» было фактом каталога, а не тревогой:
    //   * 0.1.5: 84 — её объявляет Methods целиком (73 нужных + 11 снятых с надобности);
    //   * 0.2.1: 144 = 77 нужных (73 наших + 4, снятых теперь) + 67 знакомых новых;
    //   * 0.3.0: 328 = 73 нужных + 255 знакомых новых (196 новых + 59 из 67 старых);
    //   * KnownAdded (обе линии): 263 = 67 + 196, семейств 44;
    //   * Retired (обе линии): 11 = 7 + 4.
    //
    // Правило пробы прежнее и НЕ ослаблено: пропажа любого `Required` — провал, незнакомое имя —
    // провал, отсутствие снятых законно (11 у 0.3.0, 7 у 0.2.1, 0 у 0.1.5).
    // ---------------------------------------------------------------------------------------

    /// <summary>Версия движка, на которой снят третий снимок (линия 0.3.x).</summary>
    public const string CurrentOnVersion = "0.3.0-rc.4";

    /// <summary>Когда снят третий снимок.</summary>
    public const string CurrentOn = "19.12.2026";

    /// <summary>Сколько имён объявляет `0.3.0-rc.4`: 73 нужных панели + 255 знакомых новых.</summary>
    public const int CurrentOnDeclaredCount = 328;

    /// <summary>Сколько наших имён у 0.3.0 обязаны быть живы, — 73 (77 имён 0.2.1 минус 4 новых снятых).</summary>
    public const int CurrentRequiredCount = 73;

    /// <summary>Сколько имён появилось у 0.3.0 впервые (их не было у 0.2.1), — 196.</summary>
    public const int CurrentAddedCount = 196;

    /// <summary>
    /// Сколько имён из KnownAdded (263) движок 0.3.0 реально объявляет, — 255: 196 новых и 59 из 67
    /// старых. Восемь старых он больше не объявляет — это записанный факт, а не потеря нужного имени.
    /// </summary>
    public const int CurrentKnownAddedPresent = 255;

    /// <summary>Сколько имён в KnownAdded всего — 263: 67 знакомых у 0.2.x и 196 новых у 0.3.x.</summary>
    public const int KnownAddedCount = 263;

    /// <summary>
    /// Сколько семейств у этих 263 имён — 44: у 67 имён 0.2.x семейств 16, у 196 новых 0.3.x — 37,
    /// и часть семейств общая (account, session, pluginManager, terminal и другие).
    /// </summary>
    public const int KnownAddedFamilies = 44;

    /// <summary>
    /// СЕМЬ ИМЁН, КОТОРЫЕ У ЛИНИИ 0.2.x ПРОПАЛИ, — И ЭТО ЗАКОННО.
    ///
    /// **Почему законно.** Разведка E4 проверила по репозиторию: каждое из семи встречается в `src`
    /// **ровно один раз** — в этом файле; ни один живой вызов панели их не зовёт (ни телефонная
    /// калитка, ни проба умений, ни одна дверь). То есть это не «потерянные вызовы», а строки
    /// каталога, снятые с надобности: у 0.1.5 они есть, у 0.2.x и 0.3.x их нет, и панели всё равно.
    ///
    /// ⚠️ **Список НЕ вычёркивается молча, и это важно:** `Required` = список минус одиннадцать снятых,
    /// а снятые остаются названными — иначе через полгода никто не ответит, почему в списке 84 имени,
    /// а проверяется 73. Запись в `engine-hints.json` про 0.2.1 называет эти семь, про 0.3.0 — все 11;
    /// сверка — `EngineHintsTests`.
    /// </summary>
    public static IReadOnlyList<string> RetiredOnKnown { get; } = new[]
    {
        // dsh-agent-presets
        "agentPresets/copy",
        "agentPresets/deletePreset",

        // dsh-api-settings-controller (вместе с credentials)
        "settings/canOpenAgentPresetDirectory",
        "settings/openAgentPresetDirectory",

        // dsh-subagent · dsh-api-workspace-files
        "subagents/list",
        "workspaceFiles/readAll",
        "workspaceFiles/readRelated",
    };

    /// <summary>
    /// ЧЕТЫРЕ ИМЕНИ, КОТОРЫЕ ПРОПАЛИ У ЛИНИИ 0.3.x (живой замер 19.12.2026: у `0.3.0-rc.4` все четыре
    /// отвечают 404) — И ЭТО ТОЖЕ ЗАКОННО.
    ///
    /// **Почему законно.** У 0.2.1 они ещё есть, и до волны 9 панель их считала нужными. Теперь их
    /// нет у 0.3.0: `session/canOpenWorkspacePath` и `session/openWorkspacePath` жили только в этом
    /// каталоге и живьём не звались, `subagents/interruptByParent` — тоже. `session/modelCatalog`
    /// звался телефоном (модель-селектор) — решение владельца 19.12.2026: он снимается только после
    /// замены на `models/catalog`; замену белого списка делает трек B. До неё сторож
    /// `EngineSurfaceRegressionTests` держит его РОВНО одним снятым именем, которое ещё стоит в
    /// телефоне: пропажа всех остальных и появление любого другого — красное.
    ///
    /// ⚠️ Эти четыре — именно снятые с НАДОБНОСТИ, а не «потерянные нужные»: пропажа любого из
    /// 73 `Required` по-прежнему роняет пробу.
    /// </summary>
    public static IReadOnlyList<string> RetiredOnCurrent { get; } = new[]
    {
        // dsh-api-session-controller
        "session/canOpenWorkspacePath",
        "session/modelCatalog",
        "session/openWorkspacePath",

        // dsh-subagent
        "subagents/interruptByParent",
    };

    /// <summary>
    /// ВСЕ ОДИННАДЦАТЬ ИМЁН, СНЯТЫХ С НАДОБНОСТИ: семь прежних (0.2.x) и четыре новых (0.3.x).
    /// У 0.1.5 они есть (потерь 0), у 0.2.1 нет семи (потерь 7), у 0.3.0 нет всех одиннадцати (потерь 11).
    /// </summary>
    public static IReadOnlyList<string> Retired { get; } =
        RetiredOnKnown.Concat(RetiredOnCurrent).ToList();

    /// <summary>
    /// 67 ИМЁН, КОТОРЫЕ У ЛИНИИ 0.2.x ПОЯВИЛИСЬ. Панели они не нужны — но перечислены, потому что
    /// «у движка что-то появилось» обязано быть фактом каталога, а не неожиданностью на пробе.
    ///
    /// Вид вызова (одиночный/поток) у новых имён **не размечался намеренно**: панель их не зовёт,
    /// а догадка о виде потока стала бы утверждением без замера. Понадобятся — размечаются вместе
    /// с первым живым вызовом.
    /// </summary>
    public static IReadOnlyList<string> KnownAddedOnKnown { get; } = new[]
    {
        // pluginManager = 12
        "pluginManager/cancelInstall", "pluginManager/inspect", "pluginManager/installBundle",
        "pluginManager/listBundles", "pluginManager/listPlugins", "pluginManager/listVersionExemptions",
        "pluginManager/registries", "pluginManager/removeBundle", "pluginManager/setBundleEnabled",
        "pluginManager/setPluginEnabled", "pluginManager/setVersionExemption", "pluginManager/waitForInstall",

        // account = 11 (getBalance зовётся балансом по аккаунту, t16; снимок не пересматривался)
        "account/ackBonusNotified", "account/cancelSignIn", "account/getBalance", "account/getProfile",
        "account/getState", "account/getUnnotifiedBonuses", "account/hasRunningAccountTasks",
        "account/signOut", "account/startSignIn", "account/watch", "account/watchExpiry",

        // terminal = 8
        "terminal/attach", "terminal/close", "terminal/create", "terminal/environment",
        "terminal/list", "terminal/rename", "terminal/retain", "terminal/shells",

        // speech = 6
        "speech/cancelPreparation", "speech/catalog", "speech/configure", "speech/follow",
        "speech/prepare", "speech/transcribe",

        // schedule = 5
        "schedule/catalog", "schedule/delete", "schedule/history", "schedule/list", "schedule/update",

        // workspace = 4
        "workspace/initializeDefault", "workspace/pinSession", "workspace/unarchiveSession",
        "workspace/unpinSession",

        // job · pluginMarket · productAnalytics · session = по 3
        "job/follow", "job/kill", "job/list",
        "pluginMarket/listIndexes", "pluginMarket/search", "pluginMarket/setIndexes",
        "productAnalytics/enabled", "productAnalytics/report", "productAnalytics/watchPolicy",
        "session/initializeDefaultModel", "session/projections", "session/workspacePathApplications",

        // cotTranslation · officeToPdf · userQuestions = по 2
        "cotTranslation/limits", "cotTranslation/translate",
        "officeToPdf/generation", "officeToPdf/render",
        "userQuestions/answer", "userQuestions/attachWait",

        // permissionPresets · pluginRegistryProbe · remoteAccess = по 1
        "permissionPresets/catalog",
        "pluginRegistryProbe/fastest",
        "remoteAccess/follow",
    };

    /// <summary>
    /// 196 ИМЁН, КОТОРЫЕ ПОЯВИЛИСЬ У `0.3.0-rc.4` (и которых не было у `0.2.1`). Панели они не нужны —
    /// перечислены тем же правилом: «у движка появилось» — посчитанный факт, а не тревога.
    ///
    /// Сумма с прежними: 67 + 196 = 263 знакомых новых в 44 семействах. Из них 0.3.0 реально объявляет
    /// 255 (196 этих + 59 из 67 старых), а восемь старых больше не объявляет — они названы в
    /// `engine-hints.json` про 0.3.0 и в `docs\ENGINE.md`.
    ///
    /// Вид вызова у этих имён тоже не размечался намеренно — по той же причине, что и у 67 прежних.
    /// </summary>
    public static IReadOnlyList<string> KnownAddedOnCurrent { get; } = new[]
    {
        // account = 3
        "account/getNotificationContent", "account/getNotifications", "account/reportNotificationEvent",

        // actionCards · agentPresets · agentTeams · deepseekChatImport = по 1
        "actionCards/act",
        "agentPresets/composed",
        "agentTeams/setEnabled",
        "deepseekChatImport/limits",

        // appCast = 3
        "appCast/dismiss", "appCast/events", "appCast/retry",

        // connectorAccounts = 3
        "connectorAccounts/cancel", "connectorAccounts/start", "connectorAccounts/watch",

        // connectors = 6
        "connectors/importServers", "connectors/removeServer", "connectors/saveServer", "connectors/scanImports",
        "connectors/setServerEnabled", "connectors/watchServers",

        // cuaAccess = 15
        "cuaAccess/animationsAvailable", "cuaAccess/applicationIcons", "cuaAccess/applications", "cuaAccess/enablePersistentPtc",
        "cuaAccess/openSettings", "cuaAccess/previewAvailable", "cuaAccess/ptcConfiguration", "cuaAccess/requestPermission",
        "cuaAccess/retryApproval", "cuaAccess/revoke", "cuaAccess/sessionAppIcon", "cuaAccess/sessionApps",
        "cuaAccess/setSystemInputBlocked", "cuaAccess/systemInputConfiguration", "cuaAccess/systemStatus",

        // desktopFiles = 3
        "desktopFiles/applications", "desktopFiles/canOpen", "desktopFiles/open",

        // deviceHub = 5
        "deviceHub/list", "deviceHub/presence", "deviceHub/reportBrowserDetails", "deviceHub/reportRecognition",
        "deviceHub/requestLogout",

        // execHostOption = 4
        "execHostOption/clearSelection", "execHostOption/listDirectories", "execHostOption/setSelection", "execHostOption/state",

        // forgePanel = 65
        "forgePanel/cancelWorktree", "forgePanel/changeRequestChecks", "forgePanel/changeRequestCommits", "forgePanel/changeRequestDiff",
        "forgePanel/changeRequestReview", "forgePanel/changeRequestReviewWrite", "forgePanel/changeRequestStates", "forgePanel/changeRequestText",
        "forgePanel/changeRequestViewed", "forgePanel/changesLens", "forgePanel/continueInProject", "forgePanel/diffBases",
        "forgePanel/dismiss", "forgePanel/extensions", "forgePanel/follow", "forgePanel/hostReadiness",
        "forgePanel/localCommits", "forgePanel/localDiff", "forgePanel/localText", "forgePanel/localWrite",
        "forgePanel/markReady", "forgePanel/merge", "forgePanel/providerHosts", "forgePanel/refresh",
        "forgePanel/requestReviews", "forgePanel/requestWorktree", "forgePanel/rerunChecks", "forgePanel/restoreWorktree",
        "forgePanel/retryWorktree", "forgePanel/reviewActivity", "forgePanel/reviewChangeRequest", "forgePanel/reviewChangeState",
        "forgePanel/reviewChecks", "forgePanel/reviewComment", "forgePanel/reviewCommits", "forgePanel/reviewCount",
        "forgePanel/reviewDescription", "forgePanel/reviewDiff", "forgePanel/reviewerCandidates", "forgePanel/reviewLists",
        "forgePanel/reviewMarkReady", "forgePanel/reviewMerge", "forgePanel/reviewPoll", "forgePanel/reviewRefresh",
        "forgePanel/reviewRequestReviews", "forgePanel/reviewRerunChecks", "forgePanel/reviewReviewerCandidates", "forgePanel/reviewSetAutoMerge",
        "forgePanel/reviewSetViewed", "forgePanel/reviewStage", "forgePanel/reviewSubmit", "forgePanel/reviewText",
        "forgePanel/reviewThreads", "forgePanel/reviewThreadWrite", "forgePanel/reviewUpdateBranch", "forgePanel/reviewViewed",
        "forgePanel/revisit", "forgePanel/setAutoMerge", "forgePanel/setFileViewed", "forgePanel/stopCreation",
        "forgePanel/submitReview", "forgePanel/track", "forgePanel/updateBranch", "forgePanel/worktreeBases",
        "forgePanel/worktreeCleanup",

        // frameForwarding = 2
        "frameForwarding/events", "frameForwarding/viewport",

        // liveshareShares = 16
        "liveshareShares/addSessions", "liveshareShares/audit", "liveshareShares/capabilities", "liveshareShares/create",
        "liveshareShares/identity", "liveshareShares/list", "liveshareShares/reconnect", "liveshareShares/relay",
        "liveshareShares/removeSessions", "liveshareShares/setCapabilities", "liveshareShares/setPrimarySession", "liveshareShares/setRelay",
        "liveshareShares/stop", "liveshareShares/testPublish", "liveshareShares/testRelay", "liveshareShares/updatePermissions",

        // mcpManager = 3
        "mcpManager/probe", "mcpManager/restart", "mcpManager/watch",

        // models = 2
        "models/catalog", "models/initializeDefaultModel",

        // officeKit = 2
        "officeKit/generation", "officeKit/render",

        // officePreview = 16
        "officePreview/availability", "officePreview/command", "officePreview/events", "officePreview/info",
        "officePreview/input", "officePreview/open", "officePreview/pagePreview", "officePreview/paint",
        "officePreview/part", "officePreview/presentation", "officePreview/reconnect", "officePreview/release",
        "officePreview/retain", "officePreview/selection", "officePreview/values", "officePreview/viewport",

        // permissionPresets · pluginEvents · pluginMarket · pluginRecommendations = по 1
        "permissionPresets/set",
        "pluginEvents/follow",
        "pluginMarket/readEntryDetail",
        "pluginRecommendations/describe",

        // pluginManager = 3
        "pluginManager/listVersions", "pluginManager/readBundleDetail", "pluginManager/updateBundle",

        // readAloud = 5
        "readAloud/configure", "readAloud/follow", "readAloud/plan", "readAloud/sample",
        "readAloud/synthesize",

        // remoteConnection = 6
        "remoteConnection/cancel", "remoteConnection/create", "remoteConnection/decidePairing", "remoteConnection/loginUrl",
        "remoteConnection/pairingRequests", "remoteConnection/status",

        // schedule = 6
        "schedule/create", "schedule/deleteInactive", "schedule/deliveryLimits", "schedule/edit",
        "schedule/run", "schedule/view",

        // session = 6
        "session/events", "session/observeEvent", "session/observeProjections", "session/observeState",
        "session/state", "session/wait",

        // sessionAutoResume · sessionStatus · subagents · terminal · userQuestions = по 2
        "sessionAutoResume/decide", "sessionAutoResume/watch",
        "sessionStatus/follow", "sessionStatus/mark",
        "subagents/interruptByUser", "subagents/selectModelByUser",
        "terminal/handBack", "terminal/watch",
        "userQuestions/holdTimeout", "userQuestions/watchTimeout",

        // toolResults · web · workspace · workspaceFiles = по 1
        "toolResults/watch",
        "web/listProviders",
        "workspace/archiveAllSessions",
        "workspaceFiles/search",
    };

    /// <summary>
    /// ВСЕ ЗНАКОМЫЕ НОВЫЕ ИМЕНА ОБЕИХ ЛИНИЙ — 263 в 44 семействах: 67 от 0.2.1 и 196 от 0.3.0.
    /// Список ОБЪЕДИНЁН, чтобы проба на обеих линиях знала «это имя мы уже видели»: у 0.2.1
    /// присутствуют 67 из 263, у 0.3.0 — 255 из 263. Незнакомое (не из Methods и не отсюда) имя
    /// по-прежнему роняет пробу.
    /// </summary>
    public static IReadOnlyList<string> KnownAdded { get; } =
        KnownAddedOnKnown.Concat(KnownAddedOnCurrent).OrderBy(name => name, StringComparer.Ordinal).ToList();

    /// <summary>
    /// ВОСЕМЬ ЗНАКОМЫХ НОВЫХ ИМЁН 0.2.x, КОТОРЫХ 0.3.0 БОЛЬШЕ НЕ ОБЪЯВЛЯЕТ (замер 19.12.2026).
    /// Это НЕ снятые с надобности: панель их и не звала; они были знакомыми новыми 0.2.1.
    /// Запись о них — факт замера: 263 = 255 (у 0.3.0) + 8 (ушли). Пропажа ни одного из них пробу
    /// не роняет — проверяется `Required`, а эти в него не входят.
    /// </summary>
    public static IReadOnlyList<string> KnownAddedLostOnCurrent { get; } = new[]
    {
        // account
        "account/ackBonusNotified",
        "account/getUnnotifiedBonuses",

        // schedule
        "schedule/delete",
        "schedule/update",

        // session
        "session/initializeDefaultModel",
        "session/workspacePathApplications",

        // officeToPdf
        "officeToPdf/generation",
        "officeToPdf/render",
    };

    /// <summary>
    /// Сколько из этих восьми имён движок больше не объявляет: 0 у 0.2.1, 8 у 0.3.0. У 0.1.5 их ещё
    /// не было — «8» там значит «ещё не появились», а не потерю.
    /// </summary>
    public static IReadOnlyList<string> LostKnownAdded(IReadOnlyCollection<string> declared)
    {
        ArgumentNullException.ThrowIfNull(declared);

        var have = declared.ToHashSet(StringComparer.Ordinal);
        return KnownAddedLostOnCurrent.Where(name => !have.Contains(name)).ToList();
    }

    /// <summary>
    /// Внутренний адрес движка, который пробой НЕ проверяется намеренно: `$events/result`
    /// у движка занят всегда (`200` + `gateway/internal`), но это его служебная дверь для
    /// событий приложения, а не поверхность для панели. Названо здесь, чтобы «мы его пропустили»
    /// не выглядело забывчивостью.
    /// </summary>
    public const string InternalEndpoint = "$events/result";

    /// <summary>
    /// Имя, которого у движка быть НЕ МОЖЕТ. Им проверяется обратная сторона правила: если
    /// движок «признаёт» и его, значит признак «признал» не значит ничего, и вся проба — самообман.
    /// </summary>
    public const string BogusEndpoint = "dshPanelProbe/noSuchMethod";

    /// <summary>
    /// Доводы, которые заведомо не годятся ни одному методу (поля с таким именем у движка нет).
    /// Зачем так: проверка доводов идёт ПОСЛЕ поиска метода, поэтому «доводы не те» — это
    /// доказательство, что ИМЯ есть, а исполнить бизнес-код при этом движок не станет.
    ///
    /// ⚠️ Это ЗНАЧЕНИЕ <c>payload.args</c>, а не весь конверт: движок берёт доводы оттуда
    /// (замер 10.10.2026), и конверт без `args` он разбирает как `gateway/bad-request` — то есть
    /// ответ «конверт плох», из которого признания метода НЕ следует.
    /// </summary>
    public const string InvalidPayload = "{\"dshPanelProbe\":true}";

    /// <summary>
    /// Настоящий вызов пробы: чтение списка сессий. Вызов ничего не меняет, а доказательство даёт
    /// сильное: наш конверт движок принимает ЦЕЛИКОМ, а не только узнаёт имена.
    ///
    /// ⚠️ Довод назван `_request` не по вкусу, а по ЗАМЕРУ: у движка `session/list` объявлен как
    /// `(_request: SessionListRequest, signal?)`, и доводы на проводе именованные. Ответ на этот
    /// вызов (замер): `{"result":{"ok":true,"value":{"items":[]}}}` — пусто, потому что дом движка
    /// у прогона одноразовый.
    /// </summary>
    public const string RealCallEndpoint = "session/list";

    public const string RealCallPayload = "{\"_request\":{}}";

    /// <summary>
    /// Вся поверхность нашего движка. Порядок — по пакетам-владельцам (как в объявлениях движка),
    /// чтобы глазом было видно, чего пропало.
    /// </summary>
    public static IReadOnlyList<EngineRpcMethod> Methods { get; } = new[]
    {
        // dsh-agent-presets
        new EngineRpcMethod("agentPresets/copy", EngineRpcMode.Unary, false),
        new EngineRpcMethod("agentPresets/deletePreset", EngineRpcMode.Unary, false),
        new EngineRpcMethod("agentPresets/list", EngineRpcMode.Unary, true),
        new EngineRpcMethod("agentPresets/read", EngineRpcMode.Unary, true),
        new EngineRpcMethod("agentPresets/select", EngineRpcMode.Unary, false),

        // dsh-api-session-controller (вместе с fileReferences и skills)
        new EngineRpcMethod("fileReferences/list", EngineRpcMode.Unary, true),
        new EngineRpcMethod("session/attachment", EngineRpcMode.Unary, false),
        new EngineRpcMethod("session/cancel", EngineRpcMode.Unary, false),
        new EngineRpcMethod("session/canOpenWorkspacePath", EngineRpcMode.Unary, true),
        new EngineRpcMethod("session/control", EngineRpcMode.Stream, true),
        new EngineRpcMethod("session/create", EngineRpcMode.Unary, false),
        new EngineRpcMethod("session/follow", EngineRpcMode.Stream, true),
        new EngineRpcMethod("session/fork", EngineRpcMode.Unary, false),
        new EngineRpcMethod("session/list", EngineRpcMode.Unary, true),
        new EngineRpcMethod("session/modelCatalog", EngineRpcMode.Unary, true),
        new EngineRpcMethod("session/openWorkspacePath", EngineRpcMode.Unary, false),
        new EngineRpcMethod("session/page", EngineRpcMode.Unary, true),
        new EngineRpcMethod("session/prompt", EngineRpcMode.Unary, false),
        new EngineRpcMethod("session/rename", EngineRpcMode.Unary, false),
        new EngineRpcMethod("session/search", EngineRpcMode.Unary, true),
        new EngineRpcMethod("session/selectModel", EngineRpcMode.Unary, false),
        new EngineRpcMethod("session/updateQueue", EngineRpcMode.Unary, false),
        new EngineRpcMethod("skills/list", EngineRpcMode.Unary, true),

        // dsh-api-settings-controller (вместе с credentials)
        new EngineRpcMethod("credentials/describe", EngineRpcMode.Unary, true),
        new EngineRpcMethod("credentials/set", EngineRpcMode.Unary, false),
        new EngineRpcMethod("credentials/unset", EngineRpcMode.Unary, false),
        new EngineRpcMethod("settings/canOpenAgentPresetDirectory", EngineRpcMode.Unary, true),
        new EngineRpcMethod("settings/describe", EngineRpcMode.Unary, true),
        new EngineRpcMethod("settings/mutate", EngineRpcMode.Unary, false),
        new EngineRpcMethod("settings/openAgentPresetDirectory", EngineRpcMode.Unary, false),
        new EngineRpcMethod("settings/openSettingsDocument", EngineRpcMode.Unary, false),
        new EngineRpcMethod("settings/replace", EngineRpcMode.Unary, false),
        new EngineRpcMethod("settings/update", EngineRpcMode.Unary, false),

        // dsh-api-workspace-controller (вместе с directoryPicker)
        new EngineRpcMethod("directoryPicker/createDirectory", EngineRpcMode.Unary, false),
        new EngineRpcMethod("directoryPicker/list", EngineRpcMode.Unary, true),
        new EngineRpcMethod("directoryPicker/pick", EngineRpcMode.Unary, false),
        new EngineRpcMethod("workspace/archiveSession", EngineRpcMode.Unary, false),
        new EngineRpcMethod("workspace/create", EngineRpcMode.Unary, false),
        new EngineRpcMethod("workspace/delete", EngineRpcMode.Unary, false),
        new EngineRpcMethod("workspace/follow", EngineRpcMode.Stream, true),
        new EngineRpcMethod("workspace/insertBefore", EngineRpcMode.Unary, false),
        new EngineRpcMethod("workspace/insertSessionBefore", EngineRpcMode.Unary, false),
        new EngineRpcMethod("workspace/rename", EngineRpcMode.Unary, false),

        // dsh-api-workspace-files
        new EngineRpcMethod("workspaceFiles/changes", EngineRpcMode.Stream, true),
        new EngineRpcMethod("workspaceFiles/list", EngineRpcMode.Unary, true),
        new EngineRpcMethod("workspaceFiles/read", EngineRpcMode.Unary, true),
        new EngineRpcMethod("workspaceFiles/readAll", EngineRpcMode.Unary, true),
        new EngineRpcMethod("workspaceFiles/readBytes", EngineRpcMode.Unary, true),
        new EngineRpcMethod("workspaceFiles/readRelated", EngineRpcMode.Unary, true),
        new EngineRpcMethod("workspaceFiles/stat", EngineRpcMode.Unary, true),

        // dsh-client-file-upload
        new EngineRpcMethod("fileUploads/upload", EngineRpcMode.Unary, false),

        // dsh-command-feedback
        new EngineRpcMethod("sessionFeedback/record", EngineRpcMode.Unary, false),

        // dsh-commands
        new EngineRpcMethod("commands/execute", EngineRpcMode.Unary, false),
        new EngineRpcMethod("commands/list", EngineRpcMode.Unary, true),

        // dsh-cordis-host-runner
        new EngineRpcMethod("dynamicCordisRunner/getClientCode", EngineRpcMode.Unary, true),
        new EngineRpcMethod("dynamicCordisRunner/inventory", EngineRpcMode.Unary, true),
        new EngineRpcMethod("dynamicCordisRunner/invoke", EngineRpcMode.Unary, false),
        new EngineRpcMethod("dynamicCordisRunner/reportClientGuardFailure", EngineRpcMode.Unary, false),
        new EngineRpcMethod("dynamicCordisRunner/reportRenderFailure", EngineRpcMode.Unary, false),
        new EngineRpcMethod("dynamicCordisRunner/resolveInspectQuery", EngineRpcMode.Unary, true),
        new EngineRpcMethod("dynamicCordisRunner/resolveRequestRun", EngineRpcMode.Unary, true),
        new EngineRpcMethod("dynamicCordisRunner/runHostHalf", EngineRpcMode.Unary, false),
        new EngineRpcMethod("dynamicCordisRunner/settleUserRun", EngineRpcMode.Unary, false),
        new EngineRpcMethod("dynamicCordisRunner/stopFromPanel", EngineRpcMode.Unary, false),
        new EngineRpcMethod("dynamicCordisRunner/syncInspectManifest", EngineRpcMode.Unary, false),
        new EngineRpcMethod("dynamicCordisRunner/undefineFromPanel", EngineRpcMode.Unary, false),

        // dsh-goal
        new EngineRpcMethod("goals/clear", EngineRpcMode.Unary, false),
        new EngineRpcMethod("goals/complete", EngineRpcMode.Unary, false),
        new EngineRpcMethod("goals/create", EngineRpcMode.Unary, false),
        new EngineRpcMethod("goals/edit", EngineRpcMode.Unary, false),
        new EngineRpcMethod("goals/get", EngineRpcMode.Unary, true),
        new EngineRpcMethod("goals/pause", EngineRpcMode.Unary, false),
        new EngineRpcMethod("goals/resume", EngineRpcMode.Unary, false),

        // dsh-host-plugin-inventory
        new EngineRpcMethod("pluginInventory/list", EngineRpcMode.Unary, true),

        // dsh-llm
        new EngineRpcMethod("llm/discoverModels", EngineRpcMode.Unary, true),
        new EngineRpcMethod("llm/listConfigurableProviders", EngineRpcMode.Unary, true),
        new EngineRpcMethod("llm/listProviders", EngineRpcMode.Unary, true),

        // dsh-message-feedback
        new EngineRpcMethod("messageFeedback/delete", EngineRpcMode.Unary, false),
        new EngineRpcMethod("messageFeedback/list", EngineRpcMode.Unary, true),
        new EngineRpcMethod("messageFeedback/put", EngineRpcMode.Unary, false),

        // dsh-session-reference
        new EngineRpcMethod("sessionReferenceResolver/candidates", EngineRpcMode.Unary, true),

        // dsh-subagent
        new EngineRpcMethod("subagents/interruptByParent", EngineRpcMode.Unary, false),
        new EngineRpcMethod("subagents/list", EngineRpcMode.Unary, true),
        new EngineRpcMethod("subagents/prompt", EngineRpcMode.Unary, false),
    };

    /// <summary>Семейства имён, какие есть у движка: по ним видно, чего в списке не стало.</summary>
    public static IReadOnlyList<string> Namespaces =>
        Methods.Select(m => m.Endpoint.Split('/')[0]).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToList();

    /// <summary>Семейства 263 знакомых новых имён обеих линий — их 44, и это тоже посчитанный факт.</summary>
    public static IReadOnlyList<string> KnownAddedNamespaces =>
        KnownAdded.Select(n => n.Split('/')[0]).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToList();
    /// <summary>Только те методы, что ничего не меняют. Калитке телефона (этап F) нужны прежде всего они.</summary>
    public static IReadOnlyList<EngineRpcMethod> Reading =>
        Methods.Where(m => m.ReadOnly).ToList();

    /// <summary>
    /// ЧТО ПРОБА ОБЯЗАНА НАЙТИ У ДВИЖКА — каталог 84 имени минус одиннадцать снятых с надобности
    /// (73 имени). На 0.2.1 все 73 живы: четыре из одиннадцати снятых у неё ещё есть, но панель их
    /// больше не требует — замена `session/modelCatalog` на `models/catalog` идёт треком B.
    ///
    /// ⚠️ Проверяется ЖИВЬЁМ именно этот список, а не все 84: имя, которое панель не зовёт, не даёт
    /// права провалить пробу и объявить годный движок негодным. Зато пропажа НУЖНОГО имени —
    /// по-прежнему провал (см. `EngineRpcProbe`).
    /// </summary>
    public static IReadOnlyList<EngineRpcMethod> Required { get; } =
        Methods.Where(m => !Retired.Contains(m.Endpoint, StringComparer.Ordinal)).ToList();

    /// <summary>Сколько имён пробе обязательно (73 на замере 19.12.2026; было 77 на 0.2.1).</summary>
    public static int RequiredTotal => Required.Count;

    /// <summary>
    /// ЧЕГО У ДВИЖКА НЕТ ИЗ НУЖНОГО. Пусто — все нужные имена движок объявляет.
    /// </summary>
    public static IReadOnlyList<string> MissingRequired(IReadOnlyCollection<string> declared)
    {
        ArgumentNullException.ThrowIfNull(declared);

        var have = declared.ToHashSet(StringComparer.Ordinal);
        return Required.Select(m => m.Endpoint).Where(name => !have.Contains(name)).ToList();
    }

    /// СКОЛЬКО ИЗ ОДИННАДЦАТИ СНЯТЫХ С НАДОБНОСТИ ИМЁН ДВИЖОК БОЛЬШЕ НЕ ОБЪЯВЛЯЕТ. Ноль — движок
    /// 0.1.5 (все одиннадцать на месте); семь — 0.2.1; одиннадцать — 0.3.0. Провалом не является
    /// НИ ОДНО значение: панель этих имён не зовёт.
    /// </summary>
    public static IReadOnlyList<string> LostKnown(IReadOnlyCollection<string> declared)
    {
        ArgumentNullException.ThrowIfNull(declared);

        var have = declared.ToHashSet(StringComparer.Ordinal);
        return Retired.Where(name => !have.Contains(name)).ToList();
    }

    /// <summary>
    /// ИМЕНА, С КОТОРЫМИ ПАНЕЛЬ НЕ ЗНАКОМА ВООБЩЕ. Непустой список — провал пробы: поверхность
    /// движка изменилась, и панель обязана это заметить до людей, а не после.
    /// </summary>
    public static IReadOnlyList<string> UnknownAdded(IReadOnlyCollection<string> declared)
    {
        ArgumentNullException.ThrowIfNull(declared);

        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var method in Methods) known.Add(method.Endpoint);
        foreach (var name in KnownAdded) known.Add(name);

        return declared.Where(name => !known.Contains(name)).OrderBy(name => name, StringComparer.Ordinal).ToList();
    }

    /// <summary>Сколько знакомых новых имён движок действительно объявляет: 0 у 0.1.5, 67 из 263 у 0.2.1, 255 из 263 у 0.3.0.</summary>
    public static int KnownAddedPresent(IReadOnlyCollection<string> declared)
    {
        ArgumentNullException.ThrowIfNull(declared);

        var have = declared.ToHashSet(StringComparer.Ordinal);
        return KnownAdded.Count(name => have.Contains(name));
    }
}
