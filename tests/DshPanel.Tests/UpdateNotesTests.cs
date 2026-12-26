using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using DshPanel.Localization;
using DshPanel.Shell;
using DshPanel.Update;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ЗАМЕТКИ К ВЫПУСКУ ЧИТАЮТСЯ, А НЕ ИДУТ ПРОСТЫНЁЙ.
///
/// Владелец жаловался на «сплошной неструктурированный текст» ДВАЖДЫ (`docs\DESIGN.md`, пункты
/// 32–33: про план наката и раздел «Сервер»). Заметки к выпуску приходят с GitHub одной строкой
/// с разметкой, и показанные одним <see cref="TextBlock"/> они читаются ровно так же.
///
/// Поэтому здесь проверяются обе половины:
///
/// 1. **разбор** (<see cref="UpdateNotes.Parse"/>) — чистые функции от текста, перебором случаев:
///    заголовок, подзаголовок, пункт списка, нумерованный пункт, цитата, ограждение, абзац,
///    пустая строка;
/// 2. **показ** (<see cref="UpdateNotesView.Fill"/>) — НАСТОЯЩИЙ построитель: строки становятся
///    отдельными органами, а не одним куском текста.
///
/// ⚠️ Проверка «всё свалилось в одну строку» ловится первой же: у разобранных заметок строк
/// заметно больше одной.
/// </summary>
public class UpdateNotesTests
{
    /// <summary>Заметки такие, какими их публикует выпуск: заголовок, список, абзацы.</summary>
    private const string Body =
        "### Что нового\n" +
        "\n" +
        "- Панель показывает ход обновления\n" +
        "- Замена файлов запускается отдельной кнопкой\n" +
        "\n" +
        "Если запуск не удался, панель скажет об этом словами.\n" +
        "\n" +
        "> Файлы берутся из публичного репозитория.\n" +
        "\n" +
        "1. Скачать архив\n" +
        "2. Сверить сумму\n";

    /// <summary>
    /// ГЛАВНОЕ: заметки разбираются НА СТРОКИ, и видов у них несколько. Одна строка вместо семи
    /// означает, что человек снова увидит простыню.
    /// </summary>
    [Fact]
    public void Заметки_разбираются_на_строки_а_не_в_одну_простыню()
    {
        var lines = UpdateNotes.Parse(Body);

        Assert.True(lines.Count > 5, $"строк в заметках: {lines.Count} — похоже, всё свалилось в одну");
        Assert.Contains(lines, line => line.Kind == UpdateNoteKind.SubHeading);
        Assert.Contains(lines, line => line.Kind == UpdateNoteKind.Bullet);
        Assert.Contains(lines, line => line.Kind == UpdateNoteKind.Numbered);
        Assert.Contains(lines, line => line.Kind == UpdateNoteKind.Quote);
        Assert.Contains(lines, line => line.Kind == UpdateNoteKind.Text);
        Assert.Contains(lines, line => line.Kind == UpdateNoteKind.Blank);
    }

    /// <summary>Заголовки различаются по уровню: одна-две решётки — заголовок, три и глубже — подзаголовок.</summary>
    [Fact]
    public void Заголовок_и_подзаголовок_различаются()
    {
        var lines = UpdateNotes.Parse("# Выпуск\n\n## Раздел\n\n### Мелочь\n\n#### Глубже\n");

        Assert.Equal(
            new[]
            {
                UpdateNoteKind.Heading,
                UpdateNoteKind.Blank,
                UpdateNoteKind.Heading,
                UpdateNoteKind.Blank,
                UpdateNoteKind.SubHeading,
                UpdateNoteKind.Blank,
                UpdateNoteKind.SubHeading,
            },
            lines.Select(line => line.Kind));

        // Решётки в текст НЕ попадают: их рисует окно размером и жирностью.
        Assert.Equal("Выпуск", lines[0].Text);
        Assert.Equal("Раздел", lines[2].Text);
        Assert.Equal("Мелочь", lines[4].Text);
    }

    /// <summary>«#1» без пробела — не заголовок: так выглядит нумерация, а не раздел.</summary>
    [Fact]
    public void Решётка_без_пробела_заголовком_не_считается()
    {
        var single = Assert.Single(UpdateNotes.Parse("#1 в списке"));

        Assert.Equal(UpdateNoteKind.Text, single.Kind);
        Assert.Equal("#1 в списке", single.Text);
    }

