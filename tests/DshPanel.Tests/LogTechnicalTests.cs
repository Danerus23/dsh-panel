using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using DshPanel.Agents;
using DshPanel.Balance;
using DshPanel.Isolation;
using DshPanel.Issue;
using DshPanel.Server;
using DshPanel.Settings;
using DshPanel.Shell;
using DshPanel.Update;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// ЖУРНАЛ — ТЕХНИЧЕСКАЯ ГЛУБИНА И СТОРОЖ (t8, разбор — <c>_team\redesign\LOGGING-AUDIT.md</c> §7).
///
/// **Что здесь проверяется и почему именно это.** Владелец 29.11.2026 сказал: «сервер падает
/// без причины и непонятно, что чинить — это недоработка логов». Значит проверки делятся на три
/// группы, и каждая отвечает на свою половину беды:
/// * ФОРМАТ — строка события собирается по одному правилу (время с миллисекундами, уровень, код,
///   поля, слова), и кривое значение не рвёт её на две;
/// * МАСКА — личные данные не попадают НА ДИСК, а не «вычищаются при сборке отчёта»; сумма баланса
///   не маскируется, а не пишется вовсе (DEF-241);
/// * СТОРОЖ — операция дольше срока называет себя и снимает состояние, а не оставляет панель мёртвой.
///
/// **Почему маска проверяется и на диске, и по исходнику.** Чистую функцию <see cref="LogMask"/>
/// проверить прогоном легко; а вот «её ЗОВУТ при записи» — свойство писателя, и без прогона его
/// видно только по коду. Второй взгляд (скан <c>PanelLog.cs</c>) — это и есть мутационный сторож:
/// убери вызов маски из писателя — покраснеет здесь.
/// </summary>
public class LogTechnicalTests
{
    private static readonly DateTimeOffset At =
        new(2026, 11, 29, 18, 54, 57, 123, TimeSpan.FromHours(3));

    // ---------------------------------------------------------------- 1. формат

    /// <summary>
    /// СТРОКА СОБИРАЕТСЯ ПО ФОРМАТУ АУДИТА (§7.1): дата время.мс уровень код поля | слова.
    /// Сверяется ЦЕЛИКОМ, а не «содержит»: иначе порядок частей мог бы поехать незаметно.
    /// </summary>
    [Fact]
    public void Событие_собирается_строкой_аудита()
    {
        var line = LogEvent.Info(LogCode.ServerStartOk, "Сервер DSH поднят")
            .With("pid", 8123)
            .With("port", 3080)
            .With("dur", TimeSpan.FromMilliseconds(4211))
            .Format(At);

        Assert.Equal(
            "2026-11-29 18:54:57.123 I srv.start.ok pid=8123 port=3080 dur=4211ms | Сервер DSH поднят",
            line);
    }

    /// <summary>УРОВЕНЬ — ОДНА БУКВА, и три уровня различаются (иначе поле бесполезно).</summary>
    [Fact]
    public void Уровень_это_одна_буква()
    {
        Assert.Equal('I', LogEvent.Letter(LogLevel.Info));
        Assert.Equal('W', LogEvent.Letter(LogLevel.Warning));
        Assert.Equal('E', LogEvent.Letter(LogLevel.Error));
    }

    /// <summary>
    /// ЗНАЧЕНИЕ С ПРОБЕЛОМ — В КАВЫЧКАХ, КАВЫЧКА ВНУТРИ — ОДИНАРНАЯ, ПЕРЕВОД СТРОКИ — РАЗДЕЛИТЕЛЬ.
    /// Без этого одно событие стало бы двумя: журнал читают построчно.
    /// </summary>
    [Fact]
    public void Значение_не_рвёт_строку_и_не_ломает_кавычки()
    {
        var line = LogEvent.Error(LogCode.ServerStartFail, "не поднялся")
            .With("reason", "HTTP 403 \"нет входа\"\nвторая строка")
            .Format(At);

        Assert.DoesNotContain('\n', line);
        Assert.Contains("reason=\"HTTP 403 'нет входа' вторая строка\"", line, StringComparison.Ordinal);
        Assert.EndsWith(" | не поднялся", line, StringComparison.Ordinal);
    }

    /// <summary>ПУСТОЕ ПОЛЕ НЕ ПИШЕТСЯ: «ключ=» читается как ошибка, а не как «значения нет».</summary>
    [Fact]
    public void Пустое_поле_не_пишется()
    {
        var line = LogEvent.Info(LogCode.ServerProbe, "проба").With("pid", string.Empty).Format(At);

        Assert.DoesNotContain("pid=", line, StringComparison.Ordinal);
    }

    /// <summary>
    /// МЕТКУ ВРЕМЕНИ СТАВИТ ОДНА ДВЕРЬ: строка события уже с меткой, и вторая ей не ставится.
    /// Без этой проверки в журнале стояло бы «дата время дата время.мс».
    /// </summary>
    [Fact]
    public void Готовая_строка_события_не_получает_вторую_метку()
    {
        var stamped = LogEvent.Info(LogCode.PanelStart, "панель запущена").Format(At);

        Assert.True(PanelLog.HasStamp(stamped), "строка события не распознана как готовая");
        Assert.False(PanelLog.HasStamp("просто текст без метки"), "обычный текст принят за событие");
        Assert.False(PanelLog.HasStamp("2026-11-29 панель запущена"), "дата без времени принята за метку");
    }

