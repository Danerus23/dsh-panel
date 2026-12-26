using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DshPanel.Server;

/// <summary>
/// ТЕЛО ЗАПРОСА ПЯТИ ДВЕРЕЙ S3 — РАЗБОР ОДНИМ МЕСТОМ И БЕЗ ДОВЕРИЯ К ТЕЛЕФОНУ.
///
/// **Зачем отдельный разбор.** Двери S3 принимают не «тело как есть», а четыре поля
/// (<c>sessionId</c>, <c>requestId</c>, <c>text</c>, <c>itemId</c>) — и только их. Доводы движка
/// собирает калитка, поэтому всё, чего нет в этом списке, в движок не уходит вовсе: лишнее поле
/// в теле телефона игнорируется, а не пересылается «на проверку».
///
/// **Порядок проверок назван контрактом (§2.4):** тело (объект? есть поле?) → форма
/// <c>sessionId</c>/<c>requestId</c>/<c>itemId</c> → текст (пусто? длиннее 4000?).
/// NUL в теле — «не разобран»: строка с нулём внутри не бывает задачей человека.
/// </summary>
public static class PhoneTaskBody
{
    /// <summary>Предел текста задачи — наш, а не движка: 4000 знаков (контракт §7.3).</summary>
    public const int MaxText = 4000;

    /// <summary>Предел длины идентификатора (<c>sessionId</c>, <c>requestId</c>, <c>itemId</c>).</summary>
    public const int MaxId = 128;

    public const string SessionField = "sessionId";
    public const string RequestField = "requestId";
    public const string TextField = "text";
    public const string ItemField = "itemId";

    /// <summary>Поле рабочего пространства — обязательное только у D2 (S6, ADR-5).</summary>
    public const string WorkspaceField = "workspaceId";

    /// <summary>Чем кончился разбор. <see cref="Problem"/> — ПУСТО, когда разобрано.</summary>
    public sealed record Fields(
        bool Ok,
        string Problem,
        string SessionId,
        string RequestId,
        string Text,
        string ItemId,
        string WorkspaceId = "")
    {
        public static Fields Bad(string problem) =>
            new(false, problem, string.Empty, string.Empty, string.Empty, string.Empty);

        public static Fields Good(string sessionId, string requestId, string text, string itemId, string workspaceId = "") =>
            new(true, string.Empty, sessionId, requestId, text, itemId, workspaceId);
    }

    /// <summary>Вид отказа разбора: <c>request</c> (тело), <c>session</c>, <c>empty</c>, <c>long</c>, <c>item</c>.</summary>
    public const string ProblemRequest = "request";
    public const string ProblemSession = "session";
    public const string ProblemEmpty = "empty";
    public const string ProblemLong = "long";
    public const string ProblemItem = "item";

    /// <summary>Нет рабочего пространства или оно не той формы (S6: с телефона без него нельзя).</summary>
    public const string ProblemWorkspace = "workspace";
    /// <summary>
    /// ВИДЫ ОТКАЗА ДВЕРИ С ФОТО (S3b, контракт t1 §2.5). Каждый — свой ключ слов, и НИ ОДИН не
    /// уходит в движок: разбор стоит до вызова, как и у текстовой двери.
    /// </summary>
    public const string ProblemImage = "image";              // base64 не разобрался
    public const string ProblemImageType = "image-type";      // сигнатура не PNG/JPEG/WebP/GIF или не совпала с объявленной
    public const string ProblemImageBig = "image-big";        // больше предела движка
    public const string ProblemImageMany = "image-many";      // массив прислали в ОДИНОЧНОЕ поле `image`
    public const string ProblemImageCount = "image-count";     // фото в серии больше НАШЕГО предела (5)
    public const string ProblemMode = "mode";                // режим не queue и не steer

    /// <summary>Поле фото: ОДНО и необязательное. Строка — base64, объект — {mediaType,data,name?}.</summary>
    public const string ImageField = "image";

    /// <summary>
    /// ПОЛЕ СЕРИИ: массив от 1 до <see cref="MaxImages"/> тех же форм, что и `image` (строка или объект).
    ///
    /// ⚠️ Почему отдельное имя, а не «массив в `image`». Один вход — одна форма (S3 §0.10):
    /// старый телефон шлёт `image` и остаётся прав, новый шлёт `images`, и дверь не угадывает,
    /// ЧЕМ считалась серия. Оба поля в одном теле — отказ: две правды об одном сообщении.
    /// </summary>
    public const string ImagesField = "images";

    /// <summary>
    /// НАШ ПРЕДЕЛ СЕРИИ — <b>5 фото</b> за одну отправку (спека §2.1).
    ///
    /// ⚠️ Это НАШЕ правило, а не движковое: движок берёт 20 картинок в сообщении (замер t2 §3),
    /// и без этого счёта телефон мог бы отправить двадцать — то есть «альбом без предела», ровно
    /// то, чего замороженный вид не разрешает. Предел стоит в ОДНОМ месте: им же живёт слово отказа.
    /// </summary>
    public const int MaxImages = 5;

    /// <summary>
    /// ПРЕДЕЛ ОДНОГО ФОТО В СЕРИИ — <b>3 МиБ</b> (спека §2.1), и он СТРОЖЕ движкового.
    ///
    /// **Откуда число.** Тело двери — 28 МиБ = 29 360 128 Б (не меняется) — это base64, то есть 4/3
    /// от байтов. Пять НЕсжатых фото по 4,49 МБ дают 28,52 МиБ и получают 413 (замер t2 §3), а пять
    /// по 3 МиБ — около 20 МиБ с запасом ~9 МиБ. Значит 3 МиБ — не вкус, а арифметика тела.
    /// Одиночное фото живёт по пределу движка, но НЕ ВЫШЕ <see cref="SingleImageBytes"/> (4 МиБ, ремонт t18
    /// по F-2 ревью t11): модель §4 обещает «одиночное — до 4 МиБ», и это одна из причин — 20 МиБ
    /// давали бы пик памяти впятеро больше обещанного.
    /// </summary>
    public const int SeriesImageBytes = 3 * 1024 * 1024;

    /// <summary>
    /// ПОТОЛОК ОДИНОЧНОГО ФОТО — <b>4 МиБ</b> (модель §4, В4: клиент и так сжимает до ≤ 4 МиБ).
    ///
    /// **Почему наше число, а не только движковое.** Движок пускает 20 МиБ на картинку (замер t2 §3),
    /// но одна такая даёт ~20 МиБ декода и ~26,7 МиБ base64 в доводах — пик, который мы не мерили (модель
    /// §9 п.11–12). 4 МиБ — норма модели, и для телефона она незаметна: клиент жмёт сильнее.
    /// Итоговый предел — <c>min(предел движка, это число)</c>: чужой движок со строже настройкой остаётся
    /// строже, а наш потолок не даёт ему поднять нашу норму.
    /// </summary>
    public const int SingleImageBytes = 4 * 1024 * 1024;
    /// <summary>Поле режима: ОДНО и необязательное. По умолчанию очередь.</summary>
    public const string ModeField = "mode";

    /// <summary>Подполе объекта фото: сами байты (base64).</summary>
    public const string ImageDataField = "data";

    /// <summary>Подполе объекта фото: объявленный тип. ТОЛЬКО СВЕРЯЕТСЯ, в движок не идёт.</summary>
    public const string ImageMediaField = "mediaType";

    /// <summary>Режим «в очередь»: следующий ход (умолчание двери).</summary>
    public const string QueueMode = "queue";

    /// <summary>Режим «вклиниться»: следующий ШАГ того же хода (контракт t1 §3).</summary>
    public const string SteerMode = "steer";

