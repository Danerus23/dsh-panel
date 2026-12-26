using System.Net.Http;

namespace DshPanel.Server;

/// <summary>
/// Всё, что контроллер сервера спрашивает у СИСТЕМЫ: кто слушает порт, как выглядит командная
/// строка чужого процесса, жив ли он, отвечает ли порт отпечатком.
///
/// Одна дверь — не украшение, а условие проверяемости. Без неё нельзя доказать главное правило
/// шага: «без подтверждения встроенный сервер не гасится». С настоящим опросом такая проверка
/// либо искала бы на машине настоящий DSH (и зависела бы от того, что там сейчас запущено),
/// либо гасила бы живой процесс.
///
/// Приметы владения при этом проверяются на НАСТОЯЩИХ командных строках: они записаны
/// в тестах дословно (см. <c>DiscoveryTests</c>), а подменяется только источник фактов.
/// </summary>
public sealed record ServerProbe(
    Func<int, int> ListenerPid,
    Func<IReadOnlyList<PortTable.Listener>?> Listeners,
    Func<int, string> CommandLine,
    Func<int, string> ProcessName,
    Func<int, long> StartTicks,
    Func<int, bool> AnswersFingerprint)
{
    /// <summary>
    /// Жив ли процесс — тремя ответами (<see cref="ProcessFacts.Liveness"/>). Отдельным свойством,
    /// а не седьмым доводом записи: нужно оно ровно одному делу — уборке МЁРТВЫХ замков движка,
    /// и там важна разница между «мёртв» и «не смог узнать». По умолчанию — настоящая проверка;
    /// проверки подставляют свой ответ.
    /// </summary>
    public Func<int, ProcessFacts.Liveness> Liveness { get; init; } = ProcessFacts.LivenessOf;

    /// <summary>Настоящие источники: таблица портов, сведения о процессе и HTTP-отпечаток.</summary>
    public static ServerProbe System() => new(
        PortTable.GetListenerPid,
        PortTable.ListListeners,
        ProcessFacts.CommandLine,
        ProcessFacts.Name,
        ProcessFacts.StartTicks,
        ServerDiscovery.AnswersFingerprint);
}

/// <summary>Что нашла разведка. Пустой список и «посмотреть не удалось» — РАЗНЫЕ ответы.</summary>
public readonly record struct DiscoveryResult(bool TableReadable, IReadOnlyList<FoundServer> Found)
{
    public static DiscoveryResult Unreadable => new(false, Array.Empty<FoundServer>());

    public static DiscoveryResult Nothing => new(true, Array.Empty<FoundServer>());

    /// <summary>
    /// Есть ли находка. Через образец, а не через <c>Found.Count</c>: у значения по умолчанию
    /// (<c>default(DiscoveryResult)</c>, а именно так строится модель окна без разведки) список
    /// равен <c>null</c>. Обнаружено тестом: окно падало при первом же обращении к предложению
    /// встроиться — то есть в самом обычном случае «разведки ещё не было».
    /// </summary>
    public bool Any => Found is { Count: > 0 };

    /// <summary>Первая находка (порядок задаёт сама разведка) или <c>null</c>.</summary>
    public FoundServer? First => Found is { Count: > 0 } list ? list[0] : null;

    public int Count => Found?.Count ?? 0;
}

/// <summary>
/// Разведка: найти работающий сервер DSH, который панель НЕ поднимала.
///
/// Это первый шаг встраивания (решение владельца 24.09.2026, порядок — после этапа 3): панель
/// обязана обнаружить уже запущенный сервер, показать его человеку и спросить, встроиться ли.
/// Главный случай здесь — порт владельца 3080, на котором стоит его живой DSH: для разведки
/// это НЕ запрет (запрещён только ЗАПУСК на этом порту, <see cref="ServerDecisions.IsAllowedPort"/>),
/// а самый ожидаемый ответ.
///
/// Порядок проверок выбран по цене, и это существенно: сначала таблица портов (один вызов),
/// потом командная строка процесса (быстро, без сети) и только в самом конце HTTP-отпечаток —
/// и лишь у тех процессов, чья командная строка уже похожа на движок DSH. Спрашивать отпечаток
/// у всех слушающих программ было бы и медленно, и грубо.
/// </summary>
public static class ServerDiscovery
{
    /// <summary>
    /// Найти все серверы DSH среди слушающих портов.
    /// </summary>
    /// <param name="excludePids">
    /// Процессы, которые панель не предлагает: свой собственный сервер (она за него и так
    /// отвечает) и сервер, в который она уже встроена. Без этого панель предлагала бы
    /// встроиться в то, чем уже управляет.
    /// </param>
    /// <param name="ownEngineDir">
    /// СВОЯ ПАПКА ДВИЖКА (этап E3). Не пусто — найденный сервер, поднятый из неё, помечается
    /// <see cref="FoundServer.OwnVersion"/>: это **наш** движок (например старая версия, пережившая
    /// обновление), и говорить о нём словами «поднят не панелью» было бы неправдой.
    /// Пусто — приметы нет, и все находки остаются «чужими»: прогон без права на файлы панели
    /// своего движка не ставит вовсе.
    /// </param>
    public static DiscoveryResult Find(
        ServerProbe probe,
        IReadOnlySet<int>? excludePids = null,
        string? ownEngineDir = null)
    {
        ArgumentNullException.ThrowIfNull(probe);

        var listeners = probe.Listeners();
        if (listeners is null) return DiscoveryResult.Unreadable;

        var found = new List<FoundServer>();

        foreach (var listener in listeners)
        {
            if (listener.Pid <= 0 || listener.Port <= 0) continue;
            if (excludePids is not null && excludePids.Contains(listener.Pid)) continue;

            var commandLine = probe.CommandLine(listener.Pid);
            var name = probe.ProcessName(listener.Pid);

            // Сначала — то, что не стоит сети. Так отсеиваются все чужие программы машины.
            if (!ProcessFacts.IsNodeImage(name, commandLine)) continue;
            if (!ServerDecisions.LooksLikeDshCommandLine(commandLine, listener.Port)) continue;

            // И только теперь — решающий признак: отпечаток сервера DSH на этом порту.
            var facts = new DshProcessFacts(
                ListenerAlive: true,
                IsNode: true,
                CommandLine: commandLine,
                FingerprintMatched: probe.AnswersFingerprint(listener.Port));

            if (!ServerDecisions.LooksLikeDshProcess(facts, listener.Port)) continue;

            // Чей это движок: наш (из своей папки) или человека. Путь берётся из той же
            // командной строки, что уже прочитана, — второго разбора здесь не заводится.
            var engineBin = OwnEngine.BinPathFromCommandLine(commandLine);
            var ownVersion = OwnEngine.VersionFolder(engineBin, ownEngineDir);

            found.Add(new FoundServer(listener.Port, listener.Pid, name, engineBin, ownVersion));
        }

        // Порядок по порту — чтобы предложение не зависело от порядка строк в таблице портов:
        // «предложили то, что нашлось первым» — это не решение, а случайность.
        found.Sort((left, right) => left.Port.CompareTo(right.Port));
        return new DiscoveryResult(true, found);
    }

