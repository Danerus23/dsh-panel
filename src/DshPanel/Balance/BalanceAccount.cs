using System.Globalization;
using System.Text.Json;
using DshPanel.Agents;
using DshPanel.Localization;
using DshPanel.Server;

namespace DshPanel.Balance;

/// <summary>
/// ЧЕМ КОНЧИЛСЯ ВОПРОС К АККАУНТУ (t1, замер 26.12.2026; решение владельца 16.11.2026).
///
/// `account/getBalance` отвечает одним из трёх: `null` (вход не состоялся / грант истёк),
/// `{status:"failed"}` (Platform не ответил) или `{status:"ready", value:[…], bonusWallets:[…]}`.
/// Первые два — не «ноль» и не показ: это сигнал идти к запасному пути — ключу.
/// </summary>
public enum BalanceAccountState
{
    /// <summary>Аккаунт не вошёл или грант истёк (движок ответил null / не принял cookie).</summary>
    SignedOut,

    /// <summary>Вход есть, но Platform не ответил / ответ не по форме / ссылки входа нет.</summary>
    Failed,

    /// <summary>Ответ ready: кошельки есть, сумма посчитана.</summary>
    Ready,
}

/// <summary>
/// РАЗОБРАННЫЙ ОТВЕТ АККАУНТА. Числа — сумма кошельков `value` (пополненный) и `bonusWallets`
/// (бонусный) ПО ВАЛЮТАМ: аналога `total_balance` в аккаунтном формате нет, поэтому сумма
/// считается здесь (замер t1 §1). Раздельного показа «пополнено / бонус» нет намеренно:
/// это отдельное решение о виде — только по слову владельца.
///
/// `is_available` и «плана» в аккаунтном формате НЕТ — и не требуются: доступность ответа
/// означает сам `ready` с хотя бы одним кошельком.
/// </summary>
public sealed record BalanceAccountAnswer(
    BalanceAccountState State,
    decimal? Total,
    string Currency,
    string Summary,
    string Error)
{
    public bool Ready => State == BalanceAccountState.Ready;

    public static BalanceAccountAnswer SignedOut() =>
        new(BalanceAccountState.SignedOut, null, string.Empty, string.Empty, string.Empty);

    public static BalanceAccountAnswer Failed(string error) =>
        new(BalanceAccountState.Failed, null, string.Empty, string.Empty, error);

    /// <summary>
    /// ПОКАЗАТЬ БАЛАНС ПО АККАУНТУ: сумма кошельков и подпись источника «по аккаунту».
    /// `Available: true` — «исчерпан» у аккаунта не выводится: аналога `is_available` нет.
    /// </summary>
    public BalanceResult ToResult(string agentId, DateTimeOffset now) =>
        new(
            Ok: true,
            Available: true,
            Total: Total,
            Currency: Currency,
            Summary: Summary,
            Detail: string.Empty,
            Error: string.Empty,
            CheckedAt: now,
            AgentId: agentId)
        {
            Source = BalanceSource.Account,
        };
}

/// <summary>Откуда спросить баланс по аккаунту. Отдельный интерфейс — чтобы контроллер
/// проверялся без сети, без cookie и без ссылки входа владельца.</summary>
public interface IBalanceAccount
{
    BalanceAccountAnswer Query(AgentProfile agent, DateTimeOffset now);
}

/// <summary>
/// ФОРМА ВЫЗОВА `account/getBalance` — ОДНО место для строки доводов и разбора (замер t1):
/// движок ждёт один довод `client` и РОВНО три поля: `version`, `locale`,
/// `timezoneOffsetSeconds` (секунды восточнее UTC). Лишнее строгий кодекс запрещает.
/// </summary>
public static class BalanceAccountWire
{
    public const string Endpoint = "account/getBalance";

    /// <summary>Свой срок панели на вопрос к аккаунту: 12 с (10–15 с по задаче), короче 30 с движка.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(12);

    /// <summary>Строка доводов вызова: `{"client":{"version":…,"locale":…,"timezoneOffsetSeconds":…}}`.</summary>
    public static string ClientArgs(string version, string locale, int timezoneOffsetSeconds) =>
        "{\"client\":{\"version\":" + JsonSerializer.Serialize(version.Trim())
        + ",\"locale\":" + JsonSerializer.Serialize(locale.Trim())
        + ",\"timezoneOffsetSeconds\":" + timezoneOffsetSeconds.ToString(CultureInfo.InvariantCulture)
        + "}}";

