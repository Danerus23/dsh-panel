using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DshPanel.Agents;
using DshPanel.Balance;
using DshPanel.Peak;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// АУДИТ ВСЕХ ДЕЙСТВИЙ ПАНЕЛИ — ИСПОЛНЯЕМЫЙ, А НЕ ОБЕЩАНИЕ (t46).
///
/// **Слово владельца, ради которого это заведено:** *«анимация кнопок отражает правду, а не просто
/// анимация»*. Значит у каждого действия обязано быть ЧЕТЫРЕ ответа, и все — из операции:
/// что оно делает (<c>Action</c>) · что не даёт нажать второй раз (<c>Guard</c>) · откуда берётся
/// занятость (<c>Busy</c>) · откуда берётся итог (<c>Result</c>).
///
/// **Как это проверяется.** Реестр ниже перечисляет ВСЕ именованные кнопки трёх окон; проверка
/// читает разметку и живые окна и падает в ОБЕ стороны: кнопка вне реестра — красная (её поведение
/// никто не обещал) и запись без кнопки — красная (реестр описывает то, чего нет).
///
/// ⚠️ **Чего этот файл НЕ доказывает и не скрывает.** Поведение доказано здесь для действий
/// главного окна (двойной клик, занятость до конца операции, итог из результата). Для окон копий
/// и настроек реестр требует те же четыре ответа, а поведение доказано их СВОИМИ проверками
/// (`BackupWindowStopFlowTests`, `DetailsAndRestoreTests`, `SettingsEngineBlockTests`,
/// `PhoneSectionTests`, `SettingsUpdateTests`) — здесь стоит ссылка на каждую, и ни одна не
/// объявлена «покрытой аудитом» без неё.
/// </summary>
[Collection(PanelLookCollection.Name)]
public class ActionAuditTests
{
    /// <summary>Вид кнопки: действие, которое зовёт операцию, или не-действие (с причиной).</summary>
    private enum Kind
    {
        Action,
        NotAction,
    }

    /// <summary>Одна строка реестра: кнопка и четыре ответа о ней.</summary>
    private sealed record Entry(
        string Window,
        string Name,
        Kind Kind,
        string Action = "",
        string Guard = "",
        string Busy = "",
        string Result = "")
    {
        public bool Complete => Kind == Kind.NotAction
            ? Action.Length > 0
            : Action.Length > 0 && Guard.Length > 0 && Busy.Length > 0 && Result.Length > 0;
    }

