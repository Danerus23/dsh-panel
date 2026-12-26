using System.Globalization;
using System.Text.Json;

namespace DshPanel.Server;

/// <summary>
/// ССЫЛКА НА ОТКРЫТЫЙ ПОТОК <c>workspace/follow</c>. Калитке нужно ровно одно: жива ли ссылка —
/// чтобы не ждать baseline у мёртвого потока. Кадры потока телефону НЕ пересылаются вовсе.
/// </summary>
public interface IPhoneWorkspaceLink : IDisposable
{
    /// <summary>Жив ли поток прямо сейчас: <c>false</c> — движок закончил или связь пропала.</summary>
    bool Alive { get; }
}

/// <summary>
/// ДВЕРЬ ЧТЕНИЯ АРХИВА — <c>workspace/follow</c>, 14-е имя белого списка (слово владельца
/// 11.11.2026, <c>_team\s3e\owner-slovo-14-2026-11-11.md</c>).
///
/// **Почему дверью, а не вызовом.** У движка нет унарного списка рабочих пространств и архива:
/// <c>workspace/follow</c> — поток, и первый его кадр <c>baseline</c> и есть данные (замер R1 §1.1,
/// §6.1). Значит проверка подставляет свои кадры, не поднимая движок, — как у живой ленты S1.
///
/// ⚠️ **Открытое имя — ТОЛЬКО ЧТЕНИЕ.** Ни одной двери записи здесь нет и не появится: дверь
/// открывает поток, читает первый кадр и закрывает его; доводов у потока нет вовсе.
/// </summary>
public sealed record PhoneWorkspaceDoors(
    Func<Action<string>, IPhoneWorkspaceLink?> Open,
    Action<string> Log,
    Func<bool>? CanOpen = null)
{
    /// <summary>Есть ли вход СЕЙЧАС — вопрос, а не снимок (та же дисциплина, что у подписки S1).</summary>
    public bool Present => CanOpen?.Invoke() ?? true;

    /// <summary>Двери нет: открывать нечего и не появится.</summary>
    public static PhoneWorkspaceDoors None { get; } = new(_ => null, _ => { }, () => false);

    /// <summary>Дверь, которая открывается, когда появляется вход (ссылка входа спрашивается в миг открытия).</summary>
    public static PhoneWorkspaceDoors When(
        Func<bool> canOpen,
        Func<Action<string>, IPhoneWorkspaceLink?> open,
        Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(canOpen);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(log);

        return new PhoneWorkspaceDoors(open, log, canOpen);
    }
}

/// <summary>
/// НАСТОЯЩАЯ ДВЕРЬ АРХИВА: один <c>WS</c> мультиплексора на одно чтение, поток
/// <c>workspace/follow</c> со своим <c>streamId</c> <c>phone-workspace-N</c>. Адрес и cookie движка
/// спрашиваются В МОМЕНТ открытия — после перезапуска движка старое чтение больше не значит ничего.
///
/// **Доводы пустые** (<c>{}</c>): у <c>workspace/follow</c> их нет вовсе (замер R1 §1.1).
/// </summary>
public static class EngineWorkspace
{
    /// <summary>Имя потока в мультиплексоре: <c>phone-workspace-N</c>, у каждого чтения своё.</summary>
    public const string StreamPrefix = "phone-workspace-";

    private static int _next;

    /// <summary>Следующий номер потока. Целый: номера только растут и не переиспользуются.</summary>
    public static int NextStream() => Interlocked.Increment(ref _next);

    /// <summary>Настоящие двери архива — тем же порядком, что у дверей событий, ленты и очереди.</summary>
    public static PhoneWorkspaceDoors Doors(
        Func<bool> canOpen,
        Func<string> baseUrl,
        Func<string> cookie,
        TimeSpan timeout,
        Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(canOpen);
        ArgumentNullException.ThrowIfNull(baseUrl);
        ArgumentNullException.ThrowIfNull(cookie);
        ArgumentNullException.ThrowIfNull(log);

        return PhoneWorkspaceDoors.When(
            canOpen,
            onFrame => Open(baseUrl(), cookie(), timeout, onFrame, log),
            log);
    }

