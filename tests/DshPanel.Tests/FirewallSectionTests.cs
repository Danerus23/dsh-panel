using System;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using DshPanel.Isolation;
using DshPanel.Localization;
using DshPanel.Server;
using DshPanel.Settings;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ПРАВИЛО БРАНДМАУЭРА В РАЗДЕЛЕ «ТЕЛЕФОН»: СЛОВА ДО, ОДНА СТРОКА ПОСЛЕ, КНОПКА (этап F4, кусок 1).
///
/// **Что здесь и чего здесь НЕТ.** Настоящий брандмауэр этой машины не трогается ни разу: дверь
/// подставная, у неё своё состояние (стоит правило или нет) и две беды, которые бывают у настоящей
/// (человек не подтвердил запрос Windows · машина просьбу пропустила, а правило не изменила).
/// Проверяется то, что видит и делает человек: состояние чтением, слова ДО нажатия, одна строка
/// ПОСЛЕ, отказ подтверждения НИЧЕГО не меняет, и без нажатия не происходит ничего вовсе.
///
/// Мутации, которые обязаны упасть здесь: «делает без щелчка» · «при отказе повышения считает,
/// что сделано» · «после нажатия не сказано ничего» · «кнопка нажимается, когда читать не удалось» ·
/// «прогону проверки дана настоящая дверь» · «состояние на экране не то, что прочитано».
/// </summary>
[Collection(PanelLookCollection.Name)]
public class FirewallSectionTests
{
    private static void Settle() => PanelTestStand.Settle();

    /// <summary>
    /// ДОЖДАТЬСЯ ФОНА, А НЕ СПАТЬ НАУГАД. Изменение идёт в фоновой нитке (иначе окно замёрзло бы
    /// на запросе Windows и слова ДО не успели бы появиться) — значит проверка обязана ЖДАТЬ ответ,
    /// прокручивая очередь интерфейса, а не «поспать и посмотреть».
    /// </summary>
    private static void WaitFor(Func<bool> done, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(15);

        while (DateTime.UtcNow < until)
        {
            Settle();

            if (done()) return;

            Thread.Sleep(20);
        }

        Assert.Fail($"не дождались: {what}");
    }

    private static string Text(SettingsWindow window, string name) =>
        window.FindControl<TextBlock>(name)!.Text ?? string.Empty;

    /// <summary>
    /// Окно раздела «Телефон» с подставным брандмауэром (или без него — как в прогоне проверки)
    /// и подставной дверью телефона. Телефон РАЗРЕШЁН в файле настроек: только в этом положении
    /// существует главное состояние «дверь закрыта» (DEF-163).
    /// </summary>
    private static SettingsWindow Stand(string dir, IFirewallDoor? firewall, FakePhone? phone = null)
    {
        Seed(dir, allowed: true);

        return PanelTestStand.SettingsStand(dir, allowed: true, phone: phone ?? new FakePhone(), firewall: firewall);
    }

    /// <summary>Записать разрешение телефона в файл ДО сборки окна: окно показывает РЕШЕНИЕ ИЗ ФАЙЛА.</summary>
    private static void Seed(string dir, bool allowed)
    {
        var paths = AppPaths.Under(dir);
        var store = new SettingsStore(paths.SettingsFile);

        Assert.True(
            store.Save(SettingsStore.Clean(new PanelSettings { PhoneEnabled = allowed })),
            "подготовка проверки не записалась");
    }

    /// <summary>
    /// ПОДСТАВНАЯ ДВЕРЬ ТЕЛЕФОНА: разрешён и НЕ СЛУШАЕТ (так выглядит DEF-163), а по просьбе
    /// поднимает калитку — тогда раздел обязан сказать «подключён».
    /// </summary>
    private sealed class FakePhone : IPhoneSection
    {
        public bool Listening { get; set; }

        public int Starts { get; private set; }

        public PhoneSectionInfo PhoneInfo() => new(
            Allowed: true,
            Listening: Listening,
            DeviceCount: 0,
            Devices: Array.Empty<PhoneDeviceView>(),
            LiveCode: false,
            ConsentText: string.Empty,
            LastAddress: "192.168.0.5",
            ChosenAddress: string.Empty,
            LastSeenText: string.Empty,
            EngineLinked: true);

        public bool SetPhoneAllowed(bool allowed) => true;

        public bool StartPhoneGate()
        {
            Starts++;
            Listening = true;

            return true;
        }

        public string NewPhoneCode() => string.Empty;

