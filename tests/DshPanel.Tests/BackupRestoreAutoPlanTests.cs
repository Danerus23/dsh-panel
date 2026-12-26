using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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
/// ПЛАН НАКАТА СТРОИТСЯ САМ, А «ВЫБРАТЬ ДРУГУЮ» РАБОТАЕТ И НА ТОЙ ЖЕ КОПИИ (t31).
///
/// **От какого случая — живая приёмка владельца 29.11.2026.** На вкладке «Восстановление» копия была
/// выбрана и показана карточкой, но кнопка «Восстановить» стояла погашенной: план наката строился
/// только по щелчку по строке (`ShowPlan` звалась из `ChooseEntry`/`OnCopyChosen`), а при открытии
/// окна выбор ставился без неё — `_plan` оставался пуст. «Выбрать другую» не помогала: нажатие на
/// ТУ ЖЕ строку не меняет `SelectedIndex`, `SelectionChanged` не приходит, плана всё нет.
///
/// **Что стерегут эти проверки.** (1) окно с копиями готово к накату БЕЗ единого щелчка; (2) нажатие
/// на ту же строку в «Выбрать другую» строит план, даже когда выбранная копия не изменилась;
/// (3) без копий кнопка погашена, и подсказка называет причину; (4) «Отмена» доступна, когда план есть.
/// </summary>
public class BackupRestoreAutoPlanTests
{
    /// <summary>
    /// ПОДСТАВНОЙ ДОМЕН КОПИЙ: одна готовая копия, план по заказу.
    ///
    /// ⚠️ `PlanAvailable` существует ровно для одного: изобразить положение, в котором выбранная
    /// копия есть, а плана нет (архив ещё не читался). Это и есть условие, при котором нажатие на ту
    /// же строку обязано строить план — иначе проверка (2) была бы зелёной всегда.
    /// </summary>
    private sealed class PlanBackups : IBackupControl
    {
        public bool PlanAvailable { get; set; } = true;

        public int PlanCalls { get; private set; }

        public IReadOnlyList<BackupEntry> Entries { get; set; } = new[]
        {
            new BackupEntry
            {
                Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "auto-plan-copy.zip"),
                CreatedAt = new DateTime(2026, 11, 29, 9, 29, 0, DateTimeKind.Local),
                Bytes = 7838315315,
                Files = 100349,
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

        public bool CanChangeComposition => true;

        public BackupScope Scope { get; set; } = BackupScope.Auto;

        public IReadOnlyList<string> ExtraExclusions => Array.Empty<string>();

        public bool SetScope(BackupScope scope)
        {
            Scope = scope;
            return true;
        }

        public bool SetExtraExclusions(IReadOnlyList<string> names) => true;

        public BackupEstimate Estimate(BackupScope scope) => new(false, 0);

        public bool Busy => false;

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public IReadOnlyList<string> KeyDirectories => Array.Empty<string>();

        public IReadOnlyList<KeyDirSuggestion> KeySuggestions => Array.Empty<KeyDirSuggestion>();

        public bool SetWithKeys(bool value) => true;

        public bool AddKeyDirectory(string path) => true;

        public void Refresh()
        {
        }

        public bool OpenFolder(out string error)
        {
            error = string.Empty;
            return true;
        }

        public string NextArchivePath() => System.IO.Path.Combine(Folder, "next.zip");

        public CopyOutcome CreateCopy(string archivePath, bool serverRunning, bool shareable, Action<string>? progress = null) =>
            new(true, string.Empty, null);

        /// <summary>
        /// План наката. ⚠️ `null!` здесь НАМЕРЕННО: интерфейс объявляет ответ ненулевым, а окно обязано
        /// пережить «плана нет» (архив не прочитался) — именно эту ветку и сторожит проверка (2).
        /// </summary>
        public RestorePlan PlanRestore(string archivePath, bool withEngine, bool withPanel, bool withKeys)
        {
            PlanCalls++;

            if (!PlanAvailable) return null!;

            return new RestorePlan(
                Ok: true,
                Error: string.Empty,
                ArchivePath: archivePath,
                Manifest: new BackupManifest { Machine = "TEST-MACHINE", User = "tester" },
                WorkingDirectory: Folder,
                Groups: Array.Empty<RestoreGroup>(),
                Notes: Array.Empty<string>(),
                UnsafeEntries: 0);
        }

        public RestoreOutcome RunRestore(
            RestorePlan plan,
            bool withEngine,
            bool withPanel,
            bool withKeys,
            bool serverRunning,
            Action<string>? progress = null) =>
            new(true, string.Empty, null);
    }

    private static Button Run(BackupWindow window) => window.FindControl<Button>("RunRestoreButton")!;