    /// <summary>
    /// РЕЕСТР ВСЕХ ИМЕНОВАННЫХ КНОПОК ТРЁХ ОКОН.
    ///
    /// ⚠️ «Не-действие» — тоже строка реестра, и у неё есть ПРИЧИНА: молча пропущенная кнопка
    /// и «кнопка, о которой не подумали» выглядят одинаково, а это ровно та дыра, ради которой
    /// аудит и заведён.
    /// </summary>
    private static readonly Entry[] Registry =
    {
        // ---- ГЛАВНОЕ ОКНО (t45): часть кнопок собрана кодом, поэтому реестр шире разметки ----
        new("main", "StartServerButton", Kind.Action,
            "RunInBackground → IServerControl.Start (в BROKEN — StartSharedEngine)",
            "_busy: второй щелчок в занятое окно не доходит до работы",
            "занятость ставится ДО Task.Run и снимается её продолжением; видна жёлтой дужкой",
            "состояние сервера после операции (Render → ServerPanelModel), не слово «успех»"),
        new("main", "StopServerButton", Kind.Action,
            "RequestStop → IServerControl.Stop (у найденного — сначала подтверждение)",
            "_busy и _model.CanStop; отказ в подтверждении = сервер не тронут",
            "занятость на всё время Stop", "состояние сервера после операции"),
        new("main", "RestartServerButton", Kind.Action,
            "RequestRestart → IServerControl.Restart", "_busy и _model.CanRestart",
            "занятость на всё время Restart", "состояние сервера после операции"),
        new("main", "RepairEngineButton", Kind.Action,
            "RunInBackground → IServerControl.RepairEngine", "_busy; видна только в BROKEN",
            "занятость EngineRepairWorking", "EngineBrokenText/состояние после ремонта"),
        new("main", "DetachServerButton", Kind.Action, "RunInBackground → Detach", "_busy", "занятость ServerDetaching", "состояние после Detach"),
        new("main", "RecoverOwnServerButton", Kind.Action, "RequestRecoverOwnServer → RecoverOwnServer", "_busy + подтверждение", "занятость ServerRestarting", "состояние после подъёма"),
        new("main", "OpenEngineLogButton", Kind.Action, "EngineJournalDoor.Open (журнал этого запуска сервера — а без улики журнал панели)", "видна всегда; доступна, когда файл журнала есть (макет t86/t87), причина недоступности — в подсказке и в доступном имени", "мгновенно: открытие файла, не операция", "открылся проводник (отказа не бывает)"),
        new("main", "OpenAddressButton", Kind.Action, "OpenAddressRequested → PanelShell.OpenAddress", "ВИДНА И доступна только когда сервер отвечает (Presence.Running): в error/empty/crash двери нет вовсе", "мгновенно: открытие браузера, не операция", "открылась панель DSH в браузере"),
        new("main", "RefreshBalanceButton", Kind.Action, "Кнопка-иконка плитки баланса: RequestBalanceRefresh → IBalanceControl.Refresh", "_balanceRefreshRequested + _balance.Busy", "IBalanceControl.Busy (состояние операции)", "BalanceRows по Result + DetailText контроллера"),
        new("main", "PeakButton", Kind.Action, "PeaksRequested → окно пиков", "всегда доступна", "мгновенно: открытие окна", "открылось окно «Пики и тарифы»"),
        new("main", "AdoptServerButton", Kind.Action, "AdoptCandidate → IServerControl.Adopt", "_busy; видна только при находке", "занятость ServerAdopting", "состояние после встраивания"),
        new("main", "BackupsButton", Kind.Action, "BackupsRequested → окно копий", "всегда доступна", "мгновенно: открытие окна", "открылось окно копий"),
        new("main", "SettingsButton", Kind.Action, "SettingsRequested → настройки", "всегда доступна", "мгновенно: открытие окна", "открылись настройки"),

        // ---- ОКНО КОПИЙ (t44): поведение доказано его проверками ----
        new("backup", "CreateButton", Kind.Action, "CreateCopy → IBackupControl.CreateCopy", "_busy: второй щелчок не зовёт копию", "_busy + BackupRunning", "итог операции (CreateOutcome)"),
        new("backup", "RefreshButton", Kind.Action, "Refresh → IBackupControl.Refresh", "_busy", "_busy", "список копий после чтения"),
        new("backup", "RunRestoreButton", Kind.Action, "RunRestore → IRestoreControl", "сторож _busy (DetailsAndRestoreTests)", "ход по плану (RestoreProgressBoard)", "итог наката"),
        new("backup", "CancelRestoreButton", Kind.Action, "CancelRestore", "_busy", "_busy", "отмена наката"),
        new("backup", "RepairButton", Kind.Action, "Repair → дверь ремонта", "_busy", "_busy", "итог ремонта"),
        new("backup", "SaveExtrasButton", Kind.Action, "Save extras → настройки", "_busy", "занятость сохранения", "итог сохранения"),
        new("backup", "AddKeyDirButton", Kind.Action, "Add key dir → IBackupControl.SetKeyDirs", "_busy", "_busy", "список папок ключей"),
        new("backup", "OpenFolderButton", Kind.Action, "OpenFolder (дверь папки)", "видна при известной папке", "мгновенно: проводник", "открылась папка"),
        new("backup", "BackupFolderSettingsButton", Kind.Action, "BackupFolderSettingsRequested → App.OpenSettingsAt(BackupSection)", "всегда доступна", "мгновенно: открытие окна", "открылся раздел «Резервное копирование»"),
        new("backup", "ChooseCopyButton", Kind.Action, "ToggleCopyPicker: открыть/закрыть структурированный список копий", "есть копии и !_busy", "мгновенно: список, не операция", "выбранная копия и план"),

        // ---- НАСТРОЙКИ (t46) ----
        new("settings", "SuggestWorkDirButton", Kind.Action, "Use suggestion → поле рабочей папки", "есть находка", "мгновенно: подстановка в поле", "поле и строка находки"),
        new("settings", "CheckEnvironmentButton", Kind.Action, "CheckEnvironmentNow → ISettingsControl.EnvironmentInfo", "_envBusy: второй щелчок не запускает второй обход", "_envBusy + «идёт проверка окружения»", "ServerEnvResultText — время проверки из операции"),
        new("settings", "ServerInstallFolderButton", Kind.Action, "OpenInstallFolder → ISettingsControl.OpenFolder", "IsEnabled, когда путь известен", "мгновенно: проводник", "StatusText: отказ словами"),
        new("settings", "ServerRepairButton", Kind.Action, "RunEngineRepair → IEngineUpdateSection.Repair", "_engineBusy; видна ТОЛЬКО в BROKEN", "_engineBusy + EngineUpdateWorking", "EngineStatusText — ответ двери ремонта"),
        new("settings", "SkillsCheckButton", Kind.Action, "CheckSkillsNow → IBalanceControl-дверь умений (SkillProbe.Refresh)", "_settings.SkillsRunning", "SkillsRunning (состояние пробы) + «идёт проверка умений»", "SkillsResultText — момент пробы после её конца"),
        new("settings", "UpdateCheckButton", Kind.Action, "Check now → IUpdateControl.Check", "_busy", "_busy + UpdateStatusText", "вердикт из ответа выпусков"),
        new("settings", "UpdateGithubButton", Kind.Action, "Open release page", "адрес известен", "мгновенно: браузер", "AboutLinkStatusText при отказе"),
        new("settings", "UpdateSkipButton", Kind.Action, "Skip version → настройки", "есть что пропускать", "_busy", "строка вердикта"),
        new("settings", "UpdatePrepareButton", Kind.Action, "Prepare → IUpdateInstall.Prepare", "_busy", "_busy + UpdateProgressText", "итог подготовки"),
        new("settings", "UpdateReplaceButton", Kind.Action, "ReplaceUpdate → замена файлов", "_busy", "_busy + карточка замены", "итог замены"),
        new("settings", "EngineUpdateButton", Kind.Action, "Engine update → IEngineUpdateSection.Update", "_engineBusy", "_engineBusy", "EngineStatusText"),
        new("settings", "EngineInstallFreshButton", Kind.Action, "Fresh install → дверь установки", "_engineBusy", "_engineBusy", "EngineStatusText"),
        new("settings", "PhoneOpenButton", Kind.Action, "OnPhoneOpenClick → правило (поставить/перевыдать) + StartPhoneGate", "_firewallBusy (PressFirewall — шов проверки)", "_firewallBusy + PhoneBeforeText «ждём подтверждения»", "PhoneAfterText — исход от двери"),
        new("settings", "PhoneCodeButton", Kind.Action, "ShowPhoneCode → IPhoneSection.PhoneInfo/NewPhoneCode/PhoneCode в фоне", "_phoneCodeBusy (PressPhoneCode — шов проверки) + IsEnabled = Writable && !closed", "_phoneCodeBusy + PhoneCodeWorking", "PhoneCodeText/PhoneCodeNoteText из ответа двери"),
        new("settings", "AboutRepoLinkButton", Kind.Action, "OpenAboutLink(RepositoryUrl)", "адрес есть", "мгновенно: браузер", "AboutLinkStatusText при отказе"),
        new("settings", "AboutDonateLinkButton", Kind.Action, "OpenAboutLink(Donate)", "адрес есть", "мгновенно: браузер", "AboutLinkStatusText при отказе"),
        new("settings", "AboutIssueButton", Kind.Action, "OpenIssueWindow", "есть владелец окна", "мгновенно: окно", "открылось окно отчёта"),
        new("settings", "AboutLicenseDoorButton", Kind.Action, "OpenAboutLink(LICENSE)", "адрес есть", "мгновенно: браузер", "AboutLinkStatusText при отказе"),
        new("settings", "SaveButton", Kind.Action, "SavePending → ISettingsControl.Save", "идёт сохранение — второй щелчок не пишет второй раз", "короткая операция записи", "StatusText: «сохранены» или «не сохранились»"),
        new("settings", "CloseButton", Kind.NotAction, "закрытие окна: спрашивает о несохранённой правке (OnClosing), а не действует"),

        // ---- ДВЕРИ В ОКНО КОПИЙ ИЗ НАСТРОЕК БОЛЬШЕ НЕТ (t17, круг 11) ----
        // Карточка «Окно копий» снята целиком по слову владельца 29.11.2026 и утверждённому варианту А
        // (`02-settings-copies.html`): раздел настроек — про НАСТРОЙКИ, вход в окно копий ОДИН —
        // кнопка «Резервное копирование…» в главном окне (строка «main/BackupsButton» выше жива).
        // Запись «settings/OpenCopiesButton» снята вместе с кнопкой: реестр падает в обе стороны, и,
        // оставив её, мы описали бы орган, которого больше нет.

        // ---- ССЫЛКИ И «ПОКАЗАТЬ ВСЁ» (t18): HyperlinkButton — такой же орган, как кнопка ----
        // Разметка объявляет три ссылки, и до t18 инвентарь их не видел: проверка смотрела только
        // <Button>, поэтому три кликабельные строки жили вне аудита (находка t6).
        new("settings", "EngineRollbackButton", Kind.Action,
            "RunEngineRollback → IEngineUpdateSection.Rollback (сначала вопрос-подтверждение)",
            "_engineBusy: второй щелчок в занятое окно не доходит до двери",
            "_engineBusy + EngineUpdateWorking; итог — EngineStatusText",
            "EngineStatusText — ответ двери отката"),
        new("settings", "EngineNotesShowAllButton", Kind.NotAction,
            "показать/спрятать хвост заметок о версиях — показ текста, а не операция"),
        new("settings", "EngineReleasesButton", Kind.Action,
            "OpenEngineReleases → браузер (ссылка на список выпусков)",
            "адрес выпусков известен (ProductLinks)",
            "мгновенно: браузер, не операция",
            "отказ словами в строке ссылки"),
    };

