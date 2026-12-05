using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Naxos.Domain.Entities;
using Naxos.Domain.Enums;

namespace Naxos.Infrastructure.Persistence;

/// <summary>EF Core context: Identity (users only, roles live on <see cref="User.Role"/>) plus domain tables.</summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityUserContext<User, Guid>(options)
{
    /// <summary>Services offered by professionals.</summary>
    public DbSet<Service> Services => Set<Service>();

    /// <summary>Availability windows.</summary>
    public DbSet<Availability> Availabilities => Set<Availability>();

    /// <summary>Appointments.</summary>
    public DbSet<Appointment> Appointments => Set<Appointment>();

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Every DateTime is UTC: normalise on write, flag as UTC on read (SQLite drops the Kind).
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<User>(e =>
        {
            e.ToTable("Users");
            e.Property(u => u.FullName).HasMaxLength(120).IsRequired();
            e.Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<Service>(e =>
        {
            e.ToTable("Services", t => t.HasCheckConstraint("CK_Services_Duration", "\"DurationMinutes\" > 0"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Description).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Price).HasPrecision(10, 2);
            e.HasOne(x => x.Professional).WithMany().HasForeignKey(x => x.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.ProfessionalId);
        });

        b.Entity<Availability>(e =>
        {
            e.ToTable("Availabilities", t =>
            {
                t.HasCheckConstraint("CK_Availabilities_StartBeforeEnd", "\"StartTime\" < \"EndTime\"");
                t.HasCheckConstraint(
                    "CK_Availabilities_DayXorDate",
                    "(\"DayOfWeek\" IS NULL AND \"SpecificDate\" IS NOT NULL) OR (\"DayOfWeek\" IS NOT NULL AND \"SpecificDate\" IS NULL)");
            });
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Professional).WithMany().HasForeignKey(x => x.ProfessionalId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ProfessionalId);
        });

        b.Entity<Appointment>(e =>
        {
            e.ToTable("Appointments", t => t.HasCheckConstraint("CK_Appointments_StartBeforeEnd", "\"StartAtUtc\" < \"EndAtUtc\""));
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasOne(x => x.Client).WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Professional).WithMany().HasForeignKey(x => x.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Service).WithMany().HasForeignKey(x => x.ServiceId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.ProfessionalId, x.StartAtUtc, x.EndAtUtc });
            e.HasIndex(x => x.ClientId);

            // Last line of defence against races: two CONFIRMED appointments can never start at the same instant.
            e.HasIndex(x => new { x.ProfessionalId, x.StartAtUtc })
                .IsUnique()
                .HasDatabaseName("UX_Appointments_Professional_Start_Confirmed")
                .HasFilter("\"Status\" = 'Confirmed'");
        });
    }
}

/// <summary>Stores <see cref="DateTime"/> as UTC and reads it back flagged as UTC.</summary>
public sealed class UtcDateTimeConverter : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>
{
    /// <summary>Creates the converter.</summary>
    public UtcDateTimeConverter()
        : base(v => v.ToUniversalTime(), v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }
}
