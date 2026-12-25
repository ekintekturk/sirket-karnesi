using System.Net;
using System.Net.Http.Json;
using Shouldly;
using SirketKarnesi.Api;
using Xunit;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0005, R6 and AC-6, AC-7, AC-8, AC-11: who sees and changes which quote.</summary>
public sealed class QuoteAccessTests(DatabaseFixture database)
{
    private static readonly string[] Team = ["owner:Owner", "asli:Sales", "kerem:Sales", "murat:Finance", "deniz:Viewer"];

    [Fact]
    public async Task Sales_sees_only_own_quotes()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Erişim Satış", Team);
        var customer = await org["owner"].AddCustomerAsync("Vega");
        var asli = await org["asli"].OpenQuoteAsync(customer.Id, 100_000m);
        var kerem = await org["kerem"].OpenQuoteAsync(customer.Id, 250_000m);

        var page = await org["asli"].ListAsync($"?responsible={org["kerem"].UserId}");
        page.Rows.Select(r => r.Id).ShouldBe([asli.Id]);
        (page.OpenTotal, page.OpenCount).ShouldBe((100_000m, 1));

        using var foreign = await org["asli"].Client.GetAsync($"/api/quotes/{kerem.Id}", Token);
        using var missing = await org["asli"].Client.GetAsync($"/api/quotes/{Guid.CreateVersion7()}", Token);
        foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await foreign.ProblemTextAsync()).ShouldBe(await missing.ProblemTextAsync());

        using var forOther = await org["asli"].Client.PostAsJsonAsync("/api/quotes",
            new OpenQuoteRequest(customer.Id, "Başkası için", 1000m, null, org["kerem"].UserId), Token);
        forOther.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var people = await org["asli"].Client.GetAsync("/api/quotes/responsibles", Token);
        people.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Owner_hands_a_quote_over()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Erişim Devir", Team);
        var customer = await org["owner"].AddCustomerAsync("Vega");
        var quote = await org["asli"].OpenQuoteAsync(customer.Id);

        using var handed = await org["owner"].Client.PutAsJsonAsync($"/api/quotes/{quote.Id}/responsible",
            new HandOverRequest(org["kerem"].UserId), Token);
        handed.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await org["kerem"].ListAsync()).Rows.Select(r => r.Id).ShouldBe([quote.Id]);
        (await org["asli"].ListAsync()).Rows.ShouldBeEmpty();
        using var gone = await org["asli"].Client.GetAsync($"/api/quotes/{quote.Id}", Token);
        gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using var bySales = await org["kerem"].Client.PutAsJsonAsync($"/api/quotes/{quote.Id}/responsible",
            new HandOverRequest(org["asli"].UserId), Token);
        bySales.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_hand_over_to_finance_or_viewer_is_refused()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Erişim Devir Ret", Team);
        var customer = await org["owner"].AddCustomerAsync("Vega");
        var quote = await org["asli"].OpenQuoteAsync(customer.Id);
        var before = await database.SnapshotAsync(org.Id);

        foreach (var to in new[] { "murat", "deniz" })
        {
            using var refused = await org["owner"].Client.PutAsJsonAsync($"/api/quotes/{quote.Id}/responsible",
                new HandOverRequest(org[to].UserId), Token);
            refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest, to);
        }

        (await database.SnapshotAsync(org.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task Finance_reads_and_cannot_change()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Erişim Finans", Team);
        var customer = await org["owner"].AddCustomerAsync("Vega");
        var quote = await org["asli"].OpenQuoteAsync(customer.Id);
        var finance = org["murat"].Client;
        var before = await database.SnapshotAsync(org.Id);

        (await org["murat"].ListAsync()).Rows.Select(r => r.Id).ShouldBe([quote.Id]);
        (await finance.GetAsync($"/api/quotes/{quote.Id}", Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await finance.GetAsync("/api/customers?search=vega", Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await finance.GetAsync("/api/quotes/responsibles", Token)).StatusCode.ShouldBe(HttpStatusCode.OK);

        foreach (var change in Changes(customer.Id, quote.Id, org["asli"].UserId))
        {
            using var response = await finance.SendAsync(change(), Token);
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await database.SnapshotAsync(org.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task Viewer_gets_nothing()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Erişim İzleyici", Team);
        var customer = await org["owner"].AddCustomerAsync("Vega Gizli");
        var quote = await org["asli"].OpenQuoteAsync(customer.Id);
        var viewer = org["deniz"].Client;
        var before = await database.SnapshotAsync(org.Id);

        foreach (var request in Reads(quote.Id).Concat(Changes(customer.Id, quote.Id, org["asli"].UserId)))
        {
            using var response = await viewer.SendAsync(request(), Token);
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await response.Content.ReadAsStringAsync(Token)).ShouldNotContain("Vega");
        }

        (await database.SnapshotAsync(org.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task No_or_bad_token_gets_no_pipeline_data()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Erişim Jeton", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Vega Jeton");
        var quote = await org["owner"].OpenQuoteAsync(customer.Id);
        var token = org["owner"].Client.DefaultRequestHeaders.Authorization!.Parameter!;
        var parts = token.Split('.');
        parts[2] = new string(parts[2].Reverse().ToArray());

        foreach (var bad in new string?[] { null, string.Join('.', parts) })
        {
            using var client = api.Client("198.19.0.9");
            if (bad is not null)
            {
                client.DefaultRequestHeaders.Authorization = new("Bearer", bad);
            }

            foreach (var request in Reads(quote.Id))
            {
                using var response = await client.SendAsync(request(), Token);
                response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
                (await response.Content.ReadAsStringAsync(Token)).ShouldNotContain("Vega");
            }
        }
    }

    internal static IEnumerable<Func<HttpRequestMessage>> Reads(Guid quote) =>
    [
        () => new(HttpMethod.Get, "/api/quotes"),
        () => new(HttpMethod.Get, $"/api/quotes/{quote}"),
        () => new(HttpMethod.Get, "/api/quotes/responsibles"),
        () => new(HttpMethod.Get, "/api/customers?search=vega"),
    ];

    internal static IEnumerable<Func<HttpRequestMessage>> Changes(Guid customer, Guid quote, Guid user) =>
    [
        () => new(HttpMethod.Post, "/api/customers") { Content = JsonContent.Create(new CustomerRequest("Yeni", null, null)) },
        () => new(HttpMethod.Put, $"/api/customers/{customer}") { Content = JsonContent.Create(new CustomerRequest("Değişti", null, null)) },
        () => new(HttpMethod.Post, "/api/quotes") { Content = JsonContent.Create(new OpenQuoteRequest(customer, "T", 1000m, null, null)) },
        () => new(HttpMethod.Put, $"/api/quotes/{quote}/responsible") { Content = JsonContent.Create(new HandOverRequest(user)) },
    ];
}