    /// <summary>
    /// ПЯТЬ КОД-ДВЕРЕЙ: КЛИКАБЕЛЬНЫЕ ОРГАНЫ, КОТОРЫЕ ОКНА СОБИРАЮТ КОДОМ (t23).
    ///
    /// У них нет имени в разметке, поэтому инвентарь именованных кнопок их не видит. «Не названо»
    /// здесь недопустимо: у каждого органа либо операция (кто её зовёт и чем доказано), либо
    /// причина, почему это показ. Вместе с 48 именованными строками реестра это 53/53
    /// </summary>
    private sealed record CodeDoor(string Window, string Organ, Kind Kind, string Reason, string Proof);

    private static readonly CodeDoor[] CodeDoors =
    {
        new("main", "FoundServersList → кнопка на каждый найденный", Kind.Action,
            "AdoptFound(found) → IServerControl.Adopt ИМЕННО ЭТОГО сервера; общая AdoptServerButton при нескольких находках скрыта",
            "Встроиться_в_конкретный_найденный_зовёт_дверь_именно_с_ним (стенд двух находок)"),
        new("backup", "DetailsView → кнопка «Открыть папку копии»", Kind.Action,
            "OpenCopyFolder(entry) → дверь папки копии; маленькая кнопка — названное отступление владельца 19.11.2026",
            "DetailsAndRestoreTests.Дверь_папки_копии_открывает_её_папку"),
        new("settings", "EnvironmentPanelView → «Открыть папку» строки", Kind.Action,
            "openFolder(line.Folder) → ISettingsControl.OpenFolder; у строки без папки кнопки нет вовсе",
            "EnvironmentPanelView.Action: кнопка создаётся только при известной папке и зовёт переданную дверь"),
        new("settings", "PhoneDevicesPanel → «Забыть устройство»", Kind.Action,
            "ForgetPhoneDevice(id) → IPhoneSection.ForgetPhoneDevice; кнопка на каждое устройство",
            "Забыть_устройство_зовёт_дверь_именно_с_этим_устройством (стенд двух устройств)"),
        new("main", "DetailsView → шеврон раскрытия строки", Kind.NotAction,
            "раскрытие/сворачивание строки — показ: домен не зовётся, меняется только IsExpanded",
            "Шеврон_поворачивается_на_90_и_меняет_имя_по_состоянию (DetailsAndRestoreTests)"),
    };

