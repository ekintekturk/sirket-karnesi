using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Api;
using SirketKarnesi.Application.Identity;
using SirketKarnesi.Domain.Tenancy;
using SirketKarnesi.Infrastructure.Identity;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0002, AC-5 and AC-6: the tenant comes from the verified token and from nothing else.</summary>
public sealed class TenantClaimTests(DatabaseFixture database)
{
    public static TheoryData<string> Claims => new() { "header", "query", "body" };

    [Theory]
    [MemberData(nameof(Claims))]
    public async Task Another_tenants_id_sent_by_the_caller_changes_nothing(string where)
    {
        var a = await database.CreateSignedUpTenantAsync("Claim A");
        var b = await database.CreateSignedUpTenantAsync("Claim B");
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.21");
        using var signedIn = await client.SignInAsync(a.Email, DatabaseFixture.Password);
        var token = await signedIn.AccessTokenAsync();
        var before = await database.SnapshotAsync(b.Id);
        var cancel = TestContext.Current.CancellationToken;

        using var read = new HttpRequestMessage(HttpMethod.Get, where == "query"
            ? $"/api/session?tenantId={b.Id}&organizationId={b.Id}&tenant_id={b.Id}"
            : "/api/session");
        read.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var renew = new HttpRequestMessage(HttpMethod.Post, where == "query"
            ? $"/api/auth/refresh?tenantId={b.Id}&organizationId={b.Id}"
            : "/api/auth/refresh");
        if (where == "header")
        {
            foreach (var request in new[] { read, renew })
            {
                request.Headers.Add("X-Tenant-Id", b.Id.ToString());
                request.Headers.Add("X-Organization-Id", b.Id.ToString());
                request.Headers.Add("Tenant", b.Id.ToString());
            }
        }

        if (where == "body")
        {
            read.Content = JsonContent.Create(new { tenantId = b.Id, organizationId = b.Id });
            renew.Content = JsonContent.Create(new { tenantId = b.Id, organizationId = b.Id });
        }

        using var session = await client.SendAsync(read, cancel);
        (await session.Content.ReadFromJsonAsync<SessionResponse>(cancel))!.OrganizationId.ShouldBe(a.Id);
        using var renewed = await client.SendAsync(renew, cancel);
        renewed.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var again = await client.GetSessionAsync(await renewed.AccessTokenAsync());
        (await again.Content.ReadFromJsonAsync<SessionResponse>(cancel))!.OrganizationId.ShouldBe(a.Id);

        (await database.SnapshotAsync(b.Id)).ShouldBe(before);
        (await database.AdminQueryAsync("SELECT count(*)::text FROM sign_in_sessions WHERE tenant_id = $1", a.Id))
            .ShouldBe(["2"]);
    }

    [Fact]
    public async Task A_missing_expired_altered_or_foreign_token_is_refused()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Claim C");
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.22");
        using var signedIn = await client.SignInAsync(tenant.Email, DatabaseFixture.Password);
        var valid = await signedIn.AccessTokenAsync();
        var tokens = api.Services.GetRequiredService<ITokenIssuer>();
        var userId = Guid.Parse(new JwtSecurityTokenHandler().ReadJwtToken(valid).Subject);
        var foreignKey = new TokenIssuer(new AuthSettings(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:TokenKey"] = Convert.ToBase64String(new byte[32]),
                ["Auth:DigestKey"] = database.DigestKey,
            }).Build()));

        var refused = new Dictionary<string, string?>
        {
            ["missing"] = null,
            ["expired"] = tokens.IssueAccess(userId, tenant.Id, Role.Owner, TimeProvider.System.GetUtcNow().AddMinutes(-16)).Token,
            ["altered"] = Altered(valid),
            ["foreign key"] = foreignKey.IssueAccess(userId, tenant.Id, Role.Owner, TimeProvider.System.GetUtcNow()).Token,
            ["unsigned"] = Unsigned(valid),
        };

        (await client.GetSessionAsync(valid)).StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var (name, token) in refused)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/session");
            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, name);
        }
    }

    /// <summary>The payload claims another tenant; the signature no longer matches.</summary>
    private static string Altered(string token)
    {
        var parts = token.Split('.');
        var payload = Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Decode(parts[1]);
        var tid = System.Text.Json.JsonDocument.Parse(payload).RootElement.GetProperty("tid").GetString()!;
        parts[1] = Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode(payload.Replace(tid, Guid.CreateVersion7().ToString()));
        return string.Join('.', parts);
    }

    private static string Unsigned(string token)
    {
        var parts = token.Split('.');
        return $"{Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode("{\"alg\":\"none\",\"typ\":\"JWT\"}")}.{parts[1]}.";
    }
}
