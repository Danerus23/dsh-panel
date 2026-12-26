using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace DshPanel.Shell;

/// <summary>
/// ТОКЕНЫ ВИДА, УТВЕРЖДЁННЫЕ ВЛАДЕЛЬЦЕМ (стиль A, `_team\redesign\main\tokens.css`).
///
/// **Зачем отдельный файл.** Вид панели 2.0 переехал на один набор значений: роли цвета, четыре
/// кегля, шаг 4/8, меры контролов и одна тень. Пока эти числа были разбросаны по разметке и по
/// палитре значка, «одинаковое» в двух окнах расходилось на первой правке. Здесь у каждого значения
/// ОДНО имя, и окна берут его, а не своё число.
///
/// **Две темы равны.** Светлая — по умолчанию, тёмная — второй набор ТЕХ ЖЕ ролей: ни одного
/// значения «только для тёмной» здесь нет. Роли цвета объявлены парами «текст и точка» отдельно
/// (точка — графика, ей хватает 3:1; тексту нужно 4,5:1), и это не прихоть: тем же приёмом уже
/// живёт палитра значка (`TrayPalette`).
///
/// **Чего здесь нет.** Ни одного «подобранного на глаз» оттенка: все числа — из утверждённого
/// `tokens.css`, а он заморожен словом владельца 22.11.2026. Новое значение — новый круг
/// согласования, а не правка в этом файле.
/// </summary>
public static class PanelTokens
{
    // ---- роли цвета (кисти; значения — в Palette ниже, по теме) --------------------------------
    public const string BgKey = "PanelBgBrush";
    public const string SurfaceKey = "PanelSurfaceBrush";
    public const string Surface2Key = "PanelSurface2Brush";
    public const string Surface3Key = "PanelSurface3Brush";
    public const string TextKey = "PanelTextBrush";
    public const string MutedKey = "PanelMutedBrush";
    public const string LineKey = "PanelLineBrush";
    public const string LineStrongKey = "PanelLineStrongBrush";
    public const string PrimaryKey = "PanelPrimaryBrush";
    public const string PrimaryHoverKey = "PanelPrimaryHoverBrush";
    public const string PrimaryInkKey = "PanelPrimaryInkBrush";
    public const string LinkKey = "PanelLinkBrush";
    public const string OkKey = "PanelOkBrush";
    public const string OkDotKey = "PanelOkDotBrush";
    /// <summary>
    /// ЗАЛИВКА ХОДА ОПЕРАЦИИ (полоса прогресса): светлая #2457f5, тёмная #4a72ff.
    /// Отдельная роль, а не <c>Primary</c>: на дорожке <c>Surface3</c> прежняя заливка в тёмной
    /// теме давала 2,58:1 (ниже 3:1 для графики — WCAG 1.4.11), эта даёт 3,27:1.
    /// </summary>
    public const string ProgressFillKey = "PanelProgressFillBrush";

    /// <summary>Подложка плашки «хорошо» (утверждено в tokens.css: #f1faf5 / #10301f).</summary>
    public const string OkBgKey = "PanelOkBgBrush";

    /// <summary>Подложка плашки «внимание» (#fdf6ec / #33240c).</summary>
    public const string WarnBgKey = "PanelWarnBgBrush";

    /// <summary>Подложка плашки «плохо» (#fdf2f1 / #3a1512).</summary>
    public const string BadBgKey = "PanelBadBgBrush";

    /// <summary>
    /// ТЕКСТ НА КРАСНОЙ ЗАЛИВКЕ опасного действия (`--danger-ink`: #ffffff / #14110f).
    /// В тёмной теме белый на красном давал 2,19:1 — ниже пола; чернила берутся из токена (T9b).
    /// </summary>
    public const string DangerInkKey = "PanelDangerInkBrush";

    public const string WarnKey = "PanelWarnBrush";
    public const string WarnDotKey = "PanelWarnDotBrush";
    public const string BadKey = "PanelBadBrush";
    public const string BadDotKey = "PanelBadDotBrush";
    public const string NeutralDotKey = "PanelNeutralDotBrush";
    public const string OverlayKey = "PanelOverlayBrush";

    // ---- шрифт ---------------------------------------------------------------------------------
    public const string FontKey = "PanelFontFamily";
    public const string DisplayFontKey = "PanelDisplayFontFamily";
    public const string MonoFontKey = "PanelMonoFontFamily";

    // ---- кегли: четыре на экран ----------------------------------------------------------------
    public const string LabelSizeKey = "PanelLabelSize";
    public const string HintSizeKey = "PanelHintSize";
    public const string BodySizeKey = "PanelBodySize";
    public const string ValueSizeKey = "PanelValueSize";
    public const string VerdictSizeKey = "PanelVerdictSize";

    // ---- меры ----------------------------------------------------------------------------------
    public const string ControlHeightKey = "PanelControlHeight";
    public const string ControlLargeHeightKey = "PanelControlLargeHeight";
    public const string IconSizeKey = "PanelIconSize";
    public const string DotSizeKey = "PanelDotSize";
    public const string DotLargeSizeKey = "PanelDotLargeSize";
    public const string RadiusSmallKey = "PanelRadiusSmall";
    public const string RadiusMediumKey = "PanelRadiusMedium";
    public const string RadiusLargeKey = "PanelRadiusLarge";
    public const string CardPaddingKey = "PanelCardPadding";
    public const string BarHeightKey = "PanelDayBarHeight";

