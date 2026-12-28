using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Channels;
using DshPanel.Shell;

namespace DshPanel.Server;

/// <summary>
/// МАСКИРОВКА ПУТЕЙ И ИМЕНИ МАШИНЫ В ТОМ, ЧТО УЕЗЖАЕТ ТЕЛЕФОНУ (S1).
///
/// **От какого случая.** Движок кладёт домашний каталог и рабочие пути в собственные поля
/// (`cwd`, `projections.workingDirectory`, `tool/call.arguments`, `system/message`) — замер
/// `docs\PHONE-LIVE.md` §7. Калитка эти поля телефону не отдаёт вовсе (сборка по белому списку,
/// <see cref="PhoneList"/>, <see cref="PhoneLiveFrames"/>), но текст разговора и текст инструментов
/// человек может написать сам — а путь при этом остаётся путём. Поэтому последний рубеж — здесь:
/// что бы ни попало в строку, домашний каталог становится <c>~</c>, а имя машины — <c>***</c>.
///
/// ⚠️ **Это маскировка ДЛЯ ПОКАЗА, а не подмена работы:** маскируется только то, что уже уходит
/// телефону; на диск и в движок ничего не переписывается.
/// </summary>
public static class PhoneMasks
{
    /// <summary>Чем заменяется домашний каталог: так же, как в окнах и журнале (<see cref="DisplayMask"/>).</summary>
    public const string Home = "~";

    /// <summary>Чем заменяется имя машины. Три звезды — честная пометка «здесь было скрыто».</summary>
    public const string Machine = "***";

    private static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static readonly string MachineName = Environment.MachineName ?? string.Empty;

    /// <summary>
    /// ЗАМАСКИРОВАТЬ СТРОКУ. Понимает ОБЕ формы пути — обычную (<c>C:\Users\имя</c>) и
    /// JSON-ЭКРАНИРОВАННУЮ (<c>C:\\Users\\имя</c>): тело ответа движка правится СЫРЫМ текстом, а в нём
    /// обратные косые удвоены. Без второй формы маскировка «сработала бы» и не скрыла ничего —
    /// ровно тот вид тихой ошибки, который ищут проверкой с маркером.
    /// </summary>
    public static string Mask(string? text)
    {
        var value = text ?? string.Empty;

        if (value.Length == 0) return string.Empty;

        value = Replace(value, Profile);

        if (MachineName.Length >= 3) value = value.Replace(MachineName, Machine, StringComparison.OrdinalIgnoreCase);

        return value;
    }

    /// <summary>Обрезать текст до предела и сказать об этом многоточием (предел — <see cref="MaxText"/>).</summary>
    public static string Cut(string? text, int max)
    {
        var value = text ?? string.Empty;

        if (max <= 0) return string.Empty;
        if (value.Length <= max) return value;

        return value[..(max - 1)] + "…";
    }

    /// <summary>Предел одного текста в кадре: 20 000 знаков (событие SSE ≤ 64 КиБ).</summary>
    public const int MaxText = 20000;

    /// <summary>
    /// ПРЕДЕЛ ОДНОГО РАЗМЫШЛЕНИЯ — 4000 знаков (DEF-279, слово владельца 13.12).
    ///
    /// **Почему отдельная константа, а не <see cref="MaxText"/>, и почему 4000.** Размышление —
    /// тот же чувствительный текст модели, что и слово агента (маскируется тем же
    /// <see cref="Mask"/>), но рассказывать его целиком незачем: блок на телефоне ВСЕГДА свёрнут,
    /// по нему не ищут и не копируют, а длинное рассуждение — это плата памятью и разбором на
    /// каждом кадре. 4000 знаков держат запись далеко под потолком события 64 КиБ даже в худшем
    /// случае `\u0001` (шесть байт на знак) и оставляют человеку суть шага, а не поток сознания;
    /// обрезка честно помечается многоточием и счётом `Trimmed`.
    /// </summary>
    public const int MaxReasoning = 4000;

    private static string Replace(string value, string needle)
    {
        if (needle.Length < 2) return value;

        value = value.Replace(needle, Home, StringComparison.OrdinalIgnoreCase);

        var escaped = needle.Replace("\\", "\\\\", StringComparison.Ordinal);
        if (!string.Equals(escaped, needle, StringComparison.Ordinal))
            value = value.Replace(escaped, Home, StringComparison.OrdinalIgnoreCase);

        var slashed = needle.Replace('\\', '/');
        if (!string.Equals(slashed, needle, StringComparison.Ordinal))
            value = value.Replace(slashed, Home, StringComparison.OrdinalIgnoreCase);

        return value;
    }
}

/// <summary>
/// СПИСОК СЕССИЙ ДЛЯ ТЕЛЕФОНА (S1, контракт §2.1) — СБОРКА СВОИХ ОБЪЕКТОВ ПО БЕЛОМУ СПИСКУ.
///
/// **Почему не «переписать ответ движка».** Прежняя дверь (`/api/session/list`) переносила строки
/// движка СЫРЫМ текстом, и телефону уезжали `cwd` и `projections.workingDirectory` — то есть путь
/// владельца (поправка §0.4 контракта). Новые поля движка появлялись бы у телефона сами по себе.
/// Здесь наоборот: телефон видит РОВНО те поля, которые названы ниже, и новая строка движка
/// не появится у него по умолчанию.
///
/// **Что разрешено:** `sessionId`, `title`, `updatedAt`, `running`, `blank`, `question`,
/// `stats{turns,steps}`, `outline[последние 3]`, `inbox{nextTurn,nextStep}` — и ничего больше.
/// Подчинённые сессии отбрасываются (<see cref="PhoneSessions.Subordinate"/>), как и раньше.
/// ⚠️ `running` корневой строки = свой флаг ИЛИ работающая подчинённая (слово владельца 11.11.2026:
/// «Работает, пока работают подчинённые») — подчинённые строки при этом в ответ НЕ попадают.
/// </summary>
public static class PhoneList
{
    /// <summary>Сколько строк телефону за один раз (контракт §2.1): больше — только «показаны последние N».</summary>
    public const int MaxRows = 50;

    /// <summary>Предел ответа списка — 256 КиБ (контракт §2.1). Больше — урезаем, но НЕ отдаём 500.</summary>
    public const int MaxBytes = 256 * 1024;

    /// <summary>Предел названия сессии: 200 знаков (контракт §2.1).</summary>
    public const int MaxTitle = 200;

    /// <summary>Сколько последних записей очерка показывать (контракт §2.1).</summary>
    public const int OutlineRows = 3;

    /// <summary>Предел названия после урезания под размер ответа.</summary>
    public const int ShortTitle = 80;

    private static readonly JsonWriterOptions Writer = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// ЧТО ПОЛУЧИЛОСЬ. <see cref="Error"/> — движок отказал (код для журнала, не для телефона);
    /// <see cref="Shape"/> — ответ не той формы, какую мы мерили (тогда списка нет, а не «пусто»);
    /// <see cref="Hidden"/> — сколько подчинённых убрано; <see cref="Archived"/> — сколько архивных
    /// (слово владельца 11.11.2026); <see cref="Dropped"/> — сколько строк
    /// выброшено как не-объекты; <see cref="Trimmed"/> — сколько очерков урезано под размер.
    /// </summary>
    public sealed record Built(
        string Json,
        int Total,
        int Shown,
        int Hidden,
        int Archived,
        int Dropped,
        int Trimmed,
        string Error,
        string Shape)
    {
        /// <summary>Ответ не той формы: телефону говорится «список не прочитался», а не «пусто».</summary>
        public bool ShapeBroken => Shape.Length > 0;

        /// <summary>Список собран и его можно отдавать.</summary>
        public bool Ok => Error.Length == 0 && Shape.Length == 0;
    }

    /// <summary>
    /// ЧЕТЫРЕ ЧИСЛА ГРУППЫ — одни и те же у пространства и у «Без группы» (S6, ADR-4).
    ///
    /// **Считаются ПО СТРОКАМ, КОТОРЫЕ ТЕЛЕФОН ПОЛУЧИЛ И ПОКАЗЫВАЕТ** — так сказал владелец
    /// 16.11.2026: число не больше видимых строк. Это же число клиент получил бы сам, поэтому
    /// расхождения между сводкой и строками быть не может (§11 проекта — поправка к ADR-4).
    /// </summary>
    public sealed record GroupCounts(int Sessions, int Running, int Waiting, int Queued);

    /// <summary>Пространство в ответе: адрес, ЗАМАСКИРОВАННОЕ название, <c>createdAt</c> и четыре числа.</summary>
    public sealed record SpaceLine(string Id, string Title, long Since, GroupCounts Counts);

    /// <summary>Одна строка в том виде, в каком её собираем (свои поля, не движка).</summary>
    private sealed record Row(
        string SessionId,
        string Title,
        long UpdatedAt,
        bool Running,
        bool Blank,
        bool Question,
        string? Stats,
        IReadOnlyList<string> Outline,
        string? Inbox,
        string? WorkspaceId = null);
    /// <summary>
    /// СОБРАТЬ СПИСОК ИЗ ОТВЕТА <c>session/list</c>. <paramref name="hasQuestion"/> — «ждёт ли ответа
    /// эта сессия» (у калитки один висящий вопрос; вопрос подчинённого к корневой — дело S2).
    ///
    /// <paramref name="spaces"/> и <paramref name="membership"/> — S6: записи реестра и карта
    /// `sessionId → workspaceId`. Оба <c>null</c> — знания нет: ответ плоский, как до S6
    /// (<c>grouping:"unread"</c>), без групп и без <c>workspaceId</c> у строк.
    /// </summary>
    public static Built Build(
        string? body,
        Func<string, bool> hasQuestion,
        Func<string, bool>? archived = null,
        bool stale = false,
        int maxRows = MaxRows,
        int maxBytes = MaxBytes,
        IReadOnlyList<PhoneSpace>? spaces = null,
        IReadOnlyDictionary<string, string>? membership = null)
    {
        ArgumentNullException.ThrowIfNull(hasQuestion);

        if (maxRows <= 0) maxRows = MaxRows;
        if (maxBytes <= 0) maxBytes = MaxBytes;

        if (string.IsNullOrWhiteSpace(body)) return Broken("empty", "пустой ответ");

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(body!);
        }
        catch (JsonException)
        {
            return Broken("not-json", "ответ не JSON");
        }

