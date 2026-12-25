using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Api;
using Xunit;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0005, R1, R4, R5: opening a quote and the pipeline list.</summary>
public sealed class QuoteTests(DatabaseFixture database)
{
    [Fact]
    public async Task Owner_and_sales_open_a_quote_for_an_existing_customer()
    {
        // 22:30 UTC on 24 December is 01:30 on 25 December in Istanbul: R0 carries the 25th.
        var clock = Clock("2026-12-24T22:30:00Z");
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(clock));
        var org = await CreateAsync(database, api, "Teklif Aç", "owner:Owner", "asli:Sales");
        var vega = await org["owner"].AddCustomerAsync("Vega Lojistik");

        foreach (var who in new[] { "owner", "asli" })
        {
            var opened = await org[who].OpenQuoteAsync(vega.Id, 395_000m);
            opened.Number.ShouldStartWith("TKF-2026-");

            var detail = (await org[who].Client.GetFromJsonAsync<QuoteDetailResponse>($"/api/quotes/{opened.Id}", Token))!;
            detail.Quote.State.ShouldBe("Draft");
            detail.Quote.Number.ShouldBe(opened.Number);
            detail.Quote.CurrentRevision.ShouldBe(0);
            detail.Quote.Amount.ShouldBe(395_000m);
            detail.Quote.ResponsibleUserId.ShouldBe(org[who].UserId);
            detail.Quote.AgeDays.ShouldBe(0);
            detail.Revisions.ShouldBe([new RevisionResponse(0, 395_000m, "60 gün teslim", new DateOnly(2026, 12, 25))]);
            (await org[who].ListAsync()).Rows.Select(r => r.Id).ShouldContain(opened.Id);
        }
    }

    public static TheoryData<string, object?> Invalid => new()
    {
        { "customer", null },
        { "title", " " },
        { "title", new string('a', 201) },
        { "amount", 0m },
        { "amount", -5m },
        { "amount", 1000.5m },
        { "amount", 1_000_000_000_000m },
        { "scopeNote", new string('n', 2001) },
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public async Task Invalid_input_saves_nothing(string field, object? value)
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, $"Teklif Hatalı {Guid.NewGuid():N}", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Vega");
        var body = new OpenQuoteRequest(
            field == "customer" ? Guid.Empty : customer.Id,
            field == "title" ? (string)value! : "Başlık",
            field == "amount" ? (decimal)value! : 1000m,
            field == "scopeNote" ? (string)value! : null,
            null);

        using var response = await org["owner"].Client.PostAsJsonAsync("/api/quotes", body, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Token)).ShouldContain(field);
        (await database.AdminQueryAsync("SELECT count(*)::text FROM quotes WHERE tenant_id = $1", org.Id)).ShouldBe(["0"]);
        (await database.AdminQueryAsync("SELECT count(*)::text FROM quote_number_counters WHERE tenant_id = $1", org.Id)).ShouldBe(["0"]);
    }

    [Fact]
    public async Task An_invalid_customer_card_saves_nothing()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Müşteri Hatalı", "owner:Owner");
        foreach (var body in new[]
        {
            new CustomerRequest(" ", null, null),
            new CustomerRequest(new string('a', 201), null, null),
            new CustomerRequest("Vega", new string('c', 201), null),
            new CustomerRequest("Vega", null, [.. Enumerable.Range(0, 11).Select(i => $"t{i}")]),
            new CustomerRequest("Vega", null, [new string('t', 41)]),
        })
        {
            using var response = await org["owner"].Client.PostAsJsonAsync("/api/customers", body, Token);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        (await database.AdminQueryAsync("SELECT count(*)::text FROM customers WHERE tenant_id = $1", org.Id)).ShouldBe(["0"]);
    }

    [Fact]
    public async Task The_list_shows_age_in_the_organization_time_zone()
    {
        var clock = Clock("2026-12-20T21:30:00Z"); // 00:30 on 21 December in Istanbul
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(clock));
        var org = await CreateAsync(database, api, "Teklif Yaş", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Vega");
        var older = await org["owner"].OpenQuoteAsync(customer.Id, title: "Eski");
        clock.Advance(TimeSpan.FromDays(3) + TimeSpan.FromHours(23)); // 23:30 on 24 December in Istanbul
        await org["owner"].SignInAgainAsync();
        var newer = await org["owner"].OpenQuoteAsync(customer.Id, title: "Yeni");

        var rows = (await org["owner"].ListAsync()).Rows;

        rows.Select(r => r.Id).ShouldBe([newer.Id, older.Id]); // newest first
        rows.Single(r => r.Id == older.Id).AgeDays.ShouldBe(3);
        rows.Single(r => r.Id == newer.Id).AgeDays.ShouldBe(0);
    }

    [Fact]
    public async Task Filters_narrow_the_list_and_the_header_together()
    {
        var clock = Clock("2026-09-15T09:00:00Z");
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(clock));
        var org = await CreateAsync(database, api, "Teklif Filtre", "owner:Owner", "asli:Sales", "murat:Finance");
        var customer = await org["owner"].AddCustomerAsync("Vega");
        await org["owner"].OpenQuoteAsync(customer.Id, 100_000m, "Q3 sahip");
        await org["owner"].OpenQuoteAsync(customer.Id, 200_000m, "Q3 aslı", org["asli"].UserId);
        clock.Advance(TimeSpan.FromDays(30)); // 15 October: Q4
        await org["owner"].SignInAgainAsync();
        await org["murat"].SignInAgainAsync();
        await org["owner"].OpenQuoteAsync(customer.Id, 400_000m, "Q4 aslı", org["asli"].UserId);

        var all = await org["murat"].ListAsync();
        (all.OpenTotal, all.OpenCount, all.Rows.Count).ShouldBe((700_000m, 3, 3));

        var thisQuarter = await org["murat"].ListAsync("?period=thisQuarter");
        (thisQuarter.OpenTotal, thisQuarter.OpenCount).ShouldBe((400_000m, 1));

        var lastQuarter = await org["murat"].ListAsync("?period=lastQuarter");
        (lastQuarter.OpenTotal, lastQuarter.OpenCount).ShouldBe((300_000m, 2));

        var asli = await org["murat"].ListAsync($"?responsible={org["asli"].UserId}");
        (asli.OpenTotal, asli.OpenCount).ShouldBe((600_000m, 2));
        asli.Rows.ShouldAllBe(r => r.ResponsibleName == "asli");

        var draft = await org["murat"].ListAsync("?state=draft&period=thisYear");
        (draft.OpenTotal, draft.Rows.Count, draft.PageSize).ShouldBe((700_000m, 3, 50));

        var won = await org["murat"].ListAsync("?state=won");
        (won.OpenTotal, won.OpenCount, won.Rows.Count).ShouldBe((0m, 0, 0));

        using var unknown = await org["murat"].Client.GetAsync("/api/quotes?state=1", Token);
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    internal static TestClock Clock(string instant)
    {
        var clock = new TestClock();
        clock.Advance(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture) - TimeProvider.System.GetUtcNow());
        return clock;
    }
}