    /// <summary>
    /// ЧТО РАЗОБРАНО ИЗ ТЕЛА ДВЕРИ С ФОТО (S3b, S3b-UI — СЕРИЯ).
    ///
    /// <see cref="Text"/> — ПУСТО — законно, если есть фото (контракт t1 §2.1).
    /// <see cref="Mode"/> — ровно <see cref="QueueMode"/> или <see cref="SteerMode"/>: ничего другого здесь
    /// оказаться не может — разбор уже отказал бы.
    /// <see cref="Images"/> — годные к отправке фото ПО ПОРЯДКУ (каждое — уже проверено); пусто — фото нет.
    /// </summary>
    public sealed record PromptFields(
        bool Ok,
        string Problem,
        string SessionId,
        string RequestId,
        string Text,
        string Mode,
        IReadOnlyList<PhoneImagePart> Images)
    {
        public static PromptFields Bad(string problem) =>
            new(false, problem, string.Empty, string.Empty, string.Empty, QueueMode, Array.Empty<PhoneImagePart>());

        public static PromptFields Good(
            string sessionId, string requestId, string text, string mode, IReadOnlyList<PhoneTaskBody.PhoneImagePart> images) =>
            new(true, string.Empty, sessionId, requestId, text, mode, images);

        /// <summary>В теле было фото — от него зависят и доводы, и срок, и журнал.</summary>
        public bool HasImage => Images.Count > 0;

        /// <summary>Сколько фото в серии — для журнала и для слов отказа.</summary>
        public int ImageCount => Images.Count;

        /// <summary>Сумма байт всей серии — только для журнала (пределы считаются по фото).</summary>
        public int ImageBytes
        {
            get
            {
                var total = 0L;

                foreach (var part in Images) total += part.Bytes;

                return total > int.MaxValue ? int.MaxValue : (int)total;
            }
        }

        /// <summary>
        /// ТИП ДЛЯ ЖУРНАЛА: один — как есть; серия — «jpeg×5» (тип у серии общий, а число называет размер).
        /// </summary>
        public string ImageType
        {
            get
            {
                if (Images.Count == 0) return string.Empty;

                return Images.Count == 1
                    ? Images[0].Type
                    : Images[0].Type + "×" + Images.Count.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    /// <summary>
    /// ОДНО ФОТО СЕРИИ В ГОДНОМ К ОТПРАВКЕ ВИДЕ: base64 (с «=»), тип ПО СИГНАТУРЕ и число байт.
    /// <see cref="Base64"/> уже проверен (сигнатура, предел, список типов движка) и вставляется в доводы
    /// СЫРЫМ — повторное экранирование двадцати мегабайт только съело бы память.
    /// </summary>
    public sealed record PhoneImagePart(string Base64, string Type, int Bytes);

    /// <summary>
    /// ШАГ 1 РАЗБОРА: ЧТО В ТЕЛЕ ЕСТЬ — БЕЗ ДЕКОДА КАРТИНКИ И БЕЗ ВЫЗОВА ДВИЖКА.
    ///
    /// Нужен, чтобы порядок был честным: кривое тело отвергается ДО того, как дверь сходит
    /// за пределами движка (то есть до любого вызова). <see cref="DeclaredTypes"/> — слова телефона,
    /// которые потом только СВЕРЯЮТСЯ с сигнатурой; <see cref="ImageFieldName"/> — какое поле пришло
    /// (`image` или `images`), чтобы шаг 2 не угадывал.
    /// </summary>
    public sealed record PromptShape(
        bool Ok,
        string Problem,
        string SessionId,
        string RequestId,
        string Text,
        string Mode,
        IReadOnlyList<string> DeclaredTypes,
        string ImageFieldName,
        int ImageCount)
    {
        public static PromptShape Bad(string problem) =>
            new(false, problem, string.Empty, string.Empty, string.Empty, QueueMode,
                Array.Empty<string>(), string.Empty, 0);

        public static PromptShape Good(
            string sessionId, string requestId, string text, string mode,
            IReadOnlyList<string> declared, string field, int count) =>
            new(true, string.Empty, sessionId, requestId, text, mode, declared, field, count);

        public bool HasImage => ImageCount > 0;

        /// <summary>Тело без фото — доводы готовы сразу: картинки нет, значит и декодировать нечего.</summary>
        public PromptFields ToFields() =>
            PromptFields.Good(SessionId, RequestId, Text, Mode, Array.Empty<PhoneImagePart>());
    }


    /// <summary>
    /// РАЗОБРАТЬ ТЕЛО ДВЕРИ С ФОТО — ДВУМЯ ШАГАМИ, И ЭТО НЕ ДРОБЛЕНИЕ РАДИ КРАСОТЫ.
    ///
    /// **Шаг 1 — форма (<see cref="ParsePromptShape"/>):** тело, идентификаторы, текст, режим, форма
    /// поля фото (`image` — одно, `images` — серия 1…<see cref="MaxImages"/>). Ни одного байта картинки
    /// не декодируется и ДВИЖОК НЕ ЗОВЁТСЯ: на мусоре дверь отвечает без вызова (S3 §2.4).
    ///
    /// **Шаг 2 — фото (<see cref="ParsePromptImages"/>):** предел берётся из <c>imageLimits</c>
    /// движка, а он живёт в ответе `session/list`. Поэтому длинЫ base64 сверяются с потолком
    /// ДО ДЕКОДА и только потом байты декодируются и проверяются сигнатурой/типом/размером.
    ///
    /// **Почему два прохода по телу, а не один.** Проход `JsonDocument.Parse` НЕ копирует тело (парсит
    /// ту же память), стоит миллисекунды, а взамен даёт главное: число предела у двери есть ДО того,
    /// как из base64 вырастут двадцать мегабайт байтов — иначе «фото больше предела» выяснялось бы
    /// после самой дорогой работы двери (находка t7).
    ///
    ///
    /// ⚠️ **Пик памяти этим НЕ измерен** и не заявляется: убраны копия документа (`Clone()` копировал
    /// ВСЁ тело) и строка UTF-16 на base64, но сколько именно Private Bytes экономится — замером
    /// не доказано (нужен бы замер Private Bytes живого прогона — не делался).
    /// </summary>
    public static PromptFields ParsePrompt(ReadOnlyMemory<byte> body, PhoneImageLimits limits)
    {
        var shape = ParsePromptShape(body);

        if (!shape.Ok) return PromptFields.Bad(shape.Problem);

        return shape.HasImage
            ? ParsePromptImages(body, shape, limits)
            : shape.ToFields();
    }

    /// <summary>
    /// ШАГ 1 — ФОРМА ТЕЛА БЕЗ КАРТИНКИ. <see cref="PromptShape.Ok"/> — разбор удался;
    /// <see cref="PromptShape.HasImage"/> — есть ли что декодировать на шаге 2.
    /// </summary>
    public static PromptShape ParsePromptShape(ReadOnlyMemory<byte> body)
    {
        if (body.Length == 0) return PromptShape.Bad(ProblemRequest);

        try
        {
            using var document = JsonDocument.Parse(body);

            // БЕЗ `Clone()`: копия нужна была, чтобы жить после `using`, а мы всю работу делаем внутри.
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object) return PromptShape.Bad(ProblemRequest);

            if (!TryField(root, SessionField, out var sessionId)) return PromptShape.Bad(ProblemRequest);

            sessionId = sessionId.Trim();

            if (!ValidId(sessionId)) return PromptShape.Bad(ProblemSession);

            if (!TryField(root, RequestField, out var requestId)) return PromptShape.Bad(ProblemRequest);

            requestId = requestId.Trim();

            if (!ValidId(requestId)) return PromptShape.Bad(ProblemRequest);

            // ТЕКСТ НЕОБЯЗАТЕЛЕН: фото без текста законно (контракт t1 §2.1). NUL — не текст человека.
            var text = string.Empty;

            if (root.TryGetProperty(TextField, out var textElement))
            {
                if (textElement.ValueKind != JsonValueKind.String) return PromptShape.Bad(ProblemRequest);

                text = (textElement.GetString() ?? string.Empty).Trim();

                if (text.Contains('\0', StringComparison.Ordinal)) return PromptShape.Bad(ProblemRequest);
                if (text.Length > MaxText) return PromptShape.Bad(ProblemLong);
            }

            // РЕЖИМ: только ДВА слова, ровно. Всё прочее — отказ словами, а не «похожее сойдёт».
            var mode = QueueMode;

            if (root.TryGetProperty(ModeField, out var modeElement))
            {
                if (modeElement.ValueKind != JsonValueKind.String) return PromptShape.Bad(ProblemRequest);

                mode = (modeElement.GetString() ?? string.Empty).Trim();

                if (!string.Equals(mode, QueueMode, StringComparison.Ordinal)
                    && !string.Equals(mode, SteerMode, StringComparison.Ordinal))
                    return PromptShape.Bad(ProblemMode);
            }

            // ФОТО: форма полей — ОДНА НА ДВЕ ДВЕРИ (см. <see cref="PhotoShape"/>).
            return PhotoShape(root, sessionId, requestId, text, mode);
        }
        catch (JsonException)
        {
            return PromptShape.Bad(ProblemRequest);
        }
    }

    /// <summary>
    /// ФОРМА ПОЛЕЙ ФОТО — ОДНО МЕСТО НА ДВЕ ДВЕРИ (D1 и D2, S6/t12).
    ///
    /// **Зачем отдельно.** С созданием разговора (D2) фото обязаны ехать теми ЖЕ правилами, что у
    /// сессии: 1…5, две формы поля (`images` и старое `image`), «оба поля» — отказ, пустой массив —
    /// «фото нет». Вторая копия этих правил разошлась бы с первой молча (K3), поэтому решает одна
    /// функция, а двери различаются только тем, какие поля они читают ДО неё.
    /// </summary>
    private static PromptShape PhotoShape(
        JsonElement root, string sessionId, string requestId, string text, string mode)
    {
        var hasSingle = root.TryGetProperty(ImageField, out var imageElement);
        var hasSeries = root.TryGetProperty(ImagesField, out var imagesElement);

        // ДВА ПОЛЯ ФОТО И ОБА ЗАПОЛНЕНЫ — ОТКАЗ: две правды об одном сообщении.
        if (hasSingle && hasSeries) return PromptShape.Bad(ProblemRequest);

        if (hasSeries)
        {
            var declaredList = ReadSeries(imagesElement, out var seriesProblem);

            if (seriesProblem.Length > 0) return PromptShape.Bad(seriesProblem);

            // ПУСТОЙ МАССИВ — ЭТО «ФОТО НЕТ»: текст тогда обязан быть, как и в теле без фото.
            if (declaredList.Count == 0)
            {
                return text.Length == 0
                    ? PromptShape.Bad(ProblemEmpty)
                    : PromptShape.Good(
                        sessionId, requestId, text, mode, Array.Empty<string>(), field: string.Empty, count: 0);
            }

            return PromptShape.Good(sessionId, requestId, text, mode, declaredList, ImagesField, declaredList.Count);
        }

        if (!hasSingle)
        {
            // ФОТО НЕТ — значит текст обязан быть: ни того, ни другого не бывает (§2.1).
            return text.Length == 0
                ? PromptShape.Bad(ProblemEmpty)
                : PromptShape.Good(
                    sessionId, requestId, text, mode, Array.Empty<string>(), field: string.Empty, count: 0);
        }

        // ОДИНОЧНОЕ ПОЛЕ `image` — прежняя форма (S3b). Массив в НЁМ — отказ своим словом.
        switch (imageElement.ValueKind)
        {
            case JsonValueKind.Array:
                return PromptShape.Bad(ProblemImageMany);

            case JsonValueKind.String:
                return PromptShape.Good(sessionId, requestId, text, mode, new[] { string.Empty }, ImageField, 1);

            case JsonValueKind.Object:
            {
                if (!imageElement.TryGetProperty(ImageDataField, out var data)
                    || data.ValueKind != JsonValueKind.String)
                    return PromptShape.Bad(ProblemRequest);

                var declaredSingle = string.Empty;

                if (imageElement.TryGetProperty(ImageMediaField, out var media))
                {
                    if (media.ValueKind != JsonValueKind.String) return PromptShape.Bad(ProblemRequest);

                    declaredSingle = (media.GetString() ?? string.Empty).Trim();
                }

                // ⚠️ `name` НЕ ЧИТАЕТСЯ ВОВСЕ: имя/путь файла с телефона не нужны ни движку,
                // ни его журналу (контракт t1 §6). Не прочитано — не может уйти дальше.
                return PromptShape.Good(
                    sessionId, requestId, text, mode, new[] { declaredSingle }, ImageField, 1);
            }

            default:
                return PromptShape.Bad(ProblemRequest);
        }
    }

    /// <summary>
    /// ШАГ 1 ТЕЛА D2 (S6 + t12): <c>requestId</c>, <c>workspaceId</c>, текст и форма фото — БЕЗ СЕССИИ.
    ///
    /// **Почему не <see cref="ParsePromptShape"/>.** У создания разговора нет и не может быть
    /// <c>sessionId</c>'а (его ещё нет), а вместо него ОБЯЗАТЕЛЕН <c>workspaceId</c>; <c>mode</c> не
    /// читается вовсе: у нового разговора нет идущего хода (в движок жёстко уходит `queue`). Всё
    /// остальное — текст (можно пустой при фото) и форма фото — решает ОДНА <see cref="PhotoShape"/>.
    /// </summary>
    public static PromptShape ParseNewShape(ReadOnlyMemory<byte> body)
    {
        if (body.Length == 0) return PromptShape.Bad(ProblemRequest);

        try
        {
            using var document = JsonDocument.Parse(body);

            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object) return PromptShape.Bad(ProblemRequest);

            if (!TryField(root, RequestField, out var requestId)) return PromptShape.Bad(ProblemRequest);

            requestId = requestId.Trim();

            if (!ValidId(requestId)) return PromptShape.Bad(ProblemRequest);

            if (!TryField(root, WorkspaceField, out var workspaceId)) return PromptShape.Bad(ProblemWorkspace);

            workspaceId = workspaceId.Trim();

            if (!ValidId(workspaceId)) return PromptShape.Bad(ProblemWorkspace);

            var text = string.Empty;

            if (root.TryGetProperty(TextField, out var textElement))
            {
                if (textElement.ValueKind != JsonValueKind.String) return PromptShape.Bad(ProblemRequest);

                text = (textElement.GetString() ?? string.Empty).Trim();

                if (text.Contains('\0', StringComparison.Ordinal)) return PromptShape.Bad(ProblemRequest);
                if (text.Length > MaxText) return PromptShape.Bad(ProblemLong);
            }

            // СЕССИИ НЕТ, РЕЖИМА НЕТ — в `PromptShape` они пустые и `queue`: ниже это значение уйдёт
            // в доводы движка, и `steer` на создании стал бы ходом, которого нет.
            return PhotoShape(root, string.Empty, requestId, text, QueueMode);
        }
        catch (JsonException)
        {
            return PromptShape.Bad(ProblemRequest);
        }
    }

    /// <summary>
    /// ФОРМА СЕРИИ: массив от 1 до <see cref="MaxImages"/>; каждый элемент — строка base64 или
    /// <c>{data, mediaType?}</c> — те же две формы, что у одиночного `image`.
    ///
    /// Возвращает ОБЪЯВЛЕННЫЕ типы по порядку (пустая строка — телефон тип не назвал), а в
    /// <paramref name="problem"/> — вид отказа. Предел проверяется ПЕРВЫМ в каждом шаге: серия
    /// из двадцати не должна стоить двадцати проверок и двадцати разборов.
    /// </summary>
    private static List<string> ReadSeries(JsonElement series, out string problem)
    {
        problem = string.Empty;

        var declared = new List<string>();

        if (series.ValueKind != JsonValueKind.Array)
        {
            problem = ProblemRequest;

            return declared;
        }

        foreach (var element in series.EnumerateArray())
        {
            if (declared.Count >= MaxImages)
            {
                problem = ProblemImageCount;

                return declared;
            }

            switch (element.ValueKind)
            {
                case JsonValueKind.String:
                    declared.Add(string.Empty);
                    break;

                case JsonValueKind.Object:
                {
                    if (!element.TryGetProperty(ImageDataField, out var data)
                        || data.ValueKind != JsonValueKind.String)
                    {
                        problem = ProblemRequest;

                        return declared;
                    }

                    var media = string.Empty;

                    if (element.TryGetProperty(ImageMediaField, out var declaredMedia))
                    {
                        if (declaredMedia.ValueKind != JsonValueKind.String)
                        {
                            problem = ProblemRequest;

                            return declared;
                        }

                        media = (declaredMedia.GetString() ?? string.Empty).Trim();
                    }

                    declared.Add(media);
                    break;
                }

                default:
                    problem = ProblemRequest;

                    return declared;
            }
        }

        return declared;
    }

    /// <summary>
    /// ШАГ 2 — ФОТО СЕРИИ. Порядок — сначала ДЛИНА base64, потом ДЕКОД, потом сигнатура/тип/размер:
    /// так отказ «больше предела» приходит до самой дорогой работы.
    ///
    /// ⚠️ **Предел у серии СТРОЖЕ, и это наше правило:** одно фото — <c>min(предел движка,
    /// <see cref="SingleImageBytes"/> 4 МиБ)</c>, серия из двух и больше — по <see cref="SeriesImageBytes"/>
    /// (3 МиБ), иначе пять несжатых фото не влезли бы в тело двери (арифметика в комментарии к константе).
    /// </summary>
    public static PromptFields ParsePromptImages(
        ReadOnlyMemory<byte> body, PromptShape shape, PhoneImageLimits limits)
    {
        if (!shape.Ok || !shape.HasImage) return PromptFields.Bad(ProblemImage);

        var engineCeiling = limits.MaxImageBytes > 0
            ? limits.MaxImageBytes
            : PhoneImageLimits.Default.MaxImageBytes;

        // ПРЕДЕЛ ОДНОГО ФОТО: в серии — СТРОЖЕ (3 МиБ = арифметика тела), одинокое — движковый,
        // но не выше нашего потолка 4 МиБ (F-2 ревью t11: модель §4 обещает именно 4 МиБ).
        var ceiling = shape.ImageCount > 1
            ? Math.Min(engineCeiling, SeriesImageBytes)
            : Math.Min(engineCeiling, SingleImageBytes);

        // ОДИНОЧНОЕ ПОЛЕ — СТАРЫЙ ПУТЬ (`image` — не массив): тот же разбор, что был в S3b.
        // Иначе массивный читатель "не найдёт массив" и отверг бы верное одиночное фото.
        IReadOnlyList<byte[]> images;
        PhoneImageData.ImageScan scan;

        if (string.Equals(shape.ImageFieldName, ImageField, StringComparison.Ordinal))
        {
            var single = PhoneImageData.ReadImageBytes(body, ceiling, out var one, out _);

            scan = single;
            images = single == PhoneImageData.ImageScan.Ok ? new[] { one } : Array.Empty<byte[]>();
        }
        else
        {
            scan = PhoneImageData.ReadImageSeries(
                body, shape.ImageFieldName, shape.ImageCount, ceiling, out images);
        }
        if (scan == PhoneImageData.ImageScan.Missing) return PromptFields.Bad(ProblemRequest);
        if (scan == PhoneImageData.ImageScan.Unreadable) return PromptFields.Bad(ProblemImage);

        // СЛИШКОМ ДЛИННЫЙ BASE64 — ОТКАЗ ДО ДЕКОДА И СВОИМ СЛОВОМ (находка t7: иначе первым успевал
        // `Detect` и говорил «не тот формат» — то есть слово было ложью).
        if (scan == PhoneImageData.ImageScan.TooBig) return PromptFields.Bad(ProblemImageBig);

        if (scan == PhoneImageData.ImageScan.TooMany) return PromptFields.Bad(ProblemImageCount);

        if (images.Count != shape.ImageCount) return PromptFields.Bad(ProblemImage);

        var parts = new List<PhoneImagePart>(images.Count);

        for (var index = 0; index < images.Count; index++)
        {
            var bytes = images[index];

            var type = PhoneImageType.Detect(bytes);

            if (type.Length == 0) return PromptFields.Bad(ProblemImageType);

            var declared = index < shape.DeclaredTypes.Count ? shape.DeclaredTypes[index] : string.Empty;

            if (declared.Length > 0 && !string.Equals(declared, type, StringComparison.OrdinalIgnoreCase))
                return PromptFields.Bad(ProblemImageType);

            // ТИП ОБЯЗАН БЫТЬ В СПИСКЕ ДВИЖКА: иначе дверь отправила бы то, что движок отвергнет
            // своим `IMAGE_TYPE_MISMATCH`.
            if (!limits.Accepts(type)) return PromptFields.Bad(ProblemImageType);

            if (bytes.LongLength > ceiling) return PromptFields.Bad(ProblemImageBig);

            // КАНОН ДЛЯ ДВИЖКА: байты уже проверены, base64 собираем из них (с «=» на месте).
            parts.Add(new PhoneImagePart(Convert.ToBase64String(bytes), type, bytes.Length));
        }

        return PromptFields.Good(shape.SessionId, shape.RequestId, shape.Text, shape.Mode, parts);
    }

    /// <summary>
    /// БОЛЬШЕ ЛИ КАРТИНКА ПРЕДЕЛА ДВИЖКА — ОТДЕЛЬНЫМ ШАГОМ, ПОСЛЕ РАЗБОРА.
    ///
    /// **Почему отдельно.** Предел живёт в проекции `session/list`, а её чтение — ВЫЗОВ движка.
    /// Держать его перед разбором значило бы звать движок на любом мусоре в теле — то есть
    /// потерять правило «отказы до действия движок не зовут» (S3 §2.4).
    ///
    /// ⚠️ **У серии это СУММА, и она больше движкового предела на КАРТИНКУ** — поэтому дверь
    /// сверяет ею только ОДИНОЧНОЕ фото (сумма серии ограничена телом двери и пределом на фото).
    /// </summary>
    public static bool BiggerThan(PromptFields fields, long maxImageBytes)
    {
        var ceiling = maxImageBytes > 0 ? maxImageBytes : PhoneImageLimits.Default.MaxImageBytes;

        return fields.ImageCount == 1 && fields.Images[0].Bytes > ceiling;
    }

    /// <summary>
    /// РАЗОБРАТЬ ТЕЛО. <paramref name="session"/>, <paramref name="request"/>, <paramref name="text"/>,
    /// <paramref name="item"/>, <paramref name="workspace"/> — какие поля ЭТА дверь вообще принимает:
    /// у D3 сессии хватает, у D2 <c>sessionId</c> не принимается (его ещё нет), у D5 нужен пункт,
    /// а <c>workspaceId</c> с S6 обязателен только у D2 (ADR-5).
    /// </summary>
    public static Fields Parse(string? body, bool session, bool request, bool text, bool item, bool workspace = false)
    {
        if (string.IsNullOrWhiteSpace(body)) return Fields.Bad(ProblemRequest);
        if (body!.Contains('\0', StringComparison.Ordinal)) return Fields.Bad(ProblemRequest);

        JsonElement root;

        try
        {
            using var document = JsonDocument.Parse(body);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return Fields.Bad(ProblemRequest);

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Fields.Bad(ProblemRequest);
        }

        var sessionId = string.Empty;
        var requestId = string.Empty;
        var textValue = string.Empty;
        var itemId = string.Empty;
        var workspaceId = string.Empty;
        if (session)
        {
            if (!TryField(root, SessionField, out sessionId)) return Fields.Bad(ProblemRequest);

            sessionId = sessionId.Trim();

            if (!ValidId(sessionId)) return Fields.Bad(ProblemSession);
        }

        if (request)
        {
            if (!TryField(root, RequestField, out requestId)) return Fields.Bad(ProblemRequest);

            requestId = requestId.Trim();

            if (!ValidId(requestId)) return Fields.Bad(ProblemRequest);
        }

        if (text)
        {
            if (!TryField(root, TextField, out textValue)) return Fields.Bad(ProblemRequest);

            textValue = textValue.Trim();

            if (textValue.Length == 0) return Fields.Bad(ProblemEmpty);
            if (textValue.Length > MaxText) return Fields.Bad(ProblemLong);
        }

        if (item)
        {
            if (!TryField(root, ItemField, out itemId)) return Fields.Bad(ProblemRequest);

            itemId = itemId.Trim();

            if (!ValidId(itemId)) return Fields.Bad(ProblemItem);
        }

        // РАБОЧЕЕ ПРОСТРАНСТВО — ОБЯЗАТЕЛЬНО ТАМ, ГДЕ ЭТО D2 (S6): без него разговор оказался бы «Без
        // группы», то есть ровно тем багом, который владелец назвал багом. Отказ — ДО движка.
        if (workspace)
        {
            if (!TryField(root, WorkspaceField, out workspaceId)) return Fields.Bad(ProblemWorkspace);

            workspaceId = workspaceId.Trim();

            if (!ValidId(workspaceId)) return Fields.Bad(ProblemWorkspace);
        }

        return Fields.Good(sessionId, requestId, textValue, itemId, workspaceId);
    }

    /// <summary>
    /// ГОДИТСЯ ЛИ ИДЕНТИФИКАТОР. Форма названа контрактом (§2.1): 1…128 знаков из
    /// <c>[A-Za-z0-9._:-]</c> — та же, что у адреса сессии в живой ленте.
    /// </summary>
    public static bool ValidId(string? value)
    {
        var text = (value ?? string.Empty).Trim();

        if (text.Length is 0 or > MaxId) return false;

        foreach (var symbol in text)
        {
            var ok = symbol is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '_' or ':' or '-';

            if (!ok) return false;
        }

        return true;
    }
    /// <summary>
    /// АДРЕС ПРОСТРАНСТВА ИЗ ТЕЛА D2 — одно поле и та же форма, что у прочих адресов.
    ///
    /// **Зачем отдельно от <see cref="ParseNewShape"/>.** Форма тела — ОБЩАЯ с D1 (`PromptShape`),
    /// и адреса пространства в ней нет: у сессии его не бывает. Читаем его ещё раз — форма уже
    /// проверена, и второе чтение дешевле второго типа формы.
    /// </summary>
    public static string NewWorkspace(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return string.Empty;

            if (!TryField(document.RootElement, WorkspaceField, out var workspaceId)) return string.Empty;

            workspaceId = workspaceId.Trim();

            return ValidId(workspaceId) ? workspaceId : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private static bool TryField(JsonElement root, string name, out string value)
    {
        value = string.Empty;

        if (!root.TryGetProperty(name, out var field) || field.ValueKind != JsonValueKind.String) return false;

        value = field.GetString() ?? string.Empty;

        return true;
    }
}

/// <summary>
/// ИМЯ ДЛЯ ПЕРЕИМЕНОВАНИЯ — ОДНО МЕСТО НА ОБЕ ДВЕРИ (S6, ADR-1 проекта).
///
/// **Почему отдельный тип, а не четыре строки в каждой двери.** У двух дверей одна работа —
/// принять имя и сказать о нём правду, — и разойдись они (разная нормализация, разный предел,
/// разное «пустое»), человек получил бы два разных поведения одного действия (K3).
///
/// ⚠️ **Нормализация — единственная защита вида, и она здесь, а не в движке.** Для имён СЕССИЙ
/// движок нормализует сам (OSC/CSI/ESC, C0/C1 и DIRECTIONAL_CONTROL — `dsh-session-title` 0.2.1-rc.2),
/// а `workspace/rename` делает ТОЛЬКО `trim()` (замер: 300 знаков приняты, управляющие остались бы
/// в реестре). Без нашего нормализатора `U+202E` переворачивает показ заголовка группы, ESC/CSI
/// уезжают в окно и журнал движка (terminal injection), `U+200B` проходит в сравнение конфликтов.
/// Перечень семейств — тот же, что у движка для сессий: **не `char.IsControl`**.
///
/// **Молчаливой обрезки нет.** Имя длиннее предела — отказ словами (DEF-071: тихая потеря хуже
/// отказа); а если движок всё же укоротил сам (он режет по БАЙТАМ), дверь вернёт ПРИНЯТОЕ имя и
/// бит `cut`.
/// </summary>
public static class PhoneRename
{
    /// <summary>Предел имени СЕССИИ — 40 знаков (наша норма; движок объявляет только байтовый предел).</summary>
    public const int MaxSessionTitle = 40;

    /// <summary>
    /// Предел имени ПРОСТРАНСТВА — 40 знаков, и это ТО ЖЕ ЧИСЛО, что у сессии.
    ///
    /// **Почему 40, а не 300.** Движок длины не объявляет (замер: 300 приняты), но человеку нужен
    /// предел, который он видит: подсказка и счётчик на телефоне берут это число подстановкой.
    /// Два разных предела (40 и 60) держать в голове незачем — выбор вида t1 (`r1-itog.md` §2 п. 8).
    /// </summary>
    public const int MaxWorkspaceTitle = 40;

    /// <summary>Поле имени в теле двери — одно на оба имени.</summary>
    public const string TitleField = "title";

    /// <summary>Вид отказа разбора: тело, адрес, пустое имя, длинное имя.</summary>
    public const string ProblemBody = "body";
    public const string ProblemId = "id";
    public const string ProblemEmpty = "empty";
    public const string ProblemLong = "long";

    /// <summary>Что разобралось: адрес и УЖЕ НОРМАЛИЗОВАННОЕ имя.</summary>
    public sealed record Fields(bool Ok, string Problem, string Id, string Title)
    {
        public static Fields Bad(string problem) => new(false, problem, string.Empty, string.Empty);
        public static Fields Good(string id, string title) => new(true, string.Empty, id, title);
    }

    /// <summary>
    /// РАЗОБРАТЬ ТЕЛО ПЕРЕИМЕНОВАНИЯ: ровно ДВА поля — адрес (по имени, которое назвала дверь) и имя.
    ///
    /// <paramref name="limit"/> — предел этого имени (<see cref="MaxSessionTitle"/> или
    /// <see cref="MaxWorkspaceTitle"/>): пустое — отказ, длинное — отказ СЛОВАМИ, не обрезка.
    ///
    /// ⚠️ **Принимаются обе формы тела:** плоская и обёрнутая в <c>request</c> (так её шлёт пульт).
    /// Разбирается ОДИН И ТОТ ЖЕ набор полей — обёртка лишь снимается; лишние поля не читаются.
    /// </summary>
    public static Fields Read(string? body, string idField, int limit)
    {
        if (string.IsNullOrWhiteSpace(body)) return Fields.Bad(ProblemBody);
        if (body!.Contains('\0', StringComparison.Ordinal)) return Fields.Bad(ProblemBody);

        JsonElement root;

        try
        {
            using var document = JsonDocument.Parse(body);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return Fields.Bad(ProblemBody);

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Fields.Bad(ProblemBody);
        }

        if (root.TryGetProperty("request", out var envelope) && envelope.ValueKind == JsonValueKind.Object)
            root = envelope;

        if (!root.TryGetProperty(idField, out var idFieldValue) || idFieldValue.ValueKind != JsonValueKind.String)
            return Fields.Bad(ProblemBody);

        var id = (idFieldValue.GetString() ?? string.Empty).Trim();

        if (!PhoneTaskBody.ValidId(id)) return Fields.Bad(ProblemId);

        if (!root.TryGetProperty(TitleField, out var titleField) || titleField.ValueKind != JsonValueKind.String)
            return Fields.Bad(ProblemBody);

        var title = Normalize(titleField.GetString());

        if (title.Length == 0) return Fields.Bad(ProblemEmpty);
        if (title.Length > limit) return Fields.Bad(ProblemLong);

        return Fields.Good(id, title);
    }

    /// <summary>
    /// ОЧИСТИТЬ ИМЯ ОТ ТОГО, ЧЕМ ПОДДЕЛЫВАЮТ ВИД (те же семейства, что у движка для имён сессий).
    ///
    /// 1. **ESC-последовательности вырезаются ЦЕЛИКОМ:** OSC (`ESC ] … BEL|ST`) и CSI
    ///    (`ESC [ … 0x40–0x7E`), плюс двухсимвольные ESC-пары. Пропустить ESC, оставив хвост, значило
    ///    бы оставить в имени `]0;…` — то есть всё равно подделку, только без первого знака.
    /// 2. **C0/C1 и DEL** (включая таб и перевод строки) в имя не входят: таб — пробел, прочие — вон.
    /// 3. **DIRECTIONAL_CONTROL** (`U+200B`, `U+200E`, `U+200F`, `U+202A–U+202E`, `U+2060–U+2064`,
    ///    `U+2066–U+206F`, `U+FEFF`) — тоже вон: иначе название группы переворачивается на экране.
    /// 4. Пробелы схлопываются в один, края обрезаются.
    /// 5. Одинокие половины суррогатной пары (битый UTF-16) — тоже мусор, а не имя.
    /// </summary>
    public static string Normalize(string? title)
    {
        var text = title ?? string.Empty;
        var builder = new StringBuilder(text.Length);
        var gap = false;

        for (var index = 0; index < text.Length; index++)
        {
            var symbol = text[index];

            if (symbol == '\u001B')
            {
                // OSC: ESC ] … BEL или ESC \\ (ST). Хвост последовательности в имя НЕ попадает.
                if (index + 1 < text.Length && text[index + 1] == ']')
                {
                    index += 2;

                    while (index < text.Length && text[index] != '\u0007' && text[index] != '\u001B') index++;

                    if (index < text.Length && text[index] == '\u001B'
                        && index + 1 < text.Length && text[index + 1] == '\\') index++;

                    continue;
                }

                // CSI: ESC [ … финальный знак 0x40–0x7E. Он тоже вырезается — вместе с параметрами.
                if (index + 1 < text.Length && text[index + 1] == '[')
                {
                    index += 2;

                    while (index < text.Length && (text[index] < '\u0040' || text[index] > '\u007E')) index++;

                    continue;
                }

                // Двухсимвольная ESC-пара (ESC 7, ESC =, ESC (>–) либо одинокий ESC в конце.
                index++;
                continue;
            }

            if (char.IsWhiteSpace(symbol))
            {
                gap = true;
                continue;
            }

            if (IsDirectional(symbol) || IsControl(symbol)) continue;

            if (char.IsSurrogate(symbol))
            {
                if (char.IsHighSurrogate(symbol) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
                {
                    if (gap && builder.Length > 0) builder.Append(' ');
                    gap = false;

                    builder.Append(symbol).Append(text[index + 1]);
                    index++;
                }

                continue;
            }

            if (gap && builder.Length > 0) builder.Append(' ');
            gap = false;

            builder.Append(symbol);
        }

        return builder.ToString();
    }

    /// <summary>C0/C1 и DEL: управляющие знаки, которым в имени нечего делать.</summary>
    private static bool IsControl(char symbol) =>
        symbol < '\u0020' || symbol == '\u007F' || (symbol >= '\u0080' && symbol <= '\u009F');

    /// <summary>
    /// DIRECTIONAL_CONTROL — невидимые знаки, которые меняют ПОКАЗ (RTL-обман) и ломают сравнение имён.
    /// Перечень — из того же набора, что у движка для имён сессий (`dsh-session-title` 0.2.1-rc.2).
    /// </summary>
    private static bool IsDirectional(char symbol) =>
        symbol == '\u200B' || symbol == '\u200E' || symbol == '\u200F'
        || (symbol >= '\u202A' && symbol <= '\u202E')
        || (symbol >= '\u2060' && symbol <= '\u2064')
        || (symbol >= '\u2066' && symbol <= '\u206F')
        || symbol == '\uFEFF';
}

/// <summary>
/// ОТВЕТ ДВИЖКА НА ПЕРЕИМЕНОВАНИЕ — ПРИНЯТОЕ ИМЯ, А НЕ ЗАПРОШЕННОЕ (S6, ADR-1).
///
/// **Зачем отдельное чтение.** `session/rename` отдаёт `{title, seq}` — то есть имя УЖЕ после своего
/// нормализатора, который режет по БАЙТАМ (`maxTitleBytes` — настройка движка, не константа).
/// `workspace/rename` отдаёт обновлённую запись — у неё `title` тоже своё. Телефону уходит то, что
/// ПРИНЯТО: иначе человек прочитал бы своё имя, а в шапке сессии и в заголовке группы стояло бы
/// другое — то есть молчаливая потеря (DEF-071).
/// </summary>
public sealed record PhoneRenameOutcome(bool Ok, string Title, string Code, string Reason)
{
    /// <summary>Разобрать нечего: движок молчал или ответил не той формы.</summary>
    public static PhoneRenameOutcome Unreadable { get; } = new(false, string.Empty, string.Empty, string.Empty);

    /// <summary>Имя у движка стало пустым (<c>session/title-invalid</c>).</summary>
    public bool TitleInvalid => string.Equals(Code, "session/title-invalid", StringComparison.Ordinal);

    /// <summary>Движок не нашёл сессию (<c>session/not-found</c>).</summary>
    public bool SessionGone => string.Equals(Code, "session/not-found", StringComparison.Ordinal);

    /// <summary>Движок не нашёл пространство (<c>workspace/not-found</c>).</summary>
    public bool WorkspaceGone => string.Equals(Code, "workspace/not-found", StringComparison.Ordinal);

    /// <summary>Имя занято другим пространством (<c>workspace/name-conflict</c>).</summary>
    public bool NameConflict => string.Equals(Code, "workspace/name-conflict", StringComparison.Ordinal);

    /// <summary>
    /// Движок отказал по ФОРМЕ имени — <c>gateway/bad-request</c>: у пространства это и есть
    /// «пустое имя» (движок делает только `trim()`).
    /// </summary>
    public bool BadName => string.Equals(Code, "gateway/bad-request", StringComparison.Ordinal);

    /// <summary>Отказ движка, которого нет в перечне двери: телефону — слова «не удалось», код — в журнал.</summary>
    public bool Other =>
        Code.Length > 0 && !TitleInvalid && !SessionGone && !WorkspaceGone && !NameConflict && !BadName;

    /// <summary>Прочитать ответ: ошибка — код и причина, успех — ПРИНЯТОЕ имя из <c>value.title</c>.</summary>
    public static PhoneRenameOutcome Read(PhoneEngineAnswer? answer)
    {
        if (answer is null || answer.Status == 0) return Unreadable;
        if (string.IsNullOrWhiteSpace(answer.Body)) return Unreadable;

        JsonElement root;

        try
        {
            using var document = JsonDocument.Parse(answer.Body);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return Unreadable;

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Unreadable;
        }

        if (!root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object)
            return Unreadable;

        if (result.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
        {
            var code = Str(error, "code");

            return new PhoneRenameOutcome(false, string.Empty, code.Length > 0 ? code : "error", ReasonOf(error));
        }

        if (!result.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object)
            return Unreadable;

        // ДВЕ ФОРМЫ УСПЕХА, И ОБЕ НАСТОЯЩИЕ (замер t21 на живом движке 0.1.5-rc.2):
        // * `session/rename` → `result.value.title`;
        // * `workspace/rename` → `result.value.workspace.title` — и это НЕ мелочь: пока читалась только
        //   первая форма, дверь отвечала «не удалось» там, где движок имя УЖЕ поменял (найдено живым
        //   прогоном: `workspace.json` содержал новое имя, а телефон читал отказ).
        var title = Str(value, "title");

        if (title.Length == 0
            && value.TryGetProperty("workspace", out var workspace)
            && workspace.ValueKind == JsonValueKind.Object)
            title = Str(workspace, "title");

        // ПУСТОГО УСПЕХА НЕ БЫВАЕТ: движок вернул запись без имени — значит ответ не той формы, и
        // телефону говорить «готово» нельзя (он показал бы пустой заголовок).
        return title.Length == 0 ? Unreadable : new PhoneRenameOutcome(true, title, string.Empty, string.Empty);
    }

    /// <summary>Причина отказа словами машины: <c>details.reason</c>, иначе <c>message</c> (как у прочих дверей).</summary>
    private static string ReasonOf(JsonElement error)
    {
        if (error.TryGetProperty("details", out var details)
            && details.ValueKind == JsonValueKind.Object
            && details.TryGetProperty("reason", out var reason)
            && reason.ValueKind == JsonValueKind.String)
            return reason.GetString() ?? string.Empty;

        return Str(error, "message");
    }

    private static string Str(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}

/// <summary>
/// ТЕЛО ДВЕРИ АРХИВА/ВОЗВРАТА — ровно ОДНО поле `sessionId` (волна 8, 6.1). Принимаются обе формы:
/// плоская и обёрнутая в `request` (так шлёт пульт); лишние поля не читаются. Адрес сверяется
/// `PhoneTaskBody.ValidId` до движка — иначе телефон выбрал бы, какое поле читать.
/// </summary>
public static class PhoneArchiveBody
{
    public const string SessionField = PhoneTaskBody.SessionField;

    public sealed record Fields(bool Ok, string Id)
    {
        public static Fields Bad { get; } = new(false, string.Empty);
        public static Fields Good(string id) => new(true, id);
    }

    /// <summary>Разобрать тело двери: `{sessionId}` или `{request:{sessionId}}`. Пусто/мусор — отказ ДО движка.</summary>
    public static Fields Read(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return Fields.Bad;
        if (body.Contains('\0', StringComparison.Ordinal)) return Fields.Bad;

        JsonElement root;

        try
        {
            using var document = JsonDocument.Parse(body);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return Fields.Bad;

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Fields.Bad;
        }

        if (root.TryGetProperty("request", out var envelope) && envelope.ValueKind == JsonValueKind.Object)
            root = envelope;

        if (!root.TryGetProperty(SessionField, out var idValue) || idValue.ValueKind != JsonValueKind.String)
            return Fields.Bad;

        var id = (idValue.GetString() ?? string.Empty).Trim();

        return PhoneTaskBody.ValidId(id) ? Fields.Good(id) : Fields.Bad;
    }
}

/// <summary>
/// ОТВЕТ ДВИЖКА НА АРХИВ/ВОЗВРАТ: успех — `result.value.archivedSessionIds` (полный набор, массив),
/// отказ — `result.error.code`. Исходы, которые дверь называет по-разному: сессия исчезла
/// (`session/not-found`) и сессия ещё работает (`workspace/session-active`: архив без `stopActivity`
/// движок НЕ делает — дверь НЕ останавливает ход молча).
/// </summary>
public sealed record PhoneArchiveOutcome(bool Ok, string Code, string Reason)
{
    public static PhoneArchiveOutcome Unreadable { get; } = new(false, string.Empty, string.Empty);

    /// <summary>Движок не нашёл сессию (`session/not-found`).</summary>
    public bool SessionGone => string.Equals(Code, "session/not-found", StringComparison.Ordinal);

    /// <summary>Сессия ещё работает (`workspace/session-active`) — архив её не принимает.</summary>
    public bool Active => string.Equals(Code, "workspace/session-active", StringComparison.Ordinal);

    /// <summary>Прочитать ответ: ошибка — код и причина, успех — есть массив `archivedSessionIds`.</summary>
    public static PhoneArchiveOutcome Read(PhoneEngineAnswer? answer)
    {
        if (answer is null || answer.Status == 0 || string.IsNullOrWhiteSpace(answer.Body)) return Unreadable;

        JsonElement root;

        try
        {
            using var document = JsonDocument.Parse(answer.Body);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return Unreadable;

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Unreadable;
        }

        if (!root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object)
            return Unreadable;

        if (result.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
        {
            var code = error.TryGetProperty("code", out var codeValue) && codeValue.ValueKind == JsonValueKind.String
                ? codeValue.GetString() ?? string.Empty
                : string.Empty;
            var reason = string.Empty;

            if (error.TryGetProperty("details", out var details)
                && details.ValueKind == JsonValueKind.Object
                && details.TryGetProperty("reason", out var reasonValue)
                && reasonValue.ValueKind == JsonValueKind.String)
                reason = reasonValue.GetString() ?? string.Empty;

            if (reason.Length == 0
                && error.TryGetProperty("message", out var messageValue)
                && messageValue.ValueKind == JsonValueKind.String)
                reason = messageValue.GetString() ?? string.Empty;

            return new PhoneArchiveOutcome(false, code.Length > 0 ? code : "error", reason);
        }

        if (!result.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object)
            return Unreadable;

        if (!value.TryGetProperty("archivedSessionIds", out var archived) || archived.ValueKind != JsonValueKind.Array)
            return Unreadable;

        return new PhoneArchiveOutcome(true, string.Empty, string.Empty);
    }
}
/// <summary>
/// ТИП КАРТИНКИ ПО СИГНАТУРЕ — НАШЕ РЕШЕНИЕ, И ОНО НЕ ОБСУЖДАЕТСЯ С ТЕЛЕФОНОМ (контракт t1 §4.2).
///
/// **Зачем.** Объявленный тип — это СЛОВО телефона, а не факт о байтах: браузеры врут (`.jpg` с
/// PNG внутри, HEIC под именем JPEG). Движок отвергает такую подмену сам (`IMAGE_TYPE_MISMATCH`,
/// замер 4–5 мс), но дверь обязана ответить СЛОВАМИ и ДО движка — иначе телефон тратит 28 МБ и
/// секунды впустую.
///
/// **Чего сюда нет доступа.** HEIC/HEIF (айфон) в списке нет намеренно: их нет в
/// `imageLimits.mediaTypes` движка, и принимать их значило бы обещать то, чего движок не сделает.
/// </summary>
public static class PhoneImageType
{
    public const string Png = "image/png";
    public const string Jpeg = "image/jpeg";
    public const string WebP = "image/webp";
    public const string Gif = "image/gif";

    /// <summary>Тип по первым байтам. Пустая строка — «это не картинка, которую можно отправить».</summary>
    public static string Detect(ReadOnlySpan<byte> bytes)
    {
        // PNG: 89 50 4E 47 0D 0A 1A 0A — восемь байт, и все восемь сверяются.
        if (bytes.Length >= 8
            && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
            return Png;

        // JPEG: FF D8 FF — три байта (четвёртый бывает разный: JFIF, Exif, raw).
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return Jpeg;

        // WebP: RIFF в 0…3 И WEBP в 8…11 — одной половины мало: RIFF бывает и у WAV/AVI.
        if (bytes.Length >= 12
            && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
            return WebP;

        // GIF: GIF87a или GIF89a — шесть байт.
        if (bytes.Length >= 6 && bytes[0] == (byte)'G' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F'
            && bytes[3] == (byte)'8' && (bytes[4] == (byte)'7' || bytes[4] == (byte)'9')
            && bytes[5] == (byte)'a')
            return Gif;

        return string.Empty;
    }

    /// <summary>Короткое имя типа для журнала: <c>png</c>/<c>jpeg</c>/<c>webp</c>/<c>gif</c> (без `image/`).</summary>
    public static string Short(string? mediaType) =>
        (mediaType ?? string.Empty).StartsWith("image/", StringComparison.Ordinal)
            ? mediaType![6..]
            : mediaType ?? string.Empty;
}

/// <summary>
/// BASE64 ИЗ ТЕЛА — СВОЯ ПРОВЕРКА, А НЕ ДОВЕРИЕ К РАЗБОРЩИКУ.
///
/// **Зачем не `Convert.FromBase64String` напрямую.** Он бросает исключение на мусоре (а нам нужно
/// СЛОВО, а не стек), и требует кратной четырёх строки: браузер всегда досыпает «=», но рукописный
/// клиент может и нет — такую строку досыпаем МЫ и говорим об этом честно (контракт §2.1).
///
/// **`data:`-префикс не принимается.** Телефон шлёт чистый base64; строка вида
/// `data:image/jpeg;base64,…` — это уже не то, о чём дверь договорилась, и пропускать её значило бы
/// держать два формата тела вместо одного.
/// </summary>
public static class PhoneImageData
{
    private const string DataPrefix = "data:";

    /// <summary>
    /// СКОЛЬКО ЗНАКОВ BASE64 МОЖЕТ БЫТЬ У КАРТИНКИ НЕ БОЛЬШЕ ПРЕДЕЛА — СЧИТАЕТСЯ ДО ДЕКОДА.
    ///
    /// Формула точная для НАШЕГО формата: <c>4 * ceil(n / 3)</c> знаков на <c>n</c> байт (включая «=»
    /// на конце). Именно так длина base64 сверяется с пределом движка ДО того, как из неё вырастут
    /// мегабайты байтов (находка t7: сегодня первым срабатывает `Detect` и врёт словом «не тот формат»).
    /// </summary>
    public static long Base64Ceiling(long maxImageBytes) =>
        maxImageBytes <= 0 ? 0 : 4L * ((maxImageBytes + 2) / 3);

    /// <summary>
    /// ДЛИНА BASE64 И САМИ БАЙТЫ — ИЗ ПОТОКА JSON, БЕЗ СТРОКИ НА ДВАДЦАТЬ МЕГАБАЙТ И БЕЗ КОПИИ ТЕЛА.
    ///
    /// **Зачем поток, а не `JsonElement`.** У `JsonElement` нет сырого span значения: чтобы узнать
    /// длину base64 до декода, пришлось бы звать `GetRawText()` — то есть создать ту самую строку,
    /// которую мы убираем. `Utf8JsonReader` читает по месту: `ValueSpan.Length` — длина БЕЗ строки,
    /// а `GetBytesFromBase64()` — сразу байты.
    ///
    /// **Порядок — контракт t1 §2.5, и он же находка t7:** длина base64 сверяется с потолком ДО декода
    /// (<see cref="Outcome.TooBig"/>), и только потом байты появляются вообще. Иначе на 28 МиБ мусора
    /// дверь сначала декодировала бы 20 МиБ и только потом говорила «не тот формат».
    ///
    /// ⚠️ **Пик памяти не измерен:** убраны копия документа и строка base64 в UTF-16, но число
    /// Private Bytes замером не подтверждено (нужен живой замер — не делался).
    /// </summary>
    public enum ImageScan
    {
        /// <summary>Байты есть и они в пределах длины.</summary>
        Ok,

        /// <summary>Поля нет или оно не той формы (это уже проверил шаг 1 — здесь — защита от гонки).</summary>
        Missing,

        /// <summary>Не base64 (или пусто): «фото не прочиталось».</summary>
        Unreadable,

        /// <summary>Знаков base64 больше, чем влезает в предел движка (ДО декода) — «фото больше…».</summary>
        TooBig,

        /// <summary>В массиве оказалось больше фото, чем договорились (<see cref="PhoneTaskBody.MaxImages"/>).</summary>
        TooMany,
    }

    /// <summary>
    /// ПРОЧИТАТЬ СЕРИЮ ФОТО: поле-массив base64 → байты КАЖДОГО, ДЛИНЫ СВЕРЯЮТСЯ ДО ДЕКОДА.
    ///
    /// **Почему одним проходом, а не "прочитать документ и обойти массив".** `JsonDocument` на
    /// двадцати мегабайтах base64 — это дерево на всё тело; здесь же `Utf8JsonReader` читает по месту:
    /// `ValueSpan.Length` даёт длину base64 БЕЗ строки, а `GetBytesFromBase64()` — сразу байты.
    ///
    /// <paramref name="expected"/> — сколько фото объявил шаг 1. Расхождение — `Unreadable`
    /// (тело поменялось между шагами: "защита от гонки"), а больше <see cref="PhoneTaskBody.MaxImages"/>
    /// — `TooMany` (предел проверяется и здесь, чтобы не собирать двадцать кадров «на всякий случай»).
    /// </summary>
    public static ImageScan ReadImageSeries(
        ReadOnlyMemory<byte> body, string field, int expected, long maxImageBytes, out IReadOnlyList<byte[]> images)
    {
        var found = new List<byte[]>(expected > 0 ? expected : 1);

        images = found;

        if (field.Length == 0 || expected <= 0) return ImageScan.Missing;

        var reader = new Utf8JsonReader(body.Span);

        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            if (reader.CurrentDepth != 1 || !reader.ValueTextEquals(field)) continue;

            if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray) return ImageScan.Missing;

            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndArray) return Finish(found, expected);

                if (reader.TokenType == JsonTokenType.String)
                {
                    if (found.Count >= PhoneTaskBody.MaxImages) return ImageScan.TooMany;

                    var scan = TakeValue(ref reader, maxImageBytes, out var bytes, out _);

                    if (scan != ImageScan.Ok) return scan;

                    found.Add(bytes);

                    continue;
                }

                if (reader.TokenType != JsonTokenType.StartObject) return ImageScan.Unreadable;

                if (found.Count >= PhoneTaskBody.MaxImages) return ImageScan.TooMany;

                var one = ReadObjectData(ref reader, maxImageBytes, out var single);

                if (one != ImageScan.Ok) return one;

                found.Add(single);
            }

            return ImageScan.Unreadable;
        }

        return ImageScan.Missing;
    }

    /// <summary>В объекте фото — только поле <c>data</c>; остальное (mediaType, name) не читается.</summary>
    private static ImageScan ReadObjectData(
        ref Utf8JsonReader reader, long maxImageBytes, out byte[] bytes)
    {
        bytes = Array.Empty<byte>();

        var depth = reader.CurrentDepth;

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == depth) return ImageScan.Unreadable;

            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            if (reader.CurrentDepth != depth + 1 || !reader.ValueTextEquals(PhoneTaskBody.ImageDataField)) continue;

            if (!reader.Read() || reader.TokenType != JsonTokenType.String) return ImageScan.Unreadable;
            var scan = TakeValue(ref reader, maxImageBytes, out bytes, out _);

            if (scan != ImageScan.Ok) return scan;

            // ДОЧИТАТЬ ОБЪЕКТ ДО КОНЦА (F-5 ревью t11): за `data` могут идти другие поля —
            // `mediaType`, `name`, `cwd`, `workspaceId` и даже вложенный `attachment`. Без этого
            // внешний цикл принимал бы их за элементы массива и отвечал «не та форма» — ложью.
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == depth)
                    return ImageScan.Ok;

                // Вложенный объект/массив пропускаем целиком: он — чужое поле, не наш кадр.
                if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray
                    && reader.CurrentDepth > depth)
                {
                    reader.Skip();
                }
            }

            return ImageScan.Unreadable;
        }