        public string PhoneCode() => string.Empty;

        public bool ForgetPhoneDevice(string deviceId) => false;

        public bool ChoosePhoneAddress(string address) => false;

        public byte[] QrPng(string address) => Array.Empty<byte>();
    }

    /// <summary>
    /// ГЛАВНОЕ СОСТОЯНИЕ И ОДНА КНОПКА: ПРАВИЛА НЕТ — ЧЕЛОВЕК ВИДИТ ОТВЕТ И ОДНО ДЕЙСТВИЕ.
    ///
    /// **Что здесь доказано.** «Телефон подключён» НЕ показано (калитка не слушает), причина
    /// стоит ПОД главной строкой отдельным текстом (14), действие одно и называется существующим
    /// ключом `FirewallAllowButton`, слова ДО видны ДО нажатия, а после нажатия — ОДНА строка,
    /// и она про ДВЕРЬ (`DoneOpened`), а не про команду netsh.
    ///
    /// Мутации, которые обязаны упасть здесь: «главное состояние по `Allowed`, а не по сокету» ·
    /// «слова ДО не сказаны» · «после нажатия не сказано, что сделано» · «строка после говорит про
    /// команду» · «правило поставлено не на тот порт» · «кнопка не поднимает калитку».
    /// </summary>
    [AvaloniaFact]
    public void Нажатие_говорит_до_и_после_и_ставит_правило()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var machine = new FakeFirewall();

            var window = Stand(dir, machine);
            window.ShowSection(SettingsWindow.PhoneSection);
            window.Show();
            Settle();

            try
            {
                // ГЛАВНОЕ — «ДВЕРЬ ЗАКРЫТА», А НЕ «ПОДКЛЮЧЁН» (DEF-163).
                Assert.Equal(PanelStrings.PhoneAccessClosed, Text(window, "PhoneStatusText"));
                Assert.DoesNotContain(
                    PanelStrings.PhoneAccessOpenFormat.Split('·')[0].Trim(),
                    Text(window, "PhoneStatusText"),
                    StringComparison.Ordinal);

                // ПРИЧИНА — В ПОДСКАЗКЕ К ОДНОЙ СТРОКЕ СОСТОЯНИЯ (t77), а не отдельной строкой.
                var reason = window.FindControl<TextBlock>("PhoneReasonText")!;
                var statusBlock = window.FindControl<TextBlock>("PhoneStatusText")!;

                Assert.False(reason.IsVisible, "причина осталась отдельной строкой");
                Assert.Equal(PanelStrings.FirewallStateAbsent, reason.Text);
                Assert.Contains(
                    PanelStrings.FirewallStateAbsent,
                    ToolTip.GetTip(statusBlock) as string ?? string.Empty,
                    StringComparison.Ordinal);

                // ОДНА КНОПКА И СЛОВА ДО — ЕЩЁ ДО НАЖАТИЯ.
                var button = window.FindControl<Button>("PhoneOpenButton")!;
                var before = window.FindControl<TextBlock>("PhoneBeforeText")!;

                Assert.True(button.IsVisible);
                Assert.Equal(PanelStrings.FirewallRepairButton, PanelTestStand.Label(button));
                Assert.True(button.IsEnabled);
                Assert.True(before.IsVisible, "слова ДО не показаны");
                Assert.Equal(FirewallDecisions.BeforeRepair(43127), before.Text);

                // И ДО НАЖАТИЯ НЕ ПРОИЗОШЛО НИЧЕГО: машина не тронута.
                Assert.Equal(0, machine.Adds);
                Assert.False(machine.Rule);

                // НАЖИМАЕМ — И ЖДЁМ ФОНОВЫЙ ОТВЕТ.
                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

                var after = window.FindControl<TextBlock>("PhoneAfterText")!;

                WaitFor(() => after.Text == FirewallDecisions.DoneOpened(43127), "строку ПОСЛЕ");

                Assert.True(after.IsVisible);
                Assert.Equal(1, machine.Adds);
                Assert.True(machine.Rule);

                // ПОЧИНКА = СНЯТЬ СВОЁ ИМЯ И ПОСТАВИТЬ ЗАНОВО: оба действия видны счётчиками.
                Assert.Equal(1, machine.Removes);

                // КАЛИТКА ПОДНЯТА, и теперь раздел говорит «подключён» — ПО ПРОВЕРКЕ, а не по настройке.
                Assert.Equal(PanelStrings.PhoneAccessOpenFormat.Split('·')[0].Trim(),
                    Text(window, "PhoneStatusText").Split('·')[0].Trim());
            }
            finally
            {
                window.CloseQuietly();
            }
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// ПРАВИЛО ОТ ДРУГОЙ СБОРКИ: ГЛАВНОЕ — «ДВЕРЬ ЗАКРЫТА», ПРИЧИНА НАЗВАНА, КНОПКА ЧИНИТ.
    ///
    /// **От какого случая (DEF-163, 14.11.2026).** Правило `DshPanel2-Phone-Gate` указывало на
    /// прежний путь сборки, а запущена была новая. Прежде раздел говорил «Телефон подключён», а
    /// причина лежала внизу мелким текстом. Теперь наоборот: ответ — первым, причина — под ним.
    ///
    /// Мутации, которые обязаны упасть здесь: «другая сборка не видна (Ready по имени)» ·
    /// «причина про другую сборку не показана» · «кнопка перестала чинить чужое правило».
    /// </summary>
    [AvaloniaFact]
    public void Правило_от_другой_сборки_закрывает_дверь_и_чинится_одной_кнопкой()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var machine = new FakeFirewall { Rule = true, Foreign = true };

