namespace Naxos.Domain.Rules;

/// <summary>Half-open time range helpers <c>[start, end)</c>.</summary>
public static class TimeRange
{
    /// <summary>
    /// Two half-open ranges overlap iff <c>aStart &lt; bEnd AND aEnd &gt; bStart</c>.
    /// Ranges that merely touch (one ends exactly when the other starts) do NOT overlap.
    /// </summary>
    public static bool Overlaps(DateTime aStart, DateTime aEnd, DateTime bStart, DateTime bEnd) =>
        aStart < bEnd && aEnd > bStart;
}