        return ImageScan.Unreadable;
    }

    /// <summary>СОШЛОСЬ ЛИ ЧИСЛО: шаг 1 и шаг 2 читают одно тело, и расхождение — не «ладно».</summary>
    private static ImageScan Finish(IReadOnlyList<byte[]> found, int expected) =>
        found.Count == expected ? ImageScan.Ok : ImageScan.Unreadable;

    public static ImageScan ReadImageBytes(
        ReadOnlyMemory<byte> body, long maxImageBytes, out byte[] bytes, out long base64Length)
    {
        bytes = Array.Empty<byte>();
        base64Length = 0;

        var reader = new Utf8JsonReader(body.Span);

        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            if (reader.CurrentDepth != 1 || !reader.ValueTextEquals(PhoneTaskBody.ImageField)) continue;

            if (!reader.Read()) return ImageScan.Missing;

            if (reader.TokenType == JsonTokenType.String)
                return TakeValue(ref reader, maxImageBytes, out bytes, out base64Length);

            if (reader.TokenType != JsonTokenType.StartObject) return ImageScan.Missing;

            // ФОРМА ОБЪЕКТА: `{"mediaType":…, "data":…}`. Глубина 2 — только поля самого объекта фото.
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == 1) return ImageScan.Missing;

                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                if (reader.CurrentDepth != 2 || !reader.ValueTextEquals(PhoneTaskBody.ImageDataField)) continue;

                if (!reader.Read() || reader.TokenType != JsonTokenType.String) return ImageScan.Missing;

                return TakeValue(ref reader, maxImageBytes, out bytes, out base64Length);
            }

            return ImageScan.Missing;
        }

        return ImageScan.Missing;
    }

    /// <summary>ОДНО ЗНАЧЕНИЕ BASE64: сначала ДЛИНА (без строки), потом декод (тоже без неё — где можно).</summary>
    private static ImageScan TakeValue(
        ref Utf8JsonReader reader, long maxImageBytes, out byte[] bytes, out long base64Length)
    {
        bytes = Array.Empty<byte>();
        base64Length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;

        if (base64Length == 0) return ImageScan.Unreadable;

        // ⚠️ ДО ДЕКОДА. Мутация «сначала декодировать, потом сверять» меняет СЛОВО отказа
        // («не тот формат» вместо «фото больше») — на этом стоит проверка в наборе.
        if (maxImageBytes > 0 && base64Length > Base64Ceiling(maxImageBytes)) return ImageScan.TooBig;

        try
        {
            bytes = reader.GetBytesFromBase64();

            return bytes.Length > 0 ? ImageScan.Ok : ImageScan.Unreadable;
        }
        catch (FormatException)
        {
            // БЕЗ «=» НА КОНЦЕ (рукописный клиент): разбираем ТЕ ЖЕ БАЙТЫ по 6-битным группам.
            // СТРОКИ ЗДЕСЬ НЕТ — и это важно: `GetString()` на 28 МиБ base64 создавал строку UTF-16
            // до ~56 МиБ — ровно то, от чего этот разбор и уходил (t18, R-10).
            return TryDecodeSpan(
                reader.HasValueSequence ? ReadOnlySpan<byte>.Empty : reader.ValueSpan, out bytes)
                ? ImageScan.Ok
                : ImageScan.Unreadable;
        }
    }

    /// <summary>
    /// РАЗОБРАТЬ BASE64 В БАЙТЫ. <c>false</c> — не base64; <paramref name="padding"/> — сколько «=»
    /// мысленно досыпать (0…2), чтобы отправить движку ГОДНУЮ строку.
    /// </summary>
    public static bool TryDecode(string? text, out byte[] bytes, out int padding)
    {
        bytes = Array.Empty<byte>();
        padding = 0;

        var value = (text ?? string.Empty).Trim();

        if (value.Length == 0) return false;
        if (value.StartsWith(DataPrefix, StringComparison.OrdinalIgnoreCase)) return false;

        var tail = 0;

        for (var index = value.Length - 1; index >= 0 && value[index] == '='; index--) tail++;

        if (tail > 2) return false;

        for (var index = 0; index < value.Length - tail; index++)
        {
            var symbol = value[index];

            var ok = symbol is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/';

            if (!ok) return false;
        }

        var content = value.Length - tail;
        var rest = content % 4;

        if (content == 0 || rest == 1) return false;

        var required = rest == 0 ? 0 : 4 - rest;

        if (tail > 0 && tail != required) return false;

        padding = required - tail;

        var canonical = padding == 0 ? value : value + new string('=', padding);
        var buffer = new byte[canonical.Length / 4 * 3];

        if (!Convert.TryFromBase64String(canonical, buffer, out var written)) return false;

        bytes = written == buffer.Length ? buffer : buffer[..written];

        return true;
    }

    /// <summary>
    /// РАЗОБРАТЬ BASE64 ИЗ БАЙТОВ — БЕЗ СТРОКИ ВООБЩЕ (t18, R-10).
    ///
    /// **Зачем ещё один разбор.** `GetBytesFromBase64()` декодирует из span, но требует «=» на месте:
    /// без них бросает `FormatException`. Прежний запасной путь звал `GetString()` — то есть создавал
    /// ту самую строку UTF-16 (до ~56 МиБ на 28 МиБ base64), от которой мы ушли. Здесь те же байты
    /// просто читаются по 6-битным группам; «=» на конце учитываются как ОТСУТСТВУЮЩИЕ данные.
    /// </summary>
    public static bool TryDecodeSpan(ReadOnlySpan<byte> raw, out byte[] bytes)
    {
        bytes = Array.Empty<byte>();

        var length = raw.Length;

        if (length == 0 || length % 4 == 1) return false;

        var tail = 0;

        while (tail < 2 && tail < length && raw[length - 1 - tail] == (byte)'=') tail++;

        var content = length - tail;
        var rest = content % 4;

        if (content == 0 || rest == 1) return false;

        var required = rest == 0 ? 0 : 4 - rest;

        if (tail > 0 && tail != required) return false;

        var size = (content + required) / 4 * 3 - required;

        if (size <= 0) return false;

        var buffer = new byte[size];
        var write = 0;

        for (var index = 0; index < content; index += 4)
        {
            var left = content - index;

            var a = Symbol(raw[index]);
            var b = left > 1 ? Symbol(raw[index + 1]) : 0;
            var c = left > 2 ? Symbol(raw[index + 2]) : 0;
            var d = left > 3 ? Symbol(raw[index + 3]) : 0;

            if (a < 0 || b < 0 || c < 0 || d < 0) return false;

            var chunk = (a << 18) | (b << 12) | (c << 6) | d;

            if (write < size) buffer[write++] = (byte)(chunk >> 16);
            if (write < size) buffer[write++] = (byte)(chunk >> 8);
            if (write < size) buffer[write++] = (byte)chunk;
        }

        bytes = buffer;

        return true;
    }

    /// <summary>Значение одного знака base64 (0…63), <c>-1</c> — не из алфавита.</summary>
    private static int Symbol(byte symbol) => symbol switch
    {
        >= (byte)'A' and <= (byte)'Z' => symbol - (byte)'A',
        >= (byte)'a' and <= (byte)'z' => symbol - (byte)'a' + 26,
        >= (byte)'0' and <= (byte)'9' => symbol - (byte)'0' + 52,
        (byte)'+' => 62,
        (byte)'/' => 63,
        _ => -1,
    };
}

