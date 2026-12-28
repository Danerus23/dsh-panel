using System.Globalization;
using System.Text;
using System.Text.Json;
using SkiaSharp;

namespace DshPanel.Server;

/// <summary>
/// ЧЕМ КОНЧИЛОСЬ ЧТЕНИЕ ВЛОЖЕНИЯ — три исхода, и у каждого СВОЙ код ответа двери.
///
/// **Почему исходов три, а не «удалось/не удалось».** Две беды требуют от человека РАЗНЫХ действий
/// (t4 §2.1, `60-states.md` §9: общее «не удалось» запрещено): «этого фото больше нет» — окончательно,
/// путь один — посмотреть на компьютере; «не открылось» — временно, действие одно — повторить.
/// Поэтому <see cref="Gone"/> — <c>404</c> с окончательным словом, <see cref="Unreadable"/> — <c>502</c>
/// со словом повтора. Третьего «пустого» ответа нет вовсе: молчание телефон прочитал бы как «фото есть,
/// но пустое».
/// </summary>
public enum PhoneAttachmentState
{
    /// <summary>Кадр пришёл — дверь отдаёт байты (<c>200</c>).</summary>
    Ok,

    /// <summary>
    /// Вложения НЕТ, оно ЧУЖОЕ или id поддельный — <c>404</c> и ОДНО слово на все три случая.
    ///
    /// ⚠️ **Одно слово — не лень, а правило (t3 §5, t4 §2.1).** Разные слова на «чужое» и «нет»
    /// рассказали бы перебирающему id, какое из двух он угадал, и отказ стал бы оракулом. Слово
    /// окончательное: движок вложений не удаляет вовсе (замер t2 §1), значит «больше не хранится»
    /// честно покрывает и «срок вышел», и «это не наше».
    /// </summary>
    Gone,

    /// <summary>Движок молчит, ответ не разобрался, байты не сложились или кадр больше потолка — <c>502</c>.</summary>
    Unreadable,
}

/// <summary>
/// ЧТО ПРОЧИТАЛОСЬ ИЗ ОТВЕТА ДВИЖКА: исход, тип ПО СИГНАТУРЕ, размеры и САМИ байты.
/// <see cref="Problem"/> — машинная причина для журнала (телефону уходят слова, не код движка).
/// </summary>
public sealed record PhoneAttachmentRead(
    PhoneAttachmentState State,
    string Problem,
    string ContentType,
    int Width,
    int Height,
    byte[] Bytes)
{
    /// <summary>Кадр есть — можно отдавать.</summary>
    public bool Ok => State == PhoneAttachmentState.Ok && Bytes.Length > 0;

    /// <summary>Вложения нет (или оно чужое) — одно окончательное слово.</summary>
    public bool Gone => State == PhoneAttachmentState.Gone;

    internal static PhoneAttachmentRead Failed(PhoneAttachmentState state, string problem) =>
        new(state, problem, string.Empty, 0, 0, Array.Empty<byte>());
}

/// <summary>
/// МИНИАТЮРА, СДЕЛАННАЯ КАЛИТКОЙ. <see cref="InRange"/> — попала ли она в 10–30 КБ (t4 §2, t3 §4):
/// у очень ровного кадра (однотонная стена) предел снизу недостижим даже на предельном качестве,
/// и это НАЗЫВАЕТСЯ, а не замалчивается. <see cref="Note"/> — фраза для отчёта и журнала.
/// </summary>
public sealed record PhoneThumbnail(byte[] Bytes, int Width, int Height, bool InRange, string Note);

/// <summary>
/// ПОЛНАЯ ССЫЛКА НА КАДР — ровно то, что главная линия 0.3.0 просит в <c>session/attachment</c>
/// (DEF-354): id, тип, байты, ширина и высота. Один id строкой принимала линия 0.2.1; 0.3.0-rc.4
/// отвергает такой довод на границе, поэтому калитка обязана помнить ссылку целиком — из записи
/// самой сессии, а не выдумывать поля по одному id.
/// </summary>
public sealed record PhoneAttachmentRef(string Id, string MediaType, int Bytes, int Width, int Height);