    private static Button Cancel(BackupWindow window) => window.FindControl<Button>("CancelRestoreButton")!;

    /// <summary>
    /// (1) ОКНО С КОПИЯМИ ГОТОВО К НАКАТУ БЕЗ ЩЕЛЧКА: план есть, «Восстановить» доступна, выбрана
    /// первая копия. Мутация «убрать построение плана при открытии» роняет эту проверку.
    /// </summary>
    [AvaloniaFact]
    public void Окно_с_копиями_строит_план_без_щелчка()
    {
        var backups = new PlanBackups();

        var window = new BackupWindow { Height = 820 };
        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            // НИ ОДНОГО ЩЕЛЧКА ПО СТРОКЕ: окно только что открыто.
            Assert.Equal(0, window.SelectedEntry);
            Assert.NotNull(window.Plan);
            Assert.True(Run(window).IsEnabled, "«Восстановить» погашена, хотя копия выбрана и план есть");

            // (4) «Отмена» доступна, когда план есть. Её СЕРЫЙ вид в кадре владельца — роль
            // вторичной кнопки (`panelSecondary`), а не запрет: недоступность здесь была бы ложью.
            Assert.True(Cancel(window).IsEnabled, "«Отмена» недоступна при готовом плане");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// (2) «ВЫБРАТЬ ДРУГУЮ» И ЩЕЛЧОК ПО ТОЙ ЖЕ КОПИИ: план строится, кнопка становится доступной.
    /// Мутация «убрать обработчик нажатия на ту же строку» роняет эту проверку.
    /// </summary>
    [AvaloniaFact]
    public void Щелчок_по_той_же_копии_строит_план()
    {
        var backups = new PlanBackups { PlanAvailable = false };

        var window = new BackupWindow { Height = 820 };
        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            // ПЛАНА НЕТ, ХОТЯ КОПИЯ ВЫБРАНА: именно так выглядел живой дефект.
            Assert.Equal(0, window.SelectedEntry);
            Assert.Null(window.Plan);
            Assert.False(Run(window).IsEnabled, "«Восстановить» доступна без плана");

            // Архив прочитался — теперь нажатие на ТУ ЖЕ (уже выбранную) строку обязано дать план.
            backups.PlanAvailable = true;

            // СНАЧАЛА НА ВКЛАДКУ «ВОССТАНОВЛЕНИЕ»: поле выбора и его список живут там, и вне
            // выбранной вкладки строки не разложены (места на экране у них нет, нажимать не по чему).
            window.FindControl<TabControl>("Tabs")!.SelectedIndex = 1;
            PanelTestStand.Settle();
            window.FindControl<Button>("ChooseCopyButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PanelTestStand.Settle();

            var list = window.FindControl<ListBox>("CopyList")!;
            var first = list.GetVisualDescendants().OfType<ListBoxItem>().FirstOrDefault();

            Assert.True(first is not null, "в открытом списке нет ни одной строки");
            Assert.Equal(0, list.SelectedIndex);

            var point = first!.TranslatePoint(new Point(first.Bounds.Width / 2, first.Bounds.Height / 2), window);
            Assert.True(point is not null, $"строка списка не имеет места на экране ({first.Bounds.Width:0.#}×{first.Bounds.Height:0.#})");

            // НАСТОЯЩАЯ МЫШЬ ПО НАСТОЯЩЕМУ ОКНУ: тот же путь, каким шёл владелец.
            window.MouseDown(point!.Value, MouseButton.Left);
            window.MouseUp(point.Value, MouseButton.Left);
            PanelTestStand.Settle();

            Assert.NotNull(window.Plan);
            Assert.True(Run(window).IsEnabled, "после нажатия на ту же копию «Восстановить» осталась погашенной");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// (3) КОПИЙ НЕТ: кнопка погашена, и ПОДСКАЗКА НАЗЫВАЕТ ПРИЧИНУ (серая кнопка без объяснения —
    /// дефект). Поведение не менялось — проверка сторожит, что оно не поехало от правки (A).
    /// </summary>
    [AvaloniaFact]
    public void Без_копий_кнопка_погашена_и_причина_в_подсказке()
    {
        var backups = new PlanBackups { Entries = Array.Empty<BackupEntry>() };

        var window = new BackupWindow { Height = 820 };
        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            Assert.Null(window.Plan);
            Assert.False(Run(window).IsEnabled, "«Восстановить» доступна, хотя копий нет");

            Assert.Equal(
                PanelStrings.TipRestoreRunNoCopies,
                ToolTip.GetTip(Run(window)) as string);
        }
        finally
        {
            window.Close();
        }
    }
}
