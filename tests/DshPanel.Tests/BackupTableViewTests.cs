using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using DshPanel.Backup;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// КАРТОЧКИ ГОТОВЫХ КОПИЙ — вид, который пришёл на смену таблице (t39, приёмка T22).
///
/// Утверждённый макет `backup/01-backup-list` рисует `.copy`: дата крупно, справа размер и число
/// файлов, состав подписью, выбранная — рамкой основного цвета. Проверки ниже стерегут ровно это
/// и поведение, которое было у таблицы и должно остаться: выбор мышью и клавиатурой, фокус,
/// раскрытие фактов, пометки и тон.
/// </summary>
[Collection(PanelLookCollection.Name)]
public class BackupTableViewTests
{
    private static BackupEntry Copy(
        string name,
        DateTime moment,
        long bytes,
        int files,
        bool engine = true,
        bool sessions = true,
        bool keys = true,
        string error = "",
        bool readable = true,
        string engineVersion = "0.2.1",
        bool privateKeys = false,
        bool live = false,
        bool broken = false,
        bool foreign = false) => new()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), name),
        CreatedAt = moment,
        Bytes = bytes,
        Files = files,
        WithEngine = engine,
        WithSessions = sessions,
        WithCredentials = keys,
        WithKeyRing = privateKeys,
        LiveCopy = live,
        EngineBroken = broken,
        EngineForeign = foreign,
        EngineVersion = engine ? engineVersion : string.Empty,
        Readable = readable,
        Error = error,
    };

    /// <summary>Три разные копии — чтобы «первая» и «третья» различались содержимым, а не номером.</summary>
    private static List<BackupEntry> Three() => new()
    {
        Copy("dsh2-backup-2026-09-26-013500-full.zip", new DateTime(2026, 9, 26, 1, 35, 0), 4_194_304, 12),
        Copy("dsh2-backup-2026-09-25-210000-thin.zip", new DateTime(2026, 9, 25, 21, 0, 0), 1024, 3,
            engine: false, sessions: false, keys: false),
        Copy("dsh2-backup-2026-09-24-120000-full.zip", new DateTime(2026, 9, 24, 12, 0, 0), 2048, 7,
            sessions: false),
    };

    /// <summary>Список в настоящем показанном окне: только так у карточек есть границы, кадр и мышь.</summary>
    private static (Window Window, Grid Table, List<int> Chosen) Stand(
        IReadOnlyList<BackupEntry> entries, int selected = -1)
    {
        var chosen = new List<int>();
        var table = new Grid();
        var window = new Window { Width = 900, Height = 300, Content = table };

        window.Show();
        PanelTestStand.Settle();

        BackupTableView.Fill(table, entries, selected, chosen.Add);
        PanelTestStand.Settle();

        return (window, table, chosen);
    }

    private static string Text(Border card) => string.Join(
        "\n",
        card.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? string.Empty));

    /// <summary>
    /// КАРТОЧКА НА КОПИЮ, А НЕ ТАБЛИЦА: строк ровно столько, сколько копий, у каждой класс
    /// формы `.copy`, и НИ ОДНОЙ подписи колонок («Дата и время», «Размер» и т. д.) — их в
    /// макете нет, значения говорят сами.
    /// </summary>
    [AvaloniaFact]
    public void Карточек_столько_же_сколько_копий_и_шапки_колонок_нет()
    {
        var (window, table, _) = Stand(Three());

        try
        {
            var cards = BackupTableView.Rows(table);

            Assert.Equal(3, cards.Count);

            foreach (var card in cards)
            {
                Assert.Contains(BackupTableView.RowClass, card.Classes);
                Assert.Contains(BackupTableView.CardClass, card.Classes);
            }

            var text = string.Join("\n", cards.Select(Text));

            Assert.DoesNotContain("Дата и время", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Что внутри", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Особенности", text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// КАРТОЧКА ГОВОРИТ ТЕМ ЖЕ, ЧЕМ ГОВОРИЛА СТРОКА: дата, состав, размер и число файлов — из
    /// ОПИСИ архива и ниоткуда больше.
    /// </summary>
    [AvaloniaFact]
    public void Карточка_показывает_дату_состав_размер_и_файлы()
    {
        var entries = Three();
        var (window, table, _) = Stand(entries);

        try
        {
            var first = Text(BackupTableView.Rows(table)[0]);

            Assert.Contains(BackupTableView.Moment(entries[0]), first, StringComparison.Ordinal);
            Assert.Contains(BackupTableView.Inside(entries[0]), first, StringComparison.Ordinal);
            Assert.Contains(BackupTableView.Size(entries[0]), first, StringComparison.Ordinal);
            Assert.Contains(BackupTableView.Files(entries[0]), first, StringComparison.Ordinal);

            var second = Text(BackupTableView.Rows(table)[1]);

            Assert.Contains(BackupTableView.Moment(entries[1]), second, StringComparison.Ordinal);
            Assert.Contains(PanelStrings.BackupInsideNoServer, second, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>ПОМЕТКИ КАРТОЧКИ — словами и тоном; нечитаемая опись называет ПРИЧИНУ, а не пустоту.</summary>
    [AvaloniaFact]
    public void Пометки_и_причина_нечитаемой_описи_видны_на_карточке()
    {
        var entries = new List<BackupEntry>
        {
            Copy("live.zip", new DateTime(2026, 9, 26, 1, 35, 0), 2048, 3, live: true),
            Copy("broken.zip", new DateTime(2026, 9, 25, 1, 0, 0), 1024, 0,
                readable: false, error: "опись не читается"),
        };

        var (window, table, _) = Stand(entries);

        try
        {
            Assert.Contains(entries[0].Marks[0], Text(BackupTableView.Rows(table)[0]), StringComparison.Ordinal);

            var broken = Text(BackupTableView.Rows(table)[1]);

            Assert.Contains("опись не читается", broken, StringComparison.Ordinal);
            Assert.DoesNotContain("данные", broken, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>ЩЕЛЧОК ВЫБИРАЕТ ИМЕННО ЭТУ КАРТОЧКУ — настоящей мышью по настоящему окну.</summary>
    [AvaloniaFact]
    public void Щелчок_мышью_выбирает_ту_карточку_по_которой_нажали()
    {
        var (window, table, chosen) = Stand(Three());

        try
        {
            var card = BackupTableView.Rows(table)[1];
            var point = card.TranslatePoint(new Point(card.Bounds.Width / 2, card.Bounds.Height / 2), window);

            Assert.NotNull(point);

            window.MouseDown(point!.Value, MouseButton.Left);
            window.MouseUp(point.Value, MouseButton.Left);
            PanelTestStand.Settle();

            Assert.Equal(new[] { 1 }, chosen);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// КЛАВИАТУРА: стрелки водят выбор и ФОКУС по карточкам. Клавиша нажимается настоящим вводом,
    /// а не событием «в воздух»: иначе проверка доказала бы, что обработчик лежит на карточке,
    /// а не что клавиатура до неё доехала.
    /// </summary>
    [AvaloniaFact]
    public void Стрелки_водят_выбор_и_фокус_по_карточкам()
    {
        var (window, table, chosen) = Stand(Three(), selected: 0);

        try
        {
            var first = BackupTableView.Rows(table)[0];
            first.Focus(NavigationMethod.Directional);
            PanelTestStand.Settle();

            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            PanelTestStand.Settle();

            Assert.Equal(new[] { 1 }, chosen);
            Assert.True(BackupTableView.Rows(table)[1].IsFocused, "фокус не поехал за выбором");

            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            PanelTestStand.Settle();

            Assert.Equal(new[] { 1, 0 }, chosen);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ВЫБОР — КЛАСС, А РАЗМЕР КАРТОЧКИ НЕ МЕНЯЕТСЯ: подсветка это цвет, а не мерка. Рамку
    /// основного цвета даёт тема (`Border.copyCard.backupSelected` в App.axaml) — проверяем,
    /// что класс стоит и что правило вида объявлено с ролью основного цвета.
    /// </summary>
    [AvaloniaFact]
    public void Выбор_ставит_класс_и_не_меняет_размер_карточки()
    {
        var (window, table, _) = Stand(Three(), selected: 1);

        try
        {
            var cards = BackupTableView.Rows(table);

            Assert.Contains(BackupTableView.SelectedClass, cards[1].Classes);
            Assert.DoesNotContain(BackupTableView.SelectedClass, cards[0].Classes);

            var height = cards[1].Bounds.Height;

            BackupTableView.Select(table, 0);
            PanelTestStand.Settle();

            Assert.Contains(BackupTableView.SelectedClass, BackupTableView.Rows(table)[0].Classes);
            Assert.DoesNotContain(BackupTableView.SelectedClass, BackupTableView.Rows(table)[1].Classes);
            Assert.Equal(height, BackupTableView.Rows(table)[1].Bounds.Height);

            var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);

            Assert.False(string.IsNullOrEmpty(root), "не нашёл корень репозитория");

            var styles = System.IO.File.ReadAllText(
                System.IO.Path.Combine(root!, "src", "DshPanel", "App.axaml"));

            Assert.Contains("Border.copyCard.backupSelected", styles, StringComparison.Ordinal);
            Assert.Contains(
                "PanelPrimaryBrush", styles[styles.IndexOf("Border.copyCard.backupSelected", StringComparison.Ordinal)..],
                StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// РАСКРЫТИЕ ФАКТОВ — ВТОРЫМ УРОВНЕМ: шеврон стоит в самой карточке, разворот идёт сразу под
    /// ней, и раскрытая карточка не теряет выбор.
    /// </summary>
    [AvaloniaFact]
    public void Раскрытая_карточка_показывает_факты_вторым_уровнем()
    {
        var entries = Three();
        var chosen = new List<int>();
        var table = new Grid();
        var window = new Window { Width = 900, Height = 400, Content = table };

        window.Show();
        PanelTestStand.Settle();

        try
        {
            BackupTableView.Fill(
                table,
                entries,
                selected: 0,
                expanded: 0,
                chosen.Add,
                toggleDetails: _ => { },
                details: entry => new[]
                {
                    new DetailsSection(PanelStrings.DetailsHeading, new[] { new DetailsFact("Файл", entry.Path) }),
                });

            PanelTestStand.Settle();

            var cards = BackupTableView.Rows(table);

            Assert.Equal(3, cards.Count);
            Assert.Contains(BackupTableView.SelectedClass, cards[0].Classes);

            var details = table.Children
                .OfType<DetailsView>()
                .Single();

            Assert.True(details.IsExpanded, "разворот фактов не раскрыт");
            Assert.Contains(
                "Файл",
                string.Join("\n", details.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? string.Empty)),
                StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// СПИСОК НЕ ПРОКРУЧИВАЕТСЯ ВШИРЬ: карточки переносят состав на вторую строку, а не требуют
    /// колонок. На минимальной ширине окна 620 это значит «ничего не обрезано тихо».
    /// </summary>
    [AvaloniaFact]
    public void Список_карточек_не_требует_горизонтальной_прокрутки()
    {
        var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);
        Assert.False(string.IsNullOrEmpty(root), "не нашёл корень репозитория");

        var markup = System.IO.File.ReadAllText(
            System.IO.Path.Combine(root!, "src", "DshPanel", "Views", "BackupWindow.axaml"));

        var list = System.Text.RegularExpressions.Regex.Match(
            markup,
            "<ScrollViewer[^>]*MaxHeight=\"320\"[^>]*>",
            System.Text.RegularExpressions.RegexOptions.Singleline);

        Assert.True(list.Success, "не нашёл список карточек в разметке окна");
        Assert.Contains("HorizontalScrollBarVisibility=\"Disabled\"", list.Value);
        Assert.Contains("VerticalScrollBarVisibility=\"Auto\"", list.Value);
    }
}
