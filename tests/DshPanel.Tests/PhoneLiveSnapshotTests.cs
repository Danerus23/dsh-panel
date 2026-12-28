using System.Text;
using System.Text.Json;
using DshPanel.Server;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// DEF-332: ОКНО СНИМКА — ПО ГРАНИЦАМ ХОДОВ, А ДОВОДЫ ПОТОКА — КАК У ВЕБ-КЛИЕНТА ДВИЖКА.
///
/// **Что было.** `PhoneLive.Snapshot` при `MaxEventBytes` = 64 КиБ удалял самые старые
/// нормализованные записи ПОШТУЧНО, не глядя на границы хода: запись `turn` текущего хода уходила
/// вместе со старыми, и телефон (группирующий размышления и вызовы только внутри `turn`) показывал
/// одиночные чипы «Выполняет: …» и одиночные «Размышления». А `PhoneLiveFrames.FollowArgs` просил
/// `session/follow` с `maxMessages:50` и без `turnWindow` — ход длиннее 50 сообщений терял
/// `turn/start` ещё в окне движка (веб-клиент движка просит `maxMessages:500` и
/// `turnWindow:{minMessages:50,minTurns:2}`).
///
/// **Что теперь.** Обрезка идёт по границам ходов: старый ход уходит ЦЕЛИКОМ; шапка текущего
/// хода не снимается никогда; если ход длиннее потолка один — снимаются его старые записи, шапка
/// остаётся. Снимок, начавшийся с середины хода (без записи `turn`), получает СИНТЕЗИРОВАННУЮ
/// шапку с пометкой `partial:true` («начало не загружено»).
///
/// **Мутации, которые обязаны упасть здесь:**
/// H1 «удалить шапку текущего хода при обрезке» (`records.RemoveAt(1)` → `RemoveAt(0)`) —
/// красные `DEF332_один_длинный_ход…` и `DEF332_середина_длинного_хода…`;
/// H2 «вернуть поштучную обрезку самых старых записей» — красная
/// `DEF332_обрезка_снимает_старые_ходы_целиком_и_не_трогает_текущий`;
/// H3 «убрать turnWindow из доводов потока» — красная `DEF332_доводы_потока…`.
/// </summary>
public sealed class PhoneLiveSnapshotTests
{
    private static string J(string text) => (text ?? string.Empty)
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\"", "\\\"", StringComparison.Ordinal);

    private static long Time(long seq) => 1761770000000L + seq * 1000L;

    /// <summary>Журнальное событие в обёртке снимка (`{"type":"event","event":…}`) — как у движка.</summary>
    private static string Event(string wire) => "{\"type\":\"event\",\"event\":" + wire + "}";

    private static string TurnStart(long seq, int turn) =>
        "{\"type\":\"turn/start\",\"seq\":" + seq + ",\"time\":" + Time(seq) + ",\"data\":{\"turn\":" + turn + "}}";

    private static string TurnEnd(long seq, int turn) =>
        "{\"type\":\"turn/end\",\"seq\":" + seq + ",\"time\":" + Time(seq)
        + ",\"data\":{\"turn\":" + turn + ",\"reason\":{\"kind\":\"completed\"}}}";

    private static string ToolCall(long seq, string callId) =>
        "{\"type\":\"tool/call\",\"seq\":" + seq + ",\"time\":" + Time(seq)
        + ",\"data\":{\"turn\":1,\"step\":1,\"callId\":\"" + callId + "\",\"name\":\"bash\",\"arguments\":\"echo\"}}";

    private static string Assistant(long seq, string text) =>
        "{\"type\":\"assistant/message\",\"seq\":" + seq + ",\"time\":" + Time(seq)
        + ",\"data\":{\"turn\":1,\"step\":1,\"message\":{\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":\""
        + J(text) + "\"}]}}}";

    /// <summary>Кадр снимка в форме движка; записи уже в обёртке `event`.</summary>
    private static string Snapshot(params string[] records) =>
        "{\"type\":\"item\",\"value\":{\"type\":\"snapshot\",\"header\":{\"id\":\"session-1\",\"createdAt\":1761770000000},"
        + "\"cursor\":99,\"hasMore\":false,\"records\":[" + string.Join(",", records) + "],\"assistantDraft\":null}}";

    /// <summary>Снимок — и его записи; заодно потолок одного события SSE (64 КиБ).</summary>
    private static List<JsonElement> Records(PhoneLiveFrame frame)
    {
        Assert.Equal(PhoneLiveKind.Snapshot, frame.Kind);
        Assert.True(
            Encoding.UTF8.GetByteCount(frame.Json) <= PhoneLiveFrames.MaxEventBytes,
            $"снимок {Encoding.UTF8.GetByteCount(frame.Json)} байт — больше потолка {PhoneLiveFrames.MaxEventBytes}");

        using var document = JsonDocument.Parse(frame.Json);

        var records = new List<JsonElement>();

        foreach (var record in document.RootElement.GetProperty("records").EnumerateArray()) records.Add(record.Clone());

        return records;
    }

    private static string Type(JsonElement record) => record.GetProperty("type").GetString() ?? string.Empty;

    private static int CountOf(IReadOnlyList<JsonElement> records, string type) =>
        records.Count(record => string.Equals(Type(record), type, StringComparison.Ordinal));

    /// <summary>
    /// СНИМОК С СЕРЕДИНЫ ХОДА (без записи `turn`) получает СИНТЕЗИРОВАННУЮ шапку.
    ///
    /// Номер хода взят из `turn-end` того же отрезка (`turn:5`), `seq`/`time` — у первой записи;
    /// `partial:true` — пометка «начало не загружено». Ни одна запись окна не потеряна. Мутация H1
    /// (снять шапку при обрезке — здесь её не трогают) и мутация «не синтезировать шапку»
    /// (первой записи `turn` не будет) дают красную.
    /// </summary>
    [Fact]
    public void DEF332_снимок_с_середины_хода_получает_шапку_с_пометкой()
    {
        var frame = PhoneLiveFrames.Translate(Snapshot(
            Event(ToolCall(10, "call-1")),
            Event(Assistant(11, "середина хода")),
            Event(TurnEnd(12, 5))));

        Assert.Equal(0, frame.Dropped);

        var records = Records(frame);

        Assert.Equal(4, records.Count);

        var head = records[0];

        Assert.Equal("turn", Type(head));
        Assert.True(head.TryGetProperty("partial", out var partial) && partial.ValueKind == JsonValueKind.True,
            "синтезированная шапка обязана нести пометку «начало не загружено» partial:true");
        Assert.Equal(5, head.GetProperty("turn").GetInt32());
        Assert.Equal(10, head.GetProperty("seq").GetInt32());
        Assert.Equal(Time(10), head.GetProperty("time").GetInt64());

        Assert.Equal(1, CountOf(records, "turn"));
        Assert.Equal(1, CountOf(records, "tool-call"));
        Assert.Equal(1, CountOf(records, "assistant"));
        Assert.Equal(1, CountOf(records, "turn-end"));
    }

    /// <summary>
    /// ОБРЕЗКА — ПО ГРАНИЦАМ ХОДОВ: старый ход уходит ЦЕЛИКОМ, текущий остаётся НЕТРОНУТЫМ.
    ///
    /// Ход 1 — три больших слова агента (20 000 знаков каждое) + шапка и конец; ход 2 — одно
    /// слово и конец. Вместе больше 64 КиБ; по границам уходит весь ход 1 (5 записей), ход 2
    /// остаётся целиком. **Мутация H2** («вернуть поштучную обрезку самых старых») оставит хвост
    /// хода 1 (маркеры `старый-…`) перед ходом 2 и снимет его шапку — красная.
    /// </summary>
    [Fact]
    public void DEF332_обрезка_снимает_старые_ходы_целиком_и_не_трогает_текущий()
    {
        var big = new string('x', 20000);

        var frame = PhoneLiveFrames.Translate(Snapshot(
            Event(TurnStart(1, 1)),
            Event(Assistant(2, "старый-1 " + big)),
            Event(Assistant(3, "старый-2 " + big)),
            Event(Assistant(4, "старый-3 " + big)),
            Event(TurnEnd(5, 1)),
            Event(TurnStart(6, 2)),
            Event(Assistant(7, "новый-1 " + big)),
            Event(TurnEnd(8, 2))));

        var records = Records(frame);

        Assert.Equal(5, frame.Dropped);

        Assert.Equal("turn", Type(records[0]));
        Assert.Equal(2, records[0].GetProperty("turn").GetInt32());
        Assert.False(records[0].TryGetProperty("partial", out _), "настоящая шапка хода не подменяется синтезом");

        Assert.Equal(1, CountOf(records, "turn"));
        Assert.Equal(1, CountOf(records, "assistant"));
        Assert.Equal(1, CountOf(records, "turn-end"));

        Assert.DoesNotContain("старый-", frame.Json, StringComparison.Ordinal);
        Assert.Contains("новый-1", frame.Json, StringComparison.Ordinal);
    }

    /// <summary>
    /// ОДИН ТЕКУЩИЙ ХОД БОЛЬШЕ ПОТОЛКА: снимаются самые старые записи ЕГО, шапка остаётся.
    ///
    /// Пять слов по 20 000 знаков + шапка и конец — около 100 КБ. Обрезка снимает два старых
    /// слова, но запись `turn` (первая) и `turn-end` (последняя) на месте. **Мутация H1**
    /// («удалить шапку текущего хода при обрезке») — красная.
    /// </summary>
    [Fact]
    public void DEF332_один_длинный_ход_оставляет_шапку_и_режет_свои_старые_записи()
    {
        var big = new string('x', 20000);

        var frame = PhoneLiveFrames.Translate(Snapshot(
            Event(TurnStart(1, 7)),
            Event(Assistant(2, "первое " + big)),
            Event(Assistant(3, "второе " + big)),
            Event(Assistant(4, "третье " + big)),
            Event(Assistant(5, "четвёртое " + big)),
            Event(Assistant(6, "пятое " + big)),
            Event(TurnEnd(7, 7))));

        var records = Records(frame);

        Assert.True(frame.Dropped > 0, "снимок больше 64 КиБ — обрезка обязана сработать");

        Assert.Equal("turn", Type(records[0]));
        Assert.Equal(7, records[0].GetProperty("turn").GetInt32());
        Assert.False(records[0].TryGetProperty("partial", out _), "шапка настоящая — синтез не нужен");

        Assert.Equal(1, CountOf(records, "turn"));
        Assert.Equal(1, CountOf(records, "turn-end"));
        Assert.True(CountOf(records, "assistant") < 5, "старые записи хода обязаны уйти");
        Assert.Contains("пятое", frame.Json, StringComparison.Ordinal);
    }

    /// <summary>
    /// СЕРЕДИНА ДЛИННОГО ХОДА БОЛЬШЕ ПОТОЛКА: синтезированная шапка остаётся при обрезке.
    ///
    /// Записи `turn` нет вовсе (окно началось с середины), конец хода — `turn-end` 9. Снимок
    /// больше 64 КиБ: снимаются старые слова, но синтезированная шапка с `partial:true` и
    /// `turn:9` — первая и на месте. Мутация H1 (снять `records[0]` при обрезке) — красная.
    /// </summary>
    [Fact]
    public void DEF332_середина_длинного_хода_сохраняет_синтезированную_шапку()
    {
        var big = new string('x', 20000);

        var frame = PhoneLiveFrames.Translate(Snapshot(
            Event(Assistant(1, "старое-1 " + big)),
            Event(Assistant(2, "старое-2 " + big)),
            Event(Assistant(3, "старое-3 " + big)),
            Event(Assistant(4, "старое-4 " + big)),
            Event(Assistant(5, "хвост " + big)),
            Event(TurnEnd(6, 9))));

        var records = Records(frame);

        Assert.True(frame.Dropped > 0, "снимок больше 64 КиБ — обрезка обязана сработать");

        var head = records[0];

        Assert.Equal("turn", Type(head));
        Assert.True(head.TryGetProperty("partial", out var partial) && partial.ValueKind == JsonValueKind.True,
            "шапка середины хода обязана нести пометку partial:true");
        Assert.Equal(9, head.GetProperty("turn").GetInt32());
        Assert.Equal(1, head.GetProperty("seq").GetInt32());

        Assert.Equal(1, CountOf(records, "turn"));
        Assert.Equal(1, CountOf(records, "turn-end"));
        Assert.Contains("хвост", frame.Json, StringComparison.Ordinal);
    }

    /// <summary>
    /// ДОВОДЫ `session/follow` — КАК У ВЕБ-КЛИЕНТА ДВИЖКА: `maxMessages:500` и
    /// `turnWindow:{minMessages:50,minTurns:2}` (HISTORY_PAGE_OPTIONS; `PAGE_MESSAGES = 50`).
    /// Адрес и `assistantStream` остаются на месте. Мутация «убрать turnWindow» или «вернуть
    /// maxMessages:50» — красная.
    /// </summary>
    [Fact]
    public void DEF332_доводы_потока_просят_окно_по_ходу_и_500_сообщений()
    {
        Assert.Equal(500, PhoneLiveFrames.MaxMessages);

        var args = PhoneLiveFrames.FollowArgs("session-1");

        using var document = JsonDocument.Parse(args);

        var request = document.RootElement.GetProperty("request");
        var address = request.GetProperty("address");

        Assert.Equal("session", address.GetProperty("kind").GetString());
        Assert.Equal("session-1", address.GetProperty("sessionId").GetString());
        Assert.Equal(500, request.GetProperty("maxMessages").GetInt32());

        var window = request.GetProperty("turnWindow");

        Assert.Equal(50, window.GetProperty("minMessages").GetInt32());
        Assert.Equal(2, window.GetProperty("minTurns").GetInt32());

        Assert.True(request.GetProperty("assistantStream").GetBoolean());
    }
}