/// <summary>
/// ЗАЩЁЛКА «ОДНА ОТПРАВКА В ПОЛЁТЕ» (контракт §7.2, DEF-072).
///
/// **Зачем.** Двойное нажатие «Отправить» — не редкость на телефоне (палец, перерисовка, две
/// вкладки). Без защёлки два одновременных запроса дают два вызова движка: у D1 это два сообщения
/// в одном разговоре, у D2 — ДВА разговора. Защёлка отвечает второй отправке <c>403</c> словами,
/// НЕ ЗОВЯ движок.
///
/// **Ключ — тот, по которому двойное нажатие действительно двойное** (контракт §7.2): у D1 это
/// <c>sessionId</c> (два человека в одну сессию), у D2 — устройство (разговора ещё нет, а два разных
/// <c>requestId</c> от двойного нажатия родили бы два разговора).
///
/// **Срок 25 с — ДОЛЬШЕ СРОКА СВОЕЙ ДВЕРИ (находка t7, N-1).** Защёлка снимается в <c>finally</c>;
/// срок нужен на случай, когда вызов завис и <c>finally</c> не случился: иначе одна беда заперла бы
/// сессию (или телефон) навсегда.
///
/// ⚠️ **Почему не 20 с, как было.** Дверь D2 вправе работать 22 с (<see cref="PhoneGate.NewDoorTimeout"/>):
/// два вызова движка по 10 с. С защёлкой на 20 с в окне 20…22 с первая отправка ЕЩЁ ШЛА БЫ, а
/// защёлка уже истекла бы — и вторая отправка с ДРУГИМ <c>requestId</c> (двойное нажатие, вторая
/// вкладка) заняла бы освободившееся место и позвала <c>session/create</c>, то есть родила ВТОРОЙ
/// разговор ровно там, ради чего защёлка и заведена. Срок защёлки теперь строго больше срока двери,
/// с запасом 3 с: пока дверь может работать, защёлка жива.
/// </summary>
public sealed class PhoneTaskLatch
{
    /// <summary>
    /// Сколько живёт защёлка сама, если её не сняли (контракт §7.2). Больше срока двери D2 на 3 с:
    /// см. объяснение выше (N-1). Одно место — здесь; двери зовут только <see cref="TryTake"/>.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(25);

