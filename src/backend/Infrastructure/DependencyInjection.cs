using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.SystemStatus;
using SirketKarnesi.Application.Tenancy;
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
        services.AddSingleton<IDatabaseProbe>(_ => new DatabaseProbe(
            configuration.GetRequiredConnectionString(RuntimeConnection)));
        return services;
    }

    /// <summary>Names the missing setting; never prints a value.</summary>
    public static string GetRequiredConnectionString(this IConfiguration configuration, string name)
    {
        var value = configuration.GetConnectionString(name);
        return string.IsNullOrWhiteSpace(value)
            ? throw new MissingSettingException($"ConnectionStrings:{name}")
            : value;
    }
}

public sealed class MissingSettingException(string setting)
    : InvalidOperationException($"Missing setting '{setting}': supply it with user-secrets or an environment variable.");
