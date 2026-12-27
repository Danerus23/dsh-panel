using System.Globalization;

namespace DshPanel.Shell;

/// <summary>
/// СТОРОЖ ОПЕРАЦИИ (t8): срок назван числом, и по истечении его — СТРОКА В ЖУРНАЛ (аудит §5, §7.5).
///
/// **От какого случая.** У старта сервера был срок 240 с и не было ни одного слова на случай, когда
/// срок истёк: окно оставалось занятым, кнопки погашены, журнал молчал — человек видел мёртвую
/// панель и не мог отличить «ещё поднимается» от «всё зависло». У копии, наката, баланса и проверки
/// обновлений срока не было вовсе. Это и есть «недоработка логов» словами владельца 29.11.2026.
///
/// **Две формы, и разница между ними — не вкус:**
/// * <see cref="Start"/> с <c>slowAfter</c> = <c>null</c> — ЗАВЕРШЕНИЕ СРОКА: операция снимается,
///   окно оживает (<c>onTimeout</c> снимает занятость), в журнале <c>wd.timeout … state=reset</c>.
///   Так стерегут старт, остановку, баланс, проверку обновлений — их можно прервать без потерь.
/// * <c>slowAfter</c> задан — ВНИМАНИЕ БЕЗ СНЯТИЯ: копию и накат убивать нельзя, недописанный архив
///   хуже медленного; в журнале <c>wd.slow</c>, операция продолжается, окно честно говорит «идёт».
/// * <see cref="StartSlow"/> — ТОЛЬКО ВНИМАНИЕ (DEF-246): срока и снятия нет вовсе; так стерегут
///   копию и накат — там нет <c>wd.timeout</c>, только <c>wd.slow</c>.
///
/// **Почему отдельный класс, а не строчка в каждом месте.** Срок, состояние «уже сказали» и сброс
/// — это решение, и оно обязано проверяться прогоном: часы и «что сбросить» приходят доводами
/// (<see cref="ForTest"/>), поэтому проверка идёт без окон, без таймеров и без ожидания реальных
/// минут — она просто двигает время.
///
/// **Мутации, которые обязаны упасть:** «сторож не пишет строку» · «сторож не зовёт сброс» ·
/// «wd.slow снимает операцию» · «срок не наступает вовсе».
/// </summary>
public sealed class OperationWatch : IDisposable
{
    private readonly string _op;
    private readonly string _clause;
    private readonly string _action;
    private readonly TimeSpan? _limit;
    private readonly TimeSpan? _slowAfter;
    private readonly Action<string> _log;
    private readonly Action? _onTimeout;
    private readonly Func<DateTimeOffset> _clock;
    private readonly DateTimeOffset _started;
    private readonly Timer? _timer;

    private bool _done;
    private bool _slowSaid;
    private bool _timeoutSaid;

    private OperationWatch(
        string op,
        string clause,
        string action,
        TimeSpan? limit,
        TimeSpan? slowAfter,
        Action<string> log,
        Action? onTimeout,
        Func<DateTimeOffset> clock,
        bool armTimer)
    {
        _op = op;
        _clause = clause;
        _action = action;
        _limit = limit;
        _slowAfter = slowAfter;
        _log = log;
        _onTimeout = onTimeout;
        _clock = clock;
        _started = clock();

        if (!armTimer) return;

        // Первый тик — у ближайшего срока: копия с slow-строкой не должна ждать получаса молча.
        TimeSpan? due = slowAfter is { } slow && (limit is null || slow < limit.Value) ? slow : limit;
        if (due is not { } first) return;

        var period = TimeSpan.FromMilliseconds(Math.Clamp(first.TotalMilliseconds / 4, 250, 5_000));

        _timer = new Timer(_ => Check(_clock()), null, first, period);
    }

    /// <summary>Код операции — для поля <c>op=</c> (<c>srv.start</c>, <c>bk.copy</c>…).</summary>
    public string Op => _op;

    /// <summary>Срок, который стерегут; <c>null</c> — сторож только предупреждает (<see cref="StartSlow"/>).</summary>
    public TimeSpan? Limit => _limit;

    /// <summary>Сказано ли уже «не уложилась» — для проверок и для вызывающего.</summary>
    public bool TimedOut => _timeoutSaid;

    /// <summary>
    /// НАЧАТЬ СТЕРЕЧЬ. <paramref name="clause"/> — слова для человека, БЕЗ срока: «подъём сервера».
    /// <paramref name="action"/> — что сброшено (попадает в строку полем и словами).
    /// </summary>
    public static OperationWatch Start(
        string op,
        string clause,
        TimeSpan limit,
        Action<string> log,
        Action? onTimeout = null,
        TimeSpan? slowAfter = null,
        string action = "busy-off",
        Func<DateTimeOffset>? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(op);
        ArgumentNullException.ThrowIfNull(log);

        var watch = new OperationWatch(
            op, clause, action, limit, slowAfter, log, onTimeout, clock ?? (() => DateTimeOffset.Now), armTimer: true);

        return watch;
    }

