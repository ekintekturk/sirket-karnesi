using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Shouldly;
using SirketKarnesi.Api;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0002, AC-1 and AC-4: who gets in, and what a failure tells.</summary>
public sealed partial class SignInTests(DatabaseFixture database)
{
    [Fact]
    public async Task The_right_password_signs_in_whatever_the_letter_case_into_the_own_organization()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Sign-in A");
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.11");

        using var signedIn = await client.SignInAsync(tenant.Email.ToUpperInvariant(), DatabaseFixture.Password);
        signedIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        signedIn.Credential().ShouldNotBeNullOrEmpty();
        var cookie = signedIn.Headers.GetValues("Set-Cookie").Single();
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("secure", Case.Insensitive);
        cookie.ShouldContain("samesite=strict", Case.Insensitive);
        cookie.ShouldContain("path=/api/auth", Case.Insensitive);

        using var session = await client.GetSessionAsync(await signedIn.AccessTokenAsync());
        session.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await session.Content.ReadFromJsonAsync<SessionResponse>(TestContext.Current.CancellationToken);
        body!.OrganizationId.ShouldBe(tenant.Id);
        body.OrganizationName.ShouldBe("Sign-in A");
        body.Role.ShouldBe("Owner");
    }

    [Fact]
    public async Task Unknown_e_mail_wrong_password_and_no_password_answer_exactly_alike()
    {
        var known = await database.CreateSignedUpTenantAsync("Sign-in B");
        var withoutPassword = await database.CreateTenantAsync("Sign-in C");
        await using var api = new TestApi(database);

        var answers = new List<string>();
        foreach (var (email, peer) in new[]
        {
            ($"{Guid.NewGuid():N}@ornek.test", "192.0.2.12"),
            (known.Email, "192.0.2.13"),
            (withoutPassword.Email, "192.0.2.14"),
        })
        {
            using var client = api.Client(peer);
            using var response = await client.SignInAsync(email, "yanlis-parola-1234");
            response.Headers.Contains("Set-Cookie").ShouldBeFalse();
            var headers = response.Headers.Concat(response.Content.Headers)
                .Where(h => h.Key != "Date")
                .OrderBy(h => h.Key, StringComparer.Ordinal)
                .Select(h => $"{h.Key}: {string.Join(",", h.Value)}");
            // The trace id differs per request whatever the account; it is the only part left out.
            var body = TraceId().Replace(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), "");
            answers.Add($"{(int)response.StatusCode}\n{string.Join("\n", headers)}\n{body}");
        }

        answers[0].ShouldStartWith("401");
        answers.Distinct().Count().ShouldBe(1, string.Join("\n=====\n", answers));
    }

    [GeneratedRegex("\"traceId\":\"[0-9a-f-]+\"")]
    private static partial Regex TraceId();

    [Theory]
    [InlineData("ayse@", "parola")]
    [InlineData("ayse@ornek.test", "")]
    public async Task A_malformed_request_is_refused_without_a_sign_in(string email, string password)
    {
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.15");
        using var response = await client.SignInAsync(email, password);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    [Fact]
    public async Task A_request_from_another_origin_is_refused()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Sign-in D");
        await using var api = new TestApi(database);
        using var client = api.Client("192.0.2.16");
        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin", "https://saldirgan.example");
        using var response = await client.SignInAsync(tenant.Email, DatabaseFixture.Password);
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        response.Credential().ShouldBeNull();
    }
}
