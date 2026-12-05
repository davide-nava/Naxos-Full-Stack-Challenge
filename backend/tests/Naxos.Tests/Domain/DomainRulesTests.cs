using Naxos.Domain.Entities;
using Naxos.Domain.Rules;

namespace Naxos.Tests.Domain;

public class TimeRangeTests
{
    private static DateTime T(int h, int m = 0) => new(2030, 1, 7, h, m, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(10, 0, 11, 0, 11, 0, 12, 0, false)] // exact touch: existing ends when requested starts
    [InlineData(10, 0, 11, 0, 9, 0, 10, 0, false)]  // exact touch: requested ends when existing starts
    [InlineData(10, 0, 11, 0, 10, 30, 11, 30, true)] // partial overlap (tail)
    [InlineData(10, 0, 11, 0, 9, 30, 10, 30, true)]  // partial overlap (head)
    [InlineData(10, 0, 12, 0, 10, 30, 11, 0, true)]  // requested fully inside existing
    [InlineData(10, 30, 11, 0, 10, 0, 12, 0, true)]  // requested fully contains existing
    [InlineData(10, 0, 11, 0, 10, 0, 11, 0, true)]   // identical
    [InlineData(10, 0, 11, 0, 13, 0, 14, 0, false)]  // disjoint
    public void Overlaps_FollowsStrictInequalities(int es, int em, int ee, int eem, int rs, int rm, int re, int rem, bool expected)
    {
        Assert.Equal(expected, TimeRange.Overlaps(T(es, em), T(ee, eem), T(rs, rm), T(re, rem)));
    }
}

public class AvailabilityTests
{
    private static DateTime Utc(int day, int h, int m = 0) => new(2030, 1, day, h, m, 0, DateTimeKind.Utc);

    private static Availability Weekly(DayOfWeek d, int sh, int eh) =>
        new() { DayOfWeek = d, StartTime = new TimeOnly(sh, 0), EndTime = new TimeOnly(eh, 0) };

    [Fact]
    public void AppliesTo_Weekly_MatchesDayOfWeek()
    {
        var a = Weekly(DayOfWeek.Monday, 9, 17);
        Assert.True(a.AppliesTo(new DateOnly(2030, 1, 7)));
        Assert.False(a.AppliesTo(new DateOnly(2030, 1, 8)));
    }

    [Fact]
    public void AppliesTo_SpecificDate_MatchesOnlyThatDate()
    {
        var a = new Availability { SpecificDate = new DateOnly(2030, 1, 9), StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(10, 0) };
        Assert.True(a.AppliesTo(new DateOnly(2030, 1, 9)));
        Assert.False(a.AppliesTo(new DateOnly(2030, 1, 16)));
    }

    [Theory]
    [InlineData(9, 0, 10, 0, true)]
    [InlineData(16, 0, 17, 0, true)]   // ends exactly at window end
    [InlineData(8, 59, 10, 0, false)]  // starts before the window
    [InlineData(16, 30, 17, 30, false)] // ends after the window
    public void Covers_RequiresFullContainment(int sh, int sm, int eh, int em, bool expected)
    {
        Assert.Equal(expected, Weekly(DayOfWeek.Monday, 9, 17).Covers(Utc(7, sh, sm), Utc(7, eh, em)));
    }

    [Fact]
    public void Covers_WrongDay_IsFalse() =>
        Assert.False(Weekly(DayOfWeek.Monday, 9, 17).Covers(Utc(8, 10), Utc(8, 11)));

    [Fact]
    public void Covers_RangeCrossingMidnight_IsFalse() =>
        Assert.False(Weekly(DayOfWeek.Monday, 0, 23).Covers(Utc(7, 22, 30), Utc(8, 0, 30)));
}
