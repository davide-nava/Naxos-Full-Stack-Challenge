using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Naxos.Application.Common;
using Naxos.Application.Features.Appointments;
using Naxos.Domain.Entities;
using Naxos.Domain.Enums;
using Naxos.Tests.Support;

namespace Naxos.Tests.Application;

/// <summary>The critical rules: availability, overlap detection, past bookings, cancelled slots, concurrency.</summary>
public class BookingTests : IAsyncLifetime
{
    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private Task<AppointmentDto> Book(Guid service, DateTime start, string? notes = null) =>
        _app.Send(new BookAppointmentCommand(service, new DateTimeOffset(start), notes));

    private async Task GivenExisting(DateTime start, int minutes, AppointmentStatus status = AppointmentStatus.Confirmed) =>
        await _app.InsertAppointmentAsync(_app.ProA, _app.Svc60A, _app.ClientB, start, minutes, status);

    [Fact]
    public async Task Book_Succeeds_AndComputesEndFromServiceDuration()
    {
        _app.AsClientA();
        var result = await Book(_app.Svc60A, TestApp.MondayAt(10), "  bring MRI  ");

        Assert.Equal(TestApp.MondayAt(10), result.StartAtUtc);
        Assert.Equal(TestApp.MondayAt(11), result.EndAtUtc);
        Assert.Equal(AppointmentStatus.Confirmed, result.Status);
        Assert.Equal("bring MRI", result.Notes);
        Assert.Equal(_app.ClientA, result.ClientId);
        Assert.Equal(_app.ProA, result.ProfessionalId);
        Assert.Equal("pro-a", result.ProfessionalName);
        Assert.Equal("Sixty", result.ServiceName);
    }

    [Fact]
    public async Task Book_NormalisesNonUtcOffsetsToUtc()
    {
        _app.AsClientA();
        var local = new DateTimeOffset(TestApp.MondayAt(12), TimeSpan.Zero).ToOffset(TimeSpan.FromHours(2));
        var result = await _app.Send(new BookAppointmentCommand(_app.Svc60A, local, null));
        Assert.Equal(TestApp.MondayAt(12), result.StartAtUtc);
        Assert.Equal(DateTimeKind.Utc, result.StartAtUtc.Kind);
    }

    [Fact]
    public async Task Book_BlankNotes_StoredAsNull()
    {
        _app.AsClientA();
        Assert.Null((await Book(_app.Svc60A, TestApp.MondayAt(10), "   ")).Notes);
    }

    // ---- Boundary touching is ALLOWED --------------------------------------------------------------

    [Fact]
    public async Task ExactBoundaryTouch_RequestStartsWhenExistingEnds_IsAllowed()
    {
        await GivenExisting(TestApp.MondayAt(10), 60);
        _app.AsClientA();
        var result = await Book(_app.Svc60A, TestApp.MondayAt(11));
        Assert.Equal(TestApp.MondayAt(11), result.StartAtUtc);
    }

    [Fact]
    public async Task ExactBoundaryTouch_RequestEndsWhenExistingStarts_IsAllowed()
    {
        await GivenExisting(TestApp.MondayAt(10), 60);
        _app.AsClientA();
        var result = await Book(_app.Svc60A, TestApp.MondayAt(9));
        Assert.Equal(TestApp.MondayAt(10), result.EndAtUtc);
    }

    // ---- Overlaps are REJECTED with 409 ------------------------------------------------------------

    [Theory]
    [InlineData(10, 30)] // partial overlap with the tail of the existing one
    [InlineData(9, 30)]  // partial overlap with the head
    [InlineData(10, 0)]  // identical slot
    [InlineData(10, 15)]
    [InlineData(9, 45)]
    public async Task PartialOrIdenticalOverlap_IsRejectedWithConflict(int hour, int minute)
    {
        await GivenExisting(TestApp.MondayAt(10), 60);
        _app.AsClientA();
        await Assert.ThrowsAsync<ConflictException>(() => Book(_app.Svc60A, TestApp.MondayAt(hour, minute)));
    }

