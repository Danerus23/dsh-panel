using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DshPanel.Issue;
using DshPanel.Server;
using DshPanel.Shell;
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

    // ---------------------------------------------------------------- мелочи
    /// <summary>Корень репозитория — тот же способ, что у остальных проверок исходников.</summary>
    private static string SourceFile(params string[] parts)
    {
        var root = SourceStringsTests.FindRepositoryRoot(AppContext.BaseDirectory);

        Assert.False(string.IsNullOrEmpty(root), "не нашёл корень репозитория");

        return Path.Combine(new[] { root! }.Concat(parts).ToArray());
    }
}
