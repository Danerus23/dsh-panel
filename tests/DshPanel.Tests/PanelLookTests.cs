using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Tray;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ШАГ 2 ВИДА ПАНЕЛИ: тени карточек, скругления, заметные заголовки, акцент главного действия
/// и цвета состояния.
///
/// Слова владельца 27.09.2026: *«очень не хватает цветов, объёмности, теней»*. Обещаний четыре,
/// и каждое проверяется там, где его видно:
///
/// 1. **цвета есть, и они ЧИТАЮТСЯ** — перебор тонов в СВЕТЛОЙ и ТЁМНОЙ теме с замером
///    контраста (WCAG) против подложки карточки: подобранный на глаз оттенок сломал бы одну
///    из тем, и заметить это на одной теме нельзя;
/// 2. **цвет берётся у темы, а не подобран в окне** — кисти тонов РАЗНЫЕ в двух темах (на светлой
///    тёмная зелень, на тёмной светлая), и это видно прогоном, а не обещанием;
/// 3. **карточки получили объём** — тень и скругление у настоящих карточек показанного окна,
///    а не «стиль объявлен»;
/// 4. **главное действие отличается от прочих кнопок** — и свойством, и КАДРОМ: акцент можно
///    выставить и не увидеть ничего.
///
/// ⚠️ Чего здесь нет намеренно (это «шаг 3», владелец его не выбирал): своего заголовка окна
/// вместо системного, анимаций и полной замены системного вида.
/// </summary>
[Collection(PanelLookCollection.Name)]
public class PanelLookTests
{
    /// <summary>Ресурсы тонов — по одному на каждое решение <see cref="TrayTone"/>.</summary>
    private static readonly TrayTone[] Tones =
    {
        TrayTone.Good, TrayTone.Warning, TrayTone.Bad, TrayTone.Neutral,
    };

    /// <summary>Ключ ресурса подложки карточки: у неё считается контраст цвета состояния.</summary>
    private const string CardBackgroundKey = "SystemControlBackgroundChromeMediumLowBrush";

    /// <summary>
    /// СКОЛЬКО ЗАГОЛОВКОВ РАЗДЕЛОВ ВИДНО В ОКНЕ НАСТРОЕК — ЧИСЛО ПОСЧИТАНО, А НЕ ВЗЯТО «НА ГЛАЗ».
    ///
    /// Находка П-1 промежуточной приёмки R1–R7 (17.10.2026): обе проверки заголовков требовали
    /// «не меньше четырёх», то есть **не падали**, если заголовков станет три, — тот же класс
    /// «проверка не может упасть», что и остальные находки серии.
    ///
    /// Замер: временная проба показала **7** `TextBlock` с классом `sectionTitle` в ПОКАЗАННОМ окне
    /// (`SettingsStand` + `Show()` + `Settle()`, 18.10.2026): «Общее» · «Резервное копирование» ·
    /// «Баланс и тариф» · «Сервер» · «Обновление» · «Телефон» и строка состояния телефона с тем же
    /// классом. С 2.4.0 (u14) добавился восьмой — «О программе».
    /// ⚑ t61 (29.11.2026): строка состояния телефона переехала в тихую строку под галочкой и класс
    /// `sectionTitle` больше не носит — видимых заголовков ровно **7** (шесть разделов + «О программе»).
    /// Отчёт: `_team\c4\r22-kadry.md`.
    /// </summary>
    private const int SectionTitleCount = 7;

    private static Application App => Application.Current!;

    /// <summary>Кисть тона в этой теме или падение: «нет кисти» — это и есть дефект.</summary>
    private static IBrush Brush(string key, ThemeVariant variant)
    {
        Assert.True(
            App.TryFindResource(key, variant, out var value) && value is IBrush brush,
            $"тема {variant} не отдала кисть «{key}» — состояние осталось бы без цвета");

        return (IBrush)value!;
    }

    /// <summary>
    /// КИСТИ ТОНОВ ЕСТЬ В ОБЕИХ ТЕМАХ, и КАЖДАЯ ЧИТАЕТСЯ на подложке карточки своей темы.
    ///
    /// Числа берутся не «на глаз»: контраст считается по WCAG тем же способом, что у палитры
    /// значка, и порог — её же (<see cref="TrayPalette.TextContrastFloor"/>). Один и тот же
    /// зелёный на белом и на чёрном читается по-разному, поэтому у тона ДВА варианта —
    /// по одному на тему, и оба обязаны пройти порог.
    /// </summary>
    [AvaloniaFact]
    public void Кисти_тонов_есть_в_обеих_темах_и_читаются_на_карточке()
    {
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var background = (ISolidColorBrush)Brush(CardBackgroundKey, variant);

            foreach (var tone in Tones)
            {
                var key = PanelLook.ToneKey(tone);
                var brush = (ISolidColorBrush)Brush(key, variant);

                var contrast = TrayPalette.Contrast(ToRgb(brush.Color), ToRgb(background.Color));

                Assert.True(
                    contrast >= TrayPalette.TextContrastFloor,
                    $"{variant}/{key}: контраст {contrast:0.00} ниже порога " +
                    $"{TrayPalette.TextContrastFloor:0.0} — цвет состояния не читается на карточке");
            }
        }