    // ---------------------------------------------------------------- 2. маска

    /// <summary>
    /// ПУТЬ ПРОФИЛЯ ВНУТРИ СТРОКИ → «~». Именно внутри: журнал полон строк вида
    /// «рабочая папка сервера: C:\Users\кто-то\работа», и маска «строка начинается с пути» их не видит.
    /// </summary>
    [Fact]
    public void Маска_прячет_каталог_пользователя_внутри_строки()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.False(string.IsNullOrWhiteSpace(profile), "без профиля проверять нечего");

        var masked = LogMask.Line("рабочая папка сервера: " + profile + "\\работа");

        Assert.DoesNotContain(profile, masked, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("~\\работа", masked, StringComparison.Ordinal);
    }

    /// <summary>
    /// ТОКЕН ССЫЛКИ ВХОДА И КЛЮЧ МОДЕЛИ → «***» — на записи, а не только в отчёте.
    /// Короткое значение токена тоже маскируется: <c>token=probe</c> в проверках — тот же секрет.
    /// </summary>
    [Fact]
    public void Маска_прячет_токен_и_длинный_ключ()
    {
        var masked = LogMask.Line(
            "движок: http://127.0.0.1:3080/?token=probe key=sk-1234567890abcdefgh cookie: dsh=abc");

        Assert.DoesNotContain("probe", masked, StringComparison.Ordinal);
        Assert.DoesNotContain("sk-1234567890abcdefgh", masked, StringComparison.Ordinal);
        Assert.DoesNotContain("dsh=abc", masked, StringComparison.Ordinal);
        Assert.Contains("token=***", masked, StringComparison.Ordinal);
    }

    /// <summary>
    /// ПРИЗНАК НЕ ПУТАЕТСЯ С СЕКРЕТОМ: <c>key=found</c> обязан остаться читаемым — иначе разбор
    /// «ключа нет» превратится в «ключ=***» и потеряет смысл.
    /// </summary>
    [Fact]
    public void Маска_не_трогает_признак_ключа()
    {
        var masked = LogMask.Line("bal.fail agent=deepseek key=missing reason=no-key");

        Assert.Contains("key=missing", masked, StringComparison.Ordinal);
        Assert.Contains("reason=no-key", masked, StringComparison.Ordinal);
    }

    /// <summary>ЗАГОЛОВОК ЦЕЛИКОМ И АДРЕС ПОЧТЫ: ими работает движок и калитка телефона.</summary>
    [Fact]
    public void Маска_прячет_заголовок_и_почту()
    {
        // Заголовок маскируется ЦЕЛИКОМ до конца строки — значение и есть секрет.
        var header = LogMask.Line("Set-Cookie: dsh=SEKRET; Path=/");

        Assert.DoesNotContain("SEKRET", header, StringComparison.Ordinal);
        Assert.Contains("Set-Cookie: ***", header, StringComparison.OrdinalIgnoreCase);

        // Почта — отдельным правилом: в выводе движка бывает учётная запись.
        var mail = LogMask.Line("вошёл user@example.com");

        Assert.DoesNotContain("user@example.com", mail, StringComparison.Ordinal);
        Assert.Contains("***@***", mail, StringComparison.Ordinal);
    }

    /// <summary>ПЕРЕВОД СТРОКИ В ЖУРНАЛЕ — РАЗДЕЛИТЕЛЬ, А НЕ НОВАЯ СТРОКА (одно событие — одна строка).</summary>
    [Fact]
    public void Маска_сводит_строку_в_одну()
    {
        var masked = LogMask.Line("первая\r\nвторая\nтретья");

        Assert.DoesNotContain('\n', masked);
        Assert.DoesNotContain('\r', masked);
        Assert.Equal("первая · вторая третья", masked);
    }

    /// <summary>
    /// ОТЧЁТ ЧИСТИТ ТОЙ ЖЕ ДВЕРЬЮ. Двух реализаций чистки быть не должно: разойдясь, они дали бы
    /// две правды об одном — и одна из них однажды оказалась бы дырой (DEF-241).
    /// </summary>
    [Fact]
    public void Отчёт_чистит_той_же_маской()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var raw = "ссылка http://127.0.0.1:3080/?token=SECRET " + profile + "\\работа";