    /// <summary>Язык панели в вид, который понимает движок (`ru-RU` / `en-US` / `zh-CN`).</summary>
    public static string LocaleForClient() => Loc.Language switch
    {
        "ru" => "ru-RU",
        "zh" => "zh-CN",
        _ => "en-US",
    };

    /// <summary>Версия сборки панели — непустая строка; её и называет клиент движку.</summary>
    public static string VersionForClient()
    {
        var version = typeof(BalanceController).Assembly.GetName().Version?.ToString() ?? string.Empty;
        return version.Length > 0 ? version : "0.0.0";
    }

    /// <summary>Часовой пояс: секунды ВОСТОЧНЕЕ UTC (замер t1: знак именно такой).</summary>
    public static int TimezoneOffsetSeconds(DateTimeOffset now) => (int)now.Offset.TotalSeconds;

    /// <summary>
    /// РАЗБОР ОТВЕТА ПО ЗАМЕРУ t1. `null` — «входа нет / грант истёк»; `{status:"failed"}` —
    /// «Platform не ответил»; `ready` — кошельки. Кривой ответ — `Failed`, а не ноль.
    /// Сумма — по валютам в порядке первого появления, как `total_balance` у ключа.
    /// </summary>
    public static BalanceAccountAnswer Parse(int status, string? body)
    {
        // 401/403 — cookie не принята / вход не состоялся: это не «Platform молчит».
        if (status is 401 or 403) return BalanceAccountAnswer.SignedOut();
        if (status != 200) return BalanceAccountAnswer.Failed($"HTTP {status}");

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body ?? string.Empty);
        }
        catch (JsonException)
        {
            return BalanceAccountAnswer.Failed("ответ аккаунта не разобран");
        }

        using (document)
        {
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("result", out var result)
                || result.ValueKind != JsonValueKind.Object)
                return BalanceAccountAnswer.Failed("ответ аккаунта не разобран");

            if (!result.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True)
                return BalanceAccountAnswer.Failed("аккаунт отказал");

            if (!result.TryGetProperty("value", out var value))
                return BalanceAccountAnswer.Failed("в ответе аккаунта нет value");

            if (value.ValueKind == JsonValueKind.Null) return BalanceAccountAnswer.SignedOut();

            if (value.ValueKind != JsonValueKind.Object)
                return BalanceAccountAnswer.Failed("ответ аккаунта не той формы");

            if (!value.TryGetProperty("status", out var state) || state.ValueKind != JsonValueKind.String)
                return BalanceAccountAnswer.Failed("в ответе аккаунта нет статуса");

            var statusText = state.GetString() ?? string.Empty;

            if (string.Equals(statusText, "failed", StringComparison.Ordinal))
                return BalanceAccountAnswer.Failed("Platform не ответил");

            if (!string.Equals(statusText, "ready", StringComparison.Ordinal))
                return BalanceAccountAnswer.Failed("незнакомый статус аккаунта");

            var wallets = new List<(string Currency, decimal Balance)>();

            if (!ReadWallets(value, "value", wallets, out var error)) return BalanceAccountAnswer.Failed(error);
            if (!ReadWallets(value, "bonusWallets", wallets, out error)) return BalanceAccountAnswer.Failed(error);

            // ready без кошельков — не «ноль» и не «данные»: ответ не по форме, идём к ключу.
            if (wallets.Count == 0) return BalanceAccountAnswer.Failed("в ответе аккаунта нет кошельков");

            var order = new List<string>();
            var sums = new Dictionary<string, decimal>(StringComparer.Ordinal);

            foreach (var wallet in wallets)
            {
                if (!sums.ContainsKey(wallet.Currency))
                {
                    sums[wallet.Currency] = 0m;
                    order.Add(wallet.Currency);
                }

                sums[wallet.Currency] += wallet.Balance;
            }

            var parts = order
                .Select(currency => Amount(sums[currency]) + " " + currency)
                .ToList();

            // ОСНОВНАЯ ВАЛЮТА ДЛЯ ПОРОГА (решение владельца 27.12, вариант А): USD при наличии,
            // иначе первая валюта баланса. Порог и BelowThreshold — по сумме ОСНОВНОЙ валюты,
            // а не по всем валютам вместе; порядок показа Summary — как пришёл ответ.
            var primary = sums.ContainsKey("USD") ? "USD" : order[0];

            return new BalanceAccountAnswer(
                BalanceAccountState.Ready,
                sums[primary],
                primary,
                string.Join(" + ", parts),
                string.Empty);
        }
    }

    private static bool ReadWallets(
        JsonElement value, string name, List<(string Currency, decimal Balance)> into, out string error)
    {
        error = string.Empty;

        if (!value.TryGetProperty(name, out var list) || list.ValueKind == JsonValueKind.Null) return true;

        if (list.ValueKind != JsonValueKind.Array)
        {
            error = "кошельки аккаунта не список";
            return false;
        }

        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                error = "кошелёк аккаунта не объект";
                return false;
            }

            if (!item.TryGetProperty("currency", out var currencyElement)
                || currencyElement.ValueKind != JsonValueKind.String)
            {
                error = "у кошелька аккаунта нет валюты";
                return false;
            }

            var currency = (currencyElement.GetString() ?? string.Empty).Trim();
            if (currency.Length == 0)
            {
                error = "у кошелька аккаунта нет валюты";
                return false;
            }

            if (!item.TryGetProperty("balance", out var balanceElement)
                || balanceElement.ValueKind != JsonValueKind.String)
            {
                error = "у кошелька аккаунта нет суммы";
                return false;
            }

            if (!decimal.TryParse(
                    balanceElement.GetString(),
                    NumberStyles.Any,
                    CultureInfo.InvariantCulture,
                    out var amount))
            {
                error = "сумма кошелька аккаунта не число";
                return false;
            }

            into.Add((currency, amount));
        }

        return true;
    }

    /// <summary>Сумма — ДВА ЗНАКА после запятой текущей культурой (DEF-349): «1,42»; Total — полная точность.</summary>
    private static string Amount(decimal value) =>
        value.ToString("0.00", CultureInfo.CurrentCulture);
}

