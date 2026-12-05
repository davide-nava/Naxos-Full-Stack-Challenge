using Naxos.Application.Features.Appointments;
using Naxos.Domain.Entities;
using Naxos.Tests.Support;

namespace Naxos.Tests.Application;

public class SlotCalculatorTests
{
    private static readonly DateOnly Day = new(2030, 1, 7);

    private static Availability Window(int sh, int eh, int sm = 0, int em = 0) =>
        new() { DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(sh, sm), EndTime = new TimeOnly(eh, em) };

    private static (DateTime, DateTime) Booked(int sh, int sm, int eh, int em) =>
        (TestApp.MondayAt(sh, sm), TestApp.MondayAt(eh, em));

    [Fact]
    public void Generates_SlotsOnFifteenMinuteGrid_ThatFitInsideTheWindow()
    {
        var slots = SlotCalculator.Compute(Day, [Window(9, 11)], [], 60, TestApp.Now);

        Assert.Equal(
            [TestApp.MondayAt(9), TestApp.MondayAt(9, 15), TestApp.MondayAt(9, 30), TestApp.MondayAt(9, 45), TestApp.MondayAt(10)],
            slots.Select(s => s.StartAtUtc).ToArray());
        Assert.All(slots, s => Assert.Equal(TimeSpan.FromMinutes(60), s.EndAtUtc - s.StartAtUtc));
    }

    [Fact]
    public void Excludes_SlotsOverlappingConfirmedAppointments_ButAllowsTouching()
    {
        var slots = SlotCalculator.Compute(Day, [Window(9, 13)], [Booked(10, 0, 11, 0)], 60, TestApp.Now)
            .Select(s => s.StartAtUtc).ToList();

        Assert.Contains(TestApp.MondayAt(9), slots);          // ends at 10:00 == existing start: allowed
        Assert.DoesNotContain(TestApp.MondayAt(9, 15), slots);
        Assert.DoesNotContain(TestApp.MondayAt(10), slots);
        Assert.DoesNotContain(TestApp.MondayAt(10, 45), slots);
        Assert.Contains(TestApp.MondayAt(11), slots);         // starts at 11:00 == existing end: allowed
    }

    [Fact]
    public void Excludes_SlotsInThePast()
    {
        var now = TestApp.MondayAt(10, 0);
        var slots = SlotCalculator.Compute(Day, [Window(9, 12)], [], 30, now).Select(s => s.StartAtUtc).ToList();

        Assert.DoesNotContain(TestApp.MondayAt(9, 45), slots);
        Assert.DoesNotContain(now, slots); // "now" itself is already in the past for booking purposes
        Assert.Contains(TestApp.MondayAt(10, 15), slots);
    }

    [Fact]
    public void Ignores_WindowsOfOtherDays_AndEmptyInput()
    {
        var tuesday = new Availability { DayOfWeek = DayOfWeek.Tuesday, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(12, 0) };
        Assert.Empty(SlotCalculator.Compute(Day, [tuesday], [], 30, TestApp.Now));
        Assert.Empty(SlotCalculator.Compute(Day, [], [], 30, TestApp.Now));
    }

    [Fact]
    public void ServiceLongerThanWindow_YieldsNoSlots() =>
        Assert.Empty(SlotCalculator.Compute(Day, [Window(9, 10)], [], 90, TestApp.Now));

    [Fact]
    public void OverlappingWindows_AreDeduplicated()
    {
        var slots = SlotCalculator.Compute(Day, [Window(9, 11), Window(10, 12)], [], 60, TestApp.Now);
        Assert.Equal(slots.Count, slots.Select(s => s.StartAtUtc).Distinct().Count());
    }

    [Fact]
    public void SpecificDateWindow_IsUsedOnlyOnThatDate()
    {
        var oneOff = new Availability { SpecificDate = Day, StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(10, 0) };
        Assert.Single(SlotCalculator.Compute(Day, [oneOff], [], 60, TestApp.Now));
        Assert.Empty(SlotCalculator.Compute(Day.AddDays(7), [oneOff], [], 60, TestApp.Now));
    }
}
