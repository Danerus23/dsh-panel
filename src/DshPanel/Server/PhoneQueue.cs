using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DshPanel.Server;

/// <summary>
/// ССЫЛКА НА ОТКРЫТЫЙ ПОТОК <c>session/control</c>. Калитке нужно ровно одно: жива ли ссылка —
/// чтобы не ждать baseline у мёртвого потока.
/// </summary>
public interface IPhoneQueueLink : IDisposable
{
    /// <summary>Жив ли поток прямо сейчас: <c>false</c> — движок закончил или связь пропала.</summary>
    bool Alive { get; }
}

/// <summary>
/// ДВЕРЬ ЧТЕНИЯ ОЧЕРЕДИ — <c>session/control</c>, отдельной дверью (контракт §5.1).
///
/// **Почему дверью, а не вызовом.** Очередь лежит в ПОТОКЕ живого состояния: <c>session/control</c>
/// начинает кадром <c>baseline</c>, а не отвечает одним вызовом. Значит дверь обязана уметь открыть
/// поток и закрыть его — и проверка подставляет свои кадры, не поднимая движок (как у живой ленты S1).
///
/// ⚠️ **Это ЧТЕНИЕ, а не новое имя движка:** <c>session/control</c> уже в белом списке
/// (<see cref="PhoneDecisions.Allowed"/>); S3 не расширяет список (§1.2).
/// </summary>
public sealed record PhoneControlDoors(
    Func<Action<string>, IPhoneQueueLink?> Open,
    Action<string> Log,
    Func<bool>? CanOpen = null)
{
    /// <summary>Есть ли вход СЕЙЧАС — вопрос, а не снимок (та же дисциплина, что у подписки S1).</summary>
    public bool Present => CanOpen?.Invoke() ?? true;

    /// <summary>Двери нет: открывать нечего и не появится.</summary>
    public static PhoneControlDoors None { get; } = new(_ => null, _ => { }, () => false);

    /// <summary>Дверь, которая открывается, когда появляется вход (ссылка входа спрашивается в миг открытия).</summary>
    public static PhoneControlDoors When(
        Func<bool> canOpen,
        Func<Action<string>, IPhoneQueueLink?> open,
        Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(canOpen);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(log);

        return new PhoneControlDoors(open, log, canOpen);
    }
}

/// <summary>
/// НАСТОЯЩАЯ ДВЕРЬ ЧТЕНИЯ ОЧЕРЕДИ: один <c>WS</c> мультиплексора на одно чтение, поток
/// <c>session/control</c> со своим <c>streamId</c> <c>phone-queue-N</c>. Адрес и cookie движка
/// спрашиваются В МОМЕНТ открытия — после перезапуска движка старое чтение больше не значит ничего.
///
/// **Доводы пустые** (<c>{}</c>): у <c>session/control</c> их нет вовсе (замер §2 `PHONE-LIVE.md`),
/// и попытка завернуть их в <c>request</c> даёт <c>gateway/arguments-invalid</c> (§0.7).
/// </summary>
public static class EngineControl
{
    /// <summary>Имя потока в мультиплексоре: <c>phone-queue-N</c>, у каждого чтения своё.</summary>
    public const string StreamPrefix = "phone-queue-";

    private static int _next;

    /// <summary>Следующий номер потока. Целый: номера только растут и не переиспользуются.</summary>
    public static int NextStream() => Interlocked.Increment(ref _next);

    /// <summary>Настоящие двери чтения очереди — тем же порядком, что у дверей событий и ленты.</summary>
    public static PhoneControlDoors Doors(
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

        return PhoneControlDoors.When(
            canOpen,
            onFrame => Open(baseUrl(), cookie(), timeout, onFrame, log),
            log);
    }

    /// <summary>ОТКРЫТЬ ПОТОК. <c>null</c> — не открылся; причина остаётся в журнале, телефону — слова.</summary>
    public static IPhoneQueueLink? Open(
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
            PhoneDecisions.SessionControlEndpoint,
            "{}",
            onFrame,
            log,
            announceLoss: false);
    }
}

/// <summary>
/// ОДИН ПУНКТ ОЧЕРЕДИ В ТОМ ВИДЕ, В КАКОМ ЕГО ВИДИТ ТЕЛЕФОН (контракт §5.2):
/// <c>id</c> (адрес пункта для «убрать»), превью текста, полная длина и место.
/// </summary>
public sealed record PhoneQueueItem(
    string Id,
    string Text,
    int Chars,
    string Placement,
    IReadOnlyList<PhoneQueueAttachment> Attachments,
    string RequestId,
    long? CreatedAt)
{
    /// <summary>
    /// Место пункта: ОДНО — «ждёт следующего хода» (движок: <c>next-turn</c>, <c>followup()</c>).
    ///
    /// ⚠️ «Пойдёт в текущий ход» (<c>next-step</c>, после <c>steer()</c>) телефону НЕ ОТДАЁТСЯ ВОВСЕ:
    /// пункт уже ушёл в текущий ход, и показывать его в очереди значило бы обещать несуществующее.
    /// Раньше группа читалась как <c>steering</c> — после «вклинить» пункт возвращался на экран
    /// (находка приёмки 15.11.2026).
    /// </summary>
    public const string Queued = "queued";
}

/// <summary>
/// ВЛОЖЕНИЕ ПУНКТА ОЧЕРЕДИ — ровно то, что нужно телефону, чтобы нарисовать миниатюру и открыть
/// полный кадр: id (он же адрес двери чтения), тип и байты.
///
/// **Один объект на ФОТО, а не на сообщение** (замер t2 §5): серия из пяти — это пять ссылок и пять
/// чтений двери вложения. <see cref="Bytes"/> — вес ХРАНИМОГО объекта; телефон им не решает ничего,
/// но он есть в ответе движка, и врать о нём нечестно.
/// </summary>
/// ⚠️ **DEF-354:** <see cref="Width"/> и <see cref="Height"/> — НЕ для телефона: в JSON очереди
/// по-прежнему только id/mediaType/bytes (<see cref="Render"/>). Они нужны калитке: главная линия
/// 0.3.0-rc.4 читает кадр только по полной ссылке, и правка фото-пункта передаёт её движку целиком.
/// </summary>
public sealed record PhoneQueueAttachment(string Id, string MediaType, int Bytes, int Width, int Height);

