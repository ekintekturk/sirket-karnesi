using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0006, AC-1.</summary>
public sealed class QuoteRevisionTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_revision_adds_the_next_number_and_keeps_the_earlier_ones()
    {
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-12-26T21:30:00Z")));
        var org = await PipelineWorld.CreateAsync(database, api, "Revizyon", "owner:Owner", "asli:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Lojistik");
        var draft = await org["asli"].OpenQuoteAsync(customer.Id);

        var v1 = await org["asli"].ReviseAsync(draft.Id, 380_000m, "45 gün teslim", 0).OkAsync();
        var afterDraft = await org["asli"].DetailAsync(draft.Id);
        afterDraft.Quote.State.ShouldBe("Draft");
        afterDraft.Quote.CurrentRevision.ShouldBe(1);
        afterDraft.Quote.Amount.ShouldBe(380_000m);
        afterDraft.Version.ShouldBe(v1);
        afterDraft.Revisions.Select(r => (r.RevisionNo, r.Amount, r.ScopeNote)).ShouldBe(
            [(0, 395_000m, "60 gün teslim"), (1, 380_000m, "45 gün teslim")]);
        afterDraft.Revisions[1].CreatedOn.ShouldBe(new DateOnly(2026, 12, 27), "the day in Istanbul, not in UTC");

        var (sent, version) = await org["owner"].SentQuoteAsync(customer.Id);
        version = await org["owner"].ReviseAsync(sent, 390_000m, "60 gün teslim", version).OkAsync();
        (await org["owner"].DetailAsync(sent)).Quote.State.ShouldBe("Revising");
        await org["owner"].ReviseAsync(sent, 385_000m, null, version).OkAsync();
        var revising = await org["owner"].DetailAsync(sent);
        revising.Quote.State.ShouldBe("Revising");
        revising.Revisions.Select(r => r.RevisionNo).ShouldBe([0, 1, 2]);

        var list = await org["owner"].ListAsync();
        list.Rows.Single(r => r.Id == sent).Amount.ShouldBe(385_000m);
        list.OpenTotal.ShouldBe(380_000m + 385_000m);
    }

    [Fact]
    public async Task An_unchanged_or_invalid_revision_saves_nothing()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Revizyon Hata", "asli:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Lojistik");
        var quote = await org["asli"].OpenQuoteAsync(customer.Id);
        var before = await database.SnapshotAsync(org.Id);

        foreach (var (amount, note, field) in new (decimal, string?, string)[]
        {
            (395_000m, "60 gün teslim", "amount"), (395_000m, " 60 gün teslim ", "amount"), (0m, "x", "amount"),
            (-1m, "x", "amount"), (1.5m, "x", "amount"), (1_000_000_000_000m, "x", "amount"),
            (1m, new string('n', 2001), "scopeNote"),
        })
        {
            using var response = await org["asli"].ReviseAsync(quote.Id, amount, note, 0);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"{amount} {note?.Length}");
            (await response.Content.ReadAsStringAsync(Token)).ShouldContain(field);
        }

        (await database.SnapshotAsync(org.Id)).ShouldBe(before);
    }
}
