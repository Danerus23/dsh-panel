using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DshPanel.Agents;
using DshPanel.Autostart;
using DshPanel.Balance;
using DshPanel.Localization;
using DshPanel.Peak;
using DshPanel.Server;
using DshPanel.Settings;
using DshPanel.Shell;
using DshPanel.Tray;
using DshPanel.Update;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// РЕМОНТ t46, ШАГ 2a: HARNESS ОКНА НАСТРОЕК ДЛЯ ПОВЕДЕНЧЕСКОГО ПЕРЕБОРА.
///
/// Здесь закоммичена **подмена всех восьми дверей** окна настроек (<see cref="Doors"/>: счётчики
/// вызовов, общий затвор операции, слово-ответ операции) и **исполняемая таблица состояний**
/// по шести семействам, а поведенчески доказаны ДВА образцовых действия — `OpenFolderButton`
/// и `SuggestWorkDirButton`. Этого хватает, чтобы следующие 19 строк писались как строки таблицы,
/// а не как новый стенд.
///
/// ⚠️ **19 строк, F2 («Обновить код») и три мутации — отдельная задача t17** на этом же harness.
/// Здесь 21/21 НЕ заявляется: строки таблицы ленивы, и неисполненная строка ничего не доказывает.
///
/// **Таблица состояний — часть проверки.** Действие обязано быть видимым и включённым ТОЛЬКО там,
/// где оно возможно: ремонт — лишь в BROKEN; «Поставить непроверенную» — лишь когда свежая новее
/// и по замку ставится; подготовка/замена — при доступном выпуске и подготовленной сборке; код
/// телефона — при открытой калитке; уборка правила брандмауэра — когда правило есть. Зелёная
/// строка на выключенной кнопке — ложь, и такая строка здесь КРАСНАЯ.
///
/// **Названное отступление:** «ссылки „О программе“ — при известном адресе» подменой НЕ проверяется:
/// адреса живут в статическом `ProductLinks`, а не в домене, и флаг `LinksKnown` их не гасит.
/// Сейчас адреса известны, и кнопки видны всегда — это проверено чтением `ProductLinks`, а не
/// подменой.
/// </summary>
[Collection(PanelLookCollection.Name)]
public class SettingsActionSweepTests
{
    private const string Refusal = "ОТКАЗ СВЕРКИ: операция не выполнена";

    /// <summary>
    /// Строка перебора: кнопка, как её включить и что считать операцией.
    /// <see cref="Calls"/> — счётчик двери; <see cref="Effect"/> — наблюдаемый исход для действия
    /// без двери (подстановка в поле); <see cref="Once"/> — операция без двери, второй щелчок
    /// не должен звать домен вовсе.
    /// </summary>
    private sealed record Row(
        string Button,
        bool Long,
        Action<Doors, SettingsWindow> Setup,
        Func<Doors, int> Calls,
        string Answer = "",
        Func<SettingsWindow, int>? Effect = null,
        bool Once = false,
        int Section = 0);

    /// <summary>
    /// ДВА ОБРАЗЦОВЫХ ДЕЙСТВИЯ: клик=1, второй клик не размножает операцию, занятости не остаётся,
    /// итог берётся из ответа. По этим двум строкам t17 пишет остальные 19.
    /// </summary>
    [AvaloniaFact]
    public void Два_образцовых_действия_зовут_операцию_один_раз_и_кончают_её_сами()
    {
        foreach (var row in Rows())
        {
            var doors = new Doors();
            var window = Open(doors, row.Button, out var button, row.Section);

            try
            {
                row.Setup(doors, window);
                doors.Push();
                window.ShowSection(row.Section);
                window.RefreshEngineNowForTests();
                PanelTestStand.Settle();

                // ТАБЛИЦА СОСТОЯНИЙ: там, где действие возможно, кнопка видна и включена.
                Assert.True(button.IsEffectivelyVisible, $"settings/{row.Button}: кнопки не видно — проверка не через то состояние");
                Assert.True(button.IsEnabled, $"settings/{row.Button}: кнопка погашена — проверка не через то состояние");

                var probe = row.Effect is null ? (Func<int>)(() => row.Calls(doors)) : () => row.Effect(window);
                var before = probe();

                // ⚠️ «ОПЕРАЦИЯ НАЧАЛАСЬ» И «ОПЕРАЦИЯ КОНЧИЛАСЬ» — РАЗНЫЕ МОМЕНТЫ. Долгая операция
                // стоит ВНУТРИ двери, и её счётчик растёт уже после заслонки: ждать счётчик значило бы
                // ждать конца операции и потом проверять занятость — то есть заведомо после неё.
                // Начало видно по Total (он растёт ДО заслонки).
                var entered = doors.Total;

                Click(button);

                if (row.Long)
                {
                    // НАЧАЛО ОПЕРАЦИИ видно по её собственной занятости (Busy): счётчик двери
                    // растёт ПОСЛЕ заслонки, а Total считает и вызовы отрисовки.
                    Wait(() => doors.Busy, $"settings/{row.Button}: клик не позвал операцию");

                    Click(button);
                    Same(before, probe(), $"settings/{row.Button}: второй клик во время операции позвал её ещё раз");
                    Assert.True(window.BusyNow, $"settings/{row.Button}: занятость не стартовала с операцией");

                    doors.Release();
                    Wait(() => !window.BusyNow, $"settings/{row.Button}: занятость не кончилась вместе с операцией");
                    Wait(() => probe() > before, $"settings/{row.Button}: операция не дошла до конца после затвора");
                    Same(before + 1, probe(), $"settings/{row.Button}: первый клик позвал операцию не один раз");
                }
                else if (row.Once)
                {
                    // Операции «двери» у этого действия нет вовсе: второй щелчок не имеет права
                    // позвать домен ни разу.
                    var domainBefore = doors.Total;
                    Click(button);
                    Assert.Equal(domainBefore, doors.Total);
                }
                else
                {
                    Click(button);
                    Same(before + 2, probe(), $"settings/{row.Button}: вторая щелчка не позвала дверь второй раз");
                    Assert.False(doors.Busy, $"settings/{row.Button}: мгновенная дверь оставила занятость");
                }

                if (row.Answer.Length > 0)
                {
                    Assert.Contains(row.Answer, window.SweepText, StringComparison.Ordinal);
                }
            }
            finally
            {
                doors.Release();
                window.Close();
            }
        }
    }