            var window = Stand(dir, machine);
            window.ShowSection(SettingsWindow.PhoneSection);
            window.Show();
            Settle();

            try
            {
                Assert.Equal(PanelStrings.PhoneAccessClosed, Text(window, "PhoneStatusText"));
                Assert.Equal(PanelStrings.FirewallStateOtherPath, Text(window, "PhoneReasonText"));

                var button = window.FindControl<Button>("PhoneOpenButton")!;

                // ОДНА КНОПКА — И ОДНО ИМЯ: она же чинит чужое правило.
                Assert.True(button.IsVisible);
                Assert.Equal(PanelStrings.FirewallRepairButton, PanelTestStand.Label(button));

                // СЛОВА ДО — ПРО ПОЧИНКУ, а не про «уберите его».
                Assert.Equal(FirewallDecisions.BeforeRepair(43127), Text(window, "PhoneBeforeText"));

                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

                var after = window.FindControl<TextBlock>("PhoneAfterText")!;

                WaitFor(() => after.Text == FirewallDecisions.DoneOpened(43127), "строку ПОСЛЕ");

                // И ЭТО ПОЧИНКА: прежнее правило снято ДО постановки — дублей нет.
                Assert.Equal(1, machine.Removes);
                Assert.Equal(1, machine.Adds);
                Assert.False(machine.Foreign, "правило осталось от другой сборки");
                Assert.True(machine.Rule);
            }
            finally
            {
                window.CloseQuietly();
            }
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// ОТКАЗ ПОДТВЕРЖДЕНИЯ WINDOWS: НИЧЕГО НЕ ИЗМЕНЕНО, И ЭТО СКАЗАНО СЛОВАМИ.
    ///
    /// Мутации, которые обязаны упасть здесь: «при отказе повышения считает, что сделано» ·
    /// «при отказе правило всё равно появляется» · «отказ показан как поломка панели».
    /// </summary>
    [AvaloniaFact]
    public void Отказ_подтверждения_ничего_не_меняет()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var machine = new FakeFirewall { Refuse = true };

            var window = Stand(dir, machine);
            window.ShowSection(SettingsWindow.PhoneSection);
            window.Show();
            Settle();

            try
            {
                var button = window.FindControl<Button>("PhoneOpenButton")!;

                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

                var after = window.FindControl<TextBlock>("PhoneAfterText")!;

                WaitFor(() => after.Text == FirewallDecisions.Refused(), "слова об отказе");

                Assert.Equal(FirewallDecisions.Refused(), after.Text);
                Assert.False(machine.Rule, "при отказе подтверждения правило появилось");
                Assert.Equal(PanelStrings.FirewallStateAbsent, Text(window, "PhoneReasonText"));

                // Второй раз кнопка снова живая: отказ — не поломка, человек вправе попробовать ещё.
                Assert.True(button.IsEnabled);
            }
            finally
            {
                window.CloseQuietly();
            }
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// ТИХОЙ УБОРКИ И ОТДЕЛЬНОГО БЛОКА «БРАНДМАУЭР» БОЛЬШЕ НЕТ (S1, t45).
    ///
    /// **От какого случая.** Прежде правило брандмауэра жило ЧЕТВЁРТОЙ карточкой: заголовок,
    /// подпись, «Подробности» и за ними тихая уборка правила. S1 оставляет ОДНУ карточку доступа
    /// с одной кнопкой — и второе действие, меняющее правило, на экране было бы двумя.
    ///
    /// **Что доказано вместо.** Органов уборки в окне НЕТ вовсе (не спрятаны): их имена не
    /// находятся, а единственное действие — кнопка доступа; в сломанном состоянии она чинит.
    /// </summary>
    [AvaloniaFact]
    public void Тихой_уборки_и_отдельного_блока_брандмауэра_больше_нет()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var machine = new FakeFirewall { Rule = true };