    /// <summary>
    /// СТОРОЖ ТОЛЬКО ВНИМАНИЕМ (DEF-246): у копии и наката НЕТ срока — их нельзя снимать, недописанный
    /// архив хуже медленного. Поэтому ни <c>wd.timeout</c>, ни <c>onTimeout</c> здесь не бывает вовсе:
    /// по истечении <paramref name="after"/> в журнал идёт одна строка <c>wd.slow</c>, операция идёт дальше.
    /// </summary>
    public static OperationWatch StartSlow(
        string op,
        string clause,
        TimeSpan after,
        Action<string> log,
        Func<DateTimeOffset>? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(op);
        ArgumentNullException.ThrowIfNull(log);

        return new OperationWatch(
            op, clause, "slow", limit: null, slowAfter: after, log, onTimeout: null, clock ?? (() => DateTimeOffset.Now), armTimer: true);
    }

    /// <summary>
    /// ШОВ ПРОВЕРОК: тот же сторож без таймера. Время двигает сам проверяющий через
    /// <see cref="Check"/>, поэтому «срок истёк» проверяется мгновенно и без флаки.
    /// </summary>
    internal static OperationWatch ForTest(
        string op,
        string clause,
        TimeSpan limit,
        Action<string> log,
        Action? onTimeout = null,
        TimeSpan? slowAfter = null,
        string action = "busy-off",
        Func<DateTimeOffset>? clock = null) =>
        new(op, clause, action, limit, slowAfter, log, onTimeout, clock ?? (() => DateTimeOffset.Now), armTimer: false);

    /// <summary>
    /// ШОВ ПРОВЕРОК для slow-only: тот же сторож, но <see cref="Check"/> двигает время проверяющего.
    /// </summary>
    internal static OperationWatch ForTestSlow(
        string op,
        string clause,
        TimeSpan after,
        Action<string> log,
        Func<DateTimeOffset>? clock = null) =>
        new(op, clause, "slow", limit: null, slowAfter: after, log, onTimeout: null, clock ?? (() => DateTimeOffset.Now), armTimer: false);

    /// <summary>Операция кончилась своим ходом: сторож больше не пишет и ничего не снимает.</summary>
    public void Complete()
    {
        _done = true;
        _timer?.Dispose();
    }

    public void Dispose() => Complete();

    /// <summary>
    /// ОДИН ОСМОТР: наступил ли срок. Зовётся таймером и проверкой; повторный вызов после срабатывания
    /// ничего не делает — «сказали один раз» держится флагом, а не порядком вызовов.
    /// </summary>
    internal void Check(DateTimeOffset now)
    {
        if (_done || _timeoutSaid) return;

        var elapsed = now - _started;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;

        if (_slowAfter is { } slow && !_slowSaid && elapsed >= slow)
        {
            _slowSaid = true;

            _log(LogEvent.Warning(LogCode.WatchdogSlow, SlowWords(slow))
                .With("op", _op)
                .With("limit", slow)
                .With("elapsed", elapsed)
                .With("state", "running")
                .Format(now));
        }
        if (_limit is not { } limit || elapsed < limit) return;

        _timeoutSaid = true;
        _timer?.Dispose();

        // СБРОС — ДО СТРОКИ: к моменту, когда журнал прочитают, состояние уже обязано быть снято,
        // иначе строка «состояние сброшено» была бы обещанием, а не фактом.
        try
        {
            _onTimeout?.Invoke();
        }
        catch (Exception error)
        {
            _log(LogEvent.Error(LogCode.UiOperationFailed, "сброс состояния после сторожа не удался")
                .With("op", _op)
                .With("ex", error.GetType().Name)
                .With("msg", error.Message)
                .Format(now));
        }

        _log(LogEvent.Warning(LogCode.WatchdogTimeout, TimeoutWords())
            .With("op", _op)
            .With("limit", limit)
            .With("elapsed", elapsed)
            .With("state", "reset")
            .With("action", _action)
            .Format(now));
    }

    /// <summary>Слова «не уложилась» — с числами, а не «долго».</summary>
    private string TimeoutWords() =>
        "сторож: " + _clause + " — срок " + Seconds(_limit ?? TimeSpan.Zero) + " с истёк, операция снята, состояние сброшено";

    /// <summary>Слова «идёт долго» — без снятия, потому что операцию убивать нельзя.</summary>
    private string SlowWords(TimeSpan slow) =>
        "сторож: " + _clause + " — идёт уже " + Seconds(slow) + " с, операция продолжается";

    private static string Seconds(TimeSpan value) =>
        ((long)Math.Round(value.TotalSeconds, MidpointRounding.AwayFromZero))
            .ToString(CultureInfo.InvariantCulture);
}