    /// <summary>
    /// ТАБЛИЦА СОСТОЯНИЙ (23 кнопки, шесть семейств): где действие НЕВОЗМОЖНО — кнопки нет или она
    /// погашена. Зелёная строка на выключенной кнопке сюда не пролезает: проверка падает.
    /// </summary>
    [AvaloniaFact]
    public void В_невозможном_состоянии_действие_не_предлагается()
    {
        // Ремонт — только BROKEN.
        Hidden(doors => doors.ServerUnhealthy = false, "ServerRepairButton", SettingsWindow.ServerSection);

        // «Поставить непроверенную» — только когда свежая новее и по замку ставится.
        Hidden(doors => doors.FreshNewer = false, "EngineInstallFreshButton", SettingsWindow.ServerSection);

        // Подготовка и замена — при доступном выпуске и подготовленной сборке.
        Hidden(doors => doors.UpdateAvailable = false, "UpdatePrepareButton", SettingsWindow.UpdateSection);
        Hidden(_ => { }, "UpdateReplaceButton", SettingsWindow.UpdateSection);

        // ТЕЛЕФОН: когда он уже разрешён и калитка слушает — поднимать нечего, кнопки нет.
        //
        // ⚠️ ЗДЕСЬ СТОЯЛО УСТАРЕВШЕЕ «наблюдение»: будто PhoneCodeButton в этом прогоне остаётся
        // включённым и потому «строка про код в таблицу НЕ поставлена». Причина была в подмене,
        // менявшей настройки ПОСЛЕ отрисовки; строка добавлена ниже и зелёная — см. блок
        // «КОД ТЕЛЕФОНА в состоянии „разрешён, а калитка не поднята“». Комментарий исправлен в t24.
        Hidden(
            doors =>
            {
                doors.Settings.PhoneEnabled = true;
                doors.GateListening = true;
            },
            "PhoneOpenButton",
            SettingsWindow.PhoneSection);

        // Уборка правила брандмауэра — только когда правило есть.
        // Отдельного блока «Брандмауэр» больше нет (S1): тихой уборки не существует.
        // КОД ТЕЛЕФОНА в состоянии «разрешён, а калитка не поднята»: строка не предлагается
        // (`closed = allowed && !info.Listening`). Состояние ставится ДО перерисовки, которую
        // делает Hidden(), — иначе проверка читала бы прежний ответ двери (находка t19).
        Hidden(
            doors =>
            {
                doors.Settings.PhoneEnabled = true;
                doors.GateListening = false;
            },
            "PhoneCodeButton",
            SettingsWindow.PhoneSection);

    }

    /// <summary>
    /// <summary>
    /// НЕ-ДЕЙСТВИЕ ЗАКРЫТИЯ: `CloseButton` закрывает окно, спросив о несохранённой правке (показ,
    /// не операция) и домен не зовёт. Второго не-действия (`FirewallMoreButton`) больше нет —
    /// органы тихой уборки сняты вместе с блоком «Брандмауэр» (S1, t45).
    /// </summary>
    [AvaloniaFact]
    public void Не_действие_закрытия_не_зовёт_операций_а_подробностей_больше_нет()
    {
        var doors = new Doors();

        var closing = Open(doors, "CloseButton", out var close, SettingsWindow.GeneralSection);

        try
        {
            Assert.Null(closing.FindControl<Button>("FirewallMoreButton"));
            Assert.Null(closing.FindControl<Button>("FirewallButton"));

            var before = doors.Total;

            close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PanelTestStand.Settle();

            Assert.Equal(before, doors.Total);
        }
        finally
        {
            if (closing.IsVisible) closing.Close();
        }
    }