    [Fact]
    public async Task RequestFullyInsideExisting_IsRejected()
    {
        await GivenExisting(TestApp.MondayAt(10), 120);
        _app.AsClientA();
        await Assert.ThrowsAsync<ConflictException>(() => Book(_app.Svc30A, TestApp.MondayAt(10, 30)));
    }

    [Fact]
    public async Task RequestFullyEnclosingExisting_IsRejected()
    {
        await GivenExisting(TestApp.MondayAt(10, 30), 30);
        _app.AsClientA();
        await Assert.ThrowsAsync<ConflictException>(() => Book(_app.Svc120A, TestApp.MondayAt(10)));
    }

    [Fact]
    public async Task CancelledAppointments_DoNotBlockNewBookings()
    {
        await GivenExisting(TestApp.MondayAt(10), 60, AppointmentStatus.Cancelled);
        _app.AsClientA();
        var result = await Book(_app.Svc60A, TestApp.MondayAt(10));
        Assert.Equal(AppointmentStatus.Confirmed, result.Status);
    }

    [Fact]
    public async Task SameTimeWithAnotherProfessional_IsAllowed()
    {
        await GivenExisting(TestApp.MondayAt(10), 60);
        _app.AsClientA();
        var result = await Book(_app.Svc60B, TestApp.MondayAt(10));
        Assert.Equal(_app.ProB, result.ProfessionalId);
    }

    [Fact]
    public async Task SecondBookingOfSameSlot_ThroughTheApi_IsRejected()
    {
        _app.AsClientA();
        await Book(_app.Svc60A, TestApp.MondayAt(14));
        _app.AsClientB();
        var ex = await Assert.ThrowsAsync<ConflictException>(() => Book(_app.Svc60A, TestApp.MondayAt(14)));
        Assert.Contains("overlapping", ex.Message);
    }

    // ---- Past / availability -----------------------------------------------------------------------

    [Fact]
    public async Task BookingInThePast_IsRejectedAsBadRequest()
    {
        _app.AsClientA();
        await Assert.ThrowsAsync<BadRequestException>(() => Book(_app.Svc60A, TestApp.Now.AddMinutes(-1)));
        await Assert.ThrowsAsync<BadRequestException>(() => Book(_app.Svc60A, TestApp.Now)); // "now" is not in the future
    }

    [Theory]
    [InlineData(8, 0)]   // before the window opens
    [InlineData(8, 30)]  // straddles the opening
    [InlineData(16, 30)] // ends after the window closes
    [InlineData(17, 0)]  // starts when the window closes
    public async Task OutsideAvailability_IsRejected(int hour, int minute)
    {
        _app.AsClientA();
        await Assert.ThrowsAsync<BusinessRuleException>(() => Book(_app.Svc60A, TestApp.MondayAt(hour, minute)));
    }

    [Fact]
    public async Task WindowBoundaries_AreInclusiveForStartAndEnd()
    {
        _app.AsClientA();
        Assert.NotNull(await Book(_app.Svc60A, TestApp.MondayAt(9)));   // starts exactly when the window opens
        Assert.NotNull(await Book(_app.Svc60A, TestApp.MondayAt(16)));  // ends exactly when it closes
    }

    [Fact]
    public async Task DayWithoutAvailability_IsRejected()
    {
        _app.AsClientA();
        await Assert.ThrowsAsync<BusinessRuleException>(() => Book(_app.Svc60A, TestApp.MondayAt(10).AddDays(1)));
    }