/// <summary>ПУНКТ, У КОТОРОГО ВРЕМЯ НЕ ИЗВЕСТНО: id пункта и <c>source.rpcId</c> — по нему его ищет карта.</summary>
public readonly record struct PhoneQueueTime(string Id, string RequestId);

/// <summary>
/// ЧТО ПРОЧИТАЛОСЬ ИЗ BASELINE. <see cref="State"/> — <c>ok</c>, <c>no-live</c> или <c>error</c>;
/// <see cref="Error"/> — машинная причина для журнала (телефону уходят слова, не код);
/// счётчики отброшенного — для журнала (контракт §9.3).
/// </summary>
public sealed record PhoneQueueView(
    string Json,
    string State,
    int Total,
    int Shown,
    bool HasMore,
    int LiveSessions,
    int DroppedShape,
    int DroppedService,
    int Trimmed,
    string Error,
    long AsOfSeq,
    IReadOnlyList<PhoneQueueTime> Unknown,
    int DroppedAttachment)
{
    public bool Ok => State is "ok" or "no-live";
}

/// <summary>
/// ОЧЕРЕДЬ ОДНОЙ СЕССИИ ИЗ ПРОЕКЦИИ <c>inbox</c> (контракт §5).
///
/// ⚠️ **ИСТОЧНИК РОВНО ОДИН, и это поправка §0.1.** Baseline <c>session/control</c> в 0.2.1 отдаёт
/// <c>{projections}</c> и НЕ содержит <c>queues</c>/<c>jobs</c>. Читать <c>baseline.value.queues</c>
/// значило бы получить пустую очередь ВСЕГДА (мутация M1). Очередь — это
/// <c>baseline.value.projections[&lt;sessionId&gt;].values.inbox</c> =
/// <c>{"next-turn":[…],"next-step":[…]}</c>.
///
/// **ЧТО ОТДАЁТСЯ: ТОЛЬКО <c>next-turn</c>** → место <c>queued</c> (S3b-UI, находка приёмки
/// 15.11.2026). Группа <c>next-step</c> — это пункты, УЖЕ ушедшие в текущий ход (после «вклинить»);
/// они не очередь, и отдавать их обратно значило бы показывать владельцу вернувшийся пункт.
/// Порядок — порядок движка внутри группы.
///
/// **Только слова человека:** <c>source.kind == "user"</c> (§0.9). Служебные сообщения
/// (<c>user-approval</c> и подобные) телефону не видны и их <c>id</c> наружу не уезжает — иначе
/// телефон мог бы убрать чужой внутренний ввод.
/// </summary>
public static class PhoneQueue
{
    /// <summary>Сколько пунктов отдаём за один раз (контракт §5.3): больше — только «показаны первые N».</summary>
    public const int MaxItems = 20;

    /// <summary>Предел превью текста пункта: 300 знаков + многоточие (контракт §5.2).</summary>
    public const int MaxPreview = 300;

    /// <summary>Предел ОТВЕТА двери — 64 КиБ (контракт §5.3). Не влезло — режем с хвоста.</summary>
    public const int MaxBytes = 64 * 1024;

    public const string StateOk = "ok";
    public const string StateNoLive = "no-live";
    public const string StateError = "error";