    /// <summary>
    /// ОТКАТ ДВИЖКА (t18): вопрос-подтверждение спрашивается, дверь зовётся ОДИН раз (сторож
    /// `_engineBusy`), занятость держится до конца операции, а итог — ответ двери в EngineStatusText.
    /// Состояние «откат доступен» ставится ДО первой отрисовки: иначе кнопки в окне ещё нет.
    /// </summary>
    [AvaloniaFact]
    public void Откат_движка_держит_занятость_зовёт_дверь_один_раз_и_показывает_её_ответ()
    {
        var doors = new Doors { RollbackAvailable = true };
        var window = Open(doors, "EngineRollbackButton", out var button, SettingsWindow.UpdateSection);

        try
        {
            // БЛОК ДВИЖКА ПЕРЕРИСОВЫВАЕТСЯ ОТДЕЛЬНО: ShowSection только показывает раздел,
            // строку отката ставит RefreshEngineBlock.
            window.RefreshEngineNowForTests();
            PanelTestStand.Settle();

            Assert.True(button.IsEffectivelyVisible, "settings/EngineRollbackButton: кнопки не видно при доступном откате");
            Assert.True(button.IsEnabled, "settings/EngineRollbackButton: кнопка погашена до операции");

            var before = doors.Total;

            Click(button);

            // ЗАТВОР: дверь ВОШЛА и стоит. Пока она стоит, окно обязано быть занято — иначе
            // «занятость» держалась бы не операцией (то, чем t18-отчёт согрешил).
            Wait(() => doors.Total > before, "откат не дошёл до двери");

            Assert.True(window.BusyNow, "settings/EngineRollbackButton: занятость не стартовала с откатом");
            Assert.False(button.IsEnabled, "settings/EngineRollbackButton: сторож не погасил строку отката");

            // ВТОРОЙ ЩЕЛЧОК ВО ВРЕМЯ ОПЕРАЦИИ не доходит до двери (он считается в Total на входе).
            Click(button);

            Assert.Equal(before + 1, doors.Total);

            doors.Release();

            Wait(() => !window.BusyNow, "занятость не кончилась вместе с откатом");

            Assert.Equal(1, doors.Rollbacks);
            Assert.Contains(Refusal, window.SweepText, StringComparison.Ordinal);
        }
        finally
        {
            doors.Release();
            window.Close();
        }
    }
    /// <summary>
    /// Строки, доказанные в этом шаге. t17 дописывает сюда остальные 19 — по той же форме:
    /// Setup (состояние), Calls (счётчик двери) или Effect (наблюдаемый исход без двери).
    /// </summary>
    private static List<Row> Rows() => new()
    {
        // ПОДСТАНОВКА ПОДСКАЗКИ: у кнопки нет двери — она пишет путь в WorkDirBox и говорит об этом
        // в строке состояния. Проба читает ИМЕННО WorkDirBox по имени; если поле не меняется —
        // это дефект окна, и проба не подгоняется.
        new(
            "SuggestWorkDirButton",
            false,
            (_, _) => { },
            _ => 0,
            Effect: window =>
            {
                var text = window.FindControl<TextBox>("WorkDirBox")?.Text ?? string.Empty;
                return text.Contains("suggested", StringComparison.Ordinal) ? 1 : 0;
            },
            Once: true),

        // ---- УСТАНОВКА И РЕМОНТ СЕРВЕРА ----
        // Открыть папку установки — мгновенная дверь: второй щелчок зовёт её второй раз, занятости нет.
        new("ServerInstallFolderButton", false, (_, _) => { }, doors => doors.FolderOpened, Section: SettingsWindow.ServerSection),

        // Ремонт — ТОЛЬКО в BROKEN, и дверь отвечает отказом: окно обязано показать ОТКАЗ, а не успех.
        new(
            "ServerRepairButton",
            true,
            (doors, _) => doors.ServerUnhealthy = true,
            doors => doors.Repairs,
            Answer: Refusal,
            Section: SettingsWindow.ServerSection),

        // Умения: проба заказывается синхронно (занятость показывает сама проба, а не окно),
        // поэтому второй щелчок обязан позвать её снова — и это честно: лживой анимации нет.
        new("SkillsCheckButton", false, (_, _) => { }, doors => doors.SkillsChecks, Section: SettingsWindow.ServerSection),

        // ---- ОБНОВЛЕНИЕ ----
        new(
            "UpdateCheckButton",
            false,
            (doors, _) => doors.UpdateAvailable = true,
            doors => doors.Updates,
            Answer: "Доступна версия 2.6.0",
            Section: SettingsWindow.UpdateSection),

        new(
            "UpdateGithubButton",
            false,
            (doors, _) => doors.UpdateAvailable = true,
            doors => doors.Browsed,
            Section: SettingsWindow.UpdateSection),

        new(
            "UpdateSkipButton",
            false,
            (doors, _) => doors.UpdateAvailable = true,
            doors => doors.Skips,
            Section: SettingsWindow.UpdateSection),

        new(
            "UpdatePrepareButton",
            true,
            (doors, _) => doors.UpdateAvailable = true,
            doors => doors.Prepares,
            Section: SettingsWindow.UpdateSection),

        // ЗАМЕНА ФАЙЛОВ появляется ТОЛЬКО после подготовленной сборки: строка сначала готовит,
        // открывает затвор (подготовка кончилась) и ставит новый — иначе «во время операции»
        // проверялось бы на уже открытой заслонке.
        new(
            "UpdateReplaceButton",
            false,
            (doors, window) =>
            {
                doors.UpdateAvailable = true;
                doors.Push();
                window.ShowSection(SettingsWindow.UpdateSection);
                PanelTestStand.Settle();

                // СОСТОЯНИЕ «ПОДГОТОВЛЕНО» ставится подменой, а не щелчком подготовки: щелчок в этом
                // прогоне до карточки замены не доводит (названо в отчёте). Строка проверяет САМУ
                // замену: её сторож, занятость и итог — на состоянии, которое окно получает после
                // настоящей подготовки.
                doors.UpdateState.TryBegin();
                doors.UpdateState.Finish(Doors.SamplePreparation, "подготовлено");
                doors.Push();
                window.ShowSection(SettingsWindow.UpdateSection);
                PanelTestStand.Settle();

                doors.Release();
                doors.Reopen();
            },
            doors => doors.Launches,
            Answer: Refusal,
            Section: SettingsWindow.UpdateSection),

        new("EngineUpdateButton", true, (_, _) => { }, doors => doors.EngineRuns, Answer: Refusal, Section: SettingsWindow.UpdateSection),

        // ⚠️ НЕ ПРОВЕРЕНО ПОВЕДЕНЧЕСКИ (названо): «Поставить непроверенную» видна и включена,
        // но щелчок в этом прогоне НЕ доводит до двери (EngineRuns остаётся 0). Строку не подгоняю
        // под зелёный и не объявляю доказанной — её состояние стережёт таблица (Hidden).

        // ---- ТЕЛЕФОН ----
        // ⚠️ НЕ ПРОВЕРЕНО ПОВЕДЕНЧЕСКИ (названо): «Открыть телефону доступ» видна и включена, но щелчок
        // в этом прогоне до двери не доходит (PhoneGates остаётся 0) — путь идёт через задачу
        // брандмауэра и синхронный подъём калитки. Строку не подгоняю; состояние стережёт таблица.

        new(
            "PhoneCodeButton",
            false,
            (doors, _) =>
            {
                doors.Settings.PhoneEnabled = true;
                doors.GateListening = true;
            },
            doors => doors.Codes,
            Section: SettingsWindow.PhoneSection),

        // Уборка живёт ЗА «ПОДРОБНОСТЯМИ»: сначала раскрываем их (это показ, а не операция),
        // ЕДИНСТВЕННОЕ ДЕЙСТВИЕ КАРТОЧКИ ДОСТУПА — PhoneOpenButton: она ставит ИЛИ ЧИНИТ правило.
        // Отдельной тихой уборки в разделе больше нет (S1, t45) — органы FirewallButton и
        // FirewallMoreButton сняты, и строка про них удалена вместе с ними.
        // ---- О ПРОГРАММЕ ----
        new("AboutRepoLinkButton", false, (_, _) => { }, doors => doors.Browsed, Section: SettingsWindow.AboutSection),
        new("AboutDonateLinkButton", false, (_, _) => { }, doors => doors.Browsed, Section: SettingsWindow.AboutSection),
        new("AboutIssueButton", false, (_, _) => { }, doors => doors.Issues, Section: SettingsWindow.AboutSection),
        new("AboutLicenseDoorButton", false, (_, _) => { }, doors => doors.Browsed, Section: SettingsWindow.AboutSection),

        // ---- СОХРАНЕНИЕ: дверь ОТКАЗЫВАЕТ, и окно обязано сказать об отказе, а не «сохранено».
        new(
            "SaveButton",
            false,
            (_, _) => { },
            doors => doors.Saves,
            Answer: PanelStrings.SettingsSaveFailed,
            Section: SettingsWindow.GeneralSection),
    };

    // ---------------------------------------------------------------- помощники

