using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using DshPanel.Agents;
using DshPanel.Balance;
using DshPanel.Localization;
using DshPanel.Settings;
using DshPanel.Shell;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// БАЛАНС ПО АККАУНТУ — ОСНОВНОЙ ПУТЬ, КЛЮЧ — ЗАПАСНОЙ (t16, решение владельца 16.11.2026;
/// замер формы — `_team\debt-balance\balance-measurement.md`).
///
/// Проверяется без сети и без данных владельца: аккаунт — подставной <see cref="IBalanceAccount"/>,
/// ключ — подставной <see cref="IBalanceClient"/>, форма провода — свой сокет на петле со
/// СИНТЕТИЧЕСКОЙ ссылкой и cookie. `account/getBalance` отвечает по замеру t1:
/// `null` | `{status:"failed"}` | `{status:"ready", value:[…], bonusWallets:[…]}`.
/// </summary>
public class BalanceAccountTests
{
    private sealed class FakeKeyClient : IBalanceClient
    {
        public BalanceResult? Next { get; set; }

        public int Calls { get; private set; }

        public List<string> Keys { get; } = new();

        public BalanceResult Query(AgentProfile agent, string key, DateTimeOffset now)
        {
            Calls++;
            Keys.Add(key);

            return Next ?? new BalanceResult(
                true, true, 12.34m, "CNY", "12.34 CNY", "пополнено 12.34", string.Empty, now, agent.Id);
        }
    }

    private sealed class FakeAccount : IBalanceAccount
    {
        public Func<AgentProfile, DateTimeOffset, BalanceAccountAnswer>? Answer { get; set; }

        public int Calls { get; private set; }

        /// <summary>Дверь, на которой держится «недоступный аккаунт» в проверке срока.</summary>
        public ManualResetEventSlim? Gate { get; set; }

        /// <summary>СИГНАЛ «ПОЗДНИЙ ОТВЕТ ДОШЁЛ» (DEF-350): проверка ждёт факт ответа, а не спит 200 мс.</summary>
        public ManualResetEventSlim? Answered { get; set; }

        public BalanceAccountAnswer Query(AgentProfile agent, DateTimeOffset now)
        {
            Calls++;
            Gate?.Wait(TimeSpan.FromSeconds(30));
            Answered?.Set();

            return Answer?.Invoke(agent, now) ?? BalanceAccountAnswer.SignedOut();
        }
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static string Ready(double cny, double bonus = 0)
    {
        var wallet = "{\"currency\":\"CNY\",\"balance\":\"" + cny.ToString("0.00", CultureInfo.InvariantCulture) + "\"}";
        var bonusWallet = "{\"currency\":\"CNY\",\"balance\":\"" + bonus.ToString("0.00", CultureInfo.InvariantCulture) + "\"}";

        return "{\"type\":\"server-response\",\"rpcId\":\"r\",\"result\":{\"ok\":true,\"value\":{\"status\":\"ready\",\"value\":["
            + wallet + "],\"bonusWallets\":[" + bonusWallet + "]}}}";
    }

    private static string Wire(string valueJson) =>
        "{\"type\":\"server-response\",\"rpcId\":\"r\",\"result\":{\"ok\":true,\"value\":" + valueJson + "}}";