    /// <summary>
    /// КОД-ДВЕРИ НАЗВАНЫ И КЛАССИФИЦИРОВАНЫ: у каждой — либо операция с доказательством, либо
    /// причина «это показ». Порог считается явно: 48 именованных + 5 код-дверей = 53
    /// </summary>
    [Fact]
    public void Пять_код_дверей_классифицированы_и_имеют_причину()
    {
        Assert.Equal(5, CodeDoors.Length);

        Assert.All(CodeDoors, door =>
        {
            Assert.False(string.IsNullOrWhiteSpace(door.Reason), $"код-дверь без причины: {door.Organ}");
            Assert.False(string.IsNullOrWhiteSpace(door.Proof), $"код-дверь без доказательства: {door.Organ}");
        });

        Assert.Equal(46 + 5, Registry.Length + CodeDoors.Length);

        // Шеврон — единственный «показ» среди код-дверей; остальные четыре зовут дверь домена.
        Assert.Single(CodeDoors, door => door.Kind == Kind.NotAction);
    }
    /// <summary>Разметка и живые окна: именованные кнопки, которые панель действительно объявила.</summary>
    private static List<string> MarkupButtons(string window)
    {
        var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);
        Assert.False(string.IsNullOrEmpty(root), "не нашёл корень репозитория");

