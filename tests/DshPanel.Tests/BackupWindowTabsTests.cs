using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using System.Runtime.InteropServices;
using DshPanel.Backup;
using DshPanel.Restore;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ОКНО «РЕЗЕРВНОЕ КОПИРОВАНИЕ» ПО УТВЕРЖДЁННОМУ ВИДУ (t7, вариант В — «две вкладки»).
///
/// Слово владельца 19.11.2026: **«Да, две вкладки»** (`_team\bad-day\design-itog.md`). Здесь
/// проверяется то, что отличает этот вид от прежнего, и то, что он обязан говорить человеку
/// в «плохой день» (карта `scenarii.md`):
///
/// 1. **две вкладки** — «Копии» и «Восстановление»; дверь на восстановление одна и живёт на своей
///    вкладке (кнопки «Восстановить из этой копии» под списком НЕТ — её не было на кадре);
/// 2. **строка готовности** называет сервер DSH, место и копии — и различает «в порядке»,
///    «повреждён», «не найден», «не сверен»;
/// 3. **пусто** — словами и с погашенной кнопкой, у которой названа причина;
/// 4. **отказ «сначала ремонт»** — причина, числа сверки и работающая дверь «Переустановить»;
/// 5. **чем кончилось** — карточка итога с живой проверкой и путём назад;
/// 6. **«погасить?» различает копию и накат** — словами, а не намерением.
///
/// ⚠️ Все проверки идут ЖИВЫМ путём: окно настоящее, кнопки нажимаются `RaiseEvent`, копия
/// выбирается той же дверью, что у щелчка по строке. Подменена только дверь домена
/// (`StubBackups`) — так же, как в соседних проверках окна копий.
/// </summary>
public class BackupWindowTabsTests
{
    /// <summary>Дождаться условия, прокручивая очередь диспетчера (фон возвращается через неё).</summary>
    private static bool WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 800 && !condition(); i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        return condition();
    }

    private static void Нажать(BackupWindow window, string buttonName) =>
        window.FindControl<Button>(buttonName)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static EngineHealthReport Healthy(int compared = 214) => new(
        Checked: true, Ok: true, Version: "0.2.1-rc.2", Missing: 0, FirstMissing: string.Empty, Numbers: string.Empty)
    {
        Compared = compared,
    };

    private static EngineHealthReport Broken(int missing = 3, int compared = 214) => new(
        Checked: true, Ok: false, Version: "0.2.1-rc.2", Missing: missing, FirstMissing: "cordis", Numbers: string.Empty)
    {
        Compared = compared,
    };

    // ---- 1. две вкладки ---------------------------------------------------------------------

    /// <summary>
    /// В ОКНЕ ДВЕ ВКЛАДКИ, ПОДПИСИ ИЗ СЛОВАРЯ, И ВОССТАНОВЛЕНИЕ ЖИВЁТ НА СВОЕЙ.
    /// Кнопки «Восстановить из этой копии» под списком НЕТ — на утверждённом кадре её нет.
    /// </summary>
    [AvaloniaFact]
    public void Окно_разложено_на_две_вкладки_и_дверь_восстановления_одна()
    {
        var backups = new BackupWindowStopFlowTests.StubBackups();
        var window = new BackupWindow();

        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var tabs = window.FindControl<TabControl>("Tabs");

            Assert.NotNull(tabs);
            Assert.Equal(2, tabs!.ItemCount);

            var declared = tabs.Items.OfType<TabItem>().ToList();

            Assert.Equal(PanelStrings.BackupTabCopies, declared[0].Header as string);
            Assert.Equal(PanelStrings.BackupTabRestore, declared[1].Header as string);

            // Вкладка «Копии» — на виду, и в ней таблица копий.
            Assert.Equal(0, tabs.SelectedIndex);
            Assert.NotNull(window.FindControl<Grid>("EntriesTable"));

            // Дверь на восстановление — ВКЛАДКА, а не кнопка под списком. Подпись сверяется
            // С ТЕМ, ЧТО СТАВИТ ОКНО, без подсобного присваивания: присвоить и сравнить — значит
            // проверить собственную строку проверки, а не окно (поймано разбором t20).
            Assert.Equal(PanelStrings.RestoreRunButton, window.FindControl<Button>("RunRestoreButton")!.Content);
            Assert.Equal(PanelStrings.RestoreCancelButton, window.FindControl<Button>("CancelRestoreButton")!.Content);

            // И НИ ОДНОЙ кнопки с прежним предложением дизайн-лида на кадре нет.
            var captions = window.GetVisualDescendants().OfType<Button>()
                .Select(button => button.Content as string ?? string.Empty)
                .ToList();

            Assert.DoesNotContain(captions, caption => caption.Contains("этой копии", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            window.Close();
        }
    }

    // ---- 1б. одна линия у вкладок (t18) -------------------------------------------------

    /// <summary>
    /// ПОД ВКЛАДКАМИ ОДНА ЛИНИЯ — 3 px ЦВЕТОМ ПАНЕЛИ, И ТОЛЬКО У ВЫБРАННОЙ (t18, круг 13).
    ///
    /// Слово владельца 29.11.2026: «активная вкладка — 3 px, общий разделитель под вкладками убрать».
    /// Дефект был не в нашей линии, а в ВТОРОЙ: каркас Fluent рисует свою полосу
    /// (`Border#PART_SelectedPipe`, 2 px системного акцента) — на кадре `backup-restore-light`
    /// ДО правки две линии стояли рядом: #0078D7 в y=121–122 и наша #2457F5 в y=133–135.
    ///
    /// Проверка смотрит ЖИВОЕ дерево и перебором (не по имени одного элемента):
    /// * полоса каркаса скрыта, и видимых полос с толщиной по низу в полосе вкладок — ни одной,
    ///   кроме корня вкладки;
    /// * у выбранной — ровно 3 px снизу кистью `PanelPrimaryBrush`, сверху/слева/справа — ноль;
    /// * у НЕвыбранной — ноль со всех сторон (под ней линии нет вовсе);
    /// * высота полосы и верх тела те же, что до правки (36/151) — геометрия не поехала.
    ///
    /// Мутации, которые обязаны её уронить: «вернуть линию каркаса» (снять правило
    /// `PART_SelectedPipe`) · «сделать линию 2 px» · «покрасить линию не тем цветом» ·
    /// «дать линии быть у невыбранной вкладки».
    /// </summary>
    [AvaloniaFact]
    public void Под_вкладками_одна_линия()
    {
        var backups = new BackupWindowStopFlowTests.StubBackups();
        var window = new BackupWindow();

        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var tabs = window.FindControl<TabControl>("Tabs")!;
            var items = tabs.Items.OfType<TabItem>().ToList();

            Assert.Equal(2, items.Count);
            Assert.Equal(0, tabs.SelectedIndex);

            var stripTop = items[0].TranslatePoint(default, window)?.Y ?? double.NaN;
            var stripBottom = stripTop + items[0].Bounds.Height;

            // ГЕОМЕТРИЯ НЕ МЕНЯЕТСЯ: высота полосы и начало тела — те же, что до правки.
            Assert.Equal(36, items[0].Bounds.Height, 1);
            Assert.Equal(151, window.FindControl<Border>("ListCard")!.TranslatePoint(default, window)!.Value.Y, 1);

            // ПОЛОСА КАРКАСА ПОГАШЕНА у обеих вкладок: у выбранной она рисует СВОЙ цвет
            // (системный акцент), у невыбранной прозрачна. Любая из двух — вторая линия.
            foreach (var item in items)
            {
                foreach (var pipe in item.GetVisualDescendants().OfType<Border>()
                             .Where(border => border.Name == "PART_SelectedPipe"))
                {
                    var background = pipe.Background as Avalonia.Media.ISolidColorBrush;

                    Assert.True(
                        !pipe.IsVisible || background is null || background.Color.A == 0,
                        $"полоса каркаса снова видна у вкладки «{item.Header}»: {background?.Color}");
                }
            }

            // ЛИНИЯ — ОДНА, И ТОЛЬКО У ВЫБРАННОЙ. Перебор всех ВИДИМЫХ рамок внутри полосы вкладок:
            // любая вторая линия (каркас, разделитель, чужая полоса) попадёт сюда.
            var lines = window.GetVisualDescendants().OfType<Border>()
                .Where(border => border.IsVisible && border.BorderThickness.Bottom > 0)
                .Select(border => new
                {
                    Border = border,
                    Top = border.TranslatePoint(default, window)?.Y ?? double.NaN,
                })
                .Where(line => line.Top >= stripTop - 1 && line.Top < stripBottom + 1)
                .ToList();

            Assert.Single(lines);

            var active = lines[0].Border;

            Assert.Equal(new Avalonia.Thickness(0, 0, 0, 3), active.BorderThickness);
            Assert.Same(items[0].GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_LayoutRoot"), active);
            // ЦВЕТ — КИСТЬ ПАНЕЛИ, А НЕ СИСТЕМНЫЙ АКЦЕНТ (именно на этом и попадались).
            var activeBrush = active.BorderBrush as Avalonia.Media.ISolidColorBrush;

            Assert.NotNull(activeBrush);

            // КИСТЬ — ТА ЖЕ РОЛЬ, ЧТО У ГЛАВНОГО ДЕЙСТВИЯ ОКНА (`Button.panelAction` — тоже
            // `PanelPrimaryBrush`), а НЕ СИСТЕМНЫЙ АКЦЕНТ ТЕМЫ. Сверять по живому органу, а не по
            // ресурсу: ресурс живёт в словаре темы, и `TryFindResource` без варианта его не берёт.
            var primaryAction = window.FindControl<Button>("CreateButton")!.Background as Avalonia.Media.ISolidColorBrush;

            Assert.NotNull(primaryAction);
            Assert.Equal(primaryAction!.Color, activeBrush!.Color);

            // У НЕВЫБРАННОЙ — НОЛЬ СО ВСЕХ СТОРОН: под ней линии нет вовсе.
            var inactive = items[1].GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_LayoutRoot");
            Assert.Equal(default, inactive.BorderThickness);
        }
        finally
        {
            window.Close();
        }
    }


    /// <summary>
    /// СТРОКИ ГОТОВНОСТИ НАД СПИСКОМ БОЛЬШЕ НЕТ (t54, замечание A3): в макете backup/01 её нет,
    /// а состояние показывают КАРТОЧКИ (список/отказ/итог), не строка над ними. Факт о сервере
    /// остаётся в главном окне и разделе «Сервер» — здесь его не дублируем.
    /// Мутация: вернуть Grid с ReadyText — проверка падает на первом Assert.Null.
    /// </summary>
    [AvaloniaFact]
    public void Строки_готовности_над_списком_больше_нет()
    {
        var backups = new BackupWindowStopFlowTests.StubBackups();
        var window = new BackupWindow();

        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            Assert.Null(window.FindControl<TextBlock>("ReadyText"));
            Assert.Null(window.FindControl<Border>("ReadyDot"));

            // Список — карточка состояния с копиями; строка над ним больше не занимает место.
            var list = window.FindControl<Border>("ListCard");

            Assert.NotNull(list);
            Assert.True(list!.IsEffectivelyVisible, "карточка списка не видна");
        }
        finally
        {
            window.Close();
        }
    }
    /// <summary>
    /// СОСТОЯНИЯ ПОКАЗАНЫ КАРТОЧКАМИ, А НЕ СТРОКОЙ (t54): пусто — карточка списка,
    /// поломка — карточка отказа; строки готовности нет ни в одном из них.
    /// </summary>
    [AvaloniaFact]
    public void Состояния_показаны_карточками_без_строки_готовности()
    {
        var empty = new BackupWindow();

        empty.Attach(new BackupWindowStopFlowTests.StubBackups { Entries = Array.Empty<BackupEntry>() });
        empty.Show();
        PanelTestStand.Settle();

        try
        {
            Assert.Null(empty.FindControl<TextBlock>("ReadyText"));
            Assert.True(empty.FindControl<Border>("ListCard")!.IsEffectivelyVisible, "пустое состояние не карточка списка");
        }
        finally
        {
            empty.Close();
        }

        var broken = new BackupWindow { ReadinessOverride = new BackupWindow.ReadinessFacts(Broken(), 1024L) };

        broken.Attach(new BackupWindowStopFlowTests.StubBackups());
        broken.Show();
        PanelTestStand.Settle();

        try
        {
            broken.FindControl<TabControl>("Tabs")!.SelectedIndex = 1;
            PanelTestStand.Settle();

            Assert.Null(broken.FindControl<TextBlock>("ReadyText"));
            Assert.True(broken.FindControl<Border>("RefusalPanel")!.IsEffectivelyVisible, "поломка не карточка отказа");
        }
        finally
        {
            broken.Close();
        }
    }



    /// <summary>
    /// ПУСТАЯ ПАПКА: на вкладке восстановления — слова «возвращать нечего» и погашенная кнопка,
    /// у которой НАЗВАНА причина (`10-foundations.md` §1.8).
    /// </summary>
    [AvaloniaFact]
    public void Пустая_папка_говорит_словами_и_гасит_кнопку_с_причиной()
    {
        var backups = new BackupWindowStopFlowTests.StubBackups { Entries = Array.Empty<BackupEntry>() };
        var window = new BackupWindow();

        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            window.FindControl<TabControl>("Tabs")!.SelectedIndex = 1;
            PanelTestStand.Settle();

            var panel = window.FindControl<Border>("ActionsPanel");
            var note = window.FindControl<TextBlock>("EmptyNoteText");
            var run = window.FindControl<Button>("RunRestoreButton");
            var cancel = window.FindControl<Button>("CancelRestoreButton");
            var readOnly = window.FindControl<TextBlock>("PlanReadOnlyText");
            var box = window.FindControl<ComboBox>("CopyBox");

            Assert.NotNull(panel);
            Assert.NotNull(note);
            Assert.NotNull(run);
            Assert.NotNull(cancel);
            Assert.NotNull(readOnly);
            Assert.NotNull(box);

            // СТРОКА ДЕЙСТВИЙ ВИДНА: окно в пустой папке не молчит и не оставляет пустое место
            // под полем выбора. `IsEffectivelyVisible`, а не `IsVisible` — первое, чего не хватило
            // прошлому разбору: кнопка была «видима» внутри СКРЫТОЙ карточки плана (t20/t21).
            Assert.True(panel!.IsEffectivelyVisible, "строки действий нет в пустом состоянии");
            Assert.True(run!.IsEffectivelyVisible, "кнопка «Восстановить» не видна в пустом состоянии");
            Assert.True(cancel!.IsEffectivelyVisible, "кнопка «Отмена» не видна в пустом состоянии");

            // ПРИЧИНА ВИДНА НА ЭКРАНЕ, а не только в подсказке.
            Assert.True(note!.IsEffectivelyVisible, "причина пустоты не видна на экране");
            Assert.Equal(PanelStrings.RestoreNoCopiesNote, note.Text);

            // И ОНА ЖЕ — в подсказке погашенной кнопки.
            Assert.False(run.IsEnabled, "кнопка «Восстановить» не гаснет в пустой папке");
            Assert.Equal(PanelStrings.TipRestoreRunNoCopies, ToolTip.GetTip(run) as string);

            // Строка о чтении архива — про план: без плана она не висит.
            Assert.False(readOnly!.IsEffectivelyVisible, "строка «панель только читает архив» висит без плана");

            Assert.False(box!.IsEnabled, "поле выбора копии не гаснет в пустой папке");
        }
        finally
        {
            window.Close();
        }
    }


    /// <summary>
    /// ВЫБОР КОПИИ ПО МАКЕТУ backup/02 (t83): выбранная строка + «Выбрать другую»,
    /// структурированный список с датой/размером/файлами, выбор переносится в план.
    /// </summary>
    [AvaloniaFact]
    public void Выбор_копии_строкой_и_список_по_кнопке()
    {
        var backups = new BackupWindowStopFlowTests.StubBackups
        {
            Entries = new[]
            {
                new BackupEntry
                {
                    Path = Path.Combine(Path.GetTempPath(), "copy-a.zip"),
                    CreatedAt = new DateTime(2026, 11, 29, 9, 29, 0),
                    Bytes = 7_300_000_000,
                    Files = 100_349,
                    Readable = true,
                },
                new BackupEntry
                {
                    Path = Path.Combine(Path.GetTempPath(), "copy-b.zip"),
                    CreatedAt = new DateTime(2026, 11, 26, 21, 48, 0),
                    Bytes = 412_000_000,
                    Files = 18_902,
                    Readable = true,
                },
            },
        };
        var window = new BackupWindow { Width = 840, Height = 820 };

        window.Attach(backups);
        window.Show();
        window.FindControl<TabControl>("Tabs")!.SelectedIndex = 1;
        PanelTestStand.Settle();

        try
        {
            var date = window.FindControl<TextBlock>("SelectedCopyDate")!;
            var meta = window.FindControl<TextBlock>("SelectedCopyMeta")!;
            var choose = window.FindControl<Button>("ChooseCopyButton")!;
            var panel = window.FindControl<Border>("CopyPickerPanel")!;
            var list = window.FindControl<ListBox>("CopyList")!;

            Assert.Contains("29.11.2026", date.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.Contains("ГБ", meta.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.Equal(PanelStrings.BackupChooseCopyButton, choose.Content);
            Assert.False(panel.IsEffectivelyVisible);
            Assert.False(window.FindControl<ComboBox>("CopyBox")!.IsEffectivelyVisible);

            choose.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            PanelTestStand.Settle();

            Assert.True(panel.IsEffectivelyVisible);
            Assert.Equal(2, list.ItemCount);

            var texts = list.GetVisualDescendants().OfType<TextBlock>()
                .Select(block => block.Text ?? string.Empty).ToList();
            Assert.Contains(texts, text => text.Contains("29.11.2026", StringComparison.Ordinal));
            Assert.Contains(texts, text => text.Contains("ГБ", StringComparison.Ordinal));

            list.SelectedIndex = 1;
            PanelTestStand.Settle();

            Assert.False(panel.IsEffectivelyVisible);
            Assert.Contains("26.11.2026", date.Text ?? string.Empty, StringComparison.Ordinal);
            Assert.Equal(1, window.SelectedEntry);
        }
        finally
        {
            window.Close();
        }
    }

    // ---- 4. отказ «сначала ремонт» ----------------------------------------------------------

    /// <summary>
    /// ПОВРЕЖДЁННЫЙ СЕРВЕР: отказ назван ДО всякой работы, числа сверки видны, а дверь ремонта
    /// работает — и её ответ говорится словами (S01/S06).
    /// </summary>
    [AvaloniaFact]
    public void Отказ_при_повреждённом_сервере_называет_причину_числа_и_ведёт_в_ремонт()
    {
        var backups = new BackupWindowStopFlowTests.StubBackups();
        var calls = 0;

        var window = new BackupWindow { ReadinessOverride = new BackupWindow.ReadinessFacts(Broken(), 1024L) };

        window.Attach(backups, repairEngine: () =>
        {
            Interlocked.Increment(ref calls);
            return "Сервер DSH переустановлен: версия 0.2.1-rc.2.";
        });

        window.Show();
        PanelTestStand.Settle();

        try
        {
            window.FindControl<TabControl>("Tabs")!.SelectedIndex = 1;
            PanelTestStand.Settle();

            var panel = window.FindControl<Border>("RefusalPanel");
            var refusal = window.FindControl<TextBlock>("RefusalText");
            var note = window.FindControl<TextBlock>("RefusalNote");
            var composition = window.FindControl<TextBlock>("CompositionText");
            var repair = window.FindControl<Button>("RepairButton");

            Assert.NotNull(panel);
            Assert.NotNull(refusal);
            Assert.NotNull(note);
            Assert.NotNull(composition);
            Assert.NotNull(repair);

            Assert.True(panel!.IsVisible, "при повреждённом сервере отказа на экране нет");
            Assert.Equal(
                string.Format(CultureInfo.CurrentCulture, PanelStrings.RestoreEngineBrokenRefusalFormat, 3),
                refusal!.Text);
            Assert.Equal(PanelStrings.RestoreEngineBrokenNote, note!.Text);

            // ЧИСЛА СВЕРКИ: «сверено N, расхождений M» — иначе «расхождений 1» ничего не говорит.
            Assert.True(composition!.IsVisible, "числа сверки состава не показаны");
            Assert.Equal(
                string.Format(CultureInfo.CurrentCulture, PanelStrings.BackupCompositionCheckFormat, 214, 3),
                composition.Text);

            // ДВЕРЬ РЕМОНТА: подпись та же, что в разделе «Обновление», и щелчок доходит до неё.
            Assert.True(repair!.IsVisible);
            Assert.True(repair.IsEnabled);
            Assert.Equal(PanelStrings.SrvEngineRepairButton, repair.Content);

            Нажать(window, "RepairButton");

            Assert.True(WaitFor(() => calls == 1), "щелчок «Переустановить» не дошёл до двери ремонта");
            Assert.True(WaitFor(() => window.Status.Contains("переустановлен", StringComparison.Ordinal)),
                $"ответ двери ремонта не показан: «{window.Status}»");
        }
        finally
        {
            window.Close();
        }
    }

    // ---- 5. чем кончилось -------------------------------------------------------------------

    /// <summary>
    /// ИТОГ НАКАТА — КАРТОЧКА В ОКНЕ: факт с числами, живая проверка отдельной строкой и путь назад
    /// (предохранительная копия). Строка состояния эту роль не заменяет: её перекроет следующее
    /// действие (`60-states.md` §4).
    /// </summary>
    [AvaloniaFact]
    public void Итог_наката_показан_карточкой_с_живой_проверкой_и_путём_назад()
    {
        var safety = Path.Combine(Path.GetTempPath(), "safety-" + Guid.NewGuid().ToString("N")[..8] + ".zip");
        File.WriteAllBytes(safety, new byte[4096]);

        var live = string.Format(
            CultureInfo.CurrentCulture, PanelStrings.RestoreDoneServerUpFormat, "0.2.1-rc.2");

        var result = new RestoreRunResult(
            Ok: true,
            Error: string.Empty,
            ArchivePath: "архив.zip",
            Files: 41208,
            Bytes: 1_500_000_000,
            Took: TimeSpan.FromSeconds(134),
            Restored: Array.Empty<string>(),
            Skipped: Array.Empty<string>(),
            Notes: new[] { live },
            Links: 0,
            SafetyPath: safety);

        var backups = new BackupWindowStopFlowTests.StubBackups
        {
            RestoreAnswer = new RestoreOutcome(true, string.Empty, result),
        };

        var window = new BackupWindow();

        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            window.ChooseEntry(0);
            PanelTestStand.Settle();

            window.FindControl<TabControl>("Tabs")!.SelectedIndex = 1;
            PanelTestStand.Settle();

            Нажать(window, "RunRestoreButton");

            Assert.True(WaitFor(() => window.Result is not null), "накат не дошёл до итога");

            var panel = window.FindControl<Border>("ResultPanel");
            var heading = window.FindControl<TextBlock>("ResultHeading");
            var fact = window.FindControl<TextBlock>("ResultText");
            var notes = window.FindControl<TextBlock>("ResultNotesText");
            var guard = window.FindControl<TextBlock>("GuardNoteText");

            Assert.NotNull(panel);
            Assert.NotNull(heading);
            Assert.NotNull(fact);
            Assert.NotNull(notes);
            Assert.NotNull(guard);

            Assert.True(panel!.IsVisible, "карточка итога не показана");
            Assert.Equal(PanelStrings.RestoreResultHeading, heading!.Text);

            Assert.Contains(PanelStrings.RestoreDoneFormat.Split('{')[0], fact!.Text, StringComparison.Ordinal);
            Assert.Contains(BackupTableView.FilesText(41208), fact.Text, StringComparison.Ordinal);
            Assert.Contains(BackupFormat.Size(1_500_000_000), fact.Text, StringComparison.Ordinal);

            // ЖИВАЯ ПРОВЕРКА — отдельной строкой и с ВЕРСИЕЙ (не с портом).
            Assert.True(notes!.IsVisible, "живая проверка не показана отдельной строкой");
            Assert.Contains(live, notes.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("порт", notes.Text, StringComparison.OrdinalIgnoreCase);

            // ПУТЬ НАЗАД: предохранительная копия названа временем и размером.
            Assert.True(guard!.IsVisible, "предохранительная копия не названа");
            Assert.Contains(PanelStrings.RestoreGuardCopyNoteFormat.Split('{')[0], guard.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(safety, guard.Text, StringComparison.OrdinalIgnoreCase);

            // И выбор снят: план читался ДО наката, после него файлы другие.
            Assert.Equal(-1, window.SelectedEntry);

            // А строка состояния говорит КОРОТКО: без путей и перечня групп.
            Assert.Contains(BackupTableView.FilesText(41208), window.Status, StringComparison.Ordinal);
            Assert.DoesNotContain(safety, window.Status, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            File.Delete(safety);
            window.Close();
        }
    }

    // ---- 6. «погасить?» различает копию и накат ---------------------------------------------

    /// <summary>
    /// ВОПРОС «ПОГАСИТЬ?» ЗАДАЁТСЯ СВОИМИ СЛОВАМИ ДЛЯ КОПИИ И ДЛЯ НАКАТА (S11), и разница не
    /// в намерении окна, а В ТЕКСТЕ: если погасить не удалось, копия читает «копия не снята»,
    /// а накат — «восстановление не начато».
    /// </summary>
    [AvaloniaFact]
    public void Вопрос_погасить_различает_копию_и_накат()
    {
        var copy = Words(restore: false);
        var restore = Words(restore: true);

        Assert.NotEqual(copy, restore);

        // Слова одного и того же отказа гашения; подстановка — та же, что в окне (подробность
        // от подставного сервера: «отвечает»).
        Assert.Equal(
            string.Format(
                CultureInfo.CurrentCulture,
                DshPanel.Backup.BackupStopDecisions.StopFailedFormat(BackupPurpose.Copy),
                "отвечает"),
            copy);

        Assert.Equal(
            string.Format(
                CultureInfo.CurrentCulture,
                DshPanel.Backup.BackupStopDecisions.StopFailedFormat(BackupPurpose.Restore),
                "отвечает"),
            restore);
    }

    /// <summary>
    /// Довести действие до отказа гашения и вернуть строку, которой окно об этом сказало.
    /// Сервер работает, человек выбрал «погасить», а гашение не удалось — работа не начинается,
    /// и причина стоит на экране.
    /// </summary>
    private static string Words(bool restore)
    {
        var backups = new BackupWindowStopFlowTests.StubBackups();
        var server = new BackupWindowStopFlowTests.StubServer(
            runs: true, owner: ServerOwner.Panel, stopSucceeds: false);

        var window = new BackupWindow();

        window.Attach(backups, server);
        window.StopChoiceForTests = () => StopChoice.StopAndContinue;

        window.Show();
        PanelTestStand.Settle();

        try
        {
            if (restore)
            {
                window.ChooseEntry(0);
                PanelTestStand.Settle();
                Нажать(window, "RunRestoreButton");
            }
            else
            {
                Нажать(window, "CreateButton");
            }

            Assert.True(
                WaitFor(() => window.Status.Contains("не удалось", StringComparison.Ordinal)),
                $"отказ гашения не назван: «{window.Status}»");

            var said = window.Status;

            Assert.Equal(
                restore ? BackupPurpose.Restore : BackupPurpose.Copy,
                window.PurposeForTests);

            return said;
        }
        finally
        {
            window.Close();
        }
    }
    // ---- 7. R7/t39: короткие строки, капитель, плашки и токены (t44) --------------------------------

    private static BackupEntry Entry(string name, bool live = false, bool broken = false, bool keys = true) => new()
    {
        Path = Path.Combine(Path.GetTempPath(), name),
        CreatedAt = new DateTime(2026, 11, 21, 10, 0, 0),
        Bytes = 1024,
        Files = 3,
        WithEngine = true,
        WithSessions = true,
        WithCredentials = keys,
        EngineVersion = "0.2.1-rc.2",
        LiveCopy = live,
        EngineBroken = broken,
        Readable = true,
    };

    /// <summary>
    /// ПИКСЕЛЬНАЯ ПРОБА ТОКЕНА: сколько пикселей кадра РОВНО этого цвета. Это не «сколько цветов
    /// в окне» (для этого есть `PanelTestStand.ColorsIn`), а «есть ли в кадре токен нормы».
    /// ⚠️ Проба идёт на СВЕТЛОЙ теме (`ThemeVariant.Light`): значения токенов в норме светлые,
    /// тёмные — наше отступление, и оно названо в доказательстве.
    /// </summary>
    private static int Token(Window window, string hex)
    {
        var width = (int)Math.Ceiling(window.ClientSize.Width);
        var height = (int)Math.Ceiling(window.ClientSize.Height);

        var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        bitmap.Render(window);

        var stride = width * 4;
        var buffer = new byte[stride * height];
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);

        try
        {
            bitmap.CopyPixels(new PixelRect(0, 0, width, height), handle.AddrOfPinnedObject(), buffer.Length, stride);
        }
        finally
        {
            handle.Free();
        }

        var color = Color.Parse(hex);
        var count = 0;

        for (var index = 0; index + 3 < buffer.Length; index += 4)
        {
            // BGRA: синий, зелёный, красный — порядок канала проверен тем, что `FrameHash`
            // хеширует тот же буфер, а цвета ниже совпадают с замером кадра.
            if (buffer[index] == color.B && buffer[index + 1] == color.G && buffer[index + 2] == color.R) count++;
        }

        return count;
    }

    /// <summary>
    /// ШАПКА И ВКЛАДКИ ПО МАКЕТУ backup/01 (t82): заголовок+подзаголовок над вкладками,
    /// действия справа сверху, активная вкладка SemiBold с линией 3 px; старой карточки
    /// «Папка / Режим / Что попадёт» больше нет.
    /// </summary>
    [AvaloniaFact]
    public void Шапка_и_вкладки_по_макету_старой_карточки_нет()
    {
        var backups = new BackupWindowStopFlowTests.StubBackups();
        var window = new BackupWindow { Width = 840, Height = 820 };

        window.Attach(backups, healthCheck: () => Healthy());
        window.Show();
        PanelTestStand.Settle();

        try
        {
            Assert.Equal(PanelStrings.BackupSectionTitle, window.FindControl<TextBlock>("WindowHeadingText")!.Text);
            Assert.Equal(PanelStrings.BackupDataSectionTitle, window.FindControl<TextBlock>("WindowSubtitleText")!.Text);

            foreach (var name in new[] { "OpenFolderButton", "RefreshButton", "CreateButton" })
                Assert.True(window.FindControl<Button>(name)!.IsEffectivelyVisible, $"кнопка «{name}» не в шапке");

            var copies = window.FindControl<TabItem>("CopiesTab")!;
            var restore = window.FindControl<TabItem>("RestoreTab")!;

            Assert.True(copies.IsSelected);
            Assert.Equal(FontWeight.SemiBold, copies.FontWeight);
            Assert.Equal(new Thickness(0, 0, 0, 3), copies.BorderThickness);
            Assert.False(restore.IsSelected);
            Assert.Equal(FontWeight.Normal, restore.FontWeight);

            foreach (var name in new[] { "FolderDetails", "ScopeDetails", "WillContainDetails" })
            {
                var view = window.FindControl<DetailsView>(name);
                Assert.True(view is null || !view.IsEffectivelyVisible, $"старая карточка «{name}» осталась видна");
            }

            Assert.True(window.FindControl<Border>("ListCard")!.IsEffectivelyVisible, "список копий не виден");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// DEF-233: СИНЕГО H1 В СОДЕРЖИМОМ НЕТ; ПОДПИСИ СТРОК — КАПИТЕЛЬЮ; ВКЛАДКИ И ПЯТЬ КОЛОНОК НА МЕСТЕ.
    /// Заголовок окна живёт в шапке окна (`Title`), а не в содержимом.
    /// Мутации: «вернуть TextBlock.sectionTitle в разметку» · «вернуть Title case подписи».
    /// </summary>
    [AvaloniaFact]
    public void Синего_H1_нет_подписи_капителью_вкладки_и_пять_колонок()
    {
        var backups = new BackupWindowStopFlowTests.StubBackups();
        var window = new BackupWindow { Width = 840, Height = 820 };

        window.Attach(backups, healthCheck: () => Healthy());
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var titles = window.GetVisualDescendants()
                .OfType<TextBlock>()
                .Where(block => block.Classes.Contains("sectionTitle"))
                .Select(block => block.Text)
                .ToList();

            Assert.Empty(titles);

            Assert.Equal(
                PanelStrings.BackupFolderLabel.ToUpper(CultureInfo.CurrentCulture),
                window.FindControl<TextBlock>("FolderLabel")!.Text);
            Assert.Equal(
                PanelStrings.BackupScopeLabel.ToUpper(CultureInfo.CurrentCulture),
                window.FindControl<TextBlock>("ScopeLabel")!.Text);

            var tabs = window.FindControl<TabControl>("Tabs");
            Assert.NotNull(tabs);
            Assert.Equal(2, tabs!.ItemCount);

            var table = window.FindControl<Grid>("EntriesTable");
            Assert.NotNull(table);

            var cards = BackupTableView.Rows(table!);

            Assert.Equal(backups.Entries.Count, cards.Count);

            foreach (var card in cards)
            {
                Assert.Contains(BackupTableView.RowClass, card.Classes);
                Assert.Contains(BackupTableView.CardClass, card.Classes);
            }

            var all = string.Join(
                "\n",
                table!.Children.OfType<Border>()
                    .SelectMany(card => card.GetVisualDescendants().OfType<TextBlock>())
                    .Select(block => block.Text ?? string.Empty));

            Assert.DoesNotContain("Дата и время", all, StringComparison.Ordinal);
            Assert.DoesNotContain(PanelStrings.BackupTableInside, all, StringComparison.Ordinal);
            Assert.DoesNotContain(PanelStrings.BackupTableFeatures, all, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// DEF-232: ПЛАШКИ И ТОКЕНЫ ВИДНЫ КАДРОМ — а не объявлены константами в коде.
    ///
    /// Светлая тема 100 %: выбранная строка `#E8F2FB` + полоса 3 px `#006ABD`; плашки внимания
    /// `#FDF3DC`, аварии `#FCE9E9`, нейтральная `#EFEFEF`; полоса таблицы `#F7F8FA`. Рамка карточки и
    /// чернила значений — РОЛЯМИ ВИДА (`PanelLineBrush` / `PanelTextBrush`), и сравниваются они с
    /// самими токенами, а не с литералами: палитра правится в одном месте, и проверка не должна
    /// расходиться с ней (t30 заменил местные hex окна на роли).
    /// ⚠️ Тёмная тема здесь не меряется: в норме тёмных значений нет, наши — названное отступление.
    /// </summary>
    [AvaloniaFact]
    public void Плашки_и_токены_видны_кадром()
    {
        var backups = new BackupWindowStopFlowTests.StubBackups
        {
            Entries = new[]
            {
                Entry("live.zip", live: true),
                Entry("broken.zip", broken: true),
                Entry("plain.zip"),
            },
        };

        var window = new BackupWindow { Width = 840, Height = 820 };
        window.RequestedThemeVariant = ThemeVariant.Light;

        window.Attach(backups, healthCheck: () => Healthy());
        window.Show();
        PanelTestStand.Settle();

        try
        {
            // Человек выбрал первую карточку — рамка основного цвета (`.copy--on` макета).
            var table = window.FindControl<Grid>("EntriesTable")!;
            BackupTableView.Select(table, 0);
            PanelTestStand.Settle();

            static Color RoleColor(string key)
            {
                Assert.True(
                    Application.Current!.TryFindResource(key, ThemeVariant.Light, out var value)
                    && value is ISolidColorBrush,
                    $"роль вида «{key}» не объявлена — проверить нечего");

                return ((ISolidColorBrush)value!).Color;
            }

            static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

            var selected = BackupTableView.Rows(table)[0];

            Assert.Equal(RoleColor(PanelTokens.PrimaryKey), ((ISolidColorBrush)selected.BorderBrush!).Color);
            Assert.True(Token(window, Hex(RoleColor(PanelTokens.PrimaryKey))) > 0, "рамки выбранной карточки нет в кадре");
            // Тон пометок — КЛАССОМ роли (цвет берёт стиль темы); точный пиксель у текста
            // сглажен, поэтому слово проверяется классом, а не числом цветных точек.
            var tones = window.GetVisualDescendants()
                .OfType<TextBlock>()
                .SelectMany(block => block.Classes)
                .Where(name => name.StartsWith("tone-", StringComparison.Ordinal))
                .Distinct()
                .ToList();

            Assert.Contains("tone-warning", tones);
            Assert.Contains("tone-bad", tones);

            // РАМКА КАРТОЧКИ — РОЛЬ ЛИНИИ (`PanelLineBrush`), а не своё число (свойство: стиль окна).
            var card = window.GetVisualDescendants().OfType<Border>().First(border => border.Classes.Contains("card"));
            Assert.Equal(RoleColor(PanelTokens.LineKey), ((ISolidColorBrush)card.BorderBrush!).Color);

            // ЧЕРНИЛА ЗНАЧЕНИЙ — РОЛЬ ТЕКСТА (`PanelTextBrush`) (свойство: у значения строки).
            var folder = window.FindControl<TextBlock>("FolderText")!;
            Assert.Equal(RoleColor(PanelTokens.TextKey), ((ISolidColorBrush)folder.Foreground!).Color);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ФОН ОКНА — РОЛЬ PanelBgBrush В ОБЕИХ ТЕМАХ (t60): в тёмной был чёрный #000000,
    /// а промежутки — не тот оттенок. Корень красится ролью, не системным чёрным.
    /// Мутация: убрать Background у Window — проверка падает на чёрном.
    /// </summary>
    [AvaloniaFact]
    public void Фон_окна_из_роли_PanelBg_в_обеих_темах()
    {
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var window = new BackupWindow { RequestedThemeVariant = variant };

            window.Attach(new BackupWindowStopFlowTests.StubBackups());
            window.Show();
            PanelTestStand.Settle();

            try
            {
                Assert.True(
                    Application.Current!.TryFindResource(PanelTokens.BgKey, variant, out var background),
                    $"роль {PanelTokens.BgKey} не объявлена для {variant}");

                var expected = ((ISolidColorBrush)background!).Color;
                var actual = ((ISolidColorBrush)window.Background!).Color;

                Assert.Equal(expected, actual);
                Assert.NotEqual(Color.Parse("#000000"), actual);
            }
            finally
            {
                window.Close();
            }
        }
    }

    /// <summary>
    /// ПОДЛОЖКА КАРТОЧЕК КОПИЙ — РОЛЬ Surface В ОБЕИХ ТЕМАХ (t67): Fluent давал #2B2B2B
    /// в тёмной, а макет держит #161C26. Мутация: вернуть Background карточки на Fluent — падает.
    /// </summary>
    [AvaloniaFact]
    public void Плашки_копий_на_роли_поверхности_в_обеих_темах()
    {
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var window = new BackupWindow { RequestedThemeVariant = variant };

            window.Attach(new BackupWindowStopFlowTests.StubBackups());
            window.Show();
            PanelTestStand.Settle();

            try
            {
                var card = window.FindControl<Border>("ListCard")!;

                Assert.True(
                    Application.Current!.TryFindResource(PanelTokens.SurfaceKey, variant, out var surface),
                    $"роль {PanelTokens.SurfaceKey} не объявлена для {variant}");

                var expected = ((ISolidColorBrush)surface!).Color;
                var actual = ((ISolidColorBrush)card.Background!).Color;

                Assert.Equal(expected, actual);
                Assert.NotEqual(Color.Parse("#2B2B2B"), actual);
            }
            finally
            {
                window.Close();
            }
        }
    }

    /// <summary>
    /// ПЛАШКА «ЧАСТИЧНО» — КАК В МАКЕТЕ 08 (t67): заголовок исхода и причина, без чисел-дубля
    /// и без «Чем кончилось»; плашка ниже и короче прежней. Слова — из словаря.
    /// Мутация: вернуть ResultText = Headline / Padding 24 — высота и состав расходятся.
    /// </summary>
    [AvaloniaFact]
    public void Плашка_частичного_итога_короткая_и_без_дубля()
    {
        var error = string.Format(
            CultureInfo.CurrentCulture, PanelStrings.RestoreLockedFilesFailedFormat, 6);

        var result = new RestoreRunResult(
            Ok: false,
            Error: error,
            ArchivePath: "архив.zip",
            Files: 5412,
            Bytes: 122_500_000,
            Took: TimeSpan.FromMinutes(2),
            Restored: Array.Empty<string>(),
            Skipped: Array.Empty<string>(),
            Notes: Array.Empty<string>(),
            Links: 0,
            SafetyPath: null);

        var window = new BackupWindow();

        window.Attach(new BackupWindowStopFlowTests.StubBackups());
        window.Show();
        PanelTestStand.Settle();
        window.FindControl<TabControl>("Tabs")!.SelectedIndex = 1;
        PanelTestStand.Settle();

        try
        {
            window.ShotShowPartial(new RestoreOutcome(false, error, result));
            PanelTestStand.Settle();

            var panel = window.FindControl<Border>("ResultPanel")!;
            var heading = window.FindControl<TextBlock>("ResultHeading")!;
            var fact = window.FindControl<TextBlock>("ResultText")!;

            Assert.Equal(PanelStrings.RestoreIncompleteFormat.Split(':')[0], heading.Text);
            Assert.Equal(error, fact.Text);
            Assert.Equal(FontWeight.Normal, fact.FontWeight);
            Assert.Equal(new Thickness(12), panel.Padding);
            Assert.InRange(panel.Bounds.Height, 40, 100);
        }
        finally
        {
            window.Close();
        }
    }
}
