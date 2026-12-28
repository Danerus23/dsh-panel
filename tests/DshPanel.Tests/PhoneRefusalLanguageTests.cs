using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using DshPanel.Isolation;
using DshPanel.Localization;
using DshPanel.Server;
using DshPanel.Shell;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// DEF-075: ОТКАЗЫ S1/S2 И ОБЩЕЙ ВЕТКИ — НА ЯЗЫКЕ ТЕЛЕФОНА, А НЕ ПАНЕЛИ.
///
/// **От какого случая.** Двери S1/S2 собирали слова через <c>Loc.T</c> — язык панели, — хотя
/// контракт S1/S2 §2.0 требует языка телефона (<c>Accept-Language</c>). Китайский телефон получал
/// русские отказы 401/403/502/400/429, а правильно отвечали только пять дверей S3 (записи).
///
/// **Что теперь.** Каждая дверь списка реестра (<see cref="PhoneGate"/>) берёт язык у ЗАПРОСА:
/// <c>Language(request)</c> = <see cref="PhoneGateLanguages.For"/>, и слова — <c>Loc.TIn(language,
/// nameof(PanelStrings.…))</c>. Коды, лимиты и работа auth не изменены — только язык слов.
///
/// **Что доказывается.** Один и тот же отказ при <c>Accept-Language</c> ru/en/zh приходит на своём
/// языке (сверка с <see cref="Loc.TIn"/>), а не одним и тем же панельным: 401 всех семи дверей,
/// 502 общей ветки (движок молчит), 403 запрещённого имени, 502 живого потока и списка без движка,
/// 400 живого потока с плохим адресом, а также JSON-сообщения S2 — на языке телефона.
///
/// **Мутация H7** «вернуть Loc.T (язык панели)» — хотя бы в одной двери — красная: ответ на zh
/// перестаёт совпадать с <see cref="Loc.TIn"/>("zh", …) (у ru/en/zh тексты разные).
/// </summary>
public sealed class PhoneRefusalLanguageTests
{
    private static readonly string[] Languages = { "ru", "en", "zh" };

    /// <summary>Минимальный стенд: петля на свободном порту, свой временный корень, подставной движок.</summary>
    private sealed class Stand : IDisposable
    {
        private readonly string _root;
        private readonly List<string> _log = new();

        public Stand(PhoneEventDoors? events = null, PhoneFollowDoors? follow = null)
        {
            _root = PanelTestStand.TempDir();
            var paths = AppPaths.Under(_root);
            Port = FreeLoopbackPort();

            var doors = new PhoneGateDoors(
                () => "127.0.0.1",
                Port,
                (_, _) => Reply,
                PhonePassFiles.Under(paths, line => { lock (_log) _log.Add(line); }),
                events ?? new PhoneBrowserTests.FakeEvents().Doors,
                () => new DateTimeOffset(2026, 10, 12, 12, 0, 0, TimeSpan.Zero),
                line => { lock (_log) _log.Add(line); },
                _ => { },
                Follow: follow);

            Gate = new PhoneGate(doors, () => true, humanLaunch: true, RunContext.Create(RunRequest.Owner()));
            Http = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
            {
                BaseAddress = new Uri("http://127.0.0.1:" + Port + "/"),
                Timeout = TimeSpan.FromSeconds(20),
            };
        }

        public int Port { get; }

        public PhoneGate Gate { get; }

        public HttpClient Http { get; }

        /// <summary>Что отвечает подставной движок (проверка меняет это перед вызовом).</summary>
        public PhoneEngineAnswer Reply { get; set; } =
            new(200, "{\"type\":\"server-response\",\"result\":{\"ok\":true}}");

        public void Dispose()
        {
            Gate.Dispose();
            Http.Dispose();
            PanelTestStand.RemoveTemp(_root);
        }
    }