        using (document)
        {
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object) return Broken("root", "корень не объект");

            if (!root.TryGetProperty(PhoneSessions.ResultField, out var result) || result.ValueKind != JsonValueKind.Object)
                return Broken("result", "нет result");

            // ОТКАЗ ДВИЖКА — это не «пустой список»: телефону говорится «не прочитался», а код
            // (gateway/…) уходит в журнал, но не в слова человеку.
            if (result.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
                return new Built(
                    string.Empty, 0, 0, 0, 0, 0, 0,
                    Text(error, "code") is { Length: > 0 } code ? code : "error", string.Empty);

            var total = 0;
            var hidden = 0;
            var archivedHidden = 0;
            var dropped = 0;
            var rows = new List<Row>();
            var trimmed = 0;

            // ПУСТОЙ СПИСОК ПРИХОДИТ БЕЗ КОНТЕЙНЕРА ВОВСЕ (замер, обе линии): `result = {ok}`.
            // Это законный пустой ответ, а не поломка.
            if (result.TryGetProperty(PhoneSessions.ValueField, out var value)
                && value.ValueKind == JsonValueKind.Object
                && value.TryGetProperty(PhoneSessions.ItemsField, out var items)
                && items.ValueKind == JsonValueKind.Array)
            {
                // ПЕРВЫЙ ПРОХОД — «КТО РАБОТАЕТ ИЗ ПОДЧИНЁННЫХ» (слово владельца 11.11.2026: «Мне
                // нравится работает пока работают подчиненные»). Движок сортирует строки по updatedAt,
                // и подчинённая может прийти ПОСЛЕ своего корня — поэтому родители собираются ДО сборки
                // строк, а не «когда встретили»: иначе ответ зависел бы от порядка строк движка.
                // Подчинённая без parentSessionId (только `origin: subagent`) — относить не к кому:
                // скрытой она остаётся, как и раньше, и на корень не влияет.
                var workingParents = new HashSet<string>(StringComparer.Ordinal);

                foreach (var session in items.EnumerateArray())
                {
                    if (session.ValueKind != JsonValueKind.Object) continue;
                    if (!PhoneSessions.Subordinate(session)) continue;
                    if (!Flag(session, "running")) continue;

                    var parent = Text(session, PhoneSessions.ParentField);

                    if (parent.Length > 0) workingParents.Add(parent);
                }

                foreach (var session in items.EnumerateArray())
                {
                    // НЕ-ОБЪЕКТ — это мусор в ответе, а не сессия: его место в счёте отброшенных,
                    // и спрашивать у него про родителя нельзя (это было бы исключение в потоке).
                    if (session.ValueKind != JsonValueKind.Object)
                    {
                        dropped++;
                        continue;
                    }

                    if (PhoneSessions.Subordinate(session))
                    {
                        hidden++;
                        continue;
                    }

                    // АРХИВНАЯ СЕССИЯ — СКРЫТА, НО СЧИТАНА ОТДЕЛЬНО (слово владельца 11.11.2026).
                    // Набор приходит из workspace/follow; `null` — набора нет, и тогда поведение
                    // не меняется ни на байт (R1 §3.2). Считается ПОСЛЕ подчинённых: одна
                    // строка не может быть скрыта дважды.
                    if (archived is not null && Text(session, "sessionId") is { Length: > 0 } archivedId
                        && archived(archivedId))
                    {
                        archivedHidden++;
                        continue;
                    }

                    var row = RowOf(session, hasQuestion, workingParents);

                    if (row is null)
                    {
                        dropped++;
                        continue;
                    }

                    // ПРОСТРАНСТВО СТРОКИ — ИЗ КАРТЫ, А НЕ ИЗ СТРОКИ ДВИЖКА: членство знает только
                    // реестр (`items[].sessionIds`), и карту строит калитка. Нет карты — нет и поля
                    // `workspaceId`: врать строке про группу нельзя.
                    if (membership is not null && membership.TryGetValue(row.SessionId, out var spaceId))
                        row = row with { WorkspaceId = spaceId };

                    total++;

                    if (rows.Count < maxRows) rows.Add(row);
                }
            }
            else if (result.TryGetProperty(PhoneSessions.ValueField, out var other) && other.ValueKind == JsonValueKind.Object)
            {
                return Broken("value", "нет items");
            }
            else
            {
                // «ПУСТО» — ЭТО РОВНО `result = {ok}` (замер: 62 знака у чистой установки).
                // Прочие ключи вместо списка («sessions», «rows», …) — ответ НЕ ТОЙ ФОРМЫ:
                // там могут быть строки движка с `cwd`, и отдать их телефону нельзя.
                foreach (var field in result.EnumerateObject())
                {
                    if (!string.Equals(field.Name, "ok", StringComparison.Ordinal))
                        return Broken("result", "незнакомое «" + field.Name + "»");
                }
            }

            // ЧЕТЫРЕ ЧИСЛА ГРУПП И САМ БЛОК ПРОСТРАНСТВ — ПО ТЕМ ЖЕ СТРОКАМ, ЧТО УЖЕ ОТОБРАНЫ
            // (владелец: «число не больше видимых строк»). Считаются ДО первого рендера, чтобы
            // блок вошёл в предел байтов ответа, а не приписался сверх него (F-10).
            var lines = GroupLines(spaces, rows, out var ungrouped);

            var json = Render(rows, total, stale, lines, ungrouped, out var bytes);
            // ПРЕДЕЛ ОТВЕТА: сперва снимаем очерки у САМЫХ СТАРЫХ строк (движок отсортировал
            // по updatedAt убыв., значит старые — в конце), потом у всех, и только потом режем
            // названия. 500 не отдаём: список — не повод остаться без списка.
            if (bytes > maxBytes)
            {
                for (var index = rows.Count - 1; index >= 0 && bytes > maxBytes; index--)
                {
                    if (rows[index].Outline.Count == 0) continue;

                    rows[index] = rows[index] with { Outline = Array.Empty<string>() };
                    trimmed++;
                    json = Render(rows, total, stale, lines, ungrouped, out bytes);
                }
            }
            if (bytes > maxBytes)
            {
                for (var index = 0; index < rows.Count && bytes > maxBytes; index++)
                {
                    if (rows[index].Title.Length <= ShortTitle) continue;

                    rows[index] = rows[index] with { Title = PhoneMasks.Cut(rows[index].Title, ShortTitle) };
                    trimmed++;
                    json = Render(rows, total, stale, lines, ungrouped, out bytes);
                }
            }

            return new Built(json, total, rows.Count, hidden, archivedHidden, dropped, trimmed, string.Empty, string.Empty);
        }
    }

    /// <summary>
    /// СТРОКА СПИСКА — СВОЯ, А НЕ ДВИЖКОВА. `null` — строка не объект или без адреса: её место
    /// в счёте отброшенных, а не в ответе (адрес телефона — обязательное поле).
    /// </summary>
    private static Row? RowOf(
        JsonElement session,
        Func<string, bool> hasQuestion,
        IReadOnlySet<string> workingParents)
    {
        if (session.ValueKind != JsonValueKind.Object) return null;

        var id = Text(session, "sessionId");

        if (id.Length == 0) return null;

        // НАЗВАНИЕ ЖИВЁТ В ПРОЕКЦИЯХ (`projections.values.title`), а не в самой строке: у движка
        // 0.2.1 поле `title` — проекция. Верхнее `title` оставлено запасным (обе линии).
        var title = PhoneMasks.Cut(PhoneMasks.Mask(Text(session, "title")), MaxTitle);
        var updated = session.TryGetProperty("updatedAt", out var stamp) && stamp.ValueKind == JsonValueKind.Number
            ? stamp.GetInt64()
            : 0L;

        // КОРЕНЬ РАБОТАЕТ, ЕСЛИ РАБОТАЕТ ОН САМ ИЛИ ЕГО ПОДЧИНЁННЫЙ (слово владельца 11.11.2026).
        // Подчинённые строки в ответ не входят, но их работа — это работа корня для человека: иначе
        // команда, ждущая своих субагентов, показывалась бы зелёной галочкой «Закончила».
        var running = Flag(session, "running") || workingParents.Contains(id);
        var blank = Flag(session, "blank");

        // ПРОЕКЦИИ — ТОЛЬКО ЧЕТЫРЕ, и каждая собирается заново (см. §1.6 контракта):
        // `title` уже взят, `sessionStats` — два числа, `turnOutline` — последние три,
        // `inbox` — ДЛИНЫ очередей (содержимое не отдаётся: в нём бывают вложения).
        string? stats = null;
        var outline = new List<string>();
        string? inbox = null;

        if (session.TryGetProperty("projections", out var projections)
            && projections.ValueKind == JsonValueKind.Object
            && projections.TryGetProperty("values", out var values)
            && values.ValueKind == JsonValueKind.Object)
        {
            if (title.Length == 0) title = PhoneMasks.Cut(PhoneMasks.Mask(Text(values, "title")), MaxTitle);

            stats = Stats(values);
            inbox = Inbox(values);

            if (values.TryGetProperty("turnOutline", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                var from = Math.Max(0, list.GetArrayLength() - OutlineRows);

                for (var index = from; index < list.GetArrayLength(); index++)
                {
                    var item = list[index];

                    if (item.ValueKind != JsonValueKind.Object) continue;

                    outline.Add(OutlineJson(item));
                }
            }
        }

        return new Row(id, title, updated, running, blank, hasQuestion(id), stats, outline, inbox);
    }

    private static string? Stats(JsonElement values)
    {
        if (!values.TryGetProperty("sessionStats", out var stats) || stats.ValueKind != JsonValueKind.Object) return null;

        var turns = Number(stats, "turns");
        var steps = Number(stats, "steps");

        if (turns < 0 && steps < 0) return null;

        return "{\"turns\":" + Math.Max(0, turns) + ",\"steps\":" + Math.Max(0, steps) + "}";
    }

    private static string? Inbox(JsonElement values)
    {
        if (!values.TryGetProperty("inbox", out var inbox) || inbox.ValueKind != JsonValueKind.Object) return null;

        return "{\"nextTurn\":" + Length(inbox, "next-turn") + ",\"nextStep\":" + Length(inbox, "next-step") + "}";
    }

    private static int Length(JsonElement inbox, string name) =>
        inbox.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0;

    private static string OutlineJson(JsonElement item)
    {
        var builder = new StringBuilder("{\"turn\":");

        builder.Append(Number(item, "turn")).Append(",\"seq\":").Append(Number(item, "seq"));
        builder.Append(",\"prompt\":").Append(Quote(PhoneMasks.Mask(Text(item, "prompt"))));
        builder.Append(",\"response\":").Append(Quote(PhoneMasks.Mask(Text(item, "response"))));
        builder.Append('}');

        return builder.ToString();
    }

    /// <summary>
    /// ЧЕТЫРЕ ЧИСЛА НА КАЖДОЕ ПРОСТРАНСТВО И НА «БЕЗ ГРУППЫ» — ОДНИМ ПРОХОДОМ ПО ОТОБРАННЫМ СТРОКАМ.
    ///
    /// <paramref name="spaces"/> <c>null</c> — знания нет: возвращаются <c>null</c>, и ответ
    /// остаётся плоским (<c>grouping:"unread"</c>). Строка с НЕИЗВЕСТНЫМ адресом идёт в «Без группы»:
    /// иначе она бы ПРОПАЛА с экрана (реестр без записи — не повод терять строку).
    /// </summary>
    private static IReadOnlyList<SpaceLine>? GroupLines(
        IReadOnlyList<PhoneSpace>? spaces,
        IReadOnlyList<Row> rows,
        out GroupCounts ungrouped)
    {
        ungrouped = new GroupCounts(0, 0, 0, 0);

        if (spaces is null) return null;

        var seats = new Dictionary<string, int>(StringComparer.Ordinal);
        var running = new Dictionary<string, int>(StringComparer.Ordinal);
        var waiting = new Dictionary<string, int>(StringComparer.Ordinal);
        var queued = new Dictionary<string, int>(StringComparer.Ordinal);

        var known = new HashSet<string>(spaces.Select(space => space.Id), StringComparer.Ordinal);
        var loose = new int[4];

        foreach (var row in rows)
        {
            // СТРОКА, КОТОРУЮ ТЕЛЕФОН НЕ ПОКАЗЫВАЕТ, В ЧИСЛА НЕ ИДЁТ (S6d; дефект владельца
            // 18.11.2026 на сборке `accept-s6-9726646`: «Сессий: 2», группа и ПУСТАЯ «Без группы»
            // под ней). `blank` без вопроса клиент скрывает (`list.ts` `visibleItems`); пока такие
            // строки считались, `ungrouped.sessions` было 1 при нуле видимых строк — и клиент
            // рисовал группу по числу от калитки (`groupRows`: `looseCounts.sessions > 0`).
            // СТРОКУ ИЗ `items` НЕ УБИРАЕМ: прячет её клиент, одно правило на двоих, а не два.
            if (row.Blank && !row.Question) continue;

            var id = row.WorkspaceId is not null && known.Contains(row.WorkspaceId) ? row.WorkspaceId : string.Empty;
            var next = row.Inbox is null ? 0 : NextTurn(row.Inbox);

            if (id.Length == 0)
            {
                loose[0]++;
                if (row.Running) loose[1]++;
                if (row.Question) loose[2]++;
                loose[3] += next;
                continue;
            }

            seats[id] = seats.GetValueOrDefault(id) + 1;
            if (row.Running) running[id] = running.GetValueOrDefault(id) + 1;
            if (row.Question) waiting[id] = waiting.GetValueOrDefault(id) + 1;
            queued[id] = queued.GetValueOrDefault(id) + next;
        }

        ungrouped = new GroupCounts(loose[0], loose[1], loose[2], loose[3]);

        return spaces
            .Select(space => new SpaceLine(
                space.Id,
                PhoneMasks.Cut(PhoneMasks.Mask(space.Title), PhoneRename.MaxWorkspaceTitle),
                space.Since,
                new GroupCounts(
                    seats.GetValueOrDefault(space.Id),
                    running.GetValueOrDefault(space.Id),
                    waiting.GetValueOrDefault(space.Id),
                    queued.GetValueOrDefault(space.Id))))
            .ToList();
    }

    /// <summary>Сколько пунктов очереди у строки (`nextTurn` — то, что показывает бейдж телефона).</summary>
    private static int NextTurn(string inbox)
    {
        try
        {
            using var document = JsonDocument.Parse(inbox);

            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("nextTurn", out var value)
                && value.ValueKind == JsonValueKind.Number
                && value.TryGetInt32(out var number)
                    ? Math.Max(0, number)
                    : 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    /// <summary>СОБРАТЬ ОТВЕТ ЦЕЛИКОМ: <c>{"ok":true,"total":N,"shown":M,[grouping,workspaces,ungrouped,]items:[…]}</c>.</summary>
    private static string Render(
        IReadOnlyList<Row> rows,
        int total,
        bool stale,
        IReadOnlyList<SpaceLine>? lines,
        GroupCounts ungrouped,
        out int bytes)
    {
        using var stream = new MemoryStream();

        using (var writer = new Utf8JsonWriter(stream, Writer))
        {
            writer.WriteStartObject();
            writer.WriteBoolean("ok", true);
            writer.WriteNumber("total", total);
            writer.WriteNumber("shown", rows.Count);

            // «СПИСОК МОГ ИЗМЕНИТЬСЯ» — ОДИН БИТ (S4a, R1 §5.2): поставлен кадром
            // api-session/status из уже открытого $events и снят при выдаче. Ни адреса сессии,
            // ни «идёт ли ход» здесь нет — только «перечитай».
            if (stale) writer.WriteBoolean("stale", true);

            // S6: ЗНАНИЕ О ПРОСТРАНСТВАХ — ДВА СОСТОЯНИЯ, А НЕ ДВА ВИДА ОШИБКИ.
            // `unread` = плоский список, как до S6: клиент рисует его без заголовков и НЕ выдумывает
            // «всё без группы» (K4). Блок пространств входит в тот же предел байтов, что и строки (F-10).
            if (lines is null)
            {
                writer.WriteString("grouping", "unread");
            }
            else
            {
                writer.WriteString("grouping", "ok");
                writer.WriteStartArray("workspaces");

                foreach (var line in lines)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", line.Id);
                    writer.WriteString("title", line.Title);
                    writer.WriteNumber("since", line.Since);
                    WriteCounts(writer, line.Counts);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();

                writer.WriteStartObject("ungrouped");
                WriteCounts(writer, ungrouped);
                writer.WriteEndObject();
            }

            writer.WriteStartArray("items");

            foreach (var row in rows)
            {
                writer.WriteStartObject();
                writer.WriteString("sessionId", row.SessionId);
                writer.WriteString("title", row.Title);
                writer.WriteNumber("updatedAt", row.UpdatedAt);
                writer.WriteBoolean("running", row.Running);
                writer.WriteBoolean("blank", row.Blank);
                writer.WriteBoolean("question", row.Question);

                // ПРОСТРАНСТВО СТРОКИ — ОДНО ПОЛЕ, А НЕ СПИСКИ ЧЛЕНСТВА (ADR-2): клиенту нужно
                // знать, под каким заголовком рисовать строку, а не кто в какой группе состоит.
                if (row.WorkspaceId is not null) writer.WriteString("workspaceId", row.WorkspaceId);
                // ⚠️ СЫРОЕ ЗНАЧЕНИЕ — ВСЁ РАВНО ЗНАЧЕНИЕ: имя свойства пишется ДО него, иначе
                // `Utf8JsonWriter` падает «cannot write a value within an object without a property name»
                // (найдено проверкой белого списка: у строки с `sessionStats` и `inbox` ответ рвался).
                if (row.Stats is not null)
                {
                    writer.WritePropertyName("stats");
                    writer.WriteRawValue(row.Stats, skipInputValidation: true);
                }

                if (row.Inbox is not null)
                {
                    writer.WritePropertyName("inbox");
                    writer.WriteRawValue(row.Inbox, skipInputValidation: true);
                }

                if (row.Outline.Count > 0)
                {
                    writer.WriteStartArray("outline");

                    foreach (var item in row.Outline) writer.WriteRawValue(item, skipInputValidation: true);

                    writer.WriteEndArray();
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        var json = Encoding.UTF8.GetString(stream.ToArray());
        bytes = (int)stream.Length;

        return json;
    }

    /// <summary>Четыре числа группы в JSON — ОДНИМ местом: у пространства и у «Без группы» они одинаковы.</summary>
    private static void WriteCounts(Utf8JsonWriter writer, GroupCounts counts)
    {
        writer.WriteNumber("sessions", counts.Sessions);
        writer.WriteNumber("running", counts.Running);
        writer.WriteNumber("waiting", counts.Waiting);
        writer.WriteNumber("queued", counts.Queued);
    }

    private static Built Broken(string shape, string reason) =>
        new(string.Empty, 0, 0, 0, 0, 0, 0, string.Empty, shape + "(" + reason + ")");

    private static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static int Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out var number)
            ? number
            : -1;

    private static bool Flag(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.True;

    private static string Quote(string? text) => JsonSerializer.Serialize(text ?? string.Empty, Readable);

    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}

/// <summary>Что кадр живого потока значит для телефона (S1, контракт §2.2).</summary>
public enum PhoneLiveKind
{
    /// <summary>Кадр не из белого списка: телефону не отправляется, счёт — в журнал.</summary>
    Ignored,

    /// <summary>Открывающее окно: заголовок, курсор, нормализованные записи, черновик ответа.</summary>
    Snapshot,

    /// <summary>Одна журнальная запись в нормализованном виде.</summary>
    Record,

    /// <summary>Процессный кадр недописанного ответа (текст по мере поступления).</summary>
    Assistant,

    /// <summary>Поток движка сломался или закрылся: телефону — событие <c>error</c>.</summary>
    Failed,

    /// <summary>Движок закончил поток штатно: телефону — событие <c>error</c> и переподключение.</summary>
    Ended,
}

/// <summary>
/// ОДИН КАДР ЖИВОГО ПОТОКА, УЖЕ ГОТОВЫЙ ТЕЛЕФОНУ: имя события SSE и его <c>data</c> одной строкой
/// JSON. Разбор — ЧИСТАЯ функция (<see cref="PhoneLiveFrames.Translate"/>), поэтому проверяется
/// подставными кадрами, а не живым движком — ровно как разбор <c>$events</c>.
/// </summary>
public sealed record PhoneLiveFrame(
    PhoneLiveKind Kind,
    string Name,
    string Json,
    int Dropped = 0,
    string Detail = "",
    int Trimmed = 0);

/// <summary>
/// ПЕРЕВОД КАДРОВ <c>session/follow</c> В КАДРЫ ТЕЛЕФОНА (S1, контракт §2.2).
///
/// **Форма кадра — замер по исходникам 0.2.1-rc.2:** поток отдаёт
/// <c>{type:'item',streamId,value:{type:'snapshot'|'event'|'assistant-stream'}}</c>, а внутри
/// <c>value.event</c> лежит <c>{type,seq,time,data}</c> — журнальный факт движка.
/// <c>data</c> — ровно значение из карты событий: у <c>user/message</c> это само сообщение
/// (<c>data.source.kind</c>), у <c>assistant/message</c> — обёртка с <c>message</c>.
///
/// **Чего здесь НЕТ и не появится:** `cwd`, `workingDirectory`, `parentSession`, `origin`,
/// `isSeeded`, `delegationDepth`, `agentPreset` из заголовка; `system/message`,
/// `developer/message`, `request/header`, `request/context`, `compaction/*`, `assistant/attempt`,
/// `step/*` — из журнала; `arguments` и `message/meta` — из инструментов; `replayState`, `usage`,
/// `tool-call-delta` и `reasoning` — из ПРОЦЕССНЫХ кадров (`assistant-stream`). Всё это
/// отбрасывается и считается (<see cref="PhoneLiveFrame.Dropped"/>), а не «проходит, потому
/// что мы забыли».
///
/// ⚠️ **DEF-279:** размышление шага при этом НЕ потеряно. Оно было не нужно только из
/// процессного потока (недописанный ответ); готовое сообщение шага — `assistant/message` — несёт
/// блок `reasoning` в том же `message.content`, и оттуда оно уезжает ОТДЕЛЬНОЙ записью
/// `reasoning` того же потока (см. <see cref="RecordJsons"/>). Ни новой двери, ни метода нет.
/// </summary>
public static class PhoneLiveFrames
{
    /// <summary>Довод `maxMessages` окна — как у веб-клиента движка (HISTORY_PAGE_OPTIONS: 500).</summary>
    public const int MaxMessages = 500;

    /// <summary>Довод `turnWindow.minMessages` — как у веб-клиента движка (PAGE_MESSAGES: 50).</summary>
    public const int TurnWindowMessages = 50;

    /// <summary>Довод `turnWindow.minTurns` — как у веб-клиента движка (HISTORY_PAGE_OPTIONS: 2).</summary>
    public const int TurnWindowTurns = 2;

    /// <summary>Предел ОДНОГО события SSE — 64 КиБ (контракт §2.2, §5.2).</summary>
    public const int MaxEventBytes = 64 * 1024;

    /// <summary>
    /// ГОДИТСЯ ЛИ АДРЕС СЕССИИ. Формат назван контрактом: 1…128 знаков из
    /// <c>[A-Za-z0-9._:-]</c>. Проверка нужна ДО движка: адрес идёт в доводы вызова.
    /// </summary>
    public static bool ValidSession(string? sessionId)
    {
        var value = (sessionId ?? string.Empty).Trim();

        if (value.Length is 0 or > 128) return false;

        foreach (var symbol in value)
        {
            var ok = symbol is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '_' or ':' or '-';

            if (!ok) return false;
        }

        return true;
    }

    /// <summary>
    /// ПЕРЕВЕСТИ КАДР ДВИЖКА. Непонятное — <see cref="PhoneLiveKind.Ignored"/>: поток чужой работы
    /// не имеет права ронять ни калитку, ни телефон.
    /// </summary>
    public static PhoneLiveFrame Translate(string? text)
    {
        var frames = TranslateAll(text);

        return frames.Count == 0
            ? new PhoneLiveFrame(PhoneLiveKind.Ignored, string.Empty, string.Empty)
            : frames[0];
    }

    /// <summary>
    /// ВСЕ КАДРЫ ОДНОГО КАДРА ДВИЖКА (DEF-279). Обычно кадр один; их ДВА, когда
    /// <c>assistant/message</c> несёт и слово агента, и размышление шага: телефону едут две записи
    /// ТОГО ЖЕ потока — <c>assistant</c> (готовый текст, он же отчёт хода) и <c>reasoning</c>
    /// (свёрнутый блок). Ни новой двери, ни нового метода у калитки от этого не заводится: тот же
    /// `session/follow`, та же форма <c>event</c>, тот же белый список.
    ///
    /// <see cref="Translate"/> остаётся для тех, кому нужен один кадр (самопроверка): он отдаёт
    /// ПЕРВЫЙ — то есть слово агента; размышление не теряется, потому что отдельный кадр этой же
    /// пары получают все, кто читает поток (калитка), и кто разбирает снимок (окно и догон).
    /// </summary>
    public static IReadOnlyList<PhoneLiveFrame> TranslateAll(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<PhoneLiveFrame>();

        JsonElement root;

        try
        {
            using var document = JsonDocument.Parse(text!);

            if (document.RootElement.ValueKind != JsonValueKind.Object) return One(Ignored("не объект"));

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return One(Ignored("не разобран"));
        }

        var type = Text(root, "type");

        if (string.Equals(type, "error", StringComparison.Ordinal))
            return One(new PhoneLiveFrame(PhoneLiveKind.Failed, string.Empty, string.Empty, Detail: ErrorCode(root)));

        if (string.Equals(type, "end", StringComparison.Ordinal))
            return One(new PhoneLiveFrame(PhoneLiveKind.Ended, string.Empty, string.Empty));

        // РАЗВЁРНУТЫЙ КАДР (без обёртки `item`) принимается тоже: дверь потока может отдать
        // и сам `value` — форма транспорта не должна решать, показывать ли человеку ленту.
        if (string.Equals(type, "item", StringComparison.Ordinal))
        {
            if (!root.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object)
                return One(Ignored("кадр без value"));

            root = value;
            type = Text(root, "type");
        }

        // ПОТОЛОК ОДНОГО СОБЫТИЯ — НА КАЖДОМ КАДРЕ (DEF-071). Обрезка делается там, где текст
        // попадает в JSON (<see cref="TextJson"/>), а это — последняя дверь.
        IReadOnlyList<PhoneLiveFrame> frames = type switch
        {
            "snapshot" => One(Snapshot(root)),
            "event" => Event(root),
            "assistant-stream" => One(Assistant(root)),
            _ => One(Ignored(type.Length > 0 ? type : "без вида")),
        };

        var fitted = new List<PhoneLiveFrame>(frames.Count);

        foreach (var frame in frames) fitted.Add(Fit(frame));

        return fitted;
    }

    /// <summary>Один кадр — в той же форме, что и пачка: вызывающему нечего различать.</summary>
    private static IReadOnlyList<PhoneLiveFrame> One(PhoneLiveFrame frame) => new[] { frame };

    /// <summary>
    /// ПОТОЛОК ОДНОГО СОБЫТИЯ — 64 КиБ, И ЭТО НЕ ПОЖЕЛАНИЕ (DEF-071).
    ///
    /// Снимок режется по записям, текстовые кадры — по тексту. Здесь последняя дверь: кадр больше
    /// потолка НЕ ОТПРАВЛЯЕТСЯ ВОВСЕ. Пропустить его значило бы пообещать потолок, которого нет:
    /// телефон, прочитавший двести килобайт в одном событии, платит за это памятью и разбором,
    /// а `EventSource` такого не прощает.
    /// </summary>
    private static PhoneLiveFrame Fit(PhoneLiveFrame frame)
    {
        if (frame.Json.Length == 0) return frame;

        if (Encoding.UTF8.GetByteCount(frame.Json) <= MaxEventBytes) return frame;

        return new PhoneLiveFrame(PhoneLiveKind.Ignored, string.Empty, string.Empty, 1, "сверх потолка");
    }

    /// <summary>Сколько байт события оставлено под поля вокруг текста: обёртка, seq, время, имя.</summary>
    private const int EventRoom = MaxEventBytes - 1024;

    /// <summary>
    /// ТЕКСТ В JSON С ПОТОЛКОМ ПО БАЙТАМ (DEF-071).
    ///
    /// **Почему по байтам, а не по знакам.** Потолок события — 64 КиБ, а знак бывает дороже
    /// одного байта: управляющий знак `\u0001` занимает в JSON ШЕСТЬ байт. Замер случая из
    /// дефекта: 20 000 управляющих знаков дают кадр около 120 КБ — то есть проверка «по знакам»
    /// прошла бы, а поток уехал бы за потолок. Поэтому здесь режется ТЕКСТ, пока его JSON
    /// не влезет в отведённую комнату; многоточие говорит человеку, что текст не весь.
    /// </summary>
    private static string TextJson(string? text, out bool trimmed, int room = EventRoom)
    {
        var value = text ?? string.Empty;
        var json = Quote(value);

        trimmed = false;

        if (Encoding.UTF8.GetByteCount(json) <= room) return json;

        var low = 0;
        var high = value.Length;

        while (low < high)
        {
            var middle = (low + high + 1) / 2;

            if (Encoding.UTF8.GetByteCount(Quote(value[..middle] + "…")) <= room) low = middle;
            else high = middle - 1;
        }

        trimmed = true;

        return Quote(value[..low] + "…");
    }

    /// <summary>ОТКРЫВАЮЩЕЕ ОКНО: что видно сразу и с какого места лента (курсор — для догона).</summary>
    private static PhoneLiveFrame Snapshot(JsonElement root)
    {
        var header = root.TryGetProperty("header", out var value) && value.ValueKind == JsonValueKind.Object ? value : default;
        var cursor = root.TryGetProperty("cursor", out var cursorValue) && cursorValue.ValueKind == JsonValueKind.Number
            ? cursorValue.GetInt64()
            : 0L;
        var hasMore = root.TryGetProperty("hasMore", out var more) && more.ValueKind == JsonValueKind.True;

        var title = string.Empty;

        if (root.TryGetProperty("projections", out var projections)
            && projections.ValueKind == JsonValueKind.Object
            && projections.TryGetProperty("values", out var values)
            && values.ValueKind == JsonValueKind.Object)
            title = Text(values, "title");

        var records = new List<string>();
        var dropped = 0;
        var trimmedTexts = 0;

        if (root.TryGetProperty("records", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var record in list.EnumerateArray())
            {
                // В СНИМКЕ записи лежат В ОБЁРТКЕ (`{type:'event',event:{…}}`) — так их отдаёт движок
                // (замер §1.2). Без разворачивания снимок пришёл бы пустым:
                // `type` у обёртки — "event", а не вид журнала.
                var wire = record;

                if (record.ValueKind == JsonValueKind.Object
                    && record.TryGetProperty("event", out var inner)
                    && inner.ValueKind == JsonValueKind.Object)
                    wire = inner;

                var normalized = RecordJsons(wire, out var trimmedText);

                if (normalized.Count == 0)
                {
                    dropped++;

                    continue;
                }

                // ОБРЕЗКА ТЕКСТА ВНУТРИ ЗАПИСИ — тоже счёт (DEF-071): обрезка молча — тихая потеря.
                if (trimmedText) trimmedTexts++;

                // DEF-279: одно событие журнала может дать ДВЕ записи (слово агента + размышление).
                // В окне они обе — иначе свёрнутый блок пропадал бы после каждого переподключения.
                foreach (var json in normalized) records.Add(json);
            }
        }

        var draft = Draft(root);

        // ПРЕДЕЛ ОДНОГО СОБЫТИЯ — 64 КиБ (контракт §2.2). Снимок несёт окно целиком и может
        // оказаться больше — но режется он ПО ГРАНИЦАМ ХОДОВ (DEF-332), а не поштучно:
        // старый ход уходит ЦЕЛИКОМ, шапка текущего хода остаётся, текст на живом экране не режем.
        var heads = TurnHeads(records);

        string snapshotJson;

        while (true)
        {
            snapshotJson = RenderSnapshot(records, header, title, cursor, hasMore, draft);

            if (Encoding.UTF8.GetByteCount(snapshotJson) <= MaxEventBytes || records.Count == 0) break;

            if (heads.Count > 1)
            {
                // СТАРЫЙ ХОД — ЦЕЛИКОМ: граница следующего хода и есть длина первого отрезка.
                var count = heads[1];

                records.RemoveRange(0, count);
                dropped += count;

                heads.RemoveAt(0);

                for (var index = 0; index < heads.Count; index++) heads[index] -= count;

                continue;
            }

            // ОДИН ТЕКУЩИЙ ХОД БОЛЬШЕ ПОТОЛКА (DEF-332): снимаем самые старые записи ЕГО,
            // но шапку (`records[0]`) не трогаем никогда — без неё телефон теряет группировку.
            if (records.Count <= 1) break;

            records.RemoveAt(1);
            dropped++;
        }

        return new PhoneLiveFrame(PhoneLiveKind.Snapshot, "snapshot", snapshotJson, dropped, Trimmed: trimmedTexts);
    }

    /// <summary>
    /// DEF-332: ГРАНИЦА ХОДА В ОКНЕ СНИМКА.
    ///
    /// Записи идут в порядке `seq`; ход открывает запись <c>turn</c>. Если первая запись окна — НЕ
    /// `turn` (окно движка или прежняя обрезка начали с середины хода), перед ней встаёт
    /// СИНТЕЗИРОВАННАЯ шапка <c>{"type":"turn","seq":…,"time":…,"turn":…,"partial":true}</c>:
    /// номер берётся из <c>turn-end</c> этого отрезка или из следующей настоящей шапки, seq/time —
    /// у первой записи. <c>partial:true</c> — пометка «начало не загружено»: группировка телефона
    /// живёт внутри `turn`, и без неё размышления и вызовы текущего хода снова стали бы сырыми
    /// чипами. Это пометка о загруженном, а не выдуманное содержимое.
    ///
    /// Возвращает индексы шапок ходов в уже поправленном списке; первый — всегда 0.
    /// </summary>
    private static List<int> TurnHeads(List<string> records)
    {
        var heads = new List<int>();

        for (var index = 0; index < records.Count; index++)
        {
            if (string.Equals(RecordType(records[index]), "turn", StringComparison.Ordinal)) heads.Add(index);
        }

        if (records.Count == 0 || (heads.Count > 0 && heads[0] == 0)) return heads;

        var end = heads.Count > 0 ? heads[0] : records.Count;
        var turn = 0;
        var known = false;

        // НОМЕР ХОДА — из его конца (turn-end), если конец в окне.
        for (var index = 0; index < end && !known; index++)
        {
            if (!string.Equals(RecordType(records[index]), "turn-end", StringComparison.Ordinal)) continue;

            turn = (int)(RecordNumber(records[index], "turn") ?? 0);
            known = true;
        }

        // ИЛИ из соседней настоящей шапки: отрезок перед ходом N — это ход N−1.
        if (!known && heads.Count > 0)
        {
            turn = (int)(RecordNumber(records[heads[0]], "turn") ?? 1) - 1;
            known = true;
        }

        var seq = (int)(RecordNumber(records[0], "seq") ?? 0);
        var time = RecordNumber(records[0], "time") ?? 0;

        records.Insert(0, "{\"type\":\"turn\",\"seq\":" + seq.ToString(CultureInfo.InvariantCulture)
            + ",\"time\":" + time.ToString(CultureInfo.InvariantCulture)
            + ",\"turn\":" + turn.ToString(CultureInfo.InvariantCulture) + ",\"partial\":true}");

        heads.Insert(0, 0);

        for (var index = 1; index < heads.Count; index++) heads[index]++;

        return heads;
    }

    /// <summary>Вид нормализованной записи снимка (`turn`, `tool-call`, …); мусор — пустая строка.</summary>
    private static string RecordType(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);

            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("type", out var type)
                && type.ValueKind == JsonValueKind.String
                    ? type.GetString() ?? string.Empty
                    : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    /// <summary>Числовое поле нормализованной записи (`seq`, `time`, `turn`); нет — null.</summary>
    private static long? RecordNumber(string json, string name)
    {
        try
        {
            using var document = JsonDocument.Parse(json);

            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(name, out var value)
                && value.ValueKind == JsonValueKind.Number
                && value.TryGetInt64(out var number))
                return number;
        }
        catch (JsonException)
        {
        }

        return null;
    }

    /// <summary>СОБРАТЬ СНИМОК ОДНОЙ СТРОКОЙ JSON: записи уже нормализованы и идут сырым текстом.</summary>
    private static string RenderSnapshot(
        IReadOnlyList<string> records,
        JsonElement header,
        string title,
        long cursor,
        bool hasMore,
        string? draft)
    {
        using var stream = new MemoryStream();

        using (var writer = new Utf8JsonWriter(stream, Writer))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("header");
            writer.WriteString("id", Text(header, "id"));
            writer.WriteNumber("createdAt", Number(header, "createdAt"));
            // НАЗВАНИЕ — НАШЕ: в движковом `header` его нет, оно лежит в проекциях.
            writer.WriteString("title", PhoneMasks.Cut(PhoneMasks.Mask(title), PhoneList.MaxTitle));
            writer.WriteEndObject();
            writer.WriteNumber("cursor", cursor);
            writer.WriteBoolean("hasMore", hasMore);

            writer.WriteStartArray("records");

            foreach (var record in records) writer.WriteRawValue(record, skipInputValidation: true);

            writer.WriteEndArray();

            if (draft is null)
            {
                writer.WriteNull("assistantDraft");
            }
            else
            {
                writer.WritePropertyName("assistantDraft");
                writer.WriteRawValue(draft, skipInputValidation: true);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>ОДНА ЖУРНАЛЬНАЯ ЗАПИСЬ: телефону — нормализованный вид, а не событие движка.</summary>
    private static IReadOnlyList<PhoneLiveFrame> Event(JsonElement root)
    {
        if (!root.TryGetProperty("event", out var wire) || wire.ValueKind != JsonValueKind.Object)
            return One(Ignored("event без события"));

        var normalized = RecordJsons(wire, out var trimmed);

        if (normalized.Count == 0)
            return One(new PhoneLiveFrame(PhoneLiveKind.Ignored, string.Empty, string.Empty, 1, Text(wire, "type")));

        // DEF-279: и слово агента, и размышление — ОТДЕЛЬНЫЕ кадры `event` того же потока.
        // Счёт обрезки ставим один раз (на первый), чтобы не удвоить его в журнале.
        var frames = new List<PhoneLiveFrame>(normalized.Count);

        for (var index = 0; index < normalized.Count; index++)
        {
            frames.Add(new PhoneLiveFrame(
                PhoneLiveKind.Record, "event", "{\"record\":" + normalized[index] + "}",
                Trimmed: trimmed && index == 0 ? 1 : 0));
        }

        return frames;
    }

    /// <summary>
    /// ОДНА ЖУРНАЛЬНАЯ ЗАПИСЬ — ИЛИ ДВЕ — В ВИДЕ ТЕЛЕФОНА (DEF-279).
    ///
    /// Виды ровно эти (контракт §2.2): ход, слово человека (только `source.kind = user`),
    /// слово агента (только текстовые блоки), размышление шага (только блоки `reasoning`),
    /// вызов инструмента (без доводов), исход инструмента (без текста и `meta`), конец хода
    /// (с причиной — её <c>kind</c>). Пусто — вид не из белого списка или в нём нечего показать.
    /// </summary>
    private static IReadOnlyList<string> RecordJsons(JsonElement wire, out bool trimmed)
    {
        trimmed = false;

        if (wire.ValueKind != JsonValueKind.Object) return Array.Empty<string>();

        var type = Text(wire, "type");
        var seq = Number(wire, "seq");
        // ВРЕМЯ — ЭПОХА МС, А НЕ INT (находка t6): прежний `Number` читал `TryGetInt32`, и настоящее
        // время (`1794678691416`) не влезало — запись уезжала с `time:-1`, то есть с ЛОЖЬЮ о времени.
        var time = Millis(wire, "time");

        if (!wire.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            return Array.Empty<string>();

        switch (type)
        {
            case "turn/start":
                return new[] { "{\"type\":\"turn\",\"seq\":" + seq + ",\"time\":" + time + ",\"turn\":" + Number(data, "turn") + "}" };

            case "user/message":
            {
                // ТОЛЬКО СЛОВО ЧЕЛОВЕКА: `source.kind = user`. Синтетические user-сообщения
                // (инструкции, цели, cron) — служебный текст движка, телефону не показываются.
                if (!data.TryGetProperty("source", out var source)
                    || source.ValueKind != JsonValueKind.Object
                    || !string.Equals(Text(source, "kind"), "user", StringComparison.Ordinal))
                    return Array.Empty<string>();

                // ПОТОЛОК ПО БАЙТАМ (DEF-071): длинный текст режется ЗДЕСЬ, до сборки кадра, —
                // иначе 20 000 управляющих знаков дали бы событие вдвое больше потолка.
                // ВЛОЖЕНИЯ — МАССИВОМ id (по одному на фото, замер t2 §5): без них в ленте нечего
                // показать, кроме подписи. Годным считается только id в форме двери вложения.
                var photos = AttachmentIds(data);

                return new[]
                {
                    "{\"type\":\"user\",\"seq\":" + seq + ",\"time\":" + time + ",\"text\":"
                    + TextJson(PhoneMasks.Cut(PhoneMasks.Mask(Content(data)), PhoneMasks.MaxText), out trimmed)
                    + ",\"attachments\":[" + string.Join(",", photos.Select(Quote)) + "]}",
                };
            }

            case "assistant/message":
            {
                if (!data.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object)
                    return Array.Empty<string>();

                // DEF-093: ШАГ БЕЗ ТЕКСТА — НЕ СЛОВО АГЕНТА. Пустая строка — это не слово,
                // а его отсутствие: такому место в счёте отброшенного, а не в ленте.
                var words = PhoneMasks.Cut(PhoneMasks.Mask(Content(message)), PhoneMasks.MaxText);

                // DEF-279: РАЗМЫШЛЕНИЕ — ОТДЕЛЬНАЯ ЗАПИСЬ ТОГО ЖЕ ПОТОКА, а не часть слова агента.
                // Чувствительность у него та же, что у слова агента: маскируем тем же Mask и режем
                // названной константой MaxReasoning; новых полей (доводов, путей, meta) не берём.
                var thinking = PhoneMasks.Cut(
                    PhoneMasks.Mask(ReasoningText(message)), PhoneMasks.MaxReasoning);

                var records = new List<string>(2);

                if (words.Trim().Length > 0)
                {
                    records.Add("{\"type\":\"assistant\",\"seq\":" + seq + ",\"time\":" + time + ",\"text\":"
                        + TextJson(words, out var cutWords) + "}");

                    trimmed |= cutWords;
                }

                if (thinking.Trim().Length > 0)
                {
                    records.Add("{\"type\":\"reasoning\",\"seq\":" + seq + ",\"time\":" + time + ",\"text\":"
                        + TextJson(thinking, out var cutThinking) + "}");

                    trimmed |= cutThinking;
                }

                return records;
            }
            case "tool/call":
                return new[]
                {
                    "{\"type\":\"tool-call\",\"seq\":" + seq + ",\"time\":" + time
                    + ",\"name\":" + Quote(PhoneMasks.Cut(PhoneMasks.Mask(Text(data, "name")), 200))
                    + ",\"callId\":" + Quote(Text(data, "callId")) + "}",
                };

            case "tool/result":
            {
                var failed = false;
                var callId = string.Empty;

                if (data.TryGetProperty("message", out var result) && result.ValueKind == JsonValueKind.Object)
                {
                    failed = result.TryGetProperty("isError", out var isError) && isError.ValueKind == JsonValueKind.True;
                    callId = Text(result, "toolCallId");
                }

                if (callId.Length == 0) callId = Text(data, "callId");

                return new[]
                {
                    "{\"type\":\"tool-result\",\"seq\":" + seq + ",\"time\":" + time
                    + ",\"callId\":" + Quote(callId) + ",\"failed\":" + (failed ? "true" : "false") + "}",
                };
            }

            case "turn/end":
            {
                var reason = string.Empty;

                if (data.TryGetProperty("reason", out var value) && value.ValueKind == JsonValueKind.Object)
                    reason = Text(value, "kind");

                var ok = string.Equals(reason, "completed", StringComparison.Ordinal);

                return new[]
                {
                    "{\"type\":\"turn-end\",\"seq\":" + seq + ",\"time\":" + time + ",\"turn\":" + Number(data, "turn")
                    + ",\"ok\":" + (ok ? "true" : "false") + ",\"reason\":" + Quote(reason) + "}",
                };
            }

            default:
                // system/message, developer/message, request/header, request/context, compaction/*,
                // assistant/attempt, step/start, step/end, tool/… прочее — телефону не нужны.
                return Array.Empty<string>();
        }
    }

    /// <summary>
    /// ПРОЦЕССНЫЙ КАДР НЕДОПИСАННОГО ОТВЕТА. Телефону едет только ФАЗА и ТЕКСТ: `start`, куски
    /// `text-delta` и `end` с исходом. `reasoning`, `tool-call-delta`, `usage`, `finish.replayState`
    /// не отправляются (контракт §2.2, поправка §0.8).
    /// </summary>
    private static PhoneLiveFrame Assistant(JsonElement root)
    {
        if (!root.TryGetProperty("frame", out var frame) || frame.ValueKind != JsonValueKind.Object)
            return Ignored("assistant-stream без frame");

        var attemptId = Text(frame, "attemptId");
        var phase = Text(frame, "type");

        switch (phase)
        {
            case "start":
                return new PhoneLiveFrame(
                    PhoneLiveKind.Assistant, "assistant",
                    "{\"phase\":\"start\",\"attemptId\":" + Quote(attemptId) + "}");

            case "chunk":
            {
                if (!frame.TryGetProperty("chunk", out var chunk) || chunk.ValueKind != JsonValueKind.Object)
                    return Ignored("chunk без chunk");

                if (!string.Equals(Text(chunk, "type"), "text-delta", StringComparison.Ordinal))
                    return Ignored("chunk " + Text(chunk, "type"));

                var textJson = TextJson(PhoneMasks.Cut(PhoneMasks.Mask(Text(chunk, "text")), PhoneMasks.MaxText), out var trimmed);

                return new PhoneLiveFrame(
                    PhoneLiveKind.Assistant, "assistant",
                    "{\"phase\":\"text\",\"attemptId\":" + Quote(attemptId)
                    + ",\"index\":" + Number(frame, "index")
                    + ",\"text\":" + textJson + "}",
                    Trimmed: trimmed ? 1 : 0);
            }

            case "end":
            {
                var outcome = string.Empty;

                if (frame.TryGetProperty("outcome", out var value) && value.ValueKind == JsonValueKind.Object)
                    outcome = Text(value, "kind");

                return new PhoneLiveFrame(
                    PhoneLiveKind.Assistant, "assistant",
                    "{\"phase\":\"end\",\"attemptId\":" + Quote(attemptId) + ",\"outcome\":" + Quote(outcome) + "}");
            }

            default:
                return Ignored("assistant " + phase);
        }
    }

    /// <summary>
    /// ЧЕРНОВИК ИЗ СНИМКА: активная попытка, текст собран из упакованных дорожек
    /// (<c>text-chunks.texts</c>) и сырых <c>chunk.type = text-delta</c>. Всё остальное
    /// (<c>reasoning</c>, <c>tool-call</c>, <c>finish</c>) в текст не входит.
    /// </summary>
    private static string? Draft(JsonElement root)
    {
        if (!root.TryGetProperty("assistantStream", out var baseline) || baseline.ValueKind != JsonValueKind.Object) return null;

        if (!baseline.TryGetProperty("activeAttempt", out var attempt) || attempt.ValueKind != JsonValueKind.Object) return null;

        var text = new StringBuilder();

        if (attempt.TryGetProperty("stream", out var stream) && stream.ValueKind == JsonValueKind.Array)
        {
            foreach (var record in stream.EnumerateArray())
            {
                if (record.ValueKind != JsonValueKind.Object) continue;

                var type = Text(record, "type");

                if (string.Equals(type, "text-chunks", StringComparison.Ordinal))
                {
                    if (!record.TryGetProperty("texts", out var texts) || texts.ValueKind != JsonValueKind.Array) continue;

                    foreach (var piece in texts.EnumerateArray())
                        if (piece.ValueKind == JsonValueKind.String) text.Append(piece.GetString());
                }
                else if (string.Equals(type, "chunk", StringComparison.Ordinal))
                {
                    if (!record.TryGetProperty("chunk", out var chunk) || chunk.ValueKind != JsonValueKind.Object) continue;

                    if (string.Equals(Text(chunk, "type"), "text-delta", StringComparison.Ordinal))
                        text.Append(Text(chunk, "text"));
                }
            }
        }

        var assembled = PhoneMasks.Cut(PhoneMasks.Mask(text.ToString()), PhoneMasks.MaxText);

        return "{\"attemptId\":" + Quote(Text(attempt, "attemptId"))
            + ",\"turn\":" + Number(attempt, "turn")
            + ",\"step\":" + Number(attempt, "step")
            + ",\"startedAfterSeq\":" + Number(attempt, "startedAfterSeq")
            + ",\"text\":" + Quote(assembled) + "}";
    }

    /// <summary>ТЕКСТ СООБЩЕНИЯ — блоки <c>type = text</c>. Картинки и вложения текстом не считаются.</summary>
    private static string Content(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) return string.Empty;

        var text = new StringBuilder();

        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object) continue;

            if (string.Equals(Text(block, "type"), "text", StringComparison.Ordinal)) text.Append(Text(block, "text"));
        }

        return text.ToString();
    }

    /// <summary>
    /// РАЗМЫШЛЕНИЕ ШАГА — БЛОКИ <c>type = reasoning</c> ОДНОГО СООБЩЕНИЯ (DEF-279, слово владельца
    /// 13.12 «согласен с рекомендациями»: расширяем калитку).
    ///
    /// **Что берётся и что нет.** Только <c>text</c> блоков рассуждения, в порядке сообщения, через
    /// пустую строку между блоками. Ни <c>stream</c> события, ни доводы инструментов, ни
    /// <c>meta</c> отсюда не читаются — это та же строгость, что у <see cref="Content"/>. Цена
    /// входа — как у слова агента (того же автора модели), обрабатывает её вызывающий тем же
    /// <see cref="PhoneMasks.Mask"/> и константой <see cref="PhoneMasks.MaxReasoning"/>.
    /// </summary>
    private static string ReasoningText(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            return string.Empty;

        var text = new StringBuilder();

        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object) continue;

            if (!string.Equals(Text(block, "type"), "reasoning", StringComparison.Ordinal)) continue;

            var piece = Text(block, "text");

            if (piece.Trim().Length == 0) continue;

            if (text.Length > 0) text.Append("\n\n");

            text.Append(piece);
        }

        return text.ToString();
    }

    /// <summary>
    /// ID ВЛОЖЕНИЙ СЛОВА ЧЕЛОВЕКА — ПО ОДНОМУ НА ФОТО, В ПОРЯДКЕ ЛЕНТЫ (замер t2 §5).
    ///
    /// ⚠️ **Это id, а не байты и не base64:** телефон сам решит, тянуть ли миниатюру или полный кадр
    /// (дверь вложения — `GET /api/phone/attachment`). В кадр ленты ни байт, ни пути файла не едет —
    /// потолок события 64 КиБ, и он держится даже у серии из пяти фото.
    /// </summary>
    public static IReadOnlyList<string> AttachmentIds(JsonElement message)
    {
        var ids = new List<string>();

        if (!message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            return ids;

        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object) continue;
            if (!string.Equals(Text(block, "type"), "image", StringComparison.Ordinal)) continue;

            if (!block.TryGetProperty("attachment", out var attachment) || attachment.ValueKind != JsonValueKind.Object)
                continue;

            var id = Text(attachment, "attachmentId");

            if (PhoneAttachment.ValidId(id)) ids.Add(id);
        }

        return ids;
    }

    /// <summary>
    /// ВРЕМЯ ПОСТАНОВКИ ПУНКТОВ ИЗ ЖИВОГО КАДРА — событие <c>agent/inbox/spliced</c> (замер t2 §4).
    ///
    /// **Зачем отдельная функция, а не разбор в ленте.** Лента этого события телефону не показывает
    /// (пункт очереди живёт в проекции `inbox`), но именно оно несёт <c>time</c> и <c>inserted[]</c>.
    /// Калитка берёт из него ТОЛЬКО числа и id — и кладёт в карту времени пунктов; текстов и адресов
    /// здесь не читается вовсе, поэтому и утечь из этого пути нечему.
    /// </summary>
    public static bool Splice(string? frame, out long time, out IReadOnlyList<string> ids)
    {
        time = 0;
        ids = Array.Empty<string>();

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
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object) return false;

            // Развернуть транспорт: кадр потока — `{type:'item', value:{…}}`.
            if (string.Equals(Text(root, "type"), "item", StringComparison.Ordinal)
                && root.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Object)
                root = value;

            if (!string.Equals(Text(root, "type"), "event", StringComparison.Ordinal)) return false;

            if (!root.TryGetProperty("event", out var wire) || wire.ValueKind != JsonValueKind.Object) return false;

            if (!string.Equals(Text(wire, "type"), "agent/inbox/spliced", StringComparison.Ordinal)) return false;

            var at = Millis(wire, "time");

            if (at <= 0) return false;

            if (!wire.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) return false;

            if (!data.TryGetProperty("inserted", out var inserted) || inserted.ValueKind != JsonValueKind.Array)
                return false;

            var found = new List<string>();

            foreach (var message in inserted.EnumerateArray())
            {
                var id = Text(message, "id");

                if (id.Length > 0) found.Add(id);
            }

            if (found.Count == 0) return false;

            time = at;
            ids = found;

            return true;
        }
    }

    private static string ErrorCode(JsonElement root)
    {
        if (!root.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object) return "ошибка потока";

        var code = Text(error, "code");

        return code.Length > 0 ? code : "ошибка потока";
    }

    private static PhoneLiveFrame Ignored(string detail) => new(PhoneLiveKind.Ignored, string.Empty, string.Empty, 1, detail);
    /// <summary>
    /// ЭПОХА МС ИЗ ОБЪЕКТА — ДЛЯ ВРЕМЕНИ, А НЕ ДЛЯ НОМЕРОВ СЧЁТЧИКОВ. <c>0</c> — нет поля или не число.
    ///
    /// Отдельно от `Number` нарочно: там <c>TryGetInt32</c> и глубина счётчика (`seq`, `turn`),
    /// а здесь миллисекунды (1,79e12) — другой диапазон и другой смысл. Один общий помощник на оба
    /// значил бы, что однажды время снова уедет числом −1 (так и было до t6).
    /// </summary>
    private static long Millis(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out var number)
            ? number
            : 0L;

    private static string Quote(string? text) => JsonSerializer.Serialize(text ?? string.Empty, Readable);

    private static readonly JsonWriterOptions Writer = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static int Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out var number)
            ? number
            : 0;

    /// <summary>
    /// ОДНА ЖУРНАЛЬНАЯ ЗАПИСЬ В ВИДЕ ТЕЛЕФОНА — для догона (`session/page`), которому нужен тот же
    /// белый список, что и живой ленте. `null` — вид не из списка (и тогда он не едет телефону).
    ///
    /// **DEF-279, почему берётся ПЕРВАЯ из двух.** Дверь догона отдаёт по ОДНОЙ записи на событие,
    /// и её форма в этой задаче не менялась (чужой файл — вне скоупа). Первая — всегда слово агента
    /// (если оно есть), поэтому готовый отчёт догона не теряется; размышление шага едет отдельной
    /// записью там, где дверь это умеет (живой поток и снимок окна), а в догоне его увидит только
    /// шаг без текста (тогда первая запись — само размышление). Расширение двери догона — названный
    /// остаток, а не тихая потеря: в окне снимка (окно до <see cref="MaxMessages"/> сообщений и
    /// `turnWindow`) блок есть.
    /// </summary>
    public static string? Normalize(JsonElement wireEvent)
    {
        var records = RecordJsons(wireEvent, out _);

        return records.Count == 0 ? null : records[0];
    }

    /// <summary>
    /// Доводы открытия <c>session/follow</c> — ОДНОЙ строкой и одним местом.
    ///
    /// DEF-332: окно просится КАК У ВЕБ-КЛИЕНТА ДВИЖКА — <c>maxMessages:500</c> и
    /// <c>turnWindow:{minMessages:50,minTurns:2}</c> (HISTORY_PAGE_OPTIONS: `maxMessages:500` +
    /// `turnWindow`). Прежние 50 без `turnWindow` резали окно по 50 сообщениям, и ход длиннее 50
    /// терял `turn/start` ещё в движке — телефон тогда показывал вызовы и размышления вне хода.
    /// </summary>
    public static string FollowArgs(string sessionId) =>
        "{\"request\":{\"address\":{\"kind\":\"session\",\"sessionId\":" + JsonSerializer.Serialize(sessionId, Readable)
        + "},\"maxMessages\":" + MaxMessages
        + ",\"turnWindow\":{\"minMessages\":" + TurnWindowMessages + ",\"minTurns\":" + TurnWindowTurns + "}"
        + ",\"assistantStream\":true}}";

    /// <summary>
    /// ДОВОДЫ ВНУТРЕННЕГО ЧТЕНИЯ ЗАПИСЕЙ СЕССИИ (DEF-354): <c>session/page</c> с ТЕМ ЖЕ окном, что
    /// у открытия ленты. Нужен только калитке и только при промахе ссылки на кадр (ссылка не пришла
    /// живым потоком) — например, после перезапуска панели, когда телефон ещё показывает записи из
    /// своего кэша. Это СВОЯ, фиксированная форма доводов, а не то, что прислал телефон.
    /// </summary>
    public static string PageRefsArguments(string sessionId) =>
        "{\"request\":{\"address\":{\"kind\":\"session\",\"sessionId\":" + JsonSerializer.Serialize(sessionId, Readable)
        + "},\"maxMessages\":" + MaxMessages
        + ",\"turnWindow\":{\"minMessages\":" + TurnWindowMessages + ",\"minTurns\":" + TurnWindowTurns + "}}}";

    /// <summary>
    /// ПОЛНЫЕ ССЫЛКИ КАДРОВ ИЗ СЫРОГО КАДРА ИЛИ ОТВЕТА ДВИЖКА (DEF-354).
    ///
    /// **Зачем.** Главная линия 0.3.0-rc.4 читает кадр только по ПОЛНОЙ ссылке
    /// (<c>attachmentId</c>, <c>mediaType</c>, <c>bytes</c>, <c>width</c>, <c>height</c>), а телефон
    /// знает один id (веб не меняется). Поля ссылки есть в каждой записи — <c>content[].attachment</c>
    /// слова человека — и уже проходят через калитку; эта функция достаёт их из сырого кадра. Телефону
    /// по-прежнему уезжает только id: форма записи не меняется (потолок 64 КиБ держится).
    ///
    /// **Формы, которые понимает:** кадр <c>session/follow</c> (<c>item</c> → <c>event</c> или
    /// <c>snapshot</c> с <c>records[].event</c>) и ответ <c>session/page</c>
    /// (<c>result.value.records[].event</c>). Всё прочее — пустой список: чужой кадр не повод падать.
    /// </summary>
    public static IReadOnlyList<PhoneAttachmentRef> AttachmentRefs(string? text)
    {
        var refs = new List<PhoneAttachmentRef>();

        // ДЕШЁВАЯ ПРОВЕРКА ДО РАЗБОРА: поток — это сотни кадров черновика и вызовов без кадров вовсе.
        if (string.IsNullOrWhiteSpace(text) || !text!.Contains("\"user/message\"", StringComparison.Ordinal)) return refs;

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            return refs;
        }

        using (document)
        {
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object) return refs;

            // ОТВЕТ session/page: {result:{value:{records:[{event:{…}}]}}}
            if (root.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Object)
            {
                if (result.TryGetProperty("value", out var page) && page.ValueKind == JsonValueKind.Object)
                    CollectAttachmentRefs(page, refs);

                return refs;
            }

            // КАДР session/follow: обёртка {type:"item", value:{…}} снимается, как в TranslateAll.
            if (Text(root, "type") == "item")
            {
                if (!root.TryGetProperty("value", out var inner) || inner.ValueKind != JsonValueKind.Object) return refs;

                root = inner;
            }

            CollectAttachmentRefs(root, refs);
        }

        return refs;
    }

    /// <summary>СОБРАТЬ ССЫЛКИ ИЗ ОДНОГО КАДРА: событие с <c>event</c> или снимок/страница с <c>records</c>.</summary>
    private static void CollectAttachmentRefs(JsonElement element, List<PhoneAttachmentRef> refs)
    {
        if (element.ValueKind != JsonValueKind.Object) return;

        if (element.TryGetProperty("event", out var wire) && wire.ValueKind == JsonValueKind.Object)
        {
            AddMessageRefs(wire, refs);

            return;
        }

        if (!element.TryGetProperty("records", out var list) || list.ValueKind != JsonValueKind.Array) return;

        foreach (var record in list.EnumerateArray())
        {
            if (record.ValueKind != JsonValueKind.Object) continue;

            if (record.TryGetProperty("event", out var inner) && inner.ValueKind == JsonValueKind.Object)
                AddMessageRefs(inner, refs);
            else
                AddMessageRefs(record, refs);
        }
    }

    /// <summary>ССЫЛКИ СЛОВА ЧЕЛОВЕКА: только <c>user/message</c> — других сообщений с кадрами в записи нет.</summary>
    private static void AddMessageRefs(JsonElement wire, List<PhoneAttachmentRef> refs)
    {
        if (wire.ValueKind != JsonValueKind.Object
            || !string.Equals(Text(wire, "type"), "user/message", StringComparison.Ordinal))
            return;

        if (!wire.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) return;

        foreach (var reference in PhoneAttachment.Refs(data)) refs.Add(reference);
    }


    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}

