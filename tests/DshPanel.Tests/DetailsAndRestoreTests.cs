using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DshPanel.Backup;
using DshPanel.Localization;
using DshPanel.Restore;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// C2-a (t44): РАСКРЫТИЕ СТРОКИ — два уровня, шеврон в строке, 200 мс и «меньше движения»;
/// окно копий — двери папки и смены настроек; накат — сторож и ход ОТ РЕАЛЬНОЙ ОПЕРАЦИИ.
///
/// **Каждая проверка умеет падать, и вот чем** (мутации прогоняются руками, имена тестов — в отчёте):
/// «шеврон виден и без секций» → <see cref="Секций_две_и_третьего_уровня_нет"/> ·
/// «сторож наката снят» → <see cref="Сторож_не_даёт_второго_наката_а_ход_идёт_от_операции"/> ·
/// «остаток считается по часам» → <see cref="Отсчёт_не_доходит_до_нуля_на_застрявшей_операции"/>.
/// </summary>
public class DetailsAndRestoreTests
{
    // ---------------------------------------------------------------- орган раскрытия

    /// <summary>
    /// РОВНО ДВА УРОВНЯ: базовая строка и разворот с двумя секциями. Третьего нет — вложенного
    /// раскрытия внутри разворота не появляется ни при каких данных.
    /// </summary>
    [AvaloniaFact]
    public void Секций_две_и_третьего_уровня_нет()
    {
        var view = View();
        var sections = view.Panel.GetVisualDescendants().OfType<TextBlock>()
            .Select(block => block.Text ?? string.Empty)
            .ToList();

        Assert.Contains(PanelStrings.DetailsSectionInside, sections);
        Assert.Contains(PanelStrings.DetailsSectionState, sections);

        // Заголовок списка — «Подробности», и он ТЕКСТ: кнопки с этим словом орган не заводит.
        Assert.Contains(PanelStrings.DetailsHeading, sections);

        // Второго органа раскрытия внутри разворота нет — иначе был бы третий уровень.
        Assert.Empty(view.Panel.GetVisualDescendants().OfType<DetailsView>());

        // Подписи вида — из согласованного: 132 / 14 / 6.
        Assert.Equal(132, DetailsView.LabelWidth);
        Assert.Equal(14, DetailsView.SectionGap);
        Assert.Equal(6, DetailsView.FactGap);
    }

    /// <summary>ШЕВРОН — ТОЛЬКО У РАСКРЫВАЮЩЕЙСЯ СТРОКИ: нет секций — нет и шеврона.</summary>
    [AvaloniaFact]
    public void Шеврон_есть_только_у_раскрывающейся_строки()
    {
        var plain = new DetailsView();
        plain.SetSections(Array.Empty<DetailsSection>());

        Assert.False(plain.CanExpand);
        Assert.False(plain.Chevron.IsVisible);

        var expandable = View();

        Assert.True(expandable.CanExpand);
        Assert.True(expandable.Chevron.IsVisible);
    }

