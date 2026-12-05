using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Naxos.Application.Abstractions;
using Naxos.Domain.Entities;
using Naxos.Infrastructure.Identity;
using Naxos.Infrastructure.Persistence;

namespace Naxos.Infrastructure;

/// <summary>Infrastructure layer service registration.</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers EF Core (provider selected by <c>Database:Provider</c>: <c>Sqlite</c> (default) or <c>Postgres</c>),
    /// repositories, unit of work and ASP.NET Core Identity.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var provider = config["Database:Provider"] ?? "Sqlite";
        var connection = config.GetConnectionString("Default") ?? "Data Source=naxos.db";

        services.AddDbContext<AppDbContext>(options =>
        {
            if (provider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
            {
                options.UseNpgsql(connection);
            }
            else
            {
                options.UseSqlite(connection);
            }
        });
        services.AddSingleton(new DatabaseProviderInfo(provider));

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IServiceRepository, ServiceRepository>();
        services.AddScoped<IAvailabilityRepository, AvailabilityRepository>();
        services.AddScoped<IAppointmentRepository, AppointmentRepository>();

        services.AddHttpContextAccessor();
        services.AddIdentityCore<User>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 8;
                o.Password.RequireDigit = true;
                o.Password.RequireUppercase = true;
                o.Password.RequireLowercase = true;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>();
        services.AddScoped<IAuthService, AuthService>();
        return services;
    }
}

/// <summary>Name of the configured database provider.</summary>
public sealed record DatabaseProviderInfo(string Name)
{
    /// <summary>True when running on SQLite.</summary>
    public bool IsSqlite => !Name.Equals("Postgres", StringComparison.OrdinalIgnoreCase);
}
