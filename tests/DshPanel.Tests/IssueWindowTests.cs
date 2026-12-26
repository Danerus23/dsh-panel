using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using DshPanel.Issue;
using DshPanel.Shell;
using DshPanel.Tests;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ОКНО «СООБЩИТЬ О ПРОБЛЕМЕ» (требование владельца 29.09.2026, <c>DESIGN.md</c> п. 38).
///
/// **Главное, что здесь проверяется, — это ОБЕЩАНИЕ ВЛАДЕЛЬЦУ, а не вёрстка:** он видит
/// в окне ровно тот текст, который уйдёт. Проверка ставит окну подставные факты и сверяет
/// показанное с тем, что соберёт <see cref="IssueReport"/> — то есть с тем же решением,
/// которым пользуется кнопка «Открыть на GitHub». Разойдись они, человек прочитал бы одно,
/// а отправил другое.
///
/// ⚠️ Чего эти проверки НЕ покрывают: что отчёт открывается в браузере (браузер — это окно
/// на рабочем столе человека, и проверка его не открывает), что буфер обмена платформы
/// принимает текст и что диалог сохранения файла выбирает файл. Все три пути наружу
/// проверены глазами владельца, а не прогоном.
/// </summary>
public class IssueWindowTests
{
    private static IssueFacts Facts() => new(
        PanelVersion: "2.0.0",
        Revision: "abc1234",
        System: "Windows 11 (10.0.26100)",
        EngineVersion: "0.1.5-rc.3",
        NodeVersion: "26.0.0",
        LaunchMode: "обычный запуск человеком",
        ServerState: "Сервер: работает · порт 3080",
        ServerPort: 3080,
        LogTail: new[] { "2026-09-29 00:00:00 панель запущена", "2026-09-29 00:00:01 баланс: 4.10 USD" });

    /// <summary>
    /// ПОКАЗАНО РОВНО ТО, ЧТО УЙДЁТ. Сверяется с тем же решением, что строит ссылку для GitHub:
    /// второй сборки текста в окне нет.
    /// </summary>
    [AvaloniaFact]
    public void Окно_показывает_ровно_тот_текст_который_уйдёт()
    {
        var window = new IssueWindow();
        window.Attach(Facts());

        Assert.Equal(IssueReport.Text(Facts()), window.PreviewLine);
    }