/// <summary>
/// ДВЕРЬ ЧТЕНИЯ ВЛОЖЕНИЯ — <c>session/attachment</c> (S3b-UI, контракт t2 §1, модель угроз §4).
///
/// **Чем это НЕ является.** Это не новое имя белого списка и не общая ветка <c>/api/&lt;имя&gt;</c>:
/// <c>session/attachment</c> в <see cref="PhoneDecisions.Allowed"/> НЕ добавляется (решение капитана §7,
/// находка F-03). Общая ветка уводила бы имя в движок напрямую и обошла бы ровно то, ради чего дверь
/// заведена: кэш, пределы, миниатюру и журнал. Вызов движка идёт своим путём, как у дверей очереди
/// и ленты — через <see cref="EngineRpcClient"/> (<see cref="PhoneGateDoors.Engine"/>).
///
/// **Что делает дверь, чего не делает движок (замер t2 §1):**
/// * движок отдаёт ТОЛЬКО нормализованный кадр (до ~4 МиБ → до ~5,6 МБ base64) — ни размера, ни
///   варианта «превью» у него нет. Миниатюру 64 для ленты делает калитка: декодирует, уменьшает
///   до <see cref="PreviewSide"/> и сжимает в JPEG, целясь в <see cref="PreviewMinBytes"/>…<see cref="PreviewMaxBytes"/>;
/// * движок отвечает <c>HTTP 200</c> И НА ОТКАЗ (отказ в теле) — дверь переводит это в настоящий код;
/// * кэш — свой (<see cref="PhoneAttachmentCache"/>): движок объектов не удаляет, поэтому «кэш калитки
///   и уборка — её собственная задача, не движка» (t2 §1).
///
/// ⚠️ **Чего здесь нет и не будет.** Ни SVG, ни HEIC: тип берётся ПО СИГНАТУРЕ из четырёх типов
/// движка (<see cref="PhoneImageType"/>), а не по слову телефона и не по слову движка. Никакого
/// <c>Content-Type</c> «как объявили»: объявленный тип — слово, а не факт о байтах.
/// </summary>
public static class PhoneAttachment
{
    /// <summary>
    /// ИМЯ ВЫЗОВА ДВИЖКА — ССЫЛКОЙ НА ОДНО МЕСТО (<see cref="PhoneDecisions.SessionAttachmentEndpoint"/>).
    /// Своего второго имени здесь не заводится: два имени одного вызова однажды разойдутся, и дверь
    /// позовёт то, чего в панели нет. Почему этого имени НЕТ в <see cref="PhoneDecisions.Allowed"/> —
    /// сказано там же, у самой константы (находка F-03, решение капитана §7).
    /// </summary>
    public const string Endpoint = PhoneDecisions.SessionAttachmentEndpoint;

    /// <summary>Адрес двери для телефона: <c>GET /api/phone/attachment?session=…&amp;id=…[&amp;size=…]</c>.</summary>
    public const string Path = "/api/phone/attachment";

    /// <summary>
    /// ЗАГОЛОВОК КЭША У САМОГО ОТВЕТА — <b>«private, no-store»</b>. У калитки все ответы идут
    /// с <c>no-store</c> (там личные слова), но фотография — личные ДАННЫЕ человека, и здесь важно
    /// ещё и <c>private</c>: промежуточный кэш (прокси в чужой сети) не должен сохранить кадр себе.
    /// </summary>
    public const string CacheControl = "private, no-store";

    /// <summary>Имя довода «какая сессия» — как у дверей ленты и очереди.</summary>
    public const string QuerySession = "session";

    /// <summary>Имя довода «какое вложение»: <c>sha256:&lt;64 hex&gt;</c> — контентно-адресный id движка.</summary>
    public const string QueryId = "id";

    /// <summary>Имя довода «какой вид кадра»: <c>preview</c> или <c>full</c> (по умолчанию — полный).</summary>
    public const string QuerySize = "size";

    /// <summary>Вид «миниатюра для ленты и очереди» (64–48 px на экране).</summary>
    public const string SizePreview = "preview";

    /// <summary>Вид «полный кадр для просмотра».</summary>
    public const string SizeFull = "full";

    /// <summary>Длина hex-части контентно-адресного id: <c>sha256:</c> + 64 знака.</summary>
    public const int Sha256HexLength = 64;

    /// <summary>Приставка id: движок адресует вложение его же хешем (замер t2 §1).</summary>
    public const string Sha256Prefix = "sha256:";

    /// <summary>
    /// ПОТОЛОК ПОЛНОГО КАДРА, какой дверь отдаёт телефону — <b>8 МиБ</b> (модель угроз §4).
    /// Движок нормализует кадр до ~4 МиБ (замер t2 §1), поэтому 8 МиБ — запас на смену нормализации,
    /// а не второй предел «на глаз»: всё, что больше, — <c>502</c> и число в журнале.
    /// </summary>
    public const int MaxFullBytes = 8 * 1024 * 1024;

    /// <summary>
    /// ПОТОЛОК СТОРОНЫ КАДРА ДЛЯ ССЫЛКИ — <b>32768 px</b>: подпись движка, а не второй предел «на глаз».
    /// Настоящие размеры (до 8192 px) сверяет движок по байтам; здесь только «число похоже на
    /// размер», иначе мусор из записи уехал бы в довод вызова.
    /// </summary>
    public const int MaxDimension = 32768;


