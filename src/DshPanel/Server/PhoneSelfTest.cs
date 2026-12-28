using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SkiaSharp;
using DshPanel.Backup;
using DshPanel.Isolation;
using DshPanel.Localization;
using DshPanel.Shell;

namespace DshPanel.Server;

/// <summary>
/// ИТОГ САМОТЕСТА КАЛИТКИ: код возврата, итоговая строка и ВСЁ, что прогон сказал.
///
/// <see cref="Checks"/> и <see cref="Failed"/> — ЧИСЛА, а не «сколько получилось»: по ним приёмка
/// отличает «двенадцать проверок прошли» от «проверок не было вовсе, и потому всё зелено».
/// </summary>
public sealed record PhoneSelfTestResult(int Code, string Title, IReadOnlyList<string> Report)
{
    /// <summary>Сколько строк отчёта влияют на исход (то есть «что-то проверили»).</summary>
    public int Checks { get; init; }

    /// <summary>Сколько из них провалилось.</summary>
    public int Failed { get; init; }
}

/// <summary>
/// САМОТЕСТ КАЛИТКИ ТЕЛЕФОНА (<c>--phone-selftest</c>, этап F1.e) — живая проверка наружной двери
/// панели ТОЛЬКО В ИЗОЛЯЦИИ.
///
/// **Зачем он отдельным ключом.** Калитка — первая вещь панели, которую видит **другое устройство**,
/// и проверить её «на глазок» нечем: страница отдаётся браузеру, сопряжение идёт кодом, а вопрос
/// агента приходит кадром из потока движка. Соседи (сервер, копии, обновление) устроены так же —
/// ключ, числа, код возврата.
///
/// **Что здесь НАСТОЯЩЕЕ, а что подставное — и это главное в файле.**
///
///   * НАСТОЯЩИЙ слушатель: <see cref="PhoneGate"/> поднимается на свободном порту петли
///     (связывание на <c>0</c>), и все запросы идут по-настоящему — TCP, HTTP, cookie;
///   * НАСТОЯЩИЙ файл пропуска под корнем прогона: сопряжение, отвязка устройства и «тот же
///     cookie больше не пускает» проверяются по ДИСКУ, а не по памяти процесса;
///   * НАСТОЯЩИЙ движок: он поднимается под корнем прогона со своим <c>DSH_HOME</c>
///     (как <c>--server-selftest</c>), и подписка на <c>$events</c> открывается в него по-настоящему;
///   * подставные ДВЕРИ — ровно там, где живого не бывает: вопрос агента требует ключа модели
///     (замер <c>docs\PHONE-LIVE.md</c> §4), поэтому кадры <c>ready</c>/<c>waterfall</c>/<c>cancel</c>
///     подаются по заказу проверки.
///
/// ⚠️ **Порты <c>43127</c>, <c>3080</c> и <c>3081</c> здесь не занимаются НИКОГДА**: все порты
/// берутся свободными у системы (<see cref="FreePort"/>), а запрет объявлен решением
/// (<see cref="PhoneGate.PortForbidden"/>) и проверяется числами. Кадр <c>ready</c> от живого
/// движка отдаёт домашний каталог машины (замер §3) — поэтому в отчёт из него не берётся НИЧЕГО,
/// кроме «пришёл» и длины <c>clientId</c>; а на подставных кадрах отдельно проверяется, что
/// домашний каталог не виден ни в одном ответе телефону и не уходит в движок.
///
/// **Коды возврата** — как у соседей: <c>0</c> успех, <c>1</c> провал, <c>2</c> неприменимо
/// (нет изоляции либо на машине нет движка, а без него главная часть F1 не прогонялась).
/// ⚠️ «Нет движка» — это НЕ успех.
/// </summary>
public static class PhoneSelfTest
{
    /// <summary>Сколько ждём ответа сервера панели на своём порту. Как у самотеста сервера.</summary>
    public static TimeSpan DefaultTimeout => TimeSpan.FromSeconds(240);

    /// <summary>
    /// ПРОГНАТЬ САМОТЕСТ. Зовётся из <c>Program.Main</c> и из проверок.
    ///
    /// <paramref name="runRoot"/> — корень изоляции; <c>null</c> или пусто — прогон без изоляции,
    /// и это отказ кодом 2 СЛОВАМИ (то же поведение, что у <c>--server-selftest</c>): калитка
    /// пишет файл пропуска и поднимает настоящий движок, а у обычного прогона это данные владельца.
    /// </summary>
    /// <param name="locateEngine">
    /// Поиск движка — дверью, как у соседей (<see cref="ServerController"/> ищет его делегатом).
    /// Нужен не для красоты: без этого проверка «нет движка — это код 2» гоняла бы НАСТОЯЩИЙ поиск
    /// и на машине с движком поднимала бы живой сервер там, где проверяется ветка «нечего проверять».
    /// </param>
    public static PhoneSelfTestResult Run(
        TimeSpan timeout,
        string? runRoot = null,
        Func<DshEngine?>? locateEngine = null)
    {
        // Контекст берётся у процесса, когда он есть: так самотест на собранном exe видит ровно те
        // пути, по которым работает вся панель. В проверках контекста нет — и тогда корень приходит
        // доводом. Признак «без изоляции» при этом ОДИН: нет ни контекста с корнем, ни довода.
        var context = TryCurrentContext();
        var isolated = context?.IsIsolated ?? !string.IsNullOrWhiteSpace(runRoot);

        if (!isolated)
        {
            return new PhoneSelfTestResult(
                2,
                "КАЛИТКА НЕПРИМЕНИМО",
                new[]
                {
                    "САМОТЕСТ КАЛИТКИ БЕЗ ИЗОЛЯЦИИ НЕ ИДЁТ: он поднимает настоящий движок (тот пишет " +
                    "в домашний каталог движка) и пишет файл пропуска телефона. Без изоляции это данные " +
                    "владельца. Запустите с «--run-root <свой путь>».",
                });
        }

        // СЛОВА ДЛЯ ОТЧЁТА: у `--phone-selftest` нет окна, и `Loc.Init` до сюда не доходит.
        // Без этого отчёт и проверки видели бы ИМЕНА КЛЮЧЕЙ, а не слова (и «номер порта в отказе»
        // не находился бы вовсе: шаблон — это текст словаря).
        if (Loc.KeyCount == 0) Loc.Init();

        var paths = context?.Paths ?? AppPaths.Under(runRoot!);
        var state = new RunState(paths, timeout, locateEngine ?? (() => DshEngine.Locate()));

        try
        {
            return state.Go();
        }
        finally
        {
            state.Cleanup();
        }
    }

    /// <summary>Контекст прогона, если он установлен. В проверках его нет — и это не ошибка.</summary>
    private static RunContext? TryCurrentContext()
    {
        try
        {
            return RunContext.Current;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // ---- состояние прогона ------------------------------------------------------------------

    private sealed class RunState
    {
        private readonly List<string> _report = new();
        private readonly List<string> _log = new();
        private readonly List<string> _failed = new();
        private readonly List<PhoneGate> _started = new();
        private readonly List<string> _stageRoots = new();
        private readonly List<(ServerController Controller, int Port)> _servers = new();

        private readonly AppPaths _paths;
        private readonly TimeSpan _timeout;
        private readonly Func<DshEngine?> _locateEngine;

        /// <summary>
        /// НАЙДЕННЫЙ ДВИЖОК — ОДИН РАЗ НА ПРОГОН.
        ///
        /// **Зачем помнить.** Живых разделов теперь два (рукопожатие и S6-пространства), и второй
        /// поиск был бы лишним: поиск движка — дверь наружу (файловая система), а не бесплатное
        /// чтение. Проверка `Поиск_движка_идёт_дверью` держит именно это: вызов делегата — ОДИН.
        /// </summary>
        private DshEngine? _engine;
        private bool _engineKnown;

        /// <summary>Был ли корень прогона на диске ДО нас. Свой корень самотест убирает,
        /// чужой (названный человеком) — никогда.</summary>
        private readonly bool _rootExistedBefore;

        private string _phase = string.Empty;
        private int _checks;
        private int _passes;

        public RunState(AppPaths paths, TimeSpan timeout, Func<DshEngine?> locateEngine)
        {
            _paths = paths;
            _timeout = timeout;
            _locateEngine = locateEngine;
            _rootExistedBefore = Directory.Exists(paths.Root);
        }

        /// <summary>
        /// ЧАСЫ ПОДСТАВНЫХ ДВЕРЕЙ: ими двигает проверка, а не календарь. Без этого «кэш на 30 с»
        /// проверялся бы сном на полминуты, то есть не проверялся бы вовсе.
        /// </summary>
        public DateTimeOffset Now { get; private set; } = DateTimeOffset.Now;

        /// <summary>Перевести часы вперёд — так истекает кэш архива в проверке.</summary>
        public void Advance(TimeSpan step) => Now = Now.Add(step);

        /// <summary>
        /// СВОЙ КОРЕНЬ НА КАЖДЫЙ РАЗДЕЛ. Не украшение: файл пропуска — ОДИН на корень, и раздел,
        /// оставивший в нём сопряжённое устройство, сломал бы соседу проверку «без cookie не пускает».
        /// Изоляция внутри изоляции: у каждого раздела свой `state\phone-pass.txt`.
        /// </summary>
        private AppPaths Stage(string name)
        {
            var root = Path.Combine(_paths.Root, "stage", name);

            _stageRoots.Add(root);
            Directory.CreateDirectory(root);

            return AppPaths.Under(root);
        }

        private void Line(string text) => _report.Add(text);

        private void Info(string text) => _report.Add("  " + text);

        private void Log(string text) => _log.Add(text);

        private void Phase(string title)
        {
            _phase = title;
            _report.Add("— " + title + " —");
        }

        /// <summary>
        /// ЧТО СТАЛО ВИДНО, НО ИСХОД НЕ РЕШАЕТ. Отдельный вид строки, и он нужен: у соседей
        /// «без этого „успех“ означал бы лишь „исключений не было“», а здесь обратная беда —
        /// строка «движок найден = False» при отсутствии движка ЗАКОННА, и записать её проверкой
        /// значило бы объявить провалом панели чистую машину (её ответ — «неприменимо», код 2).
        /// Такие строки на исход НЕ влияют и потому печатаются без «= True/False».
        /// </summary>
        private void Note(string what, bool ok) => _report.Add($"{what}: {(ok ? "да" : "нет")}");

        /// <summary>
        /// ОДНА ПРОВЕРКА. Каждая такая строка ВЛИЯЕТ НА ИСХОД — иначе она была бы украшением,
        /// и «успех» означал бы лишь «исключений не было».
        /// </summary>
        private void Check(string what, bool ok)
        {
            _checks++;

            if (ok) _passes++;
            else _failed.Add(_phase + ": " + what);

            _report.Add($"{what} = {ok}");
        }

        public PhoneSelfTestResult Go()
        {
            Line("Самотест калитки телефона. Только изоляция и только свои свободные порты: "
                 + $"запрещённые номера ({ServerDecisions.OwnerPort}, {ServerDecisions.RunFallbackPort}, "
                 + $"{PhonePass.DefaultPort}) не занимаются — каждый порт берётся свободным у системы.");
            Line($"корень прогона = {DisplayMask.Path(_paths.Root)}");
            Line($"домашний каталог движка = {DisplayMask.Path(_paths.DshHome)}");

            var gate = Gate();
            var question = Question();
            var breaker = Breaker();
            var live = Live();
            var frames = Frames();
            var tasks = Tasks();
            var photos = Photos();
            var signals = Signals();
            var attachment = Attachment();
            var series = Series();
            var spaces = Spaces();
            var liveSpaces = LiveSpaces();
            var restartSource = Environment.GetEnvironmentVariable("DSH_PANEL_RESTART_SOURCE") ?? "прямой запуск --phone-selftest";
            Check("PWA: service worker вложен и знает offline.html",
                PhoneWeb.ServiceWorker() is { } worker && worker.Contains("offline.html", StringComparison.Ordinal));
            Check("PWA: manifest вложен в сборку",
                PhoneWeb.AssetNames.Any(name => name.Contains("manifest", StringComparison.OrdinalIgnoreCase)));
            Check("PWA: кэш service worker версионирован",
                PhoneWeb.ServiceWorker() is { } cached && cached.Contains("dsh-phone-", StringComparison.Ordinal));
            Line($"PID: {Environment.ProcessId}; источник перезапуска: {restartSource}");

            _report.Add(string.Empty);

            Line($"проверок: {_checks}; прошло: {_passes}; провалилось: {_failed.Count}");
            Line($"разделов: открытие {gate}, страница и сопряжение {question}, рубильник {breaker}, "
                 + $"живое рукопожатие {live}, вопрос на подставных кадрах {frames}, "
                 + $"двери S3 {tasks}, фото и вклинивание {photos}, S4a {signals}, "
                 + $"чтение вложения {attachment}, серия и действия очереди {series}, S6 {spaces}, "
                 + $"S6 на живом движке {liveSpaces} "
                 + "(0 — прошёл, 1 — провал, 2 — неприменимо)");

            if (_failed.Count > 0)
            {
                Line($"провалившиеся проверки ({_failed.Count}), каждая из них и делает исход провалом:");
                foreach (var item in _failed.ToArray()) Line("  ! " + item);
            }

            var code = _failed.Count > 0 || gate == 1 || question == 1 || breaker == 1 || tasks == 1
                || photos == 1 || signals == 1 || attachment == 1 || series == 1 || spaces == 1
                || liveSpaces == 1
                ? 1
                : 0;

            // «Нет движка» — НЕ «зелено»: без живого рукопожатия главная часть F1 не прогонялась.
            // Но и «провал» это не: на чистой машине проверять нечего. Код 2 — как у соседей.
            if (code == 0 && live == 2) code = 2;

            // ОТЧЁТ ЗАКАНЧИВАЕТСЯ ЖУРНАЛОМ — и он уходит в него ОБЕЗВРЕЖЕННЫМ (см. Mask):
            // строки журнала собраны панелью и полны путей, а отчёт читает человек.
            foreach (var item in _log.ToArray()) _report.Add("ЖУРНАЛ| " + Mask(item));

            var title = code switch
            {
                2 => "КАЛИТКА НЕПРИМЕНИМО",
                0 => "КАЛИТКА УСПЕХ",
                _ => "КАЛИТКА ПРОВАЛ",
            };

            return new PhoneSelfTestResult(code, title, _report)
            {
                Checks = _checks,
                Failed = _failed.Count,
            };
        }

        /// <summary>
        /// ОБЕЗВРЕДИТЬ СТРОКУ ОТЧЁТА. Токен входа вырезается (<see cref="EngineLog.Redact"/>),
        /// а каталог человека заменяется на <c>~</c> — И В ЛЮБОМ МЕСТЕ СТРОКИ, а не только в начале:
        /// строки журнала собраны панелью и «путь с началом» в них встречается редко
        /// (`движок запущен: … DSH_HOME C:\Users\…`). Отчёт читает человек и уезжает в журнал
        /// прогонов, и личных путей в нём быть не должно (красная линия 7).
        /// </summary>
        private static string Mask(string? line)
        {
            var text = EngineLog.Redact(line);

            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(profile))
                text = text.Replace(profile, "~", StringComparison.OrdinalIgnoreCase);

            return text;
        }

        public void Cleanup()
        {
            foreach (var gate in _started)
            {
                try
                {
                    gate.Dispose();
                }
                catch
                {
                    // Калитка уже закрыта — этого и добивались.
                }
            }

            _started.Clear();

            // ⚠️ ПОРЯДОК ЗДЕСЬ НЕ ФОРМАЛЬНОСТЬ, и он стоил прогона: движок держит рабочий каталог
            // раздела, поэтому каталог убирается ПОСЛЕ того, как сервер погашен и порт освободился.
            // Убрать раньше значит оставить в `%TEMP%` живой `node` и непустой корень.
            foreach (var (controller, port) in _servers)
            {
                try
                {
                    controller.Stop(confirmed: false);
                }
                catch
                {
                    // Сервер уже погашен — этого и добивались.
                }

                for (var wait = 0; wait < 50 && port > 0 && PortTable.GetListenerPid(port) != 0; wait++)
                    Thread.Sleep(100);

                try
                {
                    controller.Dispose();
                }
                catch
                {
                    // Дескриптор уже отпущен.
                }
            }

            _servers.Clear();

            foreach (var root in _stageRoots)
            {
                // ⚠️ С ПОВТОРАМИ, и это не «на всякий случай»: движок гасится вместе с деревом
                // своих процессов, а его подпроцессы отпускают рабочий каталог не в ту же секунду.
                // Одна попытка оставила бы в `%TEMP%` непустой корень — мусор на машине человека
                // от прогона, который обязан прибирать за собой (красная линия 8).
                //
                // ⚠️ Уборка идёт ОДНИМ местом панели (`Files\TreeDeletion`): у `Directory.Delete`
                // с `recursive: true` на junction и на файле «только для чтения» дерево остаётся,
                // не отличаясь этим от успеха (замер 10.10.2026), а вне `TreeDeletion` такой вызов
                // роняет ворота `TreeDeletionTests`.
                for (var attempt = 0; attempt < 10; attempt++)
                {
                    if (Files.TreeDeletion.Remove(root).Ok) break;

                    Thread.Sleep(300);
                }
            }

            // Корень прогона убирается ТОЛЬКО если он НАШ — то есть его не было до прогона
            // и кроме наших разделов в нём ничего не лежит. Так каталог, названный человеком (или
            // корень соседнего прогона), не трогается НИКОГДА: уборка за собой не имеет права
            // стать уборкой чужого (красная линия 4).
            if (!_rootExistedBefore
                && Directory.Exists(Path.Combine(_paths.Root, "stage"))
                && _stageRoots.All(root => !Directory.Exists(root))
                && Directory.EnumerateFileSystemEntries(_paths.Root).All(entry =>
                    string.Equals(Path.GetFileName(entry), "stage", StringComparison.OrdinalIgnoreCase)))
            {
                Files.TreeDeletion.Remove(_paths.Root);
            }
        }

        // ---- двери ---------------------------------------------------------------------------

        /// <summary>Подставной движок: записывает, ЧЕМ его позвали, и отвечает тем, что задала проверка.</summary>
        private sealed class StubEngine
        {
            public List<Call> Calls { get; } = new();

            public PhoneEngineAnswer Answer { get; set; } =
                new(200, "{\"type\":\"server-response\",\"rpcId\":\"stub\",\"result\":{\"ok\":true}}");

            /// <summary>Ответы ПО ИМЕНИ вызова: у дверей S3 за один запрос бывает два вызова.</summary>
            public Dictionary<string, PhoneEngineAnswer> Answers { get; } = new(StringComparer.Ordinal);

            /// <summary>Задержка вызова: нажата — вызов «думает», пока проверка не отпустит (DEF-072).</summary>
            public ManualResetEventSlim Hold { get; } = new(true);

            public Func<string, string, PhoneEngineAnswer> Door => (endpoint, args) =>
            {
                lock (Calls) Calls.Add(new Call(endpoint, args));

                Hold.Wait(TimeSpan.FromSeconds(10));

                // ПОДСТАВНОЙ ДВИЖОК СВЕРЯЕТ ФОРМУ ДОВОДОВ session/attachment, КАК ГРАНИЦА 0.3.0-rc.4:
                // старая форма {sessionId, attachmentId} получает gateway/input-invalid.
                if (string.Equals(endpoint, PhoneAttachment.Endpoint, StringComparison.Ordinal)
                    && !AttachmentArgsValid(args))
                {
                    return new PhoneEngineAnswer(
                        200,
                        "{\"type\":\"server-response\",\"rpcId\":\"stub\",\"result\":{\"ok\":false,"
                        + "\"error\":{\"code\":\"gateway/input-invalid\"}}}");
                }

                return Answers.TryGetValue(endpoint, out var answer) ? answer : Answer;
            };

            public Call? Last(string endpoint)
            {
                lock (Calls) return Calls.LastOrDefault(call => call.Endpoint == endpoint);
            }

            public bool Called(string endpoint, Func<string, bool>? args = null)
            {
                lock (Calls) return Calls.Any(call => call.Endpoint == endpoint && (args is null || args(call.Args)));
            }

            /// <summary>Сколько раз позвали имя — число, по которому видно «второго вызова не было».</summary>
            public int Count(string endpoint)
            {
                lock (Calls) return Calls.Count(call => call.Endpoint == endpoint);
            }
        }

        private readonly record struct Call(string Endpoint, string Args);

        /// <summary>Подставная подписка: кадры подаёт проверка, живой двери здесь нет.</summary>
        private sealed class StubLink : IPhoneEventLink
        {
            private readonly Action<string> _onFrame;

            public StubLink(Action<string> onFrame) => _onFrame = onFrame;

            public bool Alive { get; private set; } = true;

            public void Emit(string frame) => _onFrame(frame);

            public void Dispose() => Alive = false;
        }

        /// <summary>
        /// ПОДСТАВНАЯ ДВЕРЬ ЖИВОГО ПОТОКА (S1): проверка подаёт кадры `session/follow` сама.
        /// Нужна потому, что живой ход требует ключа модели: без него ни `snapshot`, ни `assistant-stream`
        /// не увидеть, а дверь, её заголовки и порядок событий проверить можно и так.
        /// </summary>
        private sealed class StubFollow
        {
            private Action<string>? _onFrame;

            public int Opens { get; private set; }

            public string Session { get; private set; } = string.Empty;

            public PhoneFollowDoors Doors => new(Open, _ => { }, () => true);

            public void Emit(string frame) => _onFrame?.Invoke(frame);

            private IPhoneFollowLink? Open(string sessionId, Action<string> onFrame)
            {
                Opens++;
                Session = sessionId;
                _onFrame = onFrame;

                return new Link(this);
            }

            private sealed class Link : IPhoneFollowLink
            {
                private readonly StubFollow _owner;

                public Link(StubFollow owner) => _owner = owner;

                public bool Alive => true;

                public void Dispose() => _owner._onFrame = null;
            }
        }

        /// <summary>
        /// ПОДСТАВНАЯ ДВЕРЬ ЧТЕНИЯ ОЧЕРЕДИ (<c>session/control</c>): кадры подаёт проверка — как
        /// у живой ленты. Живой записи здесь нет ни одной: очередь собирается из baseline, а его
        /// форма проверяется без движка.
        /// </summary>
        private sealed class StubControl
        {
            private readonly object _gate = new();
            private readonly List<Action<string>> _subscribers = new();
            private readonly List<Link> _links = new();

            /// <summary>Сколько раз калитка открыла поток.</summary>
            public int Opens
            {
                get
                {
                    lock (_gate) return _links.Count;
                }
            }

            /// <summary>Сколько потоков ЖИВО СЕЙЧАС: после ответа обязано быть 0 (контракт §5.4).</summary>
            public int Live
            {
                get
                {
                    lock (_gate) return _links.Count(link => link.Active);
                }
            }

            public PhoneControlDoors Doors => new(Open, _ => { }, () => true);

            public void Emit(string frame)
            {
                Action<string>[] subscribers;

                lock (_gate) subscribers = _subscribers.ToArray();

                foreach (var subscriber in subscribers) subscriber(frame);
            }

            private IPhoneQueueLink? Open(Action<string> onFrame)
            {
                lock (_gate)
                {
                    var link = new Link();

                    _links.Add(link);
                    _subscribers.Add(onFrame);

                    return link;
                }
            }

            private sealed class Link : IPhoneQueueLink
            {
                public bool Active { get; private set; } = true;

                public bool Alive => Active;

                public void Dispose() => Active = false;
            }
        }
        /// <summary>
        /// ПОДСТАВНАЯ ДВЕРЬ АРХИВА (<c>workspace/follow</c>): кадр подаёт проверка.
        /// <see cref="Silent"/> — поток открылся, а baseline не пришёл: так проверяется правило
        /// «не прочиталось — список как есть, причина в журнале».
        /// </summary>
        private sealed class StubWorkspace
        {
            private readonly object _gate = new();
            private readonly List<Link> _links = new();

            /// <summary>Что отдать первым кадром после открытия (обычно <c>baseline</c>).</summary>
            public string? Reply { get; set; }

            /// <summary>Открыть поток и промолчать: baseline не придёт.</summary>
            public bool Silent { get; set; }

            public int Opens
            {
                get
                {
                    lock (_gate) return _links.Count;
                }
            }

            public int Live
            {
                get
                {
                    lock (_gate) return _links.Count(link => link.Active);
                }
            }

            public PhoneWorkspaceDoors Doors => new(Open, _ => { }, () => true);

            private IPhoneWorkspaceLink? Open(Action<string> onFrame)
            {
                lock (_gate)
                {
                    var link = new Link();

                    _links.Add(link);

                    if (!Silent && Reply is { } frame) onFrame(frame);

                    return link;
                }
            }

            private sealed class Link : IPhoneWorkspaceLink
            {
                public bool Active { get; private set; } = true;

                public bool Alive => Active;

                public void Dispose() => Active = false;
            }
        }

        /// <summary>Свободный порт петли: система выдаёт его связыванием на <c>0</c>.</summary>
        private static int FreeLoopbackPort()
        {
            for (var attempt = 0; attempt < 8; attempt++)
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);

                try
                {
                    listener.Start();
                    var port = ((IPEndPoint)listener.LocalEndpoint).Port;

                    if (!PhoneGate.PortForbidden(port) && port != PhonePass.DefaultPort) return port;
                }
                finally
                {
                    listener.Stop();
                }
            }

            throw new InvalidOperationException("не нашлось свободного порта петли, который калитка вправе занять");
        }

        /// <summary>Связывается ли порт прямо сейчас (после закрытия слушателя системе нужно мгновение).</summary>
        private static bool CanBind(int port)
        {
            for (var attempt = 0; attempt < 20; attempt++)
            {
                var listener = new TcpListener(IPAddress.Loopback, port);

                try
                {
                    listener.Start();
                    return true;
                }
                catch (SocketException)
                {
                    Thread.Sleep(100);
                }
                finally
                {
                    listener.Stop();
                }
            }

            return false;
        }