    /// <summary>Маркер списка снимается, а НОМЕР остаётся: он часть текста, а не разметка.</summary>
    [Fact]
    public void Пункт_списка_теряет_маркер_а_номер_остаётся()
    {
        var lines = UpdateNotes.Parse("- дефис\n* звёздочка\n+ плюс\n1. первый\n2) второй\n");

        Assert.Equal(
            new[]
            {
                UpdateNoteKind.Bullet, UpdateNoteKind.Bullet, UpdateNoteKind.Bullet,
                UpdateNoteKind.Numbered, UpdateNoteKind.Numbered,
            },
            lines.Select(line => line.Kind));

        Assert.Equal("дефис", lines[0].Text);
        Assert.Equal("звёздочка", lines[1].Text);
        Assert.Equal("плюс", lines[2].Text);
        Assert.Equal("1. первый", lines[3].Text);
        Assert.Equal("2) второй", lines[4].Text);
    }

    /// <summary>
    /// Пустая строка — это ОТСТУП между абзацами, и он нужен один: в теле выпуска пустых строк
    /// подряд бывает по три, и три отступа читались бы дырой. По краям они срезаются.
    /// </summary>
    [Fact]
    public void Пустые_строки_схлопываются_и_срезаются_по_краям()
    {
        var lines = UpdateNotes.Parse("\n\nпервый\n\n\n\nвторой\n\n\n");

        Assert.Equal(
            new[] { UpdateNoteKind.Text, UpdateNoteKind.Blank, UpdateNoteKind.Text },
            lines.Select(line => line.Kind));
    }

    /// <summary>
    /// Ограждённый блок: его знаки человеку не показываются, а содержимое остаётся строками
    /// и НЕ разбирается как заметки — там пример, а не заголовок.
    /// </summary>
    [Fact]
    public void Ограждённый_блок_не_показывает_свои_знаки_и_не_разбирается()
    {
        var lines = UpdateNotes.Parse("до\n\n```\n## это пример заголовка\n- это пример пункта\n```\n\nпосле");

        var code = lines.Where(line => line.Kind == UpdateNoteKind.Code).Select(line => line.Text).ToList();

        Assert.Equal(new[] { "## это пример заголовка", "- это пример пункта" }, code);
        Assert.DoesNotContain(lines, line => line.Text == "```");
        Assert.DoesNotContain(lines, line => line.Kind == UpdateNoteKind.Heading);
    }

    /// <summary>Знаки разметки внутри строки снимаются: человеку нужен текст, а не звёздочки.</summary>
    [Fact]
    public void Знаки_разметки_внутри_строки_снимаются()
    {
        var lines = UpdateNotes.Parse("- **Важно**: версия `v2.1.0` и __подчёркивание__");

        var single = Assert.Single(lines);

        Assert.Equal(UpdateNoteKind.Bullet, single.Kind);
        Assert.Equal("Важно: версия v2.1.0 и подчёркивание", single.Text);
    }

    /// <summary>
    /// Горизонтальная линия — разрыв, а не текст: показывать её знаками значило бы показать
    /// разметку. И она СЛИВАЕТСЯ с соседней пустой строкой — двух отступов подряд не бывает.
    /// </summary>
    [Fact]
    public void Горизонтальная_линия_становится_разрывом()
    {
        var lines = UpdateNotes.Parse("до\n\n---\n\nпосле");

        Assert.Equal(
            new[] { UpdateNoteKind.Text, UpdateNoteKind.Blank, UpdateNoteKind.Text },
            lines.Select(line => line.Kind));

        Assert.DoesNotContain(lines, line => line.Text.Contains("---", StringComparison.Ordinal));
    }

    /// <summary>Пустое тело — пустой список: выдумывать «заметок нет» текстом здесь нельзя, это дело окна.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\n\n")]
    [InlineData(null)]
    public void Пустые_заметки_дают_пустой_список(string? body) => Assert.Empty(UpdateNotes.Parse(body));