    /// <summary>
    /// СТОРОНА МИНИАТЮРЫ — <b>128 px</b> (решение капитана §8, V4). На экране миниатюра 48–64,
    /// значит 128 — двойной запас под `dpr` 2 без второй пересылки кадра.
    /// </summary>
    public const int PreviewSide = 128;

    /// <summary>НИЖНЯЯ ГРАНИЦА МИНИАТЮРЫ — <b>10 КБ</b>: меньше — кадр на экране «мыльный».</summary>
    public const int PreviewMinBytes = 10 * 1024;

    /// <summary>ВЕРХНЯЯ ГРАНИЦА МИНИАТЮРЫ — <b>30 КБ</b>: больше — миниатюра стоит как сам кадр.</summary>
    public const int PreviewMaxBytes = 30 * 1024;

    /// <summary>
    /// СТУПЕНИ КАЧЕСТВА JPEG для миниатюры — от высокой к низкой. Перебор идёт по ним, а не «на глаз»:
    /// одна и та же ступень на ровном и на шумном кадре даёт разный вес, и правило обязано быть числом.
    /// </summary>
    public static IReadOnlyList<int> PreviewQualities { get; } = new[] { 90, 80, 70, 60, 50 };

    /// <summary>
    /// СТУПЕНИ СТОРОНЫ МИНИАТЮРЫ — от 128 вверх. Вверх идём ТОЛЬКО когда 128 не дотянула до 10 КБ:
    /// так «целься в 10–30 КБ» не превращается в «всегда 256».
    /// </summary>
    public static IReadOnlyList<int> PreviewSides { get; } = new[] { 128, 160, 192, 224, 256 };

    /// <summary>
    /// ГОДИТСЯ ЛИ id ВЛОЖЕНИЯ ПО ФОРМЕ: <c>sha256:</c> и ровно 64 шестнадцатеричных знака.
    ///
    /// **Зачем форма, если движок всё равно проверит принадлежность.** Отказ по форме стоит НОЛЬ
    /// вызовов движка, а перебор id — ровно то, ради чего в модели угроз заведены пределы (t3 §5).
    /// Поэтому «поддельный id» получает <c>404</c> тем же словом, что «нет», и до движка не доходит.
    /// </summary>
    public static bool ValidId(string? attachmentId)
    {
        var text = (attachmentId ?? string.Empty).Trim();

        if (text.Length != Sha256Prefix.Length + Sha256HexLength) return false;

        if (!text.StartsWith(Sha256Prefix, StringComparison.OrdinalIgnoreCase)) return false;

        for (var index = Sha256Prefix.Length; index < text.Length; index++)
        {
            var symbol = text[index];

            var hex = symbol is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';

            if (!hex) return false;
        }

        return true;
    }

    /// <summary>Пустой вид — «полный кадр»: так телефон просит просмотр, не называя вида вовсе.</summary>
    public static bool ValidSize(string? size) =>
        string.IsNullOrWhiteSpace(size)
        || string.Equals(size!.Trim(), SizePreview, StringComparison.OrdinalIgnoreCase)
        || string.Equals(size.Trim(), SizeFull, StringComparison.OrdinalIgnoreCase);