/// <summary>
/// ФОРМАТ SSE — ОДНИМ МЕСТОМ. Событие едет одной строкой <c>data:</c> (JSON без переводов строк),
/// потому что разбирать несколько <c>data:</c> телефону незачем; тело — чанки HTTP/1.1
/// (<c>Transfer-Encoding: chunked</c>), <c>Content-Length</c> у потока нет.
/// </summary>
public static class PhoneSse
{
    /// <summary>Голова потока: без <c>Content-Length</c>, с теми же запретами, что у остальных ответов.</summary>
    public const string Head =
        "HTTP/1.1 200 OK\r\n"
        + "Content-Type: text/event-stream; charset=utf-8\r\n"
        + "Transfer-Encoding: chunked\r\n"
        + "Connection: close\r\n"
        + "Cache-Control: no-store\r\n"
        + "X-Content-Type-Options: nosniff\r\n"
        + "Content-Security-Policy: frame-ancestors 'none'\r\n"
        + "\r\n";

    /// <summary>Последний чанк: <c>0\r\n\r\n</c> — так chunked-поток кончается, а не обрывом.</summary>
    public static readonly byte[] Done = Encoding.ASCII.GetBytes("0\r\n\r\n");

    /// <summary>Одно событие В ЧАНКЕ: размер, событие, конец чанка.</summary>
    public static byte[] Chunk(string name, string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var payload = Encoding.UTF8.GetBytes("event: " + name + "\ndata: " + (json ?? string.Empty) + "\n\n");
        var head = Encoding.ASCII.GetBytes(payload.Length.ToString("X", CultureInfo.InvariantCulture) + "\r\n");
        var tail = Encoding.ASCII.GetBytes("\r\n");

        var chunk = new byte[head.Length + payload.Length + tail.Length];

        head.CopyTo(chunk, 0);
        payload.CopyTo(chunk, head.Length);
        tail.CopyTo(chunk, head.Length + payload.Length);

        return chunk;
    }