    /// <summary>
    /// Что ответил порт по ГОТОВОЙ ссылке. Единственное место, где это измеряется сетью; решение
    /// «годится ли» принимает чистая функция <see cref="EntryLinkDecisions.Accepts"/>.
    ///
    /// **Редиректы НЕ разворачиваются** (<c>AllowAutoRedirect = false</c>) намеренно: живой сервер
    /// отвечает на ссылку с токеном кодом <b>303 SeeOther</b>, и разверни мы его — проверка уехала бы
    /// по адресу из <c>Location</c>, то есть «годность» зависела бы от чужого ответа. Замер
    /// на работающем сервере владельца 27.09.2026.
    ///
    /// Cookie читается из заголовков, а тело не скачивается вовсе (<c>ResponseHeadersRead</c>):
    /// панели нужен только факт «токен принят», а не страница входа.
    /// </summary>
    public static LinkProbe ProbeLink(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return LinkProbe.Failed2;

        try
        {
            using var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(2) };

            using var response = client
                .GetAsync(url, HttpCompletionOption.ResponseHeadersRead)
                .GetAwaiter().GetResult();

            var setCookie = response.Headers.TryGetValues("Set-Cookie", out var values)
                            && values.Any(value => !string.IsNullOrWhiteSpace(value));

            return LinkProbe.Answer((int)response.StatusCode, setCookie);
        }
        catch
        {
            // Не ответил — значит и открывать нечего: молчание это не «работает».
            return LinkProbe.Failed2;
        }
    }

    /// <summary>
    /// СКОЛЬКО ЖДАТЬ ОТВЕТА НА ЗАПРОС ОТПЕЧАТКА, — жёсткий предел на один запрос, а не на весь прогон.
    ///
    /// **Зачем таймаут у самой пробы.** Порт может принять соединение и молчать (зависшая программа,
    /// чужая служба, недоподнятый движок). Без предела ожидание ответа на `GET /` бросало бы работу
    /// панели в бесконечное ожидание; с ним молчание — это честное «не DSH» за две секунды, и
    /// `--server-selftest` на неотвечающем сервере кончается отказом, а не висит. Замер разведки
    /// 19.12.2026: на 0.3.0 без опознания нового отпечатка selftest ждал 480 с — именно потому, что
    /// ждал ОТВЕТА, которого не признавал; сам запрос ограничен был и тогда.
    /// </summary>
    public static readonly TimeSpan FingerprintTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Ответил ли на порту сервер DSH. Единственный признак владения, который у нас есть,
    /// и он же — то, по чему панель отличает свой сервер от чужой программы на порту.
    ///
    /// Ошибка сети означает «не ответил», а не «наверное, наш»: молчание — не подтверждение.
    /// Ждём не дольше <see cref="FingerprintTimeout"/>; собственный таймаут вызывающего — только короче.
    /// </summary>
    public static bool AnswersFingerprint(int port) => AnswersFingerprint(port, FingerprintTimeout);

    /// <summary>
    /// Тот же вопрос с явным сроком ожидания (проверки дают короткий срок, чтобы не ждать две секунды).
    /// Срок больше <see cref="FingerprintTimeout"/> не даётся: предел — часть ответа, а не пожелание.
    /// </summary>
    public static bool AnswersFingerprint(int port, TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero) timeout = FingerprintTimeout;
        if (timeout > FingerprintTimeout) timeout = FingerprintTimeout;

        try
        {
            using var handler = new HttpClientHandler { UseProxy = false };
            using var client = new HttpClient(handler) { Timeout = timeout };

            using var response = client
                .GetAsync($"http://127.0.0.1:{port}/", HttpCompletionOption.ResponseContentRead)
                .GetAwaiter().GetResult();

            var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return ServerDecisions.LooksLikeDshWeb((int)response.StatusCode, body);
        }
        catch
        {
            // Не ответил — значит и не сервер: молчание это не «работает».
            return false;
        }
    }
}
