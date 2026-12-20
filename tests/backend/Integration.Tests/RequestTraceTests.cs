using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Trace;
using Shouldly;
using SirketKarnesi.Api;
using SirketKarnesi.Application;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.Pipeline;
using SirketKarnesi.Application.Tenancy;
using SirketKarnesi.Infrastructure;
using SirketKarnesi.Infrastructure.Telemetry;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>AC-12: one trace shows the service and the database part, without personal data.</summary>
public sealed class RequestTraceTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_request_shows_its_service_and_database_parts_in_one_trace()
    {
        var collector = new SpanCollector();
        await using var host = new WebApplicationFactory<ApiHost>().WithWebHostBuilder(web => web
            .UseSetting("ConnectionStrings:Runtime", database.RuntimeConnection)
            .ConfigureServices(services => services.ConfigureOpenTelemetryTracerProvider(
                tracing => tracing.AddProcessor(collector))));
        using (var client = host.CreateClient())
        {
            (await client.GetAsync("/api/system/status", TestContext.Current.CancellationToken))
                .EnsureSuccessStatusCode();
        }

        // The request's span ends after the client already has its answer.
        var request = await collector.RequestEnded.WaitAsync(
            TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var ours = collector.Spans.Where(s => s.TraceId == request.TraceId).ToList();
        ours.ShouldContain(s => s.Source.Name == ApplicationTelemetry.SourceName);
        ours.ShouldContain(s => s.Source.Name == "Npgsql");
    }

    [Fact]
    public async Task Spans_of_a_command_with_personal_data_contain_none_of_it()
    {
        var collector = new SpanCollector();
        var id = Guid.CreateVersion7();
        await using var services = new ServiceCollection()
            .AddApplication()
            .AddOperatorCommands()
            .AddInfrastructure(database.Configuration())
            .AddTelemetry(new ConfigurationBuilder().Build(), "test")
            .ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor(collector))
            .BuildServiceProvider();
        _ = services.GetRequiredService<TracerProvider>();
        await using (var scope = services.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(
                new CreateOrganizationCommand(
                    id, "Gizli Kurum", "Europe/Istanbul", [new NewUser("Gizem Gizli", $"gizli-{id:N}@ornek.test", "Owner")]),
                TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        }

        collector.Spans.ShouldContain(s => s.Source.Name == "Npgsql");
        var text = string.Join('\n', collector.Spans.SelectMany(s => s.TagObjects
            .Concat(s.Events.SelectMany(e => e.Tags))
            .Select(t => $"{t.Key}={t.Value}")
            .Append(s.DisplayName)
            .Append(s.StatusDescription)));
        text.ShouldNotContain("gizli", Case.Insensitive);
        text.ShouldNotContain("Gizem", Case.Insensitive);
    }

    private sealed class SpanCollector : BaseProcessor<Activity>
    {
        private readonly TaskCompletionSource<Activity> _request =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ConcurrentQueue<Activity> Spans { get; } = new();

        public Task<Activity> RequestEnded => _request.Task;

        public override void OnEnd(Activity data)
        {
            Spans.Enqueue(data);
            if (data.Kind == ActivityKind.Server)
            {
                _request.TrySetResult(data);
            }
        }
    }
}