/// <summary>
/// АККАУНТ ЧЕРЕЗ ДВИЖОК: cookie из ссылки входа (<see cref="EngineRpcLogin.Exchange"/>) и один
/// вызов `account/getBalance` ПОЛНЫМ ответом (<see cref="EngineRpcClient.CallRaw"/>).
///
/// **Почему CallRaw.** `Call` нарочно обрезает тело до вида и кода ошибки — значение (`value`)
/// через него не вернуть. Ссылка входа и cookie — секреты: наружу из этого класса выходит только
/// разобранный ответ, а в строки ошибок они не попадают.
///
/// **Свой срок.** Таймаут этого клиента и ожидания в контроллере — 12 с (10–15 с по задаче),
/// короче 30-секундного таймаута самого движка: недоступный аккаунт не держит панель.
/// </summary>
public sealed class HttpAccountBalanceClient : IBalanceAccount
{
    private readonly Func<string> _entryLink;
    private readonly TimeSpan _timeout;
    private readonly Func<DateTimeOffset, int> _offsetSeconds;

    public HttpAccountBalanceClient(
        Func<string> entryLink,
        TimeSpan timeout,
        Func<DateTimeOffset, int>? offsetSeconds = null)
    {
        _entryLink = entryLink ?? throw new ArgumentNullException(nameof(entryLink));
        _timeout = timeout;
        _offsetSeconds = offsetSeconds ?? BalanceAccountWire.TimezoneOffsetSeconds;
    }

    public BalanceAccountAnswer Query(AgentProfile agent, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(agent);

        string entry;
        try
        {
            entry = (_entryLink() ?? string.Empty).Trim();
        }
        catch
        {
            entry = string.Empty;
        }

        var baseUrl = EngineRpcLogin.BaseUrlOf(entry);
        if (baseUrl.Length == 0)
            return BalanceAccountAnswer.Failed("ссылки входа нет");

        EngineRpcLogin.Session login;
        try
        {
            login = EngineRpcLogin.Exchange(entry, _timeout);
        }
        catch
        {
            return BalanceAccountAnswer.Failed("вход не состоялся");
        }

        if (!login.Ok)
        {
            return login.StatusCode is 401 or 403
                ? BalanceAccountAnswer.SignedOut()
                : BalanceAccountAnswer.Failed("вход не состоялся");
        }

        try
        {
            using var rpc = new EngineRpcClient(baseUrl, login.CookieHeader, _timeout);
            var reply = rpc.CallRaw(
                BalanceAccountWire.Endpoint,
                BalanceAccountWire.ClientArgs(
                    BalanceAccountWire.VersionForClient(),
                    BalanceAccountWire.LocaleForClient(),
                    _offsetSeconds(now)));

            return BalanceAccountWire.Parse(reply.Status, reply.Body);
        }
        catch (Exception error)
        {
            return BalanceAccountAnswer.Failed(error.GetType().Name);
        }
    }
}
