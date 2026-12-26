using System.Globalization;

namespace DshPanel.Server;

/// <summary>
/// ВЕРСИЯ NODE ЧИСЛАМИ (то, что приходит из `node --version` и из `engines.node`). Только три
/// числовые части: предрелизных хвостов у Node в объявлениях движка не бывает, а если форма
/// окажется незнакомой — она честно не разбирается, а не угадывается.
/// </summary>
internal readonly record struct NodeVersion(int Major, int Minor, int Patch) : IComparable<NodeVersion>
{
    /// <summary>Ноль — нижняя граница любого диапазона (`0.0.0`).</summary>
    public static NodeVersion Zero => new(0, 0, 0);

    /// <summary>Разобрать `24.24.0` / `v24.24.0` / `24` / `24.22`. Мусор — «не разобралось».</summary>
    public static bool TryParse(string? text, out NodeVersion version)
    {
        version = Zero;

        if (string.IsNullOrWhiteSpace(text)) return false;

        var line = text.Trim();
        if (line.StartsWith('v') || line.StartsWith('V')) line = line[1..];

        var parts = line.Split('.');
        if (parts.Length is < 1 or > 3) return false;

        var numbers = new int[3];

        for (var index = 0; index < parts.Length; index++)
        {
            if (parts[index].Length == 0 || !parts[index].All(char.IsAsciiDigit)) return false;
            if (!int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index])) return false;
        }

        version = new NodeVersion(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    public int CompareTo(NodeVersion other)
    {
        if (Major != other.Major) return Major < other.Major ? -1 : 1;
        if (Minor != other.Minor) return Minor < other.Minor ? -1 : 1;
        if (Patch != other.Patch) return Patch < other.Patch ? -1 : 1;
        return 0;
    }

    public static bool operator <(NodeVersion left, NodeVersion right) => left.CompareTo(right) < 0;
    public static bool operator >(NodeVersion left, NodeVersion right) => left.CompareTo(right) > 0;
    public static bool operator <=(NodeVersion left, NodeVersion right) => left.CompareTo(right) <= 0;
    public static bool operator >=(NodeVersion left, NodeVersion right) => left.CompareTo(right) >= 0;

    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}

/// <summary>
/// ОДИН ОТРЕЗОК ДОПУСТИМЫХ ВЕРСИЙ: `[low, high)` и с включёнными, и с открытыми концами.
/// Верх без границы — <c>null</c> («и новее»).
/// </summary>
internal readonly record struct NodeInterval(
    NodeVersion Low,
    bool LowInclusive,
    NodeVersion? High,
    bool HighInclusive)
{
    /// <summary>Есть ли версия внутри отрезка.</summary>
    public bool Contains(NodeVersion version)
    {
        if (version < Low) return false;
        if (version.CompareTo(Low) == 0 && !LowInclusive) return false;

        if (High is { } high)
        {
            if (version > high) return false;
            if (version.CompareTo(high) == 0 && !HighInclusive) return false;
        }

        return true;
    }

    /// <summary>Пересечение отрезков; <c>null</c> — пустое (такая версия не требуется ни одним условием).</summary>
    public static NodeInterval? Intersect(NodeInterval left, NodeInterval right)
    {
        NodeVersion low;
        bool lowInclusive;

        var byLow = left.Low.CompareTo(right.Low);

        if (byLow > 0) { low = left.Low; lowInclusive = left.LowInclusive; }
        else if (byLow < 0) { low = right.Low; lowInclusive = right.LowInclusive; }
        else { low = left.Low; lowInclusive = left.LowInclusive && right.LowInclusive; }

        NodeVersion? high;
        bool highInclusive;

        if (left.High is null) { high = right.High; highInclusive = right.HighInclusive; }
        else if (right.High is null) { high = left.High; highInclusive = left.HighInclusive; }
        else
        {
            var byHigh = left.High.Value.CompareTo(right.High.Value);

            if (byHigh < 0) { high = left.High; highInclusive = left.HighInclusive; }
            else if (byHigh > 0) { high = right.High; highInclusive = right.HighInclusive; }
            else { high = left.High; highInclusive = left.HighInclusive && right.HighInclusive; }
        }

        if (high is { } top)
        {
            var order = low.CompareTo(top);

            if (order > 0) return null;
            if (order == 0 && !(lowInclusive && highInclusive)) return null;
        }

        return new NodeInterval(low, lowInclusive, high, highInclusive);
    }
}