    [Fact]
    public async Task SpecificDateAvailability_AllowsBookingOnThatDateOnly()
    {
        var tuesday = TestApp.Monday.AddDays(1);
        await _app.Db(async db =>
        {
            db.Availabilities.Add(new Availability
            {
                Id = Guid.NewGuid(), ProfessionalId = _app.ProA, SpecificDate = DateOnly.FromDateTime(tuesday),
                StartTime = new TimeOnly(12, 0), EndTime = new TimeOnly(13, 0),
            });
            await db.SaveChangesAsync();
            return 0;
        });

        _app.AsClientA();
        Assert.NotNull(await Book(_app.Svc60A, tuesday.AddHours(12)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => Book(_app.Svc60A, tuesday.AddDays(7).AddHours(12)));
    }

    [Fact]
    public async Task BookingCrossingMidnight_IsRejected()
    {
        _app.AsClientA();
        await Assert.ThrowsAsync<BusinessRuleException>(() => Book(_app.Svc60A, TestApp.Monday.AddHours(23).AddMinutes(30)));
    }

    // ---- Service / role / validation ---------------------------------------------------------------

    [Fact]
    public async Task InactiveOrUnknownService_IsNotFound()
    {
        _app.AsClientA();
        await Assert.ThrowsAsync<NotFoundException>(() => Book(_app.SvcInactiveA, TestApp.MondayAt(10)));
        await Assert.ThrowsAsync<NotFoundException>(() => Book(Guid.NewGuid(), TestApp.MondayAt(10)));
    }

    [Fact]
    public async Task Professional_CannotBook()
    {
        _app.AsProB();
        await Assert.ThrowsAsync<ForbiddenException>(() => Book(_app.Svc60A, TestApp.MondayAt(10)));
    }

    [Fact]
    public async Task Anonymous_CannotBook()
    {
        _app.As(null, null);
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => Book(_app.Svc60A, TestApp.MondayAt(10)));
    }

    [Fact]
    public async Task Validation_RejectsEmptyServiceDefaultDateAndLongNotes()
    {
        _app.AsClientA();
        await Assert.ThrowsAsync<ValidationException>(() => Book(Guid.Empty, TestApp.MondayAt(10)));
        await Assert.ThrowsAsync<ValidationException>(() => _app.Send(new BookAppointmentCommand(_app.Svc60A, default, null)));
        await Assert.ThrowsAsync<ValidationException>(() => Book(_app.Svc60A, TestApp.MondayAt(10), new string('x', 501)));
    }

    // ---- Concurrency -------------------------------------------------------------------------------

    [Fact]
    public async Task ConcurrentBookingsOfTheSameSlot_ExactlyOneWins()
    {
        _app.AsClientA();
        var attempts = Enumerable.Range(0, 8).Select(async _ =>
        {
            try
            {
                await Book(_app.Svc60A, TestApp.MondayAt(15));
                return true;
            }
            catch (ConflictException)
            {
                return false;
            }
        });

        var results = await Task.WhenAll(attempts);

        Assert.Single(results, r => r);
        var count = await _app.Db(db => db.Appointments.CountAsync(a => a.ProfessionalId == _app.ProA && a.StartAtUtc == TestApp.MondayAt(15)));
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task ConcurrentBookingsOfOverlappingSlots_NeverDoubleBook()
    {
        _app.AsClientA();
        var starts = new[] { TestApp.MondayAt(13), TestApp.MondayAt(13, 15), TestApp.MondayAt(13, 30), TestApp.MondayAt(13, 45) };
        var attempts = starts.Select(async s =>
        {
            try { await Book(_app.Svc60A, s); return true; }
            catch (ConflictException) { return false; }
        });

        Assert.Single(await Task.WhenAll(attempts), r => r);
    }

    [Fact]
    public async Task DatabaseUniqueIndex_RejectsTwoConfirmedAppointmentsStartingTogether()
    {
        await GivenExisting(TestApp.MondayAt(10), 60);
        await Assert.ThrowsAsync<DbUpdateException>(() => GivenExisting(TestApp.MondayAt(10), 30));
        await GivenExisting(TestApp.MondayAt(10), 60, AppointmentStatus.Cancelled); // cancelled rows are exempt
    }
}