    /// <summary>
    /// СКОЛЬКО ЖИВЁТ ЗАЩЁЛКА ДВЕРИ С ФОТОМ — <b>48 с</b> (контракт t1 §2.3).
    ///
    /// ⚠️ Причина другая, чем у 25 с, и её надо назвать: сама дверь с фото вправе работать 45 с
    /// (чтение тела 40 с + приём движка до 884 мс по замеру), а защёлка обязана быть ДОЛЬШЕ двери (N-1),
    /// иначе в окне между сроком двери и сроком защёлки вторая отправка заняла бы освободившееся место
    /// и второй раз позвала движок. 48 > 45 с запасом 3 с.
    /// </summary>
    public static readonly TimeSpan PromptImageLifetime = TimeSpan.FromSeconds(48);

    /// <summary>
    /// ЗАНЯТЫЕ МЕСТА: ключ → КОГДА ЗАНЯТО и НА КАКОЙ СРОК. Срок у записи свой, а не общий: у текстовой
    /// двери 25 с, у двери с фото 48 с (<see cref="PromptImageLifetime"/>), и протухание считается
    /// по сроку САМОЙ записи — иначе одна из двух дверей получила бы чужой срок.
    /// </summary>
    private readonly Dictionary<string, (DateTimeOffset At, TimeSpan Life)> _busy = new(StringComparer.Ordinal);

