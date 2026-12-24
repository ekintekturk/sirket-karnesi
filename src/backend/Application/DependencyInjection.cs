using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.Identity;
using SirketKarnesi.Application.Pipeline;
using SirketKarnesi.Application.Scorecard;
using SirketKarnesi.Application.SystemStatus;
using SirketKarnesi.Application.Tenancy;

namespace SirketKarnesi.Application;

public static class DependencyInjection
{
    /// <summary>Order is the contract: validation, authorization, tenant, telemetry.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IDispatcher, Dispatcher>();
        services.TryAddScoped<ICallerTenant, NoCallerTenant>();
        services.TryAddScoped<ICallerIdentity, NoCallerTenant>();
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(TenantBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(TelemetryBehavior<,>));
        services.AddScoped<IRequestHandler<GetSystemStatusQuery, SystemStatusResult>, GetSystemStatusHandler>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IRequestHandler<SignInCommand, SignInOutcome>, SignInHandler>();
        services.AddScoped<IValidator<SignInCommand>, SignInValidator>();
        services.AddScoped<IRequestHandler<RenewSessionCommand, RenewOutcome>, RenewSessionHandler>();
        services.AddScoped<IRequestHandler<SignOutCommand, bool>, SignOutHandler>();
        services.AddScoped<IRequestHandler<GetCurrentSessionQuery, CurrentSession>, GetCurrentSessionHandler>();
        services.AddScoped<IRequestHandler<GetScorecardQuery, Scorecard.Scorecard>, GetScorecardHandler>();
        return services;
    }

    /// <summary>Commands that name their own tenant. Registered by the Cli only, never by a web host.</summary>
    public static IServiceCollection AddOperatorCommands(this IServiceCollection services)
    {
        services.AddScoped<
            IRequestHandler<CreateOrganizationCommand, CreateOrganizationResult>, CreateOrganizationHandler>();
        services.AddScoped<IValidator<CreateOrganizationCommand>, CreateOrganizationValidator>();
        services.AddScoped<
            IRequestHandler<SetInitialPasswordCommand, SetInitialPasswordResult>, SetInitialPasswordHandler>();
        services.AddScoped<IValidator<SetInitialPasswordCommand>, SetInitialPasswordValidator>();
        return services;
    }
}