        // И тень карточки объявлена в обеих темах: у неё нет «цвета», но есть прозрачность,
        // и на тёмной теме она обязана быть сильнее — на чёрном фоне слабая не видна вовсе.
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            Assert.True(
                App.TryFindResource(PanelLook.CardShadowKey, variant, out var value) && value is BoxShadows,
                $"тема {variant} не отдала тень карточки «{PanelLook.CardShadowKey}»");
        }

        var lightShadow = Shadow(ThemeVariant.Light);
        var darkShadow = Shadow(ThemeVariant.Dark);

        Assert.True(lightShadow.Count > 0, "у тени карточки нет ни одной тени");
        Assert.NotEqual(lightShadow[0].Color.A, darkShadow[0].Color.A);
    }

    /// <summary>Тень карточки в этой теме или падение.</summary>
    private static BoxShadows Shadow(ThemeVariant variant)
    {
        Assert.True(
            App.TryFindResource(PanelLook.CardShadowKey, variant, out var value) && value is BoxShadows,
            $"тема {variant} не отдала тень карточки «{PanelLook.CardShadowKey}»");

        return (BoxShadows)value!;
    }

    /// <summary>
    /// ПЛОТНАЯ МЕТКА СОСТОЯНИЯ ЧИТАЕТСЯ В ОБЕИХ ТЕМАХ — и слово на ней, и она сама на карточке.
    ///
    /// **От какого случая (решение владельца 14.10.2026).** На разделе «Сервер» состояния стояли
    /// обычным текстом и состоянием не читались; принят рендер с плотной меткой (GOV.UK Tag).
    /// У метки ДВА числа, и оба обязаны пройти порог: **слово на подложке метки** (WCAG 2.2
    /// SC 1.4.3, 4,5:1) и **подложка метки на карточке** (SC 1.4.11, 3:1) — иначе метка сливается
    /// с карточкой и перестаёт читаться как метка.
    ///
    /// ⚠️ Числа берутся у <see cref="PanelLook.Tag"/> — У ТОЙ ЖЕ двери, которой красит вид:
    /// проверка мерит ровно то, что видит человек. Замер владельца на принятом рендере: слово
    /// на метке 6,88 / 5,62 / 5,32 (светлая) и 7,21 / 7,42 / 8,78 (тёмная), метка на карточке
    /// 5,32…7,68.
    ///
    /// Мутация, которая обязана упасть здесь: **взять цвет метки из палитры значка, не пересчитав
    /// его** (у тонов значка чернила подобраны под ФОН ОКНА, а не под подложку метки).
    /// </summary>
    [AvaloniaFact]
    public void Метки_состояний_читаются_в_обеих_темах()
    {
        var tones = new[] { TrayTone.Good, TrayTone.Warning, TrayTone.Bad };

        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var dark = variant == ThemeVariant.Dark;
            var background = (ISolidColorBrush)Brush(CardBackgroundKey, variant);

            foreach (var tone in tones)
            {
                var key = PanelLook.TagKey(tone);
                var plate = (ISolidColorBrush)Brush(key, variant);
                var ink = (ISolidColorBrush)Brush(PanelLook.TagTextKey(tone), variant);

                // 1) СЛОВО НА МЕТКЕ. Слово внутри метки — это ещё и WCAG 1.4.1 (цвет не один),
                //    но читаемость слова — отдельное обещание, и оно мерится числом.
                var onTag = TrayPalette.Contrast(ToRgb(ink.Color), ToRgb(plate.Color));

                Assert.True(
                    onTag >= TrayPalette.TextContrastFloor,
                    $"{variant}/{key}: слово на метке читается на {onTag:0.00} — ниже порога " +
                    $"{TrayPalette.TextContrastFloor:0.0}: состояние не прочитать");

                // 2) МЕТКА НА КАРТОЧКЕ: подложка метки обязана отличаться от карточки заметно —
                //    иначе метка не читается как метка (SC 1.4.11, порог 3:1).
                var onCard = TrayPalette.Contrast(ToRgb(plate.Color), ToRgb(background.Color));

                Assert.True(
                    onCard >= NonTextContrastFloor,
                    $"{variant}/{key}: метка на карточке читается на {onCard:0.00} — ниже порога " +
                    $"{NonTextContrastFloor:0.0}: метка сливается с карточкой");
            }

            // 3) И ЦВЕТА ЖИВУТ В ТАБЛИЦЕ, А НЕ В РАЗМЕТКЕ: та же дверь отдаёт их проверке и виду.
            var (lightPlate, lightInk) = PanelLook.Tag(TrayTone.Good, dark: false);
            var (darkPlate, darkInk) = PanelLook.Tag(TrayTone.Good, dark: true);

            Assert.NotEqual(lightPlate, darkPlate);
            Assert.NotEqual(lightInk, darkInk);

            // И серое состояние — СЕРЫМ ТЕКСТОМ, без плашки: у него нет подложки вовсе,
            // а читается оно на карточке не хуже прочего текста.
            var grey = PanelLook.GreyText(dark);
            var greyOnCard = TrayPalette.Contrast(ToRgb(grey), ToRgb(background.Color));

            Assert.True(
                greyOnCard >= TrayPalette.TextContrastFloor,
                $"{variant}: серое состояние читается на {greyOnCard:0.00} — ниже порога " +
                $"{TrayPalette.TextContrastFloor:0.0}");
        }
    }

    /// <summary>Порог WCAG 2.2 SC 1.4.11 для нетекстовых элементов: 3:1.</summary>
    private const double NonTextContrastFloor = 3.0;

    /// <summary>
    /// КИСТИ ТОНОВ РАЗНЫЕ В ДВУХ ТЕМАХ. Это и есть доказательство, что цвет приходит ОТ ТЕМЫ,
    /// а не подобран один раз в окне: у палитры значка на каждый тон две краски — тёмная для
    /// светлого фона и светлая для тёмного.
    /// </summary>
    [AvaloniaFact]
    public void Кисти_тонов_разные_в_светлой_и_тёмной_теме()
    {
        foreach (var tone in Tones)
        {
            var key = PanelLook.ToneKey(tone);

            var light = (ISolidColorBrush)Brush(key, ThemeVariant.Light);
            var dark = (ISolidColorBrush)Brush(key, ThemeVariant.Dark);

            Assert.NotEqual(light.Color, dark.Color);
        }
    }

    /// <summary>
    /// КАРТОЧКИ ГЛАВНОГО ОКНА ПОЛУЧИЛИ ОБЪЁМ: у настоящей карточки показанного окна есть тень,
    /// скругление, своя подложка и рамка — и всё это из темы.
    ///
    /// Мерятся НАСТОЯЩИЕ органы окна, а не объявление стиля: стиль можно написать и не применить.
    /// </summary>
    [AvaloniaFact]
    public void Карточки_главного_окна_тенисты_и_скруглены()
    {
        var window = PanelTestStand.MainStand(ServerState.Stopped(0));
        window.Show();
        PanelTestStand.Settle();

        // МАКЕТ T3: карточка вердикта и плитки — один приём вида (`panelCard` / `panelTile`),
        // и обе роли объявлены правилами из утверждённых токенов. Пять кусков: вердикт,
        // три плитки фактов и широкая плитка Пиков.
        var cards = window.GetVisualDescendants()
            .OfType<Border>()
            .Where(border => border.Classes.Contains("panelCard") || border.Classes.Contains("panelTile"))
            .ToList();

        var named = new[] { "VerdictCard", "AddressTile", "LogTile", "BalanceTile", "PeaksTile" };
        Assert.Equal(named.Length, cards.Count(card => named.Contains(card.Name)));

        foreach (var card in cards)
        {
            Assert.True(card.BoxShadow.Count > 0, $"у карточки {card.Name} нет тени");
            Assert.True(card.CornerRadius.TopLeft > 0, $"у карточки {card.Name} нет скругления");
            Assert.NotNull(card.Background);
            Assert.NotNull(card.BorderBrush);
        }

        window.Close();
    }

    /// <summary>
    /// КНОПКИ ГЛАВНОГО ОКНА — КАК В МАКЕТЕ T3c: заливка главным у ОДНОГО действия состояния,
    /// остальные — КОНТУРНЫЕ на белом.
    ///
    /// Что было и почему проверка переписана: «Остановить» заливалась акцентом темы,
    /// «Перезапустить» и подвал — серой заливкой каркаса. В утверждённом макете обе кнопки вердикта
    /// и подвал — `.btn` (белые с рамкой), а залита только главная кнопка макета — и то не
    /// у «Остановить»: гашение и перезапуск не самое желанное действие окна.
    ///
    /// Меряются НАСТОЯЩИЕ кнопки показанного окна: класс роли, её подложка в токенах И кадр —
    /// «класс объявлен, а вида нет» в этом проекте уже бывало.
    /// </summary>
    [AvaloniaFact]
    public void Кнопки_главного_окна_как_в_макете_заливка_у_одного_действия()
    {
        var window = PanelTestStand.MainStand(ServerState.Stopped(0));
        window.Show();
        PanelTestStand.Settle();

        var variant = window.ActualThemeVariant;
        var surface = ((ISolidColorBrush)Brush(PanelTokens.SurfaceKey, variant)).Color;
        var primary = ((ISolidColorBrush)Brush(PanelTokens.PrimaryKey, variant)).Color;

        var start = window.FindControl<Button>("StartServerButton")!;
        var restart = window.FindControl<Button>("RestartServerButton")!;
        var stop = window.FindControl<Button>("StopServerButton")!;

        // ОСТАНОВЛЕН: главное действие — «Запустить», и оно ОДНО залито.
        Assert.Contains("panelAction", start.Classes);
        Assert.DoesNotContain("panelGhost", start.Classes);
        Assert.Equal(primary, ((ISolidColorBrush)start.Background!).Color);

        // «Перезапустить» и «Остановить» — контурные: своя рамка и белая подложка, как `.btn`.
        Assert.Contains("panelGhost", restart.Classes);
        Assert.DoesNotContain("panelAction", restart.Classes);
        Assert.Equal(surface, ((ISolidColorBrush)restart.Background!).Color);

        Assert.Contains("panelGhost", stop.Classes);
        Assert.DoesNotContain("panelAction", stop.Classes);

        // АКЦЕНТОМ КАРКАСА ГЛАВНОЕ ОКНО БОЛЬШЕ НЕ КРАСИТСЯ: заливка — роль вида (`panelAction`).
        foreach (var button in new[] { start, restart, stop })
        {
            Assert.DoesNotContain("accent", button.Classes);
        }

        // ПОДВАЛ — тоже контурный (макет T3c): белая подложка, а не серая заливка каркаса.
        foreach (var name in new[] { "BackupsButton", "SettingsButton" })
        {
            var door = window.FindControl<Button>(name)!;

            Assert.Contains("panelGhost", door.Classes);
            Assert.Equal(surface, ((ISolidColorBrush)door.Background!).Color);
        }

        // И ВИД, А НЕ ТОЛЬКО СВОЙСТВО: замена роли у ЖИВОЙ кнопки меняет КАДР окна — и возвращает
        // прежний. Меняется роль у «Запустить»: она доступна; у недоступной каркас сам гасит
        // подложку, и кадр не отличил бы роли (на этом первая редакция проверки и попалась).
        var filled = PanelTestStand.FrameHash(window);

        start.Classes.Remove("panelAction");
        start.Classes.Add("panelGhost");
        PanelTestStand.Settle();

        Assert.NotEqual(filled, PanelTestStand.FrameHash(window));

        start.Classes.Remove("panelGhost");
        start.Classes.Add("panelAction");
        PanelTestStand.Settle();

        Assert.Equal(filled, PanelTestStand.FrameHash(window));

        window.Close();

        // РАБОТАЕТ: главное действие состояния — «Остановить», но в макете она КОНТУРНАЯ:
        // заливка осталась только у «Запустить» / «Переустановить» / «Поднять заново».
        var running = PanelTestStand.MainStand(
            new ServerState(ServerPresence.Running, 3080, 4242, "node", "отвечает"), ServerOwner.Panel);

        running.Show();
        PanelTestStand.Settle();

        var runningSurface =
            ((ISolidColorBrush)Brush(PanelTokens.SurfaceKey, running.ActualThemeVariant)).Color;
        var runningStop = running.FindControl<Button>("StopServerButton")!;

        Assert.Contains("panelGhost", runningStop.Classes);
        Assert.DoesNotContain("panelAction", runningStop.Classes);
        Assert.DoesNotContain("accent", runningStop.Classes);
        Assert.Equal(runningSurface, ((ISolidColorBrush)runningStop.Background!).Color);

        running.Close();
    }

    /// <summary>
    /// АКЦЕНТ ВИДЕН КАДРОМ, а не только свойством: у окна с акцентной кнопкой кадр отличается
    /// от того же окна без класса. Свойство можно выставить и не увидеть ничего — это уже
    /// случалось в проекте.
    /// </summary>
    [AvaloniaFact]
    public void Акцентная_кнопка_отличается_кадром_от_обычной()
    {
        var window = new Window { Width = 240, Height = 100 };
        var button = new Button { Content = "Проба", Width = 160 };
        window.Content = button;

        window.Show();
        PanelTestStand.Settle();

        var plain = PanelTestStand.FrameHash(window);

        button.Classes.Add("accent");
        PanelTestStand.Settle();

        var accented = PanelTestStand.FrameHash(window);

        Assert.NotEqual(plain, accented);

        button.Classes.Remove("accent");
        PanelTestStand.Settle();

        // Контроль: снятый класс возвращает прежний вид — значит кадр менял именно акцент,
        // а не что-то ещё, что менялось само по себе.
        Assert.Equal(plain, PanelTestStand.FrameHash(window));

        window.Close();
    }

    /// <summary>
    /// ТОН СОСТОЯНИЯ СЕРВЕРА — У КРУЖКА (и у строки меню значка), а СЛОВО ВЕРДИКТА ОСТАЁТСЯ
    /// ТЕКСТОМ. Так в утверждённом макете T3: `.verdict__text` цвета не имеет, а тон несут
    /// `.dot--ok/--warn/--bad` и красная подпись (`verdict__say--bad`).
    ///
    /// Что было и почему проверка переписана: кегель 24 красился тоном — вердикт «работает»
    /// был зелёным, «повреждён» — красным. В макете этого нет: заголовок читается как главное
    /// слово, а цвет сказан кружком.
    /// </summary>
    [AvaloniaFact]
    public void Тон_состояния_виден_кружком_а_слово_вердикта_остаётся_текстом()
    {
        var cases = new (string Where, MainWindow Window, string Class)[]
        {
            (
                "сервер не запущен",
                PanelTestStand.MainStand(ServerState.Stopped(0)),
                PanelLook.BadClass),
            (
                "сервер работает",
                PanelTestStand.MainStand(
                    new ServerState(ServerPresence.Running, 3080, 4242, "node", "отвечает"), ServerOwner.Panel),
                PanelLook.GoodClass),
            (
                "панель сервера не знает",
                new MainWindow(),
                PanelLook.NeutralClass),
        };

        foreach (var (where, window, expected) in cases)
        {
            window.Show();
            PanelTestStand.Settle();

            var status = window.FindControl<TextBlock>("ServerStatusText");
            var dot = window.FindControl<Border>("ServerDot");

            Assert.NotNull(status);
            Assert.NotNull(dot);

            Assert.True(dot!.Classes.Contains(expected), $"{where}: кружок состояния не покрашен тоном");
            Assert.NotNull(dot.Background);

            // НА ЗАГОЛОВКЕ НЕТ НИ ОДНОГО ТОНА — и цвет его — РОЛЬ ТЕКСТА, а не тема каркаса.
            foreach (var toneClass in new[]
                     {
                         PanelLook.GoodClass, PanelLook.WarningClass, PanelLook.BadClass, PanelLook.NeutralClass,
                     })
            {
                Assert.DoesNotContain(toneClass, status!.Classes);
            }

            var text = (ISolidColorBrush)Brush(PanelTokens.TextKey, window.ActualThemeVariant);
            Assert.Equal(text.Color, ((ISolidColorBrush)status!.Foreground!).Color);

            window.Close();
        }
    }

    /// <summary>
    /// ЗАНЯТОСТЬ — ЯНТАРНАЯ ДУЖКА НА МЕСТЕ ШАРИКА, а не жёлтое слово: пока сервер не ответил,
    /// красить состояние в «работает» значило бы соврать цветом. Движение и цвет — в одном месте
    /// (макет `main-busy.html`: ход виден спиннером), заголовок говорит словами и остаётся текстом.
    /// </summary>
    [AvaloniaFact]
    public void Пока_панель_занята_янтарная_дужка_а_слово_текстом()
    {
        var window = PanelTestStand.MainStand(ServerState.Stopped(0));
        window.Show();
        PanelTestStand.Settle();

        window.BeginServerStart(PanelStrings.ServerStarting);
        PanelTestStand.Settle();

        var status = window.FindControl<TextBlock>("ServerStatusText");
        var spinner = window.FindControl<PathIcon>("ServerSpinner");
        var dot = window.FindControl<Border>("ServerDot");

        Assert.NotNull(status);
        Assert.NotNull(spinner);
        Assert.NotNull(dot);

        // ДУЖКА ВИДНА И ОНА ЯНТАРНАЯ, шарик на время операции спрятан.
        Assert.True(spinner!.IsEffectivelyVisible, "пока идёт операция, дужки занятости не видно");
        Assert.Contains(PanelLook.WarningClass, spinner.Classes);
        Assert.False(dot!.IsVisible, "во время операции шарик и дужка стоят одновременно");

        // СЛОВО — БЕЗ ТОНА: ни «зелёного», ни «красного», ни «янтарного» на 24-м заголовке.
        // СЛОВО — БЕЗ ТОНА: ни «зелёного», ни «красного», ни «янтарного» на 24-м заголовке.
        foreach (var toneClass in new[]
                 {
                     PanelLook.GoodClass, PanelLook.WarningClass, PanelLook.BadClass, PanelLook.NeutralClass,
                 })
        {
            Assert.DoesNotContain(toneClass, status!.Classes);
        }

        window.EndServerStart();
        window.Close();
    }

    /// <summary>
    /// КЕГЛИ И КАПИТЕЛЬ ГЛАВНОГО ОКНА — ИЗ УТВЕРЖДЁННЫХ ТОКЕНОВ: слово вердикта — 24, надписи
    /// плиток — 12 и КАПИТЕЛЬЮ (в макете её делает `.tile__label { text-transform: uppercase }`,
    /// а у `TextBlock` такого свойства нет — поэтому капитель ставит окно).
    ///
    /// От чего заведено: кадр I1d показал слово вердикта правильного кегля, но ЗЕЛЁНЫМ, а надписи
    /// плиток — строчными, как в старом окне. Проверка меряет показанное окно, а не стиль в файле.
    /// </summary>
    [AvaloniaFact]
    public void Слово_вердикта_24_а_надписи_плиток_капителью()
    {
        var window = PanelTestStand.MainStand(ServerState.Stopped(0));
        window.Show();
        PanelTestStand.Settle();

        Assert.True(
            App.TryFindResource(PanelTokens.VerdictSizeKey, out var size),
            "роль кегля вердикта (PanelVerdictSize) не объявлена");
        Assert.True(size is double, "роль кегля вердикта — не число");
        var verdictSize = (double)size!;

        Assert.Equal(verdictSize, window.ServerStatusText.FontSize);

        var labels = window.GetVisualDescendants()
            .OfType<TextBlock>()
            .Where(block => block.Classes.Contains("panelLabel") && block.IsEffectivelyVisible)
            .ToList();

        Assert.True(
            labels.Count >= 4,
            $"надписей плиток найдено {labels.Count} — ожидались хотя бы четыре: адрес, журнал, баланс, пики");

        Assert.True(
            App.TryFindResource(PanelTokens.LabelSizeKey, out var labelSize),
            "роль кегля надписи (PanelLabelSize) не объявлена");
        Assert.True(labelSize is double, "роль кегля надписи — не число");
        var labelFont = (double)labelSize!;

        foreach (var label in labels)
        {
            Assert.Equal(labelFont, label.FontSize);
            Assert.Equal(label.Text!.ToUpperInvariant(), label.Text);
        }

        window.Close();
    }

    /// <summary>
    /// ЗНАЧЕНИЯ ПЛИТОК КРАСЯТСЯ ТОЛЬКО ТОГДА, КОГДА ЕСТЬ О ЧЁМ СКАЗАТЬ (макет T3): адрес и сумма
    /// в порядке — обычный текст роли вида, «не отвечает» — красное слово.
    ///
    /// Что было: каждое значение красилось своим тоном (зелёное «127.0.0.1:3080», серое имя файла),
    /// и плитки говорили цветом там, где ничего не случилось. Меряется цвет НАСТОЯЩЕГО текста:
    /// класс без вида уже бывало, а роль текста без класса — это чёрный каркаса, не `#0f172a`.
    /// </summary>
    [AvaloniaFact]
    public void Значения_плиток_цветные_только_когда_есть_беда()
    {
        var healthy = PanelTestStand.MainStand(
            new ServerState(ServerPresence.Running, 3080, 4242, "node", "отвечает"), ServerOwner.Panel);
        healthy.Show();
        PanelTestStand.Settle();

        var text = ((ISolidColorBrush)Brush(PanelTokens.TextKey, healthy.ActualThemeVariant)).Color;

        // ⚠️ ЖУРНАЛ ЗДЕСЬ НЕ В СПИСКЕ: в проверке окно живёт без корня прогона, и журнала
        // у него НЕТ — это честная беда («журнала нет», янтарное слово), а не здоровое значение.
        // Здоровое имя файла журнала получает тот же `tone-text` — это тот же вызов `ValueTone`.
        foreach (var name in new[] { "AddressStatusText", "BalanceStatusText" })
        {
            var block = healthy.FindControl<TextBlock>(name)!;

            Assert.Contains(PanelLook.TextClass, block.Classes);
            Assert.Equal(text, ((ISolidColorBrush)block.Foreground!).Color);
        }

        healthy.Close();

        // НЕ ОТВЕЧАЕТ: слово адреса — красное, и тон ровно один (текстового класса рядом нет).
        var stopped = PanelTestStand.MainStand(ServerState.Stopped(0));
        stopped.Show();
        PanelTestStand.Settle();

        var address = stopped.FindControl<TextBlock>("AddressStatusText")!;

        Assert.Contains(PanelLook.BadClass, address.Classes);
        Assert.DoesNotContain(PanelLook.TextClass, address.Classes);

        stopped.Close();
    }

    /// <summary>
    /// ТОН ПЕРЕКЛЮЧАЕТСЯ, А НЕ НАКАПЛИВАЕТСЯ: орган, сменивший состояние, обязан сменить цвет,
    /// а не остаться с прошлым. Два класса тонов на одном органе дали бы случайный из двух —
    /// и это ровно тот дефект, который глазами не поймать.
    /// </summary>
    [AvaloniaFact]
    public void Тон_переключается_а_не_накапливается()
    {
        var window = PanelTestStand.MainStand(ServerState.Stopped(0));
        window.Show();
        PanelTestStand.Settle();

        var status = window.FindControl<TextBlock>("ServerStatusText");
        Assert.NotNull(status);

        PanelLook.Tone(status!, TrayTone.Good);
        PanelLook.Tone(status!, TrayTone.Warning);
        PanelLook.Tone(status!, TrayTone.Neutral);

        var tones = status!.Classes.Where(name => name.StartsWith("tone-", StringComparison.Ordinal)).ToList();

        Assert.Single(tones);
        Assert.Equal(PanelLook.NeutralClass, tones[0]);

        window.Close();
    }

    /// <summary>
    /// ЗАГОЛОВКИ РАЗДЕЛОВ ЗАМЕТНЕЕ ПОДСКАЗОК: крупнее, полужирные и цветом из ПАЛИТРЫ ВИДА
    /// (не акцентом каркаса — см. <see cref="Заголовки_разделов_проходят_пол_контраста"/> и E-01).
    /// Мерятся настоящие заголовки показанного окна настроек.
    /// </summary>
    [AvaloniaFact]
    public void Заголовки_разделов_заметнее_подсказок()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var window = PanelTestStand.SettingsStand(dir);
            window.Show();
            PanelTestStand.Settle();

            var ink = (ISolidColorBrush)Brush(PanelLook.SectionTitleKey, window.ActualThemeVariant);

            var titles = window.GetVisualDescendants()
                .OfType<TextBlock>()
                .Where(block => block.Classes.Contains("sectionTitle"))
                .ToList();

            Assert.True(
                titles.Count == SectionTitleCount,
                $"заголовков с классом sectionTitle найдено {titles.Count} — ожидалось ровно {SectionTitleCount}: "
                + string.Join(" | ", titles.Select(title => title.Text)));

            var hints = window.GetVisualDescendants()
                .OfType<TextBlock>()
                .Where(block => block.Classes.Contains("hint"))
                .ToList();

            Assert.NotEmpty(hints);

            var hintSize = hints[0].FontSize;

            foreach (var title in titles)
            {
                Assert.True(
                    title.FontSize > hintSize,
                    $"заголовок {title.Name} не крупнее подсказки ({title.FontSize:0.#} против {hintSize:0.#})");

                Assert.Equal(FontWeight.SemiBold, title.FontWeight);
                Assert.Equal(ink.Color, ((ISolidColorBrush)title.Foreground!).Color);
            }

            window.CloseQuietly();
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// ЗАГОЛОВКИ РАЗДЕЛОВ ПРОХОДЯТ ПОЛ КОНТРАСТА 4,5:1 — И ЭТО ПРОВЕРЯЕТСЯ, А НЕ ОБЕЩАЕТСЯ.
    ///
    /// **От какого случая (находка E-01 приёмки C1, 17.10.2026).** Заголовки набирались акцентной
    /// кистью каркаса КАК ЦВЕТОМ ТЕКСТА: `#0078D7` давал **4,02:1** на светлой карточке `#F2F2F2`
    /// и **3,15:1** на тёмной `#2B2B2B` при поле 4,5:1 (WCAG 1.4.3: 20 точек SemiBold — обычный
    /// текст, а не крупный, у него пол тоже 4,5). Прежняя проверка
    /// (<see cref="Заголовки_разделов_заметнее_подсказок"/>) закрепляла РАВЕНСТВО акценту и контраст
    /// не мерила — то есть зелёная проверка держала дефект.
    ///
    /// **Чем меряется.** Тем же счётом, что у палитры значка (<see cref="TrayPalette.Contrast"/>,
    /// порог <see cref="TrayPalette.TextContrastFloor"/>): своих формул проверка не заводит. Цвет
    /// берётся у ПАЛИТРЫ (<see cref="PanelLook.SectionTitleKey"/>), а не литералом, и он же
    /// сверяется с тем, чем НАРИСОВАНЫ заголовки показанного окна, — поэтому проверка видит и
    /// подмену цвета в палитре, и возврат стиля к акценту.
    ///
    /// Мутация, которая обязана упасть здесь: в `App.axaml` у стиля `TextBlock.sectionTitle` вернуть
    /// <c>Foreground</c> на `{DynamicResource AccentButtonBackground}` (так было до правки E-01).
    /// </summary>
    [AvaloniaFact]
    public void Заголовки_разделов_проходят_пол_контраста()
    {
        // (1) Палитра обеих тем: цвет заголовка против подложки карточки.
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            var background = (ISolidColorBrush)Brush(CardBackgroundKey, variant);
            var ink = (ISolidColorBrush)Brush(PanelLook.SectionTitleKey, variant);

            var contrast = TrayPalette.Contrast(ToRgb(ink.Color), ToRgb(background.Color));

            Assert.True(
                contrast >= TrayPalette.TextContrastFloor,
                $"{variant}: цвет заголовка раздела ({PanelLook.SectionTitleKey}) даёт контраст " +
                $"{contrast:0.00} против карточки — ниже порога {TrayPalette.TextContrastFloor:0.0}");
        }

        // (2) Настоящее окно: те же чернила и та же подложка, что видит человек.
        var dir = PanelTestStand.TempDir();

        try
        {
            var window = PanelTestStand.SettingsStand(dir);
            window.Show();
            PanelTestStand.Settle();

            var variant = window.ActualThemeVariant;
            var palette = (ISolidColorBrush)Brush(PanelLook.SectionTitleKey, variant);

            var titles = window.GetVisualDescendants()
                .OfType<TextBlock>()
                .Where(block => block.Classes.Contains("sectionTitle"))
                .ToList();

            Assert.True(
                titles.Count == SectionTitleCount,
                $"заголовков с классом sectionTitle найдено {titles.Count} — ожидалось ровно {SectionTitleCount}: "
                + string.Join(" | ", titles.Select(title => title.Text)));

            foreach (var title in titles)
            {
                var ink = ((ISolidColorBrush)title.Foreground!).Color;
                Assert.Equal(palette.Color, ink);

                var backdrop = NearestBackdrop(title, window);
                Assert.True(
                    backdrop is not null,
                    $"заголовок «{title.Text}»: подложка не найдена — контраст мерить не на чем");

                var contrast = TrayPalette.Contrast(ToRgb(ink), ToRgb(backdrop!.Value));

                Assert.True(
                    contrast >= TrayPalette.TextContrastFloor,
                    $"заголовок «{title.Text}»: контраст {contrast:0.00} к подложке #{ToRgb(backdrop.Value):X6} — " +
                    $"ниже порога {TrayPalette.TextContrastFloor:0.0}");
            }

            window.CloseQuietly();
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>
    /// Ближайшая НЕПРОЗРАЧНАЯ подложка предка — на ней заголовок и нарисован. Прозрачные
    /// пропускаются: контраст считается против того, что человек видит, а не против слоя с альфой.
    /// </summary>
    private static Color? NearestBackdrop(Visual visual, Visual stopAt)
    {
        var current = visual.GetVisualParent();
        while (current is not null)
        {
            if (current is Border border && border.Background is ISolidColorBrush borderBrush && borderBrush.Color.A == 255)
            {
                return borderBrush.Color;
            }

            if (current is Panel panel && panel.Background is ISolidColorBrush panelBrush && panelBrush.Color.A == 255)
            {
                return panelBrush.Color;
            }

            if (ReferenceEquals(current, stopAt)) break;
            current = current.GetVisualParent();
        }

        return null;
    }

    private static ContentPresenter Presenter(Button button)
    {
        var presenter = button.GetVisualDescendants()
            .OfType<ContentPresenter>()
            .FirstOrDefault(candidate => candidate.Name == "PART_ContentPresenter");

        Assert.NotNull(presenter);

        return presenter!;
    }

    private static uint ToRgb(Color color) =>
        ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
}