    private readonly object _gate = new();

    /// <summary>
    /// Занять место. <c>false</c> — отправка уже идёт, и вторая получает отказ словами.
    /// <paramref name="life"/> — свой срок записи; пусто — <see cref="Lifetime"/> (текстовые двери).
    /// </summary>
    public bool TryTake(string key, DateTimeOffset now, TimeSpan? life = null)
    {
        if (key.Length == 0) return true;

        lock (_gate)
        {
            Purge(now);

            if (_busy.ContainsKey(key)) return false;

            _busy[key] = (now, life ?? Lifetime);

            return true;
        }
    }

    /// <summary>Вернуть место. Зовётся ВСЕГДА — и на успехе, и на отказе (в <c>finally</c>).</summary>
    public void Release(string key)
    {
        if (key.Length == 0) return;

        lock (_gate) _busy.Remove(key);
    }

    /// <summary>Сколько отправок в полёте прямо сейчас (число для журнала и проверок).</summary>
    public int Count
    {
        get
        {
            lock (_gate) return _busy.Count;
        }
    }

    private void Purge(DateTimeOffset now)
    {
        if (_busy.Count == 0) return;

        List<string>? stale = null;

        foreach (var pair in _busy)
            if (now - pair.Value.At > pair.Value.Life)
                (stale ??= new List<string>()).Add(pair.Key);

        if (stale is null) return;

        foreach (var key in stale) _busy.Remove(key);
    }
}

