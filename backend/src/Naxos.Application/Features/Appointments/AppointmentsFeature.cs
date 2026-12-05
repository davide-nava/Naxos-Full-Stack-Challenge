using FluentValidation;
using MediatR;
using Naxos.Application.Abstractions;
using Naxos.Application.Common;
using Naxos.Domain.Entities;
using Naxos.Domain.Enums;

namespace Naxos.Application.Features.Appointments;

/// <summary>Appointment read model.</summary>
public sealed record AppointmentDto(
    Guid Id, Guid ClientId, string ClientName, Guid ProfessionalId, string ProfessionalName,
    Guid ServiceId, string ServiceName, decimal Price, DateTime StartAtUtc, DateTime EndAtUtc,
    AppointmentStatus Status, string? Notes, DateTime CreatedAt);

/// <summary>Maps entities to DTOs.</summary>
public static class AppointmentMapping
{
    /// <summary>Maps an appointment (navigations should be loaded).</summary>
    public static AppointmentDto ToDto(this Appointment a) =>
        new(a.Id, a.ClientId, a.Client?.FullName ?? string.Empty, a.ProfessionalId, a.Professional?.FullName ?? string.Empty,
            a.ServiceId, a.Service?.Name ?? string.Empty, a.Service?.Price ?? 0, a.StartAtUtc, a.EndAtUtc,
            a.Status, a.Notes, a.CreatedAt);
}

/// <summary>Free slots of a service on a UTC date.</summary>
public sealed record GetAvailableSlotsQuery(Guid ServiceId, DateOnly Date) : IRequest<IReadOnlyList<SlotDto>>;

/// <summary>Books a service for the calling client.</summary>
public sealed record BookAppointmentCommand(Guid ServiceId, DateTimeOffset StartAt, string? Notes) : IRequest<AppointmentDto>;

/// <summary>Cancels an appointment (client or professional participant).</summary>
public sealed record CancelAppointmentCommand(Guid Id) : IRequest<AppointmentDto>;

/// <summary>Lists the caller's appointments (as client or professional depending on role).</summary>
public sealed record ListMyAppointmentsQuery : IRequest<IReadOnlyList<AppointmentDto>>;

internal sealed class BookAppointmentValidator : AbstractValidator<BookAppointmentCommand>
{
    public BookAppointmentValidator()
    {
        RuleFor(x => x.ServiceId).NotEmpty();
        RuleFor(x => x.StartAt).NotEqual(default(DateTimeOffset));
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

internal sealed class GetAvailableSlotsHandler(
    IServiceRepository services, IAvailabilityRepository availability, IAppointmentRepository appointments,
    ICurrentUser current, TimeProvider clock)
    : IRequestHandler<GetAvailableSlotsQuery, IReadOnlyList<SlotDto>>
{
    public async Task<IReadOnlyList<SlotDto>> Handle(GetAvailableSlotsQuery request, CancellationToken ct)
    {
        current.RequireUserId();
        var service = await services.GetByIdAsync(request.ServiceId, ct);
        if (service is not { IsActive: true })
        {
            throw new NotFoundException("Service not found.");
        }

        var from = request.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var windows = await availability.ListForProfessionalAsync(service.ProfessionalId, ct);
        var confirmed = await appointments.ListConfirmedAsync(service.ProfessionalId, from, from.AddDays(1), ct);
        return SlotCalculator.Compute(
            request.Date, windows, confirmed.Select(a => (a.StartAtUtc, a.EndAtUtc)),
            service.DurationMinutes, clock.GetUtcNow().UtcDateTime);
    }
}

internal sealed class BookAppointmentHandler(
    IServiceRepository services, IAvailabilityRepository availability, IAppointmentRepository appointments,
    IUserRepository users, IUnitOfWork uow, ICurrentUser current, TimeProvider clock)
    : IRequestHandler<BookAppointmentCommand, AppointmentDto>
{
    public async Task<AppointmentDto> Handle(BookAppointmentCommand request, CancellationToken ct)
    {
        var clientId = current.RequireRole(UserRole.Client);
        var service = await services.GetByIdAsync(request.ServiceId, ct);
        if (service is not { IsActive: true })
        {
            throw new NotFoundException("Service not found or no longer bookable.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var start = request.StartAt.UtcDateTime;
        if (start <= now)
        {
            throw new BadRequestException("Appointments cannot be booked in the past.");
        }

        var end = start.AddMinutes(service.DurationMinutes);

        // Serialise per professional: the overlap check and the insert must be atomic.
        return await uow.ExecuteExclusiveAsync($"professional:{service.ProfessionalId}", async token =>
        {
            var windows = await availability.ListForProfessionalAsync(service.ProfessionalId, token);
            if (!windows.Any(w => w.Covers(start, end)))
            {
                throw new BusinessRuleException("The requested time is outside the professional's availability.");
            }

            if (await appointments.HasOverlapAsync(service.ProfessionalId, start, end, token))
            {
                throw new ConflictException("The professional already has a confirmed appointment overlapping this time.");
            }

            var appointment = new Appointment
            {
                Id = Guid.NewGuid(),
                ClientId = clientId,
                ProfessionalId = service.ProfessionalId,
                ServiceId = service.Id,
                StartAtUtc = start,
                EndAtUtc = end,
                Status = AppointmentStatus.Confirmed,
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                CreatedAt = now,
                Service = service,
                Client = await users.GetByIdAsync(clientId, token),
                Professional = service.Professional ?? await users.GetByIdAsync(service.ProfessionalId, token),
            };
            appointments.Add(appointment);
            await uow.SaveChangesAsync(token);
            return appointment.ToDto();
        }, ct);
    }
}

internal sealed class CancelAppointmentHandler(
    IAppointmentRepository appointments, IUnitOfWork uow, ICurrentUser current, TimeProvider clock)
    : IRequestHandler<CancelAppointmentCommand, AppointmentDto>
{
    public async Task<AppointmentDto> Handle(CancelAppointmentCommand request, CancellationToken ct)
    {
        var me = current.RequireUserId();
        var appointment = await appointments.GetByIdAsync(request.Id, ct) ?? throw new NotFoundException("Appointment not found.");
        if (appointment.ClientId != me && appointment.ProfessionalId != me)
        {
            throw new ForbiddenException("You can only cancel your own appointments.");
        }

        if (appointment.Status == AppointmentStatus.Cancelled)
        {
            throw new ConflictException("The appointment is already cancelled.");
        }

        if (appointment.StartAtUtc <= clock.GetUtcNow().UtcDateTime)
        {
            throw new BadRequestException("Appointments that already started cannot be cancelled.");
        }

        appointment.Status = AppointmentStatus.Cancelled;
        await uow.SaveChangesAsync(ct);
        return appointment.ToDto();
    }
}

internal sealed class ListMyAppointmentsHandler(IAppointmentRepository appointments, ICurrentUser current)
    : IRequestHandler<ListMyAppointmentsQuery, IReadOnlyList<AppointmentDto>>
{
    public async Task<IReadOnlyList<AppointmentDto>> Handle(ListMyAppointmentsQuery request, CancellationToken ct)
    {
        var me = current.RequireUserId();
        var role = current.Role ?? throw new ForbiddenException("Unknown role.");
        return (await appointments.ListForUserAsync(me, role, ct)).Select(a => a.ToDto()).ToList();
    }
}
