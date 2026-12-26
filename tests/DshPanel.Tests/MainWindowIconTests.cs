using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ЗНАЧКИ НА КНОПКАХ ГЛАВНОГО ОКНА — запрос владельца 28.09.2026: *«Можно ли на кнопках основного
/// окна как то приукрасить? Может значки какие то предложишь»*.
///
/// Два обещания, и оба про то, что видно:
///
/// 1. **у кнопки есть и значок, и подпись** — значок помогает глазу найти кнопку, а не заменяет
///    слово: кнопка без текста была бы загадкой;
/// 2. **значки разные там, где действия разные.** Одинаковый значок у «Запустить» и «Остановить»
///    не украшение, а путаница: человек ищет кнопку по форме.
/// </summary>
public class MainWindowIconTests
{
    /// <summary>Сервер не запущен — состояние, в котором панель только что построена.</summary>
    private static readonly ServerState Stopped = ServerState.Stopped(3081);

    /// <summary>Сервер работает: тогда кнопки «Остановить» и «Перезапустить» меняют подписи.</summary>
    private static readonly ServerState Running =
        new(ServerPresence.Running, 3081, 4242, "node", "сервер отвечает");

    private static MainWindow Window(ServerState state) =>
        PanelTestStand.MainStand(state);

    /// <summary>Подписи кнопок, которые обязаны нести значок, — по ИМЕНИ органа.</summary>
    private static readonly string[] IconButtons =
    {
        // «Открыть агента» убрана владельцем (T3c): на её месте выбор агента — выпадающий
        // список, а не кнопка со значком.
        "StartServerButton", "StopServerButton", "RestartServerButton", "PeakButton",
        "SettingsButton", "BackupsButton",
    };

    /// <summary>
    /// КАЖДАЯ КНОПКА НЕСЁТ ЗНАЧОК И ПОДПИСЬ. Одного значка мало (непонятно), одной подписи —
    /// тоже (владелец просил украсить). Проверка меряет НАСТОЯЩИЕ органы в показанном окне.
    /// </summary>
    [AvaloniaFact]
    public void У_кнопок_главного_окна_есть_значок_и_подпись()
    {
        var window = Window(Stopped);
        window.Show();
        PanelTestStand.Settle();

        foreach (var name in IconButtons)
        {
            var button = window.FindControl<Button>(name);

            Assert.True(button is not null, $"кнопки «{name}» нет в окне");

            var icon = PanelTestStand.Icon(button!);
            var label = PanelTestStand.Label(button!);

            Assert.True(icon is not null, $"у кнопки «{name}» нет значка");
            Assert.NotNull(icon!.Data);
            Assert.True(
                icon.Data!.Bounds.Width > 0 && icon.Data.Bounds.Height > 0,
                $"значок кнопки «{name}» пустой по размерам: {icon.Data.Bounds}");

            Assert.False(string.IsNullOrWhiteSpace(label), $"у кнопки «{name}» нет подписи");
        }

        window.Close();
    }

    /// <summary>
    /// ЗНАЧКИ РАЗНЫХ ДЕЙСТВИЙ РАЗЛИЧАЮТСЯ. «Запустить» и «Остановить» с одним значком были бы
    /// не украшением, а путаницей: форма — то, по чему кнопку находят, не читая.
    /// </summary>
    [AvaloniaFact]
    public void Значки_разных_действий_различаются()
    {
        var window = Window(Running);
        window.Show();
        PanelTestStand.Settle();

        // ⚠️ Формы сравниваются ПО ГРАНИЦАМ, а не `ToString()`: у графического примитива
        // `ToString()` отдаёт ИМЯ ТИПА («Avalonia.Media.StreamGeometry»), и сравнение выходило бы
        // «равны» для любых двух значков. На этом проверка попалась дважды — сначала на органе,
        // потом на самой форме.
        // СЛОВО ВЛАДЕЛЬЦА 29.11.2026: у действий строки ТЕПЕРЬ есть значки — квадрат и стрелка.
        var start = window.FindControl<Button>("StartServerButton")!;

        Assert.NotNull(PanelTestStand.Icon(start));

        var shapes = new[] { "StartServerButton", "StopServerButton", "RestartServerButton" }
            .Select(name => PanelTestStand.Icon(window.FindControl<Button>(name)!)!.Data!.Bounds)
            .Distinct()
            .Count();

        Assert.Equal(3, shapes);

        // ⚠️ «ОБНОВИТЬ БАЛАНС» — ИСКЛЮЧЕНИЕ, И ОНО НАЗВАНО: владелец попросил иконку в правом
        // нижнем углу плитки баланса (T3c, `.balrefresh`), а не текстовую дверь. Значок есть,
        // видимой подписи нет — её заменяет доступное имя (его стережёт AccessibleNamesTests).
        var refresh = window.FindControl<Button>("RefreshBalanceButton")!;
        Assert.NotNull(PanelTestStand.Icon(refresh));
        Assert.True(string.IsNullOrWhiteSpace(PanelTestStand.Label(refresh)));
        // И у дверей значки разные: копии, настройки и пики — разные вещи.
        var doors = new[] { "BackupsButton", "SettingsButton", "PeakButton" }
            .Select(name => PanelTestStand.Icon(window.FindControl<Button>(name)!)!.Data)
            .Distinct()
            .Count();

        Assert.Equal(3, doors);

        window.Close();
    }