/// <summary>
/// КАРТА ПОВТОРОВ D2: <c>requestId → sessionId</c> (контракт §3.5).
///
/// **Почему карта, а не довод <c>sessionId</c>.** `session/create` с нашим <c>sessionId</c> перестаёт
/// быть идемпотентным сразу после первого хода: движок переиспользует сохранённый разговор только
/// пока тот пуст, иначе чеканит новый (§0.2). Значит повтор после «принято» создал бы ВТОРОЙ
/// разговор. Карта помнит, какой разговор уже создан этим <c>requestId</c>, и повтор уходит в него.
///
/// **Границы названы:** 10 минут, не больше 64 записей (вытесняется самая старая), память только
/// в процессе — после перезапуска панели повтор создаст второй разговор (§13 контракта).
/// </summary>
public sealed class PhoneNewMap
{
    /// <summary>Сколько помним пару <c>requestId → sessionId</c>.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>Сколько записей держим: телефон не ставит по разговору в секунду, а память не бесконечна.</summary>
    public const int MaxEntries = 64;

    private readonly Dictionary<string, (string SessionId, DateTimeOffset At)> _map = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    /// <summary>Вспомнить разговор по <c>requestId</c>. <c>false</c> — пары нет или она протухла.</summary>
    public bool TryGet(string requestId, DateTimeOffset now, out string sessionId)
    {
        sessionId = string.Empty;

        if (requestId.Length == 0) return false;

        lock (_gate)
        {
            if (!_map.TryGetValue(requestId, out var entry)) return false;

            if (now - entry.At > Lifetime)
            {
                _map.Remove(requestId);

                return false;
            }

            sessionId = entry.SessionId;

            return true;
        }
    }

    /// <summary>
    /// ЗАПОМНИТЬ ПАРУ. Ставится СРАЗУ после <c>session/create</c> — до <c>session/prompt</c>:
    /// если задача не принялась, повтор обязан уйти в ЭТОТ разговор, а не создать второй (§3.4).
    /// </summary>
    public void Put(string requestId, string sessionId, DateTimeOffset now)
    {
        if (requestId.Length == 0 || sessionId.Length == 0) return;

        lock (_gate)
        {
            Purge(now);

            if (!_map.ContainsKey(requestId) && _map.Count >= MaxEntries)
            {
                var oldest = _map.MinBy(pair => pair.Value.At).Key;

                _map.Remove(oldest);
            }

            _map[requestId] = (sessionId, now);
        }
    }

    /// <summary>Сколько записей в карте — число в журнал (контракт §3.6).</summary>
    public int Count
    {
        get
        {
            lock (_gate) return _map.Count;
        }
    }

    private void Purge(DateTimeOffset now)
    {
        if (_map.Count == 0) return;

        List<string>? stale = null;

        foreach (var pair in _map)
            if (now - pair.Value.At > Lifetime)
                (stale ??= new List<string>()).Add(pair.Key);

        if (stale is null) return;

        foreach (var key in stale) _map.Remove(key);
    }
}

/// <summary>
/// ОТВЕТ ДВИЖКА, ПРОЧИТАННЫЙ ПО СМЫСЛУ (а не пересланный телефону).
///
/// <see cref="Ok"/> — движок ответил и результат разобран; <see cref="Accepted"/> — он сказал
/// <c>accepted:true</c>; <see cref="Code"/> — код отказа (<c>session/not-found</c> и т. п.) — он
/// уходит ТОЛЬКО в журнал, человеку его не показывают (контракт §1.4);
/// <see cref="Reason"/> — машинная причина из <c>details.reason</c>, нужна для одного различения:
/// подчинённая сессия против занятости по другой причине.
/// </summary>
public sealed record PhoneEngineOutcome(bool Ok, bool Accepted, string SessionId, string Code, string Reason)
{
    /// <summary>Разобрать нечего: движок молчал или ответил не той формы.</summary>
    public static PhoneEngineOutcome Unreadable { get; } = new(false, false, string.Empty, string.Empty, string.Empty);