    private static string Credentials(string root, string key)
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, ".credentials.yaml");
        File.WriteAllText(path, "version: 1\nrefs:\n  " + AgentCatalog.DeepSeek.KeyName + ": " + key + "\n");
        return path;
    }

    private static BalanceController Controller(
        FakeKeyClient key,
        IBalanceAccount account,
        string credentialsPath,
        TimeSpan? accountTimeout = null)
    {
        var settings = new PanelSettings
        {
            ActiveAgent = AgentCatalog.DefaultId,
            BalanceAutoRefresh = false,
        };

        return new BalanceController(
            key,
            credentialsPath,
            () => settings,
            allowed: true,
            clock: () => Now,
            dispatch: action => action(),
            log: _ => { },
            notify: (_, _, _) => { },
            account: account,
            accountTimeout: accountTimeout ?? TimeSpan.FromMilliseconds(80),
            entryLink: () => string.Empty);
    }

    private static void WaitDone(BalanceController controller) =>
        Assert.True(SpinWait.SpinUntil(() => !controller.Busy, 5000), "ответ баланса не дошёл");

    // ---- выбор источника -------------------------------------------------------------

    [Fact]
    public void Аккаунт_основной_даёт_сумму_и_подпись_а_ключ_не_читается()
    {
        var root = TempRoots.For("balance-account-primary");
        var key = new FakeKeyClient { Next = BalanceResult.Failed("ключ не должен читаться", AgentCatalog.DefaultId, Now) };
        var account = new FakeAccount
        {
            Answer = (_, _) => new BalanceAccountAnswer(
                BalanceAccountState.Ready, 15.34m, "CNY", "15.34 CNY", string.Empty),
        };

        try
        {
            Directory.CreateDirectory(root);

            using var controller = Controller(key, account, Path.Combine(root, ".credentials.yaml"));
            controller.Refresh();
            WaitDone(controller);

            Assert.True(controller.Result.Ok, "аккаунт ответил готовым — показывать нечего? " + controller.Result.Error);
            Assert.Equal(BalanceSource.Account, controller.Result.Source);
            Assert.Equal(15.34m, controller.Result.Total);
            Assert.Equal("15.34 CNY", controller.Result.Summary);
            Assert.Equal("15.34 CNY", controller.StatusText);
            Assert.Contains(PanelStrings.BalanceSourceAccount, controller.DetailText, StringComparison.Ordinal);
            Assert.DoesNotContain(PanelStrings.BalanceSourceKey, controller.DetailText, StringComparison.Ordinal);
            Assert.Equal(0, key.Calls);
            Assert.Equal(1, account.Calls);
            Assert.Equal(BalanceFace.Loaded, BalanceRows.Face(true, controller.Result, false, 0m));
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    [Fact]
    public void Нет_входа_в_аккаунт_берём_ключ_и_видно_по_ключу()
    {
        var root = TempRoots.For("balance-account-key");
        const string secret = "sk-balance-account-test-key";

        try
        {
            var credentials = Credentials(root, secret);
            var account = new FakeAccount { Answer = (_, _) => BalanceAccountAnswer.SignedOut() };
            var key = new FakeKeyClient();

            using var controller = Controller(key, account, credentials);
            controller.Refresh();
            WaitDone(controller);

            Assert.True(controller.Result.Ok, controller.Result.Error);
            Assert.Equal(BalanceSource.Key, controller.Result.Source);
            Assert.Equal(1, key.Calls);
            Assert.Equal(secret, Assert.Single(key.Keys));
            Assert.Equal("12.34 CNY", controller.StatusText);
            Assert.Contains(PanelStrings.BalanceSourceKey, controller.DetailText, StringComparison.Ordinal);
            Assert.DoesNotContain(PanelStrings.BalanceSourceAccount, controller.DetailText, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, controller.DetailText, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    [Fact]
    public void Аккаунт_отказал_берём_ключ()
    {
        var root = TempRoots.For("balance-account-failed");
        const string secret = "sk-balance-account-failed-test";

        try
        {
            var credentials = Credentials(root, secret);
            var account = new FakeAccount { Answer = (_, _) => BalanceAccountAnswer.Failed("Platform не ответил") };
            var key = new FakeKeyClient();

            using var controller = Controller(key, account, credentials);
            controller.Refresh();
            WaitDone(controller);

            Assert.True(controller.Result.Ok, controller.Result.Error);
            Assert.Equal(BalanceSource.Key, controller.Result.Source);
            Assert.Equal(1, key.Calls);
            Assert.Contains(PanelStrings.BalanceSourceKey, controller.DetailText, StringComparison.Ordinal);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- свой срок и поздний ответ ----------------------------------------------------

    [Fact]
    public void Недоступный_аккаунт_не_держит_интерфейс_а_поздний_ответ_отсекается()
    {
        var root = TempRoots.For("balance-account-slow");
        const string secret = "sk-balance-account-slow-test";

        try
        {
            var credentials = Credentials(root, secret);
            using var gate = new ManualResetEventSlim(false);
            using var answered = new ManualResetEventSlim(false);
            var account = new FakeAccount
            {
                Gate = gate,
                Answered = answered,
                Answer = (_, _) => new BalanceAccountAnswer(
                    BalanceAccountState.Ready, 99.99m, "CNY", "99.99 CNY", string.Empty),
            };
            var key = new FakeKeyClient();

            using var controller = Controller(key, account, credentials, TimeSpan.FromMilliseconds(80));

            var stopwatch = Stopwatch.StartNew();
            controller.Refresh();
            // СРОК — СВОЙ, 80 мс (DEF-350): под нагрузкой CI Task.Delay приходит позже,
            // поэтому ждём «свободен» до 15 с, а сроку даём запас 10 с против 30 с двери аккаунта.
            // Мутация «убрать срок» держит занятость до двери (30 с) и падает на этой же проверке.
            Assert.True(SpinWait.SpinUntil(() => !controller.Busy, TimeSpan.FromSeconds(15)), "недоступный аккаунт держал интерфейс");
            stopwatch.Stop();

            Assert.True(
                stopwatch.Elapsed < TimeSpan.FromSeconds(10),
                $"свой срок панели не сработал: запрос шёл {stopwatch.Elapsed.TotalMilliseconds:F0} мс");

            // ТЕМ ЖЕ ЗАПРОСОМ — К КЛЮЧУ.
            Assert.True(controller.Result.Ok, controller.Result.Error);
            Assert.Equal(BalanceSource.Key, controller.Result.Source);
            Assert.Equal(12.34m, controller.Result.Total);
            Assert.Equal(1, key.Calls);

            // ПОЗДНИЙ ОТВЕТ АККАУНТА ПОСЛЕ КЛЮЧЕВОГО — ОТСЕКАЕТСЯ: тот же Result, та же подпись.
            // Ждём ФАКТ прихода позднего ответа (а не 200 мс в надежде), затем — короткий
            // устоятель для возможной фоновой обработки; под нагрузкой ожидание не врёт.
            gate.Set();
            Assert.True(
                answered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken),
                "поздний ответ аккаунта не дошёл до двери — отсечение не проверено");
            Thread.Sleep(100);

            Assert.Equal(BalanceSource.Key, controller.Result.Source);
            Assert.Equal(12.34m, controller.Result.Total);
            Assert.DoesNotContain(PanelStrings.BalanceSourceAccount, controller.DetailText, StringComparison.Ordinal);

        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- оба недоступны -----------------------------------------------------------------

    [Fact]
    public void Аккаунт_не_вошёл_и_ключа_нет_причина_войдите_в_аккаунт()
    {
        var root = TempRoots.For("balance-account-none-signed-out");
        var account = new FakeAccount { Answer = (_, _) => BalanceAccountAnswer.SignedOut() };
        var key = new FakeKeyClient();

        try
        {
            Directory.CreateDirectory(root);

            using var controller = Controller(key, account, Path.Combine(root, ".credentials.yaml"));
            controller.Refresh();
            WaitDone(controller);

            Assert.False(controller.Result.Ok);
            Assert.True(controller.Result.KeyMissing);
            Assert.True(controller.Result.AccountSignedOut);
            Assert.Equal(0, key.Calls);
            Assert.Equal(PanelStrings.BalanceAccountSignedOut, controller.StatusText);

            var face = BalanceRows.Face(true, controller.Result, false, 0m);
            Assert.Equal(BalanceFace.AccountSignedOut, face);
            Assert.Equal(PanelStrings.BalanceAccountSignedOut, BalanceRows.Big(face, controller.Result));
            Assert.Equal(string.Empty, controller.DetailText);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    [Fact]
    public void Аккаунт_не_ответил_и_ключа_нет_причина_ключ_не_найден()
    {
        var root = TempRoots.For("balance-account-none-failed");
        var account = new FakeAccount { Answer = (_, _) => BalanceAccountAnswer.Failed("Platform не ответил") };
        var key = new FakeKeyClient();

        try
        {
            Directory.CreateDirectory(root);

            using var controller = Controller(key, account, Path.Combine(root, ".credentials.yaml"));
            controller.Refresh();
            WaitDone(controller);

            Assert.False(controller.Result.Ok);
            Assert.True(controller.Result.KeyMissing);
            Assert.False(controller.Result.AccountSignedOut);
            Assert.Equal(0, key.Calls);
            Assert.Equal(PanelStrings.BalanceKeyNotFound, controller.StatusText);

            var face = BalanceRows.Face(true, controller.Result, false, 0m);
            Assert.Equal(BalanceFace.KeyNotFound, face);
            Assert.Equal(PanelStrings.BalanceKeyNotFound, BalanceRows.Big(face, controller.Result));
            Assert.Equal(string.Empty, controller.DetailText);
        }
        finally
        {
            TempRoots.Remove(root);
        }
    }

    // ---- формат ответа и доводы ---------------------------------------------------------

    [Fact]
    public void Разбор_аккаунта_складывает_кошельки_по_валютам_и_даёт_подпись()
    {
        var body = Wire(
            "{\"status\":\"ready\",\"value\":[{\"currency\":\"CNY\",\"balance\":\"10.00\"},{\"currency\":\"USD\",\"balance\":\"2.50\"}],"
            + "\"bonusWallets\":[{\"currency\":\"CNY\",\"balance\":\"5.34\"}]}");

        var answer = BalanceAccountWire.Parse(200, body);

        Assert.True(answer.Ready);
        // ОСНОВНАЯ ВАЛЮТА (решение 27.12, вариант А): USD при наличии → Total/Currency — сумма USD,
        // а Summary показывает все валюты (2 знака текущей культурой).
        Assert.Equal(2.50m, answer.Total);
        Assert.Equal("USD", answer.Currency);
        Assert.Equal(
            15.34m.ToString("0.00", CultureInfo.CurrentCulture) + " CNY + "
            + 2.50m.ToString("0.00", CultureInfo.CurrentCulture) + " USD",
            answer.Summary);
        Assert.Equal(string.Empty, answer.Error);

        var result = answer.ToResult(AgentCatalog.DefaultId, Now);
        Assert.True(result.Ok);
        Assert.True(result.Available);
        Assert.Equal(BalanceSource.Account, result.Source);
        Assert.Equal(string.Empty, result.Detail);
        Assert.Equal(
            15.34m.ToString("0.00", CultureInfo.CurrentCulture) + " CNY + "
            + 2.50m.ToString("0.00", CultureInfo.CurrentCulture) + " USD",
            result.Summary);
    }

    [Fact]
    public void Разбор_аккаунта_без_бонусных_кошельков_и_без_поля_бонусов()
    {
        var noBonusField = Wire(
            "{\"status\":\"ready\",\"value\":[{\"currency\":\"CNY\",\"balance\":\"1.25\"}]}");

        var answer = BalanceAccountWire.Parse(200, noBonusField);

        Assert.True(answer.Ready);
        Assert.Equal(1.25m, answer.Total);
        Assert.Equal(
            1.25m.ToString("0.00", CultureInfo.CurrentCulture) + " CNY",
            answer.Summary);
    }

    [Fact]
    public void Разбор_аккаунта_null_failed_и_кривой_ответ_не_ноль()
    {
        var signedOut = BalanceAccountWire.Parse(200, Wire("null"));
        Assert.Equal(BalanceAccountState.SignedOut, signedOut.State);

        var failed = BalanceAccountWire.Parse(200, Wire("{\"status\":\"failed\"}"));
        Assert.Equal(BalanceAccountState.Failed, failed.State);

        var empty = BalanceAccountWire.Parse(
            200, Wire("{\"status\":\"ready\",\"value\":[],\"bonusWallets\":[]}"));
        Assert.Equal(BalanceAccountState.Failed, empty.State);

        Assert.Equal(BalanceAccountState.Failed, BalanceAccountWire.Parse(200, "не json").State);
        Assert.Equal(BalanceAccountState.Failed, BalanceAccountWire.Parse(200, "{\"result\":{\"ok\":false}}").State);
        Assert.Equal(BalanceAccountState.Failed, BalanceAccountWire.Parse(500, string.Empty).State);
        Assert.Equal(BalanceAccountState.SignedOut, BalanceAccountWire.Parse(401, string.Empty).State);
        Assert.Equal(BalanceAccountState.SignedOut, BalanceAccountWire.Parse(403, string.Empty).State);
    }

    [Fact]
    public void Доводы_клиента_ровно_три_поля()
    {
        var args = BalanceAccountWire.ClientArgs("2.6.0", "ru-RU", 10800);

        using var document = JsonDocument.Parse(args);
        Assert.Equal("client", Assert.Single(document.RootElement.EnumerateObject()).Name);

        var client = document.RootElement.GetProperty("client");
        var fields = client.EnumerateObject().ToList();

        Assert.Equal(3, fields.Count);
        Assert.Equal(new[] { "version", "locale", "timezoneOffsetSeconds" }, fields.Select(f => f.Name).ToArray());
        Assert.Equal("2.6.0", client.GetProperty("version").GetString());
        Assert.Equal("ru-RU", client.GetProperty("locale").GetString());
        Assert.Equal(10800, client.GetProperty("timezoneOffsetSeconds").GetInt32());

        Assert.Contains(
            BalanceAccountWire.LocaleForClient(),
            new[] { "ru-RU", "en-US", "zh-CN" });
        Assert.False(string.IsNullOrWhiteSpace(BalanceAccountWire.VersionForClient()));
    }

    [Fact]
    public void Свой_срок_панели_для_аккаунта_10_15_сек_и_короче_движка()
    {
        var timeout = BalanceAccountWire.DefaultTimeout;

        Assert.InRange(timeout.TotalSeconds, 10, 15);
        Assert.True(timeout < TimeSpan.FromSeconds(30), "срок панели обязан быть короче 30 с движка");
    }

    // ---- провод: ссылка входа -> cookie -> account/getBalance ---------------------------

    [Fact]
    public void Http_клиент_обменивает_ссылку_на_cookie_и_берёт_account_getBalance()
    {
        using var engine = new FakeEngine(request =>
        {
            if (request.Method == "GET")
            {
                // Ссылка входа — синтетическая: обмен отдаёт cookie и НЕ разворачивает редирект.
                return (303, "text/html", string.Empty, "dsh-auth-test=abc; Path=/");
            }

            return (200, "application/json", Ready(7.50), string.Empty);
        });

        var entry = $"http://127.0.0.1:{engine.Port}/?token=test-secret-token";
        var client = new HttpAccountBalanceClient(() => entry, TimeSpan.FromSeconds(5), _ => 10800);

        var answer = client.Query(AgentCatalog.DeepSeek, Now);

        Assert.True(answer.Ready, answer.Error);
        Assert.Equal(7.50m, answer.Total);
        Assert.Equal(
            7.50m.ToString("0.00", CultureInfo.CurrentCulture) + " CNY",
            answer.Summary);

        var seen = engine.Seen;
        Assert.Equal(2, seen.Count);

        var login = seen[0];
        Assert.Equal("GET", login.Method);
        Assert.Equal("/?token=test-secret-token", login.Path);

        var call = seen[1];
        Assert.Equal("POST", call.Method);
        Assert.Equal("/api/account/getBalance", call.Path);
        Assert.Equal("dsh-auth-test=abc", call.Cookie);

        using var document = JsonDocument.Parse(call.Body);
        Assert.Equal("account/getBalance", document.RootElement.GetProperty("method").GetString());

        var args = document.RootElement.GetProperty("payload").GetProperty("args");
        var clientArgs = args.GetProperty("client");
        Assert.Equal(3, clientArgs.EnumerateObject().Count());
        Assert.Equal(10800, clientArgs.GetProperty("timezoneOffsetSeconds").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(clientArgs.GetProperty("version").GetString()));

        // Ссылка и cookie — секреты: в ответе их нет.
        var shown = answer.Summary + answer.Error + answer.Currency;
        Assert.DoesNotContain("test-secret-token", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("dsh-auth-test=abc", shown, StringComparison.Ordinal);
    }

    [Fact]
    public void Http_клиент_без_входа_не_показывает_ноль()
    {
        using var engine = new FakeEngine(_ => (401, "text/plain", "unauthorized", string.Empty));
        var entry = $"http://127.0.0.1:{engine.Port}/?token=test-secret-token";
        var client = new HttpAccountBalanceClient(() => entry, TimeSpan.FromSeconds(5));

        var answer = client.Query(AgentCatalog.DeepSeek, Now);

        Assert.Equal(BalanceAccountState.SignedOut, answer.State);
        Assert.False(answer.Ready);
        Assert.Null(answer.Total);
    }

    // ---- DEF-349: два знака; DEF-348/порог: основная валюта ---------------------------------

    [Fact]
    public void Сводка_баланса_показывает_два_знака_после_запятой()
    {
        var was = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");

            var answer = BalanceAccountWire.Parse(200, Wire(
                "{\"status\":\"ready\",\"value\":[{\"currency\":\"CNY\",\"balance\":\"1.42187599\"}]}"));
            Assert.Equal(1.42187599m, answer.Total);
            Assert.Equal("1,42 CNY", answer.Summary);

            using var document = JsonDocument.Parse(
                "{\"is_available\":true,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"1.42187599\"}]}");
            var key = HttpBalanceClient.Parse(document.RootElement, AgentCatalog.DefaultId, Now);
            Assert.Equal(1.42187599m, key.Total);
            Assert.Equal("1,42 CNY", key.Summary);

            // Total — ПОЛНАЯ ТОЧНОСТЬ: порог 1,4205 ниже 1,42187599 → Loaded; округлённые 1,42 дали бы BelowThreshold.
            Assert.Equal(
                BalanceFace.Loaded,
                BalanceRows.Face(true, answer.ToResult(AgentCatalog.DefaultId, Now), warnEnabled: true, threshold: 1.4205m));
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
        }
    }

    [Fact]
    public void Порог_по_основной_валюте_при_USD_и_CNY()
    {
        // CNY ПЕРВЫМ, USD ВТОРЫМ: основная — USD (решение владельца 27.12, вариант А), не первая
        // валюта и не сумма всех. Total/Currency — USD; Summary — все валюты; порог — USD.
        var answer = BalanceAccountWire.Parse(200, Wire(
            "{\"status\":\"ready\",\"value\":[{\"currency\":\"CNY\",\"balance\":\"95.751576\"},{\"currency\":\"USD\",\"balance\":\"1.42187599\"}]}"));
        Assert.Equal(1.42187599m, answer.Total);
        Assert.Equal("USD", answer.Currency);

        var result = answer.ToResult(AgentCatalog.DefaultId, Now);
        var mark = BalanceRows.Face(true, result, warnEnabled: true, threshold: 2.00m);
        Assert.Equal(BalanceFace.BelowThreshold, mark);
        Assert.Contains("USD", BalanceRows.ThresholdText(2.00m, result.Currency), StringComparison.Ordinal);
        Assert.DoesNotContain("CNY", BalanceRows.ThresholdText(2.00m, result.Currency), StringComparison.Ordinal);
        Assert.Contains("USD", BalanceRows.ThresholdMark(mark, 2.00m, result.Currency) ?? string.Empty, StringComparison.Ordinal);

        // Если бы порог считался по первой (CNY 95.75) или по сумме (97.17) — было бы Loaded.
        Assert.Equal(
            BalanceFace.Loaded,
            BalanceRows.Face(true, result with { Total = 95.751576m, Currency = "CNY" }, warnEnabled: true, threshold: 2.00m));
        Assert.Equal(
            BalanceFace.Loaded,
            BalanceRows.Face(true, result with { Total = 95.751576m + 1.42187599m, Currency = "CNY" }, warnEnabled: true, threshold: 2.00m));

        // КЛЮЧ — то же правило: USD при наличии, даже если в ответе он второй.
        using var document = JsonDocument.Parse(
            "{\"is_available\":true,\"balance_infos\":["
            + "{\"currency\":\"CNY\",\"total_balance\":\"95.751576\"},"
            + "{\"currency\":\"USD\",\"total_balance\":\"1.42187599\"}]}");
        var key = HttpBalanceClient.Parse(document.RootElement, AgentCatalog.DefaultId, Now);
        Assert.Equal(1.42187599m, key.Total);
        Assert.Equal("USD", key.Currency);
        Assert.Equal(BalanceFace.BelowThreshold, BalanceRows.Face(true, key, warnEnabled: true, threshold: 2.00m));

        // USD НЕТ — основная первая валюта баланса.
        var noUsd = BalanceAccountWire.Parse(200, Wire(
            "{\"status\":\"ready\",\"value\":[{\"currency\":\"CNY\",\"balance\":\"95.75\"},{\"currency\":\"EUR\",\"balance\":\"1.42\"}]}"));
        Assert.Equal(95.75m, noUsd.Total);
        Assert.Equal("CNY", noUsd.Currency);
    }


    // ---- подложный движок на петле (свой свободный порт, 3080 не трогается) -------------

    private sealed class FakeEngine : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly Func<(string Method, string Path, string Cookie, string Body), (int Status, string ContentType, string Body, string Cookie)> _handler;
        private readonly Thread _worker;
        private readonly List<(string Method, string Path, string Cookie, string Body)> _seen = new();
        private volatile bool _stop;

        public FakeEngine(
            Func<(string Method, string Path, string Cookie, string Body), (int Status, string ContentType, string Body, string Cookie)> handler)
        {
            _handler = handler;

            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;

            _worker = new Thread(Loop) { IsBackground = true };
            _worker.Start();
        }

        public int Port { get; }

        public IReadOnlyList<(string Method, string Path, string Cookie, string Body)> Seen
        {
            get { lock (_seen) return _seen.ToList(); }
        }

        private void Loop()
        {
            while (!_stop)
            {
                try
                {
                    using var client = _listener.AcceptTcpClient();
                    Answer(client);
                }
                catch (SocketException)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        }

        private void Answer(TcpClient client)
        {
            using var stream = client.GetStream();
            var request = ReadRequest(stream);
            if (request.Method.Length == 0) return;

            lock (_seen) _seen.Add(request);

            var (status, contentType, text, cookie) = _handler(request);
            var payload = Encoding.UTF8.GetBytes(text ?? string.Empty);

            var head = new StringBuilder()
                .Append("HTTP/1.1 ").Append(status).Append(' ').Append(status is >= 300 and < 400 ? "SeeOther" : "OK").Append("\r\n")
                .Append("Content-Type: ").Append(contentType).Append("\r\n")
                .Append("Content-Length: ").Append(payload.Length).Append("\r\n")
                .Append("Connection: close\r\n");

            if (cookie.Length > 0) head.Append("Set-Cookie: ").Append(cookie).Append("\r\n");
            head.Append("\r\n");

            var headBytes = Encoding.ASCII.GetBytes(head.ToString());
            stream.Write(headBytes, 0, headBytes.Length);
            stream.Write(payload, 0, payload.Length);
            stream.Flush();
        }

        private static (string Method, string Path, string Cookie, string Body) ReadRequest(NetworkStream stream)
        {
            var buffer = new byte[8192];
            var text = new StringBuilder();
            var headerEnd = -1;

            while (headerEnd < 0)
            {
                var read = stream.Read(buffer, 0, buffer.Length);
                if (read <= 0) return (string.Empty, string.Empty, string.Empty, string.Empty);

                text.Append(Encoding.UTF8.GetString(buffer, 0, read));
                headerEnd = text.ToString().IndexOf("\r\n\r\n", StringComparison.Ordinal);
            }

            var head = text.ToString()[..headerEnd];
            var lines = head.Split("\r\n");
            var first = lines[0].Split(' ');

            var length = 0;
            var cookie = string.Empty;

            foreach (var line in lines.Skip(1))
            {
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    int.TryParse(line["Content-Length:".Length..].Trim(), out length);

                if (line.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase))
                    cookie = line["Cookie:".Length..].Trim();
            }

            var body = text.ToString()[(headerEnd + 4)..];

            while (body.Length < length)
            {
                var read = stream.Read(buffer, 0, buffer.Length);
                if (read <= 0) break;
                body += Encoding.UTF8.GetString(buffer, 0, read);
            }

            return (
                first.Length > 0 ? first[0] : string.Empty,
                first.Length > 1 ? first[1] : string.Empty,
                cookie,
                body);
        }

        public void Dispose()
        {
            _stop = true;
            try { _listener.Stop(); } catch { }
        }
    }
}
