using System.Net;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0007, AC-10: B's ids on every job request of A answer exactly like missing ones.</summary>
public sealed class JobIsolationTests(DatabaseFixture database)
{
    [Fact]
    public async Task Foreign_ids_are_not_found_on_every_job_request()
    {
        await using var api = new TestApi(database);
        var a = await PipelineWorld.CreateAsync(database, api, "İş A", "owner:Owner");
        var b = await PipelineWorld.CreateAsync(database, api, "İş B", "owner:Owner");
        var bCustomer = await b["owner"].AddCustomerAsync("Gizli Müşteri B");
        var bJob = await b["owner"].OpenDirectAsync(bCustomer.Id, b["owner"].UserId, title: "Gizli İş B").CreatedAsync();
        var aCustomer = await a["owner"].AddCustomerAsync("Kuzey Enerji");
        var beforeA = await database.JobSnapshotAsync(a.Id);
        var beforeB = await database.JobSnapshotAsync(b.Id);

        foreach (var (name, send) in new (string, Func<Guid, Task<HttpResponseMessage>>)[]
        {
            ("detail", id => a["owner"].Client.GetAsync($"/api/jobs/{id}", PipelineWorld.Token)),
            ("direct with B's customer", id => a["owner"].OpenDirectAsync(id, a["owner"].UserId)),
            ("direct with B's user", id => a["owner"].OpenDirectAsync(aCustomer.Id, id)),
        })
        {
            var foreignId = name switch { "detail" => bJob.Id, "direct with B's customer" => bCustomer.Id, _ => b["owner"].UserId };
            using var foreign = await send(foreignId);
            using var missing = await send(Guid.CreateVersion7());
            foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound, name);
            (await foreign.ProblemTextAsync()).ShouldBe(await missing.ProblemTextAsync(), name);
            (await foreign.Content.ReadAsStringAsync(PipelineWorld.Token)).ShouldNotContain("Gizli");
        }

        (await a["owner"].JobsAsync()).Rows.ShouldBeEmpty();
        (await database.JobSnapshotAsync(a.Id)).ShouldBe(beforeA);
        (await database.JobSnapshotAsync(b.Id)).ShouldBe(beforeB);
    }

    [Fact]
    public async Task A_foreign_won_quote_opens_nothing()
    {
        await using var api = new TestApi(database);
        var a = await PipelineWorld.CreateAsync(database, api, "Teklif A", "owner:Owner");
        var b = await PipelineWorld.CreateAsync(database, api, "Teklif B", "owner:Owner");
        var bCustomer = await b["owner"].AddCustomerAsync("Gizli Müşteri B");
        var bQuote = await b["owner"].WonQuoteAsync(bCustomer.Id);
        var beforeA = await database.JobSnapshotAsync(a.Id);
        var beforeB = await database.JobSnapshotAsync(b.Id);

        using var foreign = await a["owner"].OpenFromQuoteAsync(bQuote, JobActions.OneOff);
        using var missing = await a["owner"].OpenFromQuoteAsync(Guid.CreateVersion7(), JobActions.OneOff);

        foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await foreign.ProblemTextAsync()).ShouldBe(await missing.ProblemTextAsync());
        (await database.JobSnapshotAsync(a.Id)).ShouldBe(beforeA);
        (await database.JobSnapshotAsync(b.Id)).ShouldBe(beforeB);
        (await b["owner"].OpenFromQuoteAsync(bQuote, JobActions.OneOff).StatusAsync()).ShouldBe(HttpStatusCode.Created);
    }
}
