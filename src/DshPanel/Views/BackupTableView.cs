using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using DshPanel.Backup;
using DshPanel.Localization;
using DshPanel.Shell;

namespace DshPanel.Views;

/// <summary>
/// КАРТОЧКИ ГОТОВЫХ КОПИЙ — то, что человек читает в окне «Резервное копирование».
///
/// **Слово владельца и приёмка.** С 28.09.2026 список копий был ТАБЛИЦЕЙ; приёмка вида T22
/// (29.11.2026) показала, что утверждённый макет `backup/01-backup-list` рисует КАРТОЧКИ:
/// дата крупно, справа размер и число файлов, состав подписью, выбранная — рамкой основного
/// цвета. Расхождение с макетом было 69,25 % (светлая) и 99,7 % (тёмная) — это блокер, и
/// таблица заменена карточками той же формы, что `.copy` макета.
///
/// ⚠️ **Ничего не решается здесь.** Каждое слово карточки — поле <see cref="BackupEntry"/>,
/// прочитанное из описи архива: дата, «что внутри», размер, число файлов и пометки. Второго
/// расчёта нет.
///
/// ⚠️ **Карточка — настоящий орган:** её можно взять с клавиатуры (стрелки, Home/End), у неё
/// видно фокус, курсор-рука, наведение и выбор. Выбор меняет ТОЛЬКО рамку и подложку
/// (правило «состояние не двигает размер» сторожит <c>PanelRhythmTests</c>).
/// </summary>
public static class BackupTableView
{
    /// <summary>Класс карточки копии: по нему тема ставит наведение, выбор и кольцо фокуса.</summary>
    public const string RowClass = "backupRow";

    /// <summary>Класс ВЫБРАННОЙ карточки: рамка основного цвета (`.copy--on` макета).</summary>
    public const string SelectedClass = "backupSelected";

    /// <summary>Класс формы карточки: подложка, рамка, скругление и отступы (`.copy`).</summary>
    public const string CardClass = "copyCard";

    /// <summary>
    /// Вид курсора у карточки — «рука». ОДНО значение на весь список и на проверку: стрелка
    /// вместо руки ничего не обещает, а «курсор вообще есть» прошло бы и с ней.
    /// </summary>
    public const StandardCursorType PointerCursor = StandardCursorType.Hand;

