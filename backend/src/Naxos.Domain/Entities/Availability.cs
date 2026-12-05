namespace Naxos.Domain.Entities;

/// <summary>
/// An availability window of a professional. Either recurring weekly (<see cref="DayOfWeek"/>)
/// or tied to one calendar date (<see cref="SpecificDate"/>) — exactly one is set.
/// Times are expressed in UTC.
/// </summary>
public class Availability
{
    /// <summary>Primary key.</summary>
    public Guid Id { get; set; }

    /// <summary>Owner (professional).</summary>
    public Guid ProfessionalId { get; set; }

    /// <summary>Owner navigation.</summary>
    public User? Professional { get; set; }

    /// <summary>Weekday for recurring windows.</summary>
    public DayOfWeek? DayOfWeek { get; set; }

    /// <summary>Date for one-off windows.</summary>
    public DateOnly? SpecificDate { get; set; }

    /// <summary>Window start (inclusive, UTC).</summary>
    public TimeOnly StartTime { get; set; }

    /// <summary>Window end (exclusive, UTC). Always greater than <see cref="StartTime"/>.</summary>
    public TimeOnly EndTime { get; set; }

    /// <summary>Whether this window applies to the given UTC date.</summary>
    public bool AppliesTo(DateOnly date) =>
        SpecificDate is { } specific ? specific == date : DayOfWeek == date.DayOfWeek;

    /// <summary>
    /// Whether the window fully contains <c>[startUtc, endUtc)</c>. A range crossing midnight is never
    /// covered because windows live inside a single day.
    /// </summary>
    public bool Covers(DateTime startUtc, DateTime endUtc)
    {
        var date = DateOnly.FromDateTime(startUtc);
        return DateOnly.FromDateTime(endUtc) == date
            && AppliesTo(date)
            && TimeOnly.FromDateTime(startUtc) >= StartTime
            && TimeOnly.FromDateTime(endUtc) <= EndTime;
    }
}