    private static readonly JsonSerializerOptions Readable = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// ЭТО КАДР BASELINE? Дверь ждёт именно его и не разбирает чужие кадры потока
    /// (<c>ready</c>, <c>item</c> с журналом и т. п.) как очередь.
    /// </summary>
    public static bool IsBaseline(string? frame)
    {
        if (string.IsNullOrWhiteSpace(frame)) return false;

        try
        {
            using var document = JsonDocument.Parse(frame!);

            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object) return false;

            var value = Unwrap(root);

            return value.ValueKind == JsonValueKind.Object
                && string.Equals(Text(value, "type"), "baseline", StringComparison.Ordinal);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// ПРОЧИТАТЬ ОЧЕРЕДЬ ИЗ BASELINE. <paramref name="noLiveWords"/> — слова для состояния
    /// <c>no-live</c> (их печатает калитка на языке телефона, а не этот файл).
    ///
    /// <paramref name="clock"/> — ОТКУДА БЕРЁТСЯ ВРЕМЯ ПУНКТА. В `inbox` времени нет вовсе (замер
    /// t2 §4), и выдумывать его этот файл не имеет права: нет ответа — <c>createdAt: null</c>
    /// и пункт попадает в <see cref="PhoneQueueView.Unknown"/> — по нему калитка и решает,
    /// читать ли страницу ленты.
    /// </summary>
    public static PhoneQueueView Read(
        string? frame, string sessionId, string noLiveWords, int maxBytes = MaxBytes, PhoneQueueClock? clock = null)
    {
        JsonElement root;

        try
        {
            using var document = JsonDocument.Parse(frame ?? string.Empty);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return Failed("frame");

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Failed("frame");
        }

        var baseline = Unwrap(root);

        if (baseline.ValueKind != JsonValueKind.Object) return Failed("baseline");

        if (!baseline.TryGetProperty("value", out var payload) || payload.ValueKind != JsonValueKind.Object)
            return Failed("baseline-value");

        if (!payload.TryGetProperty("projections", out var projections) || projections.ValueKind != JsonValueKind.Object)
            return Failed("projections");

        var live = 0;

        foreach (var _ in projections.EnumerateObject()) live++;

        // БЛОКА СЕССИИ НЕТ — это НЕ «очередь пуста» (контракт §5.3): baseline содержит только ЖИВЫЕ
        // сессии, и закрытый экран честно даёт «неизвестна», а не пустой список.
        if (!projections.TryGetProperty(sessionId, out var box) || box.ValueKind != JsonValueKind.Object)
            return NoLive(sessionId, live, noLiveWords);

        if (!box.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Object)
            return Failed("values");

        // `asOfSeq` — НОМЕР ЖУРНАЛА, до которого проекция считается. Он же — `throughSeq` для
        // `session/page`, когда калитка идёт за временем пунктов (замер t2 §4). Нет числа — 0,
        // и страница не читается вовсе (лучше null времени, чем страница «до нуля»).
        var asOfSeq = Number(box, "asOfSeq");

        JsonElement? inbox = null;

        if (values.TryGetProperty("inbox", out var inboxBox))
        {
            // Базовая форма: `inbox` — объект. Ноль и отсутствие различать не нужно (оба — пусто),
            // а ЛЮБАЯ другая форма — это не очередь: молчаливая пустота была бы ложью.
            if (inboxBox.ValueKind == JsonValueKind.Object) inbox = inboxBox;
            else if (inboxBox.ValueKind != JsonValueKind.Null) return Failed("inbox");
        }

        return Queue(inbox, sessionId, live, maxBytes, asOfSeq, clock);
    }
    /// <summary>
    /// СОБРАТЬ ОТВЕТ ИЗ ПРОЕКЦИИ <c>inbox</c> — ОДНО МЕСТО НА ДВА ВХОДА: разовое чтение двери D4
    /// (<see cref="Read"/>) и живой кадр очереди в ленте (<see cref="Live"/>). Разойдись они —
    /// телефон читал бы одну форму с D4 и другую из SSE на одной и той же очереди.
    /// <paramref name="inbox"/> — <c>null</c>: очередь пуста (проекции нет или она нулевая).
    /// </summary>
    private static PhoneQueueView Queue(
        JsonElement? inbox, string sessionId, int live, int maxBytes, long asOfSeq, PhoneQueueClock? clock)
    {
        if (maxBytes <= 0) maxBytes = MaxBytes;

        var items = new List<PhoneQueueItem>();
        var total = 0;
        var droppedShape = 0;
        var droppedService = 0;
        var droppedAttachment = 0;

        if (inbox is { } box)
        {
            // ТОЛЬКО next-turn: next-step — уже ушедшие в текущий ход, их в очереди нет
            // (S3b-UI, находка приёмки 15.11.2026: после steer пункт возвращался на экран).
            Collect(
                box, "next-turn", PhoneQueueItem.Queued, items, clock,
                ref total, ref droppedShape, ref droppedService, ref droppedAttachment);
        }

        // ЧЕГО ВРЕМЯ НЕ ЗНАЕТ НИКТО — НАЗВАНО СПИСКОМ, а НЕ ВЫДУМАНО ЧИСЛОМ (замер t2 §4):
        // по этому списку калитка идёт за `session/page`, и только потом ставит null.
        var unknown = new List<PhoneQueueTime>();

        foreach (var item in items)
        {
            if (item.CreatedAt is null) unknown.Add(new PhoneQueueTime(item.Id, item.RequestId));
        }

        var shown = items.Count;
        var hasMore = total > shown;
        var json = Render(sessionId, total, items, hasMore);

        // ПРЕДЕЛ ОТВЕТА — 64 КиБ. Режем С ХВОСТА (дальние пункты телефон увидит, перечитав очередь),
        // а не режем текст пункта: пункт с обрезанным текстом человек прочитал бы как полный.
        var trimmed = 0;

        while (items.Count > 0 && Encoding.UTF8.GetByteCount(json) > maxBytes)
        {
            items.RemoveAt(items.Count - 1);
            trimmed++;
            hasMore = true;

            json = Render(sessionId, total, items, hasMore);
        }

        // ОТРЕЗАННЫЕ С ХВОСТА ТОЖЕ БЕЗ ВРЕМЕНИ — в списке их нет, и это верно: телефон их не увидел.
        if (trimmed > 0)
        {
            var kept = new HashSet<string>(items.Select(item => item.Id), StringComparer.Ordinal);

            unknown.RemoveAll(item => !kept.Contains(item.Id));
        }

        return new PhoneQueueView(
            json, StateOk, total, items.Count, hasMore, live, droppedShape, droppedService, trimmed,
            string.Empty, asOfSeq, unknown, droppedAttachment);
    }
    /// <summary>
    /// ЧТО ПРИНЁС ЖИВОЙ КАДР: очередь этой сессии, чужая проекция или «не наше».
    /// <see cref="Projection"/> — кадр был проекцией (для счёта отброшенного по образцу белого списка).
    /// </summary>
    public readonly record struct PhoneQueueLive(PhoneQueueView? View, bool Projection);

    /// <summary>
    /// ОЧЕРЕДЬ ИЗ ЖИВОГО КАДРА <c>session/control</c> — ДЛЯ ЛЕНТЫ (S4a, R1 §2.2).
    ///
    /// **Два входа и оба нужны:** первый кадр потока — <c>baseline</c>, и очередь в нём лежит в
    /// <c>value.projections[&lt;sessionId&gt;].values.inbox</c>; дальше приходят кадры
    /// <c>{type:'projection',sessionId,key,value,seq}</c>, и очередь — это <c>key='inbox'</c>.
    ///
    /// ⚠️ **Фильтр по двум полям сразу — <c>sessionId</c> И <c>key</c>.** В одном потоке лежат
    /// проекции ВСЕХ живых сессий и всех ключей: без фильтра телефону уехали бы
    /// <c>workingDirectory</c> (путь владельца) и <c>turnOutline</c> (тексты ходов). Чужое
    /// отбрасывается ДО сборки JSON, а не после.
    ///
    /// <c>null</c> в <see cref="PhoneQueueLive.View"/> — очередь молчит: кадр не про эту сессию,
    /// не про этот ключ или не той формы. Ложного «пусто» здесь нет.
    /// </summary>
    public static PhoneQueueLive Live(
        string? frame, string sessionId, string noLiveWords, int maxBytes = MaxBytes, PhoneQueueClock? clock = null)
    {
        if (string.IsNullOrWhiteSpace(frame)) return default;

        JsonElement root;

        try
        {
            using var document = JsonDocument.Parse(frame!);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return default;

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return default;
        }

        var value = Unwrap(root);

        if (value.ValueKind != JsonValueKind.Object) return default;

        var type = Text(value, "type");

        if (string.Equals(type, "baseline", StringComparison.Ordinal))
        {
            if (!value.TryGetProperty("value", out var payload) || payload.ValueKind != JsonValueKind.Object)
                return default;

            if (!payload.TryGetProperty("projections", out var projections) || projections.ValueKind != JsonValueKind.Object)
                return default;

            var live = 0;

            foreach (var _ in projections.EnumerateObject()) live++;

            // БЛОКА СЕССИИ НЕТ — «неизвестна», а не «пусто» (та же дисциплина, что у D4).
            if (!projections.TryGetProperty(sessionId, out var box) || box.ValueKind != JsonValueKind.Object)
                return new PhoneQueueLive(NoLive(sessionId, live, noLiveWords), false);

            if (!box.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Object)
                return default;

            return new PhoneQueueLive(Inbox(values, sessionId, live, maxBytes, clock), false);
        }

        // КАДР ПРОЕКЦИИ: чужое — отброшено, но СЧИТАЕТСЯ (журнал говорит числом, без имён).
        if (!string.Equals(type, "projection", StringComparison.Ordinal)) return default;

        if (!string.Equals(Text(value, "sessionId"), sessionId, StringComparison.Ordinal)
            || !string.Equals(Text(value, "key"), "inbox", StringComparison.Ordinal))
            return new PhoneQueueLive(null, true);

        if (!value.TryGetProperty("value", out var inbox)) return new PhoneQueueLive(null, true);

        if (inbox.ValueKind == JsonValueKind.Object)
            return new PhoneQueueLive(Queue(inbox, sessionId, 0, maxBytes, 0, clock), true);

        // `inbox` стал нулём — очередь честно пуста.
        return inbox.ValueKind == JsonValueKind.Null
            ? new PhoneQueueLive(Queue(null, sessionId, 0, maxBytes, 0, clock), true)
            : new PhoneQueueLive(null, true);
    }

    /// <summary>Проекция <c>inbox</c> ИЗ <c>values</c> — одна форма на baseline и на кадр изменения.
    /// <c>null</c> — проекция не той формы: очередь молчит, а не врёт пустотой.</summary>
    private static PhoneQueueView? Inbox(
        JsonElement values, string sessionId, int live, int maxBytes, PhoneQueueClock? clock)
    {
        if (!values.TryGetProperty("inbox", out var inbox)) return Queue(null, sessionId, live, maxBytes, 0, clock);

        return inbox.ValueKind switch
        {
            JsonValueKind.Object => Queue(inbox, sessionId, live, maxBytes, 0, clock),
            JsonValueKind.Null => Queue(null, sessionId, live, maxBytes, 0, clock),
            _ => null,
        };
    }

    private static void Collect(
        JsonElement inbox,
        string group,
        string placement,
        List<PhoneQueueItem> items,
        PhoneQueueClock? clock,
        ref int total,
        ref int droppedShape,
        ref int droppedService,
        ref int droppedAttachment)
    {
        if (!inbox.TryGetProperty(group, out var list) || list.ValueKind != JsonValueKind.Array) return;

        foreach (var message in list.EnumerateArray())
        {
            if (message.ValueKind != JsonValueKind.Object)
            {
                droppedShape++;
                continue;
            }

            var id = Text(message, "id");

            if (!PhoneTaskBody.ValidId(id))
            {
                droppedShape++;
                continue;
            }

            // ТОЛЬКО СЛОВО ЧЕЛОВЕКА (§0.9): служебный ввод движка телефону не принадлежит.
            if (!IsUser(message))
            {
                droppedService++;
                continue;
            }

            var text = Content(message);

            // ВЛОЖЕНИЯ — ПО ОДНОМУ НА ФОТО (замер t2 §5). Ссылка без годного id фотографией
            // не считается и считается отдельно: телефон не должен узнать id, который
            // дверь вложения всё равно отвергнет.
            var attachments = Attachments(message, ref droppedAttachment);

            var request = Source(message, "rpcId");

            total++;

            if (items.Count < MaxItems)
            {
                items.Add(new PhoneQueueItem(
                    id,
                    PhoneMasks.Cut(PhoneMasks.Mask(text), MaxPreview),
                    text.Length,
                    placement,
                    attachments,
                    request,
                    clock?.Invoke(id, request)));
            }
        }
    }

    /// <summary>
    /// ФОТО ПУНКТА: блоки <c>content</c> вида <c>image</c> и их <c>attachment</c> (форма — одна и та же
    /// в ленте и в inbox, замер t2 §5). Годным считается только <c>sha256:</c>-адрес в форме двери
    /// вложения: иначе телефон получил бы ссылку, которую дверь отвергнет СВОИМ словом.
    /// </summary>
    private static IReadOnlyList<PhoneQueueAttachment> Attachments(JsonElement message, ref int dropped)
    {
        var found = new List<PhoneQueueAttachment>();

        if (!message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            return found;

        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object) continue;
            if (!string.Equals(Text(block, "type"), "image", StringComparison.Ordinal)) continue;

            if (!block.TryGetProperty("attachment", out var attachment) || attachment.ValueKind != JsonValueKind.Object)
            {
                dropped++;
                continue;
            }

            var id = Text(attachment, "attachmentId");

            if (!PhoneAttachment.ValidId(id))
            {
                dropped++;
                continue;
            }

            found.Add(new PhoneQueueAttachment(
                id,
                Text(attachment, "mediaType"),
                (int)Math.Clamp(Number(attachment, "bytes"), 0L, int.MaxValue),
                (int)Math.Clamp(Number(attachment, "width"), 0L, int.MaxValue),
                (int)Math.Clamp(Number(attachment, "height"), 0L, int.MaxValue)));
        }

        return found;
    }