    /// <summary>
    /// ПОКАЗ: каждая разобранная строка становится СВОИМ органом, а пустая — воздухом между
    /// абзацами. Одним <see cref="TextBlock"/> заметки выглядели бы простынёй — ровно тем, на что
    /// жаловался владелец.
    /// </summary>
    [AvaloniaFact]
    public void Нарисованные_заметки_идут_строками_а_не_простынёй()
    {
        var panel = new StackPanel();
        var lines = UpdateNotes.Parse(Body);

        UpdateNotesView.Fill(panel, lines);

        Assert.Equal(lines.Count, UpdateNotesView.Count(panel));
        Assert.True(panel.Children.Count > 5, $"органов в заметках: {panel.Children.Count}");

        // Строки текста нарисованы по одной, и маркер пункта рисует ПОКАЗ, а не разбор.
        var texts = panel.Children.OfType<TextBlock>().Select(block => block.Text ?? string.Empty).ToList();

        Assert.Contains("• Панель показывает ход обновления", texts);
        Assert.Contains("Если запуск не удался, панель скажет об этом словами.", texts);

        // Заголовок отличается от абзаца видом: у него крупнее шрифт и он жирнее.
        var heading = panel.Children.OfType<TextBlock>().First(block => block.Text == "Что нового");
        var paragraph = panel.Children.OfType<TextBlock>().First(
            block => block.Text == "Если запуск не удался, панель скажет об этом словами.");

        Assert.True(heading.FontSize > paragraph.FontSize, "заголовок не отличается от абзаца размером");
        Assert.True(heading.FontWeight > paragraph.FontWeight, "заголовок не отличается от абзаца жирностью");

        // Пустая строка — воздух, а не текст.
        Assert.Contains(panel.Children, child => child is Border);
    }

    /// <summary>Пересборка заметок очищает панель: накопление дало бы заметки двух выпусков сразу.</summary>
    [AvaloniaFact]
    public void Пересборка_заметок_не_накапливает_строки()
    {
        var panel = new StackPanel();

        UpdateNotesView.Fill(panel, UpdateNotes.Parse(Body));
        var first = panel.Children.Count;

        UpdateNotesView.Fill(panel, UpdateNotes.Parse("- одна строка"));

        Assert.True(first > 1);
        Assert.Single(panel.Children);
    }

    /// <summary>
    /// ЗАМЕТКИ КАДРА «ОБНОВЛЕНИЕ» НАЗЫВАЮТ РЕАЛЬНУЮ КНОПКУ ЭТОГО КАДРА (витрина 2.5.0, D2 §1.3).
    ///
    /// **От какого случая.** В заметках стояло «кнопка «Обновить» больше не нужна» — такой кнопки
    /// в разделе НЕТ: человек ищет её глазами и не находит. Обещание, которого панель не выполнит
    /// (паспорт §8 п. 3).
    ///
    /// ⚠️ Тело заметок живёт В КОДЕ КАДРА (`src\DshPanel\Program.cs`, `ShotUpdateControl.Body`) —
    /// `const`, то есть исходник и есть артефакт кадра; проверять его через окно значило бы мерить
    /// вёрстку, а не слова. Названа должна быть кнопка ЭТОГО кадра («Скачать и подготовить»):
    /// кнопка замены в нём СКРЫТА и позвать к ней нельзя.
    ///
    /// Мутации, которые обязаны упасть здесь: «вернуть «Обновить»/“Refresh”/「刷新」 как имя кнопки» ·
    /// «не назвать реальную кнопку» · «вернуть приглашение нажать» (см. тест ниже).
    ///
    /// ⚠️ ВТОРАЯ ПОЛОВИНА — В СОСЕДНЕМ ТЕСТЕ (`Заметки_кадра_обновления_не_зовут_нажать`): там слово
    /// про то, что кнопка может быть ВЫКЛЮЧЕНА. Один тест — одна мысль.
    /// </summary>
    [Fact]
    public void Заметки_кадра_обновления_называют_реальную_кнопку()
    {
        var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);
        Assert.False(string.IsNullOrEmpty(root), "не нашёл корень репозитория");

        var body = UpdateShotBody(File.ReadAllText(Path.Combine(root!, "src", "DshPanel", "Program.cs")));

