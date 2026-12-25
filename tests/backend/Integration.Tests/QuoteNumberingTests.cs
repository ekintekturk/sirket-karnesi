using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0005, R2 and AC-2 (BR-2, BR-3): TKF-YYYY-NNNN per organization and year.</summary>
public sealed class QuoteNumberingTests(DatabaseFixture database)
{
    [Fact]
    public async Task Parallel_openings_get_consecutive_numbers_without_gaps()
    {
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-06-01T09:00:00Z")));
        var org = await CreateAsync(database, api, "Numara Paralel", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Vega");

        var opened = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => org["owner"].OpenQuoteAsync(customer.Id)));

        opened.Select(o => o.Number).Order().ShouldBe(Enumerable.Range(1, 20).Select(n => $"TKF-2026-{n:D4}"));
    }

    [Fact]
    public async Task Each_organization_counts_from_one()
    {
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-06-01T09:00:00Z")));
        var a = await CreateAsync(database, api, "Numara A", "owner:Owner");
        var b = await CreateAsync(database, api, "Numara B", "owner:Owner");
        var ca = await a["owner"].AddCustomerAsync("Vega");
        var cb = await b["owner"].AddCustomerAsync("Vega");

        (await a["owner"].OpenQuoteAsync(ca.Id)).Number.ShouldBe("TKF-2026-0001");
        (await a["owner"].OpenQuoteAsync(ca.Id)).Number.ShouldBe("TKF-2026-0002");
        (await b["owner"].OpenQuoteAsync(cb.Id)).Number.ShouldBe("TKF-2026-0001");
        (await a["owner"].OpenQuoteAsync(ca.Id)).Number.ShouldBe("TKF-2026-0003");
    }

    [Fact]
    public async Task The_count_restarts_in_the_new_year()
    {
        // 20:59:30 UTC on 31 December is 23:59:30 in Istanbul; a minute later it is 1 January there.
        var clock = QuoteTests.Clock("2026-12-31T20:59:30Z");
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(clock));
        var org = await CreateAsync(database, api, "Numara Yıl", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Vega");

        (await org["owner"].OpenQuoteAsync(customer.Id)).Number.ShouldBe("TKF-2026-0001");
        (await org["owner"].OpenQuoteAsync(customer.Id)).Number.ShouldBe("TKF-2026-0002");
        clock.Advance(TimeSpan.FromMinutes(1));
        (await org["owner"].OpenQuoteAsync(customer.Id)).Number.ShouldBe("TKF-2027-0001");
    }

    [Fact]
    public async Task A_refused_opening_leaves_no_gap()
    {
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-06-01T09:00:00Z")));
        var org = await CreateAsync(database, api, "Numara Boşluk", "owner:Owner", "murat:Finance");
        var customer = await org["owner"].AddCustomerAsync("Vega");

        (await org["owner"].OpenQuoteAsync(customer.Id)).Number.ShouldBe("TKF-2026-0001");
        using var refused = await org["owner"].Client.PostAsJsonAsync("/api/quotes",
            new Api.OpenQuoteRequest(customer.Id, "Teklif", 1000m, null, org["murat"].UserId), Token);
        refused.StatusCode.ShouldBe(System.Net.HttpStatusCode.BadRequest);
        (await org["owner"].OpenQuoteAsync(customer.Id)).Number.ShouldBe("TKF-2026-0002");
    }
}
