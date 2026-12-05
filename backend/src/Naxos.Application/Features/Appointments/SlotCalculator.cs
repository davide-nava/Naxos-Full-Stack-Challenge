using Naxos.Domain.Entities;
using Naxos.Domain.Rules;

namespace Naxos.Application.Features.Appointments;

/// <summary>A free bookable slot.</summary>
public sealed record SlotDto(DateTime StartAtUtc, DateTime EndAtUtc);

/// <summary>Pure slot generation: availability windows minus confirmed appointments minus the past.</summary>
public static class SlotCalculator
{
    /// <summary>Slots start on a fixed grid of this many minutes.</summary>
    public const int StepMinutes = 15;

    /// <summary>Computes free slots for one UTC date.</summary>
    public static IReadOnlyList<SlotDto> Compute(
        DateOnly date,
        IEnumerable<Availability> windows,
        IEnumerable<(DateTime Start, DateTime End)> confirmed,
        int durationMinutes,
        DateTime nowUtc)
    {
        var booked = confirmed.ToList();
        var duration = TimeSpan.FromMinutes(durationMinutes);
        var result = new SortedDictionary<DateTime, SlotDto>(); // de-duplicates overlapping windows

        foreach (var window in windows.Where(w => w.AppliesTo(date)))
        {
            var cursor = date.ToDateTime(window.StartTime, DateTimeKind.Utc);
            var windowEnd = date.ToDateTime(window.EndTime, DateTimeKind.Utc);
            for (; cursor + duration <= windowEnd; cursor = cursor.AddMinutes(StepMinutes))
            {
                var end = cursor + duration;
                if (cursor > nowUtc && !booked.Any(b => TimeRange.Overlaps(b.Start, b.End, cursor, end)))
                {
                    result[cursor] = new SlotDto(cursor, end);
                }
            }
        }

        return result.Values.ToList();
    }
}