    /// <summary>
    /// Объявить токены виду: кисти по темам, кегли, меры и шрифты. Зовётся один раз при
    /// инициализации приложения (из <see cref="PanelLook.Install"/>) — то есть и в живом запуске,
    /// и в проверках без экрана: окно, собранное в проверке, обязано видеть тот же вид.
    /// </summary>
    public static void Install(Application application)
    {
        ArgumentNullException.ThrowIfNull(application);

        var dictionary = new ResourceDictionary
        {
            [FontKey] = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"),
            [DisplayFontKey] = new FontFamily("Segoe UI Variable Display, Segoe UI"),
            [MonoFontKey] = new FontFamily("Cascadia Mono, Consolas"),

            [LabelSizeKey] = 12d,
            [HintSizeKey] = 12d,
            [BodySizeKey] = 14d,
            [ValueSizeKey] = 20d,
            [VerdictSizeKey] = 24d,

            [ControlHeightKey] = 30d,
            [ControlLargeHeightKey] = 34d,
            [IconSizeKey] = 16d,
            [DotSizeKey] = 8d,
            [DotLargeSizeKey] = 10d,
            [RadiusSmallKey] = new CornerRadius(4),
            [RadiusMediumKey] = new CornerRadius(6),
            [RadiusLargeKey] = new CornerRadius(8),
            [CardPaddingKey] = new Thickness(12),
            [BarHeightKey] = 20d,
        };

        dictionary.ThemeDictionaries[ThemeVariant.Light] = Palette(dark: false);
        dictionary.ThemeDictionaries[ThemeVariant.Dark] = Palette(dark: true);

        application.Resources.MergedDictionaries.Add(dictionary);
    }

    /// <summary>
    /// Один набор ролей одной темы. Порядок и имена совпадают с `tokens.css`: светлая тема — база,
    /// тёмная — те же роли другими значениями.
    /// </summary>
    private static ResourceDictionary Palette(bool dark)
    {
        var colours = dark ? Dark : Light;

        return new ResourceDictionary
        {
            [BgKey] = Brush(colours.Bg),
            [SurfaceKey] = Brush(colours.Surface),
            [Surface2Key] = Brush(colours.Surface2),
            [Surface3Key] = Brush(colours.Surface3),
            [TextKey] = Brush(colours.Text),
            [MutedKey] = Brush(colours.Muted),
            [LineKey] = Brush(colours.Line),
            [LineStrongKey] = Brush(colours.LineStrong),
            [PrimaryKey] = Brush(colours.Primary),
            [PrimaryHoverKey] = Brush(colours.PrimaryHover),
            [PrimaryInkKey] = Brush(0xFFFFFF),
            [LinkKey] = Brush(colours.Link),
            [ProgressFillKey] = Brush(dark ? 0x4A72FFu : 0x2457F5u),
            [OkKey] = Brush(colours.Ok),
            [OkDotKey] = Brush(colours.OkDot),
            [WarnKey] = Brush(colours.Warn),
            [WarnDotKey] = Brush(colours.WarnDot),
            [BadKey] = Brush(colours.Bad),
            [BadDotKey] = Brush(colours.BadDot),
            [NeutralDotKey] = Brush(colours.NeutralDot),

            // ПОДЛОЖКИ ПЛАШЕК — те же числа, что в утверждённом tokens.css (светлая / тёмная),
            // контрасты 5,99–8,07 к своему тону. Заведены, когда плашка понадобилась впервые.
            [OkBgKey] = Brush(dark ? 0x10301Fu : 0xF1FAF5u),
            [WarnBgKey] = Brush(dark ? 0x33240Cu : 0xFDF6ECu),
            [BadBgKey] = Brush(dark ? 0x3A1512u : 0xFDF2F1u),
            [DangerInkKey] = Brush(dark ? 0x14110Fu : 0xFFFFFFu),
            [OverlayKey] = new SolidColorBrush(Color.FromUInt32(dark ? 0x8C000000u : 0x520F172Au)),
        };
    }

    /// <summary>Числа одной темы: ровно те, что утверждены в `tokens.css`.</summary>
    private readonly record struct Values(
        uint Bg, uint Surface, uint Surface2, uint Surface3, uint Text, uint Muted,
        uint Line, uint LineStrong, uint Primary, uint PrimaryHover, uint Link,
        uint Ok, uint OkDot, uint Warn, uint WarnDot, uint Bad, uint BadDot, uint NeutralDot);

    private static readonly Values Light = new(
        Bg: 0xF5F7FB, Surface: 0xFFFFFF, Surface2: 0xEEF2F7, Surface3: 0xE4EAF3,
        Text: 0x0F172A, Muted: 0x55657D, Line: 0xE2E8F0, LineStrong: 0xCBD5E1,
        Primary: 0x2457F5, PrimaryHover: 0x1D46CE, Link: 0x1D46CE,
        Ok: 0x0F6B45, OkDot: 0x12A05C, Warn: 0x8A4B00, WarnDot: 0xD97706,
        Bad: 0xB42318, BadDot: 0xDC2B1E, NeutralDot: 0x7A8AA0);

    private static readonly Values Dark = new(
        Bg: 0x0F141C, Surface: 0x161C26, Surface2: 0x1B2230, Surface3: 0x243040,
        Text: 0xE9EDF4, Muted: 0x9DAABF, Line: 0x28323F, LineStrong: 0x3A4757,
        Primary: 0x2E5BFF, PrimaryHover: 0x4A72FF, Link: 0x9DB4FF,
        Ok: 0x5BD69B, OkDot: 0x3DD68C, Warn: 0xF0B357, WarnDot: 0xF5A524,
        Bad: 0xFF9086, BadDot: 0xF97066, NeutralDot: 0x8494A8);

    /// <summary>Непрозрачная кисть по числу <c>RRGGBB</c> — им записаны утверждённые значения.</summary>
    private static SolidColorBrush Brush(uint rgb) => new(Color.FromUInt32(0xFF000000u | rgb));
}
