using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using SirketKarnesi.Application.Pipeline;

namespace SirketKarnesi.Infrastructure.Telemetry;

public static class Telemetry
{
    /// <summary>Request, command/query and database spans; exported when an OTLP endpoint is configured.</summary>
    public static IServiceCollection AddTelemetry(
        this IServiceCollection services, IConfiguration configuration, string serviceName)
    {
        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(ApplicationTelemetry.SourceName)
                    .AddAspNetCoreInstrumentation()
                    .AddNpgsql();
                if (!string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
                {
                    tracing.AddOtlpExporter();
                }
            });
        return services;
    }
}