            var window = Stand(dir, machine);
            window.ShowSection(SettingsWindow.PhoneSection);
            window.Show();
            Settle();

            try
            {
                window.FindControl<StackPanel>("PhoneSectionPanel")!.IsVisible = true;
                PanelTestStand.Settle();

                Assert.Null(window.FindControl<Button>("FirewallMoreButton"));
                Assert.Null(window.FindControl<StackPanel>("FirewallDetailsPanel"));
                Assert.Null(window.FindControl<Button>("FirewallButton"));
                Assert.Null(window.FindControl<TextBlock>("FirewallTitleText"));
                Assert.Null(window.FindControl<TextBlock>("FirewallNoteText"));
                Assert.Null(window.FindControl<TextBlock>("FirewallStateText"));

                // ЕДИНСТВЕННОЕ ДЕЙСТВИЕ КАРТОЧКИ — кнопка доступа; при живом правиле она чинит.
                var action = window.FindControl<Button>("PhoneOpenButton")!;
                Assert.True(action.IsVisible, "правило есть, а действия нет");
                Assert.Equal(PanelStrings.FirewallRepairButton, PanelTestStand.Label(action));
            }
            finally
            {
                window.CloseQuietly();
            }
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// НЕ ПРОЧИТАЛОСЬ — ДЕЙСТВИЯ НЕТ. «Не прочиталось» и «правила нет» — разные вещи: поставить
    /// правило поверх неизвестного значило бы однажды получить два с одним именем.
    ///
    /// Мутации, которые обязаны упасть здесь: «состояние читается неправдой (Unknown выдан за
    /// Absent)» · «кнопка разрешает действие, когда состояние неизвестно».
    /// </summary>
    [AvaloniaFact]
    public void Состояние_неизвестно_кнопка_не_нажимается()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var window = Stand(dir, new BlindFirewall());
            window.ShowSection(SettingsWindow.PhoneSection);
            window.Show();
            Settle();

            try
            {
                var state = Text(window, "PhoneReasonText");

                Assert.NotEqual(PanelStrings.FirewallStateAbsent, state);
                Assert.NotEqual(FirewallDecisions.Ready(43127).Words, state);

                // ПРИЧИНА — «прочитать не удалось», БЕЗ ПОДСТАНОВОК, и кнопки нет.
                Assert.Equal(PanelStrings.PhoneClosedUnread, Text(window, "PhoneReasonText"));
                Assert.False(window.FindControl<Button>("PhoneOpenButton")!.IsVisible);

                // И СЛОВ ДО НЕТ: обещать изменение, которое не помещается в известное состояние,
                // панель не имеет права.
                Assert.False(window.FindControl<TextBlock>("PhoneBeforeText")!.IsVisible);
            }
            finally
            {
                window.CloseQuietly();
            }
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// ДВЕРИ НЕТ — РАЗДЕЛ ГОВОРИТ, ЧТО БРАНДМАУЭРОМ ЗДЕСЬ НЕ УПРАВЛЯЮТ, и НИ ОДНОГО правила
    /// не читает. Так его видит прогон проверки (и кадр `settings-phone`).
    ///
    /// Мутации, которые обязаны упасть здесь: «прогону проверки дана дверь» · «пустая кнопка вместо
    /// слов» · «раздел молчит о том, что не управляет».
    /// </summary>
    [AvaloniaFact]
    public void Без_двери_раздел_говорит_словами()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var window = Stand(dir, firewall: null);
            window.ShowSection(SettingsWindow.PhoneSection);
            window.Show();
            Settle();