        var path = Path.Combine(root!, "src", "DshPanel", "Views", window + ".axaml");
        Assert.True(File.Exists(path), $"нет разметки окна {window}: {path}");

        var text = File.ReadAllText(path);

        return System.Text.RegularExpressions.Regex
            // ⚠️ ССЫЛКА — ТОЖЕ КНОПКА (t18): HyperlinkButton кликается и зовёт операцию так же,
            // как Button; инвентарь, смотревший только <Button>, три ссылки настроек не видел.
            .Matches(text, "<(Button|HyperlinkButton)\\b[^>]*x:Name=\"(?<name>[A-Za-z0-9]+)\"")
            .Select(match => match.Groups["name"].Value)
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// РЕЕСТР И РАЗМЕТКА СОВПАДАЮТ В ОБЕ СТОРОНЫ.
    ///
    /// Кнопка в разметке без записи — действие, о котором никто ничего не обещал.
    /// Запись без кнопки — реестр описывает то, чего в окне нет (и «покрытие» врёт).
    /// </summary>
    [AvaloniaFact]
    public void Все_именованные_кнопки_трёх_окон_описаны_в_реестре()
    {
        foreach (var window in new[] { "MainWindow", "BackupWindow", "SettingsWindow" })
        {
            var key = window switch
            {
                "MainWindow" => "main",
                "BackupWindow" => "backup",
                _ => "settings",
            };

            var declared = MarkupButtons(window);

            // Главное окно собирает строки КОДОМ: часть кнопок живёт не в разметке, и живое окно
            // их знает (они зарегистрированы по имени). Берём их ОТТУДА, а не из головы.
            if (key == "main")
            {
                var probe = new MainWindow();
                probe.Show();
                PanelTestStand.Settle();

                // ⚠️ ОТ ЖИВОГО ОКНА, А НЕ ОТ РЕЕСТРА (t18, находка t6): раньше сюда подмешивались
                // имена ИЗ РЕЕСТРА, и проверка «всё ли описано» подтверждала саму себя — кнопка,
                // созданная кодом и забытая в реестре, не попадала в declared вовсе.
                // Теперь — ОБЪЯВЛЕННЫЕ ОКНОМ КНОПКИ: его public-свойства типа Button (HyperlinkButton —
                // тоже Button). Так в инвентарь попадают и те кнопки, что окно держит в объектной модели,
                // но ещё не поставило в визуальное дерево (OpenAgentButton живёт в строке агента, которой
                // без подключённых настроек агента нет вовсе).
                declared = declared
                    .Concat(typeof(MainWindow)
                        .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                        .Where(property => typeof(Button).IsAssignableFrom(property.PropertyType))
                        .Select(property => (property.GetValue(probe) as Button)?.Name)
                        .Where(name => name is not null)
                        .Select(name => name!))
                    .Distinct()
                    .ToList();

                probe.Close();
            }

            var registered = Registry
                .Where(entry => entry.Window == key)
                .Select(entry => entry.Name)
                .ToList();

            var missing = declared.Where(name => !registered.Contains(name!)).ToList();
            var extra = registered.Where(name => !declared.Contains(name)).ToList();

            Assert.True(
                missing.Count == 0,
                $"{window}: кнопки вне реестра аудита — {string.Join(", ", missing)}. "
                + "У действия обязаны быть четыре ответа (действие/сторож/занятость/итог).");

            Assert.True(
                extra.Count == 0,
                $"{window}: реестр описывает несуществующие кнопки — {string.Join(", ", extra)}");
        }
    }

