using System;
using System.Linq;
using DshPanel.Server;
using SkiaSharp;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// КАДР СВЕРХ ПРАВИЛА ОТПРАВКИ (DEF-190): <see cref="PhoneAttachment.FitForSend"/> обязан
/// уложить его в предел (JPEG-лестница сторон/качеств), а если не уложилось ничто — вернуть
/// <c>null</c>, то есть НЕ отдать кадр больше предела.
///
/// **Зачем.** Прежде ужимание проверялось только на мелких кадрах: ни один тест не давал кадр
/// больше правила серии (3 МиБ), и лестница JPEG не работала ни разу. Здесь синтетический
/// ШУМНОЙ кадр (ровная заливка сжалась бы в сотни байт и ничего не доказала бы) сверх правила:
/// 2000×1500 q100 — заведомо больше 3 МиБ.
///
/// Мутации, обязанные упасть: «отдавать первый же результат, не сверяя с пределом» (кадр больше
/// предела) и «вместо null отдать исходный кадр» (кадр больше предела под видом ответа).
/// </summary>
public class PhoneAttachmentTests
{
    private const int SeriesLimit = PhoneTaskBody.SeriesImageBytes;

    // Один большой шумный кадр на файл: генерация 3 млн пикселей не повторяется в каждом тесте.
    private static readonly Lazy<byte[]> BigFrame = new(() => NoisyJpeg(2000, 1500, 100));

    /// <summary>
    /// Настоящий шумный JPEG, сделанный здесь же (SkiaSharp транзитивно из Avalonia.Skia; нового
    /// пакета не заводим). Шум обязателен: ровная заливка сжимается слишком хорошо.
    /// </summary>
    private static byte[] NoisyJpeg(int width, int height, int quality = 92)
    {
        using var bitmap = new SKBitmap(width, height);
        var random = new Random(11);

        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            bitmap.SetPixel(
                x, y,
                new SKColor(
                    (byte)random.Next(256),
                    (byte)random.Next(256),
                    (byte)random.Next(256)));

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, quality);

        return data.ToArray();
    }

    [Fact]
    public void Кадр_сверх_правила_серии_ужимается_и_не_отдаётся_больше_предела()
    {
        var frame = BigFrame.Value;

        Assert.True(
            frame.Length > SeriesLimit,
            $"синтетический кадр {frame.Length} Б не больше правила {SeriesLimit} — проверять нечего");

        var fitted = PhoneAttachment.FitForSend(frame, SeriesLimit);

        // ФОТО НЕ ТЕРЯЕТСЯ: лестница нашла вариант.
        Assert.NotNull(fitted);

        // НЕ ОТПРАВЛЯЕМ КАДР БОЛЬШЕ ПРЕДЕЛА: ни при каком ответе он не больше правила.
        Assert.InRange(fitted!.Length, 1, SeriesLimit);
        Assert.True(fitted.Length < frame.Length, "кадр не уменьшился — лестница JPEG не сработала");

        // Это именно JPEG-лестница, а не исходный PNG/подмена.
        Assert.Equal(new byte[] { 0xFF, 0xD8 }, fitted.Take(2).ToArray());
        using var decoded = SKBitmap.Decode(fitted);
        Assert.NotNull(decoded);
        Assert.True(
            decoded!.Width > 0 && decoded.Width <= 2000 && decoded.Height <= 1500,
            $"кадр не читается: {decoded.Width}×{decoded.Height}");
    }

    [Fact]
    public void Кадр_сверх_предела_который_не_ужимается_не_отдаётся_как_есть()
    {
        // Предел заведомо меньше ЛЮБОГО выхода лестницы для шумного кадра: не влезет ничто.
        var frame = NoisyJpeg(600, 400);
        var tiny = 1024;

        Assert.True(frame.Length > tiny);

        // null — это и есть «не отдаём кадр больше предела»; решение дальше — вызывающего.
        Assert.Null(PhoneAttachment.FitForSend(frame, tiny));
    }

    [Fact]
    public void Кадр_в_пределе_отдаётся_как_есть()
    {
        var frame = NoisyJpeg(64, 48, 80);

        // Влез — пересжимать нечего: тот же массив, а не кадр-копия.
        Assert.Same(frame, PhoneAttachment.FitForSend(frame, frame.Length));
    }

    [Fact]
    public void Лестница_сторон_и_качеств_ужимает_кадр_до_малого_предела()
    {
        // Предел меньше ПЕРВОГО шага (2048/q92 ≈ 2,6 МБ), но больше самого мелкого выхода
        // лестницы: без перебора сторон и качеств не обойтись.
        const int limit = 768 * 1024;
        var frame = BigFrame.Value;

        Assert.True(frame.Length > limit);

        var fitted = PhoneAttachment.FitForSend(frame, limit);

        Assert.NotNull(fitted);
        Assert.InRange(fitted!.Length, 1, limit);
        Assert.Equal(new byte[] { 0xFF, 0xD8 }, fitted.Take(2).ToArray());

        using var decoded = SKBitmap.Decode(fitted);
        Assert.NotNull(decoded);
        Assert.True(
            decoded!.Width <= 1600 && decoded.Height <= 1200,
            $"кадр не уменьшился стороной: {decoded.Width}×{decoded.Height}");
    }
}