    /// <summary>
    /// ПОДПИСЬ КНОПКИ СЕРВЕРА МЕНЯЕТСЯ, А ЗНАЧОК ОСТАЁТСЯ (слово 29.11.2026 отменило DEF-233).
    /// сервера «Остановить» и «Перезапустить» спрашивают подтверждения и подписываются иначе —
    /// и после смены состояния ЗНАЧОК ОБЯЗАН ОСТАТЬСЯ: прямое присваивание `Content` стёрло бы
    /// его и оставило голый текст.
    ///
    /// ⚠️ Состояние берётся ТО, в котором подпись меняется: без подтверждения подписи одинаковы,
    /// и проверка зеленела бы на сломанном коде (первый прогон так и вышел).
    /// </summary>
    [AvaloniaFact]
    public void После_смены_состояния_значок_остаётся()
    {
        var stub = new PanelTestStand.StubServer(ServerState.Stopped(3081));
        var window = PanelTestStand.MainWith(stub);

        window.Show();
        PanelTestStand.Settle();

        var before = PanelTestStand.Label(window.FindControl<Button>("StopServerButton")!);

        // Сервер работает и он ВСТРОЕННЫЙ (взят под управление, подтверждения ещё не запоминали):
        // кнопки обязаны предложить спросить — «Остановить…» вместо «Остановить».
        var adopted = new PanelTestStand.StubServer(
            new ServerState(ServerPresence.Running, 3081, 4242, "node", "сервер отвечает"),
            ServerOwner.Adopted,
            consent: false);

        var second = PanelTestStand.MainWith(adopted);
        second.Show();
        PanelTestStand.Settle();

        var after = PanelTestStand.Label(second.FindControl<Button>("StopServerButton")!);

        Assert.NotEqual(before, after);

        var stop = second.FindControl<Button>("StopServerButton")!;

        // СЛОВО 29.11.2026: значок не теряется при смене подписи.
        Assert.NotNull(PanelTestStand.Icon(stop));
        Assert.False(string.IsNullOrWhiteSpace(PanelTestStand.Label(stop)));

        second.Close();
        window.Close();
    }
    /// <summary>
    /// <summary>
    /// ОСТАНОВКА — ИНДИКАТОР ОДИН, У ВЕРДИКТА (t82, решение владельца 05.12.2026).
    ///
    /// **Что снято и почему.** t81 крутила значок нажатой кнопки, и рядом с точкой вердикта
    /// получалось ДВА индикатора; владелец выбрал один — дугу у вердикта. Значок кнопки теперь
    /// СТАТИЧЕН всё время операции: вращающегося преобразования у него нет вовсе, и он не
    /// подменяется. Проверка утверждает именно это, а не «флаг анимации снят».
    /// </summary>
    [AvaloniaFact]
    public void Остановка_не_крутит_значок_индикатор_у_вердикта()
    {
        var stub = new PanelTestStand.StubServer(Running, ServerOwner.Panel);
        var window = PanelTestStand.MainWith(stub);

        window.Show();
        PanelTestStand.Settle();

        var stop = window.FindControl<Button>("StopServerButton")!;
        var restart = window.FindControl<Button>("RestartServerButton")!;
        var stopIcon = PanelTestStand.Icon(stop);
        var restartIcon = PanelTestStand.Icon(restart);

        Assert.NotNull(stopIcon);
        Assert.NotNull(restartIcon);

        // БЕЗ Settle: мгновенный StubServer успел бы кончить операцию, и мерился бы покой.
        stop.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

        Assert.True(window.BusyForTests, "остановка кончилась до замера — это не занятость");
        Assert.True(window.VerdictArcVisible, "дуги вердикта нет — индикатора нет вовсе");
        Assert.True(window.VerdictArcSpinning, "дуга вердикта не вращается");
        Assert.False(window.ServerDot.IsVisible, "точка и дуга видны одновременно");
        Assert.False(window.ServerSpinner.IsVisible, "общая дужка и дуга видны одновременно");
        Assert.False(stop.IsEnabled);
        Assert.False(restart.IsEnabled);

        // ЗНАЧОК СТАТИЧЕН: тот же самый и без вращающегося преобразования.
        Assert.Same(stopIcon, PanelTestStand.Icon(stop));
        Assert.Same(restartIcon, PanelTestStand.Icon(restart));
        Assert.Null(stopIcon!.RenderTransform);
        Assert.Null(restartIcon!.RenderTransform);

        // Остальное окно не получает ОБЩЕГО busy: плитки не гаснут.
        Assert.DoesNotContain("panelTileQuiet", window.AddressTile.Classes);

        window.EndServerStart();
        PanelTestStand.Settle();

        Assert.False(window.VerdictArcVisible, "дуга осталась после операции");
        Assert.False(window.VerdictArcSpinning);
        Assert.True(window.ServerDot.IsVisible, "точка не вернулась на место");

        window.Close();
    }