/// <summary>
/// ДИАПАЗОН ВЕРСИЙ NODE ПО ПРАВИЛАМ npm, НО БЕЗ ДОГАДОК: объединение наборов (`||`) и
/// пересечение условий внутри набора (пробел).
///
/// **Зачем.** `0.3.0-rc.4` объявляет `engines.node = "^24.22.3 || >=26.13.1"`. Прежний разбор
/// отбрасывал условия с `||` и сравнивал с одной нижней границей — и **25.x, и системный Node
/// 26.9.0** были бы сочтены годными, хотя ни одна ветка диапазона их не допускает. Панель ставила
/// бы движок под неподходящий Node и узнавала об этом из `EBADENGINE`, а не из своего решения.
///
/// **Что понимается.** `&gt;=`, `&gt;`, `&lt;`, `&lt;=`, `=`, `^`, `~`, x-диапазоны (`24.x`,
/// `24.22.x`, `24`, `24.22`), `*`, объединение `||`, пересечение пробелом. **Голое `24.24.0`
/// остаётся тем же, чем было у панели с первого дня, — нижней границей (`&gt;= 24.24.0`):** на
/// этом держатся объявления порога, которые панель показывала человеку словами. Точное равенство
/// выражается явным `=`. Незнакомая форма (предрелизный хвост, `~&gt;`, диапазон через дефис) —
/// **не «годится», а «не разобралось»**: <see cref="TryParse"/> отвечает `null`.
/// </summary>
internal sealed class NodeRange
{
    private NodeRange(IReadOnlyList<NodeInterval> intervals) => Intervals = intervals;

    /// <summary>Отрезки допустимых версий. Пустой список — не годится ни одна версия.</summary>
    public IReadOnlyList<NodeInterval> Intervals { get; }

    /// <summary>Требований нет вовсе («`*`»).</summary>
    public bool Any => Intervals.Count == 1
        && Intervals[0].Low == NodeVersion.Zero
        && Intervals[0].LowInclusive
        && Intervals[0].High is null;

    /// <summary>Требование, которое не проходит ни одна версия.</summary>
    public bool None => Intervals.Count == 0;

    /// <summary>Нет требований вовсе — «годится всё».</summary>
    public static NodeRange Everything { get; } = new(new[] { new NodeInterval(NodeVersion.Zero, true, null, false) });

    /// <summary>Ничего не годится — так выглядит противоречие в объявлениях замка.</summary>
    public static NodeRange Nothing { get; } = new(Array.Empty<NodeInterval>());

    /// <summary>Есть ли версия в диапазоне.</summary>
    public bool Contains(NodeVersion version) => Intervals.Any(interval => interval.Contains(version));

    /// <summary>Разобрать диапазон. <c>null</c> — форма незнакомая (или пустая часть между `||`).</summary>
    public static NodeRange? TryParse(string? text)
    {
        if (text is null) return null;

        var line = text.Trim();
        if (line.Length == 0) return Everything;

        var intervals = new List<NodeInterval>();

        foreach (var raw in line.Split("||", StringSplitOptions.None))
        {
            var alternative = raw.Trim();
            if (alternative.Length == 0) return null;

            var one = ParseAlternative(alternative);
            if (one is null) return null;
            if (one.Value.High is null && one.Value.Low == NodeVersion.Zero && one.Value.LowInclusive)
            {
                // `*` в одной из ветвей — ветка «годится всё», остальные ничего не сужают.
                return Everything;
            }

            intervals.Add(one.Value);
        }

        return new NodeRange(Merge(intervals));
    }

    /// <summary>Пересечение диапазонов: годится только то, что годится в обоих.</summary>
    public static NodeRange Intersect(NodeRange left, NodeRange right)
    {
        var result = new List<NodeInterval>();

        foreach (var one in left.Intervals)
        {
            foreach (var two in right.Intervals)
            {
                var both = NodeInterval.Intersect(one, two);
                if (both is not null) result.Add(both.Value);
            }
        }

        return new NodeRange(Merge(result));
    }

