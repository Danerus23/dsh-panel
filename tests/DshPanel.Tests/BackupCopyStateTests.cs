using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using DshPanel.Backup;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ХОД И ИТОГ СНЯТИЯ КОПИИ — ПО УТВЕРЖДЁННЫМ МАКЕТАМ backup/04 и backup/05.
///
/// **От какого случая (живая приёмка владельца 05.12.2026).** Во время снятия копии в окне не было
/// ни полосы хода, ни движения — только скромная надпись внизу. А итог приходил «портянкой»
/// служебного текста в строке состояния: «Копия снята и проверена: 7,64 ГБ из 9,25 ГБ,
/// 101 119 файл(ов), 2,6 мин, раскладка «keys/1-ssh» … журнал панели в копию не берётся …
/// ключи в копии … сервер DSH работает … ротация: удалено 1 …». Владелец: «Просил конечно
/// не писать портянки эти».
///
/// **Как должен выглядеть вид.** Во время копии — карточка с точкой, словом «Идёт копия…»,
/// неопределённой полосой на всю ширину и правдой о сервере (`backup/04`). После успеха —
/// компактная плашка: точка «хорошо», заголовок «Копия снята» и ОДНА строка
/// «дата · размер · файлы · права» (`backup/05`). Все служебные пояснения — в подсказке плашки.
///
/// **Мутации, которые обязаны упасть здесь:**
/// * убрать `CopyRunningPanel.IsVisible = _copyRunning` (полоса не появляется);
/// * вернуть `outcome.Summary()` в текст плашки или в строку состояния (появляются «раскладка»,
///   «7-Zip», «ротация» и переводы строки).
/// </summary>
public class BackupCopyStateTests
{
    /// <summary>Нажать настоящую кнопку окна — тот же путь, каким идёт человек.</summary>
    private static void Нажать(BackupWindow window, string buttonName) =>
        window.FindControl<Button>(buttonName)!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>Дождаться состояния, прокручивая очередь диспетчера (без «поспи и проверь»).</summary>
    private static bool WaitFor(Func<bool> condition, int millis = 15_000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(millis);

        while (!condition() && DateTime.UtcNow < until)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }

        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        return condition();
    }

    [AvaloniaFact]
    public void Во_время_снятия_видна_полоса_хода_а_после_конца_её_нет()
    {
        var backups = new DetailsAndRestoreTests.SlowBackups();
        var window = new BackupWindow();

        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            Нажать(window, "CreateButton");

            Assert.True(WaitFor(() => window.CopyProgressVisible), "во время снятия копии полосы хода нет");
            Assert.True(window.Busy, "окно не занято копией — полоса показывает не ту операцию");
            Assert.True(window.CopyProgressIndeterminate, "полоса обязана быть неопределённой, как в макете");
            Assert.Equal(PanelStrings.BackupRunning, Текст(window, "CopyRunningText"));
            Assert.Equal(PanelStrings.BackupCopyLiveNote, Текст(window, "CopyRunningHint"));

            // Старый итог убран: рядом с идущей копией прошлый итог — неправда.
            Assert.False(window.FindControl<Border>("CopyResultPanel")!.IsVisible, "прошлый итог остался при идущей копии");

            // ВИД НЕ ШИРЕ МАКЕТА: карточка хода влезает в 840×820 без прокрутки окна.
            var scroll = window.FindControl<ScrollViewer>("ContentScroll")!;
            Assert.True(
                scroll.Extent.Height <= scroll.Viewport.Height + 0.5,
                $"ход копии не влез в 840×820: содержимое {scroll.Extent.Height:0.#} при видимом {scroll.Viewport.Height:0.#}");

            backups.ReleaseCopy();

            Assert.True(WaitFor(() => !window.Busy), "копия не закончилась — проверять нечего");
            Assert.False(window.CopyProgressVisible, "полоса хода осталась после конца копии");
        }
        finally
        {
            backups.ReleaseCopy();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Итог_одной_строкой_а_служебные_пояснения_в_подсказке()
    {
        var backups = new DetailsAndRestoreTests.SlowBackups();

        var notes = new List<string>
        {
            string.Format(
                CultureInfo.CurrentCulture, PanelStrings.ZipLayoutNestedGroupFormat, "keys/1-ssh"),
            PanelStrings.BackupPanelLogNotCopiedNote,
            string.Format(CultureInfo.CurrentCulture, PanelStrings.BackupKeysIncludedFormat, "~/.ssh"),
            PanelStrings.BackupEngineLiveCopyNote,
        };

        var run = new BackupRunResult(
            Ok: true,
            Error: string.Empty,
            ArchivePath: Path.Combine(Path.GetTempPath(), "backup-copy-state-test.zip"),
            Bytes: 413L * 1024 * 1024,
            Files: 18_911,
            SourceBytes: 500L * 1024 * 1024,
            Writer: ZipWriterKind.SevenZip,
            Reason: "1,2 мин",
            Took: TimeSpan.FromMinutes(2.6),
            Restricted: true,
            Verified: true,
            Notes: notes);

        var rotation = string.Format(
            CultureInfo.CurrentCulture,
            PanelStrings.BackupRotationDoneFormat,
            1,
            BackupFormat.Size(412L * 1024 * 1024));

        backups.CopyResult = new CopyOutcome(true, string.Empty, run, rotation);

        var window = new BackupWindow();

        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            Нажать(window, "CreateButton");

            // ⚠️ ЖДЁМ ПЛАШКУ ИТОГА, А НЕ ТОЛЬКО СТРОКУ (DEF-340, 26.12.2026): готовый ответ
            // отдаётся сразу (затвор не держит), а плашка показывается по диспетчеру. Ждём
            // видимое состояние плашки и конец работы — и только потом утверждаем её вид.
            Assert.True(
                WaitFor(() => !window.Busy
                    && window.FindControl<Border>("CopyResultPanel")!.IsVisible
                    && window.CopyResultLine.Length > 0),
                "итог снятия копии не показан плашкой");

            // ЗАГОЛОВОК — слово исхода, а не «Чем кончилось» и не служебная фраза.
            Assert.Equal(PanelStrings.BackupResultDone, window.CopyResultTitle);

            var line = window.CopyResultLine;

            // ОДНА СТРОКА: ни переводов строки, ни служебного рассказа.
            Assert.DoesNotContain("\n", line, StringComparison.Ordinal);
            Assert.DoesNotContain("\r", line, StringComparison.Ordinal);
            Assert.DoesNotContain("раскладка", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("7-Zip", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ротация", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("журнал панели", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ключи в копии", line, StringComparison.OrdinalIgnoreCase);

            // Числа и права — в той же строке, как на макете 05.
            Assert.Contains(BackupFormat.Size(run.Bytes), line, StringComparison.Ordinal);
            Assert.Contains(BackupTableView.FilesText(run.Files), line, StringComparison.Ordinal);
            Assert.Contains(PanelStrings.BackupRightsOwnerOnly, line, StringComparison.Ordinal);
            Assert.Contains(" · ", line, StringComparison.Ordinal);

            // ВИД НЕ ШИРЕ МАКЕТА: плашка итога влезает в 840×820 без прокрутки окна.
            var scroll = window.FindControl<ScrollViewer>("ContentScroll")!;
            Assert.True(
                scroll.Extent.Height <= scroll.Viewport.Height + 0.5,
                $"плашка итога не влезла в 840×820: содержимое {scroll.Extent.Height:0.#} при видимом {scroll.Viewport.Height:0.#}");

            // СЛУЖЕБНОЕ — ПОДСКАЗКОЙ ПЛАШКИ, а не текстом на экране.
            var plate = window.FindControl<Border>("CopyResultPanel")!;
            var tip = ToolTip.GetTip(plate) as string ?? string.Empty;

            Assert.Contains("раскладка", tip, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("7-Zip", tip, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("журнал панели", tip, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("ключи в копии", tip, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("сервер DSH работает", tip, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("ротация", tip, StringComparison.OrdinalIgnoreCase);

            // И строки состояния с «портянкой» больше нет: итог живёт плашкой.
            Assert.Equal(string.Empty, window.Status);
            Assert.False(window.FindControl<Border>("StatusBar")!.IsVisible, "итог снова ушёл простынёй в строку состояния");
        }
        finally
        {
            backups.ReleaseCopy();
            window.Close();
        }
    }

    private static string Текст(BackupWindow window, string name) =>
        window.FindControl<TextBlock>(name)?.Text ?? string.Empty;
}