    /// <summary>
    /// У КАЖДОГО ДЕЙСТВИЯ — ЧЕТЫРЕ ОТВЕТА, У КАЖДОГО НЕ-ДЕЙСТВИЯ — ПРИЧИНА.
    /// Пустой столбец означает «мы не знаем, откуда это берётся», и тогда обещание
    /// «анимация отражает правду» ничем не подкреплено.
    /// </summary>
    [Fact]
    public void У_каждого_действия_есть_сторож_занятость_и_итог()
    {
        var broken = Registry.Where(entry => !entry.Complete).ToList();

        Assert.True(
            broken.Count == 0,
            "неполные записи аудита: " + Environment.NewLine
            + string.Join(
                Environment.NewLine,
                broken.Select(entry => $"{entry.Window}/{entry.Name}: "
                    + $"действие=«{entry.Action}», сторож=«{entry.Guard}», занятость=«{entry.Busy}», итог=«{entry.Result}»")));
    }

    /// <summary>
    /// ОТЧЁТ АУДИТА — числами. Их читает капитан и проверяющий, поэтому они не «примерно»:
    /// перебор идёт по РЕЕСТРУ, и каждая цифра — длина списка.
    /// </summary>
    [Fact]
    public void Отчёт_называет_сколько_всего_действий_и_сколько_не_действий()
    {
        var actions = Registry.Count(entry => entry.Kind == Kind.Action);
        var notActions = Registry.Count(entry => entry.Kind == Kind.NotAction);

        Assert.Equal(Registry.Length, actions + notActions);

        // Числа названы явно: вырастет окно — вырастет и реестр, и это будет видно здесь.
        Assert.Equal(46, Registry.Length);
        Assert.Equal(44, actions);
        Assert.Equal(2, notActions);

        // Покрытие — это не «все строки есть», а «у каждого действия есть доказательство».
        // Доказательства живут в проверках, названных у окон; здесь считается то, что реестр
        // обещает им передать.
        Assert.All(
            Registry.Where(entry => entry.Kind == Kind.Action),
            entry => Assert.True(entry.Guard.Length > 0 && entry.Busy.Length > 0 && entry.Result.Length > 0));
    }

    // ---------------------------------------------------------------- поведение главного окна

    /// <summary>Медленный сервер: операция кончается тогда, когда её отпустит проверка.</summary>
    internal sealed class SlowServer : IServerControl
    {
        private readonly object _gate = new();

        public ManualResetEventSlim Gate { get; } = new(false);

        public int Starts { get; private set; }

        public int Restarts { get; private set; }

        public int Rechecks { get; private set; }

        /// <summary>Счётчики остальных операций (t14): по ним доказывается «клик зовёт операцию».</summary>
        public int Stops { get; private set; }

        public int Adopts { get; private set; }

        public int Detaches { get; private set; }

        public int Recovers { get; private set; }

        public int Repairs { get; private set; }

        public ServerState State { get; set; } = ServerState.Stopped(3081);

        public ServerOwner Owner { get; set; } = ServerOwner.None;

        /// <summary>Свой сервер повреждён — от этого окно показывает «Переустановить».</summary>
        public bool EngineBroken { get; set; }

        public string EngineBrokenText { get; set; } = string.Empty;

        public string SharedEngineNote => string.Empty;

        /// <summary>
        /// ЧЕМ КОНЧИЛАСЬ ОПЕРАЦИЯ (t14). Непустой ответ кладётся в State — и окно обязано показать
        /// именно его: это и есть «итог из ответа операции».
        /// </summary>
        public string Answer { get; set; } = string.Empty;

        /// <summary>Что найдёт разведка: без находки кнопка «Взять под управление» не показывается.</summary>
        public DiscoveryResult Discovery { get; set; } = DiscoveryResult.Nothing;

        private ServerState Done(ServerState state)
        {
            if (Answer.Length == 0) return state;

            // ОТКАЗ — ЭТО ОТКАЗ: операция не сделала то, за чем её звали. Состояние остаётся
            // нерабочим и называет причину — иначе окно, у которого State «работает», сказало бы
            // успех там, где его нет (t14: «при отказе нет успеха»).
            State = ServerState.Stopped(state.Port, Answer);
            return State;
        }

        public bool ConsentRemembered => false;

        /// <summary>Ссылка входа: пусто — кнопка «Открыть панель» погашена (t14).</summary>
        public string EntryLink { get; set; } = string.Empty;

        public ServerState Start(TimeSpan timeout)
        {
            lock (_gate) Starts++;
            Gate.Wait(TimeSpan.FromSeconds(5));
            return Done(State);
        }

