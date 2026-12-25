using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Api;
using Xunit;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0006, AC-4 and AC-5.</summary>
public sealed class QuoteClosingTests(DatabaseFixture database)
{
    [Fact]
    public async Task Closing_keeps_result_reason_note_day_and_user()
    {
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-12-26T21:30:00Z")));
        var org = await PipelineWorld.CreateAsync(database, api, "Sonuç", "owner:Owner", "asli:Sales");
        var customer = await org["asli"].AddCustomerAsync("Atlas Tekstil");
        var (lost, v1) = await org["asli"].SentQuoteAsync(customer.Id);
        var (won, v2) = await org["asli"].SentQuoteAsync(customer.Id);
        var (abandoned, v3) = await org["asli"].SentQuoteAsync(customer.Id);

        await org["asli"].CloseAsync(lost, "Lost", "Competitor", "rakip 3 ay daha kısa teslim verdi", v1).OkAsync();
        await org["owner"].CloseAsync(won, "Won", null, null, v2).OkAsync();
        await org["asli"].CloseAsync(abandoned, "Abandoned", null, "müşteri vazgeçti", v3).OkAsync();

        var detail = await org["asli"].DetailAsync(lost);
        detail.Quote.State.ShouldBe("Lost");
        detail.Result.ShouldBe(new QuoteResultResponse("Lost", "Competitor", "rakip 3 ay daha kısa teslim verdi",
            new DateOnly(2026, 12, 27), "asli"));
        (await org["asli"].DetailAsync(won)).Result.ShouldBe(new QuoteResultResponse("Won", null, null, new DateOnly(2026, 12, 27), "owner"));
        (await org["asli"].DetailAsync(abandoned)).Result!.Outcome.ShouldBe("Abandoned");
        (await org["asli"].ListAsync()).Rows.ShouldBeEmpty("closed quotes leave the open list");
        (await org["asli"].ListAsync("?state=lost")).Rows.Single().Id.ShouldBe(lost);
    }

    [Fact]
    public async Task A_draft_closes_only_as_abandoned()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Taslak Sonuç", "asli:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Lojistik");
        var draft = await org["asli"].OpenQuoteAsync(customer.Id);
        var before = await database.SnapshotAsync(org.Id);

        (await org["asli"].CloseAsync(draft.Id, "Won", null, null, 0).StatusAsync()).ShouldBe(HttpStatusCode.BadRequest);
        (await org["asli"].CloseAsync(draft.Id, "Lost", "Price", null, 0).StatusAsync()).ShouldBe(HttpStatusCode.BadRequest);
        (await database.SnapshotAsync(org.Id)).ShouldBe(before);

        await org["asli"].CloseAsync(draft.Id, "Abandoned", null, null, 0).OkAsync();
        (await org["asli"].DetailAsync(draft.Id)).Quote.State.ShouldBe("Abandoned");
    }

    [Fact]
    public async Task Bad_reason_or_note_is_refused()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Neden", "asli:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Lojistik");
        var (quote, version) = await org["asli"].SentQuoteAsync(customer.Id);
        var before = await database.SnapshotAsync(org.Id);

        foreach (var (outcome, reason, note, field) in new (string, string?, string?, string)[]
        {
            ("Lost", null, null, "reason"), ("Won", "Price", null, "reason"), ("Abandoned", "Other", null, "reason"),
            ("Lost", "Weather", null, "reason"), ("Lost", "1", null, "reason"), ("Lost", "Price", new string('n', 501), "note"),
            ("Sent", null, null, "outcome"), ("Kazanıldı", null, null, "outcome"),
            ("3", null, null, "outcome"), ("Sent,Revising", null, null, "outcome"), (" Won ", null, null, "outcome"),
            ("Lost", "Competitor, Timing", null, "reason"), ("Lost", " Price", null, "reason"),
        })
        {
            using var response = await org["asli"].CloseAsync(quote, outcome, reason, note, version);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"{outcome} {reason}");
            (await response.Content.ReadAsStringAsync(Token)).ShouldContain(field);
        }

        (await database.SnapshotAsync(org.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task A_closed_quote_takes_no_action_but_its_card_is_editable()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Kapalı", "owner:Owner", "asli:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Lojistik");
        var (quote, version) = await org["asli"].SentQuoteAsync(customer.Id);
        version = await org["asli"].CloseAsync(quote, "Lost", "Price", null, version).OkAsync();
        var before = await database.SnapshotAsync(org.Id);

        (await org["asli"].ReviseAsync(quote, 1m, null, version).StatusAsync()).ShouldBe(HttpStatusCode.Conflict);
        (await org["asli"].SendAsync(quote, version).StatusAsync()).ShouldBe(HttpStatusCode.Conflict);
        (await org["asli"].CloseAsync(quote, "Won", null, null, version).StatusAsync()).ShouldBe(HttpStatusCode.Conflict);
        using (var handOver = await org["owner"].Client.PutAsJsonAsync(
            $"/api/quotes/{quote}/responsible", new HandOverRequest(org["owner"].UserId), Token))
        {
            handOver.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        }

        (await database.SnapshotAsync(org.Id)).ShouldBe(before);

        using var edit = await org["asli"].Client.PutAsJsonAsync(
            $"/api/customers/{customer.Id}", new CustomerRequest("Vega Lojistik A.Ş.", null, null), Token);
        edit.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await org["asli"].DetailAsync(quote)).Customer.Name.ShouldBe("Vega Lojistik A.Ş.");
    }
}