    /// <summary>
    /// ПЕРЕЗАПУСК — зеркальная половина t82: значок статичен, индикатор один — дуга вердикта.
    /// Старое вращение стрелки перезапуска СНЯТО: владелец видел два индикатора и выбрал один.
    /// </summary>
    [AvaloniaFact]
    public void Перезапуск_не_крутит_значок_индикатор_у_вердикта()
    {
        var stub = new PanelTestStand.StubServer(Running, ServerOwner.Panel);
        var window = PanelTestStand.MainWith(stub);

        window.Show();
        PanelTestStand.Settle();

        var stop = window.FindControl<Button>("StopServerButton")!;
        var restart = window.FindControl<Button>("RestartServerButton")!;
        var stopIcon = PanelTestStand.Icon(stop);
        var restartIcon = PanelTestStand.Icon(restart);

        Assert.NotNull(stopIcon);
        Assert.NotNull(restartIcon);

        restart.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

        Assert.True(window.BusyForTests, "перезапуск кончился до замера — это не занятость");
        Assert.True(window.VerdictArcVisible, "дуги вердикта нет — индикатора нет вовсе");
        Assert.True(window.VerdictArcSpinning, "дуга вердикта не вращается");
        Assert.False(window.ServerDot.IsVisible, "точка и дуга видны одновременно");
        Assert.False(window.ServerSpinner.IsVisible, "общая дужка и дуга видны одновременно");
        Assert.False(stop.IsEnabled);
        Assert.False(restart.IsEnabled);

        Assert.Same(stopIcon, PanelTestStand.Icon(stop));
        Assert.Same(restartIcon, PanelTestStand.Icon(restart));
        Assert.Null(stopIcon!.RenderTransform);
        Assert.Null(restartIcon!.RenderTransform);

        window.EndServerStart();
        PanelTestStand.Settle();

        Assert.False(window.VerdictArcVisible, "дуга осталась после операции");
        Assert.False(window.VerdictArcSpinning);
        Assert.True(window.ServerDot.IsVisible, "точка не вернулась на место");

        window.Close();
    }

    /// <summary>
    /// ДВЕРИ-ЗНАЧКИ ПЛИТОК РИСУЮТСЯ ШТРИХОМ (t86/t87, круг 13): значок — ЛИНИИ из макета в поле
    /// 16, показанном в 14 px.
    ///
    /// Мутация «сделать значок заливкой (`PathIcon`)» роняет проверку: залитый документ читался
    /// вертикальным прямоугольником (отношение чернил 0,63 вместо 1,05), и владелец сказал
    /// про это дважды (круги 13 и 14).
    /// </summary>
    [AvaloniaFact]
    public void Двери_плиток_несут_значок_штрихом()
    {
        var window = Window(Running);
        window.Show();
        PanelTestStand.Settle();

        foreach (var name in new[] { "OpenAddressButton", "OpenEngineLogButton" })
        {
            var button = window.FindControl<Button>(name);
            Assert.True(button is not null, $"двери «{name}» нет в окне");

            var glyph = button!.GetVisualDescendants()
                .OfType<Avalonia.Controls.Shapes.Path>()
                .FirstOrDefault(path => path.Classes.Contains(TileDoor.Class));

            Assert.True(glyph is not null, $"у двери «{name}» нет значка-штриха");
            Assert.NotNull(glyph!.Data);
            Assert.Equal(TileDoor.Weight, glyph.StrokeThickness, 3);
            Assert.NotNull(glyph.Stroke);

            // ПОЛЕ МАКЕТА 16 ПОКАЗАНО В 14 px: значок не растянут по своим чернилам.
            var box = Assert.IsType<Viewbox>(button.Content);
            Assert.Equal(TileDoor.Size, box.Width);
            Assert.Equal(TileDoor.Size, box.Height);
        }

        window.Close();
    }
}
