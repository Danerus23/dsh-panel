using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace DshPanel.Views;

/// <summary>
/// ЗНАЧОК МАЛЕНЬКОЙ ДВЕРИ В ПЛИТКЕ — РИСУЕТСЯ ЛИНИЯМИ, А НЕ ЗАЛИВКОЙ (t86/t87, круг 13).
///
/// **Откуда эти числа.** Макет `_team\redesign\main\app.css` (`.tiledoor svg`): поле 16×16,
/// `stroke-width: 1.75`, `currentColor`, скруглённые концы, а на экране значок показан в 14 px.
/// Отсюда три части сборки, и ни одна не «подобрана»:
/// <list type="number">
/// <item><description>геометрия — ДОСЛОВНО из макета, в единицах поля 16;</description></item>
/// <item><description><see cref="Field"/>×<see cref="Field"/> — поле макета (<c>Canvas</c>), чтобы
/// геометрия рисовалась в своих координатах, а не растягивалась по своим чернилам;</description></item>
/// <item><description><see cref="Size"/>×<see cref="Size"/> — <c>Viewbox</c>: он уменьшает ПОЛЕ
/// целиком, и обводка уменьшается вместе с ним (1,75 × 14/16), ровно как в браузере.</description></item>
/// </list>
///
/// ⚠️ **Почему не `PathIcon`.** `PathIcon` ЗАЛИВАЕТ геометрию. Залитый документ — сплошной
/// прямоугольник, залитая рамка стрелки исчезает, а отношение чернил у документа становилось 0,63:
/// кнопка читалась вертикальным прямоугольником (замер круга 13, `main/README.md`). Макет рисует
/// значки линиями, и здесь они тоже линии.
///
/// **Цвет — стилем, не кодом.** Ни одного `#RRGGBB` и ни одной кисти здесь нет: обводку красит
/// правило `Path.doorGlyph` из `App.axaml` ролями темы (<c>PanelTextBrush</c>, у недоступной двери
/// <c>PanelMutedBrush</c>), как у остальных органов панели.
/// </summary>
public static class TileDoor
{
    /// <summary>Показ значка на экране: 14 px — столько же, сколько у «Обновить баланс» (`balrefresh svg`).</summary>
    public const double Size = 14;

    /// <summary>Поле макета: <c>viewBox="0 0 16 16"</c>. В этих единицах записана геометрия.</summary>
    public const double Field = 16;

    /// <summary>Толщина линии макета (<c>stroke-width: 1.75</c>); уменьшается вместе с полем.</summary>
    public const double Weight = 1.75;

    /// <summary>
    /// Класс значка: по нему `App.axaml` ставит обводку (роль текста) и снимает её у недоступной двери.
    /// </summary>
    public const string Class = "doorGlyph";

    /// <summary>
    /// «ОТКРЫТЬ В БРАУЗЕРЕ» — стрелка из рамки, то есть «наружу» (`main-works.html`, дверь «Адреса»).
    /// Три штриха макета: открытая рамка, угол выхода, сама стрелка.
    /// </summary>
    public const string ExternalData = "M13,9 V13 H3 V3 H7 M9,3 H13 V7 M13,3 L8,8";

    /// <summary>
    /// «ОТКРЫТЬ ЖУРНАЛ» — лист с загнутым углом и тремя строками (`main-works.html`, дверь «Журнала»).
    /// Лист перерисован в круге 13 на 11×11 единиц: прежний занимал 7×12 и делал кнопку узкой.
    /// </summary>
    public const string JournalData =
        "M10.5,2.5 H2.5 V13.5 H13.5 V5.5 Z M10.5,2.5 V5.5 H13.5 M5,7 H11 M5,9.5 H11 M5,12 H9";

    /// <summary>Значок «Открыть в браузере».</summary>
    public static Control External() => Icon(ExternalData);

    /// <summary>Значок «Открыть журнал».</summary>
    public static Control Journal() => Icon(JournalData);

    /// <summary>Значок двери по геометрии макета: поле 16 в единицах, показ — 14 px.</summary>
    public static Control Icon(string data)
    {
        var line = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(data),

            // Геометрия рисуется СВОИМИ координатами (поле 16), растягивать её по границам
            // чернил нельзя: документ занял бы все 14 px вместо 9,6, как в макете.
            Stretch = Stretch.None,
            StrokeThickness = Weight,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Fill = null,
        };

        line.Classes.Add(Class);

        var field = new Canvas { Width = Field, Height = Field };
        field.Children.Add(line);

        return new Viewbox
        {
            Width = Size,
            Height = Size,
            Stretch = Stretch.Uniform,
            Child = field,
        };
    }
}