    /// <summary>Текстовая форма: `&gt;=24.22.3 &lt;25.0.0 || &gt;=26.13.1`. Пустой диапазон — `&lt;0.0.0`.</summary>
    public override string ToString()
    {
        if (Intervals.Count == 0) return "<0.0.0";

        return string.Join(" || ", Intervals.Select(Write));
    }

    private static NodeInterval? ParseAlternative(string alternative)
    {
        var tokens = new List<string>();
        var raw = alternative.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        for (var index = 0; index < raw.Length; index++)
        {
            var token = raw[index];

            // `>= 14.13` — оператор и версия могут стоять через пробел; склеиваем, а одинокий
            // оператор в конце — незнакомая форма.
            if (IsOperator(token))
            {
                if (index + 1 >= raw.Length) return null;
                token += raw[++index];
            }

            tokens.Add(token);
        }

        if (tokens.Count == 0) return null;

        var current = NodeRange.Everything.Intervals[0];

        foreach (var token in tokens)
        {
            var parsed = ParseToken(token);
            if (parsed is null) return null;

            var both = NodeInterval.Intersect(current, parsed.Value);
            if (both is null) return null;

            current = both.Value;
        }

        return current;
    }

    private static bool IsOperator(string token) => token is ">=" or "<=" or ">" or "<" or "=" or "^" or "~";

    private static NodeInterval? ParseToken(string token)
    {
        var text = token.Trim();
        if (text.Length == 0) return null;

        if (text is "*" or "x" or "X") return NodeRange.Everything.Intervals[0];

        var op = string.Empty;

        foreach (var candidate in new[] { ">=", "<=", ">", "<", "=", "^", "~" })
        {
            if (!text.StartsWith(candidate, StringComparison.Ordinal)) continue;
            op = candidate;
            text = text[candidate.Length..].Trim();
            break;
        }

        if (text.Length == 0) return null;

        // x-диапазон (`24.x`, `24.22`) — только без оператора или с `=`.
        if (HasWildcard(text))
        {
            if (op.Length > 0 && op != "=") return null;
            return Wildcard(text);
        }

        if (!TryParseVersion(text, out var version, out var specified)) return null;

        return op switch
        {
            ">=" => new NodeInterval(version, true, null, false),
            ">" => new NodeInterval(version, false, null, false),
            "<" => new NodeInterval(NodeVersion.Zero, true, version, false),
            "<=" => new NodeInterval(NodeVersion.Zero, true, version, true),
            "=" => specified == 3
                ? new NodeInterval(version, true, version, true)
                : Wildcard(text),
            "^" => new NodeInterval(version, true, Caret(version, specified), false),
            "~" => new NodeInterval(version, true, Tilde(version, specified), false),
            _ => specified == 3
                ? new NodeInterval(version, true, null, false)
                : Wildcard(text),
        };
    }

    private static bool HasWildcard(string text) =>
        text.Contains('x', StringComparison.OrdinalIgnoreCase)
        || text.Contains('*', StringComparison.Ordinal);