    /// <summary>Просят миниатюру (иначе — полный кадр).</summary>
    public static bool WantsPreview(string? size) =>
        string.Equals((size ?? string.Empty).Trim(), SizePreview, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// ДОВОДЫ ДВИЖКУ — РОВНО ТО, ЧТО ТРЕБУЕТ СХЕМА 0.3.0 (DEF-354): <c>sessionId</c> и ПОЛНАЯ
    /// ссылка <c>attachment</c> (<c>attachmentId</c>, <c>mediaType</c>, <c>bytes</c>, <c>width</c>,
    /// <c>height</c>). Один id строкой принимала линия 0.2.1; 0.3.0-rc.4 отвергает такой довод на
    /// границе (<c>gateway/input-invalid</c>) — и дверь получала отказ на КАЖДЫЙ кадр.
    /// Тип, размер и имя ОТ ТЕЛЕФОНА движку не уходят: ссылка берётся из записей самой сессии.
    /// </summary>
    public static string Arguments(string sessionId, PhoneAttachmentRef reference)
    {
        ArgumentNullException.ThrowIfNull(reference);

        return "{\"request\":{\"sessionId\":" + Json(sessionId)
            + ",\"attachment\":{\"attachmentId\":" + Json(reference.Id)
            + ",\"mediaType\":" + Json(reference.MediaType)
            + ",\"bytes\":" + reference.Bytes.ToString(CultureInfo.InvariantCulture)
            + ",\"width\":" + reference.Width.ToString(CultureInfo.InvariantCulture)
            + ",\"height\":" + reference.Height.ToString(CultureInfo.InvariantCulture) + "}}}";
    }

    /// <summary>ТИП КАДРА, КОТОРЫЙ ДВИЖОК ПРИНИМАЕТ, — тот же белый список, что у отправки фото.</summary>
    private static bool KnownMediaType(string mediaType) =>
        mediaType is PhoneImageType.Png or PhoneImageType.Jpeg or PhoneImageType.WebP or PhoneImageType.Gif;

    /// <summary>
    /// ГОДИТСЯ ЛИ ПОЛНАЯ ССЫЛКА: id по форме, тип из четырёх, байты и стороны положительные и в пределах.
    /// Одна проверка на оба входа — из записи и из пункта очереди (DEF-354): им нельзя разойтись.
    /// </summary>
    public static bool ValidRef(PhoneAttachmentRef? reference) =>
        reference is not null
        && ValidId(reference.Id)
        && KnownMediaType(reference.MediaType)
        && reference.Bytes > 0 && reference.Bytes <= MaxFullBytes
        && reference.Width > 0 && reference.Height > 0
        && reference.Width <= MaxDimension && reference.Height <= MaxDimension;

    /// <summary>
    /// ПОЛНАЯ ССЫЛКА ИЗ <c>content[].attachment</c> ЗАПИСИ (DEF-354). <c>null</c> — поле не годное:
    /// id не той формы, тип не из четырёх, байты/стороны не положительные или сверх потолка.
    /// Мусор из записи не становится доводом вызова движка.
    /// </summary>
    public static PhoneAttachmentRef? Ref(JsonElement attachment)
    {
        if (attachment.ValueKind != JsonValueKind.Object) return null;

        var reference = new PhoneAttachmentRef(
            Text(attachment, "attachmentId").Trim(),
            Text(attachment, "mediaType").Trim(),
            Number(attachment, "bytes"),
            Number(attachment, "width"),
            Number(attachment, "height"));

        return ValidRef(reference) ? reference : null;
    }

    /// <summary>ССЫЛКИ КАДРОВ СООБЩЕНИЯ — блоки <c>content</c> вида <c>image</c>, в порядке ленты.</summary>
    public static IReadOnlyList<PhoneAttachmentRef> Refs(JsonElement message)
    {
        var refs = new List<PhoneAttachmentRef>();

        if (message.ValueKind != JsonValueKind.Object
            || !message.TryGetProperty("content", out var content)
            || content.ValueKind != JsonValueKind.Array)
            return refs;

        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object) continue;
            if (!string.Equals(Text(block, "type"), "image", StringComparison.Ordinal)) continue;
            if (!block.TryGetProperty("attachment", out var attachment) || attachment.ValueKind != JsonValueKind.Object) continue;

            if (Ref(attachment) is { } reference) refs.Add(reference);
        }