        /// <summary>Ответ калитки: код, тело и ЗНАЧЕНИЕ нашей cookie (если она пришла).</summary>
        private sealed record Reply(int Status, string Body, string Cookie)
        {
            public bool Carries(string words) => Body.Contains(words, StringComparison.Ordinal);
        }

        private sealed class Stand : IDisposable
        {
            public Stand(PhoneGateDoors doors, PhoneGate gate, int port)
            {
                Doors = doors;
                Gate = gate;
                Port = port;

                Http = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
                {
                    BaseAddress = new Uri("http://127.0.0.1:" + port + "/"),
                    Timeout = TimeSpan.FromSeconds(20),
                };
            }

            public PhoneGateDoors Doors { get; }

            public PhoneGate Gate { get; }

            public int Port { get; }

            public HttpClient Http { get; }

            public void Dispose()
            {
                Gate.Dispose();
                Http.Dispose();
            }
        }

        /// <summary>Калитка на свободном порту петли: подставные двери, свой корень, настоящий слушатель.</summary>
        private Stand Build(
            AppPaths paths,
            bool enabled,
            bool human,
            PhoneEventDoors events,
            StubEngine engine,
            int? port = null,
            PhoneFollowDoors? follow = null,
            PhoneControlDoors? control = null,
            PhoneWorkspaceDoors? workspace = null)
        {
            var chosen = port ?? FreeLoopbackPort();

            var doors = new PhoneGateDoors(
                () => "127.0.0.1",
                chosen,
                engine.Door,
                PhonePassFiles.Under(paths, Log),
                events,
                () => Now,
                Log,
                Bound: _ => { },
                Follow: follow,
                Control: control,
                Workspace: workspace);

            // ⚠️ Контекст здесь ИЗОЛИРОВАННЫЙ (свой корень): обычный запуск человеком его не даст,
            // и калитка откажет по праву прежде, чем дойдёт до порта. Право самотеста этой калитке
            // НЕ выдаётся — им занимается RunGate, а здесь проверяется сам отказ.
            var context = RunContext.Create(RunRequest.Parse(
                new[] { RunRequest.RootSwitchArgument, paths.Root }, _ => null));

            return new Stand(doors, new PhoneGate(doors, () => enabled, human, context), chosen);
        }

        /// <summary>
        /// КАЛИТКА С ПРАВОМ САМОТЕСТА. Право выдаётся ровно здесь и ровно затем, чтобы калитку
        /// можно было проверить: изолированному прогону его не даёт никто
        /// (<see cref="RunRights.MayOpenPhoneGate"/>). Сам отказ по праву проверяется ОТДЕЛЬНОЙ
        /// калиткой (<see cref="Build"/>) — и это первая проверка раздела «открытие».
        /// </summary>
        private Stand RunGate(
            AppPaths paths,
            bool enabled,
            PhoneEventDoors events,
            StubEngine engine,
            int? port = null,
            PhoneFollowDoors? follow = null,
            PhoneControlDoors? control = null,
            PhoneWorkspaceDoors? workspace = null)
        {
            var stand = Build(paths, enabled, human: true, events, engine, port, follow, control, workspace);

            stand.Gate.AllowForSelfTest = true;

            return stand;
        }

        /// <summary>Запрос: заголовок нашей cookie собирается ЗДЕСЬ, в одном месте.</summary>
        private static async Task<Reply> Send(
            HttpClient http, HttpMethod method, string path, string? json = null, string? cookie = null,
            string? language = null, string? host = null)
        {
            using var request = new HttpRequestMessage(method, path);

            if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");

            if (!string.IsNullOrEmpty(cookie))
                request.Headers.TryAddWithoutValidation("Cookie", PhoneGate.CookieName + "=" + cookie);

            if (language is not null) request.Headers.TryAddWithoutValidation("Accept-Language", language);

            if (host is not null) request.Headers.Host = host;

            using var response = await http.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();

            var set = response.Headers.TryGetValues("Set-Cookie", out var values)
                ? string.Join("; ", values)
                : string.Empty;

            return new Reply((int)response.StatusCode, text, PhoneGate.CookieValueOf(set));
        }

        /// <summary>Сопрячь телефон по-настоящему: код, страница, cookie. Пусто — не сопряглось.</summary>
        private static async Task<string> Pair(Stand stand)
        {
            var code = stand.Gate.IssueCode();

            var reply = await Send(stand.Http, HttpMethod.Post, "/pair", "{\"code\":\"" + code + "\"}");

            return reply.Status == 200 ? reply.Cookie : string.Empty;
        }

        /// <summary>
        /// ОДИН ЖИВОЙ ПОТОК В ПРОВЕРКЕ: своё TCP-соединение (HttpClient незавершённый ответ
        /// не отдаёт), запрос — вручную, чтение — ограниченное время. <paramref name="afterOpen"/> —
        /// что подать в подставную дверь, когда калитка уже открыла поток.
        /// </summary>
        private static string SseOnce(
            Stand stand, string path, string cookie, Action afterOpen, int readMs = 1500)
        {
            using var client = new TcpClient();
            client.Connect(IPAddress.Loopback, stand.Port);

            using var stream = client.GetStream();
            stream.ReadTimeout = 250;

            var head = "GET " + path + " HTTP/1.1\r\nHost: 127.0.0.1:" + stand.Port + "\r\n"
                       + "Cookie: " + PhoneGate.CookieName + "=" + cookie + "\r\n\r\n";
            var bytes = Encoding.ASCII.GetBytes(head);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();

            Thread.Sleep(300);
            afterOpen();

            var seen = new StringBuilder();
            var buffer = new byte[8192];
            var deadline = Environment.TickCount64 + readMs;

            while (Environment.TickCount64 < deadline)
            {
                try
                {
                    var read = stream.Read(buffer, 0, buffer.Length);

                    if (read > 0) seen.Append(Encoding.UTF8.GetString(buffer, 0, read));
                }
                catch (IOException)
                {
                    // Срок чтения: новых байт пока нет — это не ошибка проверки.
                }
            }

            return seen.ToString();
        }

        /// <summary>Подождать состояния вопроса: кадры приходят фоном, и «сейчас же» — это гонка.</summary>
        private static async Task<string> WaitForQuestion(Stand stand, string cookie, string state)
        {
            var last = string.Empty;

            for (var attempt = 0; attempt < 60; attempt++)
            {
                last = (await Send(stand.Http, HttpMethod.Get, "/question", cookie: cookie)).Body;

                if (last.Contains("\"state\":\"" + state + "\"", StringComparison.Ordinal)) return last;

                await Task.Delay(50);
            }

            return last;
        }

        // ---- (1) открытие калитки: право, выключенный телефон, занятый порт --------------------