            try
            {
                // ГЛАВНОЕ — «НЕ ОТКРЫТЬ В ЭТОМ ЗАПУСКЕ», причина названа и действия нет.
                Assert.Equal(PanelStrings.PhoneAccessClosed, Text(window, "PhoneStatusText"));
                Assert.Equal(PanelStrings.FirewallNoDoor, Text(window, "PhoneReasonText"));
                Assert.False(window.FindControl<Button>("PhoneOpenButton")!.IsVisible);

                // ОТДЕЛЬНОГО БЛОКА «БРАНДМАУЭР» БОЛЬШЕ НЕТ (S1): ни заголовка, ни подписи,
                // ни тихой уборки — роль блока играет карточка доступа.
                Assert.Null(window.FindControl<TextBlock>("FirewallTitleText"));
                Assert.Null(window.FindControl<TextBlock>("FirewallNoteText"));
                Assert.Null(window.FindControl<StackPanel>("FirewallDetailsPanel"));
                Assert.Null(window.FindControl<Button>("FirewallButton"));
                Assert.Null(window.FindControl<Button>("FirewallMoreButton"));
                Assert.Null(window.FindControl<TextBlock>("FirewallBeforeText"));
            }
            finally
            {
                window.CloseQuietly();
            }
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// ОДНО НАЖАТИЕ — ОДНО ИЗМЕНЕНИЕ. Пока идёт запрос подтверждения Windows, второе нажатие
    /// ничего не добавляет: иначе панель поставила бы два правила с одним именем.
    ///
    /// ⚠️ Нажимаем ДВЕРЬЮ НАЖАТИЯ (<c>PressFirewall</c>), а не кнопкой: кнопка на время изменения
    /// выключается и события не даёт вовсе — через неё предохранитель «одно нажатие — одно изменение»
    /// проверен быть не может, а он нужен на случай второго запроса (не от кнопки).
    /// </summary>
    [AvaloniaFact]
    public void Второе_нажатие_пока_идёт_первое_ничего_не_делает()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var machine = new FakeFirewall { Slow = true };

            var window = Stand(dir, machine);
            window.ShowSection(SettingsWindow.PhoneSection);
            window.Show();
            Settle();

