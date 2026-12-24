using System.Diagnostics;
using System.Net;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0003, AC-9: under 2 seconds after one warm-up request; the measured time is reported.</summary>
public sealed class ScorecardTimingTests(DatabaseFixture database)
{
    [Fact]
    public async Task Answers_within_two_seconds_after_warm_up()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Karne Süre");
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.55");
        using var signedIn = await client.SignInAsync(tenant.Email, DatabaseFixture.Password);
        var token = await signedIn.AccessTokenAsync();

        using (var warmUp = await client.GetScorecardAsync(token))
        {
            warmUp.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var clock = Stopwatch.StartNew();
        using var measured = await client.GetScorecardAsync(token);
        await measured.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        clock.Stop();

        measured.StatusCode.ShouldBe(HttpStatusCode.OK);
        TestContext.Current.TestOutputHelper?.WriteLine($"AC-9 scorecard after warm-up: {clock.Elapsed.TotalMilliseconds:F1} ms");
        clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
    }
}