    /// <summary>Событие-сердцебиение: настоящее событие, а не комментарий (комментарии `EventSource` не отдаёт).</summary>
    public static string Ping(long milliseconds) =>
        "{\"t\":" + milliseconds.ToString(CultureInfo.InvariantCulture) + "}";

    /// <summary>Событие ошибки: код машинный, слова — человеку (контракт §2.11).</summary>
    public static string Error(string code, string message) =>
        "{\"code\":" + JsonSerializer.Serialize(code ?? string.Empty, Readable)
        + ",\"message\":" + JsonSerializer.Serialize(message ?? string.Empty, Readable) + "}";

    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}

/// <summary>
/// ЖИВАЯ ПОДСКАЗКА СПИСКА — <c>event: stale</c>, И БОЛЬШЕ НИЧЕГО (G1, слово владельца 11.11.2026).
///
/// **Зачем отдельным классом.** Форма кадра — это ровно то, чем дверь отвечает наружу, поэтому она
/// названа одним местом и проверяется прямой сверкой строки: в кадре нет ни id сессии, ни признака
/// хода, ни пути — только имя события и пустой объект. Своего словаря и своих слов у подсказки нет:
/// телефону нечего читать, он перечитывает список.
/// </summary>
public static class PhoneListLive
{
    /// <summary>Имя кадра: «список мог измениться». Одно имя на дверь и на телефон.</summary>
    public const string StaleEvent = "stale";