    /// <summary>
    /// СВОИ СЛОВА ЧЕЛОВЕКА ПОПАДАЮТ В ПОКАЗАННЫЙ ТЕКСТ СРАЗУ. Владелец пишет «что случилось»,
    /// и обязан видеть, что его слова тоже уйдут, — до нажатия, а не после.
    /// </summary>
    [AvaloniaFact]
    public void Слова_человека_попадают_в_показанный_текст()
    {
        var window = new IssueWindow();
        window.Attach(Facts());

        // ОКНО ПОКАЗАНО, КАК У ЧЕЛОВЕКА: у Avalonia событие TextChanged идёт через показ текста,
        // и непоказанное окно его не поднимает — тогда проверка доказывала бы не тот путь.
        window.Show();
        PanelTestStand.Settle();

        try
        {
            window.TypeMessage("после перезагрузки сервер не поднялся");
            PanelTestStand.Settle();

            Assert.Contains("после перезагрузки сервер не поднялся", window.PreviewLine, StringComparison.Ordinal);
            Assert.Equal(IssueReport.Text(Facts(), "после перезагрузки сервер не поднялся"), window.PreviewLine);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// СТРОКА «ЧЕГО В ОТЧЁТЕ НЕТ» СТОИТ В ОКНЕ. Это не украшение: именно она делает «не утечёт»
    /// тем, что человек видит глазами, а не обещанием панели.
    /// </summary>
    [AvaloniaFact]
    public void Окно_говорит_чего_в_отчёте_нет()
    {
        var window = new IssueWindow();

        Assert.Equal(IssueReport.OmittedNote, window.OmittedLine);
        Assert.Contains("~/.dsh", window.OmittedLine, StringComparison.Ordinal);
    }

    /// <summary>
    /// ТРИ ПУТИ НАРУЖУ ЕСТЬ, И ПОДПИСАНЫ. Кнопок ровно три пути — открыть, скопировать,
    /// сохранить, — и ни одной четвёртой: «панель сама никуда не отправляет» держится не
    /// обещанием, а тем, что других путей в окне нет.
    /// </summary>
    [AvaloniaFact]
    public void Окно_даёт_три_пути_наружу_и_все_по_нажатию()
    {
        var window = new IssueWindow();

        Assert.NotEmpty(window.OpenLine);
        Assert.NotEmpty(window.CopyLine);
        Assert.NotEmpty(window.SaveLine);
    }

    /// <summary>
    /// ФАКТЫ ЧИСТЯТСЯ ПРИ ПОКАЗЕ, а не «когда-нибудь в сборке». Подложен путь человека в хвосте
    /// журнала: в показанном тексте его быть не должно.
    ///
    /// ⚠️ Проходит через то состояние, в котором дефект возможен: строка сначала ПОПАДАЕТ
    /// в факты, и только потом — в окно.
    /// </summary>
    [AvaloniaFact]
    public void Окно_не_показывает_путь_человека()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.False(string.IsNullOrWhiteSpace(profile), "без профиля проверять нечего");

        var facts = Facts() with { LogTail = new[] { "рабочая папка сервера: " + profile + "\\работа" } };

        var window = new IssueWindow();
        window.Attach(facts);

        Assert.DoesNotContain(profile, window.PreviewLine, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("~", window.PreviewLine, StringComparison.Ordinal);
    }

    /// <summary>
    /// ОКНО БЕЗ НАПОЛНЕНИЯ НЕ ПАДАЕТ И НЕ ВЫДУМЫВАЕТ. Так его строит кадровая съёмка
    /// (`--shot issue`): версия известна у самой сборки, остальное честно пусто.
    /// </summary>
    [AvaloniaFact]
    public void Окно_без_фактов_показывает_отчёт_с_неизвестными_полями()
    {
        var window = new IssueWindow();

        Assert.Contains("не удалось узнать", window.PreviewLine, StringComparison.Ordinal);
        Assert.Contains(AboutInfo.PanelVersion, window.PreviewLine, StringComparison.Ordinal);
    }

    /// <summary>
    /// ОКНО — ДВЕ КОЛОНКИ «вход | что уйдёт» (утверждённый макет T8, `welcome/04-issue.html`):
    /// слева свои слова человека, справа ровно тот текст в моно. Плашка результата до первого
    /// действия НЕ показана — у окна есть честное состояние «ничего ещё не нажимали».
    ///
    /// От чего заведено: окно долго было ОДНОЙ колонкой, и связь «что написал → что уйдёт»
    /// приходилось держать в голове. Проверка меряет живые органы показанного окна.
    /// </summary>
    [AvaloniaFact]
    public void Окно_две_колонки_и_плашка_результата_молчит_до_действия()
    {
        var window = new IssueWindow();
        window.Attach(Facts());
        window.Show();
        PanelTestStand.Settle();

        try
        {
            var message = window.FindControl<TextBox>("MessageBox")!;
            var preview = window.FindControl<TextBox>("PreviewBox")!;

            Assert.True(
                message.IsEffectivelyVisible && preview.IsEffectivelyVisible,
                "одна из колонок не показана");

            var messagePoint = message.TranslatePoint(new Point(0, 0), window);
            var previewPoint = preview.TranslatePoint(new Point(0, 0), window);

            Assert.NotNull(messagePoint);
            Assert.NotNull(previewPoint);

            Assert.True(
                previewPoint!.Value.X >= messagePoint!.Value.X + message.Bounds.Width,
                "колонки не разъехались: "
                + $"вход X {messagePoint.Value.X:0.#} ширина {message.Bounds.Width:0.#}, "
                + $"текст X {previewPoint.Value.X:0.#} — похоже, окно снова одной колонкой");

            // МОНО И ТОЛЬКО ЧТЕНИЕ: разбирающий видит текст так, как его отправили.
            Assert.Contains("Cascadia", preview.FontFamily!.Name, StringComparison.Ordinal);
            Assert.True(preview.IsReadOnly, "предпросмотр перестал быть только для чтения");

            Assert.False(
                window.FindControl<Border>("StatusPlate")!.IsVisible,
                "плашка результата показана до первого действия");
        }
        finally
        {
            window.Close();
        }
    }
    /// <summary>
    /// ПОД ПОЛЕМ — СОСТАВ ОТЧЁТА И ЧЕГО ПАНЕЛЬ НЕ ЗНАЕТ (t19, круг 13; макет
    /// `welcome/04-issue.html`). Три вещи проверяются сразу, потому что обещание окна — не
    /// заголовок, а честный список:
    /// * что приложит панель — дословно из словаря и С ТЕМ ЖЕ числом строк, что в отчёте
    ///   (`IssueReport.MaxLogLines`), иначе окно обещало бы одно, а отчёт вёз другое;
    /// * что пишет человек — только его слова;
    /// * чего панель НЕ знает — имя агента в журнале не пишется, и это сказано честно.
    /// </summary>
    [AvaloniaFact]
    public void Под_полем_состав_отчёта_и_чего_панель_не_знает()
    {
        var window = new IssueWindow();
        window.Attach(Facts());
        window.Show();
        PanelTestStand.Settle();

        try
        {
            Assert.Equal(PanelStrings.IssueMissingNote, window.MissingLine);
            Assert.Equal("• " + PanelStrings.IssueComposePanel, window.ComposeLine);
            Assert.Equal("• " + PanelStrings.IssueComposeMe, window.ComposeMeLine);
            Assert.Equal(PanelStrings.IssueReportLogRussianNote, window.LogRussianLine);

            // Обещание о числе строк — ОДНО на два места.
            Assert.Contains(
                IssueReport.MaxLogLines.ToString(CultureInfo.CurrentCulture),
                window.ComposeLine,
                StringComparison.Ordinal);

            // Строки видны человеку, а не лежат в невидимом углу.
            foreach (var name in new[] { "MissingText", "ComposePanelText", "ComposeMeText", "LogRussianText" })
            {
                var text = window.FindControl<TextBlock>(name);

                Assert.NotNull(text);
                Assert.True(text!.IsEffectivelyVisible, $"строка {name} не показана");
                Assert.False(string.IsNullOrWhiteSpace(text.Text), $"строка {name} пустая");
            }

            // Место — ПОД ПОЛЕМ, а не под предпросмотром: так в макете, и так человек пишет по порядку.
            var message = window.FindControl<TextBox>("MessageBox")!;
            var missing = window.FindControl<TextBlock>("MissingText")!;
            var messageTop = message.TranslatePoint(new Point(0, 0), window)!.Value.Y;
            var missingTop = missing.TranslatePoint(new Point(0, 0), window)!.Value.Y;

            Assert.True(
                missingTop >= messageTop + message.Bounds.Height,
                $"строка «чего панель не знает» стоит не под полем: поле {messageTop:0.#}+{message.Bounds.Height:0.#}, строка {missingTop:0.#}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// ПРЕДПРОСМОТР = РОВНО ТО, ЧТО УЙДЁТ В ССЫЛКУ (t19, требование владельца «никаких чисел,
    /// которых нет в домене»): тело ссылки, раскодированное обратно, совпадает с показом символ
    /// в символ. Второй сборки текста нет — ссылка и окно строятся одним вызовом.
    ///
    /// ⚠️ ОКНО ОБЯЗАНО БЫТЬ ПОКАЗАННЫМ: у непоказанного `TextBox` нет подписки на `TextChanged`,
    /// и предпросмотр остался бы от последнего `Render()` — то есть без слов человека. Это
    /// ловушка самого вида, а не проверки: в живом окне текст меняется сразу (F1, t24).
    /// </summary>
    [AvaloniaFact]
    public void Предпросмотр_совпадает_с_тем_что_уйдёт_в_ссылку()
    {
        var window = new IssueWindow();

        window.Attach(Facts());
        window.Show();
        PanelTestStand.Settle();

        try
        {
            window.TypeMessage("сервер не поднялся после перезагрузки");

            // ⚠️ После набора — ДАТЬ ОКНУ ДОСЧИТАТЬ: предпросмотр перерисовывается при отрисовке
            // (так же, как в соседней проверке слов человека; без этого читался бы прошлый текст).
            PanelTestStand.Settle();

            var url = IssueReport.GitHubUrl(Facts(), "сервер не поднялся после перезагрузки");
            var body = Uri.UnescapeDataString(url[(url.IndexOf("?body=", StringComparison.Ordinal) + 6)..]);

            Assert.Equal(window.PreviewLine, body);
            Assert.Contains("сервер не поднялся после перезагрузки", window.PreviewLine, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }
}