        return refs;
    }

    /// <summary>
    /// НЕЙТРАЛЬНЫЕ КАТЕГОРИИ ОТКАЗА ДЛЯ ЖУРНАЛА (F-4 ревью t10).
    ///
    /// **Почему не код движка.** Код (`session/not-found`, `session/attachment-invalid`) несёт ИМЯ
    /// семейства движка и ничего не добавляет оператору: человеку все эти поводы говорят ОДНО слово.
    /// А в журнал панели имя движка не должно попадать вовсе (приёмка t10: «без имени движка»).
    /// Категорий ровно четыре (плюс `archived`/`shape` у двери — отказы до движка):
    /// * <see cref="ProblemMissing"/> — «нет такого» (оба кода движка и чужой id — одна беда);
    /// * <see cref="ProblemTransport"/> — ответа не было или он не дошёл;
    /// * <see cref="ProblemShape"/> — ответ есть, но не той формы;
    /// * <see cref="ProblemBig"/> — кадр больше нашего потолка.
    /// </summary>
    public const string ProblemMissing = "missing";

    /// <summary>Ответа не было (молчание, не-2xx, пустое тело).</summary>
    public const string ProblemTransport = "transport";

    /// <summary>Ответ есть, но форма не та (или коды движка не про «нет»).</summary>
    public const string ProblemShape = "shape";

    /// <summary>Кадр больше <see cref="MaxFullBytes"/>: в журнале категория `big`, без размера и без имени движка.</summary>
    public const string ProblemBig = "big";

    /// <summary>
    /// РАЗОБРАТЬ ОТВЕТ ДВИЖКА. Вход — конверт как есть (HTTP всегда 200, отказ в теле, замер t2 §1),
    /// выход — <see cref="PhoneAttachmentRead"/>. Код движка в <see cref="PhoneAttachmentRead.Problem"/>
    /// НЕ попадает: там НЕЙТРАЛЬНАЯ КАТЕГОРИЯ (см. выше) — журнал панели не называет движка ни в
    /// успехе, ни в отказе.
    ///
    /// <paramref name="requestedId"/> нужен для сверки: движок обязан вернуть ТОТ ЖЕ контентно-адресный
    /// id. Расхождение — не «чужой кадр», а непонятый ответ: отдавать телефону кадр, который просили
    /// не его, значит соврать о том, что показано.
    /// </summary>
    public static PhoneAttachmentRead Parse(PhoneEngineAnswer? answer, string requestedId)
    {
        if (answer is null || answer.Status == 0)
            return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemTransport);

        // НЕ-2XX ОТ ДВИЖКА — ТОЖЕ ТРАНСПОРТ: кода ответа в журнал не пишем (число — механика).
        if (!answer.Ok) return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemTransport);

        if (string.IsNullOrWhiteSpace(answer.Body))
            return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemTransport);

        JsonElement root;

        try
        {
            using var document = JsonDocument.Parse(answer.Body);

            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemShape);

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemShape);
        }

        if (!root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object)
            return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemShape);

        if (result.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
        {
            var code = Text(error, "code");

            // ДВА ИМЕНИ ОДНОЙ БЕДЫ: «такой сессии нет» и «кадр не упомянут в этой сессии» (замер t2 §1).
            // Оба — окончательные, и телефону они говорят ОДНО слово.
            if (string.Equals(code, "session/not-found", StringComparison.Ordinal)
                || string.Equals(code, "session/attachment-invalid", StringComparison.Ordinal))
            {
                return PhoneAttachmentRead.Failed(PhoneAttachmentState.Gone, ProblemMissing);
            }

            // ДРУГОЙ КОД ДВИЖКА — НЕ «НЕТ», а непонятый ответ: в журнале «shape», не имя кода.
            return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemShape);
        }

        if (!result.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object)
            return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemShape);

        if (!value.TryGetProperty("attachment", out var attachment) || attachment.ValueKind != JsonValueKind.Object)
            return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemShape);

        var echo = Text(attachment, "attachmentId");

        if (echo.Length > 0 && !string.Equals(echo, requestedId.Trim(), StringComparison.OrdinalIgnoreCase))
            return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemShape);

        var encoded = Text(value, "data");

        if (encoded.Length == 0) return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemShape);

        byte[] bytes;

        try
        {
            bytes = Convert.FromBase64String(encoded);
        }
        catch (FormatException)
        {
            return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemShape);
        }

        if (bytes.Length == 0) return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemShape);

        // ПОТОЛОК — ДО РАЗБОРА КАРТИНКИ: кадр в 40 МиБ не должен попадать в декодер «на всякий случай».
        if (bytes.Length > MaxFullBytes)
            return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemBig);

        // ТИП — ПО СИГНАТУРЕ (t3 §5, t4 §2): объявленный движком тип только сверяется, но решает байты.
        var mediaType = PhoneImageType.Detect(bytes);

        if (mediaType.Length == 0) return PhoneAttachmentRead.Failed(PhoneAttachmentState.Unreadable, ProblemShape);

        var width = Number(attachment, "width");
        var height = Number(attachment, "height");

        return new PhoneAttachmentRead(PhoneAttachmentState.Ok, string.Empty, mediaType, width, height, bytes);
    }

    /// <summary>
    /// СДЕЛАТЬ МИНИАТЮРУ: декодировать кадр, уменьшить по длинной стороне и сжать в JPEG, целясь
    /// в <see cref="PreviewMinBytes"/>…<see cref="PreviewMaxBytes"/>.
    ///
    /// **Порядок перебора назван числами, а не «подобрать на глаз»:** стороны от
    /// <see cref="PreviewSides"/> (сначала 128), качества от <see cref="PreviewQualities"/>. На стороне
    /// берём самое высокое качество, которое ещё влезает в 30 КБ; дотянулись до 10 КБ — готово;
    /// не дотянулись — сторона растёт. Совсем не дотянулись нигде — отдаём лучшее, что влезло,
    /// и <see cref="PhoneThumbnail.InRange"/> честно говорит «нет» (t3 §4: назвать, а не замалчивать).
    ///
    /// <c>null</c> — кадр не декодировался (битые байты): это <c>502</c>, а не «миниатюры нет».
    /// </summary>
    public static PhoneThumbnail? Thumbnail(byte[] full)
    {
        ArgumentNullException.ThrowIfNull(full);

        SKBitmap? source = null;

        try
        {
            source = SKBitmap.Decode(full);

            if (source is null || source.Width <= 0 || source.Height <= 0) return null;

            PhoneThumbnail? best = null;

            foreach (var side in PreviewSides)
            {
                var (width, height) = Fit(source.Width, source.Height, side);

                using var scaled = source.Resize(new SKImageInfo(width, height), SKSamplingOptions.Default);

                if (scaled is null) continue;

                foreach (var quality in PreviewQualities)
                {
                    using var encoded = scaled.Encode(SKEncodedImageFormat.Jpeg, quality);

                    if (encoded is null) continue;

                    var bytes = encoded.ToArray();

                    // Больше потолка — это качество не годится, следующее ниже.
                    if (bytes.Length > PreviewMaxBytes) continue;

                    best = new PhoneThumbnail(bytes, width, height, bytes.Length >= PreviewMinBytes, string.Empty);

                    // В диапазон попали — дальше перебирать незачем: кадр уже стоит своих байт.
                    if (best.InRange) return best with { Note = Describe(best) };

                    // Меньше нижней границы: ниже качеством не добрать — растёт только сторона.
                    break;
                }
            }

            return best is null ? null : best with { Note = Describe(best) };
        }
        catch (Exception)
        {
            // Декодер — чужая библиотека: её исключение на битом кадре не имеет права уронить дверь.
            return null;
        }
        finally
        {
            source?.Dispose();
        }
    }

    /// <summary>Вписать кадр в квадрат стороны, НЕ растягивая: длинная сторона становится <paramref name="side"/>.</summary>
    private static (int Width, int Height) Fit(int width, int height, int side)
    {
        var longest = Math.Max(width, height);

        if (longest <= side) return (width, height);

        var scale = (double)side / longest;

        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    private static string Describe(PhoneThumbnail thumbnail) =>
        thumbnail.InRange
            ? string.Format(
                CultureInfo.InvariantCulture,
                "{0}×{1}, {2} Б — в 10–30 КБ",
                thumbnail.Width, thumbnail.Height, thumbnail.Bytes.Length)
            : string.Format(
                CultureInfo.InvariantCulture,
                "{0}×{1}, {2} Б — ВНЕ 10–30 КБ: ровный кадр не дотягивает до нижней границы",
                thumbnail.Width, thumbnail.Height, thumbnail.Bytes.Length);
    /// <summary>
    /// УЛОЖИТЬ КАДР В ПРЕДЕЛ ОТПРАВКИ — ДЕЙСТВУЮЩИМ ПРАВИЛОМ СЕРИИ (3 МиБ на фото при >1, 4 МиБ
    /// одиночного; см. <see cref="PhoneTaskBody.SeriesImageBytes"/>).
    ///
    /// **Зачем.** Правка фото-пункта варианта B пересоздаёт пункт через <c>session/prompt</c> теми же
    /// кадрами. Кадр, который телефон когда-то сжал под правило, в хранилище движка мог оказаться
    /// больше (движок нормализует до ~4 МиБ): тогда серия из двух таких не влезла бы в правило.
    /// Сжимаем — только когда надо, и только до правила.
    ///
    /// **Порядок перебора назван числами, а не «подобрать на глаз»:** стороны от <see cref="SendSides"/>,
    /// качества от <see cref="SendQualities"/>; первое, что влезло в предел, — ответ. Не декодировался
    /// или не влезло ничто — <c>null</c> (решает вызывающий: кадр уйдёт как есть, и движок скажет своё).
    /// </summary>
    public static byte[]? FitForSend(byte[] full, int maxBytes)
    {
        ArgumentNullException.ThrowIfNull(full);

        if (maxBytes <= 0 || full.LongLength <= maxBytes) return full;

        SKBitmap? source = null;

        try
        {
            source = SKBitmap.Decode(full);

            if (source is null || source.Width <= 0 || source.Height <= 0) return null;

            foreach (var side in SendSides)
            {
                var (width, height) = Fit(source.Width, source.Height, side);

                using var scaled = source.Resize(new SKImageInfo(width, height), SKSamplingOptions.Default);

                if (scaled is null) continue;

                foreach (var quality in SendQualities)
                {
                    using var encoded = scaled.Encode(SKEncodedImageFormat.Jpeg, quality);

                    if (encoded is null) continue;

                    var bytes = encoded.ToArray();

                    if (bytes.Length <= maxBytes) return bytes;
                }
            }

            return null;
        }
        catch (Exception)
        {
            // Декодер — чужая библиотека: на битом кадре его исключение не имеет права уронить дверь.
            return null;
        }
        finally
        {
            source?.Dispose();
        }
    }

    /// <summary>Стороны перебора при укладке в предел отправки: 2048…640 (длинная сторона).</summary>
    private static readonly int[] SendSides = { 2048, 1600, 1280, 1024, 800, 640 };

    /// <summary>Качества JPEG при укладке в предел отправки — от лучшего к худшему.</summary>
    private static readonly int[] SendQualities = { 92, 85, 78, 70, 60 };

    /// <summary>Число из объекта ответа: нет поля или не число — 0 (размеры — подпись, не решение).</summary>
    private static int Number(JsonElement holder, string name) =>
        holder.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out var number)
            ? number
            : 0;

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static string Json(string? text) => JsonSerializer.Serialize(text ?? string.Empty);
}

