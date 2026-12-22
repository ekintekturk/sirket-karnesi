using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Domain.Identity;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0002, AC-9: renewal, single use, and the 14-day end of a family.</summary>
public sealed class SessionRenewalTests(DatabaseFixture database)
{
    [Fact]
    public async Task Renewal_keeps_the_user_signed_in_past_fifteen_minutes_with_a_new_credential_each_time()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Renewal A");
        var clock = new TestClock();
        await using var api = new TestApi(database, services => services.AddSingleton<TimeProvider>(clock));
        using var client = api.Client("192.0.2.31");
        using var signedIn = await client.SignInAsync(tenant.Email, DatabaseFixture.Password);
        var seen = new HashSet<string> { signedIn.Credential()! };

        for (var round = 0; round < 3; round++)
        {
            clock.Advance(TimeSpan.FromMinutes(20));
            using var renewed = await client.RenewAsync();
            renewed.StatusCode.ShouldBe(HttpStatusCode.OK);
            seen.Add(renewed.Credential()!).ShouldBeTrue();
            (await client.GetSessionAsync(await renewed.AccessTokenAsync())).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task A_credential_used_twice_ends_every_session_of_its_family()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Renewal B");
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.32");
        using var signedIn = await client.SignInAsync(tenant.Email, DatabaseFixture.Password);
        var stolen = signedIn.Credential()!;
        using var renewed = await client.RenewAsync();
        renewed.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var thief = api.Client("192.0.2.33");
        thief.DefaultRequestHeaders.Add("Cookie", $"sk_renewal={stolen}");
        (await thief.RenewAsync()).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        (await client.RenewAsync()).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await database.AdminQueryAsync(
            "SELECT count(*)::text FROM sign_in_sessions WHERE tenant_id = $1 AND revoked_at IS NULL", tenant.Id))
            .ShouldBe(["0"]);
    }

    [Fact]
    public async Task Fourteen_days_after_sign_in_renewal_is_refused()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Renewal C");
        var clock = new TestClock();
        await using var api = new TestApi(database, services => services.AddSingleton<TimeProvider>(clock));
        using var client = api.Client("192.0.2.34");
        await client.SignInAsync(tenant.Email, DatabaseFixture.Password);

        clock.Advance(SignInSession.FamilyLifetime - TimeSpan.FromMinutes(1));
        (await client.RenewAsync()).StatusCode.ShouldBe(HttpStatusCode.OK);
        clock.Advance(TimeSpan.FromMinutes(2));
        using var expired = await client.RenewAsync();
        expired.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        expired.Headers.GetValues("Set-Cookie").Single().ShouldContain("expires=Thu, 01 Jan 1970", Case.Insensitive);
    }

    /// <summary>
    /// Review 0002, M-1: a revoke that meets a renewal in flight still reaches the successor. Sign-out
    /// and a second use of the same credential each race a renewal; afterwards no session lives.
    /// </summary>
    [Fact]
    public async Task A_revoke_racing_a_renewal_leaves_no_live_session_in_the_family()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Renewal D");
        await using var api = new TestApi(database);
        for (var round = 0; round < 20; round++)
        {
            using var signedIn = await api.Client("192.0.2.36").SignInAsync(tenant.Email, DatabaseFixture.Password);
            var credential = signedIn.Credential()!;
            using var renewer = Holding(api, credential);
            using var other = Holding(api, credential);
            await Task.WhenAll(
                renewer.RenewAsync(),
                round % 2 == 0
                    ? other.PostAsync("/api/auth/sign-out", null, TestContext.Current.CancellationToken)
                    : other.RenewAsync());
        }

        (await database.AdminQueryAsync(
            "SELECT count(*)::text FROM sign_in_sessions WHERE tenant_id = $1 AND revoked_at IS NULL", tenant.Id))
            .ShouldBe(["0"]);
    }

    private static HttpClient Holding(TestApi api, string credential)
    {
        var client = api.Client("192.0.2.37");
        client.DefaultRequestHeaders.Add("Cookie", $"sk_renewal={credential}");
        return client;
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-credential")]
    [InlineData("AAAA.BBBB")]
    public async Task A_made_up_credential_is_refused(string credential)
    {
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.35");
        if (credential.Length > 0)
        {
            client.DefaultRequestHeaders.Add("Cookie", $"sk_renewal={credential}");
        }

        (await client.RenewAsync()).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
