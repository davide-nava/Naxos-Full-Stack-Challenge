using Naxos.Domain.Entities;
using Naxos.Domain.Enums;

namespace Naxos.Application.Abstractions;

/// <summary>Identity of the caller of the current request.</summary>
public interface ICurrentUser
{
    /// <summary>Authenticated user id, or null for anonymous callers.</summary>
    Guid? UserId { get; }

    /// <summary>Role of the authenticated user.</summary>
    UserRole? Role { get; }
}

/// <summary>Persistence boundary / transaction scope shared by all repositories.</summary>
public interface IUnitOfWork
{
    /// <summary>Persists pending changes. Unique-index violations surface as <c>ConflictException</c>.</summary>
    Task SaveChangesAsync(CancellationToken ct);

    /// <summary>
    /// Runs <paramref name="action"/> inside a serializable transaction while holding an in-process
    /// exclusive lock for <paramref name="lockKey"/> (used to serialise bookings per professional).
    /// </summary>
    Task<T> ExecuteExclusiveAsync<T>(string lockKey, Func<CancellationToken, Task<T>> action, CancellationToken ct);
}

/// <summary>Read access to users.</summary>
public interface IUserRepository
{
    /// <summary>Lists all professionals ordered by name.</summary>
    Task<IReadOnlyList<User>> ListProfessionalsAsync(CancellationToken ct);

    /// <summary>Gets a user by id or null.</summary>
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct);
}

/// <summary>Service persistence.</summary>
public interface IServiceRepository
{
    /// <summary>Gets a service (with its professional) or null.</summary>
    Task<Service?> GetByIdAsync(Guid id, CancellationToken ct);

    /// <summary>Lists services, optionally filtered by professional and activity.</summary>
    Task<IReadOnlyList<Service>> ListAsync(Guid? professionalId, bool includeInactive, CancellationToken ct);

    /// <summary>Adds a service.</summary>
    void Add(Service service);
}

/// <summary>Availability persistence.</summary>
public interface IAvailabilityRepository
{
    /// <summary>Gets a window or null.</summary>
    Task<Availability?> GetByIdAsync(Guid id, CancellationToken ct);

    /// <summary>Lists all windows of a professional.</summary>
    Task<IReadOnlyList<Availability>> ListForProfessionalAsync(Guid professionalId, CancellationToken ct);

    /// <summary>Adds a window.</summary>
    void Add(Availability availability);

    /// <summary>Removes a window.</summary>
    void Remove(Availability availability);
}

/// <summary>Appointment persistence.</summary>
public interface IAppointmentRepository
{
    /// <summary>Gets an appointment with navigations or null.</summary>
    Task<Appointment?> GetByIdAsync(Guid id, CancellationToken ct);

    /// <summary>Lists a user's appointments (as client or as professional).</summary>
    Task<IReadOnlyList<Appointment>> ListForUserAsync(Guid userId, UserRole role, CancellationToken ct);

    /// <summary>Lists CONFIRMED appointments of a professional intersecting <c>[fromUtc, toUtc)</c>.</summary>
    Task<IReadOnlyList<Appointment>> ListConfirmedAsync(Guid professionalId, DateTime fromUtc, DateTime toUtc, CancellationToken ct);

    /// <summary>
    /// True if a CONFIRMED appointment of the professional satisfies
    /// <c>existing.Start &lt; endUtc AND existing.End &gt; startUtc</c>.
    /// </summary>
    Task<bool> HasOverlapAsync(Guid professionalId, DateTime startUtc, DateTime endUtc, CancellationToken ct);

    /// <summary>Adds an appointment.</summary>
    void Add(Appointment appointment);
}

/// <summary>Result of an authentication operation.</summary>
public sealed record AuthResult(Guid UserId, string Email, string FullName, UserRole Role);

/// <summary>Authentication facade (ASP.NET Core Identity, cookie scheme) kept out of the Application layer.</summary>
public interface IAuthService
{
    /// <summary>Creates an account and signs it in.</summary>
    Task<AuthResult> RegisterAsync(string email, string password, string fullName, UserRole role, CancellationToken ct);

    /// <summary>Validates credentials and signs the user in (issues the cookie).</summary>
    Task<AuthResult> LoginAsync(string email, string password, CancellationToken ct);

    /// <summary>Signs the user out.</summary>
    Task LogoutAsync();
}