/// <summary>
/// ПОЛНЫЕ ССЫЛКИ КАДРОВ, КОТОРЫЕ КАЛИТКА УВИДЕЛА В ЗАПИСЯХ СЕССИИ (DEF-354), — СВОЙ ПАМЯТНЫЙ
/// СПИСОК, В ПАМЯТИ КАЛИТКИ.
///
/// **Зачем.** Главная линия 0.3.0-rc.4 больше не умеет читать кадр по одному id: движку нужна полная
/// <see cref="PhoneAttachmentRef"/>, а телефон знает только id (веб не меняется). Поэтому калитка
/// запоминает ссылки из тех же записей, что уже транслирует телефону, и в чужую сессию id не
/// попадает: ключ — сессия + id. Движок 0.3.0 проверку «кадр упомянут в этой сессии» снял
/// (<c>ATTACHMENT_NOT_REFERENCED</c> был в 0.2.1), и эта проверка теперь ЕЁ: только кадр из
/// записей этой сессии уходит в движок.
///
/// Предел назван числом: <see cref="MaxEntries"/> (512) записей, вытесняется самая старая; сброс при
/// отвязке — один, как у <see cref="PhoneAttachmentCache"/> (потому что это те же личные данные).
/// </summary>
public sealed class PhoneAttachmentRefs
{
    /// <summary>Сколько ссылок помним: лента на несколько экранов и очередь; ссылка — десятки байт.</summary>
    public const int MaxEntries = 512;

