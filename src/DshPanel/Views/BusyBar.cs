using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using DshPanel.Shell;

namespace DshPanel.Views;

/// <summary>
/// ПОЛОСА ХОДА ОПЕРАЦИИ (t82, макет `main-busy.html` `.bar`): дорожка `--surface-3`, бегущий
/// сегмент 35 % ширины, 1,4 с ease-in-out, цикл бесконечный.
///
/// **Зачем свой орган, а не `ProgressBar`.** Числа макета — 4 px, сегмент 35 %, 1,4 с, ровно
/// 4 → −1…3 ширины сегмента — у каркасной полосы свои, и подогнать их стилем значило бы завести
/// второй набор чисел. Здесь он один: <see cref="Thickness"/>, <see cref="SegmentShare"/>,
/// <see cref="Travel"/>.
///
/// **Почему фаза — свойство, а не часы.** Движение задаёт окно анимацией (`MainWindow`), тем же
/// способом, что у значка баланса: в безоконном прогоне анимация живёт по тактам рендера, а не
/// по `DispatcherTimer`, который в проверке стоит. Фаза 0 — сегмент целиком слева от дорожки,
/// 1 — целиком справа; в покое полоса всё равно прозрачна (`Opacity = 0` у вызывающего), поэтому
/// её место в потоке занято, а рисунка не видно.
///
/// **reduced-motion.** Окно не запускает анимацию и ставит <see cref="Phase"/> = 0,25: сегмент
/// шириной 35 % стоит у левого края — форма та же, движения нет (макет `final.css`).
/// </summary>
public sealed class BusyBar : Control
{
    /// <summary>Толщина полосы — 4 px макета (`.bar { height: 4px }`).</summary>
    public const double Thickness = 4;

    /// <summary>Ширина бегущего сегмента — 35 % дорожки макета (`.bar > i { width: 35% }`).</summary>
    public const double SegmentShare = 0.35;

    /// <summary>Сколько ширин сегмента проезжает сегмент за один цикл: −1 → 3 (макет, `translateX`).</summary>
    public const double Travel = 4;

    /// <summary>Фаза движения 0…1; за её пределами сегмент уже за дорожкой.</summary>
    public static readonly StyledProperty<double> PhaseProperty =
        AvaloniaProperty.Register<BusyBar, double>(nameof(Phase));

    public BusyBar()
    {
        Height = Thickness;
        MinHeight = Thickness;
        IsHitTestVisible = false;
        Focusable = false;

        // ТЕМА МЕНЯЕТСЯ — ПЕРЕРИСОВАТЬ: кисти берутся у приложения в момент рисования, а
        // собственного стиля с DynamicResource у рисующего органа нет.
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    static BusyBar()
    {
        AffectsRender<BusyBar>(PhaseProperty);
    }

    /// <summary>Положение сегмента в цикле: 0 — слева за дорожкой, 1 — справа за дорожкой.</summary>
    public double Phase
    {
        get => GetValue(PhaseProperty);
        set => SetValue(PhaseProperty, value);
    }

    /// <summary>Рисование: дорожка и сегмент, оба со скруглением в половину высоты (радиус 2).</summary>
    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;

        if (width <= 0 || height <= 0) return;

        var radius = height / 2;
        var track = Token<IBrush>(PanelTokens.Surface3Key, Brushes.Gray);
        var fill = Token<IBrush>(PanelTokens.ProgressFillKey, Brushes.DodgerBlue);

        context.DrawRectangle(track, null, new Rect(0, 0, width, height), radius, radius);

        var segment = width * SegmentShare;
        var left = segment * ((Travel * Phase) - 1);

        // ХВОСТ СЕГМЕНТА ЗА ДОРОЖКОЙ НЕ РИСУЕТСЯ: без обрезки он торчал бы слева/справа плитки
        // в первом и последнем кадре цикла.
        using (context.PushClip(new Rect(0, 0, width, height)))
        {
            context.DrawRectangle(fill, null, new Rect(left, 0, segment, height), radius, radius);
        }
    }

    /// <summary>Кисть роли из токенов вида; ресурса нет — нейтральный цвет (кадр не пустой).</summary>
    private T Token<T>(string key, T fallback)
    {
        var application = Application.Current;

        return application is not null
            && application.TryFindResource(key, application.ActualThemeVariant, out var value)
            && value is T typed
                ? typed
                : fallback;
    }
}