    /// <summary>
    /// РАСКРЫТИЕ — 200 мс, высота и прозрачность, наша кривая; при «меньше движения» движения НЕТ.
    /// </summary>
    [AvaloniaFact]
    public void Раскрытие_идёт_двести_миллисекунд_и_без_движения_при_запрете()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(200), DetailsView.MotionDuration);
        Assert.Equal((0.215, 0.61, 0.355, 1), DetailsView.MotionBezier);

        var moving = View();

        Assert.NotNull(moving.Panel.Transitions);
        Assert.Equal(2, moving.Panel.Transitions!.Count);   // высота и прозрачность — обе
        var doubles = moving.Panel.Transitions!.OfType<DoubleTransition>().ToList();

        Assert.Equal(2, doubles.Count);
        Assert.All(doubles, transition => Assert.Equal(DetailsView.MotionDuration, transition.Duration));
        Assert.Contains(doubles, transition => transition.Property == Visual.OpacityProperty);
        Assert.Contains(doubles, transition => transition.Property == Layoutable.MaxHeightProperty);

        var wasEnabled = DetailsView.MotionEnabled;

        try
        {
            DetailsView.MotionEnabled = false;

            var still = View();

            Assert.True(still.Panel.Transitions is null || still.Panel.Transitions!.Count == 0);

            // Без движения раскрытие мгновенное: высота не «доезжает», она сразу полная.
            still.Expand();

            Assert.True(still.IsExpanded);
            Assert.Equal(double.PositiveInfinity, still.Panel.MaxHeight);
            Assert.Equal(1d, still.Panel.Opacity);
        }
        finally
        {
            DetailsView.MotionEnabled = wasEnabled;
        }
    }

    /// <summary>ШЕВРОН ПОВОРАЧИВАЕТСЯ НА 90° И МЕНЯЕТ ИМЯ/ПОДСКАЗКУ ПО СОСТОЯНИЮ.</summary>
    [AvaloniaFact]
    public void Шеврон_поворачивается_на_90_и_меняет_имя_по_состоянию()
    {
        var view = View();

        Assert.Equal(PanelStrings.DetailsExpand, AutomationProperties.GetName(view.Chevron));
        Assert.Equal(PanelStrings.TipDetailsExpand, ToolTip.GetTip(view.Chevron));

        view.Toggle();

        Assert.True(view.IsExpanded);
        Assert.Equal(PanelStrings.DetailsCollapse, AutomationProperties.GetName(view.Chevron));
        Assert.Equal(PanelStrings.TipDetailsCollapse, ToolTip.GetTip(view.Chevron));
        // ГЛИФ — СВОЙ ТИП (DEF-231): шеврон рисуется ДВУМЯ ЛИНИЯМИ, а не залитым PathIcon.
        Assert.Equal(90d, ((RotateTransform)((ChevronGlyph)view.Chevron.Content!).RenderTransform!).Angle);

        view.Toggle();

        Assert.False(view.IsExpanded);
        Assert.Equal(0d, ((RotateTransform)((ChevronGlyph)view.Chevron.Content!).RenderTransform!).Angle);
    }

    /// <summary>СТРОКА И ШЕВРОН БЕРУТСЯ С КЛАВИАТУРЫ: Tab, Enter и Space.</summary>
    [AvaloniaFact]
    public void Строка_и_шеврон_берутся_с_клавиатуры()
    {
        var view = View();

        Assert.True(view.RowHost.Focusable);
        Assert.True(view.Chevron.IsTabStop);

        view.RowHost.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Enter,
        });

        Assert.True(view.IsExpanded);

        view.RowHost.RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Space,
        });

        Assert.False(view.IsExpanded);
    }

    // ---------------------------------------------------------------- окно копий

    /// <summary>
    /// ШЕВРОН СТОИТ В САМОЙ СТРОКЕ КОПИИ, раскрытие — сразу под ней, и внутри РОВНО ДВЕ секции.
    /// Вес и число файлов остаются в базовой строке (слово владельца 19.11.2026).
    /// </summary>
    [AvaloniaFact]
    public void Строка_копии_раскрывается_двумя_секциями_а_числа_стоят_в_базовой()
    {
        var backups = new SlowBackups();
        var window = Open(backups);

        try
        {
            var rows = BackupTableView.Rows(window.FindControl<Grid>("EntriesTable")!);

            Assert.Single(rows);

            var chevron = rows[0].GetVisualDescendants().OfType<Button>().FirstOrDefault();
            Assert.NotNull(chevron);
            Assert.True(chevron!.IsVisible);

            Click(chevron);

            Assert.Equal(0, window.ExpandedEntry);

            var details = window.FindControl<Grid>("EntriesTable")!.Children.OfType<DetailsView>().Single();

            Assert.True(details.IsExpanded);

            var texts = details.Panel.GetVisualDescendants().OfType<TextBlock>()
                .Select(block => block.Text ?? string.Empty).ToList();

            Assert.Contains(PanelStrings.DetailsSectionInside, texts);
            Assert.Contains(PanelStrings.DetailsSectionState, texts);

            // В развороте НЕТ веса и числа файлов: они остались в базовой строке.
            var size = BackupTableView.Size(backups.Entries[0]);
            var files = BackupTableView.Files(backups.Entries[0]);

            Assert.DoesNotContain(size, texts);
            Assert.DoesNotContain(files, texts);

            var baseText = string.Join(" ", rows[0].GetVisualDescendants().OfType<TextBlock>()
                .Select(block => block.Text ?? string.Empty));

            Assert.Contains(size, baseText);
            Assert.Contains(files, baseText);

            // Строки «КОПИЯ» второго уровня больше нет — слово живёт только в заголовке вкладки.
            Assert.DoesNotContain(texts, text => string.Equals(text, "КОПИЯ", StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>ДВЕРЬ «ОТКРЫТЬ ПАПКУ КОПИИ» ОТКРЫВАЕТ ПАПКУ ЭТОЙ КОПИИ, а не папку копий.</summary>
    [AvaloniaFact]
    public void Дверь_папки_копии_открывает_её_папку()
    {
        var backups = new SlowBackups();
        var window = Open(backups);

        string? asked = null;

        try
        {
            window.CopyFolderDoorForTests = entry =>
            {
                asked = entry.Path;
                return string.Empty;
            };

            Click(BackupTableView.Rows(window.FindControl<Grid>("EntriesTable")!)[0]
                .GetVisualDescendants().OfType<Button>().First());

            var details = window.FindControl<Grid>("EntriesTable")!.Children.OfType<DetailsView>().Single();

            var open = details.GetVisualDescendants().OfType<Button>().FirstOrDefault(button =>
                string.Equals(ToolTip.GetTip(button) as string, PanelStrings.TipBackupCopyOpenFolderButton, StringComparison.Ordinal));

            Assert.NotNull(open);

            Click(open!);

            Assert.Equal(backups.Entries[0].Path, asked);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>«СМЕНИТЬ В НАСТРОЙКАХ» — маленькая дверь рядом со строкой «Папка», и она ПРОСИТ.</summary>
    [AvaloniaFact]
    public void Дверь_смены_папки_просит_настройки()
    {
        var backups = new SlowBackups();
        var window = Open(backups);
        var asked = 0;

        try
        {
            window.BackupFolderSettingsRequested += () => asked++;

            var button = window.FindControl<Button>("BackupFolderSettingsButton");

            Assert.NotNull(button);
            Assert.Equal(PanelStrings.BackupFolderSettingsButton, button!.Content);
            Assert.Equal(PanelStrings.TipBackupFolderSettingsButton, ToolTip.GetTip(button));

            Click(button);

            Assert.Equal(1, asked);
        }
        finally
        {
            window.Close();
        }
    }

    // ---------------------------------------------------------------- накат: сторож и ход

    /// <summary>
    /// СТОРОЖ: второй щелчок по «Восстановить» не зовёт операцию второй раз, окно занято, полоса
    /// хода видна, а её числа идут ОТ ОПЕРАЦИИ (движок сказал 2 из 10 — полоса стала 0,2).
    /// </summary>
    [AvaloniaFact]
    public void Сторож_не_даёт_второго_наката_а_ход_идёт_от_операции()
    {
        var backups = new SlowBackups();
        var window = Open(backups);

        try
        {
            window.ChooseEntry(0);   // без выбранной копии план не собран, и кнопка погашена заслуженно.
            Assert.True(window.FindControl<Button>("RunRestoreButton")!.IsEnabled, "накат недоступен — проверка не через то состояние");

            var run = window.FindControl<Button>("RunRestoreButton")!;

            Click(run);
            Click(run);

            // ⚠️ ЖДЁМ ФАКТ UI, А НЕ ТОЛЬКО ФАКТ ВЫЗОВА (DEF-338, 26.12.2026): работник докладывает
            // ход (`RestoreProgressBoard.Step`) из своего потока, а окно получает число через
            // диспетчер; `RestoreCalls >= 1` наступает РАНЬШЕ, чем окно успевает показать ход.
            // Поэтому ждём состояние окна (занятость, полоса, 0,2 = 2 из 10, строка «осталось»)
            // — и только потом утверждаем то же, что и раньше.
            Wait(
                () => window.Busy
                    && window.RestoreProgressVisible
                    && Math.Abs(window.RestoreProgressValue - 0.2) < 0.0005
                    && window.RestoreProgressLine.Contains("осталось", StringComparison.OrdinalIgnoreCase),
                "окно не показало ход наката 0,2 (2 из 10) — проверка не через то состояние");

            Assert.Equal(1, backups.RestoreCalls);       // сторож: второй щелчок не прошёл
            Assert.True(window.Busy);                    // занятость держится, пока операция не кончилась
            Assert.True(window.RestoreProgressVisible);  // полоса хода на виду
            Assert.Equal(0.2, window.RestoreProgressValue, 3);
            Assert.Contains("осталось", window.RestoreProgressLine, StringComparison.OrdinalIgnoreCase);

            // ОПЕРАЦИЯ ЕЩЁ ИДЁТ — окно не «освободилось» и полоса не ушла.
            Thread.Sleep(250);

            Assert.True(window.Busy);
            Assert.True(window.RestoreProgressVisible);

            backups.Release();

            Wait(() => !window.Busy, "окно не вернулось в рабочее состояние после наката");

            Assert.False(window.RestoreProgressVisible);
            Assert.Equal(1, backups.RestoreCalls);
        }
        finally
        {
            backups.Release();
            window.Close();
        }
    }

    /// <summary>
    /// ОСТАТОК НЕ ДОХОДИТ ДО НУЛЯ НА ЗАСТРЯВШЕЙ ОПЕРАЦИИ: он считается по обработанным записям,
    /// а не по часам. Застряло на 2 из 10 — и через час остаток всё ещё не «00:00».
    /// </summary>
    [Fact]
    public void Отсчёт_не_доходит_до_нуля_на_застрявшей_операции()
    {
        var started = new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc);
        var progress = new RestoreProgress("copy.zip", Done: 2, Total: 10, StartedUtc: started, FinishedUtc: null);

        var soon = RestoreProgressBoard.Remaining(progress, started.AddSeconds(10));
        var late = RestoreProgressBoard.Remaining(progress, started.AddHours(1));

        Assert.NotNull(soon);
        Assert.NotNull(late);
        Assert.True(soon!.Value > TimeSpan.Zero, "остаток на живой операции не может быть нулём");
        Assert.True(late!.Value > TimeSpan.Zero, "часы идут, а работа стоит — остаток не «доезжает» до нуля");

        // Оценка растёт от ФАКТА: 10 секунд на 2 записи → на 8 оставшихся ещё 40.
        Assert.Equal(TimeSpan.FromSeconds(40), soon!.Value);

        // Накат кончился — вот теперь ноль, и он честный.
        Assert.Equal(TimeSpan.Zero, RestoreProgressBoard.Remaining(progress with { FinishedUtc = started.AddMinutes(1) }, started.AddHours(1)));

        // Ни одной записи не обработано — судить не по чему: пусто, а не «ноль».
        Assert.Null(RestoreProgressBoard.Remaining(progress with { Done = 0 }, started.AddSeconds(5)));
    }

    /// <summary>ХОД НАКАТА ВЕДЁТСЯ ОПЕРАЦИЕЙ: начало, шаг и конец меняют одну дверь.</summary>
    [Fact]
    public void Ход_наката_ведётся_операцией()
    {
        var seen = new List<RestoreProgress>();
        Action<RestoreProgress> listen = progress => seen.Add(progress);

        RestoreProgressBoard.Changed += listen;

        try
        {
            RestoreProgressBoard.Reset();
            RestoreProgressBoard.Begin("archive.zip", 10);

            Assert.Equal(0, RestoreProgressBoard.Current!.Done);
            Assert.Equal(10, RestoreProgressBoard.Current!.Total);

            RestoreProgressBoard.Step(4, 10);

            Assert.Equal(4, RestoreProgressBoard.Current!.Done);
            Assert.Equal(0.4, RestoreProgressBoard.Current!.Fraction, 3);

            RestoreProgressBoard.Finish();

            Assert.True(RestoreProgressBoard.Current!.Finished);
            Assert.Equal(0.4, RestoreProgressBoard.Current!.Fraction, 3);   // 4 из 10 — не «готово»
            Assert.True(RestoreProgressBoard.Current!.Fraction < 1, "неполный накат не выглядит завершённым");
            Assert.True(seen.Count >= 3);
            Assert.True(seen[^1].Finished);
        }
        finally
        {
            RestoreProgressBoard.Changed -= listen;
            RestoreProgressBoard.Reset();
        }
    }

    /// <summary>
    /// F2 (t31): ПОТОК ХОДА НЕ ЗАБИВАЕТ ОКНО. Тридцать тысяч событий «шаг наката» подряд — как на
    /// медленном накате 30 003 файлов (t30c: окно не отвечало 200 с, полоса стояла на нуле до
    /// финиша, UIA блокировалась 117 с). Окно обязано показать САМЫЙ СВЕЖИЙ шаг, обновить текст,
    /// ответить на задачу диспетчера быстро и обновить показ на порядки меньше раз, чем событий.
    /// </summary>
    [AvaloniaFact]
    public void Поток_хода_наката_не_забивает_окно()
    {
        const int events = 30_000;

        var backups = new SlowBackups { FloodSteps = events };
        var window = Open(backups);

        try
        {
            window.ChooseEntry(0);
            Click(window.FindControl<Button>("RunRestoreButton")!);

            var until = DateTime.UtcNow.AddSeconds(30);

            // ДИСПЕТЧЕР НЕ ПРОКАЧИВАЕМ, ПОКА ИДЁТ ЗАЛИВКА: очередь растёт ровно так, как в t30c
            // (окно занято показом, а события идут быстрее). Прокачка ниже — это «окно освободилось».
            while (!backups.Flooded && DateTime.UtcNow < until)
                Thread.Sleep(1);

            Assert.True(backups.Flooded, "накат не залил события хода — проверка не через тот путь");
            Assert.Equal(1, backups.RestoreCalls);

            // (3) ОТЗЫВЧИВОСТЬ: задача диспетчера после потока доходит быстро. Порог 500 мс назван;
            // на baseline t30c очередь держала UIA 117 секунд — здесь она не забита.
            var watch = Stopwatch.StartNew();
            var sentinelAt = -1L;

            Assert.True(UiThread.Post(() => sentinelAt = watch.ElapsedMilliseconds), "нитка интерфейса пропала");
            PanelTestStand.Settle();
            watch.Stop();

            Assert.True(sentinelAt >= 0, "задача диспетчера не выполнилась — окно не отвечает");
            Assert.True(
                sentinelAt < 500,
                $"очередь диспетчера забита: задача ждала {sentinelAt} мс при пороге 500 мс");

            // Показ самого свежего — ОТЛОЖЕННОЕ задание; даём ему пройти.
            PanelTestStand.Settle();

            // (1) САМЫЙ СВЕЖИЙ ДРОБ, А НЕ НОЛЬ И НЕ ПРОШЛЫЙ ШАГ: 30 000 из 30 001.
            var expected = (double)events / (events + 1);

            Assert.Equal(expected, RestoreProgressBoard.Current!.Fraction, 6);
            Assert.Equal(expected, window.RestoreProgressValue, 6);

            // (2) ТЕКСТ ОБНОВЛЁН словами операции, а не «остаток пока не измерить».
            Assert.NotEqual(PanelStrings.RestoreUnpackIndeterminate, window.RestoreProgressLine);
            Assert.Contains("осталось", window.RestoreProgressLine, StringComparison.OrdinalIgnoreCase);

            // (4) ПОКАЗОВ НА ПОРЯДКИ МЕНЬШЕ, ЧЕМ СОБЫТИЙ: одно отложенное задание, а не 30 000.
            Assert.True(window.RestoreProgressShown > 0, "ход наката ни разу не показан");
            Assert.True(
                window.RestoreProgressShown * 20 < events,
                $"показ не коалесцирован: {window.RestoreProgressShown} показов на {events} событий");

            // ОПЕРАЦИЯ ЕЩЁ СТОИТ — окно занято, полоса на виду.
            Assert.True(window.Busy);
            Assert.True(window.RestoreProgressVisible);

            backups.Release();
            Wait(() => !window.Busy, "окно не вернулось в рабочее состояние после потока хода");

            Assert.False(window.RestoreProgressVisible);
        }
        finally
        {
            backups.Release();
            window.Close();
            RestoreProgressBoard.Reset();
        }
    }

    /// <summary>ОТКАЗ НАКАТА НЕ ПОКАЗЫВАЕТСЯ УСПЕХОМ: итог окна — отказ, и слова тоже.</summary>
    [AvaloniaFact]
    public void Отказ_наката_не_показывается_успехом()
    {
        var backups = new SlowBackups
        {
            Answer = new RestoreOutcome(false, "накат не сделан: проверка отказала", null),
        };

        var window = Open(backups);

        try
        {
            window.ChooseEntry(0);
            Click(window.FindControl<Button>("RunRestoreButton")!);

            backups.Release();
            Wait(() => !window.Busy && backups.RestoreCalls == 1, "накат не завершился");

            Assert.NotNull(window.Result);
            Assert.False(window.Result!.Ok);
            Assert.False(window.RestoreProgressVisible);
            Assert.DoesNotContain("успех", window.Status, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("не сделан", window.Status, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// СЛОВА C2, КОТОРЫМ ЕЩЁ НЕ НАШЛОСЬ МЕСТА: они пришли в словарь в t44 (заказ слов), а их окна —
    /// t45 и t46. Каталог назван в коде, чтобы сторож «мёртвых строк» не удалил их за день до окна.
    ///
    /// ⚠️ ЧИСЛО УМЕНЬШИЛОСЬ С 40 ДО 4 (C2-b, t45): тридцать шесть строк главного окна теперь
    /// ЗОВУТСЯ (`MainWindow.axaml.cs`), и держать их в «ожидающих» значило бы обещать работу,
    /// которая уже сделана. Оставшиеся четыре названы с причиной в `DetailsReserved`.
    /// **Здесь же страж другой стороны:** список обязан опустеть (или назвать причину) к t46 —
    /// число сторожит это, а не только непустоту.
    /// </summary>
    [Fact]
    public void Слова_будущих_окон_заказаны_и_названы()
    {
        // t45+t46 закрыты — каталог ОПУСТЕЛ: все слова получили окна, а четыре ненужных удалены.\r\n        Assert.Empty(DetailsReserved.WaitingForWindows);
        Assert.All(DetailsReserved.WaitingForWindows, key => Assert.False(string.IsNullOrWhiteSpace(key)));
    }
    /// <summary>
    /// «ЧТО ПОПАДЁТ» — РАСКРЫВАЮЩАЯСЯ СТРОКА, как и остальные строки карточки (design-itog3 §2 п.3):
    /// шеврон в строке, разворот — готовыми словами (что войдёт и ключи). Новых слов не заведено;
    /// отсутствующий ключ заголовка (`DetailsSectionWillContain`) назван в коде и в отчёте.
    /// </summary>
    [AvaloniaFact]
    public void ЧТО_ПОПАДЁТ_раскрывается_готовыми_словами()
    {
        var window = Open(new SlowBackups());

        try
        {
            var view = window.FindControl<DetailsView>("WillContainDetails");

            Assert.NotNull(view);
            Assert.True(view!.CanExpand, "у строки «Что попадёт» нет разворота");
            Assert.True(view.Chevron.IsVisible);

            view.Toggle();

            Assert.True(view.IsExpanded);

            var texts = view.Panel.GetVisualDescendants().OfType<TextBlock>()
                .Select(block => block.Text ?? string.Empty).ToList();

            Assert.Contains(PanelStrings.DetailsSectionInside, texts);
            Assert.Contains(texts, text => text.Contains(PanelStrings.BackupInsideData, StringComparison.Ordinal));
            Assert.Contains(texts, text => text.Contains(PanelStrings.BackupInsideKeysNo, StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ДВЕРЬ «СМЕНИТЬ В НАСТРОЙКАХ» ВЕДЁТ В РАЗДЕЛ «РЕЗЕРВНОЕ КОПИРОВАНИЕ»: номер раздела берётся
    /// у самого окна настроек (`SettingsWindow.BackupSection`), и окно его ПОКАЗЫВАЕТ. Проводка
    /// App (`OpenSettingsBackupSection` → `ShowSection`) — одна строка и та же дверь; сама связка
    /// без окна панели не поднимается, и это названо в отчёте.
    /// </summary>
    [AvaloniaFact]
    public void Дверь_настроек_ведёт_в_раздел_резервного_копирования()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var settings = PanelTestStand.SettingsStand(dir);

            try
            {
                Assert.Equal(1, SettingsWindow.BackupSection);
                Assert.Equal(SettingsWindow.BackupSection, settings.ShowSection(SettingsWindow.BackupSection));
                Assert.Equal(SettingsWindow.BackupSection, settings.VisibleSection);
            }
            finally
            {
                settings.Close();
            }
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }
    // ---------------------------------------------------------------- helpers

    private static DetailsView View()
    {
        var view = new DetailsView();

        view.SetSections(new[]
        {
            new DetailsSection(PanelStrings.DetailsSectionInside, new[]
            {
                new DetailsFact(PanelStrings.DetailsVersionLabel, "0.2.1-rc.2"),
                new DetailsFact(PanelStrings.BackupTableInside, "3 файл(ов)"),
            }),
            new DetailsSection(PanelStrings.DetailsSectionState, new[]
            {
                new DetailsFact(PanelStrings.DetailsHealthLabel, PanelStrings.BackupFeatureLive),
            }),
        });

        return view;
    }

    private static BackupWindow Open(IBackupControl backups)
    {
        var window = new BackupWindow();

        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        return window;
    }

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
    /// Подставной домен копий для наката: одна готовая копия, план собирается сразу, а накат
    /// СТОИТ на своём затворе, пока проверка не отпустит. Так видно и сторож, и живой ход.
    /// </summary>
    internal sealed class SlowBackups : IBackupControl
    {
        private readonly ManualResetEventSlim _gate = new(false);

        /// <summary>События хода залиты — проверка дождалась их, а не спала наугад (F2, t31).</summary>
        private volatile bool _flooded;

        /// <summary>Сколько событий «шаг наката» залить до затвора (0 — прежние 2 из 10).</summary>
        public int FloodSteps { get; set; }

        /// <summary>Поток событий хода залит (F2, t31) — только тогда окно обязано уже показывать ход.</summary>
        public bool Flooded => _flooded;

        public int RestoreCalls { get; private set; }

        public RestoreOutcome? Answer { get; set; }

        public IReadOnlyList<BackupEntry> Entries { get; } = new[]
        {
            new BackupEntry
            {
                Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "details-test-copy.zip"),
                CreatedAt = new DateTime(2026, 11, 19, 10, 0, 0, DateTimeKind.Local),
                Bytes = 1024,
                Files = 3,
                Readable = true,
                EngineVersion = "0.2.1-rc.2",
            },
        };

        public string Folder => System.IO.Path.GetTempPath();

        public bool FolderFromDefault => true;

        public bool Writable => true;

        public string ListProblem => string.Empty;

        public string OrphanNote => string.Empty;

        public string InstalledEngineVersion => "0.2.1-rc.2";

        public bool WithKeys => false;

        /// <summary>Счётчики операций (t14): «клик зовёт операцию» доказывается ими, а не словом.</summary>
        public int Creates { get; private set; }

        public int Refreshes { get; private set; }

        public int Opens { get; private set; }

        public int Extras { get; private set; }

        public int KeyDirs { get; private set; }

        /// <summary>Чем кончилась копия (t14): этот ответ окно обязано показать как итог.</summary>
        public string CopyAnswer { get; set; } = string.Empty;

        /// <summary>
        /// ГОТОВЫЙ ОТВЕТ КОПИИ (вид итога, макеты 04/05): задан — окно получает его, а не пустой
        /// успех. Так проверяются числа, права и подсказка плашки без диска и без копии.
        /// </summary>
        public CopyOutcome? CopyResult { get; set; }

        private readonly ManualResetEventSlim _copy = new(false);

        public void ReleaseCopy() => _copy.Set();

        public bool CanChangeComposition => true;

        public BackupScope Scope { get; set; } = BackupScope.Auto;

        public IReadOnlyList<string> ExtraExclusions => Array.Empty<string>();

        public bool SetScope(BackupScope scope)
        {
            // Режим ЗАПОМИНАЕТСЯ: иначе окно после щелчка снова показывало бы «автоматический»,
            // и поле «свой фильтр» (с его кнопкой сохранения) не появилось бы вовсе.
            Scope = scope;
            return true;
        }

        public bool SetExtraExclusions(IReadOnlyList<string> names)
        {
            Extras++;
            return true;
        }

        public BackupEstimate Estimate(BackupScope scope) => new(false, 0);

        public bool Busy => false;

        public event Action? Changed { add { } remove { } }

        public IReadOnlyList<string> KeyDirectories => Array.Empty<string>();

        public IReadOnlyList<KeyDirSuggestion> KeySuggestions { get; } = new[]
        {
            new KeyDirSuggestion(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sweep-keys"), "найдено рядом"),
        };

        public bool SetWithKeys(bool value) => true;

        public bool AddKeyDirectory(string path)
        {
            KeyDirs++;
            return true;
        }

        public void Refresh() => Refreshes++;

        /// <summary>Дверь папки — считается, чтобы «Открыть папку» доказывалась поведением.</summary>
        public bool OpenFolder(out string error)
        {
            Opens++;
            error = string.Empty;
            return true;
        }

        public string NextArchivePath() => System.IO.Path.Combine(Folder, "next.zip");

        public CopyOutcome CreateCopy(string archivePath, bool serverRunning, bool shareable, Action<string>? progress = null)
        {
            Creates++;

            // ⚠️ ГОТОВЫЙ ОТВЕТ — СРАЗУ, БЕЗ ЗАТВОРА (DEF-340, 26.12.2026): затвор `_copy` держит
            // копию для проверки «полоса хода видна, пока копия идёт», а проверке итога нужен
            // ГОТОВЫЙ ответ. Ждать 5 с (столько держит затвор) значило гоняться с `WaitFor` (4 с) —
            // отсюда и флейк «плашка итога не показана». Готовый ответ отдаётся немедленно.
            if (CopyResult is not null) return CopyResult;

            _copy.Wait(TimeSpan.FromSeconds(5));

            return CopyAnswer.Length > 0
                ? new CopyOutcome(false, CopyAnswer, null)
                : new CopyOutcome(true, string.Empty, null);
        }

        public RestorePlan PlanRestore(string archivePath, bool withEngine, bool withPanel, bool withKeys) =>
            new(
                Ok: true,
                Error: string.Empty,
                ArchivePath: archivePath,
                Manifest: new BackupManifest { Machine = "TEST-MACHINE", User = "tester" },
                WorkingDirectory: Folder,
                Groups: Array.Empty<RestoreGroup>(),
                Notes: Array.Empty<string>(),
                UnsafeEntries: 0);

        public RestoreOutcome RunRestore(
            RestorePlan plan,
            bool withEngine,
            bool withPanel,
            bool withKeys,
            bool serverRunning,
            Action<string>? progress = null)
        {
            RestoreCalls++;

            // ХОД — ОТ ОПЕРАЦИИ: строки хода и числа идут от самой операции, а не от часов.
            progress?.Invoke(PanelStrings.RestoreProgressSafetyCopy);
            if (FloodSteps > 0)
            {
                // ПОТОК ХОДА: по событию на запись — как у настоящего движка (F2, t31).
                var total = FloodSteps + 1;

                RestoreProgressBoard.Begin(plan.ArchivePath, total);

                for (var done = 1; done <= FloodSteps; done++)
                    RestoreProgressBoard.Step(done, total);

                _flooded = true;
            }
            else
            {
                RestoreProgressBoard.Begin(plan.ArchivePath, 10);
                RestoreProgressBoard.Step(2, 10);
            }

            _gate.Wait(TimeSpan.FromSeconds(10));

            return Answer ?? new RestoreOutcome(true, string.Empty, null);
        }

        public void Release() => _gate.Set();
    }
}