    private readonly Dictionary<string, PhoneAttachmentRef> _refs = new(StringComparer.Ordinal);

    private readonly Queue<string> _order = new();

    private readonly object _gate = new();

    /// <summary>Сколько ссылок лежит сейчас (под замком).</summary>
    public int Count
    {
        get { lock (_gate) return _refs.Count; }
    }

    /// <summary>Ключ записи: сессия и вложение — тот же, что у кэша байтов.</summary>
    public static string Key(string sessionId, string attachmentId) =>
        PhoneAttachmentCache.Key(sessionId, attachmentId);

    /// <summary>
    /// ЗАПОМНИТЬ ССЫЛКИ ИЗ ОДНОЙ ЗАПИСИ: годные id и только новые; при переполнении уходит самая
    /// старая. Одна и та же ссылка не перезаписывается — кадр неизменяем (адрес = хеш байтов).
    /// </summary>
    public void Put(string sessionId, IEnumerable<PhoneAttachmentRef> references)
    {
        ArgumentNullException.ThrowIfNull(references);

        lock (_gate)
        {
            foreach (var reference in references)
            {
                if (!PhoneAttachment.ValidId(reference.Id)) continue;

                var key = Key(sessionId, reference.Id);

                if (_refs.ContainsKey(key)) continue;

                while (_refs.Count >= MaxEntries && _order.Count > 0) _refs.Remove(_order.Dequeue());

                _refs[key] = reference;
                _order.Enqueue(key);
            }
        }
    }

    /// <summary>ВЗЯТЬ ССЫЛКУ ЭТОЙ СЕССИИ. <c>false</c> — калитка её не видела (или это чужой id).</summary>
    public bool TryGet(string sessionId, string attachmentId, out PhoneAttachmentRef reference)
    {
        lock (_gate)
        {
            if (_refs.TryGetValue(Key(sessionId, attachmentId), out var found))
            {
                reference = found;
                return true;
            }
        }

        reference = null!;
        return false;
    }

    /// <summary>ЗАБЫТЬ ВСЁ: отвязка телефона, смена пропуска, конец сеанса.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _refs.Clear();
            _order.Clear();
        }
    }
}


/// <summary>
/// КЭШ ПРОЧИТАННЫХ ВЛОЖЕНИЙ — СВОЙ, В ПАМЯТИ КАЛИТКИ, С НАЗВАННЫМИ ПРЕДЕЛАМИ.
///
/// **Зачем свой.** Движок отдаёт только полный нормализованный кадр (до ~4 МиБ) и объектов не удаляет
/// вовсе (t2 §1: «until a future retention policy»), поэтому «кэш и уборка — задача калитки».
/// Телефон просит одно и то же фото дважды и трижды: миниатюру в ленте, полный кадр в просмотре,
/// снова миниатюру после возврата. Каждый такой запрос — 2,5 МБ base64 из движка и декод картинки,
/// то есть десятки миллисекунд и мегабайты памяти (замер t2: 2,5 МБ — 91 мс).
///
/// **Пределы названы числом и сроком (t3 §4):** записей ≤ <see cref="MaxEntries"/> (16),
/// байтов ≤ <see cref="MaxBytes"/> (64 МиБ), запись живёт ≤ <see cref="Lifetime"/> (5 минут).
/// Вытесняется САМАЯ СТАРАЯ запись — по времени чтения, а не по порядку в словаре: иначе «первое фото
/// разговора» вытесняло бы свежее.
///
/// ⚠️ **Сброс при отвязке.** Отвязанный телефон не должен получить кадр из памяти калитки: после
/// «Отключить телефон» кэш чистится (<see cref="PhoneGate.ForgetDevice"/>,
/// <see cref="PhoneGate.ForgetAllDevices"/>). Ключ записи — сессия + id: чужой телефон с чужим id
/// попадает в ТУ ЖЕ запись только если он и так вправе её читать.
/// </summary>
public sealed class PhoneAttachmentCache
{
    /// <summary>Сколько записей держим: 16 — это лента из 5 фото + просмотр + очередь на два экрана.</summary>
    public const int MaxEntries = 16;

