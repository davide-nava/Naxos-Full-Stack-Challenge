using FluentValidation;
using MediatR;
using Naxos.Application.Abstractions;
using Naxos.Application.Common;
using Naxos.Domain.Entities;
using Naxos.Domain.Enums;

namespace Naxos.Application.Features.Services;

/// <summary>Service read model.</summary>
public sealed record ServiceDto(
    Guid Id, Guid ProfessionalId, string ProfessionalName, string Name, string Description,
    int DurationMinutes, decimal Price, bool IsActive);

/// <summary>Maps entities to DTOs.</summary>
public static class ServiceMapping
{
    /// <summary>Maps a service (professional navigation should be loaded).</summary>
    public static ServiceDto ToDto(this Service s) =>
        new(s.Id, s.ProfessionalId, s.Professional?.FullName ?? string.Empty, s.Name, s.Description,
            s.DurationMinutes, s.Price, s.IsActive);
}

/// <summary>Lists active services (optionally of one professional), or the caller's own services when <c>Mine</c>.</summary>
public sealed record ListServicesQuery(Guid? ProfessionalId, bool Mine = false) : IRequest<IReadOnlyList<ServiceDto>>;

/// <summary>Creates a service owned by the calling professional.</summary>
public sealed record CreateServiceCommand(string Name, string Description, int DurationMinutes, decimal Price)
    : IRequest<ServiceDto>;

/// <summary>Updates a service owned by the calling professional.</summary>
public sealed record UpdateServiceCommand(
    Guid Id, string Name, string Description, int DurationMinutes, decimal Price, bool IsActive) : IRequest<ServiceDto>;

internal sealed class CreateServiceValidator : AbstractValidator<CreateServiceCommand>
{
    public CreateServiceValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Description).NotNull().MaximumLength(1000);
        RuleFor(x => x.DurationMinutes).InclusiveBetween(5, 480);
        RuleFor(x => x.Price).InclusiveBetween(0, 100_000);
    }
}

internal sealed class UpdateServiceValidator : AbstractValidator<UpdateServiceCommand>
{
    public UpdateServiceValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Description).NotNull().MaximumLength(1000);
        RuleFor(x => x.DurationMinutes).InclusiveBetween(5, 480);
        RuleFor(x => x.Price).InclusiveBetween(0, 100_000);
    }
}

internal sealed class ListServicesHandler(IServiceRepository services, ICurrentUser current)
    : IRequestHandler<ListServicesQuery, IReadOnlyList<ServiceDto>>
{
    public async Task<IReadOnlyList<ServiceDto>> Handle(ListServicesQuery request, CancellationToken ct)
    {
        current.RequireUserId();
        if (request.Mine)
        {
            var me = current.RequireRole(UserRole.Professional);
            return (await services.ListAsync(me, includeInactive: true, ct)).Select(s => s.ToDto()).ToList();
        }

        return (await services.ListAsync(request.ProfessionalId, includeInactive: false, ct)).Select(s => s.ToDto()).ToList();
    }
}

internal sealed class CreateServiceHandler(IServiceRepository services, IUnitOfWork uow, ICurrentUser current, IUserRepository users)
    : IRequestHandler<CreateServiceCommand, ServiceDto>
{
    public async Task<ServiceDto> Handle(CreateServiceCommand request, CancellationToken ct)
    {
        var me = current.RequireRole(UserRole.Professional);
        var service = new Service
        {
            Id = Guid.NewGuid(),
            ProfessionalId = me,
            Name = request.Name.Trim(),
            Description = request.Description.Trim(),
            DurationMinutes = request.DurationMinutes,
            Price = request.Price,
            IsActive = true,
            Professional = await users.GetByIdAsync(me, ct),
        };
        services.Add(service);
        await uow.SaveChangesAsync(ct);
        return service.ToDto();
    }
}

internal sealed class UpdateServiceHandler(IServiceRepository services, IUnitOfWork uow, ICurrentUser current)
    : IRequestHandler<UpdateServiceCommand, ServiceDto>
{
    public async Task<ServiceDto> Handle(UpdateServiceCommand request, CancellationToken ct)
    {
        var me = current.RequireRole(UserRole.Professional);
        var service = await services.GetByIdAsync(request.Id, ct) ?? throw new NotFoundException("Service not found.");
        if (service.ProfessionalId != me)
        {
            throw new ForbiddenException("You can only modify your own services.");
        }

        service.Name = request.Name.Trim();
        service.Description = request.Description.Trim();
        service.DurationMinutes = request.DurationMinutes;
        service.Price = request.Price;
        service.IsActive = request.IsActive;
        await uow.SaveChangesAsync(ct);
        return service.ToDto();
    }
}
