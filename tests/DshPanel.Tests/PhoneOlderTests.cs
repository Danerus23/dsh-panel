using System.Text.Json;
using DshPanel.Server;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// DEF-279 FOLLOW-UP: ПАРИТЕТ РАЗМЫШЛЕНИЯ В ДОГОНЕ (<c>session/page</c>).
///
/// Догон собирает записи тем же белым списком, что и живой поток (<see cref="PhoneLiveFrames"/>),
/// и одно событие <c>assistant/message</c> обязано давать ДВЕ записи — слово агента (<c>assistant</c>)
/// и размышление шага (<c>reasoning</c>), как в живом потоке и в снимке окна. Текст размышления
/// маскируется тем же <see cref="PhoneMasks.Mask"/> и режется <see cref="PhoneMasks.MaxReasoning"/>;
/// пустое размышление записи не рождает; клиенты без вида <c>reasoning</c> получают прежние виды
/// (добавление записи — расширение, а не смена формы).
///
/// Мутации, которые обязаны падать здесь: «догон берёт ПЕРВУЮ запись события» (прежний
/// <c>Normalize</c>) и «не резать размышление в догоне».
/// </summary>
public sealed class PhoneOlderTests
{
    /// <summary>Тело движка в форме session/page: <c>result.value.records[].event</c>.</summary>
    private static string Body(string events) =>
        "{\"result\":{\"value\":{\"records\":[" + events + "],\"hasMore\":false}}}";

    /// <summary>Обёртка журнального события в записи движка (как отдаёт session/page).</summary>
    private static string Event(string wire) => "{\"event\":" + wire + "}";

    /// <summary>Событие шага: текст агента и/или блоки reasoning в одном сообщении.</summary>
    private static string Assistant(long seq, string contentBlocks) =>
        "{\"type\":\"assistant/message\",\"seq\":" + seq + ",\"time\":1761770005000,"
        + "\"data\":{\"turn\":2,\"step\":1,\"message\":{\"role\":\"assistant\",\"content\":["
        + contentBlocks + "]}}}";

    private static string Text(string text) =>
        "{\"type\":\"text\",\"text\":\"" + J(text) + "\"}";

    private static string Reasoning(string text) =>
        "{\"type\":\"reasoning\",\"text\":\"" + J(text) + "\"}";

    private static string J(string text) => (text ?? string.Empty)
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\"", "\\\"", StringComparison.Ordinal);

    private static JsonElement Records(PhoneOlder.Rebuild rebuilt)
    {
        Assert.True(rebuilt.Ok, rebuilt.Problem);

        using var document = JsonDocument.Parse(rebuilt.Json);
        var root = document.RootElement;

        Assert.True(root.GetProperty("ok").GetBoolean(), rebuilt.Json);
        Assert.Equal(JsonValueKind.Array, root.GetProperty("records").ValueKind);

        return root.GetProperty("records").Clone();
    }

    [Fact]
    public void DEF279_догон_отдаёт_и_слово_и_размышление_как_живой_поток()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var rebuilt = PhoneOlder.Build(Body(Event(Assistant(
            40, Text("ответ агента") + "," + Reasoning("сверяю " + home)))));

        var records = Records(rebuilt);

        Assert.Equal(2, records.GetArrayLength());
        Assert.Equal("assistant", records[0].GetProperty("type").GetString());
        Assert.Equal("reasoning", records[1].GetProperty("type").GetString());

        // Тот же seq/время того же шага — это записи ОДНОГО события, а не «второй ход».
        Assert.Equal(40, records[0].GetProperty("seq").GetInt64());
        Assert.Equal(40, records[1].GetProperty("seq").GetInt64());
        Assert.Equal(1761770005000, records[1].GetProperty("time").GetInt64());

        var reasoning = records[1].GetProperty("text").GetString() ?? string.Empty;
        Assert.Contains("сверяю ~", reasoning, StringComparison.Ordinal);
        Assert.DoesNotContain(J(home), reasoning, StringComparison.Ordinal);
    }

    [Fact]
    public void DEF279_догон_без_размышления_одна_запись()
    {
        var records = Records(PhoneOlder.Build(Body(Event(Assistant(41, Text("только слово"))))));

        Assert.Equal(1, records.GetArrayLength());
        Assert.Equal("assistant", records[0].GetProperty("type").GetString());
    }

    [Fact]
    public void DEF279_догон_с_пустым_размышлением_не_рождает_пустой_записи()
    {
        var records = Records(PhoneOlder.Build(Body(Event(Assistant(
            42, Text("слово") + "," + Reasoning("   "))))));

        Assert.Equal(1, records.GetArrayLength());
        Assert.Equal("assistant", records[0].GetProperty("type").GetString());
    }

    [Fact]
    public void DEF279_догон_без_текста_несёт_одно_размышление()
    {
        var records = Records(PhoneOlder.Build(Body(Event(Assistant(43, Reasoning("только размышление"))))));

        Assert.Equal(1, records.GetArrayLength());
        Assert.Equal("reasoning", records[0].GetProperty("type").GetString());
    }

    [Fact]
    public void DEF279_догон_режет_размышление_до_MaxReasoning()
    {
        var records = Records(PhoneOlder.Build(Body(Event(Assistant(
            44, Reasoning(new string('я', PhoneMasks.MaxReasoning * 3)))))));

        var reasoning = records[0].GetProperty("text").GetString() ?? string.Empty;

        Assert.Equal("reasoning", records[0].GetProperty("type").GetString());
        // Cut режет до предела И помечает многоточием: длина ровно предел, хвост — «…».
        Assert.Equal(PhoneMasks.MaxReasoning, reasoning.Length);
        Assert.EndsWith("…", reasoning, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('я', PhoneMasks.MaxReasoning), reasoning, StringComparison.Ordinal);
    }

    [Fact]
    public void DEF279_догон_событие_не_из_списка_отбрасывается_и_считается()
    {
        var rebuilt = PhoneOlder.Build(Body(Event(
            "{\"type\":\"system/message\",\"seq\":45,\"time\":1761770006000,\"data\":{\"text\":\"служебное\"}}")));

        var records = Records(rebuilt);

        Assert.Equal(0, records.GetArrayLength());
        Assert.Contains("dropped", rebuilt.Problem, StringComparison.Ordinal);
    }
}
