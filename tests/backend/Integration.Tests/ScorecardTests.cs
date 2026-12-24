using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Api;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.Identity;
using SirketKarnesi.Application.Tenancy;
using SirketKarnesi.Domain.Tenancy;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0003: the scorecard of the caller's own organization, from the verified token only.</summary>
public sealed class ScorecardTests(DatabaseFixture database)
{
    private const string Path = "/api/scorecard";

    [Fact]
    public async Task Every_role_reads_its_own_scorecard()
    {
        var org = await CreateAsync("Karne Rolleri", "Europe/Istanbul", Role.Owner, Role.Sales, Role.Finance, Role.Viewer);
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.51");

        foreach (var (role, email) in org.Users)
        {
            using var response = await client.GetScorecardAsync(await TokenAsync(client, email));
            response.StatusCode.ShouldBe(HttpStatusCode.OK, role.ToString());
            var card = (await response.Content.ReadFromJsonAsync<ScorecardResponse>(TestContext.Current.CancellationToken))!;
            card.OrganizationName.ShouldBe("Karne Rolleri");
            card.UserName.ShouldBe($"{role} kişi");
            card.Role.ShouldBe(role.ToString());
            card.IsEmpty.ShouldBeTrue();
        }
    }

    public static TheoryData<string> Claims => new() { "header", "query", "body" };

    [Theory]
    [MemberData(nameof(Claims))]
    public async Task A_foreign_organization_in_the_request_is_ignored(string where)
    {
        var a = await CreateAsync("Karne A", "Europe/Istanbul", Role.Viewer);
        var b = await CreateAsync("Karne B", "Europe/Istanbul", Role.Owner);
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.52");
        var token = await TokenAsync(client, a.Users[0].Email);

        using var request = new HttpRequestMessage(HttpMethod.Get, where == "query"
            ? $"{Path}?tenantId={b.Id}&organizationId={b.Id}&tenant_id={b.Id}&organization={b.Id}"
            : Path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (where == "header")
        {
            request.Headers.Add("X-Tenant-Id", b.Id.ToString());
            request.Headers.Add("X-Organization-Id", b.Id.ToString());
            request.Headers.Add("Tenant", b.Id.ToString());
        }

        if (where == "body")
        {
            request.Content = JsonContent.Create(new { tenantId = b.Id, organizationId = b.Id });
        }

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        text.ShouldNotContain("Karne B");
        text.ShouldNotContain(b.Id.ToString());
        (await response.Content.ReadFromJsonAsync<ScorecardResponse>(TestContext.Current.CancellationToken))!
            .OrganizationName.ShouldBe("Karne A");
    }

    public static TheoryData<string, string, int, int> Boundaries => new()
    {
        // Each instant sits 30 s inside its side of midnight: the test's own run cannot cross it.
        { "Europe/Istanbul", "2026-11-30T23:59:30+03:00", 2026, 11 },
        { "Europe/Istanbul", "2026-12-01T00:00:30+03:00", 2026, 12 },
        { "Europe/Istanbul", "2026-12-31T23:59:30+03:00", 2026, 12 },
        { "Europe/Istanbul", "2027-01-01T00:00:30+03:00", 2027, 1 },
        // 00:00:30 on 1 December in Istanbul is still 30 November in New York.
        { "America/New_York", "2026-12-01T00:00:30+03:00", 2026, 11 },
    };

    [Theory]
    [MemberData(nameof(Boundaries))]
    public async Task The_period_follows_the_organization_time_zone(string zone, string instant, int year, int month)
    {
        var org = await CreateAsync($"Karne Saat {Guid.NewGuid():N}", zone, Role.Owner);
        var clock = new TestClock();
        clock.Advance(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture) - TimeProvider.System.GetUtcNow());
        await using var api = new TestApi(database, services => services.AddSingleton<TimeProvider>(clock));
        using var client = api.Client("192.0.2.53");

        using var response = await client.GetScorecardAsync(await TokenAsync(client, org.Users[0].Email));
        var card = (await response.Content.ReadFromJsonAsync<ScorecardResponse>(TestContext.Current.CancellationToken))!;
        (card.Year, card.Month).ShouldBe((year, month));
    }

    [Fact]
    public async Task No_or_bad_token_gets_no_scorecard()
    {
        var org = await CreateAsync("Karne Jeton", "Europe/Istanbul", Role.Owner);
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.54");
        var valid = await TokenAsync(client, org.Users[0].Email);
        var tokens = api.Services.GetRequiredService<ITokenIssuer>();
        var userId = Guid.Parse(new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(valid).Subject);
        var parts = valid.Split('.');
        parts[2] = new string(parts[2].Reverse().ToArray());

        var refused = new Dictionary<string, string?>
        {
            ["missing"] = null,
            ["expired"] = tokens.IssueAccess(userId, org.Id, Role.Owner, TimeProvider.System.GetUtcNow().AddMinutes(-16)).Token,
            ["altered"] = string.Join('.', parts),
        };

        foreach (var (name, token) in refused)
        {
            using var response = await client.GetScorecardAsync(token);
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, name);
            (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldNotContain("Karne Jeton", Case.Sensitive, name);
        }
    }

    private static async Task<string> TokenAsync(HttpClient client, string email)
    {
        using var signedIn = await client.SignInAsync(email, DatabaseFixture.Password);
        signedIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await signedIn.AccessTokenAsync();
    }

    private async Task<Org> CreateAsync(string name, string zone, params Role[] roles)
    {
        var id = Guid.CreateVersion7();
        var users = roles.Select(role => (Role: role, Email: $"{Guid.NewGuid():N}@ornek.test")).ToList();
        await using var services = database.Services();
        await using (var scope = services.CreateAsyncScope())
        {
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            var created = await dispatcher.SendAsync(new CreateOrganizationCommand(
                id, name, zone, [.. users.Select(u => new NewUser($"{u.Role} kişi", u.Email, u.Role.ToString()))]));
            created.IsSuccess.ShouldBeTrue();
        }

        foreach (var (_, email) in users)
        {
            await using var scope = services.CreateAsyncScope();
            var set = await scope.ServiceProvider.GetRequiredService<IDispatcher>()
                .SendAsync(new SetInitialPasswordCommand(id, email, DatabaseFixture.Password));
            set.Value.Set.ShouldBeTrue();
        }

        return new Org(id, users);
    }

    private sealed record Org(Guid Id, List<(Role Role, string Email)> Users);
}

public static class ScorecardClient
{
    public static Task<HttpResponseMessage> GetScorecardAsync(this HttpClient client, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/scorecard");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