    /// <summary>
    /// ПОЛНЫЕ ССЫЛКИ ФОТО ПУНКТА ИЗ КАДРА ОЧЕРЕДИ (DEF-354) — тот же вход, что у живого потока
    /// (<see cref="PhoneLiveFrames.AttachmentRefs"/>), только форма <c>session/control</c>:
    /// <c>baseline.value.projections[&lt;сессия&gt;].values.inbox</c> и кадр
    /// <c>{type:'projection', sessionId, key:'inbox', value}</c>. Обе группы (<c>next-turn</c> и
    /// <c>next-step</c>): правка фото-пункта ищет в обеих.
    /// </summary>
    public static IReadOnlyList<PhoneAttachmentRef> AttachmentRefs(string? frame, string sessionId)
    {
        var refs = new List<PhoneAttachmentRef>();

        if (string.IsNullOrWhiteSpace(frame)) return refs;

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(frame!);
        }
        catch (JsonException)
        {
            return refs;
        }

        using (document)
        {
            var value = Unwrap(document.RootElement);

            if (value.ValueKind != JsonValueKind.Object) return refs;

            var type = Text(value, "type");

            JsonElement inbox;

            if (string.Equals(type, "baseline", StringComparison.Ordinal))
            {
                if (!value.TryGetProperty("value", out var payload) || payload.ValueKind != JsonValueKind.Object) return refs;
                if (!payload.TryGetProperty("projections", out var projections) || projections.ValueKind != JsonValueKind.Object) return refs;
                if (!projections.TryGetProperty(sessionId, out var box) || box.ValueKind != JsonValueKind.Object) return refs;
                if (!box.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Object) return refs;
                if (!values.TryGetProperty("inbox", out inbox)) return refs;
            }
            else if (string.Equals(type, "projection", StringComparison.Ordinal))
            {
                if (!string.Equals(Text(value, "sessionId"), sessionId, StringComparison.Ordinal)
                    || !string.Equals(Text(value, "key"), "inbox", StringComparison.Ordinal))
                    return refs;
                if (!value.TryGetProperty("value", out inbox)) return refs;
            }
            else
            {
                return refs;
            }

            if (inbox.ValueKind != JsonValueKind.Object) return refs;

            foreach (var group in new[] { "next-turn", "next-step" })
            {
                if (!inbox.TryGetProperty(group, out var list) || list.ValueKind != JsonValueKind.Array) continue;

                foreach (var message in list.EnumerateArray())
                {
                    if (message.ValueKind != JsonValueKind.Object) continue;

                    var dropped = 0;

                    foreach (var photo in Attachments(message, ref dropped))
                        refs.Add(new PhoneAttachmentRef(photo.Id, photo.MediaType, photo.Bytes, photo.Width, photo.Height));
                }
            }
        }