    /// <summary>Потолок памяти кэша — 64 МиБ (модель угроз §4).</summary>
    public const long MaxBytes = 64L * 1024 * 1024;

    /// <summary>Сколько живёт запись — 5 минут. Дольше незачем: движок отдаёт кадр за 91 мс.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    /// <summary>ОДНА ЗАПИСЬ: полный кадр, миниатюра (если её уже делали) и когда читали.</summary>
    public sealed record Entry(
        string ContentType,
        byte[] Full,
        byte[]? Preview,
        bool PreviewInRange,
        string PreviewNote,
        DateTimeOffset At)
    {
        /// <summary>Сколько байт занимает запись — по этому числу работает потолок памяти.</summary>
        public long Bytes => Full.LongLength + (Preview?.LongLength ?? 0);
    }

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    private readonly object _gate = new();

    private long _bytes;

    /// <summary>Сколько записей лежит сейчас (под замком).</summary>
    public int Count
    {
        get { lock (_gate) return _entries.Count; }
    }

    /// <summary>Сколько байт занимает кэш сейчас (под замком).</summary>
    public long Bytes
    {
        get { lock (_gate) return _bytes; }
    }

    /// <summary>Ключ записи: сессия и вложение. Один и тот же кадр в другой сессии — другая запись.</summary>
    public static string Key(string sessionId, string attachmentId) =>
        (sessionId ?? string.Empty) + "\n" + (attachmentId ?? string.Empty);

    /// <summary>
    /// ВЗЯТЬ ЗАПИСЬ. <c>false</c> — нет или протухла (протухшая выбрасывается здесь же, чтобы память
    /// не держала то, что уже не отдадут).
    /// </summary>
    public bool TryGet(string key, DateTimeOffset now, out Entry entry)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out var found))
            {
                entry = null!;
                return false;
            }

            if (now - found.At >= Lifetime)
            {
                Drop(key, found);
                entry = null!;
                return false;
            }

            entry = found;
            return true;
        }
    }

    /// <summary>
    /// ПОЛОЖИТЬ ЗАПИСЬ. Сначала выбрасывается всё протухшее, потом — недостающее место по САМОЙ СТАРОЙ
    /// записи. Полный кадр одной записи не больше <see cref="PhoneAttachment.MaxFullBytes"/>, то есть
    /// меньше потолка кэша: «вытеснить саму себя» новая запись не может.
    /// </summary>
    public void Put(string key, Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var previous)) Drop(key, previous);

            var keep = new List<KeyValuePair<string, Entry>>();

            // СНИМОК, А НЕ ОБХОД С УДАЛЕНИЕМ (N-1 ревью t10): удалять из словаря ВНУТРИ его же
            // перечисления — опора на терпимость энумератора. На нынешнем рантайме не падает, но на прежних
            // это `InvalidOperationException`, а `ServeAsync` его глотает и МОЛЧА рвёт соединение.
            var stale = new List<string>();

            foreach (var pair in _entries)
            {
                if (entry.At - pair.Value.At >= Lifetime) stale.Add(pair.Key);
                else keep.Add(pair);
            }

            // Удаление — ПОСЛЕ обхода и по списку: от того же, по чему шли, больше ничего не зависит.
            foreach (var staleKey in stale) Drop(staleKey, _entries[staleKey]);

            keep.Sort((left, right) => left.Value.At.CompareTo(right.Value.At));

            var index = 0;

            while ((_entries.Count >= MaxEntries || _bytes + entry.Bytes > MaxBytes) && index < keep.Count)
            {
                Drop(keep[index].Key, keep[index].Value);
                index++;
            }

            _entries[key] = entry;
            _bytes += entry.Bytes;
        }
    }

    /// <summary>ЗАБЫТЬ ВСЁ: отвязка телефона, смена пропуска, конец сеанса.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _bytes = 0;
        }
    }

    /// <summary>Выбросить запись и снять её байты со счёта — ОДНО место, где это делается.</summary>
    private void Drop(string key, Entry entry)
    {
        if (!_entries.Remove(key)) return;

        _bytes -= entry.Bytes;

        if (_bytes < 0) _bytes = 0;
    }
}