    /// <summary>X-диапазон: `24` и `24.x` → [24.0.0, 25.0.0); `24.22` и `24.22.x` → [24.22.0, 24.23.0).</summary>
    private static NodeInterval? Wildcard(string text)
    {
        var parts = text.Split('.');
        if (parts.Length is < 1 or > 3) return null;

        var numbers = new int[3];
        var wildcardAt = parts.Length;

        for (var index = 0; index < parts.Length; index++)
        {
            var part = parts[index];

            if (part is "x" or "X" or "*")
            {
                wildcardAt = index;
                break;
            }

            if (part.Length == 0 || !part.All(char.IsAsciiDigit)) return null;
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index])) return null;
        }

        // После звёздочки не может стоять конкретное число: `24.x.3` — не форма npm.
        for (var index = wildcardAt; index < parts.Length; index++)
        {
            if (parts[index] is not ("x" or "X" or "*")) return null;
        }

        if (wildcardAt == 0) return NodeRange.Everything.Intervals[0];

        if (wildcardAt == 1)
            return new NodeInterval(new NodeVersion(numbers[0], 0, 0), true, new NodeVersion(numbers[0] + 1, 0, 0), false);

        return new NodeInterval(
            new NodeVersion(numbers[0], numbers[1], 0), true,
            new NodeVersion(numbers[0], numbers[1] + 1, 0), false);
    }

    /// <summary>Разобрать версию из условия: 1–3 числовые части, без звёздочек.</summary>
    private static bool TryParseVersion(string text, out NodeVersion version, out int specified)
    {
        version = NodeVersion.Zero;
        specified = 0;

        // `>=v12.22.7` встречается в настоящих объявлениях (saxes 6.0.0) — ведущая `v` не портит версию.
        if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];

        var parts = text.Split('.');
        if (parts.Length is < 1 or > 3) return false;

        var numbers = new int[3];

        for (var index = 0; index < parts.Length; index++)
        {
            if (parts[index].Length == 0 || !parts[index].All(char.IsAsciiDigit)) return false;
            if (!int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index])) return false;
        }

        version = new NodeVersion(numbers[0], numbers[1], numbers[2]);
        specified = parts.Length;
        return true;
    }

    /// <summary>Правая граница `^`: та же старшая часть, левее первой ненулевой.</summary>
    private static NodeVersion Caret(NodeVersion version, int specified)
    {
        if (version.Major > 0) return new NodeVersion(version.Major + 1, 0, 0);
        if (version.Minor > 0) return new NodeVersion(0, version.Minor + 1, 0);
        if (version.Patch > 0) return new NodeVersion(0, 0, version.Patch + 1);

        // `^0` — до 1.0.0, `^0.0` — до 0.1.0: ноль без указанных частей не «точная версия».
        return specified switch
        {
            1 => new NodeVersion(1, 0, 0),
            2 => new NodeVersion(0, 1, 0),
            _ => new NodeVersion(0, 0, 1),
        };
    }

    /// <summary>Правая граница `~`: `~24.22.3` и `~24.22` — до 24.23.0; `~24` — до 25.0.0.</summary>
    private static NodeVersion Tilde(NodeVersion version, int specified) =>
        specified >= 2
            ? new NodeVersion(version.Major, version.Minor + 1, 0)
            : new NodeVersion(version.Major + 1, 0, 0);

    private static IReadOnlyList<NodeInterval> Merge(List<NodeInterval> intervals)
    {
        if (intervals.Count <= 1) return intervals;

        var ordered = intervals
            .OrderBy(interval => interval.Low)
            .ThenBy(interval => interval.LowInclusive ? 0 : 1)
            .ToList();

        var merged = new List<NodeInterval> { ordered[0] };

        foreach (var next in ordered.Skip(1))
        {
            var last = merged[^1];

            // Сливаем только реально пересекающиеся (или сразу следующие) отрезки: иначе
            // `>=24.22.3 <25.0.0 || >=26.13.1` читался бы как один сплошной диапазон.
            var order = last.High is { } top ? top.CompareTo(next.Low) : 1;

            if (last.High is null || order > 0 || (order == 0 && (last.HighInclusive || next.LowInclusive)))
            {
                NodeVersion? high;
                bool highInclusive;

                if (last.High is null) { high = null; highInclusive = false; }
                else if (next.High is null) { high = null; highInclusive = false; }
                else if (last.High.Value.CompareTo(next.High.Value) >= 0) { high = last.High; highInclusive = last.HighInclusive; }
                else { high = next.High; highInclusive = next.HighInclusive; }

                merged[^1] = new NodeInterval(last.Low, last.LowInclusive, high, highInclusive);
                continue;
            }

            merged.Add(next);
        }

        return merged;
    }

    private static string Write(NodeInterval interval)
    {
        if (interval.Low == NodeVersion.Zero && interval.LowInclusive)
        {
            if (interval.High is null) return "*";
            return (interval.HighInclusive ? "<=" : "<") + interval.High.Value;
        }

        if (interval.High is null)
            return (interval.LowInclusive ? ">=" : ">") + interval.Low;

        if (interval.Low == interval.High.Value && interval.LowInclusive && interval.HighInclusive)
            return "=" + interval.Low;

        return (interval.LowInclusive ? ">=" : ">") + interval.Low
            + " "
            + (interval.HighInclusive ? "<=" : "<") + interval.High.Value;
    }
}
