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

/// <summary>Spec 0005: an organization whose users are signed in, each with a client of their own.</summary>
public sealed class PipelineOrg
{
    public required Guid Id { get; init; }

    public required Dictionary<string, PipelineMember> Members { get; init; }

    public PipelineMember this[string name] => Members[name];
}

public sealed record PipelineMember(Guid UserId, Role Role, string Email, HttpClient Client);

internal static class PipelineWorld
{
    private static int _peer;

    /// <summary>Members are given as "name:Role", e.g. "owner:Owner", "asli:Sales".</summary>
    public static async Task<PipelineOrg> CreateAsync(
        DatabaseFixture database, TestApi api, string name, params string[] members) =>
        await CreateInZoneAsync(database, api, name, "Europe/Istanbul", members);

    public static async Task<PipelineOrg> CreateInZoneAsync(
        DatabaseFixture database, TestApi api, string name, string zone, params string[] members)
    {
        var id = Guid.CreateVersion7();
        var users = members.Select(m => m.Split(':')).Select(p => (Name: p[0], Role: Enum.Parse<Role>(p[1]),
            Email: $"{Guid.NewGuid():N}@ornek.test")).ToList();
        await using var services = database.Services();
        await using (var scope = services.CreateAsyncScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(new CreateOrganizationCommand(
                id, name, zone, [.. users.Select(u => new NewUser(u.Name, u.Email, u.Role.ToString()))]));
            created.IsSuccess.ShouldBeTrue(created.Error?.Message);
        }

        var result = new Dictionary<string, PipelineMember>();
        foreach (var user in users)
        {
            await using (var scope = services.CreateAsyncScope())
            {
                (await scope.ServiceProvider.GetRequiredService<IDispatcher>()
                    .SendAsync(new SetInitialPasswordCommand(id, user.Email, DatabaseFixture.Password))).Value.Set.ShouldBeTrue();
            }

            var n = Interlocked.Increment(ref _peer);
            var client = api.Client($"198.18.{n / 250 % 250}.{(n % 250) + 1}");
            using var signedIn = await client.SignInAsync(user.Email, DatabaseFixture.Password);
            signedIn.StatusCode.ShouldBe(HttpStatusCode.OK);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await signedIn.AccessTokenAsync());
            var userId = Guid.Parse((await database.AdminQueryAsync(
                "SELECT id::text FROM users WHERE normalized_email = $1", user.Email)).Single());
            result[user.Name] = new PipelineMember(userId, user.Role, user.Email, client);
        }

        return new PipelineOrg { Id = id, Members = result };
    }

    public static async Task<CustomerResponse> AddCustomerAsync(this PipelineMember member, string name, string? contact = null, params string[] tags)
    {
        using var response = await member.Client.PostAsJsonAsync("/api/customers", new CustomerRequest(name, contact, tags), Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<CustomerResponse>(Token))!;
    }

    public static async Task<OpenedQuoteResponse> OpenQuoteAsync(
        this PipelineMember member, Guid customerId, decimal amount = 395_000m, string title = "Depo Otomasyon Sistemi",
        Guid? responsible = null)
    {
        using var response = await member.Client.PostAsJsonAsync(
            "/api/quotes", new OpenQuoteRequest(customerId, title, amount, "60 gün teslim", responsible), Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<OpenedQuoteResponse>(Token))!;
    }

    public static async Task<QuotePageResponse> ListAsync(this PipelineMember member, string query = "")
    {
        using var response = await member.Client.GetAsync($"/api/quotes{query}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<QuotePageResponse>(Token))!;
    }

    /// <summary>After the test clock moves past the 15-minute access token: sign in again.</summary>
    public static async Task SignInAgainAsync(this PipelineMember member)
    {
        using var signedIn = await member.Client.SignInAsync(member.Email, DatabaseFixture.Password);
        signedIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        member.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await signedIn.AccessTokenAsync());
    }

    /// <summary>A problem body without its per-request trace id, to compare two answers.</summary>
    public static async Task<string> ProblemTextAsync(this HttpResponseMessage response) =>
        System.Text.RegularExpressions.Regex.Replace(
            await response.Content.ReadAsStringAsync(Token), "\"traceId\":\"[^\"]*\"", "\"traceId\":\"-\"");

    public static CancellationToken Token => TestContext.Current.CancellationToken;
}
