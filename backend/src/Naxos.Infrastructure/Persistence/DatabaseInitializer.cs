using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Naxos.Domain.Entities;
using Naxos.Domain.Enums;

namespace Naxos.Infrastructure.Persistence;

/// <summary>Applies the schema and seeds realistic demo data when the database is empty.</summary>
public static class DatabaseInitializer
{
    /// <summary>Password shared by every demo account (documented in the README).</summary>
    public const string DemoPassword = "Demo#1234";

    /// <summary>Migrates (SQLite) or creates (other providers) the schema, then seeds if there are no users.</summary>
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var info = sp.GetRequiredService<DatabaseProviderInfo>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DatabaseInitializer));

        // Migrations are generated for SQLite (the zero-config default); other providers use EnsureCreated.
        if (info.IsSqlite)
        {
            await db.Database.MigrateAsync(ct);
        }
        else
        {
            await db.Database.EnsureCreatedAsync(ct);
        }

        if (await db.Users.AnyAsync(ct))
        {
            return;
        }

        logger.LogInformation("Seeding demo data");
        var clock = sp.GetRequiredService<TimeProvider>();
        await SeedAsync(db, sp.GetRequiredService<UserManager<User>>(), clock.GetUtcNow().UtcDateTime);
    }

    private static async Task SeedAsync(AppDbContext db, UserManager<User> users, DateTime now)
    {
        var alice = await CreateUserAsync(users, "alice.pro@naxos.test", "Alice Moreau", UserRole.Professional, now);
        var marco = await CreateUserAsync(users, "marco.pro@naxos.test", "Marco Bianchi", UserRole.Professional, now);
        var chiara = await CreateUserAsync(users, "chiara.client@naxos.test", "Chiara Rossi", UserRole.Client, now);
        var john = await CreateUserAsync(users, "john.client@naxos.test", "John Smith", UserRole.Client, now);

        Service S(User p, string name, string desc, int minutes, decimal price) => new()
        {
            Id = Guid.NewGuid(), ProfessionalId = p.Id, Name = name, Description = desc, DurationMinutes = minutes, Price = price,
        };

        var assessment = S(alice, "Initial Assessment", "Full physiotherapy assessment and treatment plan.", 60, 80m);
        var followUp = S(alice, "Follow-up Session", "Short follow-up treatment session.", 30, 45m);
        var massage = S(alice, "Sports Massage", "Deep tissue massage for athletes.", 45, 60m);
        var posture = S(alice, "Posture Workshop", "One-to-one ergonomic and posture coaching.", 90, 110m);
        var firstConsult = S(marco, "First Consultation", "Nutrition history, goals and first plan.", 60, 90m);
        var nutriFollow = S(marco, "Follow-up Consultation", "Progress review and plan adjustments.", 30, 50m);
        var planReview = S(marco, "Meal Plan Review", "Quick review of your current meal plan.", 20, 30m);
        var bodyComp = S(marco, "Body Composition Analysis", "Bioimpedance measurement and report.", 45, 55m);
        db.Services.AddRange(assessment, followUp, massage, posture, firstConsult, nutriFollow, planReview, bodyComp);

        // Weekly UTC schedules.
        foreach (var d in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
        {
            db.Availabilities.Add(new Availability { Id = Guid.NewGuid(), ProfessionalId = alice.Id, DayOfWeek = d, StartTime = new(9, 0), EndTime = new(13, 0) });
            db.Availabilities.Add(new Availability { Id = Guid.NewGuid(), ProfessionalId = alice.Id, DayOfWeek = d, StartTime = new(14, 0), EndTime = new(18, 0) });
        }

        foreach (var d in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday })
        {
            db.Availabilities.Add(new Availability { Id = Guid.NewGuid(), ProfessionalId = marco.Id, DayOfWeek = d, StartTime = new(10, 0), EndTime = new(18, 0) });
        }

        // Sample appointments on upcoming days. Alice's two Tuesday bookings touch at 11:00 (allowed).
        var tuesday = NextWeekday(now, DayOfWeek.Tuesday);
        var wednesday = NextWeekday(now, DayOfWeek.Wednesday);

        Appointment A(User client, User pro, Service svc, DateTime day, int hour, int minute, AppointmentStatus status = AppointmentStatus.Confirmed) => new()
        {
            Id = Guid.NewGuid(), ClientId = client.Id, ProfessionalId = pro.Id, ServiceId = svc.Id,
            StartAtUtc = day.AddHours(hour).AddMinutes(minute),
            EndAtUtc = day.AddHours(hour).AddMinutes(minute + svc.DurationMinutes),
            Status = status, CreatedAt = now,
        };

        db.Appointments.AddRange(
            A(chiara, alice, assessment, tuesday, 10, 0),
            A(john, alice, followUp, tuesday, 11, 0),
            A(chiara, marco, firstConsult, tuesday, 14, 0),
            A(john, alice, massage, wednesday, 15, 0),
            A(chiara, alice, followUp, wednesday, 9, 0, AppointmentStatus.Cancelled));

        await db.SaveChangesAsync();
    }

    private static async Task<User> CreateUserAsync(UserManager<User> users, string email, string name, UserRole role, DateTime now)
    {
        var user = new User { Id = Guid.NewGuid(), UserName = email, Email = email, EmailConfirmed = true, FullName = name, Role = role, CreatedAt = now };
        var result = await users.CreateAsync(user, DemoPassword);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Seeding failed: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        return user;
    }

    /// <summary>First date of <paramref name="day"/> that is at least two days after <paramref name="now"/> (UTC midnight).</summary>
    private static DateTime NextWeekday(DateTime now, DayOfWeek day)
    {
        var date = now.Date.AddDays(2);
        while (date.DayOfWeek != day)
        {
            date = date.AddDays(1);
        }

        return DateTime.SpecifyKind(date, DateTimeKind.Utc);
    }
}
