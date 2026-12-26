using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using DshPanel.Shell;
using DshPanel.Tray;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ЗАЛИВКА ПОЛОСЫ ХОДА ОПЕРАЦИИ — ОТДЕЛЬНАЯ РОЛЬ, А НЕ ГЛАВНОЕ ДЕЙСТВИЕ (приёмка B11).
///
/// От какого случая. В тёмной теме полоса снятия копии была залита <c>PanelPrimaryBrush</c>
/// (#2e5bff) на дорожке <c>PanelSurface3Brush</c> (#243040), и это давало <b>2,58:1</b> — ниже
/// порога 3:1 для графики (WCAG 2.2 SC 1.4.11). Решение дизайн-лида: у полосы своя роль —
/// светлая #2457f5, тёмная #4a72ff; светлая осталась как была (4,62:1), дорожка не меняется.
///
/// Проверки ЧИСЛЕННЫЕ: значение роли сверяется по номеру цвета, контраст считается по формуле
/// WCAG (<see cref="TrayPalette.Contrast"/>) по значениям ролей в обеих темах, а не «на глаз».
/// </summary>
[Collection(PanelLookCollection.Name)]
public class ProgressFillTests
{
    /// <summary>Порог WCAG 2.2 SC 1.4.11 для нетекстовых элементов: 3:1.</summary>
    private const double NonTextContrastFloor = 3.0;

    private static Application App => Application.Current!;

    /// <summary>Кисть роли в этой теме или падение: «нет кисти» — это и есть дефект.</summary>
    private static ISolidColorBrush Brush(string key, ThemeVariant variant)
    {
        Assert.True(
            App.TryFindResource(key, variant, out var value) && value is ISolidColorBrush brush,
            $"тема {variant} не отдала кисть «{key}» — полоса осталась бы без цвета");

        return (ISolidColorBrush)value!;
    }

    /// <summary>
    /// РОЛЬ СУЩЕСТВУЕТ, И ЕЁ ЗНАЧЕНИЯ — РЕШЕНИЕ ДИЗАЙН-ЛИДА: светлая #2457f5, тёмная #4a72ff.
    /// Тёмное значение намеренно НЕ равно <c>Primary</c> (#2e5bff): именно оно давало 2,58:1.
    /// </summary>
    [AvaloniaFact]
    public void Роль_заливки_полосы_есть_в_обеих_темах_с_решением_дизайн_лида()
    {
        Assert.Equal(0x2457F5u, Rgb(Brush(PanelTokens.ProgressFillKey, ThemeVariant.Light).Color));
        Assert.Equal(0x4A72FFu, Rgb(Brush(PanelTokens.ProgressFillKey, ThemeVariant.Dark).Color));
    }

    /// <summary>
    /// ЗАЛИВКА ЧИТАЕТСЯ НА СВОЕЙ ДОРОЖКЕ В ОБЕИХ ТЕМАХ: контраст пары «заливка / Surface3»
    /// не ниже 3:1. Считается по значениям ролей, поэтому подмена заливки на <c>Primary</c>
    /// снова уронит проверку в тёмной теме (2,58:1), а не останется незамеченной.
    /// </summary>
    [AvaloniaFact]
    public void Заливка_полосы_читается_на_дорожке_в_обеих_темах()
    {
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var fill = Brush(PanelTokens.ProgressFillKey, variant).Color;
            var track = Brush(PanelTokens.Surface3Key, variant).Color;

            // Контраст имеет смысл только у непрозрачных цветов: полупрозрачная заливка
            // смешалась бы с дорожкой, и число перестало бы быть контрастом ролей.
            Assert.Equal((byte)255, fill.A);
            Assert.Equal((byte)255, track.A);

            var contrast = TrayPalette.Contrast(Rgb(fill), Rgb(track));

            Assert.True(
                contrast >= NonTextContrastFloor,
                $"{variant}: заливка #{Rgb(fill):X6} на дорожке #{Rgb(track):X6} даёт " +
                $"{contrast:0.00}:1 — ниже {NonTextContrastFloor:0.0}:1 для графики (WCAG 1.4.11)");
        }
    }

    private static uint Rgb(Color color) =>
        ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
}