    /// <summary>
    /// Момент копии словами: дата и время. Пустая дата названа словами, а не пустотой.
    /// Шаблон — <see cref="DateText"/> по языку панели (DEF-041).
    /// </summary>
    public static string Moment(BackupEntry entry, string? language = null)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return entry.CreatedAt == default
            ? PanelStrings.BackupTimeUnknown
            : DateText.DateAndTime(entry.CreatedAt, language);
    }

    /// <summary>
    /// ЧТО ВНУТРИ КОПИИ — вместо «типа» (t7): «данные · сервер DSH 0.2.1» или
    /// «данные · сервера DSH нет». Нечитаемая опись не выдумывает состав.
    /// </summary>
    public static string Inside(BackupEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!entry.Readable) return string.Empty;

        if (!entry.WithEngine)
            return string.Join(" · ", PanelStrings.BackupInsideData, PanelStrings.BackupInsideNoServer);

        var version = entry.EngineVersion.Length > 0 ? entry.EngineVersion : PanelStrings.BackupUnknown;

        return string.Join(
            " · ",
            PanelStrings.BackupInsideData,
            string.Format(CultureInfo.CurrentCulture, PanelStrings.BackupInsideServerFormat, version));
    }

    /// <summary>Размер архива. Неизвестен (файл не прочитался) — пусто, а не «0 Б».</summary>
    public static string Size(BackupEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return entry.Bytes > 0 ? BackupFormat.Size(entry.Bytes) : string.Empty;
    }

    /// <summary>Сколько файлов в архиве. Ноль в описи значит «не сосчитано» — пусто.</summary>
    public static string Files(BackupEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return FilesText(entry.Files);
    }

    /// <summary>
    /// «12 файл(ов)» — ОДНО место на две таблицы: список копий и план наката
    /// (<see cref="RestoreTableView"/>). Ноль значит «не сосчитано» — пустая строка.
    /// </summary>
    public static string FilesText(int files) => files > 0
        ? string.Format(
            CultureInfo.CurrentCulture,
            PanelStrings.BackupFilesFormat,
            files.ToString("N0", CultureInfo.InvariantCulture))
        : string.Empty;

    /// <summary>
    /// ОСОБЕННОСТИ КОПИИ — по тому, что панель знает из описи: пометки строки и файл ключа
    /// доступа. Нечитаемая опись даёт ПРИЧИНУ, а не пустое место.
    /// </summary>
    public static string Features(BackupEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!entry.Readable)
        {
            return string.Format(
                CultureInfo.CurrentCulture,
                PanelStrings.BackupManifestBrokenFormat,
                entry.Error.Length > 0 ? entry.Error : PanelStrings.BackupUnknown);
        }

        var parts = new List<string>(entry.Marks);

        if (entry.WithCredentials) parts.Add(PanelStrings.BackupWithKey);

        return string.Join(", ", parts);
    }

    /// <summary>ТОН ОСОБЕННОСТЕЙ — тот же, что у состояния (авария / внимание / нейтрально).</summary>
    public static TrayTone FeatureTone(BackupEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!entry.Readable || entry.EngineBroken) return TrayTone.Bad;
        if (entry.LiveCopy || entry.EngineForeign) return TrayTone.Warning;

        return TrayTone.Neutral;
    }

    /// <summary>
    /// СТРОКА ДЛЯ ВЫПАДАЮЩЕГО ВЫБОРА КОПИИ на вкладке восстановления: дата · размер · файлов
    /// и пометки. Тот же набор слов, что в карточке, — но в одну строку.
    /// </summary>
    public static string Choice(BackupEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var parts = new List<string> { Moment(entry) };

        if (Size(entry).Length > 0) parts.Add(Size(entry));
        if (Files(entry).Length > 0) parts.Add(Files(entry));

        var features = entry.Readable ? string.Join(", ", entry.Marks) : string.Empty;
        if (features.Length > 0) parts.Add(features);

        return string.Join(" · ", parts);
    }

    /// <summary>
    /// Отпечаток карточки — то, по чему окно решает, пересобирать ли список. Собирается из тех
    /// же слов, что видит человек: разошлись они — список пора пересобрать.
    /// </summary>
    public static string Signature(BackupEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return string.Join(" · ", Moment(entry), Inside(entry), Size(entry), Files(entry), Features(entry));
    }

    /// <summary>
    /// Наполнить сетку карточками: по карточке на каждую копию, без строки заголовков —
    /// в макете её нет, а подписи полей несут сами значения.
    /// </summary>
    public static void Fill(
        Grid target,
        IReadOnlyList<BackupEntry> entries,
        int selected,
        Action<int> choose) =>
        Fill(target, entries, selected, expanded: -1, choose, toggleDetails: null, details: null);

    /// <summary>
    /// Та же сетка, но карточка РАСКРЫВАЕТСЯ (C2-a): шеврон стоит В САМОЙ карточке, разворот
    /// идёт сразу под ней и живёт ВТОРЫМ (и только вторым) уровнем.
    /// </summary>
    public static void Fill(
        Grid target,
        IReadOnlyList<BackupEntry> entries,
        int selected,
        int expanded,
        Action<int> choose,
        Action<int>? toggleDetails,
        Func<BackupEntry, IReadOnlyList<DetailsSection>>? details)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(choose);

        var focusedBefore = Rows(target).Any(row => row.IsFocused);

        target.Children.Clear();
        target.RowDefinitions.Clear();
        target.ColumnDefinitions.Clear();
        target.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

        var line = 0;

        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            var number = index;

            var card = Card(entry, number, choose, toggleDetails);

            Grid.SetRow(card, line);
            target.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            target.Children.Add(card);
            line++;

            if (details is null || toggleDetails is null) continue;

            var view = new DetailsView { Heading = PanelStrings.DetailsHeading };
            view.SetSections(details(entry));

            if (!view.CanExpand) continue;

            // Шеврон рождается внутри DetailsView — в карточку его ПЕРЕНОСИМ: у карточки один
            // шеврон, и он переключает ровно этот разворот.
            if (view.Chevron.Parent is Panel owner) owner.Children.Remove(view.Chevron);
            if (card.Child is Grid body) body.Children.Add(view.Chevron);
            Grid.SetColumn(view.Chevron, 0);
            Grid.SetRow(view.Chevron, 0);
            view.Chevron.VerticalAlignment = VerticalAlignment.Top;

            if (index != expanded)
            {
                view.Toggled += (_, _) => toggleDetails(number);
                continue;
            }

            // РАСКРЫВАЕМ ДО ПОДПИСКИ: программное раскрытие — не действие человека.
            view.Expand();

            Grid.SetRow(view, line);
            target.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            target.Children.Add(view);
            line++;

            view.Toggled += (_, _) => toggleDetails(number);
        }

        Select(target, selected);

        if (focusedBefore && selected >= 0) FocusRow(target, selected);
    }

    /// <summary>Одна карточка копии: шеврон, дата с составом слева, размер и файлы справа.</summary>
    private static Border Card(
        BackupEntry entry,
        int number,
        Action<int> choose,
        Action<int>? toggleDetails)
    {
        var body = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 8,
        };

        var left = new StackPanel { Spacing = 2 };

        var when = new TextBlock
        {
            Text = Moment(entry),
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
        };

        SetFont(when, PanelTokens.BodySizeKey);

        left.Children.Add(when);

        var inside = Inside(entry);
        if (inside.Length > 0)
        {
            var meta = new TextBlock
            {
                Text = inside,
                TextWrapping = TextWrapping.Wrap,
            };

            SetFont(meta, PanelTokens.LabelSizeKey);
            SetInk(meta, PanelTokens.MutedKey);
            left.Children.Add(meta);
        }

        var features = Features(entry);
        if (features.Length > 0)
        {
            var note = new TextBlock
            {
                Text = features,
                TextWrapping = TextWrapping.Wrap,
            };

            SetFont(note, PanelTokens.LabelSizeKey);

            PanelLook.Tone(note, FeatureTone(entry));
            left.Children.Add(note);
        }

        Grid.SetColumn(left, 1);
        body.Children.Add(left);

        var right = new StackPanel
        {
            Spacing = 2,
            HorizontalAlignment = HorizontalAlignment.Right,
        };

        var size = Size(entry);
        if (size.Length > 0)
        {
            var sizeText = new TextBlock
            {
                Text = size,
                HorizontalAlignment = HorizontalAlignment.Right,
            };

            SetFont(sizeText, PanelTokens.LabelSizeKey);
            SetInk(sizeText, PanelTokens.MutedKey);
            right.Children.Add(sizeText);
        }

        var files = Files(entry);
        if (files.Length > 0)
        {
            var filesText = new TextBlock
            {
                Text = files,
                HorizontalAlignment = HorizontalAlignment.Right,
            };

            SetFont(filesText, PanelTokens.LabelSizeKey);
            SetInk(filesText, PanelTokens.MutedKey);
            right.Children.Add(filesText);
        }

        Grid.SetColumn(right, 2);
        body.Children.Add(right);

        var card = new Border
        {
            Child = body,
            Classes = { RowClass, CardClass },
            Cursor = new Cursor(PointerCursor),
            Focusable = true,
            Margin = new Thickness(0, 0, 0, 8),
        };

        card.PointerPressed += (_, _) =>
        {
            card.Focus();
            choose(number);

            // DEF-229: щелчок по всей карточке раскрывает её факты — тем же механизмом, что
            // в главном окне. Шеврон — кнопка и забирает нажатие себе.
            toggleDetails?.Invoke(number);
        };

        card.KeyDown += (_, e) =>
        {
            var next = e.Key switch
            {
                Key.Down => number + 1,
                Key.Up => number - 1,
                Key.Home => 0,
                Key.End => int.MaxValue,
                _ => -1,
            };

            if (next < 0) return;

            choose(next);
            if (card.Parent is Grid grid) FocusRow(grid, next);
            e.Handled = true;
        };

        return card;
    }
    /// <summary>Кегль из токена вида: 12/14 — роли, а не числа в этом файле.</summary>
    private static void SetFont(TextBlock text, string key)
    {
        if (Application.Current?.TryFindResource(key, Application.Current.ActualThemeVariant, out var value) == true
            && value is double size)
        {
            text.FontSize = size;
        }
    }

    /// <summary>Чернила из роли вида (тихий текст, пометки) — тем же способом.</summary>
    private static void SetInk(TextBlock text, string key)
    {
        if (Application.Current?.TryFindResource(key, Application.Current.ActualThemeVariant, out var value) == true
            && value is IBrush brush)
        {
            text.Foreground = brush;
        }
    }

    /// <summary>
    /// ПОСТАВИТЬ ФОКУС НА КАРТОЧКУ — тем же способом, каким его получают С КЛАВИАТУРЫ
    /// (<see cref="NavigationMethod.Directional"/>): каркас помечает такой фокус видимым.
    /// </summary>
    public static void FocusRow(Grid target, int index)
    {
        ArgumentNullException.ThrowIfNull(target);

        var rows = Rows(target);

        if (rows.Count == 0) return;

        rows[index >= 0 && index < rows.Count ? index : 0].Focus(NavigationMethod.Directional);
    }

    /// <summary>Карточки списка — в порядке отрисовки. Нужны окну и проверкам.</summary>
    public static IReadOnlyList<Border> Rows(Grid target)
    {
        ArgumentNullException.ThrowIfNull(target);

        return target.Children
            .OfType<Border>()
            .Where(border => border.Classes.Contains(RowClass))
            .ToList();
    }

    /// <summary>Показать, какая карточка выбрана: класс, а цвет рамки даёт тема.</summary>
    public static void Select(Grid target, int index)
    {
        ArgumentNullException.ThrowIfNull(target);

        var rows = Rows(target);

        for (var number = 0; number < rows.Count; number++)
        {
            if (number == index) rows[number].Classes.Add(SelectedClass);
            else rows[number].Classes.Remove(SelectedClass);
        }
    }
}
