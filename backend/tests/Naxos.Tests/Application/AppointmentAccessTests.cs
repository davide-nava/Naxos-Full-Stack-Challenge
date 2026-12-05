using Naxos.Application.Common;
using Naxos.Application.Features.Appointments;
using Naxos.Domain.Enums;
using Naxos.Tests.Support;

namespace Naxos.Tests.Application;

/// <summary>Ownership rules for listing and cancelling appointments, plus slot discovery.</summary>
public class AppointmentAccessTests : IAsyncLifetime
{
    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private Task<Guid> Insert(Guid client, DateTime start, Guid? pro = null, Guid? svc = null,
        AppointmentStatus status = AppointmentStatus.Confirmed) =>
        _app.InsertAppointmentAsync(pro ?? _app.ProA, svc ?? _app.Svc60A, client, start, 60, status);

    [Fact]
    public async Task Client_ListsOnlyOwnAppointments_OrderedByStart()
    {
        await Insert(_app.ClientA, TestApp.MondayAt(14));
        await Insert(_app.ClientA, TestApp.MondayAt(10));
        await Insert(_app.ClientB, TestApp.MondayAt(12));

        _app.AsClientA();
        var list = await _app.Send(new ListMyAppointmentsQuery());

        Assert.Equal(2, list.Count);
        Assert.All(list, a => Assert.Equal(_app.ClientA, a.ClientId));
        Assert.True(list[0].StartAtUtc < list[1].StartAtUtc);
        Assert.Equal("Sixty", list[0].ServiceName);
    }

    [Fact]
    public async Task Professional_ListsOnlyTheirOwnAppointments()
    {
        await Insert(_app.ClientA, TestApp.MondayAt(10));
        await Insert(_app.ClientA, TestApp.MondayAt(10), _app.ProB, _app.Svc60B);

        _app.AsProA();
        var list = await _app.Send(new ListMyAppointmentsQuery());

        Assert.Single(list);
        Assert.Equal(_app.ProA, list[0].ProfessionalId);
        Assert.Equal("client-a", list[0].ClientName);
    }

    [Fact]
    public async Task ListMine_WithoutRole_IsRejected()
    {
        _app.As(Guid.NewGuid(), null);
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Send(new ListMyAppointmentsQuery()));
        _app.As(null, null);
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _app.Send(new ListMyAppointmentsQuery()));
    }

    [Fact]
    public async Task Client_CanCancelOwnAppointment_AndSlotBecomesFreeAgain()
    {
        var id = await Insert(_app.ClientA, TestApp.MondayAt(10));
        _app.AsClientA();

        var cancelled = await _app.Send(new CancelAppointmentCommand(id));
        Assert.Equal(AppointmentStatus.Cancelled, cancelled.Status);

        _app.AsClientB();
        Assert.NotNull(await _app.Send(new BookAppointmentCommand(_app.Svc60A, new DateTimeOffset(TestApp.MondayAt(10)), null)));
    }

    [Fact]
    public async Task Professional_CanCancelAppointmentBookedWithThem()
    {
        var id = await Insert(_app.ClientA, TestApp.MondayAt(10));
        _app.AsProA();
        Assert.Equal(AppointmentStatus.Cancelled, (await _app.Send(new CancelAppointmentCommand(id))).Status);
    }

    [Fact]
    public async Task ClientB_CannotCancelClientAsAppointment()
    {
        var id = await Insert(_app.ClientA, TestApp.MondayAt(10));
        _app.AsClientB();
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Send(new CancelAppointmentCommand(id)));
    }

    [Fact]
    public async Task ProfessionalB_CannotCancelProfessionalAsAppointment()
    {
        var id = await Insert(_app.ClientA, TestApp.MondayAt(10));
        _app.AsProB();
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Send(new CancelAppointmentCommand(id)));
    }

    [Fact]
    public async Task Cancel_UnknownAppointment_IsNotFound()
    {
        _app.AsClientA();
        await Assert.ThrowsAsync<NotFoundException>(() => _app.Send(new CancelAppointmentCommand(Guid.NewGuid())));
    }

    [Fact]
    public async Task Cancel_Twice_IsConflict()
    {
        var id = await Insert(_app.ClientA, TestApp.MondayAt(10));
        _app.AsClientA();
        await _app.Send(new CancelAppointmentCommand(id));
        await Assert.ThrowsAsync<ConflictException>(() => _app.Send(new CancelAppointmentCommand(id)));
    }

    [Fact]
    public async Task Cancel_AppointmentThatAlreadyStarted_IsBadRequest()
    {
        var id = await Insert(_app.ClientA, TestApp.Now.AddMinutes(-10));
        _app.AsClientA();
        await Assert.ThrowsAsync<BadRequestException>(() => _app.Send(new CancelAppointmentCommand(id)));
    }

    // ---- Slots -------------------------------------------------------------------------------------

    [Fact]
    public async Task Slots_ExcludeConfirmedAppointments_ButNotCancelledOnes()
    {
        await Insert(_app.ClientB, TestApp.MondayAt(10));
        await Insert(_app.ClientB, TestApp.MondayAt(13), status: AppointmentStatus.Cancelled);

        _app.AsClientA();
        var slots = (await _app.Send(new GetAvailableSlotsQuery(_app.Svc60A, DateOnly.FromDateTime(TestApp.Monday))))
            .Select(s => s.StartAtUtc).ToList();

        Assert.Contains(TestApp.MondayAt(9), slots);   // touches the 10:00 appointment: free
        Assert.DoesNotContain(TestApp.MondayAt(9, 30), slots);
        Assert.DoesNotContain(TestApp.MondayAt(10), slots);
        Assert.Contains(TestApp.MondayAt(11), slots);
        Assert.Contains(TestApp.MondayAt(13), slots);  // cancelled one does not block
        Assert.Contains(TestApp.MondayAt(16), slots);
        Assert.DoesNotContain(TestApp.MondayAt(16, 15), slots); // would end after 17:00
    }

    [Fact]
    public async Task Slots_ForUnknownOrInactiveService_AreNotFound()
    {
        _app.AsClientA();
        var day = DateOnly.FromDateTime(TestApp.Monday);
        await Assert.ThrowsAsync<NotFoundException>(() => _app.Send(new GetAvailableSlotsQuery(Guid.NewGuid(), day)));
        await Assert.ThrowsAsync<NotFoundException>(() => _app.Send(new GetAvailableSlotsQuery(_app.SvcInactiveA, day)));
    }

    [Fact]
    public async Task Slots_RequireAuthentication()
    {
        _app.As(null, null);
        await Assert.ThrowsAsync<UnauthorizedAppException>(() =>
            _app.Send(new GetAvailableSlotsQuery(_app.Svc60A, DateOnly.FromDateTime(TestApp.Monday))));
    }
}
