using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.History;
using SirketKarnesi.Application.Identity;
using SirketKarnesi.Application.Jobs;
using SirketKarnesi.Application.QuotePipeline;
using SirketKarnesi.Application.Scorecard;
using SirketKarnesi.Application.SystemStatus;
using SirketKarnesi.Application.Tenancy;
using SirketKarnesi.Infrastructure.Identity;
using SirketKarnesi.Infrastructure.Persistence;

namespace SirketKarnesi.Infrastructure;

public static class DependencyInjection
{
    public const string RuntimeConnection = "Runtime";
    public const string MigratorConnection = "Migrator";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(_ => NpgsqlDataSource.Create(
            configuration.GetRequiredConnectionString(RuntimeConnection)));
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantScope, TenantScope>();
        services.AddScoped<TenantGuardInterceptor>();
        services.AddDbContext<AppDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>())
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(provider.GetRequiredService<TenantGuardInterceptor>()));
        services.AddScoped<IOrganizationStore, OrganizationStore>();
        services.AddScoped<IScorecardReader, ScorecardReader>();
        services.AddScoped<IPipelineStore, PipelineStore>();
        services.AddScoped<IJobStore, JobStore>();
        services.AddScoped<IEventLog, EventLog>();
        services.AddScoped<IHistoryStore, HistoryStore>();
        services.AddSingleton<ISignInLookup, SignInLookup>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new AuthSettings(configuration));
        services.TryAddSingleton(new AttemptLimits());
        services.AddSingleton<ITokenIssuer, TokenIssuer>();
        services.AddSingleton<IPasswordHasher, PasswordVerifier>();
        services.AddSingleton<IAttemptLimiter, RedisAttemptLimiter>();
        services.AddSingleton<ISecurityEvents, SecurityEvents>();
        services.AddLogging();
        services.AddScoped<IIdentityStore, IdentityStore>();
        services.AddSingleton<IDatabaseProbe>(_ => new DatabaseProbe(
            configuration.GetRequiredConnectionString(RuntimeConnection)));
        return services;
    }

    /// <summary>Names the missing setting; never prints a value.</summary>
    public static string GetRequiredConnectionString(this IConfiguration configuration, string name)
    {
        var setting = $"ConnectionStrings:{name}";
        var value = configuration.GetConnectionString(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new SettingException(
                $"Missing setting '{setting}': supply it with user-secrets or an environment variable.");
        }

        try
        {
            var parsed = new NpgsqlConnectionStringBuilder(value);
            return string.IsNullOrWhiteSpace(parsed.Host)
                ? throw new SettingException($"Invalid setting '{setting}': it names no host.")
                : parsed.ConnectionString;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or OverflowException)
        {
            // The driver's message can quote a part of the password, so it is not passed on.
            throw new SettingException($"Invalid setting '{setting}': it is not a valid connection string.");
        }
    }
}

/// <summary>A setting is missing or unusable. The message names the setting, never its value.</summary>
public sealed class SettingException(string message) : InvalidOperationException(message);
