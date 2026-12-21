using System.Net;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0002, AC-10: sign-out revokes the credential on the server, not only in the browser.</summary>
public sealed class SignOutTests(DatabaseFixture database)
{
    [Fact]
    public async Task After_sign_out_a_kept_copy_of_the_credential_is_refused()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Sign-out A");
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.41");
        using var signedIn = await client.SignInAsync(tenant.Email, DatabaseFixture.Password);
        using var renewed = await client.RenewAsync();
        var kept = renewed.Credential()!;

        using var signedOut = await client.PostAsync("/api/auth/sign-out", null, TestContext.Current.CancellationToken);
        signedOut.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        signedOut.Headers.GetValues("Set-Cookie").Single().ShouldContain("expires=Thu, 01 Jan 1970", Case.Insensitive);

        (await client.RenewAsync()).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var copy = api.Client("192.0.2.42");
        copy.DefaultRequestHeaders.Add("Cookie", $"sk_renewal={kept}");
        (await copy.RenewAsync()).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await database.AdminQueryAsync(
            "SELECT count(*)::text FROM sign_in_sessions WHERE tenant_id = $1 AND revoked_at IS NULL", tenant.Id))
            .ShouldBe(["0"]);
    }

    [Fact]
    public async Task Signing_out_without_a_session_is_harmless()
    {
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.43");
        (await client.PostAsync("/api/auth/sign-out", null, TestContext.Current.CancellationToken))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}