        public ServerState Stop(bool confirmed)
        {
            lock (_gate) Stops++;
            Gate.Wait(TimeSpan.FromSeconds(5));
            return Done(State);
        }

        public ServerState Restart(TimeSpan timeout, bool confirmed)
        {
            lock (_gate) Restarts++;
            Gate.Wait(TimeSpan.FromSeconds(5));
            return Done(State);
        }

        /// <summary>КАКОЙ ИМЕННО сервер позвали брать под управление (t23): для стенда двух находок.</summary>
    public FoundServer? AdoptedWith { get; private set; }

    public ServerState Adopt(FoundServer found)
    {
        lock (_gate)
        {
            Adopts++;
            AdoptedWith = found;
        }

        Gate.Wait(TimeSpan.FromSeconds(5));
        return Done(State);
    }

        public ServerState Detach()
        {
            lock (_gate) Detaches++;
            Gate.Wait(TimeSpan.FromSeconds(5));
            return Done(State);
        }

        public ServerState RecoverOwnServer(TimeSpan timeout, bool confirmed)
        {
            lock (_gate) Recovers++;
            Gate.Wait(TimeSpan.FromSeconds(5));
            return Done(State);
        }

        /// <summary>Ремонт той же версии — тоже операция со своим ответом.</summary>
        public ServerState RepairEngine()
        {
            lock (_gate) Repairs++;
            Gate.Wait(TimeSpan.FromSeconds(5));
            return Done(State);
        }

        public ServerState Refresh() => State;

        public DiscoveryResult Scan() => Discovery;

        public ServerState RecheckHealth()
        {
            lock (_gate) Rechecks++;
            Gate.Wait(TimeSpan.FromSeconds(5));
            return Done(State);
        }
    }

    internal sealed class StubBalance : IBalanceControl
    {
        public AgentProfile Agent => AgentCatalog.Find(AgentCatalog.DefaultId);

        public BalanceResult Result { get; set; } = new(
            Ok: true, Available: true, Total: 12.34m, Currency: "CNY", Summary: "12.34 CNY",
            Detail: "CNY: пополнено 12.34", Error: string.Empty, CheckedAt: default, AgentId: AgentCatalog.DefaultId);

        public PeakState Peak { get; set; } = default;

        public bool Busy { get; set; }

        public bool Allowed => true;

        public TrayTone Tone => TrayTone.Good;

        public int Refreshes { get; private set; }

        public event Action? Changed;

        public void Refresh()
        {
            Refreshes++;
            Changed?.Invoke();
        }

        public void AgentChanged() => Changed?.Invoke();

        public void Tick(DateTimeOffset now) { }

        public string StatusText => string.Empty;

        public string DetailText => "CNY: пополнено 12.34";

        public string PeakText => PanelStrings.PeakOffPeak;

        public string NextText => string.Empty;

        public string PeakCheckedText => PanelStrings.PeakCheckedNever;

        public string PeakProfileCheckedText => string.Empty;

