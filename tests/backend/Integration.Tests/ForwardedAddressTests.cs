using System.Net;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// Spec 0002, AC-15: a client cannot choose the address it is counted as. X-Forwarded-For counts only
/// when the configured proxy sent it.
/// </summary>
public sealed class ForwardedAddressTests(DatabaseFixture database)
{
    private const string Wrong = "yanlis-parola-1234";

    [Fact]
    public async Task A_forged_and_changing_header_does_not_escape_the_address_limit()
    {
        await using var api = new TestApi(database);
        using var client = api.Client(Peer());
        for (var i = 0; i < 30; i++)
        {
            using var response = await Forged(client, Unknown(), Wrong);
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await Forged(client, Unknown(), Wrong)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task A_forged_and_changing_header_does_not_escape_a_pair_block()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Forwarded A");
        await using var api = new TestApi(database);
        using var client = api.Client(Peer());
        for (var i = 0; i < 5; i++)
        {
            (await Forged(client, tenant.Email, Wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await Forged(client, tenant.Email, DatabaseFixture.Password)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task The_address_forwarded_by_the_known_proxy_is_the_one_counted()
    {
        await using var api = new TestApi(database);
        using var proxy = api.Client(DatabaseFixture.KnownProxy);
        var first = Peer();
        for (var i = 0; i < 30; i++)
        {
            (await Via(proxy, first)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await Via(proxy, first)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await Via(proxy, Peer())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static Task<HttpResponseMessage> Forged(HttpClient client, string email, string password)
    {
        client.DefaultRequestHeaders.Remove("X-Forwarded-For");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", Peer());
        return client.SignInAsync(email, password);
    }

    private static Task<HttpResponseMessage> Via(HttpClient proxy, string address)
    {
        proxy.DefaultRequestHeaders.Remove("X-Forwarded-For");
        proxy.DefaultRequestHeaders.Add("X-Forwarded-For", address);
        return proxy.SignInAsync(Unknown(), Wrong);
    }

    private static string Unknown() => $"{Guid.NewGuid():N}@ornek.test";

    private static string Peer() => $"10.{Random.Shared.Next(1, 255)}.{Random.Shared.Next(1, 255)}.{Random.Shared.Next(1, 255)}";
}