    /// <summary>
    /// ТЕЛО КАДРА. Пустой объект — не заглушка, а граница: `data:` у SSE обязана быть строкой, и
    /// пустой объект говорит ровно «ничего», тогда как любое поле стало бы данными о сессии.
    /// </summary>
    public const string StaleJson = "{}";
}

/// <summary>
/// ЧТО ЖИВАЯ ПОДСКАЗКА СПИСКА БЕРЁТ ИЗ <c>$events</c>: ОДИН БИТ И «КАНАЛ СЛОМАЛСЯ».
///
/// **Почему канал на один элемент.** Частые <c>api-session/status</c> — это один и тот же бит; копить
/// их незачем, и старый бит ничего не теряет: перечитывание списка одно и то же. Поэтому канал
/// ограничен одним элементом с вытеснением старого, а срок склейки называет калитка
/// (<see cref="PhoneGate.ListLiveCoalesce"/>).
///
/// **Чего здесь нет.** Ни id сессии, ни <c>running</c>, ни тела кадра: разбор — общий
/// (<see cref="PhoneEventFrames.Parse"/>), а из разобранного берётся только ВИД кадра. Значит
/// содержимое сессий не может уехать наружу ни по внимательности, ни по ошибке — его здесь нет.
/// </summary>
internal sealed class PhoneListLiveFeed
{
    private readonly Channel<bool> _hits = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        SingleReader = true,
        SingleWriter = false,
        FullMode = BoundedChannelFullMode.DropOldest,
    });

    private volatile bool _broken;

    /// <summary>Очередь битов: читает её нитка SSE, пишут нитки мультиплексора.</summary>
    public ChannelReader<bool> Hits => _hits.Reader;

    /// <summary>Канал сломался (кадр `error`/`end`): телефону пора закрывать поток и переподключаться.</summary>
    public bool Broken => _broken;

    /// <summary>Кадр из <c>$events</c>. Всё, что не смена состояния и не обрыв, — молча мимо.</summary>
    public void Frame(string? text)
    {
        var frame = PhoneEventFrames.Parse(text);

        switch (frame.Kind)
        {
            case PhoneEventKind.Status:
                _hits.Writer.TryWrite(true);
                break;

            case PhoneEventKind.Failure:
                _broken = true;
                _hits.Writer.TryWrite(false);
                break;
        }
    }
}