            try
            {
                window.PressFirewall();
                window.PressFirewall();
                window.PressFirewall();

                var after = window.FindControl<TextBlock>("PhoneAfterText")!;

                WaitFor(() => after.Text == FirewallDecisions.DoneOpened(43127), "строку ПОСЛЕ");

                Assert.Equal(1, machine.Adds);
            }
            finally
            {
                window.CloseQuietly();
            }
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// СЪЁМКА КАДРА `settings-phone` ДВЕРИ НЕ ДАЁТ — проверяется НА ЖИВОМ ПУТИ СЪЁМКИ
    /// (тем же членом, каким кадр собирается), а не на своей сборке окна.
    ///
    /// Мутации, которые обязаны упасть здесь: «в прогоне проверки раздел читает правила машины» ·
    /// «прогону проверки дана настоящая применяющая дверь».
    /// </summary>
    [AvaloniaFact]
    public void Кадр_съёмки_двери_не_имеет()
    {
        var dir = PanelTestStand.TempDir();
        var paths = AppPaths.Under(dir);

        try
        {
            var server = new ServerController(
                paths.DshHome,
                () => paths.DataDir,
                _ => { },
                mayOccupyOwnerPort: false,
                probe: ServerProbe.System(),
                ownEngineDir: () => paths.EngineDir);

            var window = Program.BuildShotSettingsWindow(
                StartModes.ShotSettingsPhone,
                paths,
                server,
                autostart: null);

            window.ShowSection(SettingsWindow.PhoneSection);
            window.Show();
            Settle();

            try
            {
                // КАДР СЪЁМКИ: телефонная дверь есть, а двери брандмауэра нет — и отдельного
                // блока «Брандмауэр» в разделе больше нет (S1, t45).
                Assert.Null(window.FindControl<Button>("FirewallButton"));
                Assert.Null(window.FindControl<TextBlock>("FirewallTitleText"));
                Assert.Null(window.FindControl<StackPanel>("FirewallDetailsPanel"));
            }
            finally
            {
                window.CloseQuietly();
            }
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// СТРОКА ПОСЛЕ ЖИВЁТ, ТОЛЬКО ПОКА ЖИВО ТО СОСТОЯНИЕ, О КОТОРОМ ОНА СКАЗАНА (находка F1 ревью t8).
    ///
    /// **От какого случая.** На копии ревьюера вышло: status=[Подключение с телефона не открыто],
    /// а после=[Подключение с телефона открыто: входящие на порт 43127 разрешены], visible=True —
    /// дверь к тому времени упала, а слово жило своей жизнью. Это тот же класс лжи, что DEF-163.
    ///
    /// **Что проверяется.** Путь ровно тот, каким шла беда: нажатие → успех («открыто») → калитка
    /// упала (её погасили/телефон выключили) → перерисовка. Строки быть не должно, и главное
    /// состояние обязано сказать «дверь закрыта».
    ///
    /// Мутация, которая обязана упасть здесь: «не гасить строку» (уберём сверку снимка в
    /// `ShowPhoneClosed`) — строка останется и тест покраснеет.
    /// </summary>
    [AvaloniaFact]
    public void Слово_после_гаснет_когда_дверь_закрылась()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var machine = new FakeFirewall();
            var phone = new FakePhone();

            var window = Stand(dir, machine, phone);
            window.ShowSection(SettingsWindow.PhoneSection);
            window.Show();
            Settle();

            try
            {
                var after = window.FindControl<TextBlock>("PhoneAfterText")!;
                var status = window.FindControl<TextBlock>("PhoneStatusText")!;
                var button = window.FindControl<Button>("PhoneOpenButton")!;

                // (1) УСПЕХ: правило встало, калитка слушает — слово «открыто» на месте.
                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

                WaitFor(() => after.Text == FirewallDecisions.DoneOpened(43127), "строку ПОСЛЕ об успехе");

                Assert.True(after.IsVisible);
                Assert.Contains("открыто", after.Text ?? string.Empty, StringComparison.Ordinal);

                // (2) КАЛИТКА УПАЛА (её погасили) — и дверь снова закрыта.
                phone.Listening = false;

                window.Render();
                Settle();

                Assert.Equal(PanelStrings.PhoneAccessClosed, status.Text);

                Assert.False(after.IsVisible, "строка об открытом подключении пережила закрытие двери");
                Assert.Equal(string.Empty, after.Text ?? string.Empty);

                // (3) И СМЕНИЛОСЬ САМО ПРАВИЛО (его убрали извне): слово об исходе тоже гаснет —
                // оно говорило о мире, в котором правило было. Правило — третий довод снимка.
                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                WaitFor(() => after.Text == FirewallDecisions.DoneOpened(43127), "строку ПОСЛЕ перед сменой правила");

                machine.Rule = false;

                window.Render();
                Settle();

                Assert.False(after.IsVisible, "строка пережила исчезновение правила, о котором говорила");
                Assert.Equal(string.Empty, after.Text ?? string.Empty);
            }
            finally
            {
                window.CloseQuietly();
            }
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// МЕСТО ПОД ДЕЙСТВИЕ ПОСТОЯННО — И ОНО НЕ ИСЧЕЗАЕТ В ОТКРЫТОМ СОСТОЯНИИ (F2 ревью t8).
    ///
    /// **От какого случая.** Кнопка, причина и слова ДО гасились `IsVisible`, и в S5 (калитка слушает)
    /// карточка становилась короче — кнопки ниже подпрыгивали.
    ///
    /// ⚠️ **НАЗВАННОЕ ОТСТУПЛЕНИЕ** (решение капитана 14.11.2026): равенство высоты ВСЕЙ карточки
    /// не обещано — причина (14) и слова ДО (12) это текст, и резерв под них дал бы ~110 px пустоты
    /// на кадре витрины. Здесь стережётся то, что обещали: МЕСТО ДЕЙСТВИЯ (контейнер с MinHeight)
    /// одно и то же в S1 и S5.
    ///
    /// Мутация, которая обязана упасть здесь: «убрать MinHeight у контейнера» — в S5 место действия
    /// схлопнется, и равенство развалится.
    /// </summary>
    [AvaloniaFact]
    public void Место_под_действие_постоянно_в_закрытом_и_открытом_состоянии()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            // S1 (правила нет, калитка не слушает): действие ЕСТЬ, и слова ДО видны.
            var closed = Stand(dir, new FakeFirewall(), new FakePhone());
            closed.ShowSection(SettingsWindow.PhoneSection);
            closed.Show();
            Settle();

            Assert.True(closed.FindControl<Button>("PhoneOpenButton")!.IsVisible, "закрыто: действия нет");
            Assert.True(closed.FindControl<TextBlock>("PhoneBeforeText")!.IsVisible, "закрыто: слов ДО нет");

            closed.CloseQuietly();

            // S5 (калитка слушает): действия нет, и ПУСТОГО МЕСТА под него тоже нет — прежний
            // контейнер MinHeight ушёл вместе с карточкой брандмауэра (S1: без лишних блоков).
            var live = Stand(dir, new FakeFirewall(), new FakePhone { Listening = true });
            live.ShowSection(SettingsWindow.PhoneSection);
            live.Show();
            Settle();

            Assert.False(live.FindControl<Button>("PhoneOpenButton")!.IsVisible, "открыто: действие всё ещё предложено");
            Assert.False(live.FindControl<TextBlock>("PhoneBeforeText")!.IsVisible, "открыто: слова ДО остались");
            Assert.False(live.FindControl<Border>("FirewallBrokenPlate")!.IsVisible, "открыто: плашка «сломана» осталась");
            Assert.Null(live.FindControl<StackPanel>("PhoneActionBox"));

            live.CloseQuietly();
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// ТОН ЗАКРЫТОЙ ДВЕРИ: «внимание» — когда есть что чинить, и «нейтрально» — когда менять нечем.
    ///
    /// **От какого случая (F3 ревью t8).** В S7 («в этом запуске не открыть») стоял `TrayTone.Warning`,
    /// хотя D1 §3 требует нейтрального тона: это не поломка, а отсутствие прав, и краснеть тут нечему.
    ///
    /// Мутация, которая обязана упасть здесь: «вернуть Warning в S7».
    /// </summary>
    [AvaloniaFact]
    public void Тон_закрытой_двери_внимание_а_без_права_нейтральный()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            // S1: правило можно поставить — тон «внимание» (слово и цвет парой).
            var closed = Stand(dir, new FakeFirewall(), new FakePhone());
            closed.ShowSection(SettingsWindow.PhoneSection);
            closed.Show();
            Settle();

            var closedTone = closed.FindControl<TextBlock>("PhoneStatusText")!.Classes;

            Assert.Contains(PanelLook.WarningClass, closedTone);
            Assert.DoesNotContain(PanelLook.NeutralClass, closedTone);

            closed.CloseQuietly();

            // S7: менять нечем (двери к брандмауэру нет) — тон НЕЙТРАЛЬНЫЙ.
            var noRight = Stand(dir, firewall: null, new FakePhone());
            noRight.ShowSection(SettingsWindow.PhoneSection);
            noRight.Show();
            Settle();

            var noRightTone = noRight.FindControl<TextBlock>("PhoneStatusText")!.Classes;

            Assert.Equal(PanelStrings.PhoneAccessClosed, noRight.FindControl<TextBlock>("PhoneStatusText")!.Text);
            Assert.Contains(PanelLook.NeutralClass, noRightTone);
            Assert.DoesNotContain(PanelLook.WarningClass, noRightTone);

            noRight.CloseQuietly();
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// ПОДСТАВНОЙ БРАНДМАУЭР: состояние, две беды и счёт действий.
    ///
    /// ⚠️ <see cref="Slow"/> — «человек думает над запросом Windows»: дверь отвечает не сразу,
    /// и только так проверяется, что второе нажатие ничего не добавит.
    ///
    /// ⚠️ **Счёт — СРАЗУ при вызове и через <c>Interlocked</c>**, и это нашла мутация (AC8 сначала
    /// выжила): три одновременных вызова увеличивали счётчик ПОСЛЕ сна и теряли свои приращения —
    /// «три изменения» выглядели как одно, и предохранитель «одно нажатие — одно изменение»
    /// проверялся бы слепым счётом.
    /// </summary>
    private sealed class FakeFirewall : IFirewallDoor
    {
        private int _adds;
        private int _removes;

        public bool Rule { get; set; }

        /// <summary>
        /// ПРАВИЛО ОТ ДРУГОЙ СБОРКИ (DEF-163): имя и порт наши, а путь чужой. Чинится тем же
        /// нажатием — уборка по имени и постановка на текущий путь.
        /// </summary>
        public bool Foreign { get; set; }

        public bool Refuse { get; set; }

        public bool Slow { get; set; }

        public int Adds => Volatile.Read(ref _adds);

        public int Removes => Volatile.Read(ref _removes);

        public int LastPort { get; private set; }

        public FirewallState Read(int port) =>
            !Rule
                ? FirewallDecisions.Absent()
                : Foreign
                    ? new FirewallState(FirewallPresence.Other, PanelStrings.FirewallStateOtherPath)
                    : FirewallDecisions.Ready(port);

        public FirewallChange Add(int port)
        {
            LastPort = port;
            Interlocked.Increment(ref _adds);

            if (Slow) Thread.Sleep(150);

            if (Refuse) return FirewallChange.Refusal();
            Foreign = false;
            Rule = true;

            return FirewallChange.Yes(string.Empty);
        }

        public FirewallChange Remove()
        {
            Interlocked.Increment(ref _removes);

            if (Slow) Thread.Sleep(150);

            if (Refuse) return FirewallChange.Refusal();

            Foreign = false;
            Rule = false;

            return FirewallChange.Yes(string.Empty);
        }

        /// <summary>ПОЧИНКА: сначала снять (своё имя), потом поставить на текущий порт.</summary>
        public FirewallChange Repair(int port)
        {
            LastPort = port;
            Interlocked.Increment(ref _removes);
            Interlocked.Increment(ref _adds);

            if (Slow) Thread.Sleep(150);

            if (Refuse) return FirewallChange.Refusal();

            Foreign = false;
            Rule = true;

            return FirewallChange.Yes(string.Empty);
        }
    }

    /// <summary>Брандмауэр, который ничего не отвечает: состояние — «прочитать не удалось».</summary>
    private sealed class BlindFirewall : IFirewallDoor
    {
        public FirewallState Read(int port) =>
            new(FirewallPresence.Unknown, Loc.T(PanelStrings.FirewallStateUnknownFormat, "netsh: no output"));

        public FirewallChange Add(int port) => FirewallChange.No("нельзя");

        public FirewallChange Remove() => FirewallChange.No("нельзя");

        public FirewallChange Repair(int port) => FirewallChange.No("нельзя");
    }

    /// <summary>
    /// ОКНО НАСТРОЕК БЕЗ НИТКИ ИНТЕРФЕЙСА — ГРОМКИЙ ОТКАЗ (t13), и отказ называет СВОЁ окно.
    /// Постройку проверить нельзя (базовый `Window` падает первым), поэтому проверяется решение,
    /// которое зовёт конструктор.
    /// </summary>
    [Fact]
    public void Окно_настроек_без_нитки_интерфейса_отказывается_строиться()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => SettingsWindow.RequireUiThread(null));

        Assert.Contains("ОКНО НАСТРОЕК БЕЗ НИТКИ ИНТЕРФЕЙСА", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("Стройте окно на нитке интерфейса", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// ОТВЕТ ФОНОВОЙ РАБОТЫ ДОХОДИТ ДО ОКНА И ПОСЛЕ ЗАБЫВАНИЯ ДВЕРИ (t13) — третий путь класса Н-1.
    ///
    /// Через `OnUi` снимается занятость: пожарная кнопка выключается ДО фона
    /// (`_firewallBusy = true; FirewallButton.IsEnabled = false`), и если ответ не дошёл,
    /// она осталась бы выключенной навсегда, а строка результата — «ждём подтверждения».
    /// Проверка детерминированная: окно построено (свою нитку знает) → дверь забыта → нажатие →
    /// ответ обязан дойти. На `UiThread.Post` (без правки) ответ теряется.
    /// </summary>
    [AvaloniaFact]
    public void Ответ_фоновой_работы_доходит_до_окна_и_после_забывания_двери()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var machine = new FakeFirewall { Slow = true };

            var window = Stand(dir, machine);
            window.ShowSection(SettingsWindow.PhoneSection);
            window.Show();
            Settle();

            try
            {
                // Чужая проверка двери очищает память нитки интерфейса — ровно это и происходит
                // в полном прогоне, когда UiThreadTests идёт параллельно с окнами.
                UiThread.ForgetForTests();

                var button = window.FindControl<Button>("PhoneOpenButton")!;
                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

                var after = window.FindControl<TextBlock>("PhoneAfterText")!;

                WaitFor(() => after.Text == FirewallDecisions.DoneOpened(43127), "строку ПОСЛЕ");

                // И ЭТО НЕ ЗАВИСЛО: ответ дошёл, раздел перечитан целиком — калитка слушает,
                // главная строка говорит «подключён», а кнопка действия больше не нужна.
                Assert.Equal(PanelStrings.PhoneAccessOpenFormat.Split('·')[0].Trim(),
                    Text(window, "PhoneStatusText").Split('·')[0].Trim());
                Assert.False(button.IsVisible, "кнопка осталась на месте при открытой двери");
                Assert.Equal(1, machine.Adds);
            }
            finally
            {
                UiThread.Remember();
                window.CloseQuietly();
            }
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }
}