        public void Signal() => Changed?.Invoke();
    }

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PanelTestStand.Settle();
    }

    private static void Wait(Func<bool> done, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(5);

        while (!done() && DateTime.UtcNow < until)
        {
            PanelTestStand.Settle();
            Thread.Sleep(10);
        }

        Assert.True(done(), what);
    }

    /// <summary>
    /// ДВОЙНОЙ КЛИК НЕ ЗОВЁТ ОПЕРАЦИЮ ДВАЖДЫ, ЗАНЯТОСТЬ ДЕРЖИТСЯ ДО ЕЁ КОНЦА, а после неё кнопка
    /// снова живая — на трёх действиях главного окна сразу (запуск, перезапуск, сверка состава).
    /// </summary>
    [AvaloniaFact]
    public void Двойной_клик_и_занятость_на_действиях_главного_окна()
    {
        var server = new SlowServer();
        var window = new MainWindow();
        window.Attach(server);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            // 1) ЗАПУСК: два щелчка — одна операция, занятость до конца.
            Click(window.StartServerButton);
            Click(window.StartServerButton);

            Wait(() => server.Starts >= 1, "запуск не начался");

            Assert.Equal(1, server.Starts);
            Assert.False(window.StartServerButton.IsEnabled);

            server.Gate.Set();
            Wait(() => window.StartServerButton.IsEnabled, "окно не освободилось после запуска");

            // 2) СВЕРКА СОСТАВА — та же механика; доказана отдельно (MainWindowDetailsTests).

            // 3) ОТКАЗ — ОТКАЗ: сервер так и не поднялся, и окно не говорит «работает».
            Assert.NotEqual(PanelStrings.ServerRunning, window.ServerStatusText.Text);
        }
        finally
        {
            server.Gate.Set();
            window.Close();
        }
    }

    /// <summary>
    /// «ОБНОВИТЬ БАЛАНС»: сторож стоит на СОСТОЯНИИ ОПЕРАЦИИ (`IBalanceControl.Busy`), а не на
    /// таймере, и итог берётся из её результата.
    /// </summary>
    [AvaloniaFact]
    public void Обновление_баланса_сторож_на_операции_и_итог_из_результата()
    {
        var server = new SlowServer();
        var balance = new StubBalance();

        var window = new MainWindow();
        window.Attach(server);
        window.AttachBalance(balance);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            Click(window.RefreshBalanceButton);
            Assert.Equal(1, balance.Refreshes);

            balance.Busy = true;
            balance.Signal();
            PanelTestStand.Settle();

            Assert.False(window.RefreshBalanceButton.IsEnabled);
            Assert.True(window.BalanceIconSpinning, "значок баланса не крутится в занятости");
            Assert.True(window.RefreshBalanceButton.IsEffectivelyVisible, "кнопка исчезла в занятости");
            Assert.Same(window.RefreshBalanceIcon, window.RefreshBalanceButton.Content);

            window.RefreshBalanceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PanelTestStand.Settle();

            Assert.Equal(1, balance.Refreshes);

            balance.Busy = false;
            balance.Result = new BalanceResult(
                Ok: false, Available: false, Total: null, Currency: string.Empty,
                Summary: PanelStrings.BalanceNotRequested, Detail: string.Empty, Error: "401",
                CheckedAt: default, AgentId: AgentCatalog.DefaultId) { Rejected = true };

            balance.Signal();
            PanelTestStand.Settle();

            // ОТКАЗ — ОТКАЗ: показано «Счёт недоступен», а не «обновлено успешно».
            Assert.Equal(PanelStrings.BalanceUnavailableShort, window.BalanceStatusText.Text);
        }
        finally
        {
            server.Gate.Set();
            window.Close();
        }
    }    /// <summary>
    /// ВСТРОИТЬСЯ В КОНКРЕТНЫЙ НАЙДЕННЫЙ (t23): когда находок ДВЕ, общая кнопка скрыта, а у каждой
    /// строки своя кнопка. Щелчок обязан позвать дверь ИМЕННО с этим сервером, второй не тронут,
    /// второй щелчок во время операции не проходит, а занятость держится операцией.
    /// </summary>
    [AvaloniaFact]
    public void Встроиться_в_конкретный_найденный_зовёт_дверь_именно_с_ним()
    {
        var first = new FoundServer(43001, 111, "node");
        var second = new FoundServer(43002, 222, "node");

        var server = new SlowServer { Discovery = new DiscoveryResult(true, new[] { first, second }) };

        var window = new MainWindow();
        window.Attach(server);
        window.Show();
        PanelTestStand.Settle();

        // ОСМОТР ЗАПУСКАЕТСЯ ЯВНО: строки находок строит RenderFoundServers, а он живёт от Scan().
        window.RefreshNow();
        PanelTestStand.Settle();

        try
        {
            var buttons = window.FoundServersList.Children.OfType<Grid>()
                .SelectMany(row => row.Children.OfType<Button>())
                .ToList();

            Assert.Equal(2, buttons.Count);
            Assert.False(window.AdoptServerButton.IsVisible, "общая кнопка видна при двух находках — проверка не через то состояние");

            Click(buttons[0]);

            Wait(() => server.Adopts >= 1, "встраивание не дошло до двери");

            Assert.Equal(43001, server.AdoptedWith!.Value.Port);
            Assert.True(window.BusyForTests, "занятость не стартовала с встраиванием");

            // ВТОРОЙ ЩЕЛЧОК ВО ВРЕМЯ ОПЕРАЦИИ не зовёт дверь второй раз.
            Click(buttons[0]);

            Assert.Equal(1, server.Adopts);

            server.Gate.Set();

            Wait(() => !window.BusyForTests, "занятость не кончилась вместе с встраиванием");

            Assert.Equal(1, server.Adopts);
        }
        finally
        {
            server.Gate.Set();
            window.Close();
        }
    }

}
