using FluentValidation;
using Naxos.Application.Common;
using Naxos.Application.Features.Availabilities;
using Naxos.Application.Features.Professionals;
using Naxos.Application.Features.Services;
using Naxos.Tests.Support;

namespace Naxos.Tests.Application;

/// <summary>Services, availability and professionals: role checks, ownership checks and validation.</summary>
public class CatalogTests : IAsyncLifetime
{
    private TestApp _app = null!;

    public async Task InitializeAsync() => _app = await TestApp.CreateAsync();

    public async Task DisposeAsync() => await _app.DisposeAsync();

    // ---- Professionals -----------------------------------------------------------------------------

    [Fact]
    public async Task Professionals_ListsOnlyProfessionals_OrderedByName()
    {
        _app.AsClientA();
        var list = await _app.Send(new ListProfessionalsQuery());
        Assert.Equal(["pro-a", "pro-b"], list.Select(p => p.FullName).ToArray());
    }

    [Fact]
    public async Task Professionals_RequireAuthentication()
    {
        _app.As(null, null);
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _app.Send(new ListProfessionalsQuery()));
    }

    // ---- Services ----------------------------------------------------------------------------------

    [Fact]
    public async Task Professional_CanCreateService_OwnedByThem()
    {
        _app.AsProA();
        var created = await _app.Send(new CreateServiceCommand("  Consult ", " desc ", 45, 55.5m));

        Assert.Equal("Consult", created.Name);
        Assert.Equal("desc", created.Description);
        Assert.Equal(_app.ProA, created.ProfessionalId);
        Assert.Equal("pro-a", created.ProfessionalName);
        Assert.True(created.IsActive);
        Assert.Equal(55.5m, created.Price);
    }

    [Fact]
    public async Task Client_CannotCreateService()
    {
        _app.AsClientA();
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Send(new CreateServiceCommand("X", "d", 30, 10)));
    }

    [Theory]
    [InlineData("", "d", 30, 10)]
    [InlineData("N", "d", 4, 10)]     // too short
    [InlineData("N", "d", 481, 10)]   // too long
    [InlineData("N", "d", 30, -1)]    // negative price
    public async Task CreateService_Validation(string name, string description, int minutes, decimal price)
    {
        _app.AsProA();
        await Assert.ThrowsAsync<ValidationException>(() => _app.Send(new CreateServiceCommand(name, description, minutes, price)));
    }

    [Fact]
    public async Task ProfessionalA_CannotEditProfessionalBsService()
    {
        _app.AsProA();
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _app.Send(new UpdateServiceCommand(_app.Svc60B, "Hacked", "d", 30, 1, true)));
    }

    [Fact]
    public async Task Client_CannotEditService()
    {
        _app.AsClientA();
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _app.Send(new UpdateServiceCommand(_app.Svc60A, "Hacked", "d", 30, 1, true)));
    }

    [Fact]
    public async Task Professional_CanUpdateOwnService_IncludingDeactivation()
    {
        _app.AsProA();
        var updated = await _app.Send(new UpdateServiceCommand(_app.Svc60A, "Renamed", "new", 75, 99m, false));

        Assert.Equal("Renamed", updated.Name);
        Assert.Equal(75, updated.DurationMinutes);
        Assert.False(updated.IsActive);

        _app.AsClientA();
        Assert.DoesNotContain(await _app.Send(new ListServicesQuery(null)), s => s.Id == _app.Svc60A);
    }

    [Fact]
    public async Task UpdateService_UnknownId_IsNotFound_AndInvalidInputIsRejected()
    {
        _app.AsProA();
        await Assert.ThrowsAsync<NotFoundException>(() => _app.Send(new UpdateServiceCommand(Guid.NewGuid(), "N", "d", 30, 1, true)));
        await Assert.ThrowsAsync<ValidationException>(() => _app.Send(new UpdateServiceCommand(Guid.Empty, "N", "d", 30, 1, true)));
        await Assert.ThrowsAsync<ValidationException>(() => _app.Send(new UpdateServiceCommand(_app.Svc60A, "", "d", 30, 1, true)));
    }

    [Fact]
    public async Task Catalog_ShowsActiveServicesOnly_AndCanFilterByProfessional()
    {
        _app.AsClientA();
        var all = await _app.Send(new ListServicesQuery(null));
        Assert.DoesNotContain(all, s => s.Id == _app.SvcInactiveA);
        Assert.Equal(4, all.Count);

        var onlyB = await _app.Send(new ListServicesQuery(_app.ProB));
        Assert.Single(onlyB);
        Assert.Equal(_app.ProB, onlyB[0].ProfessionalId);
    }

    [Fact]
    public async Task Mine_IncludesInactive_ForProfessionals_AndIsForbiddenForClients()
    {
        _app.AsProA();
        var mine = await _app.Send(new ListServicesQuery(null, Mine: true));
        Assert.Equal(4, mine.Count);
        Assert.Contains(mine, s => s.Id == _app.SvcInactiveA);
        Assert.All(mine, s => Assert.Equal(_app.ProA, s.ProfessionalId));

        _app.AsClientA();
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Send(new ListServicesQuery(null, Mine: true)));
    }

    [Fact]
    public async Task Catalog_RequiresAuthentication()
    {
        _app.As(null, null);
        await Assert.ThrowsAsync<UnauthorizedAppException>(() => _app.Send(new ListServicesQuery(null)));
    }

    // ---- Availability ------------------------------------------------------------------------------

    private static readonly TimeOnly Nine = new(9, 0);
    private static readonly TimeOnly Ten = new(10, 0);

    [Fact]
    public async Task Professional_CanCreateWeeklyAndSpecificDateWindows_AndAnyoneCanReadThem()
    {
        _app.AsProA();
        var weekly = await _app.Send(new CreateAvailabilityCommand(DayOfWeek.Friday, null, Nine, Ten));
        var oneOff = await _app.Send(new CreateAvailabilityCommand(null, new DateOnly(2030, 2, 1), Nine, Ten));

        _app.AsClientA();
        var list = await _app.Send(new ListAvailabilityQuery(_app.ProA));
        Assert.Contains(list, a => a.Id == weekly.Id && a.DayOfWeek == DayOfWeek.Friday && a.SpecificDate is null);
        Assert.Contains(list, a => a.Id == oneOff.Id && a.SpecificDate == new DateOnly(2030, 2, 1) && a.DayOfWeek is null);
        Assert.Equal(3, list.Count); // plus the seeded Monday window
        Assert.Single(await _app.Send(new ListAvailabilityQuery(_app.ProB)));
    }

    [Fact]
    public async Task Client_CannotCreateAvailability()
    {
        _app.AsClientA();
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _app.Send(new CreateAvailabilityCommand(DayOfWeek.Friday, null, Nine, Ten)));
    }

    [Fact]
    public async Task CreateAvailability_StartMustBeBeforeEnd()
    {
        _app.AsProA();
        await Assert.ThrowsAsync<ValidationException>(() => _app.Send(new CreateAvailabilityCommand(DayOfWeek.Friday, null, Ten, Nine)));
        await Assert.ThrowsAsync<ValidationException>(() => _app.Send(new CreateAvailabilityCommand(DayOfWeek.Friday, null, Nine, Nine)));
    }

    [Fact]
    public async Task CreateAvailability_RequiresExactlyOneOfDayOrDate()
    {
        _app.AsProA();
        await Assert.ThrowsAsync<ValidationException>(() => _app.Send(new CreateAvailabilityCommand(null, null, Nine, Ten)));
        await Assert.ThrowsAsync<ValidationException>(() =>
            _app.Send(new CreateAvailabilityCommand(DayOfWeek.Friday, new DateOnly(2030, 2, 1), Nine, Ten)));
        await Assert.ThrowsAsync<ValidationException>(() =>
            _app.Send(new CreateAvailabilityCommand((DayOfWeek)42, null, Nine, Ten)));
    }

    [Fact]
    public async Task Professional_CanDeleteOwnWindow()
    {
        _app.AsProA();
        var created = await _app.Send(new CreateAvailabilityCommand(DayOfWeek.Friday, null, Nine, Ten));
        await _app.Send(new DeleteAvailabilityCommand(created.Id));
        Assert.DoesNotContain(await _app.Send(new ListAvailabilityQuery(_app.ProA)), a => a.Id == created.Id);
    }

    [Fact]
    public async Task ProfessionalB_CannotDeleteProfessionalAsWindow()
    {
        _app.AsProA();
        var created = await _app.Send(new CreateAvailabilityCommand(DayOfWeek.Friday, null, Nine, Ten));

        _app.AsProB();
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Send(new DeleteAvailabilityCommand(created.Id)));
    }

    [Fact]
    public async Task DeleteAvailability_Unknown_IsNotFound_AndClientsAreForbidden()
    {
        _app.AsProA();
        await Assert.ThrowsAsync<NotFoundException>(() => _app.Send(new DeleteAvailabilityCommand(Guid.NewGuid())));
        _app.AsClientA();
        await Assert.ThrowsAsync<ForbiddenException>(() => _app.Send(new DeleteAvailabilityCommand(Guid.NewGuid())));
    }
}