    private static int FreeLoopbackPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            Assert.False(PhoneGate.PortForbidden(port));
            return port;
        }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>Открыть калитку и дождаться, что встала (порт мог на миг занять сосед).</summary>
    private static bool Started(Stand stand)
    {
        var until = DateTime.UtcNow.AddSeconds(10);

        while (true)
        {
            var start = stand.Gate.Start();

            if (start.Opened) return true;
            if (start.ReasonKey != PanelStrings.PhoneGatePortBusyFormat) return false;
            if (DateTime.UtcNow >= until) return false;

            System.Threading.Thread.Sleep(25);
        }
    }

    /// <summary>Сопрячь по-настоящему: код, POST /pair, cookie. Возвращает значение cookie.</summary>
    private static async Task<string> Pair(Stand stand)
    {
        var code = stand.Gate.IssueCode();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/pair")
        {
            Content = new StringContent("{\"code\":\"" + code + "\"}", Encoding.UTF8, "application/json"),
        };

        using var response = await stand.Http.SendAsync(request);

        Assert.Equal(200, (int)response.StatusCode);

        var setCookie = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? string.Join("; ", values)
            : null;

        Assert.NotNull(setCookie);
        return PhoneGate.CookieValueOf(setCookie!);
    }

    private static async Task<(int Status, string Body)> Send(
        Stand stand,
        HttpMethod method,
        string path,
        string? cookie = null,
        string? language = null,
        string? json = null)
    {
        using var request = new HttpRequestMessage(method, path);

        if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        if (cookie is not null) request.Headers.TryAddWithoutValidation("Cookie", PhoneGate.CookieName + "=" + cookie);
        if (language is not null) request.Headers.TryAddWithoutValidation("Accept-Language", language);

        using var response = await stand.Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();

        return ((int)response.StatusCode, text);
    }

    private static string Word(string language, string key, params object[] args) =>
        Loc.TIn(language, key, args);

    /// <summary>
    /// 401 КАЖДОЙ ДВЕРИ S1/S2 И ОБЩЕЙ ВЕТКИ — НА ЯЗЫКЕ ТЕЛЕФОНА (ru/en/zh).
    ///
    /// Двери: Question (<c>/question</c>), PhoneQuestion (<c>/api/phone/question</c>), SessionsList
    /// (<c>/api/phone/sessions</c>), ListLive (<c>/api/phone/list/live</c>), Live
    /// (<c>/api/phone/live</c>) и общая ветка Api (<c>/api/session/list</c>, <c>/api/session/page</c>).
    /// Один и тот же отказ приходит на трёх языках РАЗНЫМИ словами — значит язык берётся у запроса,
    /// а не у панели. Ни один код/лимит не тронут: отказ всё тот же 401.
    /// </summary>
    [Fact]
    public async Task DEF075_отказ_401_всех_дверей_S1_S2_на_языке_телефона()
    {
        using var stand = new Stand();

        Assert.True(Started(stand));

        var doors = new[]
        {
            (HttpMethod.Get, "/question"),
            (HttpMethod.Get, "/api/phone/question"),
            (HttpMethod.Get, "/api/phone/sessions"),
            (HttpMethod.Get, "/api/phone/list/live"),
            (HttpMethod.Get, "/api/phone/live?session=session-1"),
            (HttpMethod.Post, "/api/session/list"),
            (HttpMethod.Post, "/api/session/page"),
        };

        foreach (var (method, path) in doors)
        {
            var answers = new HashSet<string>(StringComparer.Ordinal);

            foreach (var language in Languages)
            {
                var reply = await Send(stand, method, path, language: language);

                Assert.True(reply.Status == 401, $"{path} [{language}]: {reply.Status} вместо 401 — {reply.Body}");

                var words = Word(language, nameof(PanelStrings.PhoneGateUnauthorized));

                Assert.Contains(words, reply.Body, StringComparison.Ordinal);

                // Язык панели не выдают за язык телефона: при zh/en ответ обязан отличаться от ru.
                if (language != "ru") Assert.DoesNotContain(Word("ru", nameof(PanelStrings.PhoneGateUnauthorized)), reply.Body, StringComparison.Ordinal);

                answers.Add(reply.Body);
            }

            Assert.True(answers.Count == 3, $"{path}: отказ не переведён — на ru/en/zh один и тот же текст");
        }
    }

    /// <summary>
    /// 502 ОБЩЕЙ ВЕТКИ И 403 ЗАПРЕЩЁННОГО ИМЕНИ — НА ЯЗЫКЕ ТЕЛЕФОНА.
    ///
    /// Движок молчит (Status 0, «нет входа») — <c>/api/session/page</c> и <c>/api/phone/sessions</c>
    /// отвечают 502 словами «движок молчит» на языке телефона (ru/en/zh). Имя вне белого списка
    /// (<c>session/rename</c>) — 403 словами отказа на языке телефона, без вызова движка.
    /// </summary>
    [Fact]
    public async Task DEF075_отказ_502_и_403_общей_ветки_на_языке_телефона()
    {
        using var stand = new Stand();

        Assert.True(Started(stand));

        var cookie = await Pair(stand);

        stand.Reply = PhoneEngineAnswer.Failed(Loc.T(PanelStrings.PhoneGateNoEngine));

        const string page = "{\"args\":{\"request\":{\"address\":{\"kind\":\"session\",\"sessionId\":\"s-1\"},\"throughSeq\":10}}}";

        foreach (var language in Languages)
        {
            var silent = Word(
                language,
                nameof(PanelStrings.PhoneGateEngineSilentFormat),
                Word(language, nameof(PanelStrings.PhoneGateNoEngine)));

            var older = await Send(stand, HttpMethod.Post, "/api/session/page", cookie, language, page);

            Assert.Equal(502, older.Status);
            Assert.Contains(silent, older.Body, StringComparison.Ordinal);

            var sessions = await Send(stand, HttpMethod.Get, "/api/phone/sessions", cookie, language);

            Assert.Equal(502, sessions.Status);
            Assert.Contains(silent, sessions.Body, StringComparison.Ordinal);

            // 403: имя вне белого списка — словами, на языке телефона, движок не зовётся.
            var refused = await Send(stand, HttpMethod.Post, "/api/session/rename", cookie, language, page);

            Assert.Equal(403, refused.Status);
            Assert.Contains(Word(language, nameof(PanelStrings.PhoneCallOutsideList)), refused.Body, StringComparison.Ordinal);
            Assert.Contains("session/rename", refused.Body, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// 502/400 ЖИВОГО ПОТОКА И СПИСКА БЕЗ ДВИЖКА + JSON-СООБЩЕНИЯ S2 — НА ЯЗЫКЕ ТЕЛЕФОНА.
    ///
    /// Live без двери потока — 502 «нет входа в движок»; Live с плохим адресом — 400 «сессия не
    /// названа»; ListLive без подписки на события — 502 тем же словом «нет входа в движок».
    /// S2-сообщения (<c>/question</c> и <c>/api/phone/question</c> без вопроса) — «вопроса сейчас нет»
    /// на языке телефона (ru/en/zh).
    /// </summary>
    [Fact]
    public async Task DEF075_отказ_502_400_потока_и_сообщения_S2_на_языке_телефона()
    {
        using (var stand = new Stand(follow: PhoneFollowDoors.None))
        {
            Assert.True(Started(stand));

            var cookie = await Pair(stand);

            foreach (var language in Languages)
            {
                var live = await Send(stand, HttpMethod.Get, "/api/phone/live?session=session-1", cookie, language);

                Assert.Equal(502, live.Status);
                Assert.Contains(Word(language, nameof(PanelStrings.PhoneEventNoEngine)), live.Body, StringComparison.Ordinal);

                var bad = await Send(stand, HttpMethod.Get, "/api/phone/live?session=bad%20session", cookie, language);

                Assert.Equal(400, bad.Status);
                Assert.Contains(Word(language, nameof(PanelStrings.PhoneWebSessionMissing)), bad.Body, StringComparison.Ordinal);

                // S2: вопроса нет — сообщение на языке телефона (и у старой, и у новой двери вопроса).
                foreach (var path in new[] { "/question", "/api/phone/question" })
                {
                    var none = await Send(stand, HttpMethod.Get, path, cookie, language);

                    Assert.Equal(200, none.Status);
                    Assert.Contains(Word(language, nameof(PanelStrings.PhoneGateNoQuestionNow)), none.Body, StringComparison.Ordinal);
                }
            }
        }

        using (var stand = new Stand(events: PhoneEventDoors.None))
        {
            Assert.True(Started(stand));

            var cookie = await Pair(stand);

            foreach (var language in Languages)
            {
                var listLive = await Send(stand, HttpMethod.Get, "/api/phone/list/live", cookie, language);

                Assert.Equal(502, listLive.Status);
                Assert.Contains(Word(language, nameof(PanelStrings.PhoneEventNoEngine)), listLive.Body, StringComparison.Ordinal);
            }
        }
    }
}
