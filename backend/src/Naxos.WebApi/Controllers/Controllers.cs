using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Naxos.Application.Features.Appointments;
using Naxos.Application.Features.Auth;
using Naxos.Application.Features.Availabilities;
using Naxos.Application.Features.Professionals;
using Naxos.Application.Features.Services;

namespace Naxos.WebApi.Controllers;

/// <summary>Base class: versioned, authenticated, JSON-only API controller.</summary>
[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}")]
[Authorize]
[Produces("application/json", "application/problem+json")]
public abstract class ApiControllerBase(ISender sender) : ControllerBase
{
    /// <summary>MediatR sender.</summary>
    protected ISender Sender { get; } = sender;
}

/// <summary>Registration, login, logout and current user.</summary>
[Route("api/v{version:apiVersion}/auth")]
public sealed class AuthController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>Creates an account and signs in.</summary>
    [HttpPost("register"), Consumes("application/json"), AllowAnonymous, EnableRateLimiting("auth")]
    [ProducesResponseType<UserDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(RegisterCommand command, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await Sender.Send(command, ct));

    /// <summary>Signs in; the response sets an HttpOnly auth cookie.</summary>
    [HttpPost("login"), Consumes("application/json"), AllowAnonymous, EnableRateLimiting("auth")]
    public async Task<UserDto> Login(LoginCommand command, CancellationToken ct) => await Sender.Send(command, ct);

    /// <summary>Signs out.</summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await Sender.Send(new LogoutCommand(), ct);
        return NoContent();
    }

    /// <summary>Returns the authenticated user (401 when not signed in).</summary>
    [HttpGet("me")]
    public async Task<UserDto> Me(CancellationToken ct) => await Sender.Send(new GetCurrentUserQuery(), ct);
}

/// <summary>Professionals and their availability.</summary>
[Route("api/v{version:apiVersion}")]
public sealed class ProfessionalsController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>Lists professionals.</summary>
    [HttpGet("professionals")]
    public async Task<IReadOnlyList<ProfessionalDto>> List(CancellationToken ct) => await Sender.Send(new ListProfessionalsQuery(), ct);

    /// <summary>Lists a professional's availability windows (UTC).</summary>
    [HttpGet("professionals/{professionalId:guid}/availability")]
    public async Task<IReadOnlyList<AvailabilityDto>> Availability(Guid professionalId, CancellationToken ct) =>
        await Sender.Send(new ListAvailabilityQuery(professionalId), ct);

    /// <summary>Creates an availability window for the calling professional.</summary>
    [HttpPost("availability"), Consumes("application/json")]
    [ProducesResponseType<AvailabilityDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateAvailability(CreateAvailabilityCommand command, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await Sender.Send(command, ct));

    /// <summary>Deletes one of the calling professional's availability windows.</summary>
    [HttpDelete("availability/{id:guid}")]
    public async Task<IActionResult> DeleteAvailability(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteAvailabilityCommand(id), ct);
        return NoContent();
    }
}

/// <summary>Service catalog.</summary>
[Route("api/v{version:apiVersion}/services")]
public sealed class ServicesController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>Lists active services, optionally of one professional; <c>mine=true</c> lists the caller's own (incl. inactive).</summary>
    [HttpGet]
    public async Task<IReadOnlyList<ServiceDto>> List([FromQuery] Guid? professionalId, [FromQuery] bool mine, CancellationToken ct) =>
        await Sender.Send(new ListServicesQuery(professionalId, mine), ct);

    /// <summary>Creates a service (professionals only).</summary>
    [HttpPost, Consumes("application/json")]
    [ProducesResponseType<ServiceDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateServiceCommand command, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await Sender.Send(command, ct));

    /// <summary>Updates one of the caller's services.</summary>
    [HttpPut("{id:guid}"), Consumes("application/json")]
    public async Task<ServiceDto> Update(Guid id, UpdateServiceBody body, CancellationToken ct) =>
        await Sender.Send(new UpdateServiceCommand(id, body.Name, body.Description, body.DurationMinutes, body.Price, body.IsActive), ct);

    /// <summary>Free slots (UTC grid) of a service on a UTC date.</summary>
    [HttpGet("{id:guid}/slots")]
    public async Task<IReadOnlyList<SlotDto>> Slots(Guid id, [FromQuery] DateOnly date, CancellationToken ct) =>
        await Sender.Send(new GetAvailableSlotsQuery(id, date), ct);
}

/// <summary>Request body for updating a service.</summary>
public sealed record UpdateServiceBody(string Name, string Description, int DurationMinutes, decimal Price, bool IsActive);

/// <summary>Appointments.</summary>
[Route("api/v{version:apiVersion}/appointments")]
public sealed class AppointmentsController(ISender sender) : ApiControllerBase(sender)
{
    /// <summary>Lists the caller's appointments (as client or as professional).</summary>
    [HttpGet("mine")]
    public async Task<IReadOnlyList<AppointmentDto>> Mine(CancellationToken ct) => await Sender.Send(new ListMyAppointmentsQuery(), ct);

    /// <summary>Books an appointment. 409 on overlap, 400 in the past, 422 outside availability.</summary>
    [HttpPost, Consumes("application/json")]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Book(BookAppointmentCommand command, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await Sender.Send(command, ct));

    /// <summary>Cancels an appointment the caller participates in.</summary>
    [HttpPost("{id:guid}/cancel")]
    public async Task<AppointmentDto> Cancel(Guid id, CancellationToken ct) => await Sender.Send(new CancelAppointmentCommand(id), ct);
}
