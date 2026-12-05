using System.Collections.Concurrent;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Naxos.Application.Abstractions;
using Naxos.Application.Common;
using Naxos.Domain.Entities;
using Naxos.Domain.Enums;

namespace Naxos.Infrastructure.Persistence;

/// <summary>EF Core unit of work.</summary>
internal sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            throw new ConflictException("The requested slot was just taken by another booking.");
        }
    }

    public async Task<T> ExecuteExclusiveAsync<T>(string lockKey, Func<CancellationToken, Task<T>> action, CancellationToken ct)
    {
        var gate = Locks.GetOrAdd(lockKey, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var result = await action(ct);
            await tx.CommitAsync(ct);
            return result;
        }
        finally
        {
            gate.Release();
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException?.Message is { } m
        && (m.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) || m.Contains("23505", StringComparison.Ordinal));
}

internal sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public async Task<IReadOnlyList<User>> ListProfessionalsAsync(CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.Role == UserRole.Professional).OrderBy(u => u.FullName).ToListAsync(ct);

    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct) => db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
}

internal sealed class ServiceRepository(AppDbContext db) : IServiceRepository
{
    public Task<Service?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Services.Include(s => s.Professional).FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<IReadOnlyList<Service>> ListAsync(Guid? professionalId, bool includeInactive, CancellationToken ct)
    {
        var query = db.Services.Include(s => s.Professional).AsQueryable();
        if (professionalId is { } id)
        {
            query = query.Where(s => s.ProfessionalId == id);
        }

        if (!includeInactive)
        {
            query = query.Where(s => s.IsActive);
        }

        return (await query.ToListAsync(ct)).OrderBy(s => s.Name).ToList(); // decimal/ordering done client-side for SQLite
    }

    public void Add(Service service) => db.Services.Add(service);
}

internal sealed class AvailabilityRepository(AppDbContext db) : IAvailabilityRepository
{
    public Task<Availability?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Availabilities.FirstOrDefaultAsync(a => a.Id == id, ct);

    public async Task<IReadOnlyList<Availability>> ListForProfessionalAsync(Guid professionalId, CancellationToken ct) =>
        await db.Availabilities.AsNoTracking().Where(a => a.ProfessionalId == professionalId).ToListAsync(ct);

    public void Add(Availability availability) => db.Availabilities.Add(availability);

    public void Remove(Availability availability) => db.Availabilities.Remove(availability);
}

internal sealed class AppointmentRepository(AppDbContext db) : IAppointmentRepository
{
    public Task<Appointment?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Appointments.Include(a => a.Client).Include(a => a.Professional).Include(a => a.Service)
            .FirstOrDefaultAsync(a => a.Id == id, ct);

    public async Task<IReadOnlyList<Appointment>> ListForUserAsync(Guid userId, UserRole role, CancellationToken ct)
    {
        var query = db.Appointments.AsNoTracking()
            .Include(a => a.Client).Include(a => a.Professional).Include(a => a.Service)
            .Where(a => role == UserRole.Client ? a.ClientId == userId : a.ProfessionalId == userId);
        return await query.OrderBy(a => a.StartAtUtc).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Appointment>> ListConfirmedAsync(Guid professionalId, DateTime fromUtc, DateTime toUtc, CancellationToken ct) =>
        await db.Appointments.AsNoTracking()
            .Where(a => a.ProfessionalId == professionalId && a.Status == AppointmentStatus.Confirmed
                        && a.StartAtUtc < toUtc && a.EndAtUtc > fromUtc)
            .ToListAsync(ct);

    public Task<bool> HasOverlapAsync(Guid professionalId, DateTime startUtc, DateTime endUtc, CancellationToken ct) =>
        db.Appointments.AnyAsync(
            a => a.ProfessionalId == professionalId
                 && a.Status == AppointmentStatus.Confirmed
                 && a.StartAtUtc < endUtc
                 && a.EndAtUtc > startUtc,
            ct);

    public void Add(Appointment appointment) => db.Appointments.Add(appointment);
}
