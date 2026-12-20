using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;
using SirketKarnesi.Api;
using SirketKarnesi.PublicApi;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>AC-1 and AC-3: "ready" needs a database answer; a failure tells nothing technical.</summary>
public sealed class SystemStatusTests(DatabaseFixture database)
{
    [Fact]
    public async Task It_is_ready_then_unavailable_then_ready_again_as_the_database_stops_and_returns()
    {
        await using var host = Host(database.RuntimeConnection);
        using var client = host.CreateClient();

        await ShouldBeReadyAsync(client);
        await database.PauseAsync();
        try
        {
            var asked = TimeProvider.System.GetTimestamp();
            await ShouldBeUnavailableAsync(client);
            TimeProvider.System.GetElapsedTime(asked).ShouldBeLessThan(TimeSpan.FromSeconds(10));
        }
        finally
        {
            await database.UnpauseAsync();
        }

        await ShouldBeReadyAsync(client);
    }

    [Theory]
    [InlineData("Host=127.0.0.1;Port=1;Username=secret-user;Password=secret-word;Database=secret-db")]
    [InlineData("")]
    public async Task An_unreachable_or_unconfigured_database_reveals_nothing(string connection)
    {
        await using var host = Host(connection);
        using var client = host.CreateClient();
        using var response = await client.GetAsync("/api/system/status", TestContext.Current.CancellationToken);
        ((int)response.StatusCode).ShouldBeGreaterThanOrEqualTo(500);
        await ShouldTellNothingAsync(response);
    }

    [Fact]
    public async Task The_public_host_answers_on_health_and_nowhere_else()
    {
        await using var host = new WebApplicationFactory<PublicApiHost>();
        using var client = host.CreateClient();
        var cancel = TestContext.Current.CancellationToken;
        (await client.GetAsync("/health", cancel)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/api/system/status", cancel)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static WebApplicationFactory<ApiHost> Host(string connection) =>
        new WebApplicationFactory<ApiHost>().WithWebHostBuilder(web => web
            .UseSetting("environment", "Production")
            .UseSetting("ConnectionStrings:Runtime", connection));

    private static async Task ShouldBeReadyAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/system/status", TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .ShouldBe("""{"status":"ready"}""");
    }

    private static async Task ShouldBeUnavailableAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/system/status", TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        await ShouldTellNothingAsync(response);
    }

    private static async Task ShouldTellNothingAsync(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        foreach (var word in new[] { "secret", "npgsql", "postgres", "exception", "connection", "127.0.0.1", " at " })
        {
            body.ShouldNotContain(word, Case.Insensitive);
        }
    }
}
