using System.Net;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0006, AC-6: actions racing on one quote; the row lock and the version decide.</summary>
public sealed class QuoteConcurrencyTests(DatabaseFixture database)
{
    [Fact]
    public async Task Parallel_revision_and_closing_let_one_through()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Yarış", "owner:Owner", "asli:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Lojistik");

        for (var round = 0; round < 10; round++)
        {
            var (quote, version) = await org["asli"].SentQuoteAsync(customer.Id);

            var statuses = await Task.WhenAll(
                org["asli"].ReviseAsync(quote, 1_000m + round, null, version).StatusAsync(),
                org["owner"].CloseAsync(quote, "Won", null, null, version).StatusAsync());

            statuses.Order().ToArray().ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], $"round {round}");
            var detail = await org["owner"].DetailAsync(quote);
            if (statuses[0] == HttpStatusCode.OK)
            {
                (detail.Quote.State, detail.Revisions.Count).ShouldBe(("Revising", 2));
            }
            else
            {
                (detail.Quote.State, detail.Revisions.Count).ShouldBe(("Won", 1));
            }
        }
    }

    [Fact]
    public async Task Parallel_revisions_never_share_a_number()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Yarış Revizyon", "owner:Owner", "asli:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Lojistik");
        var (quote, version) = await org["asli"].SentQuoteAsync(customer.Id);

        var statuses = await Task.WhenAll(Enumerable.Range(1, 8).Select(i =>
            (i % 2 == 0 ? org["asli"] : org["owner"]).ReviseAsync(quote, 1_000m + i, null, version).StatusAsync()));

        statuses.Count(s => s == HttpStatusCode.OK).ShouldBe(1);
        statuses.Count(s => s == HttpStatusCode.Conflict).ShouldBe(7);
        var numbers = await database.AdminQueryAsync(
            "SELECT revision_no::text FROM quote_revisions WHERE quote_id = $1 ORDER BY revision_no", quote);
        numbers.ShouldBe(["0", "1"]);
    }

    [Fact]
    public async Task A_stale_version_is_a_conflict()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Eski Sürüm", "owner:Owner", "asli:Sales", "ayse:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Lojistik");
        var (quote, seen) = await org["asli"].SentQuoteAsync(customer.Id);
        await org["owner"].ReviseAsync(quote, 2_000m, null, seen).OkAsync();
        var before = await database.SnapshotAsync(org.Id);

        using var late = await org["asli"].ReviseAsync(quote, 3_000m, null, seen);
        late.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await org["asli"].SendAsync(quote, seen).StatusAsync()).ShouldBe(HttpStatusCode.Conflict);
        (await org["asli"].CloseAsync(quote, "Lost", "Price", null, seen).StatusAsync()).ShouldBe(HttpStatusCode.Conflict);
        (await database.SnapshotAsync(org.Id)).ShouldBe(before);
    }
}