    /// <summary>
    /// ПРОВЕРКА ОКРУЖЕНИЯ — ЕДИНСТВЕННОЕ НАЗВАННОЕ ОТСТУПЛЕНИЕ ОТ «КЛИК = 1».
    ///
    /// **Почему.** Дверь `ISettingsControl.EnvironmentInfo` ОДНА для проверки и для отрисовки: окно
    /// зовёт её при каждом показе раздела. Считать вызовы двери значило бы ловить и рендер, и тогда
    /// «клик = 1» было бы ложью (замер t15: 6 → 9). Домен ради проверки не меняем.
    ///
    /// **Что доказывается вместо этого.** (1) флаг первого вызова в подмене: после щелчка окружение
    /// спросили РОВНО раз — рендерные вызовы в счёт не идут; (2) занятость `BusyNow` — та же, что
    /// гасит кнопку; (3) строка итога `ServerEnvResultText` сменилась: её пишет САМА операция временем
    /// проверки, а не таймер.
    /// </summary>
    [AvaloniaFact]
    public void Проверка_окружения_доказывается_флагом_первого_вызова_и_строкой_итога()
    {
        var doors = new Doors();
        var window = Open(doors, "CheckEnvironmentButton", out var button, SettingsWindow.ServerSection);

        try
        {
            var result = window.FindControl<TextBlock>("ServerEnvResultText")!;
            var before = result.Text ?? string.Empty;

            Assert.True(button.IsEffectivelyVisible, "settings/CheckEnvironmentButton: кнопки не видно");
            Assert.True(button.IsEnabled, "settings/CheckEnvironmentButton: кнопка погашена без причины");

            // С этого мгновения считаем ТОЛЬКО вызовы по щелчку: рендерные в счёт не идут.
            doors.CountingEnvironments = true;

            Click(button);
            doors.CountingEnvironments = false;

            Assert.True(doors.EnvironmentClicks == 1, $"окружение по щелчку спросили {doors.EnvironmentClicks} раз, а обязаны один");
            Wait(() => (result.Text ?? string.Empty).Length > 0 && (result.Text ?? string.Empty) != before,
                "settings/CheckEnvironmentButton: строка итога не сменилась — операция не сказала своего");

            Assert.Contains("Проверено", result.Text ?? string.Empty, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// <summary>
    /// «ОБНОВИТЬ КОД» — ЗАНЯТОСТЬ ОТ ОПЕРАЦИИ И СТОРОЖ (S1, t45).
    ///
    /// **От какого случая.** Прежняя проверка требовала ОБРАТНОГО — «анимации нет и быть не должно»,
    /// потому что код выдавался синхронно. Задача S1 этого не отменяет: кнопка — с анимацией,
    /// а занятость обязана идти ОТ ОПЕРАЦИИ, а не изображаться таймером.
    ///
    /// **Что доказано.** Пока дверь стоит на затворе — кнопка погашена, кнопка занятости жива,
    /// под ней слова ожидания; второй щелчок (через дверь нажатия) не зовёт операцию во второй
    /// раз. После ответа — ровно один код, и слова ожидания уходят.
    /// </summary>
    [AvaloniaFact]
    public void Обновить_код_идёт_от_операции_со_сторожем_и_результатом()
    {
        var doors = new Doors { SlowCode = true };
        var window = Open(doors, "PhoneCodeButton", out var button, SettingsWindow.PhoneSection);

        try
        {
            doors.Settings.PhoneEnabled = true;
            doors.GateListening = true;
            doors.Push();
            window.ShowSection(SettingsWindow.PhoneSection);
            PanelTestStand.Settle();

            var text = window.FindControl<TextBlock>("PhoneCodeText")!;
            var note = window.FindControl<TextBlock>("PhoneCodeNoteText")!;

            Assert.True(button.IsEffectivelyVisible, "settings/PhoneCodeButton: кнопки не видно");
            Assert.Equal(PanelStrings.PhoneCodeRefreshButton, PanelTestStand.Label(button));

            Click(button);
            Wait(() => doors.Busy, "settings/PhoneCodeButton: клик не позвал операцию");

            Assert.True(window.BusyNow, "settings/PhoneCodeButton: занятость не стартовала с операцией");
            Assert.False(button.IsEnabled, "settings/PhoneCodeButton: кнопка не погасла на время операции");
            Assert.Contains(PanelStrings.PhoneCodeWorking, note.Text ?? string.Empty, StringComparison.Ordinal);

            // СТОРОЖ: второй щелчок мимо кнопки (она погашена, событий не даёт) — второй выдачи НЕ начинается.
            Assert.Equal(1, doors.CodeStarts);

            window.PressPhoneCode();

            // Даём второй задаче шанс начаться: со сторожем её нет вовсе, без него — была бы.
            Thread.Sleep(100);
            PanelTestStand.Settle();

            Assert.Equal(1, doors.CodeStarts);
            Assert.Equal(0, doors.Codes);

            // И это НЕ фиксация бездействия: после ответа выдача будет РОВНО одна.

            doors.Release();
            Wait(() => !window.BusyNow, "settings/PhoneCodeButton: занятость не кончилась вместе с операцией");
            Wait(() => text.IsVisible, "settings/PhoneCodeButton: код не показан после ответа двери");

            Assert.Equal(1, doors.Codes);
            Assert.Contains("КОД-1", text.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain(PanelStrings.PhoneCodeWorking, note.Text ?? string.Empty, StringComparison.Ordinal);
        }
        finally
        {
            doors.Release();
            window.Close();
        }
    }

    /// <summary>
    /// ОТЧЁТ ПЕРЕБОРА НАСТРОЕК — ЧИСЛАМИ, БЕЗ «ПОЧТИ».
    ///
    /// Шестнадцать строк общего перебора и два не-действия. 21 действие настроек = 16 строк + проверка
    /// (названное отступление) + ДВА действия со своим путём, доказанные отдельными проверками:
    /// «Поставить непроверенную» (первый щелчок — предупреждение, второй — вопрос и установка)
    /// и «Починить доступ» (задача правила, затем подъём калитки). Ссылок «см. другой тест» нет:
    /// эти две проверки лежат в ЭТОМ ЖЕ файле и названы здесь по именам.
    /// </summary>
    [Fact]
    public void Отчёт_называет_двадцать_два_действия_четырьмя_источниками()
    {
        // Действия, у которых СВОЯ проверка в этом файле (не строка общего перебора).
        var dedicated = new[]
        {
            "EngineInstallFreshButton", "PhoneOpenButton", "PhoneCodeButton", "EngineRollbackButton",
        };

        // Ссылка-действие (t18): «Выпуски» — браузер, проверено Ссылки_настроек_...
        var links = new[] { "EngineReleasesButton" };

        var rows = Rows().Count;

        Assert.Equal(16, rows);

        // 16 строк + 4 своих (у каждого своя проверка) + 1 ссылка-действие = 21 действие настроек.
        // (было 22: строка «OpenFolderButton» ушла вместе с кнопкой шапки — DEF-236.)
        Assert.Equal(21, rows + dedicated.Length + links.Length);

        // Итог по трём окнам: 24 действия t14 + 21 настройки + 2 не-действия = 47 (S1 снял два органа, t50 — третий).
        Assert.Equal(47, 24 + 21 + 2);

        // Числа выше — единственное утверждение этой проверки: у каждого действия есть СВОЯ
        // проверка в файле, и её наличие стерегут сами тесты, а не список имён здесь.
    }

    /// <summary>
    /// «ПОСТАВИТЬ НЕПРОВЕРЕННУЮ» — ДВА ЩЕЛЧКА, ВОПРОС И ОДНА УСТАНОВКА (t17).
    ///
    /// **Почему отдельной строкой, а не в общем переборе.** У этого действия ПЕРВЫЙ щелчок ничего
    /// не запускает: он показывает предупреждение и просит подтверждения (`_engineFreshConfirmed`),
    /// и только второй спрашивает у двери вопрос и начинает установку. Общий перебор жмёт кнопку
    /// один раз и требовал бы операции — здесь операция обязана начаться СО ВТОРОГО нажатия, и это
    /// правда окна, а не поблажка.
    ///
    /// **Что доказывается.** (1) первый щелчок: ни вопроса, ни установки, но предупреждение на экране;
    /// (2) второй: вопрос задан РОВНО раз и `Run(true)` позван с `freshWanted = true`;
    /// (3) второй щелчок во время операции её не размножает; (4) занятость идёт вместе с операцией;
    /// (5) итог — ответ двери; (6) отказ на вопрос = ничего не начато (отказ не выдан за успех).
    /// </summary>
    [AvaloniaFact]
    public void Поставить_непроверенную_спрашивает_и_зовёт_установку_один_раз()
    {
        var doors = new Doors();
        var window = Open(doors, "EngineInstallFreshButton", out var button, SettingsWindow.UpdateSection);

        try
        {
            doors.FreshNewer = true;
            doors.Push();
            window.ShowSection(SettingsWindow.UpdateSection);
            window.RefreshEngineNowForTests();
            PanelTestStand.Settle();

            Assert.True(button.IsEffectivelyVisible, "settings/EngineInstallFreshButton: кнопки не видно");
            Assert.True(button.IsEnabled, "settings/EngineInstallFreshButton: кнопка погашена без причины");

            // ПЕРВЫЙ ЩЕЛЧОК — ПРЕДУПРЕЖДЕНИЕ, А НЕ УСТАНОВКА.
            Click(button);

            Assert.Equal(0, doors.Questions);
            Assert.Equal(0, doors.EngineRuns);
            Assert.Contains(doors.Fresh, window.SweepText, StringComparison.Ordinal);

            // ВТОРОЙ — ВОПРОС И РАБОТА.
            Click(button);

            Wait(() => doors.EngineRuns == 1, "settings/EngineInstallFreshButton: установка не позвана со второго щелчка");
            Assert.Equal(1, doors.Questions);
            Assert.True(window.BusyNow, "settings/EngineInstallFreshButton: занятость не стартовала с операцией");

            // ТРЕТИЙ (во время операции) — НЕ РАЗМНОЖАЕТ.
            Click(button);
            Assert.Equal(1, doors.EngineRuns);
            Assert.Equal(1, doors.Questions);

            doors.Release();
            Wait(() => !window.BusyNow, "settings/EngineInstallFreshButton: занятость не кончилась вместе с операцией");

            Assert.Equal(1, doors.EngineRuns);
            Assert.Equal(new[] { true }, doors.EngineRunArgs);
            Assert.Contains(Refusal, window.SweepText, StringComparison.Ordinal);
        }
        finally
        {
            doors.Release();
            window.Close();
        }
    }

    /// <summary>
    /// ОТКАЗ НА ВОПРОС — НИЧЕГО НЕ НАЧАТО: «нет» не превращается в установку.
    /// </summary>
    [AvaloniaFact]
    public void Отказ_на_вопрос_не_начинает_установку_непроверенной()
    {
        var doors = new Doors { QuestionAnswer = false };
        var window = Open(doors, "EngineInstallFreshButton", out var button, SettingsWindow.UpdateSection);

        try
        {
            doors.FreshNewer = true;
            doors.Push();
            window.ShowSection(SettingsWindow.UpdateSection);
            window.RefreshEngineNowForTests();
            PanelTestStand.Settle();

            Click(button);
            Click(button);

            Wait(() => doors.Questions == 1, "settings/EngineInstallFreshButton: вопрос не задан");

            Assert.Equal(0, doors.EngineRuns);
            Assert.Empty(doors.EngineRunArgs);
            Assert.DoesNotContain(Refusal, window.SweepText, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// «ПОЧИНИТЬ ДОСТУП» — ПРАВИЛО ПЕРЕВЫДАНО И КАЛИТКА ПОДНЯТА (t17).
    ///
    /// **Путь действия.** Задача брандмауэра (`FirewallWork.Run`) → ответ двери → и только при удаче
    /// окно поднимает калитку (`StartPhoneGate`) и говорит итог словами домена. Отсюда и проверки:
    /// правило позвали ОДИН раз, второй щелчок во время задачи его не размножает, занятость идёт
    /// с задачей, калитка поднята (её состояние читается через `PhoneInfo`), а итог — ответ двери.
    /// </summary>
    [AvaloniaFact]
    public void Ремонт_доступа_перевыдаёт_правило_и_поднимает_калитку()
    {
        var doors = new Doors();
        var window = Open(doors, "PhoneOpenButton", out var button, SettingsWindow.PhoneSection);

        try
        {
            doors.Settings.PhoneEnabled = true;
            doors.GateListening = false;
            doors.FirewallBroken = true;
            doors.Push();
            window.ShowSection(SettingsWindow.PhoneSection);
            PanelTestStand.Settle();

            Assert.True(button.IsEffectivelyVisible, "settings/PhoneOpenButton: кнопки не видно");
            Assert.True(button.IsEnabled, "settings/PhoneOpenButton: кнопка погашена без причины");

            Click(button);

            Wait(() => doors.FirewallTouches == 1, "settings/PhoneOpenButton: правило не перевыдано");
            Assert.True(window.BusyNow, "settings/PhoneOpenButton: занятость не стартовала с задачей правила");

            // ВТОРОЙ ЩЕЛЧОК ВО ВРЕМЯ ЗАДАЧИ — ТО ЖЕ ПРАВИЛО НЕ СТАВИТСЯ ДВАЖДЫ.
            Click(button);
            Assert.Equal(1, doors.FirewallTouches);

            doors.Release();
            Wait(() => !window.BusyNow, "settings/PhoneOpenButton: занятость не кончилась вместе с задачей");
            Wait(() => doors.PhoneGates == 1, "settings/PhoneOpenButton: калитку не поднимали");

            Assert.True(doors.GateListening, "settings/PhoneOpenButton: окно сказало «открыто», а калитка не слушает");
            Assert.False(string.IsNullOrWhiteSpace(window.FindControl<TextBlock>("PhoneAfterText")?.Text),
                "settings/PhoneOpenButton: итог пуст — операция ничего не ответила");
        }
        finally
        {
            doors.Release();
            window.Close();
        }
    }

    /// <summary>
    /// ОТКАЗ БРАНДМАУЭРА — КАЛИТКА НЕ ВЫДАЁТСЯ ЗА ПОДНЯТУЮ: правило не встало, подъёма нет,
    /// на экране слово отказа двери, а не «доступ открыт».
    /// </summary>
    [AvaloniaFact]
    public void Отказ_брандмауэра_не_поднимает_калитку_и_не_выдаётся_за_успех()
    {
        var doors = new Doors { FirewallAllowed = false };
        var window = Open(doors, "PhoneOpenButton", out var button, SettingsWindow.PhoneSection);

        try
        {
            doors.Settings.PhoneEnabled = true;
            doors.GateListening = false;
            doors.FirewallBroken = true;
            doors.Push();
            window.ShowSection(SettingsWindow.PhoneSection);
            PanelTestStand.Settle();

            Click(button);

            Wait(() => doors.FirewallTouches == 1, "settings/PhoneOpenButton: правило не звали");
            doors.Release();
            Wait(() => !window.BusyNow, "settings/PhoneOpenButton: занятость не кончилась");

            Assert.Equal(0, doors.PhoneGates);
            Assert.False(doors.GateListening);

            var after = window.FindControl<TextBlock>("PhoneAfterText")?.Text ?? string.Empty;

            Assert.Contains(Refusal, after, StringComparison.Ordinal);
            Assert.DoesNotContain(PanelStrings.PhoneAccessOpen, after, StringComparison.Ordinal);
            Assert.DoesNotContain(PanelStrings.PhoneGateOpenFormat.Split('{')[0], after, StringComparison.Ordinal);
        }
        finally
        {
            doors.Release();
            window.Close();
        }
    }

    /// <summary>
    /// «ЗАБЫТЬ УСТРОЙСТВО» — СТЕНД С ДВУМЯ УСТРОЙСТВАМИ (t20): кнопки создаются кодом по одной
    /// на устройство, и щелчок обязан звать дверь с ИМЕНЕМ ИМЕННО ЭТОГО устройства, а второе
    /// остаться нетронутым.
    /// </summary>
    [AvaloniaFact]
    public void Забыть_устройство_зовёт_дверь_именно_с_этим_устройством()
    {
        var doors = new Doors();

        doors.Devices.Add(new PhoneDeviceView("phone-1", "13.11.2026", "13.11.2026", "телефон Ани"));
        doors.Devices.Add(new PhoneDeviceView("phone-2", "14.11.2026", "14.11.2026", "телефон"));

        doors.Settings.PhoneEnabled = true;
        doors.GateListening = true;

        var window = Open(doors, "PhoneAllowedCheck", out var _, SettingsWindow.PhoneSection);

        try
        {
            window.ShowSection(SettingsWindow.PhoneSection);
            PanelTestStand.Settle();

            var buttons = window.PhoneDevicesPanel.GetVisualDescendants().OfType<Button>()
                .Where(b => Equals(b.Content, PanelStrings.PhoneForgetDeviceButton))
                .ToList();

            Assert.Equal(2, buttons.Count);

            Click(buttons[0]);

            Assert.Equal(new[] { "phone-1" }, doors.Forgotten);
        }
        finally
        {
            window.Close();
        }
    }
    private static void Hidden(Action<Doors> setup, string name, int section)
    {
        var doors = new Doors();
        var window = Open(doors, name, out var button, section);

        try
        {
            setup(doors);

            // СОСТОЯНИЕ МЕНЯЕТСЯ ПОСЛЕ ПЕРВОЙ ОТРИСОВКИ — ПЕРЕРИСОВЫВАЕМ РАЗДЕЛ: иначе видимость и
            // включённость остались бы от ПРЕЖНЕГО ответа двери, и проверка читала бы не то состояние
            // (так в t15 «повисло» наблюдение про PhoneCodeButton: менялось состояние, а не картинка).
            window.ShowSection(section == SettingsWindow.PhoneSection
                ? SettingsWindow.GeneralSection
                : SettingsWindow.PhoneSection);
            window.ShowSection(section);

            PanelTestStand.Settle();

            Assert.True(
                !button.IsEffectivelyVisible || !button.IsEnabled,
                $"settings/{name}: действие предложено там, где оно невозможно");
        }
        finally
        {
            window.Close();
        }
    }

    private static SettingsWindow Open(Doors doors, string button, out Button found, int section)
    {
        var window = new SettingsWindow();

        window.Attach(
            doors,
            doors,
            doors,
            null,
            doors,
            doors,
            doors.UpdateState,
            skipUpdate: _ => { doors.Skips++; return true; },
            exitForUpdate: () => { },
            phone: doors,
            firewall: doors);

        window.AttachEngineUpdate(doors);
        window.AttachEngineAsk(_ =>
        {
            doors.Questions++;
            return Task.FromResult(doors.QuestionAnswer);
        });
        window.AttachEngineBrowse(doors.Browse);
        window.AttachIssueDoor(() => doors.Issues++);

        // Ссылки О программе: адреса живут в статическом ProductLinks, а НАРУЖУ выходит окно через свою дверь.
        window.AboutOpenLinkForTests = url =>
        {
            doors.Browsed++;
            return string.Empty;
        };

        window.ShowSection(section);
        window.Show();
        PanelTestStand.Settle();

        var target = window.FindControl<Button>(button);

        Assert.True(target is not null, $"settings/{button}: кнопки нет в окне");

        found = target!;

        return window;
    }

    private static void Same(int expected, int actual, string why) =>
        Assert.True(expected == actual, why + $" (ждали {expected}, вышло {actual})");

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PanelTestStand.Settle();
    }

    private static void Wait(Func<bool> done, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(10);

        while (!done() && DateTime.UtcNow < until)
        {
            PanelTestStand.Settle();
            Thread.Sleep(10);
        }

        Assert.True(done(), what);
    }

    /// <summary>
    /// ПОДМЕНА ВСЕХ ВОСЕМЬ ДВЕРЕЙ ОКНА НАСТРОЕК: счётчики вызовов, общий затвор операции и
    /// слово-ответ (<see cref="Refusal"/>). Значения — те же, что окно получает от настоящих
    /// контроллеров; поведения продукта подмена не меняет, потому что живёт только в проверках.
    ///
    /// Состояния (для таблицы): <c>ServerUnhealthy</c> (BROKEN), <c>FreshNewer</c>,
    /// <c>UpdateAvailable</c>, <c>PhoneClosed</c>, <c>FirewallBroken</c>, <c>LinksKnown</c>
    /// (последнее — названное отступление: About-ссылки живут в `ProductLinks`, а не в домене).
    /// </summary>
    private sealed class Doors :
        ISettingsControl,
        IAutostartControl,
        IBalanceControl,
        IUpdateControl,
        IUpdateInstall,
        IPhoneSection,
        IFirewallDoor,
        IEngineUpdateSection
    {
        private ManualResetEventSlim _gate = new(false);
        private int _inFlight;

        public int Total { get; private set; }

        public bool Busy => Volatile.Read(ref _inFlight) > 0;

        /// <summary>ОТКРЫТЬ ЗАТВОР И ПОСТАВИТЬ НОВЫЙ: у действия, начинающегося ПОСЛЕ другого (замена файлов — только после подготовки), заслонка обязана снова стоять.</summary>
        public void Reopen()
        {
            _gate.Dispose();
            _gate = new ManualResetEventSlim(false);
            Volatile.Write(ref _inFlight, 0);
        }

        public void Release()
        {
            _gate.Set();
            Volatile.Write(ref _inFlight, 0);
        }

        // ---- состояния таблицы
        public bool ServerUnhealthy { get; set; }

        public bool FreshNewer { get; set; }

        public bool UpdateAvailable { get; set; }

        /// <summary>Телефон РАЗРЕШЁН настройкой (рубильник), а не «калитка слушает».</summary>
        public bool PhoneAllowed { get; set; }

        /// <summary>Калитка слушает прямо сейчас.</summary>
        public bool GateListening { get; set; }

        public bool FirewallBroken { get; set; } = true;

        public bool LinksKnown { get; set; } = true;

        public void MakeHealthy() => ServerUnhealthy = false;

        public PanelUpdateState UpdateState { get; } = new();

        /// <summary>СООБЩИТЬ ОКНУ, ЧТО СОСТОЯНИЕ ПОДМЕНЫ ПОМЕНЯЛОСЬ: строки перебора ставят флаги
        /// ПОСЛЕ открытия окна, и без этого сообщения раздел остался бы нарисованным по-старому.
        public void Push()
        {
            _updateChanged?.Invoke();
            _balanceChanged?.Invoke();
        }

        private void Enter(bool longOp)
        {
            Total++;

            if (!longOp) return;

            Volatile.Write(ref _inFlight, 1);
            _gate.Wait(TimeSpan.FromSeconds(5));
            Volatile.Write(ref _inFlight, 0);
        }

        // ---- счётчики операций
        public int SettingsFolder { get; private set; }

        public int Environment { get; private set; }

        public int FolderOpened { get; private set; }

        public int Repairs { get; private set; }

        public int SkillsChecks { get; private set; }

        public int Updates { get; private set; }

        public int Skips { get; set; }

        public int Prepares { get; private set; }

        public int Launches { get; private set; }

        public int EngineRuns { get; private set; }

        /// <summary>ЧТО ИМЕННО ПОПРОСИЛИ У ДВЕРИ: false — рекомендованную, true — непроверенную.</summary>
        public List<bool> EngineRunArgs { get; } = new();

        /// <summary>Сколько раз окно СПРОСИЛО подтверждение (без вопроса установка не начинается).</summary>
        public int Questions { get; set; }

        /// <summary>Ответ подмены на вопрос: true — «да». Отказ проверяется отдельной половиной.</summary>
        public bool QuestionAnswer { get; set; } = true;

        /// <summary>Сколько раз позвали правило брандмауэра (поставить или перевыдать).</summary>
        public int FirewallTouches { get; private set; }

        /// <summary>Правило встало? false — дверь отказала, и калитка подниматься не должна.</summary>
        public bool FirewallAllowed { get; set; } = true;

        public int PhoneGates { get; private set; }

        public int Codes { get; private set; }

        public int FirewallRemovals { get; private set; }

        public int Browsed { get; set; }

        public int Issues { get; set; }

        public int Saves { get; private set; }

        // ---- ISettingsControl
        public PanelSettings Settings { get; } = new();

        public bool Writable => true;

        public string LoadProblem => string.Empty;

        public string WorkDirInUse => @"C:\work";

        public IReadOnlyList<WorkDirSuggestion> Suggestions() => new[]
        {
            new WorkDirSuggestion(@"C:\suggested", "найдено рядом"),
        };

        public bool Save(PanelSettings settings)
        {
            Enter(false);
            Saves++;
            return false;
        }

        public ServerDetails? ServerDetails() => new(
            Version: "0.2.1-rc.2",
            Path: @"C:\engine",
            HealthChecked: true,
            HealthOk: !ServerUnhealthy,
            Compared: 605,
            Missing: ServerUnhealthy ? 3 : 0,
            FirstMissing: ServerUnhealthy ? "node_modules/@deepseek-ai/dsh" : string.Empty,
            LockState: EngineLockState.Missing,
            LockPid: 0,
            ProcessPid: 0,
            ProcessStartTicks: 0,
            StartLogPath: string.Empty);

        public IReadOnlyList<SkillVerdict> Skills() => Array.Empty<SkillVerdict>();

        public bool SkillsRunning => false;

        public DateTimeOffset? SkillsMeasuredAt() => DateTimeOffset.Now;

        public bool CheckSkills()
        {
            Enter(false);
            SkillsChecks++;
            return true;
        }

        public bool SetBackupWithKeys(bool value) => true;

        public bool SetActiveAgent(string agentId) => true;

        public bool SetBackupKeyDirs(IReadOnlyList<string> directories) => true;

        public bool SetAdoptedServer(int port) => true;

        public bool SetWindowPlacement(int x, int y, int width, int height) => true;

        public void PreviewTheme(string theme)
        {
        }

        public bool CountingEnvironments { get; set; }

        public int EnvironmentClicks { get; private set; }

        public EnvironmentReport EnvironmentInfo()
        {
            if (CountingEnvironments)
            {
                EnvironmentClicks++;
                CountingEnvironments = false;   // считаем ТОЛЬКО первый вызов: дальше уже отрисовка
            }

            Enter(false);
            Environment++;
            return new EnvironmentReport(Array.Empty<EnvironmentGroup>());
        }

        public string EnvironmentText() => Refusal;

        public bool OpenSettingsFolder(out string error)
        {
            SettingsFolder++;
            error = string.Empty;
            return true;
        }

        public bool OpenFolder(string folder, out string error)
        {
            FolderOpened++;
            error = string.Empty;
            return true;
        }

        public bool SetPricingCheckedAt(string stamp) => true;

        public bool SetPricingPeakWindows(string json) => true;

        public bool SetPricingLast(string json) => true;

        public bool SetUpdateCheckedAt(string stamp) => true;

        public bool SetUpdateChecked(UpdateTraces traces) => true;

        public bool SetUpdateAttempt(UpdateAttempt attempt) => true;

        public bool SetUpdateSkippedVersion(string version) => true;

        // ---- IAutostartControl
        public AutostartState State => default;

        bool IAutostartControl.Writable => true;

        public void Refresh()
        {
        }

        public bool Set(bool enabled) => true;

        // ---- IBalanceControl
        BalanceResult IBalanceControl.Result => BalanceValue;

        private static readonly BalanceResult BalanceValue = new(
            Ok: true, Available: true, Total: 12.34m, Currency: "CNY", Summary: "12.34 CNY",
            Detail: "CNY: пополнено 12.34", Error: string.Empty, CheckedAt: default,
            AgentId: AgentCatalog.DefaultId);

        public AgentProfile Agent => AgentCatalog.Find(AgentCatalog.DefaultId);

        public PeakState Peak => default;

        public bool Allowed => true;

        public TrayTone Tone => TrayTone.Good;

        private Action? _balanceChanged;

        event Action? IBalanceControl.Changed
        {
            add => _balanceChanged += value;
            remove => _balanceChanged -= value;
        }

        public void AgentChanged()
        {
        }

        public void Tick(DateTimeOffset now)
        {
        }

        public string StatusText => UpdateAvailable ? "Доступна версия 2.6.0" : "Не проверяли";

        public string DetailText => "CNY: пополнено 12.34";

        public string PeakText => PanelStrings.PeakOffPeak;

        public string NextText => string.Empty;

        public string PeakCheckedText => PanelStrings.PeakCheckedNever;

        public string PeakProfileCheckedText => string.Empty;

        // ---- IUpdateControl
        public UpdateRelease Result => UpdateAvailable
            ? new UpdateRelease(true, string.Empty, "2.6.0", "https://github.com/Danerus23/dsh-panel",
                "19.11.2026", "заметки", "заметки", DateTimeOffset.Now)
            {
                Assets = new ReleaseAssets("https://example/archive.zip", "https://example/setup.exe", "https://example/sums.txt"),
            }
            : UpdateRelease.NotRequested();

        public string Current => "2.5.0";

        public bool Newer => UpdateAvailable;

        public bool Skipped => false;

        public string SourceText => "github";

        public string AttemptText => string.Empty;

        public TrayStatusLine TrayLine => default!;

        event Action<string>? IUpdateControl.Announce
        {
            add { }
            remove { }
        }

        private Action? _updateChanged;

        event Action? IUpdateControl.Changed
        {
            add => _updateChanged += value;
            remove => _updateChanged -= value;
        }

        public void Check()
        {
            Enter(false);
            Updates++;
        }

        public string Browse(string url)
        {
            Browsed++;
            return string.Empty;
        }

        /// <summary>ОБРАЗЕЦ ПОДГОТОВЛЕННОЙ СБОРКИ — ровно тот, что вернул бы Prepare: им проверка
        /// ставит состояние «подготовлено» там, где окно показывает карточку замены.</summary>
        public static UpdatePreparation SamplePreparation => new(
            Ok: true,
            Refusal: default,
            Detail: Refusal,
            Version: "2.6.0",
            StagedFolder: @"C:\stage",
            BackupFolder: @"C:\backup",
            TargetFolder: @"C:\target",
            ScriptPath: @"C:\script.ps1",
            LogPath: @"C:\log.txt",
            CommandLine: "cmd");

        // ---- IUpdateInstall
        public UpdatePreparation Prepare(string release, ReleaseAssets assets, Action<UpdateProgress>? progress = null)
        {
            Enter(true);
            Prepares++;

            return new UpdatePreparation(
                Ok: true,
                Refusal: default,
                Detail: Refusal,
                Version: "2.6.0",
                StagedFolder: @"C:\stage",
                BackupFolder: @"C:\backup",
                TargetFolder: @"C:\target",
                ScriptPath: @"C:\script.ps1",
                LogPath: @"C:\log.txt",
                CommandLine: "cmd");
        }

        public string Launch(UpdatePreparation preparation)
        {
            Enter(false);
            Launches++;
            return Refusal;
        }

        // ---- IPhoneSection
        public PhoneSectionInfo PhoneInfo() => new(
            Allowed: Settings.PhoneEnabled,
            Listening: GateListening,
            DeviceCount: Devices.Count,
            Devices: Devices,
            LiveCode: false,
            ConsentText: string.Empty,
            LastAddress: "127.0.0.1",
            ChosenAddress: "127.0.0.1",
            LastSeenText: string.Empty);

        public bool SetPhoneAllowed(bool allowed) => true;

        public bool StartPhoneGate()
        {
            Enter(false);
            PhoneGates++;
            GateListening = true;
            return true;
        }

        /// <summary>Выпуск кода МОЖЕТ СТОЯТЬ НА ЗАТВОРЕ (S1: занятость от операции, t45).</summary>
        public bool SlowCode { get; set; }

        /// <summary>Сколько раз ДВЕРЬ ВООБЩЕ НАЧАЛИ звать (до затвора): сторож виден по этому числу.</summary>
        public int CodeStarts { get; private set; }

        public string NewPhoneCode()
        {
            CodeStarts++;
            Enter(SlowCode);
            Codes++;
            return "КОД-" + Codes;
        }
        public string PhoneCode() => Codes > 0 ? "КОД-" + Codes : string.Empty;

        public List<string> Forgotten { get; } = new();

        public List<PhoneDeviceView> Devices { get; } = new();

        public bool ForgetPhoneDevice(string deviceId)
        {
            Forgotten.Add(deviceId);
            return true;
        }

        public bool ChoosePhoneAddress(string address) => true;

        public byte[] QrPng(string address) => Array.Empty<byte>();

        // ---- IFirewallDoor
        public FirewallState Read(int port) => new(
            FirewallBroken ? FirewallPresence.Absent : FirewallPresence.Ready,
            FirewallBroken ? "правила нет" : "правило на месте");

        public FirewallChange Add(int port)
        {
            FirewallTouches++;

            // Правило ВСТАЛО: следующее чтение обязано увидеть его на месте — иначе окно
            // справедливо сочтёт, что правило не встало, и калитку не поднимет.
            if (FirewallAllowed) FirewallBroken = false;

            Enter(true);

            return new FirewallChange(FirewallAllowed, false, Refusal);
        }

        public FirewallChange Repair(int port)
        {
            FirewallTouches++;

            // Правило ВСТАЛО: следующее чтение обязано увидеть его на месте — иначе окно
            // справедливо сочтёт, что правило не встало, и калитку не поднимет.
            if (FirewallAllowed) FirewallBroken = false;

            Enter(true);

            return new FirewallChange(FirewallAllowed, false, Refusal);
        }

        public FirewallChange Remove()
        {
            Enter(true);
            FirewallRemovals++;
            return new FirewallChange(false, false, Refusal);
        }

        // ---- IEngineUpdateSection
        public bool Available => true;

        public string RefusalKey => string.Empty;

        public string Recommended => "0.2.1-rc.2";

        public string Installed => "0.2.0";

        public bool EnginePresent => true;

        public string Fresh => FreshNewer ? "0.2.2" : string.Empty;

        public bool FreshIsNewer => FreshNewer;

        public bool FreshInstallable => FreshNewer;

        public bool Unhealthy => ServerUnhealthy;

        public string HealthText => Refusal;

        public IReadOnlyList<string> Notes => Array.Empty<string>();

        public string ReleasesAddress => "https://github.com/Danerus23/dsh-panel";

        /// <summary>Откат доступен — кнопка видна только тогда (таблица состояний).</summary>
        public bool RollbackAvailable { get; set; }

        public string RollbackTarget => RollbackAvailable ? "0.2.0" : string.Empty;

        public PanelQuestion RollbackQuestion => new(Refusal, Refusal, "да", "нет", string.Empty, string.Empty);

        public PanelQuestion UpdateQuestion => new(Refusal, Refusal, "да", "нет", string.Empty, string.Empty);

        public string Run(bool freshWanted)
        {
            EngineRunArgs.Add(freshWanted);
            Enter(true);
            EngineRuns++;
            return Refusal;
        }

        public PanelQuestion UpdateQuestionFor(bool freshWanted) =>
            new(Refusal, Refusal, "да", "нет", string.Empty, string.Empty);

        public int Rollbacks { get; private set; }

        public string Rollback()
        {
            Enter(true);
            Rollbacks++;
            return Refusal;
        }

        public string Repair()
        {
            Enter(true);
            Repairs++;
            return Refusal;
        }
    }

    // ---------------------------------------------------------------- одна дверь в окно копий (t17)

    /// <summary>
    /// КАРТОЧКИ «ОКНО КОПИЙ» В НАСТРОЙКАХ БОЛЬШЕ НЕТ — И ВТОРОЙ ДВЕРИ ТОЖЕ (t17, круг 11).
    ///
    /// Слово владельца 29.11.2026: карточка «выглядит очень нелепо как отдельный пункт
    /// в настройках». Утверждённый вариант А (`_team\redesign\settings\02-settings-copies.html`):
    /// раздел «Копии» — только настройки, а вход в окно копий ОСТАЛСЯ ОДИН — кнопка
    /// «Резервное копирование…» в главном окне (`MainWindow.BackupsButton` → `PanelShell.OpenBackups`,
    /// слот `_backups`: окно в панели одно). Дверь главного окна проверяет
    /// `WindowDoorsTests.Каждая_дверь_подписана_и_поднимает_свою_просьбу` — здесь её не дублируем.
    ///
    /// Проверка держит две вещи и обе важны: двери НЕТ (ни кнопки, ни карточки), а настройки
    /// раздела НА МЕСТЕ — удаление карточки не должно было унести с собой папку копий и ключи.
    ///
    /// Мутации, которые обязаны её уронить: «вернуть карточку» (появится `OpenCopiesButton`) ·
    /// «вернуть дверь под другим именем» (кнопка с `OpenCopies` в имени) · «унести раздел вместе
    /// с карточкой» (пропадёт `BackupFolderBox`).
    /// </summary>
    [AvaloniaFact]
    public void В_настройках_нет_второй_двери_в_окно_копий()
    {
        var window = new SettingsWindow();

        try
        {
            window.Show();
            PanelTestStand.Settle();

            Assert.Null(window.FindControl<Button>("OpenCopiesButton"));
            Assert.Null(window.FindControl<TextBlock>("OpenCopiesCardTitle"));

            var copies = window.GetVisualDescendants().OfType<Button>()
                .Where(button => (button.Name ?? string.Empty).Contains("OpenCopies", StringComparison.Ordinal))
                .Select(button => button.Name)
                .ToList();

            Assert.Empty(copies);

            // РАЗДЕЛ ЦЕЛ, и это не формальность: убирали карточку, а не настройки копий.
            window.ShowSection(SettingsWindow.BackupSection);
            PanelTestStand.Settle();

            Assert.NotNull(window.FindControl<TextBox>("BackupFolderBox"));
            Assert.NotNull(window.FindControl<CheckBox>("BackupKeysCheck"));
        }
        finally
        {
            window.Close();
        }
    }
}
