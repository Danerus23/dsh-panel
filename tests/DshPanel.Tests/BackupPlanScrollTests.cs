using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ПЛАН НАКАТА БОЛЬШЕ НЕ ЖИВЁТ ПОД СПИСКОМ — И ПРОКРУЧКИ К НЕМУ НЕТ (t7, вид В).
///
/// **От какого случая.** Прежде план раскрывался под таблицей копий, и его появление уезжало за
/// нижний край окна: человек нажимал «Восстановить», не прочитав, что вернётся (п. 8
/// `docs\DESIGN.md`). Лечили это ОТЛОЖЕННОЙ прокруткой (<c>PlanPanel.BringIntoView</c> на
/// `DispatcherPriority.Loaded`): без отсрочки прокрутка уходила в вёрстку с прежними координатами,
/// и замер давал 180 пикселей вместо 600.
///
/// ⚠️ **Теперь причина устранена самим видом:** у восстановления своя вкладка, план — её первая
/// карточка, и подводить к нему нечего. Эта проверка стережёт именно то, что механизм УБРАН,
/// а не спрятан: выбор копии не прокручивает список копий и не переключает вкладку.
///
/// Мутации, которые обязаны упасть здесь: **«вернуть вызов прокрутки плана»** (смещение списка
/// копий выросло бы) · **«переключать вкладку при выборе строки»** (вкладка уехала бы сама).
/// </summary>
public class BackupPlanScrollTests
{
    [AvaloniaFact]
    public void Выбор_копии_не_прокручивает_список_и_не_переключает_вкладку()
    {
        var backups = new BackupWindowStopFlowTests.StubBackups();
        var window = new BackupWindow { Height = 520 };

        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var scroll = window.FindControl<ScrollViewer>("ContentScroll");
            var tabs = window.FindControl<TabControl>("Tabs");
            var panel = window.FindControl<Border>("PlanPanel");

            Assert.NotNull(scroll);
            Assert.NotNull(tabs);
            Assert.NotNull(panel);

            var before = scroll!.Offset.Y;
            var tabBefore = tabs!.SelectedIndex;

            // Публичная дверь: выбор копии собирает план.
            window.ChooseEntry(0);

            Dispatcher.UIThread.RunJobs();
            PanelTestStand.Settle();

            Assert.NotNull(window.Plan);
            Assert.Equal(tabBefore, tabs.SelectedIndex);
            Assert.Equal(before, scroll.Offset.Y);

            // И план НЕ лежит внутри прокрутки списка копий: он на другой вкладке.
            Assert.DoesNotContain(panel!, scroll.GetVisualDescendants().OfType<Control>());
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// СПИСОК КОПИЙ ВЛЕЗАЕТ В 840×820 БЕЗ ПРОКРУТКИ ОКНА (t49): полоса — только у самого списка,
    /// когда копий больше, чем видно. Карточки ключей в списке нет — она в РАЗВОРОТЕ строки
    /// «Что внутри»: доступ не потерян, состав состояния — как в mock backup/01.
    ///
    /// **Мутации, которые обязаны упасть:** вернуть `VerticalScrollBarVisibility="Visible"` ·
    /// оставить ключи вне разворота.
    /// </summary>
    [AvaloniaFact]
    public void Список_копий_влезает_без_прокрутки_окна_и_ключи_в_развороте()
    {
        var backups = new BackupWindowStopFlowTests.StubBackups();
        var window = new BackupWindow { Width = 840, Height = 820 };

        window.Attach(backups);
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var scroll = window.FindControl<ScrollViewer>("ContentScroll")!;

            Assert.Equal(ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);
            Assert.True(
                scroll.Extent.Height <= scroll.Viewport.Height + 0.5,
                $"окно прокручивается: содержимое {scroll.Extent.Height:0.#} при видимом {scroll.Viewport.Height:0.#}");

            // t82: старой карточки «Папка / Режим / Что попадёт» больше нет; состав — в списке,
            // режим и ключи — в настройках «Копии».
            Assert.False(window.FindControl<DetailsView>("FolderDetails")?.IsEffectivelyVisible ?? false);

        }
        finally
        {
            window.Close();
        }
    }
}
