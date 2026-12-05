using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Naxos.Application.Common;

namespace Naxos.Application;

/// <summary>Application layer service registration.</summary>
public static class DependencyInjection
{
    /// <summary>Registers MediatR handlers, validators and pipeline behaviours.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(assembly));
        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