    /// <summary>ОТКРЫТЬ ПОТОК. <c>null</c> — не открылся; причина остаётся в журнале, телефону — слова.</summary>
    public static IPhoneWorkspaceLink? Open(
        string? baseUrl,
        string? cookieHeader,
        TimeSpan timeout,
        Action<string> onFrame,
        Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(onFrame);
        ArgumentNullException.ThrowIfNull(log);

        return EngineMux.OpenStream(
            baseUrl,
            cookieHeader,
            timeout,
            StreamPrefix + NextStream().ToString(CultureInfo.InvariantCulture),
            PhoneDecisions.WorkspaceFollowEndpoint,
            "{}",
            onFrame,
            log,
            announceLoss: false);
    }
}

/// <summary>
/// ОДНО ПРОСТРАНСТВО ИЗ РЕЕСТРА: непрозрачный адрес, название и <c>createdAt</c> записи.
///
/// <see cref="Since"/> — не «когда обновилось»: правило «по умолчанию» DSH (<c>recentWorkspace</c>)
/// берёт для пространств без сессий именно <c>createdAt</c>, а <c>updatedAt</c> не читается вовсе.
/// </summary>
public sealed record PhoneSpace(string Id, string Title, long Since);

/// <summary>
/// ЧТО ПРОЧИТАЛОСЬ ИЗ ОДНОГО BASELINE <c>workspace/follow</c> — ВСЁ ОДНИМ РАЗБОРОМ.
///
/// <see cref="Archived"/> — набор адресов архивных сессий (<c>null</c> — не прочитался, и тогда
/// список отдаётся КАК ЕСТЬ и без групп); <see cref="Membership"/> — карта
/// <c>sessionId → workspaceId</c>, из которой телефону уходит ОДИН <c>workspaceId</c> строки;
/// <see cref="Spaces"/> — записи реестра В ПОРЯДКЕ ДВИЖКА; <see cref="Error"/> — машинная причина
/// для журнала (без имён и без путей); <see cref="Dropped"/> — сколько записей не принято по форме.
/// </summary>
public sealed record PhoneWorkspaceView(
    IReadOnlySet<string>? Archived,
    IReadOnlyDictionary<string, string> Membership,
    IReadOnlyList<PhoneSpace> Spaces,
    int Dropped,
    string Error)
{
    public bool Ok => Archived is not null;
}

/// <summary>
/// РАБОЧИЕ ПРОСТРАНСТВА: из кадра <c>baseline</c> берётся архив, ЗАПИСИ РЕЕСТРА И ЧЛЕНСТВО.
///
/// **Граница полей названа поимённо (ADR-2 проекта, S6).** Из <c>items[…]</c> читаются
/// <c>workspaceId</c>, <c>title</c>, <c>sessionIds</c> и <c>createdAt</c>: заголовки групп — слово
/// владельца, членство — чтобы ответить строке «в какой она группе» (целые списки адресов телефону
/// НЕ уезжают), <c>createdAt</c> — для правила «по умолчанию» DSH.
///
/// ⚠️ **`path` и `pinnedSessionIds` не читаются ни одной строкой.** `path` — канонический путь
/// каталога владельца (A4, красная линия 4), закрепление телефону не показывается (решение S4a).
/// Раз нет ветки, читающей поле, — нет и способа уехать ему даже по ошибке.
///
/// **Не прочиталось — не фильтруем и не группируем.** Правило то же, что у <see cref="PhoneSessions"/>:
/// действовать наугад хуже, чем не действовать, — человек остался бы без списка из-за архива.
/// </summary>
public static class PhoneArchive
{
    /// <summary>Сколько адресов принимаем максимум. На профиле владельца их 34 (замер R1 §1.3).</summary>
    public const int MaxIds = 4096;