        Assert.Equal(LogMask.Line(raw), IssueReport.Clean(raw));
    }

    /// <summary>
    /// МАСКА СТОИТ В САМОЙ ДВЕРИ ЗАПИСИ. Это не «стиль»: 282 вызова пишут строки и не знают про
    /// личные данные. Мутация «убрать вызов маски из писателя» обязана валить эту проверку.
    /// </summary>
    [Fact]
    public void Журнал_маскирует_на_записи()
    {
        var code = File.ReadAllText(SourceFile("src", "DshPanel", "Shell", "PanelLog.cs"));

        Assert.Contains("LogMask.Line(line)", code, StringComparison.Ordinal);
        // Событие идёт ТОЙ ЖЕ дверью, что и текст: один разбор метки, одна маска, один файл.
        Assert.Contains("Write(item.Format(", code, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- 3. сторож

    /// <summary>
    /// СРОК ИСТЁК: строка со словами и числами, состояние СНЯТО (проверка смотрит, что сброс вызван
    /// ДО строки), и повторный осмотр ничего не добавляет.
    /// </summary>
    [Fact]
    public void Сторож_по_сроку_пишет_и_снимает()
    {
        var log = new List<string>();
        var resets = 0;
        var start = At;

        var watch = OperationWatch.ForTest(
            "srv.start", "подъём сервера", TimeSpan.FromSeconds(240), log.Add,
            onTimeout: () => resets++, clock: () => start);

        watch.Check(start.AddSeconds(239));
        Assert.Empty(log);
        Assert.Equal(0, resets);

        watch.Check(start.AddSeconds(241));

        Assert.Equal(1, resets);
        Assert.Single(log);
        Assert.Contains("wd.timeout", log[0], StringComparison.Ordinal);
        Assert.Contains("state=reset", log[0], StringComparison.Ordinal);
        Assert.Contains("op=srv.start", log[0], StringComparison.Ordinal);
        Assert.Contains("limit=240000ms", log[0], StringComparison.Ordinal);
        Assert.Contains("сторож:", log[0], StringComparison.Ordinal);
        Assert.Contains("240 с истёк", log[0], StringComparison.Ordinal);
        Assert.Contains("состояние сброшено", log[0], StringComparison.Ordinal);

        // ВТОРОЙ ОСМОТР ПОСЛЕ СРАБАТЫВАНИЯ — МОЛЧИТ: «сказали один раз» держится флагом.
        watch.Check(start.AddSeconds(300));
        Assert.Single(log);
    }

    /// <summary>
    /// МЕДЛЕННАЯ ОПЕРАЦИЯ НЕ СНИМАЕТСЯ: копию и накат убивать нельзя — недописанный архив хуже
    /// медленного. Строка `wd.slow` есть, сброса нет, `wd.timeout` нет.
    /// </summary>
    [Fact]
    public void Сторож_медленный_не_снимает()
    {
        var log = new List<string>();
        var resets = 0;
        var start = At;

        var watch = OperationWatch.ForTest(
            "bk.copy", "снятие копии", TimeSpan.FromMinutes(30), log.Add,
            onTimeout: () => resets++, slowAfter: TimeSpan.FromMinutes(10), clock: () => start);

        watch.Check(start.AddMinutes(11));

        Assert.Equal(0, resets);
        Assert.Single(log);
        Assert.Contains("wd.slow", log[0], StringComparison.Ordinal);
        Assert.Contains("state=running", log[0], StringComparison.Ordinal);
        Assert.Contains("операция продолжается", log[0], StringComparison.Ordinal);

        // До жёсткого срока копия так и не снята — тогда уже снимается сторожем.
        watch.Check(start.AddMinutes(31));

        Assert.Equal(1, resets);
        Assert.Equal(2, log.Count);
        Assert.Contains("wd.timeout", log[1], StringComparison.Ordinal);
    }

    /// <summary>ОПЕРАЦИЯ КОНЧИЛАСЬ СВОИМ ХОДОМ — сторож больше не пишет и ничего не снимает.</summary>
    [Fact]
    public void Сторож_после_конца_работы_молчит()
    {
        var log = new List<string>();
        var resets = 0;
        var start = At;

        var watch = OperationWatch.ForTest(
            "bal.refresh", "запрос баланса", TimeSpan.FromSeconds(25), log.Add,
            onTimeout: () => resets++, clock: () => start);

        watch.Complete();
        watch.Check(start.AddSeconds(60));

        Assert.Empty(log);
        Assert.Equal(0, resets);
    }

    // ---------------------------------------------------------------- 4. улики вывода движка

    /// <summary>
    /// УЛИКА vs ШУМ: строка отказа — улика, обычная болтовня — нет. От этого зависит, растёт ли
    /// журнал панели вдвое (аудит §7.4) и остаётся ли в нём причина падения.
    /// </summary>
    [Theory]
    [InlineData("Error: listen EADDRINUSE: address already in use 127.0.0.1:3080", true)]
    [InlineData("[deepseek-account] request failed … status: 403", true)]
    [InlineData("UnhandledPromiseRejection: boom", true)]
    [InlineData("info: heartbeat ok", false)]
    [InlineData("", false)]
    public void Улика_вывода_движка_видна_по_признаку(string line, bool evidence)
    {
        Assert.Equal(evidence, EngineLineFilter.IsEvidence(line));
    }

    // ---------------------------------------------------------------- 5. сервер: подставной процесс

    /// <summary>
    /// ПАДЕНИЕ ПОДСТАВНОГО СЕРВЕРА ПИШЕТСЯ СОБЫТИЕМ (а не только человеческой строкой):
    /// код выхода, «сам/панелью», хвост. Процесс — настоящий <c>cmd /c … exit 7</c>: через живой
    /// движок такого не проверить, панель сама собирает его командную строку.
    /// </summary>
    [Fact]
    public void Падение_подставного_сервера_пишется_событием()
    {
        var root = TempRoots.For("log-t8-crash");

        try
        {
            Directory.CreateDirectory(root);

            var logged = new List<string>();

            using var controller = new ServerController(
                root,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                clock: () => At);

            controller.JournalEngineExit(4242, exitCode: 7, stoppedByPanel: false,
                tail: new[] { "Error: boom" });

            string[] lines;
            lock (logged) lines = logged.ToArray();

            var exit = Assert.Single(lines, line => line.Contains("srv.exit.self", StringComparison.Ordinal));

            Assert.Contains("pid=4242", exit, StringComparison.Ordinal);
            Assert.Contains("code=7", exit, StringComparison.Ordinal);
            Assert.Contains("code-kind=value", exit, StringComparison.Ordinal);
            Assert.Contains("tail=1", exit, StringComparison.Ordinal);
            Assert.Contains("| сервер DSH завершился сам", exit, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>ОСТАНОВКА ПАНЕЛЬЮ — ДРУГОЕ СОБЫТИЕ: «упал сам» и «остановил» обязаны различаться кодом.</summary>
    [Fact]
    public void Остановка_панелью_пишется_своим_событием()
    {
        var root = TempRoots.For("log-t8-stop");

        try
        {
            Directory.CreateDirectory(root);

            var logged = new List<string>();

            using var controller = new ServerController(
                root,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                clock: () => At);

            controller.JournalEngineExit(4242, exitCode: null, stoppedByPanel: true);

            string[] lines;
            lock (logged) lines = logged.ToArray();

            var exit = Assert.Single(lines, line => line.Contains("srv.exit.by-panel", StringComparison.Ordinal));

            Assert.Contains("code=absent", exit, StringComparison.Ordinal);
            Assert.Contains("| сервер DSH остановлен панелью", exit, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---------------------------------------------------------------- 6. деньги не пишутся

    /// <summary>
    /// СУММА БАЛАНСА В ЖУРНАЛ НЕ ПОПАДАЕТ ВООБЩЕ (DEF-241). Проверка сторожит ИСХОДНИК: поля
    /// суммы (<c>Result.Summary</c>, <c>Result.Total</c>) в цепочке события появиться не могут.
    /// Мутация «вернуть сумму в строку баланса» обязана валить эту проверку.
    /// </summary>
    [Fact]
    public void Баланс_пишется_без_суммы()
    {
        var code = File.ReadAllText(SourceFile("src", "DshPanel", "Balance", "BalanceController.cs"));

        Assert.Contains("LogCode.BalanceOk", code, StringComparison.Ordinal);
        Assert.Contains("LogCode.BalanceFail", code, StringComparison.Ordinal);
        Assert.Contains("LogCode.BalanceLow", code, StringComparison.Ordinal);

        // В событиях баланса нет ни суммы, ни итога: .With(...) с Summary/Total — дефект.
        var money = Regex.Matches(code, @"\.With\(\s*""[a-z\-]+""\s*,[^)]*(Summary|Total)", RegexOptions.IgnoreCase);

        Assert.True(
            money.Count == 0,
            "в событие баланса попадает сумма: " + string.Join("; ", money.Select(m => m.Value)));

        // И старой строки «баланс: <сумма>» в коде больше нет.
        Assert.DoesNotContain("BalanceLogFormat", code, StringComparison.Ordinal);
    }

    /// <summary>
    /// ШАПКА ЗАПУСКА СУЩЕСТВУЕТ И ПИШЕТСЯ ПАНЕЛЬЮ (DEF-242): без неё отчёт не отвечает на «какая
    /// версия и какой режим». И выход — тоже событием, со временем работы.
    /// </summary>
    [Fact]
    public void Панель_пишет_шапку_запуска_и_выход()
    {
        var app = File.ReadAllText(SourceFile("src", "DshPanel", "App.axaml.cs"));
        var shell = File.ReadAllText(SourceFile("src", "DshPanel", "Shell", "PanelShell.cs"));

        Assert.Contains("LogCode.PanelStart", app, StringComparison.Ordinal);
        Assert.Contains("LogCode.PanelExit", shell, StringComparison.Ordinal);
    }

    /// <summary>
    /// ВЫВОД ДВИЖКА НЕ ЗАБИВАЕТ ЖУРНАЛ ПАНЕЛИ: в писателе стоит фильтр улик и счётчик свёрнутого.
    /// Мутация «писать каждую строку» валит эту проверку (и рост журнала возвращается).
    /// </summary>
    [Fact]
    public void Вывод_движка_идёт_в_журнал_только_уликой()
    {
        var code = File.ReadAllText(SourceFile("src", "DshPanel", "Server", "ServerController.cs"));

        Assert.Contains("EngineLineFilter.IsEvidence", code, StringComparison.Ordinal);
        Assert.Contains("LogCode.ServerOutputBulk", code, StringComparison.Ordinal);
    }

    /// <summary>
    /// ФАЙЛ ВЫВОДА ДВИЖКА ПИШЕТСЯ С ДАТОЙ (DEF-243). Без даты файл, переживший полночь или
    /// перезапуск панели, нельзя сопоставить ни с одним другим событием — а он для того и живёт.
    /// </summary>
    /// <summary>
    /// ОШИБКА ФОНОВОЙ ОПЕРАЦИИ ОКНА НЕ ГЛОТАЕТСЯ (DEF-245): у работы есть `try/catch`, и отказ
    /// уходит строкой `ui.op.fail`. Раньше `Task.Run(work)` падал в никуда — «нажал и ничего
    /// не произошло» было нечем объяснить.
    /// </summary>
    [Fact]
    public void Ошибка_фоновой_операции_не_глотается()
    {
        var code = File.ReadAllText(SourceFile("src", "DshPanel", "Views", "MainWindow.axaml.cs"));

        Assert.Contains("LogCode.UiOperationFailed", code, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- 7. падение панели (DEF-244)

    /// <summary>
    /// ПАДЕНИЕ ПАНЕЛИ ОСТАВЛЯЕТ СТРОКУ `panel.fatal` (DEF-244): строка называет, ГДЕ случилось
    /// (appdomain/task/dispatcher), тип исключения и его слова; пишется перед смертью процесса,
    /// а не вместо неё. Мутация «убрать обработчик» роняет соседнюю проверку «Три_двери_...».
    /// </summary>
    [Fact]
    public void Обработчик_необработанного_пишет_panel_fatal()
    {
        var line = App.FatalLine("appdomain", new InvalidOperationException("boom"), At);

        Assert.Contains(" E panel.fatal ", line, StringComparison.Ordinal);
        Assert.Contains("where=appdomain", line, StringComparison.Ordinal);
        Assert.Contains("ex=InvalidOperationException", line, StringComparison.Ordinal);
        Assert.Contains("msg=boom", line, StringComparison.Ordinal);

        // Исключения нет — поле не пустое, а честно «неизвестно».
        Assert.Contains("ex=unknown", App.FatalLine("task", null, At), StringComparison.Ordinal);

        // Дверь писателя: строка уходит в переданный журнал целиком.
        var written = new List<string>();
        App.WriteFatal(written.Add, "dispatcher", new ArgumentException("bad"));
        var single = Assert.Single(written);
        Assert.Contains("panel.fatal", single, StringComparison.Ordinal);
        Assert.Contains("where=dispatcher", single, StringComparison.Ordinal);

        // И это не «формат есть, а подключения нет»: все три двери подписаны в StartPanel.
        // Мутация «убрать обработчик» обязана уронить ИМЕННО эту проверку.
        var app = File.ReadAllText(SourceFile("src", "DshPanel", "App.axaml.cs"));
        Assert.Contains("AppDomain.CurrentDomain.UnhandledException", app, StringComparison.Ordinal);
        Assert.Contains("TaskScheduler.UnobservedTaskException", app, StringComparison.Ordinal);
        // Диспетчер — ТОЛЬКО через дверь UiThread (прямой Dispatcher.UIThread запрещён её сторожем).
        Assert.Contains("UiThread.Capture()", app, StringComparison.Ordinal);
        Assert.Contains("dispatcher.UnhandledException +=", app, StringComparison.Ordinal);
        Assert.Contains("InstallFatalHandlers(log)", app, StringComparison.Ordinal);
    }

    /// <summary>
    /// ТРИ ДВЕРИ ПАДЕНИЯ ПОДКЛЮЧЕНЫ В StartPanel (DEF-244): домен, необслуженная задача и
    /// диспетчер. Проверка по исходнику — мутация «убрать обработчик» обязана её уронить.
    /// </summary>
    [Fact]
    public void Три_двери_падения_подключены_в_StartPanel()
    {
        var app = File.ReadAllText(SourceFile("src", "DshPanel", "App.axaml.cs"));

        Assert.Contains("AppDomain.CurrentDomain.UnhandledException", app, StringComparison.Ordinal);
        Assert.Contains("TaskScheduler.UnobservedTaskException", app, StringComparison.Ordinal);
        Assert.Contains("UiThread.Capture()", app, StringComparison.Ordinal);
        Assert.Contains("dispatcher.UnhandledException +=", app, StringComparison.Ordinal);
        Assert.Contains("InstallFatalHandlers(log)", app, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- 8. сторож у операций (DEF-246)

    /// <summary>
    /// СТОРОЖ БАЛАНСА СНИМАЕТ ЗАНЯТОСТЬ ПО СРОКУ (DEF-246, аудит §7.5: 25 с / 10 с): подставной
    /// клиент стоит дольше срока — окно оживает (Busy=false), в журнале wd.timeout op=bal.refresh
    /// state=reset, и до срока было wd.slow. Мутация «убрать сторожа из BalanceController» красная.
    /// </summary>
    [Fact]
    public void Сторож_баланса_снимает_занятость_по_сроку()
    {
        var root = TempRoots.For("log-t8-balance");

        try
        {
            Directory.CreateDirectory(root);
            var credentials = Path.Combine(root, ".credentials.yaml");
            File.WriteAllText(credentials, "DEEPSEEK_API_KEY: sk-test-0000000000000000\n");

            var logged = new List<string>();
            using var client = new BlockingBalanceClient();
            using var controller = new BalanceController(
                client,
                credentials,
                () => new PanelSettings(),
                allowed: true,
                clock: () => At,
                dispatch: action => action(),
                log: line => { lock (logged) logged.Add(line); },
                notify: (_, _, _) => { },
                operationLimit: TimeSpan.FromMilliseconds(120),
                slowAfter: TimeSpan.FromMilliseconds(60));

            controller.Refresh();

            var until = DateTime.UtcNow.AddSeconds(10);
            while (controller.Busy && DateTime.UtcNow < until) Thread.Sleep(10);

            Assert.False(controller.Busy, "сторож не снял занятость баланса по сроку");

            string[] lines;
            lock (logged) lines = logged.ToArray();

            var timeout = Assert.Single(lines, line => line.Contains("wd.timeout", StringComparison.Ordinal));
            Assert.Contains("op=bal.refresh", timeout, StringComparison.Ordinal);
            Assert.Contains("state=reset", timeout, StringComparison.Ordinal);
            Assert.Contains(lines, line => line.Contains("wd.slow", StringComparison.Ordinal));

            client.Release();
            Assert.True(client.WaitFinished(TimeSpan.FromSeconds(5)), "подставной клиент не отпущен");
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    /// <summary>
    /// СТОРОЖ ПРОВЕРКИ ОБНОВЛЕНИЙ СНИМАЕТ ЗАНЯТОСТЬ ПО СРОКУ (DEF-246, аудит §7.5: 30 с / 10 с):
    /// подставной клиент стоит дольше срока — Busy=false, в журнале wd.timeout op=upd.check state=reset.
    ///
    /// **DEF-346: ЧАСЫ СТОРОЖА — ИНЪЕКЦИОННЫЕ (образец DEF-197/t10).** `UpdateController` передаёт
    /// свой `_clock` в `OperationWatch.Start`, поэтому срок считает ПОДСТАВНОЕ время, а проверка
    /// двигает его сама: `start` → +600 мс (дольше slowAfter 500 мс, короче срока 30 с) → +31 с
    /// (дольше срока). Срок взят БОЛЬШИМ (30 с, как штатный), чтобы РЕАЛЬНЫЕ часы его за время
    /// проверки не достигли: тогда снятие `clock: _clock` (мутация H5) гарантированно красное
    /// (ждём Busy=false 10 с — системное время до 30 с не доходит), а подставные +31 с — зелёные.
    /// Таймер сторожа лишь доставляет осмотр; реальные 120 мс таймеры больше не решают, «истёк ли
    /// срок». Под нагрузкой ждём НАБЛЮДАЕМЫЕ факты (строку wd.slow, затем Busy=false и строку
    /// wd.timeout) с запасом 10 с; утверждения прежние и не ослаблены: тот же единственный
    /// wd.timeout с op=upd.check/state=reset, wd.slow до срока и занятость.
    ///
    /// Мутация H5 «вернуть реальные таймеры» (убрать `clock: _clock` из `UpdateController`) — красная:
    /// сторож считал бы системное время, подставные +31 с его не касаются, срока нет.
    /// </summary>
    [Fact]
    public void Сторож_проверки_обновлений_снимает_занятость_по_сроку()
    {
        var logged = new List<string>();
        var start = At;
        var now = start;
        using var client = new BlockingUpdateClient();
        using var controller = new UpdateController(
            client,
            () => new PanelSettings(),
            () => "ru",
            () => "2.0.0",
            allowed: true,
            clock: () => now,
            dispatch: action => action(),
            log: line => { lock (logged) logged.Add(line); },
            remember: _ => { },
            rememberCheckedAt: _ => { },
            isolatedRun: false,
            rememberAttempt: _ => { },
            operationLimit: TimeSpan.FromSeconds(30),
            slowAfter: TimeSpan.FromMilliseconds(500));

        string[] Lines()
        {
            lock (logged) return logged.ToArray();
        }

        controller.Check();

        Assert.True(controller.Busy, "проверка не началась: занятость обязана встать до возврата");

        // МЕДЛЕННО, НО В СРОКЕ: +600 мс — дольше slowAfter (500 мс), короче срока (30 с).
        now = start.AddMilliseconds(600);

        var until = DateTime.UtcNow.AddSeconds(10);
        while (!Lines().Any(line => line.Contains("wd.slow", StringComparison.Ordinal)) && DateTime.UtcNow < until)
            Thread.Sleep(10);

        Assert.Contains(Lines(), line => line.Contains("wd.slow", StringComparison.Ordinal));
        Assert.True(controller.Busy, "wd.slow не снимает занятость — окно ещё ждёт");
        Assert.DoesNotContain(Lines(), line => line.Contains("wd.timeout", StringComparison.Ordinal));

        // СРОК ИСТЁК: +31 с — дольше срока (30 с).
        now = start.AddSeconds(31);

        until = DateTime.UtcNow.AddSeconds(10);
        while (controller.Busy && DateTime.UtcNow < until) Thread.Sleep(10);

        Assert.False(controller.Busy, "сторож не снял занятость проверки обновлений по сроку");

        string[] lines;
        lock (logged) lines = logged.ToArray();

        var timeout = Assert.Single(lines, line => line.Contains("wd.timeout", StringComparison.Ordinal));
        Assert.Contains("op=upd.check", timeout, StringComparison.Ordinal);
        Assert.Contains("state=reset", timeout, StringComparison.Ordinal);
        Assert.Contains(lines, line => line.Contains("wd.slow", StringComparison.Ordinal));

        client.Release();
    }

    /// <summary>
    /// КОПИЯ — ТОЛЬКО wd.slow, БЕЗ СНЯТИЯ (DEF-246, аудит §7.5: 30 мин): в контроллере стоит
    /// StartSlow, жёсткого срока нет. Мутация «убрать сторож копии» красная.
    /// </summary>
    [Fact]
    public void Сторож_копии_только_предупреждает()
    {
        var code = File.ReadAllText(SourceFile("src", "DshPanel", "Backup", "BackupController.cs"));

        Assert.Contains(
            "OperationWatch.StartSlow(\"bk.copy\", \"снятие копии\", TimeSpan.FromMinutes(30), _log)",
            code,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// НАКАТ — ТОЛЬКО wd.slow, БЕЗ СНЯТИЯ (DEF-246, аудит §7.5: 15 мин): в контроллере стоит
    /// StartSlow, жёсткого срока нет. Мутация «убрать сторож наката» красная.
    /// </summary>
    [Fact]
    public void Сторож_наката_только_предупреждает()
    {
        var code = File.ReadAllText(SourceFile("src", "DshPanel", "Backup", "BackupController.cs"));

        Assert.Contains(
            "OperationWatch.StartSlow(\"bk.restore\", \"накат копии\", TimeSpan.FromMinutes(15), _log)",
            code,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// СТОРОЖ ТОЛЬКО ВНИМАНИЕМ (StartSlow, DEF-246): у копии/наката срока нет — после slowAfter
    /// одна строка wd.slow, ни wd.timeout, ни снятия даже через много времени; сказано один раз.
    /// </summary>
    [Fact]
    public void Сторож_медленный_без_срока_не_снимает()
    {
        var log = new List<string>();
        var start = At;

        using var watch = OperationWatch.ForTestSlow(
            "bk.copy", "снятие копии", TimeSpan.FromMinutes(30), log.Add, clock: () => start);

        watch.Check(start.AddMinutes(31));

        var line = Assert.Single(log);
        Assert.Contains("wd.slow", line, StringComparison.Ordinal);
        Assert.Contains("op=bk.copy", line, StringComparison.Ordinal);
        Assert.Contains("state=running", line, StringComparison.Ordinal);
        Assert.DoesNotContain("wd.timeout", line, StringComparison.Ordinal);
        Assert.False(watch.TimedOut);

        // Второй осмотр после сказанного — молчит: «сказали один раз» держится флагом.
        watch.Check(start.AddMinutes(120));
        Assert.Single(log);
    }

    /// <summary>
    /// УЗЕЛ ПОЛУЧАЕТ ОТЧЁТ О ФАТАЛЬНОЙ ОШИБКЕ (DEF-094): NODE_OPTIONS=--report-on-fatalerror
    /// --report-directory=<state>\node-reports — каталог ПОД state прогона, не каталог владельца;
    /// без права (state пуст) NODE_OPTIONS не ставится. Живой report не провоцируется — граница названа.
    /// </summary>
    [Fact]
    public void Окружение_узла_получает_отчёт_о_падении()
    {
        var state = Path.Combine(Path.GetTempPath(), "dsh-t8-node-report");
        var options = ServerController.NodeOptionsFor(state);

        Assert.Contains("--report-on-fatalerror", options, StringComparison.Ordinal);
        Assert.Contains(
            "--report-directory=\"" + Path.Combine(state, "node-reports") + "\"",
            options,
            StringComparison.Ordinal);
        Assert.Equal(string.Empty, ServerController.NodeOptionsFor(string.Empty));

        // И это не «написано, но не подключено»: окружение узла получает именно эти доводы.
        var code = File.ReadAllText(SourceFile("src", "DshPanel", "Server", "ServerController.cs"));
        Assert.Contains("start.Environment[\"NODE_OPTIONS\"]", code, StringComparison.Ordinal);
        Assert.Contains("NodeOptionsFor(logsDirectory)", code, StringComparison.Ordinal);
    }

    /// <summary>
    /// ЖИВАЯ ПРОВЕРКА ОКРУЖЕНИЯ, НЕ ПАДЕНИЯ (DEF-094): подставной «движок» — настоящий node
    /// в своём временном корне — пишет process.env.NODE_OPTIONS в файл; доводы отчёта дошли до
    /// узла-движка через хост. Сам fatal-report НЕ провоцируется: это названная граница.
    /// </summary>
    [Fact]
    public void Подставной_движок_видит_отчёт_в_окружении()
    {
        var node = DshEngine.FindNode();
        if (node is null) Assert.Skip("на машине нет Node — окружение узла нечем проверить");

        var root = TempRoots.For("log-t8-node-env");
        var paths = AppPaths.Under(root);

        try
        {
            Directory.CreateDirectory(root);

            var seen = Path.Combine(root, "node-options.txt");
            var stub = Path.Combine(root, "stub.js");
            File.WriteAllText(stub,
                "require('node:fs').writeFileSync(" + System.Text.Json.JsonSerializer.Serialize(seen)
                + ", process.env.NODE_OPTIONS || '');\nsetInterval(() => {}, 1000);\n");

            var logged = new List<string>();
            using var controller = new ServerController(
                paths.DshHome,
                () => root,
                line => { lock (logged) logged.Add(line); },
                mayOccupyOwnerPort: false,
                files: ServerStateFiles.Under(paths, line => { lock (logged) logged.Add(line); }),
                clock: () => At,
                allowParallelStart: true);

            Assert.True(
                controller.TryStartProcess(new DshEngine(node!, stub), FreePort.Find(), root, out var error),
                $"подставной движок не запустился: {error}");

            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!File.Exists(seen) && DateTime.UtcNow < deadline) Thread.Sleep(50);

            Assert.True(File.Exists(seen), "подставной движок не записал NODE_OPTIONS");
            var options = File.ReadAllText(seen);
            Assert.Contains("--report-on-fatalerror", options, StringComparison.Ordinal);
            Assert.Contains(
                "--report-directory=\"" + Path.Combine(paths.StateDir, "node-reports") + "\"",
                options,
                StringComparison.Ordinal);
        }
        finally
        {
            KillEngineProcesses(paths.StateDir);
            TempRoots.Remove(root);
        }
    }

    // ---------------------------------------------------------------- мелочи
    /// <summary>Корень репозитория — тот же способ, что у остальных проверок исходников.</summary>
    private static string SourceFile(params string[] parts)
    {
        var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);

        Assert.False(string.IsNullOrEmpty(root), "не нашёл корень репозитория");

        return Path.Combine(new[] { root! }.Concat(parts).ToArray());
    }
    /// <summary>Подставной клиент баланса: стоит до команды, чтобы сторож успел сработать.</summary>
    private sealed class BlockingBalanceClient : IBalanceClient, IDisposable
    {
        private readonly ManualResetEventSlim _release = new(false);
        private readonly ManualResetEventSlim _finished = new(false);

        public void Release() => _release.Set();

        public bool WaitFinished(TimeSpan limit) => _finished.Wait(limit);

        public BalanceResult Query(AgentProfile agent, string key, DateTimeOffset now)
        {
            try
            {
                _release.Wait(TimeSpan.FromSeconds(10));
                return new BalanceResult(true, true, 1m, "CNY", "1.00 CNY", string.Empty, string.Empty, now, agent.Id);
            }
            finally
            {
                _finished.Set();
            }
        }

        public void Dispose()
        {
            _release.Dispose();
            _finished.Dispose();
        }
    }

    /// <summary>Подставной клиент обновлений: стоит до команды, чтобы сторож успел сработать.</summary>
    private sealed class BlockingUpdateClient : IUpdateClient, IDisposable
    {
        private readonly ManualResetEventSlim _release = new(false);

        public void Release() => _release.Set();

        public UpdateRelease Latest(string language, DateTimeOffset now)
        {
            _release.Wait(TimeSpan.FromSeconds(10));
            return UpdateRelease.Failed("стоп", now);
        }

        public void Dispose() => _release.Dispose();
    }

    /// <summary>Уборка подставного движка: движок и хост — по номерам из имён файлов состояния.</summary>
    private static void KillEngineProcesses(string stateDir)
    {
        if (!Directory.Exists(stateDir)) return;

        foreach (var file in Directory.GetFiles(stateDir, EngineStderrLog.NamePrefix + "*.log"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var dash = name.IndexOf('-', StringComparison.Ordinal);
            if (dash >= 0 && int.TryParse(name[(dash + 1)..], out var pid)) Kill(pid);
        }

        foreach (var file in Directory.GetFiles(stateDir, EngineHostScript.HandshakePrefix + "*.txt"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (int.TryParse(name[EngineHostScript.HandshakePrefix.Length..], out var pid)) Kill(pid);
        }
    }

    private static void Kill(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
        catch
        {
            // Процесса уже нет — цель достигнута.
        }
    }
}
