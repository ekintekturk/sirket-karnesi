using System.Net;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0006, AC-9: B's quote on every new action of A answers exactly like a missing one.</summary>
public sealed class QuoteActionIsolationTests(DatabaseFixture database)
{
    [Fact]
    public async Task Foreign_ids_are_not_found_on_every_action()
    {
        await using var api = new TestApi(database);
        var a = await PipelineWorld.CreateAsync(database, api, "Eylem A", "owner:Owner");
        var b = await PipelineWorld.CreateAsync(database, api, "Eylem B", "owner:Owner");
        var bCustomer = await b["owner"].AddCustomerAsync("Gizli Müşteri B");
        var (bQuote, bVersion) = await b["owner"].SentQuoteAsync(bCustomer.Id);
        var before = await database.SnapshotAsync(b.Id);

        foreach (var (name, send) in new (string, Func<Guid, Task<HttpResponseMessage>>)[]
        {
            ("revise", id => a["owner"].ReviseAsync(id, 1_000m, null, bVersion)),
            ("send", id => a["owner"].SendAsync(id, bVersion)),
            ("close", id => a["owner"].CloseAsync(id, "Won", null, null, bVersion)),
        })
        {
            using var foreign = await send(bQuote);
            using var missing = await send(Guid.CreateVersion7());
            foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound, name);
            (await foreign.ProblemTextAsync()).ShouldBe(await missing.ProblemTextAsync(), name);
            (await foreign.Content.ReadAsStringAsync(PipelineWorld.Token)).ShouldNotContain("Gizli");
        }

        (await database.SnapshotAsync(b.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task Foreign_closings_stay_out_of_the_figures()
    {
        await using var api = new TestApi(database);
        var a = await PipelineWorld.CreateAsync(database, api, "Oran A", "owner:Owner");
        var b = await PipelineWorld.CreateAsync(database, api, "Oran B", "owner:Owner");
        var customer = await b["owner"].AddCustomerAsync("Vega Lojistik");
        var (quote, version) = await b["owner"].SentQuoteAsync(customer.Id);
        await b["owner"].CloseAsync(quote, "Won", null, null, version).OkAsync();

        var figures = (await a["owner"].ListAsync()).Figures;
        (figures.Won, figures.Lost, figures.WinRateByCount).ShouldBe((0, 0, (decimal?)null));
        (await b["owner"].ListAsync()).Figures.Won.ShouldBe(1);
    }
}
