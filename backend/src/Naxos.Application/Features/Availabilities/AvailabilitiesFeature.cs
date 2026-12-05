using FluentValidation;
using MediatR;
using Naxos.Application.Abstractions;
using Naxos.Application.Common;
using Naxos.Domain.Entities;
using Naxos.Domain.Enums;

namespace Naxos.Application.Features.Availabilities;

/// <summary>Availability read model (times in UTC).</summary>
public sealed record AvailabilityDto(
    Guid Id, Guid ProfessionalId, DayOfWeek? DayOfWeek, DateOnly? SpecificDate, TimeOnly StartTime, TimeOnly EndTime);

/// <summary>Lists a professional's availability windows.</summary>
public sealed record ListAvailabilityQuery(Guid ProfessionalId) : IRequest<IReadOnlyList<AvailabilityDto>>;

/// <summary>Creates a window; exactly one of <c>DayOfWeek</c> / <c>SpecificDate</c> must be provided.</summary>
public sealed record CreateAvailabilityCommand(DayOfWeek? DayOfWeek, DateOnly? SpecificDate, TimeOnly StartTime, TimeOnly EndTime)
    : IRequest<AvailabilityDto>;

/// <summary>Deletes one of the caller's windows.</summary>
public sealed record DeleteAvailabilityCommand(Guid Id) : IRequest;

internal sealed class CreateAvailabilityValidator : AbstractValidator<CreateAvailabilityCommand>
{
    public CreateAvailabilityValidator()
    {
        RuleFor(x => x).Must(x => x.DayOfWeek.HasValue ^ x.SpecificDate.HasValue)
            .WithMessage("Provide either a day of week or a specific date, not both.");
        RuleFor(x => x.DayOfWeek!.Value).IsInEnum().When(x => x.DayOfWeek.HasValue);
        RuleFor(x => x.EndTime).GreaterThan(x => x.StartTime).WithMessage("End time must be after start time.");
    }
}

internal sealed class ListAvailabilityHandler(IAvailabilityRepository repo, ICurrentUser current)
    : IRequestHandler<ListAvailabilityQuery, IReadOnlyList<AvailabilityDto>>
{
    public async Task<IReadOnlyList<AvailabilityDto>> Handle(ListAvailabilityQuery request, CancellationToken ct)
    {
        current.RequireUserId();
        return (await repo.ListForProfessionalAsync(request.ProfessionalId, ct))
            .Select(a => new AvailabilityDto(a.Id, a.ProfessionalId, a.DayOfWeek, a.SpecificDate, a.StartTime, a.EndTime))
            .ToList();
    }
}

internal sealed class CreateAvailabilityHandler(IAvailabilityRepository repo, IUnitOfWork uow, ICurrentUser current)
    : IRequestHandler<CreateAvailabilityCommand, AvailabilityDto>
{
    public async Task<AvailabilityDto> Handle(CreateAvailabilityCommand request, CancellationToken ct)
    {
        var me = current.RequireRole(UserRole.Professional);
        var a = new Availability
        {
            Id = Guid.NewGuid(),
            ProfessionalId = me,
            DayOfWeek = request.DayOfWeek,
            SpecificDate = request.SpecificDate,
            StartTime = request.StartTime,
            EndTime = request.EndTime,
        };
        repo.Add(a);
        await uow.SaveChangesAsync(ct);
        return new AvailabilityDto(a.Id, a.ProfessionalId, a.DayOfWeek, a.SpecificDate, a.StartTime, a.EndTime);
    }
}

internal sealed class DeleteAvailabilityHandler(IAvailabilityRepository repo, IUnitOfWork uow, ICurrentUser current)
    : IRequestHandler<DeleteAvailabilityCommand>
{
    public async Task Handle(DeleteAvailabilityCommand request, CancellationToken ct)
    {
        var me = current.RequireRole(UserRole.Professional);
        var a = await repo.GetByIdAsync(request.Id, ct) ?? throw new NotFoundException("Availability window not found.");
        if (a.ProfessionalId != me)
        {
            throw new ForbiddenException("You can only modify your own availability.");
        }

        repo.Remove(a);
        await uow.SaveChangesAsync(ct);
    }
}