/// <summary>
/// ССЫЛКА НА ОТКРЫТЫЙ ПОТОК <c>session/follow</c>. Калитке нужно ровно одно: жива ли ссылка,
/// чтобы закрыть SSE, когда движок закончил или оборвался.
/// </summary>
public interface IPhoneFollowLink : IDisposable
{
    /// <summary>Жив ли поток прямо сейчас: <c>false</c> — движок закончил или связь пропала.</summary>
    bool Alive { get; }
}

/// <summary>
/// ДВЕРЬ ЖИВОГО ПОТОКА — делегатами, как и остальные двери калитки. По той же причине: проверка
/// подставляет свои кадры <c>snapshot</c>/<c>event</c>/<c>assistant-stream</c> и не поднимает движок.
///
/// ⚠️ **Это ЧТЕНИЕ, а не новая дверь записи:** открывается <c>session/follow</c>, имя которого
/// уже в белом списке (<see cref="PhoneDecisions.Allowed"/>). Новых имён движка S1 не заводит.
/// </summary>
public sealed record PhoneFollowDoors(
    Func<string, Action<string>, IPhoneFollowLink?> Open,
    Action<string> Log,
    Func<bool>? CanOpen = null)
{
    /// <summary>Есть ли вход СЕЙЧАС — тот же вопрос-а-не-снимок, что у подписки на события.</summary>
    public bool Present => CanOpen?.Invoke() ?? true;

    /// <summary>Двери нет: открывать нечего и не появится.</summary>
    public static PhoneFollowDoors None { get; } = new((_, _) => null, _ => { }, () => false);

    /// <summary>Дверь, которая открывается, когда появляется вход (ссылка входа спрашивается в миг открытия).</summary>
    public static PhoneFollowDoors When(
        Func<bool> canOpen,
        Func<string, Action<string>, IPhoneFollowLink?> open,
        Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(canOpen);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(log);

        return new PhoneFollowDoors(open, log, canOpen);
    }
}