        return refs;
    }

    /// <summary>Поле <c>source.&lt;name&gt;</c> сообщения — пусто, если источник не объект.</summary>
    private static string Source(JsonElement message, string name) =>
        message.TryGetProperty("source", out var source) && source.ValueKind == JsonValueKind.Object
            ? Text(source, name)
            : string.Empty;
    /// <summary>Слово человека или служебное сообщение движка. Нет <c>source.kind</c> — служебное.</summary>
    private static bool IsUser(JsonElement message) =>
        message.TryGetProperty("source", out var source)
        && source.ValueKind == JsonValueKind.Object
        && string.Equals(Text(source, "kind"), "user", StringComparison.Ordinal);

    /// <summary>Текст сообщения: блоки <c>content</c> типа <c>text</c>, склеенные переводом строки.</summary>
    private static string Content(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            return string.Empty;

        var text = new StringBuilder();

        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object) continue;

            if (!string.Equals(Text(block, "type"), "text", StringComparison.Ordinal)) continue;

            if (!block.TryGetProperty("text", out var value) || value.ValueKind != JsonValueKind.String) continue;

            if (text.Length > 0) text.Append('\n');

            text.Append(value.GetString());
        }

        return text.ToString().Trim();
    }

    private static string Render(
        string sessionId, int total, IReadOnlyList<PhoneQueueItem> items, bool hasMore)
    {
        var json = new StringBuilder();

        json.Append("{\"ok\":true,\"state\":\"").Append(StateOk).Append("\",\"sessionId\":").Append(Quote(sessionId));
        json.Append(",\"total\":").Append(total.ToString(CultureInfo.InvariantCulture));
        json.Append(",\"shown\":").Append(items.Count.ToString(CultureInfo.InvariantCulture));
        json.Append(",\"hasMore\":").Append(hasMore ? "true" : "false");
        json.Append(",\"items\":[");

        for (var index = 0; index < items.Count; index++)
        {
            if (index > 0) json.Append(',');

            var item = items[index];

            json.Append("{\"id\":").Append(Quote(item.Id));
            json.Append(",\"text\":").Append(Quote(item.Text));
            json.Append(",\"chars\":").Append(item.Chars.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"placement\":").Append(Quote(item.Placement));

            // ВЛОЖЕНИЯ — МАССИВОМ (пустой, если фото нет): телефон рисует по ним ленту и группу «+N».
            json.Append(",\"attachments\":[");

            for (var photo = 0; photo < item.Attachments.Count; photo++)
            {
                if (photo > 0) json.Append(',');

                var attachment = item.Attachments[photo];

                json.Append("{\"id\":").Append(Quote(attachment.Id));
                json.Append(",\"mediaType\":").Append(Quote(attachment.MediaType));
                json.Append(",\"bytes\":").Append(attachment.Bytes.ToString(CultureInfo.InvariantCulture));
                json.Append('}');
            }

            json.Append(']');

            // ВРЕМЯ — ЧИСЛОМ ИЛИ null: NULL ЗНАЧИТ «НЕ ЗНАЕМ», а не «сейчас» (замер t2 §4).
            json.Append(",\"createdAt\":");

            if (item.CreatedAt is { } at) json.Append(at.ToString(CultureInfo.InvariantCulture));
            else json.Append("null");

            json.Append('}');
        }

        json.Append("]}");

        return json.ToString();
    }

    private static PhoneQueueView NoLive(string sessionId, int live, string words) =>
        new(
            "{\"ok\":true,\"state\":\"" + StateNoLive + "\",\"sessionId\":" + Quote(sessionId)
            + ",\"total\":0,\"shown\":0,\"hasMore\":false,\"items\":[],\"message\":" + Quote(words) + "}",
            StateNoLive,
            0,
            0,
            false,
            live,
            0,
            0,
            0,
            string.Empty,
            0,
            Array.Empty<PhoneQueueTime>(),
            0);
    private static PhoneQueueView Failed(string problem) =>
        new(string.Empty, StateError, 0, 0, false, 0, 0, 0, 0, problem, 0, Array.Empty<PhoneQueueTime>(), 0);
    /// <summary>Развернуть кадр потока: <c>{type:'item',value:{…}}</c> → <c>value</c>.</summary>
    private static JsonElement Unwrap(JsonElement root)
    {
        if (string.Equals(Text(root, "type"), "item", StringComparison.Ordinal)
            && root.TryGetProperty("value", out var value))
            return value;

        return root;
    }

    /// <summary>ЧИСЛО ИЗ ОБЪЕКТА: нет поля или не число — 0 (это подпись, а не решение).</summary>
    private static long Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out var number)
            ? number
            : 0L;

    private static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>
    /// ДОВОДЫ <c>session/page</c> — ТОЛЬКО НУЖНОЕ: адрес сессии, номер журнала и сколько записей просим.
    /// Форма — замер <c>docs\PHONE-LIVE.md</c> §2: <c>{request:{address:{kind:'session',sessionId},
    /// throughSeq, maxMessages}}</c>. <c>throughSeq</c> — это <c>asOfSeq</c> проекции `inbox`.
    /// </summary>
    public static string PageArguments(
        string sessionId, long throughSeq, int maxMessages = PhoneQueueTimes.PageMessages)
    {
        var messages = Math.Clamp(maxMessages, 1, PhoneQueueTimes.PageMessages);

        return "{\"request\":{\"address\":{\"kind\":\"session\",\"sessionId\":" + Quote(sessionId)
            + "},\"throughSeq\":" + throughSeq.ToString(CultureInfo.InvariantCulture)
            + ",\"maxMessages\":" + messages.ToString(CultureInfo.InvariantCulture) + "}}";
    }

    /// <summary>
    /// ВРЕМЯ ПУНКТОВ ИЗ ОТВЕТА <c>session/page</c>: события <c>agent/inbox/spliced</c> несут <c>time</c>
    /// (эпоха мс) и <c>inserted[]</c> — ровно туда движок кладёт новый пункт (замер t2 §4).
    ///
    /// **Время пункта — ПЕРВОЕ событие, где он появился:** steer/edit/remove пишут те же события с тем же
    /// id, и брать последнее значило бы показывать время ПРАВКИ вместо времени постановки.
    /// Записи принимаются и в обёртке <c>{type:'event',event:{…}}</c>, и без неё: форма транспорта —
    /// не повод молча потерять время.
    /// </summary>
    public static IReadOnlyList<PhoneQueueMoment> PageTimes(string? body)
    {
        var moments = new List<PhoneQueueMoment>();

        if (string.IsNullOrWhiteSpace(body)) return moments;

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(body!);
        }
        catch (JsonException)
        {
            return moments;
        }

        using (document)
        {
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object) return moments;

            if (!root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object)
                return moments;

            if (!result.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object)
                return moments;

            if (!value.TryGetProperty("records", out var records) || records.ValueKind != JsonValueKind.Array)
                return moments;

            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var record in records.EnumerateArray())
            {
                if (record.ValueKind != JsonValueKind.Object) continue;

                var wire = record;

                if (record.TryGetProperty("event", out var inner) && inner.ValueKind == JsonValueKind.Object)
                    wire = inner;

                if (!string.Equals(Text(wire, "type"), "agent/inbox/spliced", StringComparison.Ordinal)) continue;

                var time = Number(wire, "time");

                if (time <= 0) continue;

                if (!wire.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) continue;

                if (!data.TryGetProperty("inserted", out var inserted) || inserted.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var message in inserted.EnumerateArray())
                {
                    var id = Text(message, "id");

                    if (id.Length == 0 || !seen.Add(id)) continue;

                    moments.Add(new PhoneQueueMoment(id, time));
                }
            }
        }

        return moments;
    }

    /// <summary>
    /// ФОТО ПУНКТА — ДЛЯ ДВЕРИ ПРАВКИ (вариант B, S3b-UI). <c>true</c> — пункт найден; он ищется
    /// в ОБЕИХ группах: ушедший в «текущий ход» пункт тоже можно пересоздать — он ещё жив у движка.
    ///
    /// **Зачем калитке это знать.** <c>session/updateQueue edit</c> принимает ТОЛЬКО текст и ЗАМЕНЯЕТ
    /// содержимое целиком (замер t2 §2): правка фото-пункта стёрла бы фотографии. Поэтому калитка
    /// читает кадры сама (<c>session/attachment</c>) и пересоздаёт пункт через <c>session/prompt</c>
    /// — «теми же фото» (решение владельца, вариант B).
    ///
    /// Ссылки годны ТОЛЬКО с <c>sha256:</c>-адресом — тот же отбор, что у очереди: калитка не должна
    /// читать id, который дверь вложения отвергнет своим словом.
    /// </summary>
    public static bool ItemPhotos(
        string? frame, string sessionId, string itemId, out IReadOnlyList<PhoneQueueAttachment> photos)
    {
        photos = Array.Empty<PhoneQueueAttachment>();

        if (string.IsNullOrWhiteSpace(frame)) return false;

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(frame!);
        }
        catch (JsonException)
        {
            return false;
        }

        using (document)
        {
            var root = Unwrap(document.RootElement);

            if (root.ValueKind != JsonValueKind.Object) return false;

            if (!root.TryGetProperty("value", out var payload) || payload.ValueKind != JsonValueKind.Object)
                return false;

            if (!payload.TryGetProperty("projections", out var projections) || projections.ValueKind != JsonValueKind.Object)
                return false;

            if (!projections.TryGetProperty(sessionId, out var box) || box.ValueKind != JsonValueKind.Object)
                return false;

            if (!box.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Object)
                return false;

            if (!values.TryGetProperty("inbox", out var inbox) || inbox.ValueKind != JsonValueKind.Object)
                return false;

            foreach (var group in new[] { "next-turn", "next-step" })
            {
                if (!inbox.TryGetProperty(group, out var list) || list.ValueKind != JsonValueKind.Array) continue;

                foreach (var message in list.EnumerateArray())
                {
                    if (message.ValueKind != JsonValueKind.Object) continue;
                    if (!string.Equals(Text(message, "id"), itemId, StringComparison.Ordinal)) continue;

                    var dropped = 0;

                    photos = Attachments(message, ref dropped);

                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Строка JSON в читаемом виде: кириллица и китайский — СЛОВАМИ, а не \uXXXX.</summary>
    private static string Quote(string? text) => JsonSerializer.Serialize(text ?? string.Empty, Readable);
}
/// <summary>
/// ФУНКЦИЯ ВРЕМЕНИ ПУНКТА: (id пункта, <c>source.rpcId</c>) → эпоха мс или <c>null</c>.
///
/// **Почему довод, а не поле в этом файле.** В проекции `inbox` времени нет вовсе (замер t2 §4),
/// и откуда его взять — знает КАЛИТКА (карта своих `requestId`, живая лента, страница журнала).
/// Очередь остаётся чистой функцией: ей дали карту — есть `createdAt`, не дали — честный `null`.
/// </summary>
public delegate long? PhoneQueueClock(string itemId, string requestId);

/// <summary>ОДНО ВРЕМЯ ИЗ ЖУРНАЛА: id пункта и эпоха мс, когда он появился в ленте.</summary>
public readonly record struct PhoneQueueMoment(string Id, long At);

/// <summary>
/// КАРТА ВРЕМЕНИ ПУНКТОВ — СВОЯ, В ПАМЯТИ КАЛИТКИ, С НАЗВАННЫМИ ПРЕДЕЛАМИ.
///
/// **Зачем.** В `inbox` времени нет (замер t2 §4), а экран показывает «14 нояб., 21:31:07». Три источника,
/// все три живут здесь:
///   1. **своё время отправки** (ключ `r:` — <c>requestId</c>): дверь prompt приняла и запомнила —
///      мгновенно и точно, но теряется при перезапуске панели;
///   2. **живая лента** (ключ `i:` — id пункта): событие `agent/inbox/spliced` несёт `time` и `inserted[]` —
///      источник правды, но только пока лента открыта;
///   3. **страница журнала** (`session/page`) — одно чтение при промахе, ≤ <see cref="PageMessages">
///      записей, не чаще раза в <see cref="PageLifetime"> на сессию (D4 опрашивают часто).
///
/// ⚠️ **Чего здесь нет: выдуманного времени.** Нет ответа — `null` и счёт в журнале (не «сейчас» и
/// не `updatedAt` сессии: замер показал, что `updatedAt` — время ПОСЛЕДНЕГО сообщения, а не пункта).
/// </summary>
public sealed class PhoneQueueTimes
{
    /// <summary>Сколько моментов помним: 4 экрана по 20 пунктов и «Следующее» в каждом — с запасом.</summary>
    public const int MaxEntries = 256;

    /// <summary>Сколько живёт момент — 30 минут: за это время пункт либо уехал, либо уже неактуален.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    /// <summary>Сколько записей просим у `session/page` — как у догона ленты (<c>maxMessages</c>).</summary>
    public const int PageMessages = 50;

    /// <summary>Как часто можно читать страницу на одну сессию — 30 с, как кэш архива и индекса сессий.</summary>
    public static readonly TimeSpan PageLifetime = TimeSpan.FromSeconds(30);

    private readonly Dictionary<string, (long At, DateTimeOffset Seen)> _moments = new(StringComparer.Ordinal);

    private readonly Dictionary<string, DateTimeOffset> _pages = new(StringComparer.Ordinal);

    private readonly object _gate = new();

    /// <summary>Сколько моментов лежит сейчас (для проверок и журнала).</summary>
    public int Count
    {
        get { lock (_gate) return _moments.Count; }
    }

    /// <summary>Запомнить время СВОЕГО запроса: <c>requestId</c> → когда приняли (часы — довод).</summary>
    public void PutRequest(string sessionId, string requestId, long atMs, DateTimeOffset now) =>
        Put(Key(sessionId, "r:" + requestId), atMs, now);

    /// <summary>Запомнить время ПУНКТОВ: id из <c>inserted[]</c> → время события.</summary>
    public void PutItems(string sessionId, IEnumerable<string> itemIds, long atMs, DateTimeOffset now)
    {
        foreach (var id in itemIds)
        {
            if (id.Length > 0) Put(Key(sessionId, "i:" + id), atMs, now);
        }
    }

    /// <summary>Время своего запроса — <c>false</c>, если не знаем или протухло.</summary>
    public bool TryRequest(string sessionId, string requestId, DateTimeOffset now, out long atMs) =>
        Try(Key(sessionId, "r:" + requestId), now, out atMs);

    /// <summary>Время пункта из ленты — <c>false</c>, если не знаем или протухло.</summary>
    public bool TryItem(string sessionId, string itemId, DateTimeOffset now, out long atMs) =>
        Try(Key(sessionId, "i:" + itemId), now, out atMs);

    /// <summary>
    /// ПОРА ЛИ ЧИТАТЬ СТРАНИЦУ ЖУРНАЛА. <c>true</c> — и место считается занятым СРАЗУ: иначе два
    /// одновременных чтения очереди сделали бы два чтения страницы по одному и тому же промаху.
    /// </summary>
    public bool TryTakePage(string sessionId, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (_pages.TryGetValue(sessionId, out var was) && now - was < PageLifetime) return false;

            Purge(now);

            _pages[sessionId] = now;

            return true;
        }
    }

    private static string Key(string sessionId, string slot) => (sessionId ?? string.Empty) + "\n" + slot;

    private void Put(string key, long atMs, DateTimeOffset now)
    {
        lock (_gate)
        {
            Purge(now);

            if (_moments.Count >= MaxEntries)
            {
                // Вытесняем САМЫЙ СТАРЫЙ по времени записи — порядок словаря ничего не значит.
                var oldest = default(string);
                var seen = DateTimeOffset.MaxValue;

                foreach (var pair in _moments)
                {
                    if (pair.Value.Seen >= seen) continue;

                    seen = pair.Value.Seen;
                    oldest = pair.Key;
                }

                if (oldest is not null) _moments.Remove(oldest);
            }

            _moments[key] = (atMs, now);
        }
    }

    private bool Try(string key, DateTimeOffset now, out long atMs)
    {
        lock (_gate)
        {
            if (!_moments.TryGetValue(key, out var moment))
            {
                atMs = 0;
                return false;
            }

            if (now - moment.Seen >= Lifetime)
            {
                _moments.Remove(key);
                atMs = 0;
                return false;
            }

            atMs = moment.At;
            return true;
        }
    }

    private void Purge(DateTimeOffset now)
    {
        if (_moments.Count == 0) return;

        List<string>? stale = null;

        foreach (var pair in _moments)
        {
            if (now - pair.Value.Seen < Lifetime) continue;

            (stale ??= new List<string>()).Add(pair.Key);
        }

        if (stale is null) return;

        foreach (var key in stale) _moments.Remove(key);
    }
}

/// <summary>
/// ЗАЩЁЛКА «ОДНО ДЕЙСТВИЕ ОЧЕРЕДИ В ПОЛЁТЕ» — ПО УСТРОЙСТВУ (F-1 ревью t11).
///
/// **Зачем она есть.** Спека §3 требует у `steer`/`edit` лимиты, а модель §9 называла проверку
/// `Второе_действие_очереди_в_полёте_отказ_429` без кода — обещание без защиты. Дверь правки
/// вдобавок на каждый вызов открывает поток `session/control` и ждёт baseline (до 3 с): без защёлки
/// один телефон мог запустить десяток параллельных правок, каждая со своим потоком к движку.
///
/// **Ключ — УСТРОЙСТВО, и это важно.** Два сопряжённых телефона — два человека; чужое действие не
/// должно запирать моё. А один телефон в двух вкладках — всё равно один человек и одно действие.
///
/// **Срок — страховка, а не норма:** дверь снимает защёлку в `finally` сразу, а <see cref="Lifetime"/>
/// (24 с) нужен только чтобы исключение или оборванное соединение не заперли телефон навсегда.
/// </summary>
public sealed class PhoneQueueActionLatch
{
    /// <summary>Сколько действие держит защёлку, если не снялось само (дверь отвечает за 12 с).</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(24);

    private readonly object _gate = new();

    private readonly Dictionary<string, DateTimeOffset> _taken = new(StringComparer.Ordinal);

    /// <summary>Сколько устройств сейчас в действии — для проверок и журнала, не для решений.</summary>
    public int Live
    {
        get
        {
            lock (_gate) return _taken.Count;
        }
    }

    /// <summary>ВЗЯТЬ ЗАЩЁЛКУ. <c>false</c> — у этого устройства действие уже в полёте.</summary>
    public bool TryTake(string deviceId, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;

        lock (_gate)
        {
            if (_taken.TryGetValue(deviceId, out var taken) && now - taken < Lifetime) return false;

            _taken[deviceId] = now;

            return true;
        }
    }

    /// <summary>СНЯТЬ ЗАЩЁЛКУ — зовётся в <c>finally</c>, чем бы дверь ни кончилась.</summary>
    public void Release(string deviceId)
    {
        lock (_gate) _taken.Remove(deviceId);
    }

    /// <summary>«Отвязать всё» — снимает защёлки у всех: пропуска больше нет ни у кого.</summary>
    public void Clear()
    {
        lock (_gate) _taken.Clear();
    }
}
