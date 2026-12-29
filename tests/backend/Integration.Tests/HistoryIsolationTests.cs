using System.Net;
using Shouldly;
using Xunit;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0012, AC-8: B's ids on A's history requests answer exactly like missing ones; no entry crosses over.</summary>
public sealed class HistoryIsolationTests(DatabaseFixture database)
{
    [Fact]
    public async Task Foreign_ids_are_not_found_and_entries_stay_in_their_organization()
    {
        await using var api = new TestApi(database);
        var a = await CreateAsync(database, api, "Geçmiş A", "owner:Owner");
        var b = await CreateAsync(database, api, "Geçmiş B", "owner:Owner");
        var bCustomer = await b["owner"].AddCustomerAsync("Gizli Müşteri B");
        var (bQuote, _) = await b["owner"].SentQuoteAsync(bCustomer.Id);
        var bJob = await b["owner"].OpenDirectAsync(bCustomer.Id, b["owner"].UserId, title: "Gizli İş B").CreatedAsync();
        var aCustomer = await a["owner"].AddCustomerAsync("Kuzey Enerji");
        var (aQuote, _) = await a["owner"].SentQuoteAsync(aCustomer.Id);
        var bEntry = Guid.Parse((await database.AdminQueryAsync(
            "SELECT id::text FROM event_entries WHERE quote_id = $1", bQuote)).Single());

        foreach (var (name, foreign, missing) in new (string, Func<Task<HttpResponseMessage>>, Func<Task<HttpResponseMessage>>)[]
        {
            ("quote", () => a["owner"].QuoteHistoryAsync(bQuote), () => a["owner"].QuoteHistoryAsync(Guid.CreateVersion7())),
            ("job", () => a["owner"].JobHistoryAsync(bJob.Id), () => a["owner"].JobHistoryAsync(Guid.CreateVersion7())),
        })
        {
            using var refused = await foreign();
            using var absent = await missing();
            refused.StatusCode.ShouldBe(HttpStatusCode.NotFound, name);
            (await refused.ProblemTextAsync()).ShouldBe(await absent.ProblemTextAsync(), name);
            (await refused.Content.ReadAsStringAsync(Token)).ShouldNotContain("Gizli");
        }

        // A's own history, also when paged from B's entry id: only A's entries.
        var own = await a["owner"].QuoteHistoryAsync(aQuote).HistoryAsync();
        var paged = await a["owner"].QuoteHistoryAsync(aQuote, bEntry).HistoryAsync();
        own.Entries.Concat(paged.Entries).ShouldAllBe(e => e.ActorName == "owner" && e.Kind == "QuoteSent");
        own.Entries.Count.ShouldBe(1);
        (await database.AdminQueryAsync(
            "SELECT count(*)::text FROM event_entries e JOIN organizations o ON o.id = e.tenant_id WHERE e.tenant_id <> "
            + "COALESCE((SELECT tenant_id FROM jobs WHERE id = e.job_id), (SELECT tenant_id FROM quotes WHERE id = e.quote_id))"))
            .ShouldBe(["0"]);
    }
}
