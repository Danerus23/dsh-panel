using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;

namespace DshPanel.Tests;

/// <summary>
/// ЧТЕНИЕ ТАБЛИЦ ПАНЕЛИ ПО ОРГАНАМ: строки — <c>Border</c>, ячейки — <c>TextBlock</c>.
///
/// Проба общая: ею читают и таблицу цен, и план наката (у обеих форма <c>TableGrid</c>).
/// Сетка недели пиков (t40) в неё не входит — у неё свои клетки-<c>Border</c>; её читают
/// проверки <c>PeakTableViewTests</c> напрямую.
/// </summary>
internal static class PeakTableProbe
{
    /// <summary>Строки таблицы: каждая — <c>Border</c> с разделителем снизу.</summary>
    public static IReadOnlyList<Border> Lines(Grid table) =>
        table.Children.OfType<Border>().ToList();

    /// <summary>Ячейки построчно, слева направо.</summary>
    public static IReadOnlyList<string[]> Cells(Grid table) =>
        Blocks(table).Select(line => line.Select(cell => cell.Text ?? string.Empty).ToArray()).ToList();

    /// <summary>Сами органы ячеек — когда проверке нужен класс или тон, а не только текст.</summary>
    public static IReadOnlyList<TextBlock[]> Blocks(Grid table) =>
        Lines(table)
            .Select(line => ((Grid)line.Child!).Children
                .OfType<TextBlock>()
                .OrderBy(cell => Grid.GetColumn(cell))
                .ToArray())
            .ToList();
}