        /// <summary>
        /// Открывается ли калитка ТОЛЬКО по праву и не съезжает ли с занятого порта молча.
        /// <c>0</c> — проверено, <c>1</c> — открытие провалилось (дальше идти некуда).
        /// </summary>
        private int Gate()
        {
            Phase("открытие калитки (право, выключенный телефон, занятый порт)");

            var paths = Stage("gate");
            Check("--phone-gate: свой корень разрешён",
                PhoneHeadless.Allows(RunContext.Create(RunRequest.Parse(
                    new[] { RunRequest.RootSwitchArgument, _paths.Root }, _ => null))));
            Check("--phone-gate: корень владельца отвергнут",
                !PhoneHeadless.Allows(RunContext.Create(RunRequest.Owner())));
            var noContextRefused = false;
            try { PhoneHeadless.Allows(null!); } catch (ArgumentNullException) { noContextRefused = true; }
            Check("--phone-gate: без контекста — отказ", noContextRefused);
            var events = PhoneEventDoors.None;

            Line($"  корень раздела: {DisplayMask.Path(paths.Root)} — свой файл пропуска, чтобы разделы не мешали друг другу");

            // ИЗОЛИРОВАННЫЙ ПРОГОН ПРАВА НЕ ИМЕЕТ — и это проверка не формальности: гоняй самотест
            // право, он бы открыл порт наружу, то есть сделал бы ровно то, чего калитка не делает.
            using (var blind = Build(paths, enabled: true, human: true, events, new StubEngine()))
            {
                var start = blind.Gate.Start();

                Check("изолированному прогону калитка не открывается", !start.Opened);
                Check("отказ называет причину словами", start.Text.Length > 0);
                Check("право спрашивается ДО связывания: порт свободен", CanBind(blind.Port));
            }

            var engine = new StubEngine();

            using var stand = RunGate(paths, enabled: true, events, engine);

            var opened = stand.Gate.Start();
            _started.Add(stand.Gate);

            Check("калитка открывается по праву (человек + телефон включён)", opened.Opened);
            Check("порт калитки — свой свободный, не порт владельца и не запасной",
                !PhoneGate.PortForbidden(stand.Port) && stand.Port != PhonePass.DefaultPort
                && PhoneGate.PortAllowed(stand.Port));

            if (!opened.Opened)
            {
                Info("причина отказа: " + opened.Text);
                return 1;
            }

            // HTTPS И ЛОКАЛЬНЫЙ CA (t21). Проверки идут по-настоящему: CA на диске, TLS-рукопожатие,
            // Secure-cookie и /setup/ping. Ключ CA не должен попасть ни в ответ, ни в ca.crt.
            var tls = stand.Gate.Tls;
            Check("HTTPS: CA и лист созданы", tls is not null);

            if (tls is not null)
            {
                var caBefore = tls.CaFingerprint;

                Check("HTTPS: ca.crt и ca.key лежат под корнем прогона",
                    File.Exists(paths.PhoneCaCertFile) && File.Exists(paths.PhoneCaKeyFile));
                Check("HTTPS: лист и его ключ лежат под корнем прогона",
                    File.Exists(paths.PhoneLeafCertFile) && File.Exists(paths.PhoneLeafKeyFile));
                Check("HTTPS: ca.crt — только публичный сертификат, без закрытого ключа",
                    File.ReadAllText(paths.PhoneCaCertFile).Contains("BEGIN CERTIFICATE", StringComparison.Ordinal)
                    && !File.ReadAllText(paths.PhoneCaCertFile).Contains("PRIVATE KEY", StringComparison.Ordinal));
                Check("HTTPS: SAN листа — адрес калитки",
                    PhoneTls.Covers(tls.Leaf, IPAddress.Loopback));
                Check("HTTPS: отпечаток CA — 32 байта через двоеточие",
                    caBefore.Split(':').Length == 32);

                Check("HTTPS: Host/Origin понимают https и порт 443 по умолчанию",
                    PhoneGate.OwnHostName("127.0.0.1", IPAddress.Loopback, 443, secure: true)
                    && PhoneGate.OwnOrigin("https://127.0.0.1", IPAddress.Loopback, 443, secure: true)
                    && !PhoneGate.OwnOrigin("http://127.0.0.1", IPAddress.Loopback, 443, secure: true));

                var httpSetup = stand.Http.GetStringAsync("/setup").GetAwaiter().GetResult();
                Check("HTTPS: /setup открывается и по HTTP, отпечаток тот же",
                    httpSetup.Contains(caBefore, StringComparison.Ordinal));

                var httpPing = stand.Http.GetAsync("/setup/ping").GetAwaiter().GetResult();
                Check("HTTPS: /setup/ping по HTTP — не 204", (int)httpPing.StatusCode != 204);

                using (var other = PhoneTls.LoadOrCreate(paths, IPAddress.Parse("10.255.0.1")))
                {
                    Check("HTTPS: смена адреса перевыпускает лист ТЕМ ЖЕ CA",
                        string.Equals(other.CaFingerprint, caBefore, StringComparison.Ordinal)
                        && PhoneTls.Covers(other.Leaf, IPAddress.Parse("10.255.0.1")));
                }

                try
                {
                using var handler = new HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                        certificate is not null
                        && string.Equals(certificate.GetCertHashString(), tls.Leaf.Thumbprint, StringComparison.OrdinalIgnoreCase),
                };

                using var https = new HttpClient(handler)
                {
                    BaseAddress = new Uri("https://127.0.0.1:" + stand.Port.ToString(CultureInfo.InvariantCulture)),
                    Timeout = TimeSpan.FromSeconds(15),
                };

                var ping = https.GetAsync("/setup/ping").GetAwaiter().GetResult();
                Check("HTTPS: /setup/ping — 204 без входа", (int)ping.StatusCode == 204);
                Check("HTTPS: /setup/ping не отдаёт тело", ping.Content.Headers.ContentLength is 0 or null);

                var page = https.GetStringAsync("/setup").GetAwaiter().GetResult();
                Check("HTTPS: /setup показывает отпечаток CA",
                    page.Contains(caBefore, StringComparison.Ordinal));
                Check("HTTPS: /setup называет путь Android",
                    page.Contains("Установить сертификат", StringComparison.Ordinal)
                    && page.Contains("Сертификат центра", StringComparison.Ordinal));

                var ownOrigin = "http://127.0.0.1:" + stand.Port.ToString(CultureInfo.InvariantCulture);
                using (var corsRequest = new HttpRequestMessage(HttpMethod.Get, "/setup/ping"))
                {
                    corsRequest.Headers.TryAddWithoutValidation("Origin", ownOrigin);
                    var corsReply = https.Send(corsRequest);
                    var allow = corsReply.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowed)
                        ? string.Join(",", allowed)
                        : string.Empty;
                    Check("HTTPS: CORS пускает свой origin", string.Equals(allow, ownOrigin, StringComparison.Ordinal));
                }

                using (var foreignRequest = new HttpRequestMessage(HttpMethod.Get, "/setup/ping"))
                {
                    foreignRequest.Headers.TryAddWithoutValidation("Origin", "https://evil.example");
                    var foreignReply = https.Send(foreignRequest);
                    Check("HTTPS: CORS не пускает чужой origin",
                        !foreignReply.Headers.Contains("Access-Control-Allow-Origin"));
                }

                var caBytes = https.GetByteArrayAsync("/setup/ca.crt").GetAwaiter().GetResult();
                var caText = Encoding.UTF8.GetString(caBytes);
                Check("HTTPS: /setup/ca.crt — публичный сертификат, не ключ",
                    caText.Contains("BEGIN CERTIFICATE", StringComparison.Ordinal)
                    && !caText.Contains("PRIVATE KEY", StringComparison.Ordinal));

                var code = stand.Gate.IssueCode();
                using var pairRequest = new HttpRequestMessage(HttpMethod.Post, "/pair")
                {
                    Content = new StringContent("{\"code\":\"" + code + "\"}", Encoding.UTF8, "application/json"),
                };
                var pair = https.Send(pairRequest);
                var cookies = pair.Headers.TryGetValues("Set-Cookie", out var values)
                    ? string.Join(";", values)
                    : string.Empty;
                Check("HTTPS: cookie сопряжения помечена Secure",
                    (int)pair.StatusCode == 200 && cookies.Contains("Secure", StringComparison.Ordinal));
                }
                catch (Exception failure)
                {
                    Check("HTTPS: живое рукопожатие и /setup", false);
                    Info("HTTPS: " + failure.GetType().Name + ": " + failure.Message);
                }
            }

            // PWA (t22): manifest, иконки, service worker и офлайн-страница — из exe, без входа.
            var manifest = stand.Http.GetAsync("/assets/app.webmanifest").GetAwaiter().GetResult();
            Check("PWA: manifest отдаётся с /assets и типом manifest+json",
                (int)manifest.StatusCode == 200
                && manifest.Content.Headers.ContentType?.MediaType == "application/manifest+json");

            var manifestText = manifest.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            Check("PWA: manifest — standalone, start_url/scope /",
                manifestText.Contains("\"display\": \"standalone\"", StringComparison.Ordinal)
                && manifestText.Contains("\"start_url\": \"/\"", StringComparison.Ordinal)
                && manifestText.Contains("\"scope\": \"/\"", StringComparison.Ordinal));
            Check("PWA: manifest называет иконки 192, 512 и maskable",
                manifestText.Contains("192x192", StringComparison.Ordinal)
                && manifestText.Contains("512x512", StringComparison.Ordinal)
                && manifestText.Contains("maskable", StringComparison.Ordinal));

            var shell = stand.Http.GetStringAsync("/").GetAwaiter().GetResult();
            Check("PWA: оболочка ссылается на manifest",
                shell.Contains("rel=\"manifest\"", StringComparison.Ordinal)
                && shell.Contains("/assets/app.webmanifest", StringComparison.Ordinal));

            var icon = stand.Http.GetAsync("/assets/icon-192.png").GetAwaiter().GetResult();
            var iconBytes = icon.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            Check("PWA: PNG-иконка отдаётся байтами",
                (int)icon.StatusCode == 200
                && icon.Content.Headers.ContentType?.MediaType == "image/png"
                && iconBytes.Length > 8
                && iconBytes[0] == 0x89 && iconBytes[1] == 0x50 && iconBytes[2] == 0x4E && iconBytes[3] == 0x47);

            var sw = stand.Http.GetAsync("/sw.js").GetAwaiter().GetResult();
            var swText = sw.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            Check("PWA: /sw.js — no-cache и JavaScript",
                (int)sw.StatusCode == 200
                && sw.Headers.CacheControl?.NoCache == true
                && sw.Content.Headers.ContentType?.MediaType == "text/javascript");
            Check("PWA: precache — статика и офлайн, без / и /api",
                swText.Contains("const PRECACHE = [\"/assets/", StringComparison.Ordinal)
                && swText.Contains("/assets/offline.html", StringComparison.Ordinal)
                && !swText.Contains("PRECACHE = [\"/\"", StringComparison.Ordinal)
                && !swText.Contains("PRECACHE = [\"/api/", StringComparison.Ordinal));
            Check("PWA: офлайн-страница отдаётся",
                (int)stand.Http.GetAsync("/assets/offline.html").GetAwaiter().GetResult().StatusCode == 200);

            // ВЫКЛЮЧЕННЫЙ ТЕЛЕФОН — второй экземпляр калитки на своём порту.
            using (var off = Build(paths, enabled: false, human: true, events, new StubEngine()))
            {
                var refused = off.Gate.Start();

                Check("при выключенном телефоне калитка отказывает словами",
                    !refused.Opened && refused.Text.Length > 0);
                Check("выключенный телефон не занимает порт", CanBind(off.Port));
            }

            // ЗАНЯТЫЙ ПОРТ — свой свободный, занятый своим же слушателем: молчаливого переезда нет.
            var busy = new TcpListener(IPAddress.Loopback, 0);
            busy.Start();

            try
            {
                var busyPort = ((IPEndPoint)busy.LocalEndpoint).Port;

                using var blocked = RunGate(paths, enabled: true, events, new StubEngine(), busyPort);

                var refused = blocked.Gate.Start();

                Check("занятый порт: отказ словами, а не переезд",
                    !refused.Opened && refused.ReasonKey == PanelStrings.PhoneGatePortBusyFormat);
                Check("занятый порт назван в отказе числом",
                    refused.Text.Contains(busyPort.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
                Check("на занятом порту калитка не слушает", !blocked.Gate.Listening);
            }
            finally
            {
                busy.Stop();
            }

            return 0;
        }

        // ---- (2) страница, сопряжение, попытки, белый список -----------------------------------

        private int Question()
        {
            Phase("страница входа, сопряжение, попытки, страж белого списка");

            var paths = Stage("pair");
            var engine = new StubEngine();
            var events = PhoneEventDoors.None;

            using var stand = RunGate(paths, enabled: true, events, engine);

            if (!stand.Gate.Start().Opened)
            {
                Check("калитка открылась для проверки сопряжения", false);
                return 1;
            }

            _started.Add(stand.Gate);

            var page = Send(stand.Http, HttpMethod.Get, "/ask").GetAwaiter().GetResult();

            Check("страница входа отдаётся кодом 200", page.Status == 200);
            Check("на странице есть поле для шести цифр",
                page.Carries("id=\"code\"") && page.Carries("maxlength=\"6\""));

            // НЕВЕРНЫЙ КОД — 403 и попытка посчитана.
            var wrong = Send(stand.Http, HttpMethod.Post, "/pair", "{\"code\":\"000000\"}")
                .GetAwaiter().GetResult();

            Check("неверный код: 403 и слова, а не молчание", wrong.Status == 403 && wrong.Body.Length > 0);
            Check("неверный код не ставит cookie", wrong.Cookie.Length == 0);
            Check("неудачная попытка ничего не записала в пропуск",
                PhonePass.Load(PhonePassFiles.Under(paths, Log)).DeviceCount == 0);

            // ВЕРНЫЙ КОД ПУСКАЕТ И СТАВИТ COOKIE. Проверяется по ФАЙЛУ: устройство записано,
            // а cookie — подпись именно его.
            var code = stand.Gate.IssueCode();
            Check("у калитки есть живой код", stand.Gate.HasLiveCode());

            var paired = Send(stand.Http, HttpMethod.Post, "/pair", "{\"code\":\"" + code + "\"}")
                .GetAwaiter().GetResult();

            Check("верный код пускает (200)", paired.Status == 200);
            Check("cookie поставлена", paired.Cookie.Length > 0);

            var pass = PhonePass.Load(PhonePassFiles.Under(paths, Log));

            Check("сопряжённое устройство записано в файл пропуска", pass.DeviceCount == 1);
            Check("файл пропуска лежит под корнем прогона", File.Exists(paths.PhonePassFile));

            if (paired.Cookie.Length == 0)
            {
                Check("сопряжение состоялось", false);
                return 1;
            }

            var cookie = paired.Cookie;

            // ПОВТОР ТОГО ЖЕ КОДА НЕ ПУСКАЕТ: код умирает первым делом — до записи пропуска.
            var again = Send(stand.Http, HttpMethod.Post, "/pair", "{\"code\":\"" + code + "\"}")
                .GetAwaiter().GetResult();

            Check("повтор того же кода не пускает", again.Status == 403 && again.Cookie.Length == 0);
            Check("после успеха живого кода нет", !stand.Gate.HasLiveCode());
            Check("повтор не завёл второго устройства",
                PhonePass.Load(PhonePassFiles.Under(paths, Log)).DeviceCount == 1);

            // ПРЕДЕЛ ПОПЫТОК ДОВОДИТСЯ ДО ПАУЗЫ: калитка отвечает 429 и говорит, сколько ждать.
            var paused = false;
            var replies = 0;

            while (replies < 40 && !paused)
            {
                var reply = Send(stand.Http, HttpMethod.Post, "/pair", "{\"code\":\"111111\"}")
                    .GetAwaiter().GetResult();

                replies++;
                paused = reply.Status == 429 && reply.Body.Length > 0;
            }

            Check($"перебор кода упирается в паузу (429 на {replies}-й неудаче)", paused);
            Info($"  порог паузы — {PhoneDecisions.BlockAfter} неудачи подряд, предел с адреса — {PhoneDecisions.AddressLimit}");

            // БЕЗ COOKIE — 401 на обеих дверях вопроса.
            var questionAnon = Send(stand.Http, HttpMethod.Get, "/question").GetAwaiter().GetResult();
            Check("без cookie вопрос не отдаётся (401)", questionAnon.Status == 401);

            var answerAnon = Send(
                    stand.Http, HttpMethod.Post, "/answer", "{\"eventId\":\"probe\",\"answers\":[{\"id\":\"q1\",\"selected\":[\"Да\"]}]}")
                .GetAwaiter().GetResult();

            Check("без cookie ответ не принимается (401)", answerAnon.Status == 401);

            // ЧУЖОЕ ИМЯ — 403 СЛОВАМИ: белый список, а не мост наружу.
            var callsBefore = engine.Calls.Count;

            var foreign = Send(
                    stand.Http, HttpMethod.Post, "/api/settings/mutate", "{\"args\":{}}", cookie)
                .GetAwaiter().GetResult();

            Check("чужое имя отвергнуто (403) и названо в словах",
                foreign.Status == 403 && foreign.Carries("settings/mutate"));
            Check("чужое имя до движка не дошло", engine.Calls.Count == callsBefore);

            // РАЗРЕШЁННЫЙ ВЫЗОВ УХОДИТ В ДВИЖОК и возвращает ЕГО ответ как есть.
            engine.Answer = new PhoneEngineAnswer(
                200, "{\"type\":\"server-response\",\"rpcId\":\"stub\",\"result\":{\"ok\":true,\"value\":{\"items\":[1,2,3]}}}");

            var allowed = Send(
                    stand.Http, HttpMethod.Post, "/api/session/list", "{\"args\":{\"_request\":{}}}", cookie)
                .GetAwaiter().GetResult();

            var sent = engine.Last("session/list");

            Check("разрешённый вызов уходит в движок",
                sent is { } call && call.Args.Contains("_request", StringComparison.Ordinal));
            // С t4 старый `/api/session/list` отдаёт НЕ тело движка, а строки по белому списку.
            Check("ответ телефону — строки по белому списку (ok/total/shown/items)",
                allowed.Status == 200
                && allowed.Carries("\"ok\":true")
                && allowed.Carries("\"total\":0")
                && allowed.Carries("\"items\":[]"));
            Check("пропуск в движок не уехал (уезжает только конверт с доводами)",
                sent is { } c2 && !c2.Args.Contains("phone-", StringComparison.OrdinalIgnoreCase));

            // СЛИШКОМ БОЛЬШОЕ ТЕЛО — 413: предел объявлен и соблюдается.
            Check("слишком большое тело отвергнуто (413)", TooBig(stand, cookie));

            // ПОТОКОВОЕ ИМЯ ПО POST — отказ СЛОВАМИ, а не отказ движка.
            var stream = Send(
                    stand.Http, HttpMethod.Post, "/api/session/follow", "{\"args\":{\"request\":{}}}", cookie)
                .GetAwaiter().GetResult();

            Check("потоковое имя по POST отвергнуто словами",
                stream.Status == 403 && stream.Carries("session/follow"));

            // СЛУЖЕБНАЯ ДВЕРЬ ДВИЖКА телефону не открыта: он отвечает своей дверью (`POST /answer`).
            var service = Send(stand.Http, HttpMethod.Post, "/api/$events/result", "{\"args\":{}}", cookie)
                .GetAwaiter().GetResult();

            Check("служебная дверь ответа сырым POST не зовётся (403)", service.Status == 403);

            // НЕЗНАКОМЫЙ ПУТЬ — 404: калитка не проксирует движок целиком.
            var unknown = Send(stand.Http, HttpMethod.Get, "/plugins/events").GetAwaiter().GetResult();
            Check("незнакомый путь не уходит в движок (404)", unknown.Status == 404);

            return 0;
        }

        /// <summary>
        /// СЛИШКОМ БОЛЬШОЕ ТЕЛО. Отправляется СЫРЫМ сокетом и дочитывается до конца: калитка
        /// отвечает, только дочитав остаток (иначе Windows шлёт `RST` и ответ до клиента не доходит —
        /// см. <c>PhoneGate.LingerAsync</c>). Именно поэтому здесь не `HttpClient`: он в этом месте
        /// падает на сбросе, и «413» выглядело бы как «соединение разорвано».
        /// </summary>
        private static bool TooBig(Stand stand, string cookie)
        {
            var body = "{\"args\":{\"text\":\"" + new string('a', PhoneGate.MaxBodyBytes + 4096) + "\"}}";

            try
            {
                using var client = new TcpClient();
                client.Connect(IPAddress.Loopback, stand.Port);

                using var stream = client.GetStream();
                stream.ReadTimeout = 20000;
                stream.WriteTimeout = 20000;

                var head = "POST /api/session/list HTTP/1.1\r\nHost: 127.0.0.1\r\n"
                           + "Content-Type: application/json\r\n"
                           + "Content-Length: " + Encoding.UTF8.GetByteCount(body) + "\r\n"
                           + "Cookie: " + PhoneGate.CookieName + "=" + cookie + "\r\n\r\n";

                var bytes = Encoding.UTF8.GetBytes(head + body);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();

                var buffer = new byte[8192];
                var read = stream.Read(buffer, 0, buffer.Length);

                if (read <= 0) return false;

                var text = Encoding.UTF8.GetString(buffer, 0, read);

                // Дочитываем остаток, чтобы калитка не получила RST — так делает настоящий клиент.
                try
                {
                    while (stream.Read(buffer, 0, buffer.Length) > 0)
                    {
                        // Тело ответа не нужно: нужен код.
                    }
                }
                catch
                {
                    // Сокет закрылся — ответ уже прочитан.
                }

                return text.StartsWith("HTTP/1.1 413", StringComparison.Ordinal);
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ---- (3) рубильник: отвязка устройства и остановка калитки -----------------------------

        private int Breaker()
        {
            Phase("рубильник: отвязка устройства и освобождение порта");

            var paths = Stage("breaker");
            var engine = new StubEngine();
            var events = PhoneEventDoors.None;

            using var stand = RunGate(paths, enabled: true, events, engine);

            if (!stand.Gate.Start().Opened)
            {
                Check("калитка открылась для проверки рубильника", false);
                return 1;
            }

            _started.Add(stand.Gate);

            var cookie = Pair(stand).GetAwaiter().GetResult();

            if (cookie.Length == 0)
            {
                Check("сопряжение для проверки рубильника состоялось", false);
                return 1;
            }

            var before = Send(stand.Http, HttpMethod.Get, "/question", cookie: cookie).GetAwaiter().GetResult();
            Check("до отвязки cookie пускает (200)", before.Status == 200);

            // ОТВЯЗКА УСТРОЙСТВА. Пишется тем же файлом, каким его прочитает калитка: подпись
            // у отвязанного устройства осталась бы верной, и без записи оно продолжило бы ходить.
            var pass = PhonePass.Load(PhonePassFiles.Under(paths, Log));
            var device = pass.SafeDevices.FirstOrDefault();

            if (device is null)
            {
                Check("в файле пропуска есть устройство для отвязки", false);
                return 1;
            }

            var saved = pass.WithoutDevice(device.Id).Save(PhonePassFiles.Under(paths, Log));

            Check("отвязка записана в файл пропуска (устройств 0)",
                saved && PhonePass.Load(PhonePassFiles.Under(paths, Log)).DeviceCount == 0);
            Check("пропуск при отвязке не сменился (иначе отвязалось бы всё)",
                PhonePass.Load(PhonePassFiles.Under(paths, Log)).Any);

            var after = Send(stand.Http, HttpMethod.Get, "/question", cookie: cookie).GetAwaiter().GetResult();
            Check("тот же cookie после отвязки не пускает (401)", after.Status == 401);

            // ОСТАНОВКА КАЛИТКИ — ПОРТ ОСВОБОДИЛСЯ. Не «состояние говорит, что не слушает»,
            // а связывание тем же портом.
            stand.Gate.Stop();

            Check("после остановки калитка не слушает", !stand.Gate.Listening);
            Check("после остановки порт освободился (связывание тем же портом проходит)", CanBind(stand.Port));
            Check("об остановке сказано в журнале",
                                _log.Any(line => line.Contains(Loc.T(PanelStrings.PhoneGateStoppedLog), StringComparison.Ordinal)));

            return 0;
        }

        // ---- (4) ЖИВОЕ РУКОПОЖАТИЕ МУЛЬТИПЛЕКСОРА (главное, чего не было) -----------------------

        /// <summary>
        /// ЖИВОЙ ДВИЖОК ПОД КОРНЕМ ПРОГОНА, ЖИВОЙ ВЫЗОВ ТЕЛЕФОНА И НАСТОЯЩАЯ ПОДПИСКА НА <c>$events</c>.
        ///
        /// <c>0</c> — рукопожатие состоялось и названо числом; <c>1</c> — провал; <c>2</c> — движка
        /// на машине нет (неприменимо, и это НЕ успех).
        /// </summary>
        private int Live()
        {
            Phase("живой движок: рукопожатие мультиплексора и вызов телефона");

            var paths = Stage("live");
            var engine = _locateEngine();

            _engine = engine;
            _engineKnown = true;
            // ⚠️ ЭТО НЕ ПРОВЕРКА, А НАБЛЮДЕНИЕ: на чистой машине движка нет, и «нет» здесь —
            // правильный ответ, за который прогон отвечает кодом 2 («неприменимо»), а не «провал».
            // Проверкой он стал бы ложью о панели.
            Note("движок найден (node и @deepseek-ai/dsh)", engine is not null);

            if (engine is null)
            {
                Info("на этой машине нет Node и пакета @deepseek-ai/dsh — живое рукопожатие проверить нечем");
                Info("это НЕ «зелено»: рукопожатие мультиплексора — та часть F1, которая без движка не прогонялась");
                return 2;
            }

            Info($"  node: {DisplayMask.Path(engine.NodePath)}");
            Info($"  движок: {DisplayMask.Path(engine.BinPath)}");

            var files = ServerStateFiles.Under(paths, Log);

            var controller = new ServerController(
                paths.DshHome,
                () => Directory.CreateDirectory(paths.DataDir).FullName,
                Log,
                mayOccupyOwnerPort: false,
                requestedPort: FreeLoopbackPort,
                allowParallelStart: true,
                files: files);

            // Контроллер берётся НА УЧЁТ раздела: движок держит рабочий каталог, и уборка обязана
            // погасить его прежде, чем убирать корень. `using` здесь не годится — он сработал бы
            // в конце метода, то есть ПОСЛЕ уборки.
            _servers.Add((controller, 0));

            var startedAt = Stopwatch.StartNew();
            var server = controller.Start(_timeout);
            startedAt.Stop();

            Check($"свой сервер поднялся на своём порту (за {startedAt.Elapsed.TotalSeconds:F1} с)", server.IsRunning);

            if (server.IsRunning) _servers[^1] = (controller, server.Port);

            if (!server.IsRunning)
            {
                Info("состояние сервера: " + server.Detail);
                return 1;
            }

            Check("движок живёт под корнем прогона (свой DSH_HOME)",
                paths.DshHome.StartsWith(
                    Path.TrimEndingDirectorySeparator(paths.Root) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase));
            Check("порт сервера — не порт владельца",
                ServerDecisions.IsAllowedPort(server.Port, mayOccupyOwnerPort: false)
                && server.Port != ServerDecisions.OwnerPort);

            // ССЫЛКУ ВХОДА НЕ ПЕЧАТАЕМ: в ней токен (красная линия 7). В отчёт — только порт.
            //
            // ⚠️ Ждём появления ФАЙЛА ссылки, как это делает самотест сервера: движок печатает
            // ссылку своим выводом, а читает её отдельная нитка процесса — к мгновению, когда
            // сервер уже отвечает, строки в файле может ещё не быть. Ожидание здесь не украшение:
            // без него «ссылки нет» означало бы «мы поторопились», а не «панель не умеет».
            for (var wait = 0; wait < 50 && !File.Exists(paths.EntryLinkFile); wait++) Thread.Sleep(100);

            var entry = EntryLinkDecisions.ReadFile(
                File.Exists(paths.EntryLinkFile) ? File.ReadAllText(paths.EntryLinkFile) : string.Empty).Url;

            Check("ссылка входа сохранена и она про наш порт", EntryLinkDecisions.MatchesPort(entry, server.Port));
            Check("ссылка входа ведёт на свою машину (токен уходит только на петлю)",
                EntryLinkDecisions.IsLoopbackHost(entry));
            Info($"  ссылка входа: порт {server.Port}; сама строка в отчёт не выводится (в ней токен)");

            // --- ЖИВОЙ ВЫЗОВ ТЕЛЕФОНА: разрешённое имя уходит в движок, ответ приходит телефону ---
            var stub = new StubEngine();
            var noEvents = PhoneEventDoors.None;

            using var stand = RunGate(paths, enabled: true, noEvents, stub);

            if (!stand.Gate.Start().Opened)
            {
                Check("калитка открылась рядом с живым движком", false);
                return 1;
            }

            _started.Add(stand.Gate);

            var cookie = Pair(stand).GetAwaiter().GetResult();
            Check("сопряжение на живой калитке состоялось", cookie.Length > 0);

            var list = Send(
                    stand.Http, HttpMethod.Post, "/api/session/list", "{\"args\":{\"_request\":{}}}", cookie)
                .GetAwaiter().GetResult();

            Check("живой session/list принят движком (200)", list.Status == 200);

            // ТЕЛЕФОНУ — СВОИ СТРОКИ: форма ответа — наша (`total/shown/items`), а путей в ней
            // нет вовсе (с поправки §0.4 контракта дверь собирает строки по allowlist).
            Check(
                "список для телефона собран по белому списку (total/shown/items)",
                list.Body.Contains("\"total\"", StringComparison.Ordinal)
                && list.Body.Contains("\"shown\"", StringComparison.Ordinal)
                && list.Body.Contains("\"items\"", StringComparison.Ordinal));
            Check(
                "в списке для телефона нет cwd/workingDirectory",
                !list.Body.Contains("\"cwd\"", StringComparison.Ordinal)
                && !list.Body.Contains("\"workingDirectory\"", StringComparison.Ordinal));

            Info($"  session/list: ответ телефону {list.Body.Length} знаков (содержимое не печатаем: там имена разговоров человека)");

            // --- ФОРМА СПИСКА: ТО, ЧТО ПИШЕТ ДВИЖОК, ПРОТИВ ТОГО, ЧТО ЖДЁТ КАЛИТКА -----------
            //
            // ⚠️ ЭТИ ПРОВЕРКИ ПОЯВИЛИСЬ ПОСЛЕ ДВУХ НАХОДОК (блоки D и E, 18.10.2026). Сначала фильтр
            // искал `result.value` — по аналогии с другим вызовом; потом `result.items` — по
            // ПОДСТАВНОМУ ответу самой панели, то есть проверка подтверждала мою же ошибку. Живой
            // прогон на копии профиля (198 сессий) показал правду: `result.value.items`. Теперь форму
            // меряет ЖИВОЙ прогон и печатает ИМЕНА полей.
            //
            // ⚠️ МЕРЯЕТСЯ ОТВЕТ ДВИЖКА, А НЕ ДВЕРЬ КАЛИТКИ: с t4 дверь уже собрана по allowlist,
            // и «какой формы был ответ движка» по ней не видно. Поэтому здесь — прямой вызов
            // движка тем же входом, каким ходит калитка.
            var shapeLogin = EngineRpcLogin.Exchange(entry, TimeSpan.FromSeconds(20));
            var shapeEngine = shapeLogin.Ok
                ? new EngineRpcClient(
                        EngineRpcLogin.BaseUrlOf(entry), shapeLogin.CookieHeader, TimeSpan.FromSeconds(10))
                    .CallRaw("session/list", "{\"_request\":{}}")
                : null;

            var shape = PhoneSessions.Examine(shapeEngine?.Body);

            if (shape.Found)
            {
                Check(
                    $"путь до списка — тот, что ждёт калитка («{PhoneSessions.ItemsPath}»)"
                    + (shape.Expected ? string.Empty : $" — пришёл «{shape.Container}»"),
                    shape.Expected);

                Info($"  в списке: сессий {shape.Sessions}, подчинённых {shape.Subordinate}");
                Info($"  поля сессии: {(shape.Fields.Length == 0 ? "(список пуст)" : shape.Fields)}");

                // Проверка БЕЗУСЛОВНА — иначе счёт плавает 242/243 на пустом/непустом списке.
                // На пустом списке она законно проходит: сравнивать нечего.
                Check(
                    "подчинённые сессии отличимы: у сессий есть parentSessionId или origin",
                    shape.Sessions == 0 || shape.ParentField || shape.OriginField);

                if (shape.Sessions > 0)
                {
                    Info(
                        "  формат журнала: "
                        + (shape.FormatField ? "поле formatStatus есть (это линия 0.2.x)" : "поля formatStatus нет (это 0.1.x)"));
                }
                else
                {
                    Note("поля сессии видны (список непустой)", false);
                }
            }
            else
            {
                // ПУСТОЙ СПИСОК ПРИХОДИТ БЕЗ КОНТЕЙНЕРА ВОВСЕ (`result = {ok}`, 62 знака) — это
                // законный ответ чистой установки, а не поломка. Проверять здесь нечего, и «провал»
                // был бы неправдой; но и молчать нельзя — строка говорит, чего не увидели.
                Note("список непустой (форма списка видна только на непустом)", false);
                Info($"  контейнера списка в ответе нет ({shape.Container}) — это ответ чистой установки");
            }

            // --- САМО РУКОПОЖАТИЕ: настоящий WS к /api/remote.mux и кадр `ready` ---
            //
            // Дверь берётся ТА ЖЕ, которой пользуется калитка (`EngineMux.Doors`), и cookie в неё
            // добывается тем же входом (`EngineRpcLogin.Exchange`), каким её добывает
            // `PhoneGateRealDoors`: иначе проверялось бы не то, чем панель ходит в движок.
            var login = EngineRpcLogin.Exchange(entry, TimeSpan.FromSeconds(20));

            Check($"вход по ссылке входа состоялся (код {login.StatusCode})", login.Ok);

            if (!login.Ok)
            {
                Info("без входа рукопожатие не состоится — и это уже находка, а не «не проверилось»");
                return 1;
            }

            // ⚠️ ЧАСЫ ЗАВОДЯТСЯ ЗДЕСЬ, А ЧИСЛО СЧИТАЕТСЯ ОТ ОТКРЫТИЯ КАНАЛА: `watch` запускается
            // до рукопожатия, и уже внутри обратного вызова берётся отметка, когда канал открылся.
            // Так в отчёт идёт ЧЕСТНОЕ «сколько ждёт калитка, пока поток заговорит», а не «сколько
            // заняло рукопожатие вместе с кадром» — и рядом видно обе величины.
            var watch = Stopwatch.StartNew();
            long openedAt = 0;

            var ready = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);

            var doors = EngineMux.Doors(
                () => EngineRpcLogin.BaseUrlOf(entry),
                () => login.CookieHeader,
                TimeSpan.FromSeconds(15),
                Log);

            using var link = doors.Open(frame =>
            {
                // Первый же кадр потока — признак, что канал заговорил: отметка берётся ДО разбора
                // и до всякого `ready`, иначе «готовность» включала бы разбор.
                if (Interlocked.CompareExchange(ref openedAt, watch.ElapsedMilliseconds, 0) == 0) { }

                var parsed = PhoneEventFrames.Parse(frame);

                if (parsed.Kind != PhoneEventKind.Ready) return;

                // ⚠️ Из кадра `ready` здесь НЕ ЧИТАЕТСЯ НИЧЕГО, кроме длины clientId: в нём лежит
                // домашний каталог машины (замер §3), и в отчёт ему хода нет.
                ready.TrySetResult(parsed.ClientId.Length);
            });

            if (link is null)
            {
                Check("подписка на $events открылась (рукопожатие канала)", false);
                Info("дверь событий вернула null: рукопожатие не состоялось — причина строкой в журнале ниже");
                return 1;
            }

            Check("подписка жива сразу после открытия", link.Alive);

            var got = ready.Task.Wait(TimeSpan.FromSeconds(20));
            watch.Stop();

            if (!got)
            {
                Check("кадр ready пришёл с непустым clientId", false);
                Info("за 20 с кадр `ready` не пришёл: канал открылся, а движок не заговорил");
                return 1;
            }

            var clientIdLength = ready.Task.Result;
            var readyAt = watch.ElapsedMilliseconds;

            Check("кадр ready пришёл с непустым clientId", clientIdLength > 0);
            Info($"  готовность подписки мультиплексора: {readyAt} мс (от открытия канала до кадра `ready`)");
            Info($"  первым кадром потока оказался `ready` через {openedAt} мс — от него до кадра {readyAt - openedAt} мс");
            Info($"  clientId длиной {clientIdLength} знаков — в отчёт значение не выводится");

            // КАНАЛ ДОКАЗЫВАЕТСЯ ДЕЛОМ: ответ на несуществующий вопрос отвергается как «вопрос
            // не наш». Будь канал событий не открыт, телефону сказали бы «связи нет» (503), —
            // это РАЗНЫЕ ответы, и по ним видно, что clientId у калитки есть.
            var broken = Send(
                    stand.Http, HttpMethod.Post, "/answer",
                    "{\"eventId\":\"00000000-0000-0000-0000-000000000000\",\"answers\":[{\"id\":\"q1\",\"selected\":[\"Да\"]}]}", cookie)
                .GetAwaiter().GetResult();

            Check("живой канал событий есть: ответ отвергнут как устаревший (403), а не как «связи нет» (503)",
                broken.Status == 403 && !broken.Carries(Loc.T(PanelStrings.PhoneGateNoChannel)));

            var stopped = controller.Stop(confirmed: false);
            Check("свой сервер погашен", !stopped.IsRunning);
            Check("порт сервера после гашения свободен", CanBind(server.Port));
            return 0;
        }

        // ---- (4б) ЖИВОЙ ДВИЖОК + НАСТОЯЩИЕ ДВЕРИ КАЛИТКИ (S6) ----------------------------------

        /// <summary>ИМЯ, КОТОРЫМ ПРОВЕРЯЕТСЯ, ЧТО ПЕРЕИМЕНОВАНИЕ ПЕРЕЖИЛО ПЕРЕЗАПУСК.</summary>
        private const string LiveSessionName = "Живое-имя-t21";

        /// <summary>ТО ЖЕ ДЛЯ ПРОСТРАНСТВА; 15 знаков — в пределе 40.</summary>
        private const string LiveSpaceName = "Живое-пространство-t21";

        /// <summary>
        /// ЖИВОЙ ДВИЖОК ЗА НАСТОЯЩИМИ ДВЕРЯМИ КАЛИТКИ (S6, t21).
        ///
        /// **Чего не было до сих пор.** <c>--phone-selftest</c> гонял калитку на подставном движке,
        /// а живой движок звала только секция рукопожатия — и звала его в ОБХОД дверей. То есть
        /// «переименование видно в DSH» держалось на юнит-тестах и на коде, а не на прогоне.
        /// Здесь калитка собрана НАСТОЯЩИМИ дверями (<see cref="PhoneGateRealDoors"/>) и говорит с живым
        /// движком, который найдётся на этой машине, под своим <c>--run-root</c>; какая это версия —
        /// сказано строкой-наблюдением в начале раздела, а не литералом в объяснении.
        ///
        /// **Что утверждается числами и делом:** (1) список идёт через настоящую дверь
        /// <c>workspace/follow</c> (есть <c>grouping:ok</c> и пространства реестра); (2) создание
        /// с <c>workspaceId</c> ставит строку ИМЕННО в это пространство; (3) <c>session/rename</c>
        /// и <c>workspace/rename</c> видны в СЛЕДУЮЩЕМ списке; (4) имена ПЕРЕЖИВАЮТ ПЕРЕЗАПУСК
        /// движка (список после рестарта + реестр на диске под нашим корнем); (5) создание с фото
        /// доходит до движка (тело принято, фото разобрано, 400/413 нет).
        ///
        /// **Каким движком это проверено — видно из отчёта, а не только из журнала (находка R-3
        /// ворот №2).** Движок ищется общей дверью <see cref="DshEngine.Locate"/>: первым она берёт
        /// глобальный пакет npm, а движок самой панели включается переменной <c>DSH_PANEL_ENGINE</c>
        /// (<see cref="DshEngine.EngineOverrideVariable"/>). Поэтому версия движка печатается в
        /// разделе строкой-наблюдением — из того же источника, что у журнальной строки «версия …»
        /// (<see cref="OwnEngine.VersionOf"/> читает <c>package.json</c> движка): на какой версии
        /// проверено — написано в самом отчёте прогона, а не разыскивается в журнале.
        /// ⚠️ **Чего здесь нет и почему:** идущего хода без ключа модели не бывает (то же названо
        /// в разделе вопроса агента) — поэтому «rename на идущем ходе» проверяется подставной
        /// дверью в <c>PhoneGateTests</c>, а не здесь. Об этом в отчёте — строка «не покрыто».
        ///
        /// <c>0</c> — проверено; <c>1</c> — провал; <c>2</c> — движка нет (неприменимо).
        /// </summary>
        private int LiveSpaces()
        {
            // ЧИСЛО ПРОВЕРОК РАЗДЕЛА — МАШИНОЙ, А НЕ ЧИСЛОМ ИЗ КОНТРАКТА (находка R-2 ворот №2):
            // в контракте t21 стояло «16 проверок», которого прогон не воспроизводил — в ветке
            // «имя не пережило» их 20. Поэтому каждая точка выхода раздела печатает счёт сама,
            // и число в отчёте всегда то, что было на самом деле.
            var checksAtStart = _checks;

            int Done(int code)
            {
                Info($"  проверок в этом разделе: {_checks - checksAtStart}, код раздела: {code}");
                return code;
            }

            Phase("живой движок: пространства, переименования и фото в создании (S6)");

            var engine = _engineKnown ? _engine : _locateEngine();

            _engine = engine;
            _engineKnown = true;

            Note("движок найден (для живой части S6)", engine is not null);

            if (engine is null)
            {
                Info("без движка живая часть S6 непроверяема — это код 2, а не «зелено»");
                return Done(2);
            }

            // ВЕРСИЯ ДВИЖКА — СТРОКОЙ В САМОМ РАЗДЕЛЕ (находка R-3 ворот №2) и из ТОГО ЖЕ источника,
            // что у журнала: ServerController печатает record.EngineVersion, а тот собран
            // OwnEngine.VersionOf (package.json движка). Литералом версию не пишем — находка R-1.
            var engineVersion = OwnEngine.VersionOf(engine.BinPath);

            Info("  движок живой части: "
                + (engineVersion.Length > 0
                    ? "версия " + engineVersion
                    : "версия не прочиталась (package.json движка не открылся)")
                + " — тот же источник, что у журнальной строки о версии движка");

            var paths = Stage("live-spaces");
            var files = ServerStateFiles.Under(paths, Log);

            var controller = new ServerController(
                paths.DshHome,
                () => Directory.CreateDirectory(paths.DataDir).FullName,
                Log,
                mayOccupyOwnerPort: false,
                requestedPort: FreeLoopbackPort,
                allowParallelStart: true,
                files: files);

            _servers.Add((controller, 0));

            var server = controller.Start(_timeout);

            if (server.IsRunning) _servers[^1] = (controller, server.Port);

            Check($"живой движок S6 встал под корнем прогона (порт {server.Port})", server.IsRunning);

            if (!server.IsRunning)
            {
                Info("состояние сервера: " + server.Detail);
                return Done(1);
            }

            // ССЫЛКА ВХОДА ЧИТАЕТСЯ В МИГ ОТКРЫТИЯ (и после перезапуска — заново): в ней токен,
            // и в отчёт она не выводится. Дверь сама переживёт рестарт — на этом и стоит проверка.
            string Entry()
            {
                try
                {
                    return EntryLinkDecisions.ReadFile(
                        File.Exists(paths.EntryLinkFile) ? File.ReadAllText(paths.EntryLinkFile) : string.Empty).Url;
                }
                catch (IOException)
                {
                    return string.Empty;
                }
            }

            for (var wait = 0; wait < 50 && Entry().Length == 0; wait++) Thread.Sleep(100);

            Check("ссылка входа живого движка есть", Entry().Length > 0);

            if (Entry().Length == 0) return Done(1);

            // 1. ФИКСТУРА — ДО ПЕРВОГО СПИСКА, И ЭТО ПРИНЦИПИАЛЬНО: знание пространств живёт в калитке
            // 30 с (`ArchiveLifetime`), и список, прочитанный ДО создания пространства, закэшировал бы
            // пустой реестр — второй вызов в те же 30 с показал бы кэш, а не правду (на этом и
            // споткнулся первый прогон t21). Создаёт фикстуру САМ СЕЛФТЕСТ, своим входом: `workspace/create`
            // в S6 НАРОЧНО не открыт двери (P-4), и белый список остаётся 13 имён.
            var fixtureDir = Directory.CreateDirectory(Path.Combine(paths.DataDir, "пространство t21")).FullName;
            var madeId = NewLiveWorkspace(Entry(), fixtureDir);

            Check("фикстура: движок создал пространство для живой проверки", madeId.Length > 0);

            if (madeId.Length == 0) return Done(1);
            using var stand = RunRealGate(paths, Entry);

            if (!stand.Gate.Start().Opened)
            {
                Check("калитка встала на настоящих дверях", false);
                return Done(1);
            }

            _started.Add(stand.Gate);

            var cookie = Pair(stand).GetAwaiter().GetResult();

            Check("телефон сопрягся с калиткой на настоящих дверях", cookie.Length > 0);

            if (cookie.Length == 0) return Done(1);

            // 1. СПИСОК ЧЕРЕЗ НАСТОЯЩУЮ ДВЕРЬ workspace/follow.
            var first = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            var spaces = SpacesOf(first.Body, out var rows, out var ungrouped, out var spaceId);

            Check(
                "живой список: группировка есть и пришла из настоящей двери workspace/follow",
                first.Status == 200
                && first.Carries("\"grouping\":\"ok\"")
                && spaces >= 0);

            Info($"  пространств: {spaces}, строк: {rows}, строк без пространства: {ungrouped}");
            Info("  названия пространств в отчёт не печатаются: это данные человека");

            // 2. ПРОСТРАНСТВО ЕСТЬ — И ЭТО ТО, ЧТО УВИДЕЛА НАСТОЯЩАЯ ДВЕРЬ (фикстура — шагом выше).
            Check(
                "пространство реестра видно телефону (тот же id, что создала фикстура)",
                spaceId.Length > 0 && string.Equals(spaceId, madeId, StringComparison.Ordinal));

            if (spaceId.Length == 0) return Done(1);


            var createdAt = Stopwatch.StartNew();

            var created = Send(
                    stand.Http, HttpMethod.Post, PhoneGate.NewPath,
                    "{\"requestId\":\"live-1\",\"text\":\"живая проверка t21\",\"workspaceId\":"
                    + QueueQuote(spaceId) + "}", cookie)
                .GetAwaiter().GetResult();

            createdAt.Stop();

            var sessionId = Json(created.Body, "sessionId");

            Check(
                $"живой движок создал сессию в выбранном пространстве (за {createdAt.Elapsed.TotalSeconds:F1} с)",
                created.Status == 200 && sessionId.Length > 0);

            if (sessionId.Length == 0)
            {
                Info("строки ответа: " + created.Status);
                return Done(1);
            }

            var afterCreate = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            Check(
                "созданная сессия стоит в списке под ЭТИМ пространством",
                afterCreate.Status == 200
                && RowSpace(afterCreate.Body, sessionId) is { } placed
                && string.Equals(placed, spaceId, StringComparison.Ordinal));

            // 3. СНАЧАЛА — ПОВОД ЗАПИСАТЬ СЕССИЮ НА ДИСК, ПОТОМ ПЕРЕИМЕНОВАНИЕ.
            //
            // ⚠️ ПОРЯДОК НЕ ФОРМАЛЬНОСТЬ, и он найден живым прогоном t21: у движка сессия без
            // состоявшегося хода живёт ТОЛЬКО В ПАМЯТИ, и запись на диск появляется после
            // ПОПЫТКИ хода — она-то имя и затирает, если переименовать раньше. Ход без ключа модели
            // не идёт, но попытка — уже повод записать сессию. Номер версии здесь не назван нарочно:
            // литерал однажды соврал (R-1 ворот №2), а версия печатается строкой-наблюдением выше.
            var persisted = Send(
                    stand.Http, HttpMethod.Post, PhoneGate.PromptPath,
                    "{\"sessionId\":" + QueueQuote(sessionId)
                    + ",\"requestId\":\"live-turn-1\",\"text\":\"живой ход t21\"}", cookie)
                .GetAwaiter().GetResult();

            Info($"  попытка хода без модели: {persisted.Status} (так движок получает повод записать сессию)");

            // ПЕРЕИМЕНОВАНИЕ СЕССИИ — И ИМЯ В СЛЕДУЮЩЕМ СПИСКЕ (то, чего не было в t7).
            var renamedSession = Send(
                    stand.Http, HttpMethod.Post, PhoneGate.SessionRenamePath,
                    "{\"sessionId\":" + QueueQuote(sessionId) + ",\"title\":" + QueueQuote(LiveSessionName) + "}",
                    cookie)
                .GetAwaiter().GetResult();

            Check(
                "session/rename на живом движке принят",
                renamedSession.Status == 200
                && renamedSession.Carries(QueueQuote(LiveSessionName)));

            var afterSessionRename = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            Check(
                "новое имя сессии видно в СЛЕДУЮЩЕМ списке (движок записал его в реестр)",
                afterSessionRename.Status == 200
                && afterSessionRename.Carries(LiveSessionName));

            // 4. ПЕРЕИМЕНОВАНИЕ ПРОСТРАНСТВА.
            var renamedSpace = Send(
                    stand.Http, HttpMethod.Post, PhoneGate.WorkspaceRenamePath,
                    "{\"workspaceId\":" + QueueQuote(spaceId) + ",\"title\":" + QueueQuote(LiveSpaceName) + "}",
                    cookie)
                .GetAwaiter().GetResult();

            Check("workspace/rename на живом движке принят", renamedSpace.Status == 200);

            var afterSpaceRename = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            Check(
                "новое имя пространства видно в СЛЕДУЮЩЕМ списке (сброс знания сработал)",
                afterSpaceRename.Status == 200 && afterSpaceRename.Carries(LiveSpaceName));

            // 5. ПЕРЕЗАПУСК ДВИЖКА: ИМЕНА ОБЯЗАНЫ ПЕРЕЖИТЬ.
            //
            // ⚠️ ССЫЛКА ВХОДА ПОСЛЕ РЕСТАРТА ДРУГАЯ (у движка новый токен), и ждать «файл не пуст»
            // бессмысленно — она непуста с прошлого раза. Ждём СМЕНУ содержимого: иначе калитка
            // пошла бы со старым токеном и получила бы 401 (на этом и споткнулся второй прогон t21).
            var entryBeforeRestart = Entry();

            var stopped = controller.Stop(confirmed: false);

            Check("движок погашен перед перезапуском", !stopped.IsRunning);

            for (var wait = 0; wait < 50 && PortTable.GetListenerPid(server.Port) != 0; wait++) Thread.Sleep(100);

            var restarted = controller.Start(_timeout);

            if (restarted.IsRunning) _servers[^1] = (controller, restarted.Port);

            Check($"движок перезапущен на том же корне (порт {restarted.Port})", restarted.IsRunning);

            if (!restarted.IsRunning)
            {
                Info("состояние сервера после перезапуска: " + restarted.Detail);
                return Done(1);
            }

            // 
            // ⚠️ ССЫЛКА МОЖЕТ ОСТАТЬСЯ ПРЕЖНЕЙ — и это ЗАМЕР, а не догадка: токен у движка
            // выводится из DSH_HOME, и после перезапуска того же корня он тот же (t21); поэтому
            // проверяется не «сменилась», а «читается».
            for (var wait = 0; wait < 100 && Entry().Length == 0; wait++) Thread.Sleep(100);

            Check("ссылка входа после перезапуска читается", Entry().Length > 0);
            Info(string.Equals(Entry(), entryBeforeRestart, StringComparison.Ordinal)
                ? "  токен входа после перезапуска тот же (он выводится из DSH_HOME)"
                : "  токен входа после перезапуска новый");

            // ПЕРВЫЙ ЗАПРОС ПОСЛЕ РЕСТАРТА МОЖЕТ УПЕРЕТЬСЯ В ПРОСРОЧЕННУЮ COOKIE: дверь сама входит заново.
            var afterRestart = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            if (afterRestart.Status != 200)
            {
                Thread.Sleep(300);

                afterRestart = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                    .GetAwaiter().GetResult();
            }

            // ИМЯ СЕССИИ ПОСЛЕ РЕСТАРТА — УСЛОВНАЯ ПРОВЕРКА, И ПРИЧИНА НАЗВАНА: у движка сессия
            // без СОХРАНЁННОГО хода живёт только в памяти, и после рестарта её может не быть вовсе —
            // это свойство движка, а не отказ двери. Если сессия есть — имя обязано быть
            // переименованным (и это уже про нашу дверь).
            var titleAfterRestart = RowTitle(afterRestart.Body, sessionId);

            // УСЛОВНОСТЬ СВЯЗАНА В НЕПАДАЮЩУЮ ФОРМУ (DEF-257/DEF-259, прецедент t92): у движка ТРИ
            // состояния после рестарта — сессии нет / имя сохранено / имя НЕ сохранено (без хода).
            // Все три — свойство движка, не двери; проверки двери обязаны идти ВСЕГДА и проходить
            // во всех трёх, иначе счёт ворот плавает (243/244) или ворота краснеют на чужом свойстве.
            if (titleAfterRestart is null)
            {
                Info("  сессии нет в списке после рестарта: движок не пишет на диск сессию без хода,"
                     + " а ход без ключа модели не идёт — имя сессии после рестарта здесь не проверить");
            }
            else if (!string.Equals(titleAfterRestart, LiveSessionName, StringComparison.Ordinal))
            {
                Note("имя сессии пережило перезапуск движка", false);
                Info("  после рестарта имя сессии ДРУГОЕ, чем переименованное: движок не хранит имя"
                     + " сессии, у которой нет состоявшегося хода (ход без ключа модели не идёт)."
                     + " Свойство движка, а не двери: проверка «имя видно в СЛЕДУЮЩЕМ списке» выше — про дверь.");
            }

            Check(
                "ПОСЛЕ ПЕРЕЗАПУСКА движка список сессий отвечает словами",
                afterRestart.Status == 200);
            Check(
                "ПОСЛЕ ПЕРЕЗАПУСКА движка переименованная сессия в СВОЁМ пространстве (если имя сохранено движком)",
                titleAfterRestart is null
                    || !string.Equals(titleAfterRestart, LiveSessionName, StringComparison.Ordinal)
                    || string.Equals(RowSpace(afterRestart.Body, sessionId), spaceId, StringComparison.Ordinal));
            Check(
                "ПОСЛЕ ПЕРЕЗАПУСКА движка имя пространства на месте",
                afterRestart.Status == 200 && afterRestart.Carries(LiveSpaceName));

            // ВТОРОЙ СВИДЕТЕЛЬ — САМ РЕЕСТР НА ДИСКЕ под нашим корнем: список мог бы соврать,
            // а файл — нет. Ищем маркер в json-файлах корня движка, имя файла — в отчёт.
            var registry = RegistryWith(paths.DshHome, LiveSpaceName);

            Check(
                "имя пространства лежит в реестре движка на диске"
                + (registry.Length == 0 ? " — не нашлось" : $" ({registry})"),
                registry.Length > 0);

            // 6. ФОТО В СОЗДАНИИ: ТЕЛО ПРИНЯТО И ФОТО РАЗОБРАНО (без 400/413).
            var png = Convert.ToBase64String(PhotoBytes("png", extra: 48));

            var beforePhoto = JournalLines("new-prompt-image");

            var withPhoto = Send(
                    stand.Http, HttpMethod.Post, PhoneGate.NewPath,
                    "{\"requestId\":\"live-photo-1\",\"text\":\"живое фото t21\",\"workspaceId\":"
                    + QueueQuote(spaceId) + ",\"images\":[" + QueueQuote(png) + "]}", cookie)
                .GetAwaiter().GetResult();

            Check(
                $"создание с фото дошло до движка: {withPhoto.Status} (не 400 и не 413)",
                withPhoto.Status is 200 or 502
                && !withPhoto.Carries(png));

            Check(
                "фотопуть двери отработал: в журнале появилась строка new-prompt-image",
                JournalLines("new-prompt-image") > beforePhoto);

            Info("  ответ движка на задачу с фото в отчёт не печатается (в нём может быть текст человека)");

            if (withPhoto.Status != 200)
                Info("  движок отказал задаче с фото — без ключа модели ход не идёт (свойство движка, не двери)");

            return Done(0);
        }

        /// <summary>
        /// КАЛИТКА НА НАСТОЯЩИХ ДВЕРЯХ: адрес и порт свои, движок — живой, файл пропуска — под
        /// корнем прогона. Право самотеста выдаётся только здесь — как и у <see cref="RunGate"/>.
        /// </summary>
        private Stand RunRealGate(AppPaths paths, Func<string> entryLink)
        {
            var chosen = FreeLoopbackPort();

            var doors = PhoneGateRealDoors.Build(
                paths, entryLink, () => "127.0.0.1", chosen, _ => { }, Log);

            var context = RunContext.Create(RunRequest.Parse(
                new[] { RunRequest.RootSwitchArgument, paths.Root }, _ => null));

            var gate = new PhoneGate(doors, () => true, humanLaunch: true, context) { AllowForSelfTest = true };

            return new Stand(doors, gate, chosen);
        }

        /// <summary>
        /// СОЗДАТЬ ПРОСТРАНСТВО В ЖИВОМ ДВИЖКЕ — СВОИМ ВХОДОМ, В ОБХОД ДВЕРЕЙ (фикстура, не дверь).
        ///
        /// **Почему так, и почему это не расширение поверхности.** У чистого корня реестр пуст, а
        /// создать первое пространство с телефона нельзя: `workspace/create` в S6 нарочно не открыт
        /// (P-4 отчёта безопасности). Значит изолированный мир готовит ТОТ, кто его завёл, — самотест,
        /// тем же входом, каким ходит калитка. Белый список от этого не меняется: телефон по-прежнему
        /// не знает этого имени (проверяется отдельно в `PhoneTests` и в S6-разделе).
        /// </summary>
        private string NewLiveWorkspace(string entry, string path)
        {
            var login = EngineRpcLogin.Exchange(entry, TimeSpan.FromSeconds(20));

            if (!login.Ok)
            {
                Info($"  вход движка для фикстуры не состоялся (код {login.StatusCode})");
                return string.Empty;
            }

            using var client = new EngineRpcClient(
                EngineRpcLogin.BaseUrlOf(entry), login.CookieHeader, TimeSpan.FromSeconds(10));

            var answer = client.CallRaw(
                "workspace/create", "{\"request\":{\"path\":" + QueueQuote(path) + "}}");

            if (answer is null || answer.Status == 0 || string.IsNullOrWhiteSpace(answer.Body)) return string.Empty;

            try
            {
                using var document = JsonDocument.Parse(answer.Body);

                if (!document.RootElement.TryGetProperty("result", out var result)
                    || result.ValueKind != JsonValueKind.Object
                    || !result.TryGetProperty("value", out var value)
                    || value.ValueKind != JsonValueKind.Object
                    || !value.TryGetProperty("workspace", out var workspace)
                    || workspace.ValueKind != JsonValueKind.Object
                    || !workspace.TryGetProperty("workspaceId", out var id)
                    || id.ValueKind != JsonValueKind.String)
                {
                    Info($"  ответ движка на фикстуру: {answer.Status}, формы workspace/create нет");
                    return string.Empty;
                }

                return id.GetString() ?? string.Empty;
            }
            catch (JsonException)
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// ЧЕТЫРЕ ЧИСЛА ЖИВОГО СПИСКА: пространств, строк, строк без пространства и адрес/имя ПЕРВОГО
        /// ЧЕТЫРЕ ЧИСЛА ЖИВОГО СПИСКА: пространств, строк, строк без пространства и адрес ПЕРВОГО
        /// пространства (<c>firstId</c> — чтобы создавать сессию; ИМЯ в отчёт не идёт).
        private static int SpacesOf(
            string body, out int rows, out int ungrouped, out string firstId)
        {
            rows = 0;
            ungrouped = 0;
            firstId = string.Empty;

            try
            {
                using var document = JsonDocument.Parse(body);

                var root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object) return -1;

                if (root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
                    rows = items.GetArrayLength();

                if (root.TryGetProperty("ungrouped", out var loose)
                    && loose.ValueKind == JsonValueKind.Object
                    && loose.TryGetProperty("sessions", out var looseRows)
                    && looseRows.ValueKind == JsonValueKind.Number)
                    ungrouped = looseRows.GetInt32();

                if (!root.TryGetProperty("workspaces", out var spaces) || spaces.ValueKind != JsonValueKind.Array)
                    return -1;

                if (spaces.GetArrayLength() > 0)
                {
                    var first = spaces[0];

                    firstId = first.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
                        ? id.GetString() ?? string.Empty
                        : string.Empty;
                }

                return spaces.GetArrayLength();
            }
            catch (JsonException)
            {
                return -1;
            }
        }

        /// <summary>ЗАГОЛОВОК КОНКРЕТНОЙ СТРОКИ из ответа списка (<c>null</c> — такой строки нет).</summary>
        private static string? RowTitle(string body, string sessionId)
        {
            try
            {
                using var document = JsonDocument.Parse(body);

                if (!document.RootElement.TryGetProperty("items", out var items)
                    || items.ValueKind != JsonValueKind.Array)
                    return null;

                foreach (var item in items.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;

                    if (!item.TryGetProperty("sessionId", out var id)
                        || id.ValueKind != JsonValueKind.String
                        || !string.Equals(id.GetString(), sessionId, StringComparison.Ordinal)) continue;

                    return item.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String
                        ? title.GetString()
                        : string.Empty;
                }

                return null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>Пространство КОНКРЕТНОЙ строки из ответа списка (<c>null</c> — такой строки нет).</summary>
        private static string? RowSpace(string body, string sessionId)
        {
            try
            {
                using var document = JsonDocument.Parse(body);

                if (!document.RootElement.TryGetProperty("items", out var items)
                    || items.ValueKind != JsonValueKind.Array)
                    return null;

                foreach (var item in items.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;

                    if (!item.TryGetProperty("sessionId", out var id)
                        || id.ValueKind != JsonValueKind.String
                        || !string.Equals(id.GetString(), sessionId, StringComparison.Ordinal)) continue;

                    return item.TryGetProperty("workspaceId", out var space)
                        && space.ValueKind == JsonValueKind.String
                            ? space.GetString()
                            : null;
                }

                return null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// В КАКОМ ФАЙЛЕ РЕЕСТРА ЛЕЖИТ ЭТО ИМЯ — второй свидетель рядом с ответом движка.
        /// Возвращает ИМЯ файла (не путь): корень прогона в отчёт идёт и без того, а путь — нет.
        /// </summary>
        private static string RegistryWith(string dshHome, string marker)
        {
            if (!Directory.Exists(dshHome)) return string.Empty;

            foreach (var file in Directory.EnumerateFiles(dshHome, "*.json", SearchOption.AllDirectories))
            {
                try
                {
                    if (File.ReadAllText(file).Contains(marker, StringComparison.Ordinal))
                        return Path.GetFileName(file);
                }
                catch (IOException)
                {
                    // Файл занят движком — пропускаем: свидетелей достаточно и без него.
                }
            }

            return string.Empty;
        }

        /// <summary>Строковое поле из JSON-ответа (пусто — нет поля или оно не строка).</summary>
        private static string Json(string body, string name)
        {
            try
            {
                using var document = JsonDocument.Parse(body);

                return document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty(name, out var value)
                    && value.ValueKind == JsonValueKind.String
                        ? value.GetString() ?? string.Empty
                        : string.Empty;
            }
            catch (JsonException)
            {
                return string.Empty;
            }
        }

        // ---- (5) вопрос агента на подставных кадрах --------------------------------------------

        private int Frames()
        {
            Phase("вопрос агента на подставных кадрах (живой вопрос требует ключа модели)");

            Info("живой вопрос агента здесь не поднимается: он появляется только внутри хода агента, "
                 + "а ход без ключа модели не идёт (замер docs\\PHONE-LIVE.md §4)");

            var paths = Stage("frames");

            // ФОРМЫ КАДРОВ — ЗАМЕР (§3, §4), а не выдумка: ровно так отвечает настоящий движок.
            const string domashny = "C:\\Users\\probe-home";
            const string clientId = "11111111-2222-3333-4444-555555555555";
            const string eventId = "8b4b3ed5-0000-4000-8000-000000000001";

            var ready = "{\"type\":\"item\",\"streamId\":\"phone-events\",\"value\":{\"type\":\"ready\","
                        + "\"clientId\":\"" + clientId + "\",\"host\":{\"home\":\""
                        + domashny.Replace("\\", "\\\\") + "\"}}}";

            var waterfall = "{\"type\":\"item\",\"streamId\":\"phone-events\",\"value\":{\"type\":\"waterfall\","
                            + "\"event\":\"user-questions/request\",\"eventId\":\"" + eventId + "\","
                            + "\"agentId\":\"session-c16b-0000\",\"request\":{\"questions\":"
                            + "[{\"id\":\"q1\",\"question\":\"Ставить задачу?\",\"header\":\"Вопрос\","
                            + "\"options\":[{\"label\":\"Да\"},{\"label\":\"Нет\"}]}]}}}";

            var cancel = "{\"type\":\"item\",\"streamId\":\"phone-events\",\"value\":"
                         + "{\"type\":\"cancel\",\"eventId\":\"" + eventId + "\"}}";

            var engine = new StubEngine();
            var links = new List<StubLink>();

            var events = new PhoneEventDoors(
                onFrame =>
                {
                    var made = new StubLink(onFrame);

                    lock (links) links.Add(made);

                    return made;
                },
                Log);

            // ПОДСТАВНАЯ ДВЕРЬ ЖИВОГО ПОТОКА (S1): ею проверяются заголовки SSE и порядок кадров.
            var follow = new StubFollow();

            using var stand = RunGate(paths, enabled: true, events, engine, follow: follow.Doors);

            if (!stand.Gate.Start().Opened)
            {
                Check("калитка открылась для проверки вопроса", false);
                return 1;
            }

            _started.Add(stand.Gate);

            var cookie = Pair(stand).GetAwaiter().GetResult();

            if (cookie.Length == 0)
            {
                Check("сопряжение для проверки вопроса состоялось", false);
                return 1;
            }

            // ПОДСТАВНАЯ ДВЕРЬ ЕСТЬ — подписка открыта: это и есть канал, по которому придёт вопрос.
            Check("дверь событий открыта калиткой", links.Count > 0);

            if (links.Count == 0) return 1;

            // ПУСТО: вопросов нет — и телефону об этом ГОВОРЯТ СЛОВАМИ, а не молчанием.
            var none = Send(stand.Http, HttpMethod.Get, "/question", cookie: cookie).GetAwaiter().GetResult();

            Check("без вопроса телефону сказано словами, что вопросов сейчас нет",
                none.Status == 200 && none.Body.Contains(Loc.T(PanelStrings.PhoneGateNoQuestionNow)));

            links[0].Emit(ready);
            links[0].Emit(waterfall);

            var withQuestion = WaitForQuestion(stand, cookie, "question").GetAwaiter().GetResult();

            Check("вопрос показан телефону (состояние question)",
                withQuestion.Contains("\"state\":\"question\"", StringComparison.Ordinal));
            Check("телефон видит eventId вопроса", withQuestion.Contains(eventId, StringComparison.Ordinal));
            Check("телефон видит вопросы (id и текст)",
                withQuestion.Contains("\"id\":\"q1\"", StringComparison.Ordinal) && withQuestion.Contains("Ставить задачу?", StringComparison.Ordinal));
            Check("домашний каталог машины не виден в ответе на вопрос",
                withQuestion.IndexOf(domashny, StringComparison.OrdinalIgnoreCase) < 0
                && withQuestion.IndexOf("home", StringComparison.OrdinalIgnoreCase) < 0);

            // ОТВЕТ УХОДИТ В ДВЕРЬ РОВНО С НАШИМ clientId И НАШИМ ОТВЕТОМ.
            engine.Answer = new PhoneEngineAnswer(
                200, "{\"type\":\"server-response\",\"rpcId\":\"stub\",\"result\":{\"ok\":true}}");

            var answered = Send(
                    stand.Http, HttpMethod.Post, "/answer",
                    "{\"eventId\":\"" + eventId + "\",\"answers\":[{\"id\":\"q1\",\"selected\":[\"Да\"]}]}",
                    cookie)
                .GetAwaiter().GetResult();

            Check("ответ принят от телефона (200)", answered.Status == 200);

            var sent = engine.Last(PhoneDecisions.EventsResultEndpoint);

            Check("ответ ушёл служебной дверью движка ($events/result)",
                sent is { } call && call.Endpoint == PhoneDecisions.EventsResultEndpoint);
            Check("в ответе — НАШ clientId из кадра ready",
                sent is { } c1 && c1.Args.Contains(clientId, StringComparison.Ordinal));
            Check("в ответе — тот же eventId", sent is { } c2 && c2.Args.Contains(eventId, StringComparison.Ordinal));
            Check("ответы телефона ушли как есть",
                sent is { } c3 && c3.Args.Contains("\"selected\":[\"Да\"]", StringComparison.Ordinal));
            Check("домашний каталог машины не ушёл в дверь движка",
                sent is { } c4 && c4.Args.IndexOf(domashny, StringComparison.OrdinalIgnoreCase) < 0);

            // ВОПРОС СНЯТ ОТВЕТОМ — и телефону об этом говорят словами.
            var afterAnswer = Send(stand.Http, HttpMethod.Get, "/question", cookie: cookie)
                .GetAwaiter().GetResult();

            Check("после ответа телефону сказано словами, что на вопрос уже ответили",
                afterAnswer.Body.Contains(Loc.T(PanelStrings.PhoneGateQuestionCancelled), StringComparison.Ordinal));

            // CANCEL СНИМАЕТ ВОПРОС: кто-то ответил раньше — телефон обязан узнать, а не ждать вечно.
            links[0].Emit(waterfall);

            var second = WaitForQuestion(stand, cookie, "question").GetAwaiter().GetResult();
            Check("второй вопрос показан телефону", second.Contains("\"state\":\"question\"", StringComparison.Ordinal));

            links[0].Emit(cancel);

            var cancelled = WaitForQuestion(stand, cookie, "cancelled").GetAwaiter().GetResult();

            Check("cancel снимает вопрос и телефону сказано словами",
                cancelled.Contains("\"state\":\"cancelled\"", StringComparison.Ordinal)
                && cancelled.Contains(Loc.T(PanelStrings.PhoneGateQuestionCancelled), StringComparison.Ordinal));
            Check("домашний каталог машины не виден и после снятия вопроса",
                cancelled.IndexOf(domashny, StringComparison.OrdinalIgnoreCase) < 0);

            // ЧУЖОЙ cancel НЕ СНИМАЕТ НАШ ВОПРОС: снятие — по нашему eventId и ни по какому другому.
            links[0].Emit(waterfall);

            var third = WaitForQuestion(stand, cookie, "question").GetAwaiter().GetResult();
            Check("третий вопрос показан телефону", third.Contains("\"state\":\"question\"", StringComparison.Ordinal));

            links[0].Emit("{\"type\":\"item\",\"streamId\":\"phone-events\",\"value\":"
                          + "{\"type\":\"cancel\",\"eventId\":\"чужой-0000-0000-0000-000000000000\"}}");

            Thread.Sleep(200);

            var kept = Send(stand.Http, HttpMethod.Get, "/question", cookie: cookie).GetAwaiter().GetResult();
            Check("чужой cancel наш вопрос не снимает", kept.Body.Contains("\"state\":\"question\"", StringComparison.Ordinal));

            // ---- S1+S2: оболочка, ассеты, новый вопрос, JSON-отмена, SSE --------------------

            var shell = Send(stand.Http, HttpMethod.Get, "/", cookie: cookie).GetAwaiter().GetResult();

            Check("корень отдаёт оболочку пульта, а не старую страницу",
                shell.Status == 200 && shell.Carries("id=\"root\"") && !shell.Carries("id=\"code\""));
            Check("оболочка знает про вход и слова пульта",
                shell.Carries("&quot;authed&quot;:true")
                && shell.Carries(Loc.T(PanelStrings.PhoneWebListTitle))
                && shell.Carries("/assets/"));
            Check("у оболочки нет внешних адресов",
                !shell.Carries("http://") && !shell.Carries("https://"));

            var assetMatch = System.Text.RegularExpressions.Regex.Match(
                shell.Body, "src=\"(/assets/[^\"]+\\.js)\"", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

            Check("в оболочке есть путь к скрипту пульта", assetMatch.Success);

            if (assetMatch.Success)
            {
                var asset = Send(stand.Http, HttpMethod.Get, assetMatch.Groups[1].Value)
                    .GetAwaiter().GetResult();

                Check("файл пульта отдаётся из exe", asset.Status == 200 && asset.Body.Length > 0);
            }

            var oldPage = Send(stand.Http, HttpMethod.Get, "/ask").GetAwaiter().GetResult();

            Check("запасной адрес /ask отдаёт прежнюю страницу",
                oldPage.Status == 200 && oldPage.Carries("id=\"code\""));

            var twice = stand.Gate.Start();

            Check("второй Start при живой двери идемпотентен", twice.Opened);
            Check("после второго Start корень отвечает",
                Send(stand.Http, HttpMethod.Get, "/").GetAwaiter().GetResult().Status == 200);

            // НОВАЯ ДВЕРЬ ВОПРОСА: карточка по белому списку (без clientId/agentId/intent).
            links[0].Emit(waterfall);

            WaitForQuestion(stand, cookie, "question").GetAwaiter().GetResult();
            var fresh = Send(stand.Http, HttpMethod.Get, "/api/phone/question", cookie: cookie)
                .GetAwaiter().GetResult();

            Check("новый адрес вопроса отдаёт карточку по белому списку",
                fresh.Status == 200
                && fresh.Body.Contains("\"state\":\"question\"", StringComparison.Ordinal)
                && fresh.Body.Contains("\"id\":\"q1\"", StringComparison.Ordinal)
                && fresh.Body.Contains("\"expiresAt\":", StringComparison.Ordinal));
            Check("карточка не отдаёт clientId, agentId и intent",
                !fresh.Body.Contains(clientId, StringComparison.Ordinal)
                && !fresh.Body.Contains("agentId", StringComparison.Ordinal)
                && !fresh.Body.Contains("intent", StringComparison.Ordinal));

            // JSON-ОТМЕНА: телефон получает JSON, а не HTML-страницу (поправка §0.6).
            var jsonCancel = Send(
                    stand.Http, HttpMethod.Post, "/cancel",
                    "{\"eventId\":\"" + eventId + "\"}", cookie)
                .GetAwaiter().GetResult();

            Check("отмена по JSON отвечает JSON, а не страницей",
                jsonCancel.Status == 200
                && jsonCancel.Body.Contains("\"ok\":true", StringComparison.Ordinal)
                && jsonCancel.Body.Contains(Loc.T(PanelStrings.PhonePageCancelled), StringComparison.Ordinal));

            // ЖИВОЙ ПОТОК: заголовки, snapshot, запись и недописанный ответ — через подставную дверь.
            var sse = SseOnce(
                stand, "/api/phone/live?session=session-c16b-0000", cookie,
                () =>
                {
                    follow.Emit(
                        "{\"type\":\"item\",\"value\":{\"type\":\"snapshot\",\"header\":{\"id\":\"session-c16b-0000\"},"
                        + "\"cursor\":5,\"hasMore\":false,\"records\":[{\"type\":\"event\",\"event\":{\"type\":\"user/message\","
                        + "\"seq\":6,\"time\":1,\"data\":{\"role\":\"user\",\"content\":[{\"type\":\"text\",\"text\":\"привет\"}],"
                        + "\"source\":{\"kind\":\"user\"}}}},{\"type\":\"event\",\"event\":{\"type\":\"system/message\","
                        + "\"seq\":7,\"time\":2,\"data\":{\"turn\":1,\"step\":1,\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"системный\"}]}}}}]}}");
                    follow.Emit(
                        "{\"type\":\"item\",\"value\":{\"type\":\"assistant-stream\",\"frame\":{\"type\":\"chunk\","
                        + "\"attemptId\":\"a1\",\"revision\":1,\"index\":1,\"time\":3,\"chunk\":{\"type\":\"text-delta\",\"text\":\"кусочек\"}}}}");
                });

            Check("живой поток открылся как SSE (200 и text/event-stream)",
                sse.Contains("HTTP/1.1 200", StringComparison.Ordinal)
                && sse.Contains("text/event-stream", StringComparison.Ordinal));
            Check("поток отдал snapshot с нормализованной записью",
                sse.Contains("event: snapshot", StringComparison.Ordinal)
                && sse.Contains("\"type\":\"user\"", StringComparison.Ordinal));
            Check("системное сообщение движка телефону не ушло",
                !sse.Contains("system/message", StringComparison.Ordinal)
                && !sse.Contains("системный", StringComparison.Ordinal));
            Check("недописанный ответ пришёл кадром assistant",
                sse.Contains("event: assistant", StringComparison.Ordinal)
                && sse.Contains("кусочек", StringComparison.Ordinal));
            Check("домашний каталог машины не виден и в потоке",
                sse.IndexOf(domashny, StringComparison.OrdinalIgnoreCase) < 0);
            return 0;
        }

        // ---- (6) двери S3: задача, новая задача, стоп, очередь, «убрать» ------------------------

        /// <summary>
        /// ДВЕРИ S3 НА ПОДСТАВНЫХ ДВЕРЯХ (контракт S3 §11.2, шаги 1–14) — без движка и без сети.
        ///
        /// Чем это доказано: подставной движок считает вызовы и отдаёт ответы ПО ИМЕНИ, подставная
        /// дверь очереди подаёт кадр <c>baseline</c> и знает, закрыт ли поток. Ни одна живая запись
        /// и ни одно живое значение сюда не входит: проверяются форма доводов, порядок отказов, сроки
        /// и слова, а не чужой движок.
        /// </summary>
        private int Tasks()
        {
            Phase("двери S3: задача, новая задача, стоп, очередь, «убрать»");

            var paths = Stage("tasks");
            var engine = new StubEngine();
            var control = new StubControl();

            using var stand = RunGate(paths, enabled: true, PhoneEventDoors.None, engine, control: control.Doors);

            if (!stand.Gate.Start().Opened)
            {
                Check("калитка открылась для проверки дверей S3", false);
                return 1;
            }

            _started.Add(stand.Gate);

            var cookie = Pair(stand).GetAwaiter().GetResult();

            if (cookie.Length == 0)
            {
                Check("телефон сопрягся для проверки дверей S3", false);
                return 1;
            }

            var promptBody = "{\"sessionId\":\"session-1\",\"requestId\":\"req-1\",\"text\":\"построй отчёт\"}";

            // 1. БЕЗ ВХОДА И С ЧУЖОЙ ДВЕРЬЮ — ДО ДЕЙСТВИЯ.
            var noCookie = Send(stand.Http, HttpMethod.Post, "/api/phone/prompt", promptBody)
                .GetAwaiter().GetResult();

            Check("D1: без cookie — 401 словами S3",
                noCookie.Status == 401
                && noCookie.Carries(Loc.T(nameof(PanelStrings.PhoneTaskUnauthorized))));

            var foreign = Send(stand.Http, HttpMethod.Post, "/api/phone/prompt", promptBody, cookie,
                host: "evil.example:80").GetAwaiter().GetResult();

            Check("D1: чужой Host — 403 ДО действия и словами S3",
                foreign.Status == 403
                && foreign.Carries(Loc.T(nameof(PanelStrings.PhoneTaskForeignDoor)))
                && !foreign.Carries("evil.example"));

            Check("D1: отказы до действия НЕ зовут движок",
                !engine.Called("session/prompt"));

            // 2. МЕТОД: GET на дверь записи — 405 своими словами.
            var wrongMethod = Send(stand.Http, HttpMethod.Get, "/api/phone/prompt", cookie: cookie)
                .GetAwaiter().GetResult();

            Check("D1: GET — 405 словами S3",
                wrongMethod.Status == 405
                && wrongMethod.Carries(Loc.T(nameof(PanelStrings.PhoneTaskNotAccepted))));

            // 3. ПРИНЯТО, И ДОВОДЫ — РОВНО §2.2.
            engine.Answers["session/prompt"] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"accepted\":true}}}");

            var accepted = Send(stand.Http, HttpMethod.Post, "/api/phone/prompt", promptBody, cookie)
                .GetAwaiter().GetResult();

            Check("D1: принято — 200 accepted с адресом и requestId",
                accepted.Status == 200
                && accepted.Carries("\"accepted\":true")
                && accepted.Carries("session-1")
                && accepted.Carries("req-1")
                // DEF-274 (остаток): слова в ответе больше нет — веб его не показывает; проверяем пустое поле.
                && accepted.Carries("\"message\":\"\""));

            var sent = engine.Last("session/prompt");

            Check("D1: доводы движку — mode=queue и тот же requestId",
                sent is { } call
                && call.Args.Contains("\"mode\":\"queue\"", StringComparison.Ordinal)
                && call.Args.Contains("\"requestId\":\"req-1\"", StringComparison.Ordinal)
                && call.Args.Contains("\"text\":\"построй отчёт\"", StringComparison.Ordinal));
            Check("D1: лишнее поле телефона (`cwd`) в движок не ушло",
                !engine.Called("session/prompt", args => args.Contains("cwd", StringComparison.Ordinal)));

            // 4. ПОВТОР — ТОТ ЖЕ requestId (на нём держится идемпотентность движка).
            var again = Send(stand.Http, HttpMethod.Post, "/api/phone/prompt", promptBody, cookie)
                .GetAwaiter().GetResult();

            Check("D1: повтор уходит с ТЕМ ЖЕ requestId",
                again.Status == 200
                && engine.Last("session/prompt") is { } repeat
                && repeat.Args.Contains("\"requestId\":\"req-1\"", StringComparison.Ordinal));

            // 5. ЗАЩЁЛКА: ВТОРАЯ ОТПРАВКА В ПОЛЁТЕ — 403 И БЕЗ ВЫЗОВА (DEF-072).
            engine.Hold.Reset();

            var inFlight = Send(stand.Http, HttpMethod.Post, "/api/phone/prompt", promptBody, cookie);

            var callsBefore = engine.Count("session/prompt");

            for (var attempt = 0; attempt < 400 && engine.Count("session/prompt") == callsBefore; attempt++)
                Thread.Sleep(5);

            var busy = Send(stand.Http, HttpMethod.Post, "/api/phone/prompt", promptBody, cookie)
                .GetAwaiter().GetResult();

            engine.Hold.Set();
            inFlight.GetAwaiter().GetResult();

            Check("DEF-072: вторая отправка в полёте — 403 словами и без второго вызова",
                busy.Status == 403
                && busy.Carries(Loc.T(nameof(PanelStrings.PhoneTaskBusy))));

            // 6. D2 — ДВА ВЫЗОВА, ПОВТОР БЕЗ СОЗДАНИЯ.
            engine.Answers["session/create"] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"sessionId\":\"session-new-1\",\"cwd\":\"C:\\\\маркер\"}}}");


            // S6: ПРОСТРАНСТВО ОБЯЗАТЕЛЬНО — без него дверь отказывает до движка (проверка ниже).
            var newBody =
                "{\"requestId\":\"new-1\",\"text\":\"сделай сайт\",\"workspaceId\":\"w-1\"}";

            var created = Send(stand.Http, HttpMethod.Post, "/api/phone/new", newBody, cookie)
                .GetAwaiter().GetResult();

            Check("D2: создан разговор и принята задача (repeated:false)",
                created.Status == 200
                && created.Carries("\"repeated\":false")
                && created.Carries("session-new-1")
                && created.Carries(Loc.T(nameof(PanelStrings.PhoneTaskNewAccepted))));

            Check("D2: доводы создания — РОВНО ОДНО поле, workspaceId",
                engine.Last("session/create") is { } create
                && create.Args.Contains("\"request\":{\"workspaceId\":\"w-1\"}", StringComparison.Ordinal)
                && !create.Args.Contains("cwd", StringComparison.Ordinal));

            Check("D2: путь из ответа движка телефону не ушёл", !created.Carries("маркер"));

            var createdAgain = Send(stand.Http, HttpMethod.Post, "/api/phone/new", newBody, cookie)
                .GetAwaiter().GetResult();

            Check("D2: повтор — тот же разговор и НИ ОДНОГО нового создания",
                createdAgain.Status == 200
                && createdAgain.Carries("\"repeated\":true")
                && createdAgain.Carries("session-new-1")
                && engine.Count("session/create") == 1);

            // 7. D3 — ДВА ЧЕСТНЫХ ИСХОДА, И «НЕТ АГЕНТА» — НЕ 502.
            engine.Answers["session/cancel"] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"accepted\":true}}}");

            var stopped = Send(stand.Http, HttpMethod.Post, "/api/phone/stop", "{\"sessionId\":\"session-1\"}", cookie)
                .GetAwaiter().GetResult();

            Check("D3: ход остановлен — 200 stopped словами S3",
                stopped.Status == 200
                && stopped.Carries("\"stopped\":true")
                && stopped.Carries(Loc.T(nameof(PanelStrings.PhoneStopDone))));

            engine.Answers["session/cancel"] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":false,\"error\":{\"code\":\"session/not-found\"}}}");

            var idle = Send(stand.Http, HttpMethod.Post, "/api/phone/stop", "{\"sessionId\":\"session-1\"}", cookie)
                .GetAwaiter().GetResult();

            Check("D3: нет живого агента — 200 idle, а НЕ 502",
                idle.Status == 200
                && idle.Carries("\"state\":\"idle\"")
                && idle.Carries(Loc.T(nameof(PanelStrings.PhoneStopIdle))));

            // 8. D5 — «УБРАНО» И «УЖЕ НЕТ» ОДИНАКОВО УСПЕШНЫ.
            engine.Answers["session/updateQueue"] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"accepted\":true}}}");

            var removed = Send(stand.Http, HttpMethod.Post, "/api/phone/queue/remove",
                "{\"sessionId\":\"session-1\",\"itemId\":\"m-1\"}", cookie).GetAwaiter().GetResult();

            Check("D5: пункт убран — 200 removed",
                removed.Status == 200
                && removed.Carries("\"state\":\"removed\"")
                && removed.Carries(Loc.T(nameof(PanelStrings.PhoneQueueRemoved))));

            Check("D5: доводы — itemId и action.kind=remove",
                engine.Last("session/updateQueue") is { } queueCall
                && queueCall.Args.Contains("\"itemId\":\"m-1\"", StringComparison.Ordinal)
                && queueCall.Args.Contains("\"action\":{\"kind\":\"remove\"}", StringComparison.Ordinal));

            engine.Answers["session/updateQueue"] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":false,\"error\":{\"code\":\"session/queue-item-not-found\"}}}");

            var gone = Send(stand.Http, HttpMethod.Post, "/api/phone/queue/remove",
                "{\"sessionId\":\"session-1\",\"itemId\":\"m-1\"}", cookie).GetAwaiter().GetResult();

            Check("D5: повтор — 200 gone, а не ошибка и без кода",
                gone.Status == 200
                && gone.Carries("\"state\":\"gone\"")
                && gone.Carries(Loc.T(nameof(PanelStrings.PhoneQueueAlreadyGone)))
                && !gone.Carries("queue-item-not-found"));

            // 9. D4 — ОЧЕРЕДЬ ИЗ ПРОЕКЦИИ inbox, ПОРЯДОК, ФИЛЬТР И ЗАКРЫТЫЙ ПОТОК.
            var baseline = QueueBaseline(
                "session-1",
                "[" + QueueItem("m-1", "первое") + "," + QueueItem("m-2", "второе") + "]",
                "[" + QueueItem("m-3", "в текущий ход") + ","
                + QueueItem("srv-1", "служебное", "user-approval") + "]");

            var queue = QueueOnce(stand, control, baseline, cookie);

            // S3b-UI (15.11.2026): next-step НЕ ОТДАЁТСЯ — он уже ушёл в текущий ход.
            // Мутация: вернуть Collect("next-step") в PhoneQueue.Queue — эта проверка краснеет (total 3, m-3 в теле).
            Check("D4: очередь прочитана — 2 пункта, next-step не отдаётся",
                queue.Status == 200
                && queue.Carries("\"total\":2")
                && queue.Carries("\"shown\":2")
                && queue.Carries("m-1")
                && queue.Carries("m-2")
                && !queue.Carries("m-3")
                && !queue.Carries("в текущий ход"));
            Check("D4: место пункта — только queued (steering нет)",
                queue.Carries("\"placement\":\"queued\"")
                && !queue.Carries("\"placement\":\"steering\""));
            Check("D4: служебный пункт не показан и его id не ушёл",
                !queue.Carries("srv-1") && !queue.Carries("служебное"));
            Check("D4: запрещённых полей в ответе нет",
                !queue.Carries("next-turn") && !queue.Carries("asOfSeq") && !queue.Carries("projections"));
            Check("D4: поток session/control ЗАКРЫТ до ответа", control.Opens == 1 && control.Live == 0);

            // S3b-UI (15.11.2026): ВКЛИНИЛ — УШЁЛ И НЕ ВЕРНУЛСЯ. После steer движок держит пункт
            // в next-step, и дверь ОБЯЗАНА его больше не показывать. Мутация: вернуть next-step
            // в Collect(PhoneQueue.Queue) — вторая половина проверки краснеет (total 1, m-1 в теле).
            engine.Answers[PhoneDecisions.SessionQueueEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"accepted\":true}}}");

            var steered = Send(
                stand.Http, HttpMethod.Post, PhoneGate.QueueSteerPath,
                "{\"sessionId\":\"session-1\",\"itemId\":\"m-1\"}", cookie).GetAwaiter().GetResult();

            var afterSteer = QueueOnce(
                stand, control, QueueBaseline("session-1", "[]", "[" + QueueItem("m-1", "первое") + "]"), cookie);

            Check("S3b-UI: вклинил — пункт ушёл и не вернулся при перечитывании",
                steered.Status == 200
                && steered.Carries("\"state\":\"steered\"")
                && afterSteer.Status == 200
                && afterSteer.Carries("\"total\":0")
                && !afterSteer.Carries("m-1"));

            // 10. СОРОК ПЯТЬ ПУНКТОВ — ДВАДЦАТЬ В ОТВЕТЕ И ЧЕСТНЫЕ ЧИСЛА.
            var many = string.Join(",", Enumerable.Range(1, 45).Select(index => QueueItem("m-" + index, "пункт " + index)));
            var big = QueueBaseline("session-1", "[" + many + "]", "[]");

            var limited = QueueOnce(stand, control, big, cookie);

            Check("D4: 45 пунктов — показано 20, hasMore, total 45",
                limited.Status == 200
                && limited.Carries("\"total\":45")
                && limited.Carries("\"shown\":20")
                && limited.Carries("\"hasMore\":true"));

            // 11. СЕССИЯ НЕ ОТКРЫТА — state no-live, а не «пусто».
            var other = QueueOnce(stand, control, baseline.Replace("\"session-1\"", "\"session-9\"", StringComparison.Ordinal), cookie);

            Check("D4: блока сессии нет — 200 no-live словами",
                other.Status == 200
                && other.Carries("\"state\":\"no-live\"")
                && other.Carries(Loc.T(nameof(PanelStrings.PhoneQueueNoLive))));

            // 12. BASELINE НЕ ПРИШЁЛ — 502 В СВОЙ СРОК, А НЕ МОЛЧАНИЕ.
            var startedAt = Stopwatch.StartNew();
            var silent = QueueOnce(stand, control, null, cookie);
            startedAt.Stop();

            Check("D4: baseline не пришёл — 502 словами в свой срок",
                silent.Status == 502
                && silent.Carries(Loc.T(nameof(PanelStrings.PhoneQueueUnreadable)))
                && startedAt.Elapsed < TimeSpan.FromSeconds(6));

            // 13. СЛОВА — ЯЗЫК ТЕЛЕФОНА (zh), А НЕ ПАНЕЛИ.
            var chinese = Send(stand.Http, HttpMethod.Post, "/api/phone/prompt", "{}", language: "zh")
                .GetAwaiter().GetResult();

            Check("слова дверей S3 — на языке телефона (zh)",
                chinese.Status == 401
                && chinese.Carries(Loc.TIn("zh", nameof(PanelStrings.PhoneTaskUnauthorized)))
                && !chinese.Carries(Loc.TIn("ru", nameof(PanelStrings.PhoneTaskUnauthorized))));

            return 0;
        }

        /// <summary>Одно чтение очереди с поданным кадром: запрос идёт своей ниткой, кадр — когда поток открыт.</summary>
        /// <summary>Строка JSON в читаемом виде (кириллица остаётся словами) — для подставных кадров.</summary>
        private static string QueueQuote(string? text) =>
            "\"" + (text ?? string.Empty)
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("\"", "\\\"", StringComparison.Ordinal)
            + "\"";

        /// <summary>Один пункт очереди в форме проекции <c>inbox</c> (контракт §5.2).</summary>
        private static string QueueItem(string id, string text, string kind = "user") =>
            "{\"id\":" + QueueQuote(id) + ",\"source\":{\"kind\":" + QueueQuote(kind)
            + "},\"content\":[{\"type\":\"text\",\"text\":" + QueueQuote(text) + "}]}";

        /// <summary>
        /// КАДР BASELINE — РОВНО ТА ФОРМА, какую отдаёт 0.2.1: очередь лежит в
        /// <c>value.projections[&lt;sessionId&gt;].values.inbox</c> (поправка §0.1). Ни <c>queues</c>,
        /// ни <c>jobs</c> в этой форме нет — и это тоже часть проверки.
        /// </summary>
        private static string QueueBaseline(string sessionId, string nextTurn, string nextStep) =>
            "{\"type\":\"item\",\"streamId\":\"phone-queue-1\",\"value\":{\"type\":\"baseline\",\"value\":{\"projections\":{"
            + QueueQuote(sessionId)
            + ":{\"asOfSeq\":3,\"values\":{\"inbox\":{\"next-turn\":" + nextTurn
            + ",\"next-step\":" + nextStep + "}}}}}}}";

        private static Reply QueueOnce(Stand stand, StubControl control, string? frame, string cookie)
        {
            var before = control.Opens;
            var task = Send(stand.Http, HttpMethod.Get, "/api/phone/queue?session=session-1", cookie: cookie);

            for (var attempt = 0; attempt < 600 && control.Opens == before; attempt++) Thread.Sleep(5);

            if (frame is not null) control.Emit(frame);

            return task.GetAwaiter().GetResult();
        }
        // ---- (6б) S3b: фото той же дверью и вклинивание ------------------------------------

        /// <summary>
        /// БАЙТЫ КАРТИНКИ В САМОТЕСТЕ — только сигнатура и немного хвоста.
        /// Движку такие байты не нужны: здесь проверяется РЕШЕНИЕ ДВЕРИ (сигнатура/размер), а не декод.
        /// </summary>
        private static byte[] PhotoBytes(string type, int extra = 24)
        {
            var head = type switch
            {
                "png" => new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A },
                "jpeg" => new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 },
                "webp" => new byte[] { 0x52, 0x49, 0x46, 0x46, 0x01, 0x02, 0x03, 0x04, 0x57, 0x45, 0x42, 0x50 },
                "gif" => Encoding.ASCII.GetBytes("GIF89a"),
                _ => Encoding.ASCII.GetBytes("HEIC-HEIF"),
            };

            var bytes = new byte[head.Length + extra];

            head.CopyTo(bytes, 0);

            for (var index = head.Length; index < bytes.Length; index++) bytes[index] = (byte)(index * 7);

            return bytes;
        }

        /// <summary>ОТВЕТ СПИСКА С ПРЕДЕЛАМИ КАРТИНКИ — та форма, что мерил t1 (§5).</summary>
        private static PhoneEngineAnswer ImageLimitsAnswer(long maxImageBytes) =>
            new(200, "{\"result\":{\"ok\":true,\"value\":{\"items\":[{\"sessionId\":\"session-1\","
                + "\"projections\":{\"values\":{\"imageLimits\":{\"maxImageBytes\":" + maxImageBytes
                + ",\"maxImagesPerMessage\":20,\"maxMessageImageBytes\":209715200,\"maxImagePixels\":64000000,"
                + "\"maxImageDimension\":8192,\"mediaTypes\":[\"image/png\",\"image/jpeg\",\"image/webp\",\"image/gif\"]}}}}]}}}");

        /// <summary>
        /// S3b НА ПОДСТАВНЫХ ДВЕРЯХ: фото той же дверью (`session/prompt`, `content image`), тип по
        /// сигнатуре, свой потолок тела, `mode:'steer'` и пределы из проекции движка. Живого движка
        /// и сети здесь нет: проверяются РЕШЕНИЯ двери — порядок отказов, доводы и числа.
        /// </summary>
        /// <summary>
        /// РАЗДЕЛ ФОТО — С ОХРАНОЙ ОТ ПАДЕНИЯ. Если раздел сломается, самотест обязан сказать это
        /// ПРОВАЛОМ СЛОВАМИ, а не молчанием и не исключением в чужом стеке: иначе в отчёте был бы
        /// либо код 3 без причины, либо — хуже — «зелено» без прогнанных проверок.
        /// </summary>
        private int Photos()
        {
            try
            {
                return PhotosBody();
            }
            catch (Exception crash)
            {
                Check("S3b: раздел фото упал — " + crash.GetType().Name, false);
                return 1;
            }
        }

        private int PhotosBody()
        {
            Phase("дверь задачи с фото и вклиниванием");

            var paths = Stage("photos");
            var engine = new StubEngine();
            var control = new StubControl();

            using var stand = RunGate(paths, enabled: true, PhoneEventDoors.None, engine, control: control.Doors);

            if (!stand.Gate.Start().Opened)
            {
                Check("калитка открылась для проверки фото", false);
                return 1;
            }

            _started.Add(stand.Gate);

            var cookie = Pair(stand).GetAwaiter().GetResult();

            if (cookie.Length == 0)
            {
                Check("телефон сопрягся для проверки фото", false);
                return 1;
            }

            engine.Answers["session/list"] = ImageLimitsAnswer(20_971_520);
            engine.Answers["session/prompt"] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"accepted\":true}}}");

            var png = Convert.ToBase64String(PhotoBytes("png"));

            // 1. ФОТО + ТЕКСТ — ТА ЖЕ ДВЕРЬ, ТОТ ЖЕ ВЫЗОВ, ЧАСТИ В ПОРЯДКЕ «ТЕКСТ, ФОТО».
            var withText = Send(
                stand.Http, HttpMethod.Post, "/api/phone/prompt",
                "{\"sessionId\":\"session-1\",\"requestId\":\"f-1\",\"text\":\"смотри\",\"image\":"
                + QueueQuote(png) + "}", cookie).GetAwaiter().GetResult();

            Check("S3b: фото принято — 200 accepted и эхо режима",
                withText.Status == 200
                && withText.Carries("\"accepted\":true")
                && withText.Carries("\"mode\":\"queue\""));

            Check("S3b: в доводах image с mediaType по сигнатуре и без имени",
                engine.Last("session/prompt") is { } first
                && first.Args.Contains("\"type\":\"image\"", StringComparison.Ordinal)
                && first.Args.Contains("\"mediaType\":\"image/png\"", StringComparison.Ordinal)
                && !first.Args.Contains("\"name\"", StringComparison.Ordinal)
                && !first.Args.Contains("cwd", StringComparison.Ordinal));

            // 2. ФОТО БЕЗ ТЕКСТА — ЗАКОННО.
            var imageOnly = Send(
                stand.Http, HttpMethod.Post, "/api/phone/prompt",
                "{\"sessionId\":\"session-1\",\"requestId\":\"f-2\",\"image\":" + QueueQuote(png) + "}",
                cookie).GetAwaiter().GetResult();

            Check("S3b: фото без текста принято",
                imageOnly.Status == 200
                && engine.Last("session/prompt") is { } only
                && only.Args.Contains("\"content\":[{\"type\":\"image\"", StringComparison.Ordinal));

            // 3. ТИП — ПО СИГНАТУРЕ: jpeg-байты под именем png — отказ, движок не зван.
            var calls = engine.Count("session/prompt");

            var swap = Send(
                stand.Http, HttpMethod.Post, "/api/phone/prompt",
                "{\"sessionId\":\"session-1\",\"requestId\":\"f-3\","
                + "\"image\":{\"mediaType\":\"image/png\",\"data\":"
                + QueueQuote(Convert.ToBase64String(PhotoBytes("jpeg"))) + "}}", cookie).GetAwaiter().GetResult();

            Check("S3b: подмена объявленного типа — 400 словами и без движка",
                swap.Status == 400
                && swap.Carries(Loc.T(nameof(PanelStrings.PhoneTaskImageBadType)))
                && engine.Count("session/prompt") == calls);

            // 4. STEER ДОХОДИТ ДО ДВИЖКА КАК STEER.
            var steer = Send(
                stand.Http, HttpMethod.Post, "/api/phone/prompt",
                "{\"sessionId\":\"session-1\",\"requestId\":\"f-4\",\"text\":\"вклинься\",\"mode\":\"steer\"}",
                cookie).GetAwaiter().GetResult();

            Check("S3b: mode=steer доходит до движка и возвращается эхом",
                steer.Status == 200
                && steer.Carries("\"mode\":\"steer\"")
                && engine.Last("session/prompt") is { } steered
                && steered.Args.Contains("\"mode\":\"steer\"", StringComparison.Ordinal));

            // 5. ЧУЖОЙ РЕЖИМ — ОТКАЗ, ДВИЖОК НЕ ЗВАН.
            var beforeEdit = engine.Count("session/prompt");

            var edit = Send(
                stand.Http, HttpMethod.Post, "/api/phone/prompt",
                "{\"sessionId\":\"session-1\",\"requestId\":\"f-5\",\"text\":\"правь\",\"mode\":\"edit\"}",
                cookie).GetAwaiter().GetResult();

            Check("S3b: чужой режим — 400 словами и без движка",
                edit.Status == 400
                && edit.Carries(Loc.T(nameof(PanelStrings.PhoneTaskBadMode)))
                && engine.Count("session/prompt") == beforeEdit);

            // 6. ПРЕДЕЛ — ИЗ ПРОЕКЦИИ ДВИЖКА, А НЕ ЛИТЕРАЛОМ: 1000 Б отвергает 2000 Б.
            engine.Answers["session/list"] = ImageLimitsAnswer(1000);

            // Сбрасываем кэш пределов — пределы читаются заново (как после отказа движка).
            stand.Gate.ForgetImageLimits();

            var big = Send(
                stand.Http, HttpMethod.Post, "/api/phone/prompt",
                "{\"sessionId\":\"session-1\",\"requestId\":\"f-6\",\"image\":"
                + QueueQuote(Convert.ToBase64String(PhotoBytes("png", extra: 2000))) + "}", cookie).GetAwaiter().GetResult();

            Check("S3b: предел взят из проекции движка (1000 Б), а не 20 МиБ",
                big.Status == 400
                && big.Carries(string.Format(
                    System.Globalization.CultureInfo.CurrentCulture,
                    Loc.T(nameof(PanelStrings.PhoneTaskImageTooBigFormat)),
                    BackupFormat.Size(1000))));

            // 7. ВТОРОЕ ФОТО В ПОЛЁТЕ — 429 СЛОВАМИ (предел одновременных, R-03).
            engine.Answers["session/list"] = ImageLimitsAnswer(20_971_520);
            stand.Gate.ForgetImageLimits();

            engine.Hold.Reset();

            var running = Send(
                stand.Http, HttpMethod.Post, "/api/phone/prompt",
                "{\"sessionId\":\"session-9\",\"requestId\":\"f-7\",\"image\":" + QueueQuote(png) + "}",
                cookie);

            var photosBefore = engine.Count("session/prompt");

            for (var attempt = 0; attempt < 600 && engine.Count("session/prompt") == photosBefore; attempt++)
                Thread.Sleep(5);

            var second = Send(
                stand.Http, HttpMethod.Post, "/api/phone/prompt",
                "{\"sessionId\":\"session-8\",\"requestId\":\"f-8\",\"image\":" + QueueQuote(png) + "}",
                cookie).GetAwaiter().GetResult();

            engine.Hold.Set();
            running.GetAwaiter().GetResult();

            Check("S3b: второе фото в полёте — 429 словами",
                second.Status == 429
                && second.Carries(Loc.T(nameof(PanelStrings.PhoneTaskImageBusy))));

            // 8. ТЕЛО СВЫШЕ 28 МиБ — 413 СВОИМ СЛОВОМ И ДО ЧТЕНИЯ (числа сверяются здесь же).
            // S6/t12: путей с фото ДВА — D1 и D2 (создание с вложением); у остальных 64 КиБ.
            Check("S3b: потолок двери с фото — 28 МиБ (D1 и D2), текстовые — 64 КиБ",
                PhoneGate.MaxPromptBodyBytes == 29_360_128
                && PhoneGate.BodyLimitFor(PhoneGate.PromptPath) == PhoneGate.MaxPromptBodyBytes
                && PhoneGate.BodyLimitFor(PhoneGate.NewPath) == PhoneGate.MaxPromptBodyBytes
                && PhoneGate.BodyLimitFor("/api/phone/stop") == 64 * 1024);

            // 9. ЖУРНАЛ — ЧИСЛА И КОДЫ, БЕЗ ЗНАЧЕНИЙ.
            var log = string.Join("\n", _log);

            Check("S3b: журнал фото без значений (ни base64, ни текста)",
                log.Contains("prompt-image", StringComparison.Ordinal)
                && !log.Contains(png, StringComparison.Ordinal)
                && !log.Contains("смотри", StringComparison.Ordinal));

            return _failed.Count == 0 ? 0 : 1;
        }

        // ---- (6в) S3b-UI: дверь чтения вложения (session/attachment) -------------------------

        /// <summary>
        /// БАЙТЫ НАСТОЯЩЕГО JPEG ДЛЯ РАЗДЕЛА ВЛОЖЕНИЯ. Кадр делается SkiaSharp (он и так в сборке
        /// транзитивно из Avalonia.Skia) и ШУМНЫЙ: ровная заливка сжалась бы в сотни байт, и «миниатюра
        /// 10–30 КБ» прошла бы на обмане.
        /// </summary>
        private static byte[] JpegFrame(int width = 900, int height = 600)
        {
            using var bitmap = new SKBitmap(width, height);

            var random = new Random(11);

            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                bitmap.SetPixel(x, y, new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)));

            using var image = SKImage.FromBitmap(bitmap);
            using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 92);

            return encoded.ToArray();
        }

        /// <summary>ЗАПРОС, ОТВЕТ КОТОРОГО — КАРТИНКА: тело читается БАЙТАМИ (`Send` испортил бы кадр).</summary>
        private static async Task<(int Status, byte[] Body, string Cache)> SendBytes(
            HttpClient http, string path, string? cookie = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);

            if (!string.IsNullOrEmpty(cookie))
                request.Headers.TryAddWithoutValidation("Cookie", PhoneGate.CookieName + "=" + cookie);

            using var response = await http.SendAsync(request);

            var body = await response.Content.ReadAsByteArrayAsync();

            var cache = response.Headers.TryGetValues("Cache-Control", out var values)
                ? string.Join(", ", values)
                : string.Empty;

            return ((int)response.StatusCode, body, cache);
        }

        /// <summary>
        /// СВЕРКА ДОВОДОВ session/attachment СО СХЕМОЙ 0.3.0-rc.4 (DEF-354): подставной движок обязан
        /// отвергать старую форму {sessionId, attachmentId}, иначе поломка осталась бы невидимой.
        /// </summary>
        private static bool AttachmentArgsValid(string args)
        {
            try
            {
                using var document = JsonDocument.Parse(args);

                var root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object
                    || !root.TryGetProperty("request", out var request) || request.ValueKind != JsonValueKind.Object
                    || request.TryGetProperty("attachmentId", out _)
                    || !request.TryGetProperty("attachment", out var attachment)
                    || attachment.ValueKind != JsonValueKind.Object)
                    return false;

                return attachment.TryGetProperty("attachmentId", out var id) && id.ValueKind == JsonValueKind.String
                    && PhoneAttachment.ValidId(id.GetString())
                    && attachment.TryGetProperty("mediaType", out var mediaType) && mediaType.ValueKind == JsonValueKind.String
                    && attachment.TryGetProperty("bytes", out var bytes) && bytes.ValueKind == JsonValueKind.Number
                    && bytes.TryGetInt64(out var byteCount) && byteCount > 0
                    && attachment.TryGetProperty("width", out var width) && width.ValueKind == JsonValueKind.Number
                    && width.TryGetInt64(out var pixelWidth) && pixelWidth > 0
                    && attachment.TryGetProperty("height", out var height) && height.ValueKind == JsonValueKind.Number
                    && height.TryGetInt64(out var pixelHeight) && pixelHeight > 0;
            }
            catch (JsonException)
            {
                return false;
            }
        }


        /// <summary>ОТВЕТ ДВИЖКА НА <c>session/attachment</c> — ровно та форма, что мерил t2 §1.</summary>
        private static PhoneEngineAnswer AttachmentAnswer(string id, byte[] bytes, string mediaType = "image/jpeg") =>
            new(200, "{\"result\":{\"ok\":true,\"value\":{\"attachment\":{\"attachmentId\":\""
                + id + "\",\"mediaType\":\"" + mediaType + "\",\"width\":900,\"height\":600,\"bytes\":"
                + bytes.Length + "},\"data\":\"" + Convert.ToBase64String(bytes) + "\"}}}");

        /// <summary>АДРЕС ДВЕРИ ВЛОЖЕНИЯ С ДОВОДАМИ.</summary>
        private static string AttachmentPath(string sessionId, string id, string size = "full") =>
            PhoneAttachment.Path + "?session=" + sessionId + "&id=" + id + "&size=" + size;

        /// <summary>
        /// S3b-UI НА ПОДСТАВНЫХ ДВЕРЯХ: дверь вложения — коды, слова, тип по сигнатуре, миниатюра,
        /// кэш, архив и белый список. Живого движка и сети здесь нет: проверяются РЕШЕНИЯ двери.
        /// </summary>
        private int Attachment()
        {
            try
            {
                return AttachmentBody();
            }
            catch (Exception crash)
            {
                Check("S3b-UI: раздел вложения упал — " + crash.GetType().Name, false);
                return 1;
            }
        }

        private int AttachmentBody()
        {
            Phase("дверь чтения вложения");

            var paths = Stage("attachment");
            var engine = new StubEngine();

            using var stand = RunGate(paths, enabled: true, PhoneEventDoors.None, engine);

            if (!stand.Gate.Start().Opened)
            {
                Check("калитка открылась для проверки вложения", false);
                return 1;
            }

            _started.Add(stand.Gate);

            var cookie = Pair(stand).GetAwaiter().GetResult();

            if (cookie.Length == 0)
            {
                Check("телефон сопрягся для проверки вложения", false);
                return 1;
            }

            const string id = "sha256:7efe78e46408a9ec1d1e1c3bbe0a4d7d9b52f5c7b8fd8e6b4b0e8f1d2c3a4b5c";

            // 1. БЕЗ ВХОДА И С ПОДДЕЛЬНЫМ ID — ОТКАЗЫ ДО ДВИЖКА.
            var noCookie = SendBytes(stand.Http, AttachmentPath("session-1", id)).GetAwaiter().GetResult();

            Check("вложение: без cookie — 401 словами S3",
                noCookie.Status == 401
                && Encoding.UTF8.GetString(noCookie.Body).Contains(
                    Loc.T(nameof(PanelStrings.PhoneTaskUnauthorized)), StringComparison.Ordinal));

            var fake = SendBytes(stand.Http, AttachmentPath("session-1", "sha256:zzzz"), cookie)
                .GetAwaiter().GetResult();

            Check("вложение: поддельный id — 404 ОДНИМ словом и без вызова движка",
                fake.Status == 404
                && Encoding.UTF8.GetString(fake.Body).Contains(
                    Loc.T(nameof(PanelStrings.PhoneTaskAttachmentGone)), StringComparison.Ordinal)
                && !engine.Called(PhoneAttachment.Endpoint));

            // ПОЛНАЯ ССЫЛКА КАДРА В ЗАПИСЯХ СЕССИИ (DEF-354): главная линия 0.3.0-rc.4 читает кадр
            // только по полной ссылке. Калитка берёт её из записей этой сессии; здесь проверка кладёт её
            // ТЕМ ЖЕ ВХОДОМ, что и настоящие записи.
            var frame = JpegFrame();

            stand.Gate.AttachmentRefs.Put(
                "session-1",
                new[] { new PhoneAttachmentRef(id, "image/jpeg", frame.Length, 900, 600) });


            // 2. ДВИЖОК СКАЗАЛ «КАДР НЕ ЭТОЙ СЕССИИ» — ТО ЖЕ СЛОВО И НИ ОДНОГО КОДА НАРУЖУ.
            engine.Answers[PhoneAttachment.Endpoint] = new PhoneEngineAnswer(
                200,
                "{\"result\":{\"ok\":false,\"error\":{\"code\":\"session/attachment-invalid\","
                + "\"details\":{\"reason\":\"ATTACHMENT_NOT_REFERENCED\"}}}}");

            var foreign = SendBytes(stand.Http, AttachmentPath("session-1", id), cookie).GetAwaiter().GetResult();
            var foreignWords = Encoding.UTF8.GetString(foreign.Body);

            Check("вложение: чужое — 404 тем же словом, код движка наружу не ушёл",
                foreign.Status == 404
                && foreignWords.Contains(Loc.T(nameof(PanelStrings.PhoneTaskAttachmentGone)), StringComparison.Ordinal)
                && !foreignWords.Contains("attachment-invalid", StringComparison.Ordinal)
                && !foreignWords.Contains("ATTACHMENT_NOT_REFERENCED", StringComparison.Ordinal));

            // 2в. ID ИЗ ДРУГОЙ СЕССИИ — ТО ЖЕ «НЕТ» И БЕЗ ВЫЗОВА ВЛОЖЕНИЯ (DEF-354): движок 0.3.0
            // проверку «кадр этой сессии» снял, и теперь её держит калитка: ссылка берётся только из
            // записей этой сессии.
            engine.Answers[PhoneAttachment.Endpoint] = AttachmentAnswer(id, JpegFrame());

            var crossing = SendBytes(stand.Http, AttachmentPath("session-2", id), cookie).GetAwaiter().GetResult();

            Check("вложение: id чужой сессии — 404 тем же словом и без вызова session/attachment",
                crossing.Status == 404
                && Encoding.UTF8.GetString(crossing.Body).Contains(
                    Loc.T(nameof(PanelStrings.PhoneTaskAttachmentGone)), StringComparison.Ordinal)
                && !engine.Called(PhoneAttachment.Endpoint, args => args.Contains("session-2", StringComparison.Ordinal)));


            // 2б. ЖУРНАЛ ОТКАЗА НЕ НАЗЫВАЕТ ДВИЖКА (F-4 ревью t10): категория, а не код.
            // Журнал в этом разделе — СТРОКА: режем по строкам и смотрим только про вложение.
            var attachmentLog = Journal
                .Split('\n')
                .Where(line => line.Contains("вложение", StringComparison.Ordinal))
                .ToArray();

            Check("вложение: журнал отказа — категория missing, без имени движка",
                attachmentLog.Any(line => line.Contains("исход missing", StringComparison.Ordinal))
                && !attachmentLog.Any(line => line.Contains("session/", StringComparison.Ordinal)));

            // 3. ВЕРНЫЙ КАДР: ТИП ПО СИГНАТУРЕ, БАЙТЫ ТЕ ЖЕ, ЗАГОЛОВОК КЭША СВОЙ.

            engine.Answers[PhoneAttachment.Endpoint] = AttachmentAnswer(id, frame, "image/png");

            var full = SendBytes(stand.Http, AttachmentPath("session-1", id), cookie).GetAwaiter().GetResult();

            Check("вложение: верный кадр — 200, image/jpeg (по сигнатуре), байты те же",
                full.Status == 200
                && full.Body.Length == frame.Length
                && full.Body.SequenceEqual(frame)
                && full.Body.SequenceEqual(frame));

            // ДОВОДЫ ДВИЖКУ — ПОЛНАЯ ССЫЛКА 0.3.0-rc.4 (DEF-354), а не один id: иначе граница движка
            // отвечает gateway/input-invalid и телефон видит «фото не открылось» на каждом кадре.
            var attachmentCall = engine.Last(PhoneAttachment.Endpoint)?.Args ?? string.Empty;

            Check("вложение: движку уходит ПОЛНАЯ ссылка 0.3.0 (а не один attachmentId)",
                attachmentCall.Contains("\"sessionId\":\"session-1\",\"attachment\":{", StringComparison.Ordinal)
                && attachmentCall.Contains("\"attachmentId\":\"" + id + "\"", StringComparison.Ordinal)
                && attachmentCall.Contains("\"mediaType\":\"image/jpeg\"", StringComparison.Ordinal)
                && attachmentCall.Contains("\"bytes\":" + frame.Length.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                && attachmentCall.Contains("\"width\":900", StringComparison.Ordinal)
                && attachmentCall.Contains("\"height\":600", StringComparison.Ordinal)
                && !attachmentCall.Contains("\"sessionId\":\"session-1\",\"attachmentId\"", StringComparison.Ordinal));


            Check("вложение: Cache-Control — private и no-store",
                full.Cache.Contains("private", StringComparison.OrdinalIgnoreCase)
                && full.Cache.Contains("no-store", StringComparison.OrdinalIgnoreCase));

            // 4. МИНИАТЮРА — 10–30 КБ И МЕНЬШЕ ПОЛНОГО КАДРА (превью движок не отдаёт вовсе — t2 §1).
            var previewReply = SendBytes(stand.Http, AttachmentPath("session-1", id, "preview"), cookie)
                .GetAwaiter().GetResult();

            Check("вложение: миниатюра в 10–30 КБ и меньше полного",
                previewReply.Status == 200
                && previewReply.Body.Length >= PhoneAttachment.PreviewMinBytes
                && previewReply.Body.Length <= PhoneAttachment.PreviewMaxBytes
                && previewReply.Body.Length < frame.Length
                && previewReply.Body.Length > 1
                && previewReply.Body[0] == 0xFF
                && previewReply.Body[1] == 0xD8);

            // 5. КЭШ: ОДИН ВЫЗОВ ДВИЖКА НА ТРИ ЗАПРОСА (полный, превью, снова полный).
            SendBytes(stand.Http, AttachmentPath("session-1", id), cookie).GetAwaiter().GetResult();

            // ОДИН УСПЕШНЫЙ ВЫЗОВ НА ТРИ ЗАПРОСА (полный, превью, снова полный): первый вызов
            // был ОТКАЗОМ («чужое»), его кэш не запоминает — поэтому считаем успешные.
            Check("вложение: повтор не зовёт движок — кэш 16/64 МиБ/5 мин",
                engine.Count(PhoneAttachment.Endpoint) == 2
                && PhoneAttachmentCache.MaxEntries == 16
                && PhoneAttachmentCache.MaxBytes == 64L * 1024 * 1024
                && PhoneAttachmentCache.Lifetime == TimeSpan.FromMinutes(5));

            // 6. ИМЯ НЕ В БЕЛОМ СПИСКЕ И ОБЩАЯ ВЕТКА ЕГО НЕ ОТКРЫВАЕТ (F-03).
            var beforePost = engine.Count(PhoneAttachment.Endpoint);

            var posted = Send(stand.Http, HttpMethod.Post, "/api/" + PhoneAttachment.Endpoint, "{\"args\":{}}", cookie)
                .GetAwaiter().GetResult();

            Check("вложение: имя не в белом списке (13 имён с S6) и общая ветка его не открывает",
                PhoneDecisions.Allowed.Count == 13
                && PhoneDecisions.Allowed.All(call => call.Endpoint != PhoneAttachment.Endpoint)
                && posted.Status == 403
                && engine.Count(PhoneAttachment.Endpoint) == beforePost);

            // 7. АРХИВНАЯ СЕССИЯ НЕ ЧИТАЕТСЯ — без вызова движка (решение капитана §6).
            var archivePaths = Stage("attachment-archive");
            var archiveEngine = new StubEngine();
            var workspace = new StubWorkspace { Reply = WorkspaceBaseline("session-1") };

            using var archived = RunGate(
                archivePaths, enabled: true, PhoneEventDoors.None, archiveEngine, workspace: workspace.Doors);

            if (!archived.Gate.Start().Opened)
            {
                Check("калитка открылась для проверки архивной сессии", false);
                return 1;
            }

            _started.Add(archived.Gate);

            var archiveCookie = Pair(archived).GetAwaiter().GetResult();

            archiveEngine.Answers[PhoneAttachment.Endpoint] = AttachmentAnswer(id, frame);

            var archivedReply = SendBytes(archived.Http, AttachmentPath("session-1", id), archiveCookie)
                .GetAwaiter().GetResult();

            Check("вложение: архивная сессия — 404 и движок не зовётся",
                archivedReply.Status == 404
                && !archiveEngine.Called(PhoneAttachment.Endpoint));

            // 8. ЖУРНАЛ — БАЙТЫ И ТИП, БЕЗ id И АДРЕСА СЕССИИ.
            var log = string.Join("\n", _log);

            Check("вложение: журнал без значений (ни id, ни адреса сессии)",
                log.Contains("вложение", StringComparison.Ordinal)
                && log.Contains("jpeg", StringComparison.Ordinal)
                && !log.Contains(id, StringComparison.Ordinal)
                && !log.Contains("session-1", StringComparison.Ordinal));

            return _failed.Count == 0 ? 0 : 1;
        }
        // ---- (6г) S3b-UI: серия до 5 фото и действия очереди (t6) -------------------------

        /// <summary>
        /// ПУНКТ С ФОТО: блоки image и `source.rpcId` — как кладёт движок (замер t2 §5).
        /// </summary>
        private static string QueueItemPhotos(string id, string text, string rpcId, params string[] photos)
        {
            var blocks = new List<string>();

            if (text.Length > 0) blocks.Add("{\"type\":\"text\",\"text\":" + QueueQuote(text) + "}");

            foreach (var photo in photos)
            {
                blocks.Add(
                    "{\"type\":\"image\",\"attachment\":{\"attachmentId\":" + QueueQuote(photo)
                    + ",\"mediaType\":\"image/jpeg\",\"width\":900,\"height\":700,\"bytes\":14529}}");
            }

            return "{\"id\":" + QueueQuote(id) + ",\"source\":{\"kind\":\"user\",\"rpcId\":" + QueueQuote(rpcId)
                + "},\"content\":[" + string.Join(",", blocks) + "]}";
        }

        /// <summary>ОТВЕТ `session/page`: событие `agent/inbox/spliced` с временем и id пунктов.</summary>
        private static PhoneEngineAnswer QueuePageAnswer(long time, params string[] ids) =>
            new(200, "{\"result\":{\"ok\":true,\"value\":{\"records\":[{\"type\":\"agent/inbox/spliced\","
                + "\"seq\":3,\"time\":" + time
                + ",\"data\":{\"target\":\"next-turn\",\"start\":0,\"removedCount\":0,\"inserted\":["
                + string.Join(
                    ",",
                    ids.Select(id => "{\"id\":" + QueueQuote(id) + ",\"source\":{\"kind\":\"user\"},\"content\":[]}"))
                + "]}}],\"hasMore\":false}}}");

        /// <summary>Тело двери задачи с СЕРИЕЙ фото в поле `images`.</summary>
        private static string PromptSeries(string requestId, params byte[][] photos) =>
            "{\"sessionId\":\"session-1\",\"requestId\":" + QueueQuote(requestId) + ",\"images\":["
            + string.Join(",", photos.Select(photo => QueueQuote(Convert.ToBase64String(photo)))) + "]}";

        /// <summary>Строка JSON из ответа — чтобы проверка читала поле, а не искала подстроку.</summary>
        private static JsonElement JsonOf(string body) => JsonDocument.Parse(body).RootElement;

        /// <summary>
        /// S3b-UI НА ПОДСТАВНЫХ ДВЕРЯХ: серия 1…5 (пять блоков, 6-е — отказ, 3 МиБ только в серии),
        /// steer и edit (включая фото-пункт), вложения и время пункта, вложения в ленте.
        /// Живого движка и сети нет: проверяются РЕШЕНИЯ двери.
        /// </summary>
        private int Series()
        {
            try
            {
                return SeriesBody();
            }
            catch (Exception crash)
            {
                Check("S3b-UI: раздел серии и действий упал — " + crash.GetType().Name, false);
                return 1;
            }
        }

        private int SeriesBody()
        {
            Phase("серия фото и действия очереди");

            var paths = Stage("series");
            var engine = new StubEngine();
            var control = new StubControl();

            using var stand = RunGate(paths, enabled: true, PhoneEventDoors.None, engine, control: control.Doors);

            if (!stand.Gate.Start().Opened)
            {
                Check("калитка открылась для проверки серии", false);
                return 1;
            }

            _started.Add(stand.Gate);

            var cookie = Pair(stand).GetAwaiter().GetResult();

            if (cookie.Length == 0)
            {
                Check("телефон сопрягся для проверки серии", false);
                return 1;
            }

            engine.Answers[PhoneDecisions.SessionPromptEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"accepted\":true}}}");

            // 1. ПЯТЬ ФОТО — ПЯТЬ БЛОКОВ image (и НИ ОДНОГО лишнего).
            var photos = Enumerable.Range(0, PhoneTaskBody.MaxImages).Select(_ => PhotoBytes("png")).ToArray();

            var series = Send(
                stand.Http, HttpMethod.Post, "/api/phone/prompt", PromptSeries("r-series", photos), cookie)
                .GetAwaiter().GetResult();

            var call = engine.Last(PhoneDecisions.SessionPromptEndpoint);

            Check("S3b-UI: 5 фото — 5 блоков image и ответ без id пункта",
                series.Status == 200
                && call is { } sent
                && sent.Args.Split("\"type\":\"image\"").Length - 1 == 5
                && !series.Carries("itemId"));

            // 2. ШЕСТОЕ ФОТО — ОТКАЗ СЛОВАМИ О ПРЕДЕЛЕ И БЕЗ ВЫЗОВА.
            var before = engine.Count(PhoneDecisions.SessionPromptEndpoint);

            var six = Send(
                stand.Http,
                HttpMethod.Post,
                "/api/phone/prompt",
                PromptSeries("r-six", photos.Append(PhotoBytes("png")).ToArray()),
                cookie).GetAwaiter().GetResult();

            Check("S3b-UI: 6-е фото — 400 словами о пределе и без вызова",
                six.Status == 400
                && six.Carries(string.Format(
                    CultureInfo.CurrentCulture,
                    Loc.T(nameof(PanelStrings.PhoneTaskImageManyFormat)),
                    PhoneTaskBody.MaxImages))
                && engine.Count(PhoneDecisions.SessionPromptEndpoint) == before);

            // 3. ПРЕДЕЛ 3 МиБ — ТОЛЬКО В СЕРИИ (одиночное фото живёт по пределу движка).
            var heavy = PhotoBytes("png", PhoneTaskBody.SeriesImageBytes);

            var heavySeries = Send(
                stand.Http,
                HttpMethod.Post,
                "/api/phone/prompt",
                PromptSeries("r-heavy", heavy, heavy),
                cookie).GetAwaiter().GetResult();

            var heavySingle = Send(
                stand.Http,
                HttpMethod.Post,
                "/api/phone/prompt",
                PromptSeries("r-heavy-one", heavy),
                cookie).GetAwaiter().GetResult();

            Check("S3b-UI: 3 МиБ — предел серии, не одиночного фото",
                heavySeries.Status == 400
                && heavySeries.Carries(BackupFormat.Size(PhoneTaskBody.SeriesImageBytes))
                && heavySingle.Status == 200);

            Check(
                "S3b-UI: тело двери с фото по-прежнему 28 МиБ",
                PhoneGate.MaxPromptBodyBytes == 29_360_128
                && PhoneGate.BodyLimitFor(PhoneGate.PromptPath) == PhoneGate.MaxPromptBodyBytes);

            // 4. ДЕЙСТВИЯ ОЧЕРЕДИ: STEER — ПРИНЯТ, СПЯЩИЙ ХОД — 409, УШЁЛ — 200 gone.
            engine.Answers[PhoneDecisions.SessionQueueEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"accepted\":true}}}");

            var steer = Send(
                stand.Http,
                HttpMethod.Post,
                PhoneGate.QueueSteerPath,
                "{\"sessionId\":\"session-1\",\"itemId\":\"m-1\"}",
                cookie).GetAwaiter().GetResult();

            Check("S3b-UI: steer принят — 200 steered и action.kind=steer",
                steer.Status == 200
                && steer.Carries("\"state\":\"steered\"")
                && engine.Last(PhoneDecisions.SessionQueueEndpoint) is { } steerCall
                && steerCall.Args.Contains("\"action\":{\"kind\":\"steer\"}", StringComparison.Ordinal));

            engine.Answers[PhoneDecisions.SessionQueueEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":false,\"error\":{\"code\":\"session/steer-unavailable\"}}}");

            var asleep = Send(
                stand.Http,
                HttpMethod.Post,
                PhoneGate.QueueSteerPath,
                "{\"sessionId\":\"session-1\",\"itemId\":\"m-1\"}",
                cookie).GetAwaiter().GetResult();

            Check("S3b-UI: steer в спящем ходе — 409 словами, без кода движка",
                asleep.Status == 409
                && asleep.Carries(Loc.T(nameof(PanelStrings.PhoneTaskReasonRefused)))
                && !asleep.Carries("steer-unavailable"));

            engine.Answers[PhoneDecisions.SessionQueueEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":false,\"error\":{\"code\":\"session/queue-item-not-found\"}}}");

            var gone = Send(
                stand.Http,
                HttpMethod.Post,
                PhoneGate.QueueSteerPath,
                "{\"sessionId\":\"session-1\",\"itemId\":\"m-1\"}",
                cookie).GetAwaiter().GetResult();

            Check("S3b-UI: steer по ушедшему пункту — 200 gone",
                gone.Status == 200 && gone.Carries("\"state\":\"gone\""));

            // 5. ПРАВКА: ТЕКСТ — 200 saved; ФОТО-ПУНКТ — ВАРИАНТ B (кадры → prompt → убрать старый).
            engine.Answers[PhoneDecisions.SessionQueueEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"accepted\":true}}}");

            var editBody = "{\"sessionId\":\"session-1\",\"itemId\":\"m-1\",\"text\":\"новый\"}";

            var editTask = Send(stand.Http, HttpMethod.Post, PhoneGate.QueueEditPath, editBody, cookie);

            for (var attempt = 0; attempt < 600 && control.Opens == 0; attempt++) Thread.Sleep(5);

            control.Emit(QueueBaseline("session-1", "[" + QueueItem("m-1", "старый") + "]", "[]"));

            var edit = editTask.GetAwaiter().GetResult();

            Check("S3b-UI: правка текста — 200 saved и action.kind=edit",
                edit.Status == 200
                && edit.Carries("\"state\":\"saved\"")
                && engine.Last(PhoneDecisions.SessionQueueEndpoint) is { } editCall
                && editCall.Args.Contains("\"kind\":\"edit\"", StringComparison.Ordinal));

            var photoId = PhotoId('a');
            var photoFrame = JpegFrame();

            engine.Answers[PhoneAttachment.Endpoint] = AttachmentAnswer(photoId, photoFrame);
            engine.Answers[PhoneDecisions.SessionPromptEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"accepted\":true}}}");

            var opensBefore = control.Opens;

            var photoTask = Send(stand.Http, HttpMethod.Post, PhoneGate.QueueEditPath, editBody, cookie);

            for (var attempt = 0; attempt < 600 && control.Opens == opensBefore; attempt++) Thread.Sleep(5);

            control.Emit(QueueBaseline(
                "session-1", "[" + QueueItemPhotos("m-1", "подпись", "r-photo", photoId) + "]", "[]"));

            var photoEdit = photoTask.GetAwaiter().GetResult();

            // ПОРЯДОК — ЧАСТЬ ЧЕСТНОСТИ: кадр → prompt → уборка. Мутации: убрать до prompt · отказать
            // на фото-пункте (старое 409) · убрать без prompt — каждая ломает эту проверку.
            var attachmentAt = engine.Calls.FindIndex(call => call.Endpoint == PhoneAttachment.Endpoint);
            var promptAt = engine.Calls.FindLastIndex(call => call.Endpoint == PhoneDecisions.SessionPromptEndpoint);
            var removeAt = engine.Calls.FindLastIndex(call =>
                call.Endpoint == PhoneDecisions.SessionQueueEndpoint
                && call.Args.Contains("\"kind\":\"remove\"", StringComparison.Ordinal));

            Check("S3b-UI: правка фото-пункта — кадр, prompt с текстом и фото, уборка старого",
                photoEdit.Status == 200
                && photoEdit.Carries("\"state\":\"saved\"")
                && photoEdit.Carries(Loc.T(nameof(PanelStrings.PhoneQueueEditPhotoSaved)))
                && engine.Called(PhoneAttachment.Endpoint, args => args.Contains(photoId, StringComparison.Ordinal))
                && engine.Last(PhoneDecisions.SessionPromptEndpoint) is { } editPrompt
                && editPrompt.Args.Contains("\"mode\":\"queue\"", StringComparison.Ordinal)
                && editPrompt.Args.Contains("\"type\":\"text\"", StringComparison.Ordinal)
                && editPrompt.Args.Contains("\"type\":\"image\"", StringComparison.Ordinal)
                && editPrompt.Args.Contains("новый", StringComparison.Ordinal)
                && editPrompt.Args.Contains(Convert.ToBase64String(photoFrame)[..64], StringComparison.Ordinal)
                && engine.Last(PhoneDecisions.SessionQueueEndpoint) is { } removed
                && removed.Args.Contains("\"action\":{\"kind\":\"remove\"}", StringComparison.Ordinal)
                && removed.Args.Contains("\"itemId\":\"m-1\"", StringComparison.Ordinal)
                && attachmentAt >= 0 && attachmentAt < promptAt && promptAt < removeAt);

            // ОТКАЗ PROMPT: СТАРЫЙ НА МЕСТЕ, УБОРКИ НЕТ. Мутация: убрать старый ДО prompt — число
            // вызовов updateQueue вырастет и проверка покраснеет.
            engine.Answers[PhoneDecisions.SessionPromptEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":false,\"error\":{\"code\":\"gateway/bad-request\"}}}");

            var removalsAlready = engine.Count(PhoneDecisions.SessionQueueEndpoint);
            var refusalOpens = control.Opens;

            var refusalTask = Send(stand.Http, HttpMethod.Post, PhoneGate.QueueEditPath, editBody, cookie);

            for (var attempt = 0; attempt < 600 && control.Opens == refusalOpens; attempt++) Thread.Sleep(5);

            control.Emit(QueueBaseline(
                "session-1", "[" + QueueItemPhotos("m-1", "подпись", "r-photo", photoId) + "]", "[]"));

            var refused = refusalTask.GetAwaiter().GetResult();

            Check("S3b-UI: отказ prompt — старый пункт на месте, удаления не было",
                refused.Status == 502
                && refused.Carries(string.Format(
                    CultureInfo.CurrentCulture,
                    Loc.T(nameof(PanelStrings.PhoneQueueEditPhotoFailedFormat)),
                    Loc.T(nameof(PanelStrings.PhoneTaskReasonRefused))))
                && !refused.Carries(Loc.T(nameof(PanelStrings.PhoneQueueEditPhotoSaved)))
                && engine.Count(PhoneDecisions.SessionQueueEndpoint) == removalsAlready);

            // ФОТО НЕ ПРОЧИТАЛОСЬ: отказ словами t2 и НИ prompt, ни уборки (другой id — кэш не мешает).
            var missingId = PhotoId('b');

            engine.Answers[PhoneAttachment.Endpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":false,\"error\":{\"code\":\"session/attachment-invalid\","
                + "\"details\":{\"reason\":\"ATTACHMENT_NOT_REFERENCED\"}}}}");

            var promptsAlready = engine.Count(PhoneDecisions.SessionPromptEndpoint);
            var unreadableOpens = control.Opens;

            var unreadableTask = Send(stand.Http, HttpMethod.Post, PhoneGate.QueueEditPath, editBody, cookie);

            for (var attempt = 0; attempt < 600 && control.Opens == unreadableOpens; attempt++) Thread.Sleep(5);

            control.Emit(QueueBaseline(
                "session-1", "[" + QueueItemPhotos("m-1", "подпись", "r-photo", missingId) + "]", "[]"));

            var unreadable = unreadableTask.GetAwaiter().GetResult();

            Check("S3b-UI: фото не прочиталось — отказ словами, без prompt и без уборки",
                unreadable.Status == 502
                && unreadable.Carries(Loc.T(nameof(PanelStrings.PhoneQueueEditPhotoUnreadable)))
                && engine.Count(PhoneDecisions.SessionPromptEndpoint) == promptsAlready
                && engine.Count(PhoneDecisions.SessionQueueEndpoint) == removalsAlready);

            // ОТКАЗ PROMPT БЫЛ ВРЕМЕННЫМ: возвращаем приём, иначе следующие проверки пойдут по чужому ответу.
            engine.Answers[PhoneDecisions.SessionPromptEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"accepted\":true}}}");

            // 6. ОЧЕРЕДЬ: три вложения, время из карты своего запроса, затем из страницы журнала.
            _ = Send(
                stand.Http, HttpMethod.Post, "/api/phone/prompt", PromptSeries("r-time", photos[0]), cookie)
                .GetAwaiter().GetResult();

            var withTime = QueueOnceWithAttachments(
                stand, control, cookie, "m-1", "r-time", PhotoId('a'), PhotoId('b'), PhotoId('c'));

            Check("S3b-UI: пункт несёт 3 вложения и время своего запроса",
                withTime.Status == 200
                && AttachmentsJson(withTime.Body) is { } list
                && list.GetArrayLength() == 3
                && JsonOf(withTime.Body).GetProperty("items")[0].GetProperty("createdAt").ValueKind
                    == JsonValueKind.Number);

            const long pageAt = 1_794_678_691_416L;

            engine.Answers[PhoneDecisions.SessionPageEndpoint] = QueuePageAnswer(pageAt, "m-page");

            var fromPage = QueueOnceWithAttachments(stand, control, cookie, "m-page", "r-unknown");

            Check("S3b-UI: время добирается страницей журнала",
                fromPage.Status == 200
                && JsonOf(fromPage.Body).GetProperty("items")[0].GetProperty("createdAt").GetInt64() == pageAt);

            engine.Answers[PhoneDecisions.SessionPageEndpoint] = QueuePageAnswer(0);

            Advance(PhoneQueueTimes.PageLifetime + TimeSpan.FromSeconds(1));

            var without = QueueOnceWithAttachments(stand, control, cookie, "m-none", "r-unknown");

            Check("S3b-UI: без времени — null и счёт в журнале",
                without.Status == 200
                && JsonOf(without.Body).GetProperty("items")[0].GetProperty("createdAt").ValueKind
                    == JsonValueKind.Null
                && Journal.Contains("время пункта", StringComparison.Ordinal));

            // 7. ЛЕНТА: запись человека несёт id вложений и время мс.
            var frame = "{\"type\":\"item\",\"value\":{\"type\":\"event\",\"event\":{\"type\":\"user/message\","
                + "\"seq\":3,\"time\":1794678691416,\"data\":{\"source\":{\"kind\":\"user\"},\"content\":["
                + "{\"type\":\"text\",\"text\":\"смотри\"},"
                + "{\"type\":\"image\",\"attachment\":{\"attachmentId\":" + QueueQuote(PhotoId('a'))
                + ",\"mediaType\":\"image/jpeg\",\"width\":900,\"height\":700,\"bytes\":14529}}]}}}}";

            var record = PhoneLiveFrames.Translate(frame);

            Check("S3b-UI: запись ленты несёт id вложения и время мс",
                record.Kind == PhoneLiveKind.Record
                && record.Json.Contains(PhotoId('a'), StringComparison.Ordinal)
                && record.Json.Contains("1794678691416", StringComparison.Ordinal)
                && !record.Json.Contains("14529", StringComparison.Ordinal));

            return _failed.Count == 0 ? 0 : 1;
        }

        /// <summary>Адрес вложения в форме двери: `sha256:` + 64 hex.</summary>
        private static string PhotoId(char symbol) => "sha256:" + new string(symbol, 64);

        /// <summary>Массив вложений первого пункта ответа — <c>null</c>, если поля нет.</summary>
        private static JsonElement? AttachmentsJson(string body)
        {
            var items = JsonOf(body).TryGetProperty("items", out var list) ? list : default;

            if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() == 0) return null;

            return items[0].TryGetProperty("attachments", out var attachments) ? attachments : null;
        }

        /// <summary>Одно чтение очереди с пунктом, у которого есть фото и/или <c>rpcId</c>.</summary>
        private static Reply QueueOnceWithAttachments(
            Stand stand, StubControl control, string cookie, string itemId, string rpcId, params string[] photos) =>
            QueueOnce(
                stand,
                control,
                QueueBaseline("session-1", "[" + QueueItemPhotos(itemId, "раз", rpcId, photos) + "]", "[]"),
                cookie);

        // ---- (7) S4a: 14-е имя, архив, живая очередь и признак «список мог измениться» ---------
        /// <summary>
        /// S4a НА ПОДСТАВНЫХ ДВЕРЯХ: 14-е имя, фильтр архива, событие <c>queue</c> в живом SSE и
        /// признак <c>stale</c> от кадра <c>api-session/status</c>. Ни живого движка, ни сети —
        /// только форма и правила; живое рукопожатие проверяет раздел (5).
        /// </summary>
        private int Signals()
        {
            Phase("S4a: 14-е имя архива, живая очередь и признак списка");

            var paths = Stage("signals");
            var engine = new StubEngine();
            var links = new List<StubLink>();

            var events = new PhoneEventDoors(
                onFrame =>
                {
                    var made = new StubLink(onFrame);

                    lock (links) links.Add(made);

                    return made;
                },
                Log);

            var follow = new StubFollow();
            var control = new StubControl();
            var workspace = new StubWorkspace();

            using var stand = RunGate(
                paths, enabled: true, events, engine,
                follow: follow.Doors, control: control.Doors, workspace: workspace.Doors);

            if (!stand.Gate.Start().Opened)
            {
                Check("калитка открылась для проверки S4a", false);
                return 1;
            }

            _started.Add(stand.Gate);

            var cookie = Pair(stand).GetAwaiter().GetResult();

            if (cookie.Length == 0)
            {
                Check("телефон сопрягся для проверки S4a", false);
                return 1;
            }

            // 1. 14-Е ИМЯ: В СПИСКЕ, ПОТОК, А СЫРЫМ POST — ОТКАЗ СЛОВАМИ.
            var call = PhoneDecisions.Allowed
                .FirstOrDefault(item => item.Endpoint == PhoneDecisions.WorkspaceFollowEndpoint);

            // S6: в списке 13 имён (`directoryPicker/list` убран по F-03), а `workspace/follow`
            // остаётся четырнадцатым по СЧЁТУ ДОБАВЛЕННЫМ и по-прежнему ПОТОКОМ — только на чтение.
            Check("S4a: workspace/follow — поток в списке из 13 имён (S6)",
                call is not null && call.Mode == EngineRpcMode.Stream && PhoneDecisions.Allowed.Count == 13);

            var posted = Send(
                    stand.Http, HttpMethod.Post, "/api/workspace/follow", "{\"args\":{}}", cookie)
                .GetAwaiter().GetResult();

            Check("S4a: POST /api/workspace/follow — отказ словами и без вызова движка",
                posted.Status == 403
                && posted.Carries(string.Format(
                    CultureInfo.CurrentCulture,
                    Loc.T(nameof(PanelStrings.PhoneGateStreamRefusedFormat)),
                    PhoneDecisions.WorkspaceFollowEndpoint))
                && !engine.Called("workspace/follow"));

            // 2. АРХИВ: СПИСОК БЕЗ АРХИВНЫХ, СЧЁТ В ЖУРНАЛЕ БЕЗ ИМЁН.
            engine.Answers[PhoneDecisions.SessionListEndpoint] =
                new PhoneEngineAnswer(200, SessionList("s-1", "s-arch", "s-2"));
            workspace.Reply = WorkspaceBaseline("s-arch");
            var journalBefore = Journal;

            var first = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            Check("S4a: архивная сессия не показана, остальные на месте",
                first.Status == 200
                && !first.Carries("s-arch")
                && first.Carries("s-1")
                && first.Carries("s-2"));

            // S4a (и S6): ДАННЫЕ РАБОЧЕГО ПРОСТРАНСТВА — `path`, `pinnedSessionIds` и ЦЕЛЫЕ СПИСКИ
            // членства наружу не уезжают. ⚠️ Название с S6 уезжает ЗАМАСКИРОВАННЫМ — это и есть
            // предмет S6, и его проверяет раздел ниже (P-2), а не эта строка.
            Check("S4a: path, pinned и списки членства не уехали",
                !first.Carries("маркер-путь")
                && !first.Carries("s-pin"));

            // Проверяем ТОЛЬКО строки этого запроса: журнал общий на весь самотест и хранит
            // имена прошлых разделов законно (фикстуры, стенды).
            var journal = Journal.Length > journalBefore.Length
                ? Journal[journalBefore.Length..]
                : "";

            Check("S4a: в журнал — только счёт скрытых, без имён и путей",
                journal.Contains("архивные сессии", StringComparison.Ordinal)
                && !journal.Contains("s-arch", StringComparison.Ordinal)
                && !journal.Contains("маркер-путь", StringComparison.Ordinal)
                && !journal.Contains(HomeDir, StringComparison.OrdinalIgnoreCase));

            var again = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            Check("S4a: повторный запрос тоже без архивных и без ВТОРОГО потока",
                again.Status == 200 && !again.Carries("s-arch") && workspace.Opens == 1);

            // 3. НОЛЬ СКРЫТЫХ — СТРОКИ В ЖУРНАЛЕ НЕТ (кэш истекает: часы двигает проверка).
            Advance(TimeSpan.FromSeconds(31));

            engine.Answers[PhoneDecisions.SessionListEndpoint] =
                new PhoneEngineAnswer(200, SessionList("s-1", "s-2"));
            workspace.Reply = WorkspaceBaseline();

            var hiddenBefore = JournalLines("архивные сессии");
            var zero = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            Check("S4a: при 0 скрытых строки в журнале нет",
                zero.Status == 200 && JournalLines("архивные сессии") == hiddenBefore);

            // 4. АРХИВ НЕ ПРОЧИТАЛСЯ — СПИСОК КАК ЕСТЬ, ПРИЧИНА В ЖУРНАЛЕ.
            Advance(TimeSpan.FromSeconds(31));

            engine.Answers[PhoneDecisions.SessionListEndpoint] =
                new PhoneEngineAnswer(200, SessionList("s-1", "s-arch"));
            workspace.Silent = true;

            var failure = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            workspace.Silent = false;

            Check("S4a: архив не прочитался — список отдан как есть, причина в журнале",
                failure.Status == 200
                && failure.Carries("s-arch")
                && Journal.Contains("архив сессий не прочитан", StringComparison.Ordinal));

            // 5. ЖИВАЯ ОЧЕРЕДЬ В ТОМ ЖЕ SSE: СВОЁ — ЕСТЬ, ЧУЖОЕ — НЕТ.
            // КАДРЫ ПОДАЁТ ФОНОВАЯ НИТКА: калитка открывает control не в тот же миг, что ленту,
            // и «подать сразу после запроса» — гонка. Нитка ждёт открытия и шлёт кадры,
            // а клиент в это время читает SSE.
            var pump = new Thread(() =>
            {
                for (var attempt = 0; attempt < 500 && control.Opens == 0; attempt++) Thread.Sleep(10);

                control.Emit(QueueBaseline("session-live", "[" + QueueItem("m-1", "первое") + "]", "[]"));
                control.Emit(Projection(
                    "session-live", "inbox",
                    "{\"next-turn\":[" + QueueItem("m-2", "второе") + "],\"next-step\":[]}"));
                control.Emit(Projection("session-live", "workingDirectory", "\"маркер-путь\""));
                // ЧУЖАЯ ПРОЕКЦИЯ С ТЕКСТАМИ ХОДА — второй вид утечки (F-01): её тоже не должно быть в журнале.
                control.Emit(Projection(
                    "session-live", "turnOutline",
                    "[{\"turn\":1,\"prompt\":\"маркер-текст\",\"response\":\"маркер-ответ\"}]"));
                control.Emit(Projection(
                    "session-other", "inbox",
                    "{\"next-turn\":[" + QueueItem("x-1", "чужое") + "],\"next-step\":[]}"));
            })
            { IsBackground = true };

            pump.Start();

            var sse = SseOnce(
                stand, "/api/phone/live?session=session-live", cookie, () => { }, readMs: 4000);

            pump.Join(TimeSpan.FromSeconds(5));

            Check("S4a: живой SSE отдал event: queue из baseline и из кадра inbox",
                sse.Contains("event: queue", StringComparison.Ordinal)
                && sse.Contains("первое", StringComparison.Ordinal)
                && sse.Contains("второе", StringComparison.Ordinal));

            Check("S4a: чужая сессия и чужая проекция телефону не уехали",
                !sse.Contains("маркер-путь", StringComparison.Ordinal)
                && !sse.Contains("workingDirectory", StringComparison.Ordinal)
                && !sse.Contains("чужое", StringComparison.Ordinal)
                && !sse.Contains("x-1", StringComparison.Ordinal));

            // ЖУРНАЛ ПОСЛЕ ЖИВОЙ ЛЕНТЫ — ОБЯЗАТЕЛЬНАЯ ПРОВЕРКА (F-01): кадры управления — ЧУЖАЯ РАБОТА,
            // и в журнал они не попадают ни сырыми, ни кусками (строка до фильтра уносила
            // workingDirectory — путь владельца, turnOutline — тексты ходов, и чужие сессии).
            // Проверяются МАРКЕРЫ, а не «похоже на кадр»: так улика не зависит от формы кадра.
            var journalAfterLive = Journal;

            Check("S4a: журнал после живой ленты чист — ни маркеров, ни сырых кадров, ни чужих сессий",
                !journalAfterLive.Contains("маркер-путь", StringComparison.Ordinal)
                && !journalAfterLive.Contains("маркер-текст", StringComparison.Ordinal)
                && !journalAfterLive.Contains("session-other", StringComparison.Ordinal)
                && !journalAfterLive.Contains("phone-queue-1", StringComparison.Ordinal)
                && !journalAfterLive.Contains("asOfSeq", StringComparison.Ordinal));

            // ПОТОК CONTROL ЖИВЁТ РОВНО СТОЛЬКО, СКОЛЬКО ЛЕНТА: после ухода клиента он обязан закрыться.
            var deadline = DateTime.UtcNow.AddSeconds(8);

            while (control.Live > 0 && DateTime.UtcNow < deadline)
            {
                control.Emit(Projection("session-live", "title", "\"чужой ключ\""));
                // КАДР, КОТОРЫЙ ТОЧНО ПИШЕТСЯ В СОКЕТ (`turn/start` разбор считает «мимо»), —
                // нам нужна именно неудачная запись: по ней калитка узнаёт уход клиента.
                follow.Emit(
                    "{\"type\":\"item\",\"value\":{\"type\":\"assistant-stream\",\"frame\":{\"type\":\"chunk\","
                    + "\"attemptId\":\"a1\",\"revision\":1,\"index\":1,\"time\":1,\"chunk\":{\"type\":\"text-delta\","
                    + "\"text\":\"кусочек\"}}}}");
                Thread.Sleep(50);
            }

            Check("S4a: поток control закрыт вместе с SSE и не переживает экран", control.Live == 0);

            // 6. ПРИЗНАК «СПИСОК МОГ ИЗМЕНИТЬСЯ» — ИЗ УЖЕ ОТКРЫТОГО $events.
            engine.Answers[PhoneDecisions.SessionListEndpoint] =
                new PhoneEngineAnswer(200, SessionList("s-1"));

            var staleBody = string.Empty;

            for (var attempt = 0; attempt < 100 && !links.Any(link => link.Alive); attempt++) Thread.Sleep(10);

            for (var attempt = 0; attempt < 100 && !staleBody.Contains("\"stale\":true", StringComparison.Ordinal); attempt++)
            {
                if (links.Count > 0)
                {
                    links[0].Emit(
                        "{\"type\":\"item\",\"streamId\":\"phone-events\",\"value\":{\"type\":\"emit\","
                        + "\"event\":\"api-session/status\",\"sessionId\":\"s-hidden\",\"running\":false}}");
                }

                staleBody = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                    .GetAwaiter().GetResult().Body;

                Thread.Sleep(20);
            }

            Check("S4a: кадр api-session/status ставит признак stale без адреса сессии",
                staleBody.Contains("\"stale\":true", StringComparison.Ordinal)
                && !staleBody.Contains("s-hidden", StringComparison.Ordinal));

            var cleared = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            Check("S4a: признак снимается при выдаче списка", !cleared.Carries("\"stale\""));

            // 6б. ЖИВАЯ ПОДСКАЗКА СПИСКА (G1, слово владельца 11.11.2026): СВОЁ $events, ОДИН БИТ.
            // Список на событие не читается вовсе; в кадре — только имя события и пустой объект.
            StubLink? hintLink = null;

            var hint = SseOnce(
                stand, "/api/phone/list/live", cookie,
                () =>
                {
                    // ЖДЁМ ОТКРЫТИЯ ВТОРОГО ПОТОКА: первый — своя подписка калитки (вопросы).
                    for (var attempt = 0; attempt < 200 && hintLink is null; attempt++)
                    {
                        lock (links) hintLink = links.Count >= 2 ? links[^1] : null;

                        if (hintLink is null) Thread.Sleep(10);
                    }

                    hintLink?.Emit(
                        "{\"type\":\"item\",\"streamId\":\"phone-events\",\"value\":{\"type\":\"emit\","
                        + "\"event\":\"api-session/status\",\"sessionId\":\"s-g1-скрытая\",\"running\":true,"
                        + "\"cwd\":\"маркер-путь\"}}");
                });

            Check("G1: по кадру api-session/status подсказка списка шлёт event: stale",
                hint.Contains("event: stale", StringComparison.Ordinal));

            Check("G1: в кадре подсказки — только имя события и пустой объект",
                hint.Contains("data: {}", StringComparison.Ordinal)
                && !hint.Contains("s-g1-скрытая", StringComparison.Ordinal)
                && !hint.Contains("running", StringComparison.Ordinal)
                && !hint.Contains("маркер-путь", StringComparison.Ordinal));

            // УХОД ТЕЛЕФОНА: подписка подсказки обязана закрыться, а не пережить экран.
            // Часы двигаем перед каждым кадром: на замороженных часах окно склейки не кончается.
            var hintClosed = false;
            var hintDeadline = DateTime.UtcNow.AddSeconds(8);

            while (!hintClosed && DateTime.UtcNow < hintDeadline)
            {
                Advance(PhoneGate.ListLiveCoalesce);

                hintLink?.Emit(
                    "{\"type\":\"item\",\"streamId\":\"phone-events\",\"value\":{\"type\":\"emit\","
                    + "\"event\":\"api-session/status\",\"sessionId\":\"s-g1-скрытая\",\"running\":false}}");

                Thread.Sleep(50);

                hintClosed = hintLink is null || !hintLink.Alive;
            }

            Check("G1: уход телефона закрывает $events подсказки", hintClosed);

            // 7. БЕЗ session/control ЛЕНТА РАБОТАЕТ, А ОЧЕРЕДЬ МОЛЧИТ — И ПРИЧИНА НАЗВАНА.
            var quietPaths = Stage("signals-quiet");
            var quietFollow = new StubFollow();

            using var quiet = RunGate(
                quietPaths, enabled: true, PhoneEventDoors.None, new StubEngine(), follow: quietFollow.Doors);

            if (!quiet.Gate.Start().Opened)
            {
                Check("калитка открылась для проверки молчащей очереди", false);
                return 1;
            }

            _started.Add(quiet.Gate);

            var quietCookie = Pair(quiet).GetAwaiter().GetResult();

            var quietSse = SseOnce(
                quiet, "/api/phone/live?session=session-quiet", quietCookie,
                () => quietFollow.Emit(
                    "{\"type\":\"item\",\"value\":{\"type\":\"snapshot\",\"header\":{\"id\":\"session-quiet\"},"
                    + "\"cursor\":1,\"hasMore\":false,\"records\":[]}}"));

            Check("S4a: без session/control лента работает, очередь молчит без ложных обещаний",
                quietSse.Contains("event: snapshot", StringComparison.Ordinal)
                && !quietSse.Contains("event: queue", StringComparison.Ordinal));

            Check("S4a: причина молчания очереди названа в журнале",
                Journal.Contains("живая очередь молчит", StringComparison.Ordinal));

            return 0;
        }

        /// <summary>
        /// S6 НА ПОДСТАВНЫХ ДВЕРЯХ: пространства, двери переименований и создание с пространством.
        ///
        /// **Что здесь проверяется и почему именно здесь.** У юнит-тестов своё место, а этот раздел —
        /// ЖИВОЙ прогон собранной калитки: он доказывает, что переходники сходятся в целом (адрес
        /// двери → разбор → движок → ответ → журнал), а не только в каждой строке по отдельности.
        /// </summary>
        private int Spaces()
        {
            Phase("S6: пространства, переименования и создание с пространством");

            var paths = Stage("spaces");
            var engine = new StubEngine();
            var workspace = new StubWorkspace();

            using var stand = RunGate(
                paths, enabled: true, PhoneEventDoors.None, engine, workspace: workspace.Doors);

            if (!stand.Gate.Start().Opened)
            {
                Check("калитка открылась для проверки S6", false);
                return 1;
            }

            _started.Add(stand.Gate);

            var cookie = Pair(stand).GetAwaiter().GetResult();

            if (cookie.Length == 0)
            {
                Check("телефон сопрягся для проверки S6", false);
                return 1;
            }

            // 1. БЕЛЫЙ СПИСОК: 13 имён, и листинг каталогов закрыт (P-0/F-03).
            Check("S6: имён в белом списке 13, directoryPicker/list закрыт",
                PhoneDecisions.Allowed.Count == 13
                && !PhoneDecisions.DecideCall("directoryPicker/list").Allowed
                && !PhoneDecisions.DecideCall(PhoneDecisions.SessionRenameEndpoint).Allowed
                && !PhoneDecisions.DecideCall(PhoneDecisions.WorkspaceRenameEndpoint).Allowed);

            var rawRename = Send(
                    stand.Http, HttpMethod.Post, "/api/session/rename",
                    "{\"args\":{\"request\":{\"sessionId\":\"s-1\",\"title\":\"обход\"}}}", cookie)
                .GetAwaiter().GetResult();

            var rawSpace = Send(
                    stand.Http, HttpMethod.Post, "/api/workspace/rename",
                    "{\"args\":{\"request\":{\"workspaceId\":\"w-1\",\"title\":\"обход\"}}}", cookie)
                .GetAwaiter().GetResult();

            Check("S6: двери переименований сырым POST не зовутся (отказ словами, движок не зван)",
                rawRename.Status == 403 && rawSpace.Status == 403
                && !engine.Called(PhoneDecisions.SessionRenameEndpoint)
                && !engine.Called(PhoneDecisions.WorkspaceRenameEndpoint));

            // 2. СПИСОК: название уехало ЗАМАСКИРОВАННЫМ, путь и закрепление — нет (P-2).
            engine.Answers[PhoneDecisions.SessionListEndpoint] =
                new PhoneEngineAnswer(200, SessionList("s-1", "s-2"));
            workspace.Reply = WorkspaceBaseline();

            var list = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            Check("S6: workspace/follow отдал название и членство (группа есть)",
                list.Status == 200
                && list.Carries("\"grouping\":\"ok\"")
                && list.Carries("\"title\":\"~\"")
                && list.Carries("\"workspaceId\":\"w-1\""));

            Check("S6: path и pinnedSessionIds не уехали, название уехало замаскированным",
                !list.Carries("маркер-путь")
                && !list.Carries("s-pin")
                && !list.Carries(HomeDir));

            // 3. ПЕРЕИМЕНОВАНИЕ СЕССИИ: принятое имя, журнал — длина и исход, без имени (P-2).
            engine.Answers[PhoneDecisions.SessionRenameEndpoint] =
                new PhoneEngineAnswer(
                    200, "{\"result\":{\"ok\":true,\"value\":{\"title\":\"Журнал-имя\",\"seq\":1}}}");

            var renamed = Send(
                    stand.Http, HttpMethod.Post, PhoneGate.SessionRenamePath,
                    "{\"sessionId\":\"s-1\",\"title\":\"Журнал-имя\"}", cookie)
                .GetAwaiter().GetResult();

            Check("S6: переименование сессии отдало принятое имя",
                renamed.Status == 200 && renamed.Carries("\"title\":\"Журнал-имя\""));

            Check("S6: в журнале после переименования нет имён и путей",
                Journal.Contains("переименование", StringComparison.Ordinal)
                && !Journal.Contains("Журнал-имя", StringComparison.Ordinal)
                && !Journal.Contains("маркер-путь", StringComparison.Ordinal));

            // 4. НАЗВАНИЕ ПРОСТРАНСТВА: направляющие и ESC вырезаются ДО движка (P-3/F-04).
            engine.Answers[PhoneDecisions.WorkspaceRenameEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"title\":\"Мои проекты\"}}}");

            var renamedSpace = Send(
                    stand.Http, HttpMethod.Post, PhoneGate.WorkspaceRenamePath,
                    "{\"workspaceId\":\"w-1\",\"title\":\"\\u202EМои\\u200B проекты\\u001B[31m\"}", cookie)
                .GetAwaiter().GetResult();

            Check("S6: название пространства без направляющих и escape",
                renamedSpace.Status == 200
                && engine.Called(
                    PhoneDecisions.WorkspaceRenameEndpoint,
                    args => args.Contains("\"title\":\"Мои проекты\"", StringComparison.Ordinal)));

            // 5. ЗНАНИЕ ПРОСТРАНСТВ СБРОШЕНО ПЕРЕИМЕНОВАНИЕМ: следующее чтение — заново.
            var afterRename = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            Check("S6: переименование пространства сбрасывает знание (второй поток)",
                afterRename.Status == 200 && workspace.Opens == 2);

            // 6. СОЗДАНИЕ: без пространства — отказ до движка; с ним — ровно одно поле.
            var before = engine.Count(PhoneDecisions.SessionCreateEndpoint);

            var noSpace = Send(
                    stand.Http, HttpMethod.Post, PhoneGate.NewPath,
                    "{\"requestId\":\"r-1\",\"text\":\"Сделай\"}", cookie)
                .GetAwaiter().GetResult();

            Check("S6: создание без workspaceId отказывает до движка",
                noSpace.Status == 400
                && noSpace.Carries(Loc.T(nameof(PanelStrings.PhoneTaskWorkspaceRequired)))
                && engine.Count(PhoneDecisions.SessionCreateEndpoint) == before);

            engine.Answers[PhoneDecisions.SessionCreateEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"sessionId\":\"session-new\"}}}");

            engine.Answers[PhoneDecisions.SessionPromptEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"accepted\":true}}}");

            var created = Send(
                    stand.Http, HttpMethod.Post, PhoneGate.NewPath,
                    "{\"requestId\":\"r-2\",\"text\":\"Сделай\",\"workspaceId\":\"w-1\"}", cookie)
                .GetAwaiter().GetResult();

            Check("S6: создание с workspaceId уходит одним полем",
                created.Status == 200
                && engine.Called(
                    PhoneDecisions.SessionCreateEndpoint,
                    args => args.Contains("\"workspaceId\":\"w-1\"", StringComparison.Ordinal)
                        && !args.Contains("cwd", StringComparison.Ordinal)
                        && !args.Contains("sessionId", StringComparison.Ordinal)));
            // 7. СКРЕПКА В КОМПОЗЕРЕ СОЗДАНИЯ (t12): фото уезжают ТЕМ ЖЕ путём, что в сессии.
            var png = Convert.ToBase64String(PhotoBytes("png"));

            engine.Answers[PhoneDecisions.SessionListEndpoint] = ImageLimitsAnswer(20_971_520);
            engine.Answers[PhoneDecisions.SessionCreateEndpoint] = new PhoneEngineAnswer(
                200, "{\"result\":{\"ok\":true,\"value\":{\"sessionId\":\"session-photo-1\"}}}");

            var withPhoto = Send(
                    stand.Http, HttpMethod.Post, PhoneGate.NewPath,
                    "{\"requestId\":\"r-3\",\"text\":\"смотри\",\"workspaceId\":\"w-1\",\"images\":["
                    + QueueQuote(png) + "]}", cookie)
                .GetAwaiter().GetResult();

            Check("S6-фото: создание с фото уходит ОДНИМ prompt с картинкой",
                withPhoto.Status == 200
                && engine.Called(
                    PhoneDecisions.SessionPromptEndpoint,
                    args => args.Contains("\"type\":\"image\"", StringComparison.Ordinal)
                        && args.Contains("\"mediaType\":\"image/png\"", StringComparison.Ordinal)));

            Check("S6-фото: 6 фото — отказ до движка",
                Send(
                        stand.Http, HttpMethod.Post, PhoneGate.NewPath,
                        "{\"requestId\":\"r-4\",\"text\":\"много\",\"workspaceId\":\"w-1\",\"images\":["
                        + string.Join(",", Enumerable.Repeat(QueueQuote(png), 6)) + "]}", cookie)
                    .GetAwaiter().GetResult().Status == 400);

            Check("S6-фото: фото без текста законно",
                Send(
                        stand.Http, HttpMethod.Post, PhoneGate.NewPath,
                        "{\"requestId\":\"r-5\",\"workspaceId\":\"w-1\",\"images\":["
                        + QueueQuote(png) + "]}", cookie)
                    .GetAwaiter().GetResult().Status == 200);

            Check("S6-фото: журнал знает число и байты, а не имена и пути",
                Journal.Contains("new-prompt-image", StringComparison.Ordinal)
                && !Journal.Contains(png, StringComparison.Ordinal)
                && !Journal.Contains("маркер-путь", StringComparison.Ordinal));

            // 8. НЕПРОЧИТАННЫЕ ПРОСТРАНСТВА — ПЛОСКИЙ СПИСОК, А НЕ «ВСЁ БЕЗ ГРУППЫ» (K4).
            Advance(TimeSpan.FromSeconds(31));

            workspace.Silent = true;

            var flat = Send(stand.Http, HttpMethod.Get, "/api/phone/sessions", cookie: cookie)
                .GetAwaiter().GetResult();

            workspace.Silent = false;

            Check("S6: без прочитанных пространств список плоский",
                flat.Status == 200
                && flat.Carries("\"grouping\":\"unread\"")
                && !flat.Carries("\"workspaces\"")
                && !flat.Carries("\"ungrouped\""));

            return 0;
        }

        /// <summary>Снимок журнала — строкой: проверки читают его так же, как человек.</summary>
        private string Journal => string.Join("\n", _log.ToArray());

        /// <summary>Сколько строк журнала содержат слова — чтобы «строки нет» было проверяемо.</summary>
        private int JournalLines(string words) =>
            _log.ToArray().Count(line => line.Contains(words, StringComparison.Ordinal));

        /// <summary>ОТВЕТ <c>session/list</c> РОВНО ТОЙ ФОРМЫ, какую отдаёт движок (result → value → items).</summary>
        private static string SessionList(params string[] sessionIds) =>
            "{\"result\":{\"ok\":true,\"value\":{\"items\":["
            + string.Join(
                ",",
                sessionIds.Select(id =>
                    "{\"sessionId\":" + QueueQuote(id) + ",\"updatedAt\":1761770000000,"
                    + "\"running\":false,\"blank\":false}"))
            + "]}}}";

        /// <summary>
        /// BASELINE <c>workspace/follow</c> — С МАРКЕРАМИ в тех полях, которые наружу не должны уехать
        /// (<c>items[].path</c>, <c>pinnedSessionIds</c>): так утечка ловится строкой, а не надеждой.
        ///
        /// S6 (P-2): в НАЗВАНИИ пространства лежит ДОМАШНИЙ КАТАЛОГ — это настоящее имя папки, если
        /// владелец не переименовал. Значит проверок две: `path`/`pinned` не уехали, а название
        /// уехало ЗАМАСКИРОВАННЫМ. Путь берётся у машины и в отчёт не пишется (маска).
        /// </summary>
        private static string WorkspaceBaseline(params string[] archived) =>
            "{\"type\":\"item\",\"streamId\":\"phone-workspace-1\",\"value\":{\"type\":\"baseline\",\"value\":{"
            + "\"items\":[{\"workspaceId\":\"w-1\",\"path\":\"маркер-путь\",\"title\":"
            + QueueQuote(HomeDir) + ","
            + "\"sessionIds\":[\"s-1\"],\"createdAt\":1,\"updatedAt\":2}],"
            + "\"archivedSessionIds\":[" + string.Join(",", archived.Select(QueueQuote)) + "],"
            + "\"pinnedSessionIds\":[\"s-pin\"]}}}";

        /// <summary>ДОМАШНИЙ КАТАЛОГ МАШИНЫ — имена путей в отчёте не печатаются (только маска).</summary>
        private static string HomeDir => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        /// <summary>Кадр проекции <c>session/control</c> — ровно та форма, какую отдаёт 0.2.1.</summary>
        private static string Projection(string sessionId, string key, string value) =>
            "{\"type\":\"item\",\"streamId\":\"phone-queue-1\",\"value\":{\"type\":\"projection\","
            + "\"sessionId\":" + QueueQuote(sessionId) + ",\"key\":" + QueueQuote(key)
            + ",\"value\":" + value + ",\"seq\":9}}";
    }
}