/// <summary>
/// НАСТОЯЩАЯ ДВЕРЬ ЖИВОГО ПОТОКА: один <c>WS</c> мультиплексора на одно SSE-соединение, поток
/// <c>session/follow</c> со своим <c>streamId</c>. Адрес и cookie движка спрашиваются В МОМЕНТ
/// открытия — после перезапуска движка подписка не должна открываться старым входом.
/// </summary>
public static class EngineFollow
{
    /// <summary>Имя потока в мультиплексоре: <c>phone-live-N</c>, у каждого экрана своё.</summary>
    public const string StreamPrefix = "phone-live-";

    private static int _next;

    /// <summary>Следующий номер потока. Целый, потому что номера только растут и не переиспользуются.</summary>
    public static int NextStream() => System.Threading.Interlocked.Increment(ref _next);

    /// <summary>Настоящие двери живого потока — тем же порядком, что у дверей событий.</summary>
    public static PhoneFollowDoors Doors(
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

        return PhoneFollowDoors.When(
            canOpen,
            (sessionId, onFrame) => Open(baseUrl(), cookie(), timeout, sessionId, onFrame, log),
            log);
    }

    /// <summary>ОТКРЫТЬ ПОТОК. <c>null</c> — не открылся; причина остаётся в журнале, телефону — слова.</summary>
    public static IPhoneFollowLink? Open(
        string? baseUrl,
        string? cookieHeader,
        TimeSpan timeout,
        string sessionId,
        Action<string> onFrame,
        Action<string> log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentNullException.ThrowIfNull(onFrame);
        ArgumentNullException.ThrowIfNull(log);

        return EngineMux.OpenStream(
            baseUrl,
            cookieHeader,
            timeout,
            StreamPrefix + NextStream().ToString(CultureInfo.InvariantCulture),
            PhoneDecisions.SessionFollowEndpoint,
            PhoneLiveFrames.FollowArgs(sessionId),
            onFrame,
            log,
            announceLoss: false);
    }
}