        foreach (var language in new[] { "ru", "en", "zh" })
        {
            var section = Section(body, language);

            // НАЗВАНА НАСТОЯЩАЯ КНОПКА — словами словаря, а не литералом проверки.
            Assert.Contains(
                Loc.TIn(language, nameof(PanelStrings.UpdatePrepareButton)),
                section,
                StringComparison.Ordinal);

            // И НИ ОДНОГО ИМЕНИ КНОПКИ, КОТОРОЙ В КАДРЕ НЕТ.
            foreach (var stale in new[] { "«Обновить»", "“Refresh”", "“刷新”", "「刷新」" })
            {
                Assert.DoesNotContain(stale, section, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// АБЗАЦ ЗАМЕТОК НЕ ЗОВЁТ НАЖАТЬ — КНОПКА В КАДРЕ МОЖЕТ БЫТЬ ВЫКЛЮЧЕНА (D3 §1.5, витрина 2.5.0).
    ///
    /// **От какого случая.** Было «Обновиться можно здесь же: нажмите «Скачать и подготовить» — …».
    /// В кадре `settings-update` эта кнопка ВЫКЛЮЧЕНА («У вас последняя версия — обновляться не нужно»,
    /// `UpdateLines` ⇒ `UpdateAlreadyLatest`), и приглашение нажать спорило с собственным кадром.
    ///
    /// **Как держится.** В абзаце нет повелительного наклонения и нет «можно здесь же», а кнопка
    /// названа ПОДЛЕЖАЩИМ: «Кнопка «Скачать и подготовить» скачает…» / “The … button downloads…” /
    /// 「…按钮会下载…」 — строка описывает, что кнопка делает, и остаётся правдой и у выключенной
    /// кнопки (выключенный орган объясняет себя, `10-foundations` §1.8, AV-10).
    ///
    /// Мутация, которая обязана упасть здесь: вернуть старый абзац («нажмите …» / “press …” / 「点按…」).
    /// </summary>
    [Fact]
    public void Заметки_кадра_обновления_не_зовут_нажать()
    {
        var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);
        Assert.False(string.IsNullOrEmpty(root), "не нашёл корень репозитория");

        var body = UpdateShotBody(File.ReadAllText(Path.Combine(root!, "src", "DshPanel", "Program.cs")));

        foreach (var language in new[] { "ru", "en", "zh" })
        {
            var section = Section(body, language);
            var label = Loc.TIn(language, nameof(PanelStrings.UpdatePrepareButton));

            // НИ ОДНОГО ПРИГЛАШЕНИЯ: повелительного наклонения и «можно здесь же» в абзаце нет.
            foreach (var call in new[] { "нажмите", "нажать", "press", "点按", "обновиться можно здесь же", "you can update right here", "可以在这里直接更新" })
            {
                Assert.DoesNotContain(call, section, StringComparison.OrdinalIgnoreCase);
            }

            // А КНОПКА НАЗВАНА ПОДЛЕЖАЩИМ — форма D3, своя у каждого языка.
            var named = language switch
            {
                "en" => label + "” button",
                "zh" => label + "”按钮",
                _ => "Кнопка «" + label + "»",
            };

            Assert.Contains(named, section, StringComparison.Ordinal);
        }
    }

    /// <summary>ТЕЛО ЗАМЕТОК КАДРА из исходника: от `const` до закрывающей точки с запятой.</summary>
    private static string UpdateShotBody(string program)
    {
        var start = program.IndexOf("private const string Body", StringComparison.Ordinal);
        Assert.True(start >= 0, "в Program.cs не нашлось тело заметок кадра (ShotUpdateControl.Body)");

        var end = program.IndexOf("\";", start, StringComparison.Ordinal);
        Assert.True(end > start, "тело заметок кадра не закрылось");

        return program[start..end];
    }

    /// <summary>ОДИН ЯЗЫКОВОЙ БЛОК ТЕЛА: от `## RU/EN/ZH` до следующего блока.</summary>
    private static string Section(string body, string language)
    {
        var mark = language switch
        {
            "en" => "## EN",
            "zh" => "## ZH",
            _ => "## RU",
        };

        var at = body.IndexOf(mark, StringComparison.Ordinal);
        Assert.True(at >= 0, $"в теле заметок кадра нет блока «{mark}»");

        var end = body.Length;

        foreach (var other in new[] { "## RU", "## EN", "## ZH" }.Where(value => value != mark))
        {
            var next = body.IndexOf(other, at + mark.Length, StringComparison.Ordinal);

            if (next >= 0 && next < end) end = next;
        }

        return body[at..end];
    }
}