    /// <summary>Код отказа движка говорит «этого больше нет» (<c>session/not-found</c>).</summary>
    public bool SessionGone => string.Equals(Code, "session/not-found", StringComparison.Ordinal);

    /// <summary>Код отказа движка говорит «этот пункт уже не ждёт» (<c>session/queue-item-not-found</c>).</summary>
    public bool ItemGone => string.Equals(Code, "session/queue-item-not-found", StringComparison.Ordinal);

    /// <summary>Отказ по подчинённой сессии: её ведёт родитель, телефону вход туда закрыт.</summary>
    public bool SubagentBound =>
        string.Equals(Code, "session/agent-busy", StringComparison.Ordinal)
        && Reason.Contains("use subagent delivery", StringComparison.Ordinal);
}

/// <summary>
/// ЧТЕНИЕ ОТВЕТА ДВИЖКА. Форма — замер <c>docs\PHONE-LIVE.md</c> §2:
/// <c>{"result":{"ok":true,"value":{…}}}</c> или <c>{"result":{"error":{"code":"…","details":{…}}}}</c>.
/// Тело наружу НЕ отдаётся: калитка собирает свои объекты (контракт §9.1).
/// </summary>
public static class PhoneEngineResult
{
    public static PhoneEngineOutcome Read(PhoneEngineAnswer answer)
    {
        if (answer is null || answer.Status == 0) return PhoneEngineOutcome.Unreadable;

        if (string.IsNullOrWhiteSpace(answer.Body)) return PhoneEngineOutcome.Unreadable;

        JsonElement root;

        try
        {
            using var document = JsonDocument.Parse(answer.Body);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return PhoneEngineOutcome.Unreadable;

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return PhoneEngineOutcome.Unreadable;
        }

        if (!root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object)
            return PhoneEngineOutcome.Unreadable;

        if (result.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
        {
            var code = Text(error, "code");

            return new PhoneEngineOutcome(false, false, string.Empty, code.Length > 0 ? code : "error", Reason(error));
        }

        if (!result.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object)
            return PhoneEngineOutcome.Unreadable;

        var accepted = value.TryGetProperty("accepted", out var flag) && flag.ValueKind == JsonValueKind.True;

        return new PhoneEngineOutcome(true, accepted, Text(value, "sessionId"), string.Empty, string.Empty);
    }

    /// <summary>Причина отказа словами машины: <c>details.reason</c>, иначе <c>message</c>.</summary>
    private static string Reason(JsonElement error)
    {
        if (error.TryGetProperty("details", out var details)
            && details.ValueKind == JsonValueKind.Object
            && details.TryGetProperty("reason", out var reason)
            && reason.ValueKind == JsonValueKind.String)
            return reason.GetString() ?? string.Empty;

        return Text(error, "message");
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}

/// <summary>
/// ДОВОДЫ ДВИЖКУ — СОБИРАЕТ КАЛИТКА, И РОВНО ЭТИ (контракт §9.2).
///
/// **Почему одним местом.** Доводы — часть белого списка: телефон присылает четыре поля, а в движок
/// уходит конверт названной формы. Собери его в двух местах — и однажды в одном окажется поле
/// телефона (то самое, чего быть не должно: M5 контракта).
/// </summary>
public static class PhoneTaskArguments
{
    /// <summary>Режим по умолчанию — <c>queue</c>: следующий ход (§13).</summary>
    public const string Mode = "queue";

    /// <summary>Второй разрешённый режим — <c>steer</c>: следующий ШАГ того же хода (S3b, контракт t1 §3).</summary>
    public const string Steer = "steer";

    /// <summary>
    /// Доводы <c>session/prompt</c> для ТЕКСТОВОЙ двери: тот же <c>requestId</c>, что дал телефон
    /// (идемпотентность движка), и один текстовый part.
    /// </summary>
    public static string Prompt(string sessionId, string requestId, string text) =>
        Prompt(sessionId, requestId, text, Mode, Array.Empty<PhoneTaskBody.PhoneImagePart>());

    /// <summary>
    /// ДОВОДЫ <c>session/prompt</c> С СЕРИЕЙ ФОТО (S3b-UI, контракт t1 §6 + t2 §3) — ровно эта форма:
    /// <code>
    /// {"request":{"requestId":…,"sessionId":…,"mode":"queue"|"steer",
    ///  "content":[{"type":"text","text":…}?,
    ///             {"type":"image","mediaType":…,"data":"&lt;base64&gt;"}×1..5]}}
    /// </code>
    ///
    /// **Что сюда НЕ попадает и почему:**
    /// * <c>name</c> — имя/путь файла с телефона не едет ни в движок, ни в его журнал (M12);
    /// * <c>cwd</c>, <c>workspaceId</c>, <c>model</c>, <c>agentPreset</c>, <c>attachment</c> — ничего
    ///   из тела сверх перечисленного не читается вовсе, значит и попасть сюда не может;
    /// * объявленный телефоном <c>mediaType</c> — идёт тип, выведенный ИЗ СИГНАТУРЫ (<see cref="PhoneImagePart.Type"/>).
    ///
    /// **Порядок частей — «текст, затем фото ПО ПОРЯДКУ СЕРИИ»**: замер t1 сохраняет порядок как есть,
    /// и человек пишет подпись ПЕРЕД фото, а миниатюры в ленте — в том же порядке, в каком выбрал.
    ///
    /// ⚠️ <see cref="PhoneImagePart.Base64"/> вставляется СЫРЫМ: это уже проверенный base64
    /// (алфавит и длина проверены разбором), и повторное экранирование 28 МиБ только съело бы память.
    /// </summary>
    public static string Prompt(
        string sessionId, string requestId, string text, string mode, IReadOnlyList<PhoneTaskBody.PhoneImagePart> images)
    {
        var content = new StringBuilder();

        content.Append('[');

        if (text.Length > 0)
        {
            content.Append("{\"type\":\"text\",\"text\":").Append(Json(text)).Append('}');
        }

        foreach (var image in images)
        {
            // ЗАПЯТАЯ — ПЕРЕД КАЖДЫМ, КРОМЕ ПЕРВОГО: текст мог быть, а мог и не быть.
            if (content.Length > 1) content.Append(',');

            content.Append("{\"type\":\"image\",\"mediaType\":\"").Append(image.Type)
                .Append("\",\"data\":\"").Append(image.Base64).Append("\"}");
        }

        content.Append(']');

        // РЕЖИМ — ИЗ РАЗРЕШЁННОГО ВЫБОРА: сюда попадают только два слова (разбор отказывает остальным).
        var chosen = string.Equals(mode, Steer, StringComparison.Ordinal) ? Steer : Mode;

        return "{\"request\":{\"requestId\":" + Json(requestId)
            + ",\"sessionId\":" + Json(sessionId)
            + ",\"mode\":\"" + chosen + "\""
            + ",\"content\":" + content + "}}";
    }

    /// <summary>
    /// Доводы <c>session/create</c> — ОДНО поле, <c>workspaceId</c> (S6, ADR-5).
    ///
    /// **Без <c>cwd</c> — и это не мелочь.** Движок принимает `workspaceId` ИЛИ `cwd`, а вместе — отказ
    /// `gateway/bad-request` (Ф1); пустые доводы оставляли разговор без пространства — то есть
    /// ровно тот баг «Без группы», который владелец назвал багом. Своего умолчания калитка не
    /// выдумывает: выбор пространства приходит от телефона.
    /// </summary>
    public static string Create(string workspaceId) =>
        "{\"request\":{\"workspaceId\":" + Json(workspaceId) + "}}";

    /// <summary>
    /// Доводы <c>session/rename</c> и <c>workspace/rename</c> — по ДВА поля, и имя поля адреса
    /// приходит константой двери, а не из тела (иначе телефон выбрал бы, какое поле читать).
    /// </summary>
    public static string Rename(string idField, string id, string title) =>
        "{\"request\":{\"" + idField + "\":" + Json(id) + ",\"title\":" + Json(title) + "}}";
    /// <summary>Доводы <c>session/cancel</c>: только адрес сессии.</summary>
    public static string Cancel(string sessionId) =>
        "{\"request\":{\"sessionId\":" + Json(sessionId) + "}}";

    /// <summary>Доводы <c>session/updateQueue</c>: <c>action</c> — ОБЪЕКТ с <c>kind=remove</c> (§6.2).</summary>
    public static string Remove(string sessionId, string itemId) =>
        "{\"request\":{\"sessionId\":" + Json(sessionId)
        + ",\"itemId\":" + Json(itemId)
        + ",\"action\":{\"kind\":\"remove\"}}}";

    /// <summary>
    /// ДОВОДЫ <c>session/updateQueue</c> СО <c>action.kind=steer</c> — «вклиниться в идущий ход»
    /// (S3b-UI, контракт t2 §2). Форма — та же, что у remove: <c>sessionId</c>, <c>itemId</c>, <c>action</c>.
    ///
    /// ⚠️ Движок принимает steer только для пункта <c>next-turn</c> и только при ИДУЩЕМ ходе;
    /// повторный/спящий даёт <c>session/steer-unavailable</c> (замер t2 §2). Это свойство движка,
    /// а не наше: дверь его не обходит и не «пробует ещё раз».
    /// </summary>
    public static string SteerAction(string sessionId, string itemId) =>
        "{\"request\":{\"sessionId\":" + Json(sessionId)
        + ",\"itemId\":" + Json(itemId)
        + ",\"action\":{\"kind\":\"steer\"}}}";

    /// <summary>
    /// ДОВОДЫ <c>session/updateQueue</c> СО <c>action.kind=edit</c> — ПРАВКА ТЕКСТА ПУНКТА.
    ///
    /// ⚠️ **Только текст, и он ЗАМЕНЯЕТ содержимое целиком** (замер t2 §2: было 6 блоков, стал 1 текст,
    /// 0 фото). Поэтому фото-пункт на эту дверь не пускает КАЛИТКА (см. <see cref="PhoneGate"/>):
    /// иначе «правка» молча стёрла бы фотографии человека.
    /// </summary>
    public static string Edit(string sessionId, string itemId, string text) =>
        "{\"request\":{\"sessionId\":" + Json(sessionId)
        + ",\"itemId\":" + Json(itemId)
        + ",\"action\":{\"kind\":\"edit\",\"content\":[{\"type\":\"text\",\"text\":"
        + Json(text) + "}]}}}";

    /// <summary>
    /// Доводы <c>workspace/archiveSession</c> и <c>workspace/unarchiveSession</c> — ОДНО поле `sessionId`
    /// в конверте `request` (так объявлена сигнатура движка 0.2.1-rc.2). `stopActivity` дверь НЕ ставит:
    /// идущий ход не останавливается молча; движок ответит `workspace/session-active`, и это слово уйдёт человеку.
    /// </summary>
    public static string Archive(string sessionId) =>
        "{\"request\":{\"sessionId\":" + Json(sessionId) + "}}";

    private static string Json(string? text) =>
        JsonSerializer.Serialize(text ?? string.Empty, Readable);

    private static readonly JsonSerializerOptions Readable = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}
