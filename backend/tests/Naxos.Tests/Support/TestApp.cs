using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Naxos.Application;
using Naxos.Application.Abstractions;
using Naxos.Domain.Entities;
using Naxos.Domain.Enums;
using Naxos.Infrastructure;
using Naxos.Infrastructure.Persistence;

namespace Naxos.Tests.Support;

/// <summary>Clock frozen at a known instant so tests are deterministic.</summary>
public sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
{
    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
}

/// <summary>Mutable "who is calling" used by handler tests.</summary>
public sealed class TestCurrentUser : ICurrentUser
{
    /// <inheritdoc />
    public Guid? UserId { get; set; }

    /// <inheritdoc />
    public UserRole? Role { get; set; }
}

/// <summary>
/// Application + Infrastructure wired against a real (temp-file) SQLite database created by the real migrations,
/// with a frozen clock and a settable current user. No mocks: handlers, EF queries and constraints are exercised together.
/// </summary>
public sealed class TestApp : IAsyncDisposable
{
    /// <summary>Frozen "now": Tuesday 2030-01-01 08:00 UTC.</summary>
    public static readonly DateTime Now = new(2030, 1, 1, 8, 0, 0, DateTimeKind.Utc);

    /// <summary>The first Monday after <see cref="Now"/> (midnight UTC).</summary>
    public static readonly DateTime Monday = new(2030, 1, 7, 0, 0, 0, DateTimeKind.Utc);

    private readonly ServiceProvider _root;
    private readonly string _dbFile;

    private TestApp(ServiceProvider root, string dbFile)
    {
        _root = root;
        _dbFile = dbFile;
    }

    /// <summary>The caller identity used by handlers.</summary>
    public TestCurrentUser Current => (TestCurrentUser)_root.GetRequiredService<ICurrentUser>();

    /// <summary>Professional A (Monday 09:00-17:00 UTC).</summary>
    public Guid ProA { get; private set; }

    /// <summary>Professional B (Monday 09:00-17:00 UTC).</summary>
    public Guid ProB { get; private set; }

    /// <summary>Client A.</summary>
    public Guid ClientA { get; private set; }

    /// <summary>Client B.</summary>
    public Guid ClientB { get; private set; }

    /// <summary>A 60 minute service of professional A.</summary>
    public Guid Svc60A { get; private set; }

    /// <summary>A 30 minute service of professional A.</summary>
    public Guid Svc30A { get; private set; }

    /// <summary>A 120 minute service of professional A.</summary>
    public Guid Svc120A { get; private set; }

    /// <summary>A 60 minute service of professional B.</summary>
    public Guid Svc60B { get; private set; }

    /// <summary>An inactive service of professional A.</summary>
    public Guid SvcInactiveA { get; private set; }

    /// <summary>Creates the app, applies migrations and seeds two professionals, two clients and their services.</summary>
    public static async Task<TestApp> CreateAsync()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"naxos-test-{Guid.NewGuid():N}.db");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = $"Data Source={dbFile}",
            ["Database:Provider"] = "Sqlite",
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddApplication();
        services.AddInfrastructure(config);
        services.AddSingleton<ICurrentUser, TestCurrentUser>();
        services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new FixedTimeProvider(Now)));

        var app = new TestApp(services.BuildServiceProvider(), dbFile);
        await app.SeedAsync();
        return app;
    }

    /// <summary>Impersonates a user for subsequent <see cref="Send{T}(IRequest{T})"/> calls.</summary>
    public void As(Guid? userId, UserRole? role)
    {
        Current.UserId = userId;
        Current.Role = role;
    }

    /// <summary>Impersonates professional A.</summary>
    public void AsProA() => As(ProA, UserRole.Professional);

    /// <summary>Impersonates professional B.</summary>
    public void AsProB() => As(ProB, UserRole.Professional);

    /// <summary>Impersonates client A.</summary>
    public void AsClientA() => As(ClientA, UserRole.Client);

    /// <summary>Impersonates client B.</summary>
    public void AsClientB() => As(ClientB, UserRole.Client);

    /// <summary>Sends a request through the full MediatR pipeline (validation included) in a fresh scope.</summary>
    public async Task<T> Send<T>(IRequest<T> request)
    {
        using var scope = _root.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
    }

    /// <summary>Sends a request that returns nothing.</summary>
    public async Task Send(IRequest request)
    {
        using var scope = _root.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISender>().Send(request);
    }

    /// <summary>Runs arbitrary code against the database.</summary>
    public async Task<T> Db<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = _root.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    /// <summary>Inserts a confirmed/cancelled appointment directly (bypassing the booking rules).</summary>
    public async Task<Guid> InsertAppointmentAsync(
        Guid professionalId, Guid serviceId, Guid clientId, DateTime start, int minutes,
        AppointmentStatus status = AppointmentStatus.Confirmed)
    {
        var id = Guid.NewGuid();
        await Db(async db =>
        {
            db.Appointments.Add(new Appointment
            {
                Id = id, ClientId = clientId, ProfessionalId = professionalId, ServiceId = serviceId,
                StartAtUtc = start, EndAtUtc = start.AddMinutes(minutes), Status = status, CreatedAt = Now,
            });
            await db.SaveChangesAsync();
            return 0;
        });
        return id;
    }

    /// <summary>Returns <see cref="Monday"/> at the given time.</summary>
    public static DateTime MondayAt(int hour, int minute = 0) => Monday.AddHours(hour).AddMinutes(minute);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _root.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            try
            {
                File.Delete(_dbFile + suffix);
            }
            catch (IOException)
            {
                // best effort cleanup of the temp database
            }
        }
    }

    private async Task SeedAsync()
    {
        User U(string name, UserRole role) => new()
        {
            Id = Guid.NewGuid(), UserName = $"{name}@test.local", Email = $"{name}@test.local", FullName = name,
            Role = role, CreatedAt = Now,
        };

        Service S(Guid pro, string name, int minutes, bool active = true) => new()
        {
            Id = Guid.NewGuid(), ProfessionalId = pro, Name = name, Description = name, DurationMinutes = minutes,
            Price = 10m, IsActive = active,
        };

        await Db(async db =>
        {
            await db.Database.MigrateAsync();
            var proA = U("pro-a", UserRole.Professional);
            var proB = U("pro-b", UserRole.Professional);
            var clientA = U("client-a", UserRole.Client);
            var clientB = U("client-b", UserRole.Client);
            db.Users.AddRange(proA, proB, clientA, clientB);

            var s60 = S(proA.Id, "Sixty", 60);
            var s30 = S(proA.Id, "Thirty", 30);
            var s120 = S(proA.Id, "Long", 120);
            var inactive = S(proA.Id, "Retired", 30, active: false);
            var s60b = S(proB.Id, "Sixty B", 60);
            db.Services.AddRange(s60, s30, s120, inactive, s60b);

            foreach (var pro in new[] { proA.Id, proB.Id })
            {
                db.Availabilities.Add(new Availability
                {
                    Id = Guid.NewGuid(), ProfessionalId = pro, DayOfWeek = DayOfWeek.Monday,
                    StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(17, 0),
                });
            }

            await db.SaveChangesAsync();
            ProA = proA.Id; ProB = proB.Id; ClientA = clientA.Id; ClientB = clientB.Id;
            Svc60A = s60.Id; Svc30A = s30.Id; Svc120A = s120.Id; SvcInactiveA = inactive.Id; Svc60B = s60b.Id;
            return 0;
        });
    }
}