    /// <summary>
    /// СКОЛЬКО ПРОСТРАНСТВ ПРИНИМАЕМ МАКСИМУМ — 64 (S6, предел §11 проекта).
    ///
    /// **Почему числом, а не «сколько придёт».** Пространства уезжают телефону блоком, который не
    /// режется по байтам (он мал), поэтому предел нужен свой: сверх него группировки НЕТ вовсе
    /// (<c>grouping:"unread"</c>) и список плоский. Показать 64 и смолчать про остальные — это
    /// готовая ложь (K4): человек не увидел бы своих групп и не узнал бы, что они есть.
    /// </summary>
    public const int MaxSpaces = 64;
    /// <summary>
    /// ЭТО КАДР BASELINE? Дверь ждёт именно его и не разбирает чужие кадры потока
    /// (<c>ready</c>, <c>item</c> с журналом и т. п.) как архив.
    /// </summary>
    public static bool IsBaseline(string? frame)
    {
        if (string.IsNullOrWhiteSpace(frame)) return false;

        try
        {
            using var document = JsonDocument.Parse(frame!);

            var value = Unwrap(document.RootElement);

            return value.ValueKind == JsonValueKind.Object
                && string.Equals(Text(value, "type"), "baseline", StringComparison.Ordinal);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// ПРОЧИТАТЬ BASELINE: архив, ЗАПИСИ РЕЕСТРА И ЧЛЕНСТВО — ОДНИМ РАЗБОРОМ.
    ///
    /// **Читаются ровно пять вещей, и каждая названа в ADR-2 проекта (t3 §5):**
    /// <c>archivedSessionIds</c> (фильтр архива), <c>items[].workspaceId</c> (адрес пространства),
    /// <c>items[].title</c> (заголовок группы — слово владельца), <c>items[].sessionIds</c> (членство:
    /// карта строится ЗДЕСЬ, телефону уходит один <c>workspaceId</c> строки) и
    /// <c>items[].createdAt</c> (правило «по умолчанию» DSH берёт его для пространств без сессий).
    ///
    /// ⚠️ **Чего здесь нет и не будет.** <c>items[].path</c> — канонический путь каталога владельца
    /// (A4, красная линия 4), <c>items[].updatedAt</c> и <c>pinnedSessionIds</c> — не нужны ни одному
    /// правилу (S4a их не читала и S6 не трогает). Ветки, читающей <c>path</c>, НЕТ: не прочитали —
    /// не может уехать даже по ошибке ни телефону, ни в журнал.
    ///
    /// **Не прочиталось — группировки нет.** Правило то же, что у архива: <c>null</c> в
    /// <see cref="PhoneWorkspaceView.Archived"/> значит «знания нет», список отдаётся КАК ЕСТЬ
    /// и БЕЗ групп, а причина называется в журнале (один раз на причину).
    /// </summary>
    public static PhoneWorkspaceView Read(string? frame)
    {
        if (string.IsNullOrWhiteSpace(frame)) return Failed("frame");

        JsonElement root;

        try
        {
            using var document = JsonDocument.Parse(frame!);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return Failed("frame");

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Failed("frame");
        }

        var baseline = Unwrap(root);

        if (baseline.ValueKind != JsonValueKind.Object) return Failed("baseline");

        // КАДР АРХИВА `<c>{type:'archived',archivedSessionIds:[…]}</c>` — ЦЕЛЫЙ набор, не дельта
        // (R1 §1.1). Он приходит ПОСЛЕ baseline, и калитка его не ждёт: набор перечитывается
        // новым открытием потока через кэш. Но если он пришёл первым — архив годен, а реестра
        // в нём нет вовсе: пространств из такого кадра не выдумываем.
        if (string.Equals(Text(baseline, "type"), "archived", StringComparison.Ordinal))
            return Harvest(baseline, registry: false);

        if (!baseline.TryGetProperty("value", out var payload) || payload.ValueKind != JsonValueKind.Object)
            return Failed("baseline-value");

        return Harvest(payload, registry: true);
    }

    private static PhoneWorkspaceView Harvest(JsonElement payload, bool registry)
    {
        if (!payload.TryGetProperty("archivedSessionIds", out var list) || list.ValueKind != JsonValueKind.Array)
            return Failed("archived");

        var archived = new HashSet<string>(StringComparer.Ordinal);
        var dropped = 0;

        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                dropped++;
                continue;
            }

            var id = (item.GetString() ?? string.Empty).Trim();

            // АДРЕС ПРОВЕРЯЕТСЯ ТОЙ ЖЕ ФОРМОЙ, ЧТО И АДРЕС СЕССИИ В ЛЕНТЕ: мусор в наборе не должен
            // ни скрывать чужие строки, ни раздувать кэш.
            if (!PhoneLiveFrames.ValidSession(id) || archived.Count >= MaxIds)
            {
                dropped++;
                continue;
            }

            archived.Add(id);
        }

        var membership = new Dictionary<string, string>(StringComparer.Ordinal);
        var spaces = new List<PhoneSpace>();

        if (registry)
        {
            // ЗАПИСИ РЕЕСТРА. Пустой массив — законный ответ чистой установки (пространств нет
            // вовсе), а вот ОТСУТСТВИЕ поля — ответ не той формы: из него нельзя сказать
            // «пространств нет», и угадывать мы не будем (K4).
            if (!payload.TryGetProperty("items", out var items)) return Failed("items");
            if (items.ValueKind != JsonValueKind.Array) return Failed("items");

            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    dropped++;
                    continue;
                }

                var workspaceId = Text(item, "workspaceId").Trim();

                // АДРЕС ПРОСТРАНСТВА — НЕПРОЗРАЧНЫЙ, НО ПРОВЕРЯЕМЫЙ: та же форма, что у адресов
                // всей калитки. Без неё запись годилась бы только в журнал, а не в ответ.
                if (!PhoneTaskBody.ValidId(workspaceId))
                {
                    dropped++;
                    continue;
                }

                if (spaces.Count >= MaxSpaces) return Failed("spaces-overflow");

                spaces.Add(new PhoneSpace(workspaceId, Text(item, "title"), Number(item, "createdAt")));

                if (!item.TryGetProperty("sessionIds", out var ids) || ids.ValueKind != JsonValueKind.Array) continue;

                foreach (var entry in ids.EnumerateArray())
                {
                    var sessionId = entry.ValueKind == JsonValueKind.String
                        ? (entry.GetString() ?? string.Empty).Trim()
                        : string.Empty;

                    if (!PhoneLiveFrames.ValidSession(sessionId))
                    {
                        dropped++;
                        continue;
                    }

                    if (membership.Count >= MaxIds) return Failed("membership-overflow");

                    // ПОВТОР АДРЕСА НЕ ПЕРЕПИСЫВАЕТ ХОЗЯИНА: реестр — один источник правды, и
                    // «последний победил» было бы нашим решением вместо его.
                    membership.TryAdd(sessionId, workspaceId);
                }
            }
        }

        return new PhoneWorkspaceView(archived, membership, spaces, dropped, string.Empty);
    }

    private static PhoneWorkspaceView Failed(string problem) =>
        new(null, Empty, Array.Empty<PhoneSpace>(), 0, problem);

    /// <summary>Пустая карта членства — одна на все отказы (не <c>null</c>: «нет знания» говорит <see cref="PhoneWorkspaceView.Ok"/>).</summary>
    private static readonly IReadOnlyDictionary<string, string> Empty =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Развернуть кадр потока: <c>{type:'item',value:{…}}</c> → <c>value</c>.</summary>
    private static JsonElement Unwrap(JsonElement root)
    {
        if (string.Equals(Text(root, "type"), "item", StringComparison.Ordinal)
            && root.TryGetProperty("value", out var value))
            return value;

        return root;
    }

    private static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>Число из записи реестра; нет или не число — ноль (ноль значит «нечего сравнивать», не «давно»).</summary>
    private static long Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out var number)
            ? number
            : 0L;
}