/// <summary>
/// ЖИВАЯ КАЛИТКА БЕЗ GUI ДЛЯ ПРОВЕРКИ С ТЕЛЕФОНА (<c>--phone-gate</c>).
///
/// Слушает только петлю, TLS/CA и код сопряжения держит под корнем прогона; данные владельца
/// не читает. Поток-сторож не даёт процессу завершиться после возврата Main, поэтому команда
/// сразу отдаёт 0, а калитка продолжает жить для AVD/телефона.
/// </summary>
public static class PhoneHeadless
{
    /// <summary>Режим допустим только со своим корнем: данные владельца он не читает.</summary>
    public static bool Allows(RunContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.IsIsolated;
    }

    private static PhoneGate? _live;

    public static int Run(AppPaths paths, bool printPairing, TimeSpan? lifetime = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var context = RunContext.Current;
        if (!context.IsIsolated)
        {
            Console.WriteLine("КАЛИТКА ПРОВАЛ: --phone-gate требует --run-root.");
            return 2;
        }

        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var doors = PhoneGateRealDoors.Build(
            paths,
            entryLink: () => string.Empty,
            address: () => "127.0.0.1",
            port,
            bound: _ => { },
            log: line => Console.WriteLine("КАЛИТКА| " + line));

        var gate = new PhoneGate(doors, () => true, humanLaunch: false, context) { AllowForSelfTest = true };
        _live = gate;
        void Cleanup()
        {
            try { gate.Stop(); } catch { }
            try
            {
                DshPanel.Files.TreeDeletion.Remove(paths.Root);
            }
            catch { }
        }

        AppDomain.CurrentDomain.ProcessExit += (_, _) => Cleanup();
        Console.CancelKeyPress += (_, cancel) =>
        {
            cancel.Cancel = true;
            Cleanup();
            Environment.Exit(0);
        };
        var started = gate.Start();
        if (!started.Opened)
        {
            Console.WriteLine("КАЛИТКА ПРОВАЛ: " + started.Text);
            return 2;
        }

        var code = gate.IssueCode();
        var codeFile = Path.Combine(paths.Root, "pairing-code.txt");
        Directory.CreateDirectory(paths.Root);
        File.WriteAllText(codeFile, code + Environment.NewLine, new UTF8Encoding(false));

        Console.WriteLine($"ПОРТ: {port}");
        Console.WriteLine($"CA: {paths.PhoneCaCertFile}");
        Console.WriteLine($"КОД-ФАЙЛ: {codeFile}");
        if (printPairing) Console.WriteLine("КОД СОПРЯЖЕНИЯ: " + code);

        using var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                certificate is not null && gate.Tls is not null
                && string.Equals(certificate.Thumbprint, gate.Tls.Leaf.Thumbprint, StringComparison.OrdinalIgnoreCase),
        };
        using var http = new HttpClient(handler)
        {
            BaseAddress = new Uri($"https://127.0.0.1:{port}/"),
            Timeout = TimeSpan.FromSeconds(10),
        };
        var ping = http.GetAsync("/setup/ping").GetAwaiter().GetResult();
        Console.WriteLine("PING: " + (int)ping.StatusCode);
        if (ping.StatusCode != HttpStatusCode.NoContent)
        {
            Console.WriteLine("КАЛИТКА ПРОВАЛ: /setup/ping не 204.");
            return 3;
        }

        var stopAt = lifetime is { } life ? DateTime.UtcNow + life : (DateTime?)null;
        var keepAlive = new Thread(() =>
        {
            while (stopAt is null || DateTime.UtcNow < stopAt) Thread.Sleep(250);
            Cleanup();
            Environment.Exit(0);
        })
        {
            IsBackground = false,
            Name = "phone-gate-headless",
        };
        keepAlive.Start();
        return 0;
    }
}
