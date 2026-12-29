using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0007, AC-7 and AC-8.</summary>
public sealed class JobListTests(DatabaseFixture database)
{
    [Fact]
    public async Task Overdue_follows_the_organization_time_zone()
    {
        // 21:30 UTC on 30 November is 00:30 on 1 December in Istanbul and 16:30 on 30 November in New York.
        var clock = QuoteTests.Clock("2026-11-30T21:30:00Z");
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(clock));
        var istanbul = await PipelineWorld.CreateInZoneAsync(database, api, "İstanbul", "Europe/Istanbul", "owner:Owner");
        var newYork = await PipelineWorld.CreateInZoneAsync(database, api, "New York", "America/New_York", "owner:Owner");

        async Task<RevenueLine> November(PipelineOrg org)
        {
            var customer = await org["owner"].AddCustomerAsync("Kuzey Enerji");
            var job = await org["owner"].OpenDirectAsync(customer.Id, org["owner"].UserId, 220_000m, JobActions.OneOff,
                startYear: 2026, startMonth: 11).CreatedAsync();
            var line = (await org["owner"].JobAsync(job.Id)).Lines.Single();
            return new RevenueLine(line.Overdue, line.DaysLate);
        }

        (await November(istanbul)).ShouldBe(new RevenueLine(true, 1), "00:30 on 1 December in Istanbul");
        (await November(newYork)).ShouldBe(new RevenueLine(false, 0), "16:30 on 30 November in New York");
    }

    [Fact]
    public async Task List_and_detail_show_figures_and_lines()
    {
        var clock = QuoteTests.Clock("2026-12-27T09:00:00Z");
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(clock));
        var org = await PipelineWorld.CreateAsync(database, api, "Liste", "owner:Owner", "asli:Sales");
        var owner = org["owner"];
        var customer = await owner.AddCustomerAsync("Vega Liman İşletmesi");
        var quote = await org["asli"].WonQuoteAsync(customer.Id, 1_100_000m);
        var fromQuote = await owner.OpenFromQuoteAsync(quote, JobActions.Equal(5), "Liman Otomasyon Projesi", 2026, 9).CreatedAsync();
        var direct = await owner.OpenDirectAsync(customer.Id, owner.UserId, 150_000m, JobActions.Monthly(25_000m, 2027, 6),
            startYear: 2027, startMonth: 1).CreatedAsync();

        var page = await owner.JobsAsync();
        page.ShouldSatisfyAllConditions(
            p => p.Rows.Select(r => r.Id).ShouldBe([direct.Id, fromQuote.Id], "newest first"),
            p => (p.ActiveTotal, p.ActiveCount).ShouldBe((1_250_000m, 2)),
            p => p.PlannedThisMonth.ShouldBe(220_000m),
            p => p.Overdue.ShouldBe(660_000m),
            p => (p.Page, p.PageSize, p.TotalRows).ShouldBe((1, 50, 2)));
        var row = page.Rows.Single(r => r.Id == fromQuote.Id);
        (row.QuoteNumber, row.Collected, row.Remaining, row.ResponsibleName.Length > 0).ShouldBe(
            ((await owner.DetailAsync(quote)).Quote.Number, 0m, 1_100_000m, true));
        page.Rows.Single(r => r.Id == direct.Id).QuoteNumber.ShouldBeNull();

        (await owner.JobsAsync($"?responsible={org["asli"].UserId}")).Rows.Select(r => r.Id).ShouldBe([fromQuote.Id]);

        var detail = await owner.JobAsync(fromQuote.Id);
        detail.ShouldSatisfyAllConditions(
            d => (d.StartYear, d.StartMonth, d.Template, d.Installments).ShouldBe((2026, 9, "EqualInstallments", (int?)5)),
            d => d.Lines.Select(l => (l.Overdue, l.DaysLate)).ShouldBe([(true, 88), (true, 57), (true, 27), (false, 0), (false, 0)]),
            d => d.Overdue.ShouldBe(660_000m),
            d => (d.QuarterYear, d.Quarter, d.QuarterPlanned).ShouldBe((2026, 4, 660_000m)));
    }

    [Fact]
    public async Task The_list_pages_by_fifty()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Sayfa", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Kuzey Enerji");
        for (var i = 0; i < 51; i++)
        {
            await org["owner"].OpenDirectAsync(customer.Id, org["owner"].UserId).CreatedAsync();
        }

        (await org["owner"].JobsAsync()).Rows.Count.ShouldBe(50);
        (await org["owner"].JobsAsync("?page=2")).Rows.Single().Number.ShouldBe("İŞ-0001");
    }

    private sealed record RevenueLine(bool Overdue, int DaysLate);

    [Fact]
    public async Task Header_figures_follow_line_and_job_states()
    {
        // Spec 0008, R8, G3, plan M-3: active total counts AKTİF jobs; this month's planned keeps collected lines and
        // leaves out cancelled ones; overdue counts pending lines of ended months on active and completed jobs.
        var clock = QuoteTests.Clock("2026-12-27T09:00:00Z");
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(clock));
        var org = await PipelineWorld.CreateAsync(database, api, "Başlık Durumları", "owner:Owner");
        var owner = org["owner"];

        var (active, a) = await CollectionTests.JobAsync(owner, 90_000m, 3, 2026, 11); // Nov, Dec, Jan × ₺30.000
        await owner.CollectAsync(active.Id, a.Lines[1].Id, a.Version, "30000").ChangedAsync();
        var (completed, b) = await CollectionTests.JobAsync(owner, 50_000m, 2, 2026, 9); // Sep, Oct × ₺25.000
        await owner.CompleteAsync(completed.Id, b.Version).ChangedAsync();
        var (cancelled, c) = await CollectionTests.JobAsync(owner, 40_000m, 2, 2026, 11); // Nov, Dec × ₺20.000
        var version = await owner.CollectAsync(cancelled.Id, c.Lines[0].Id, c.Version, "20000").ChangedAsync();
        await owner.CancelJobAsync(cancelled.Id, version).ChangedAsync();

        var page = await owner.JobsAsync();
        page.ShouldSatisfyAllConditions(
            p => (p.ActiveTotal, p.ActiveCount).ShouldBe((90_000m, 1)),
            p => p.PlannedThisMonth.ShouldBe(30_000m, "A's collected December line; C's cancelled December line is out"),
            p => p.Overdue.ShouldBe(80_000m, "A's November and B's September and October"));
        page.Rows.Select(r => (r.Id, r.State, r.Collected, r.Remaining)).OrderBy(r => r.Id).ShouldBe(new[]
        {
            (active.Id, "Active", 30_000m, 60_000m),
            (completed.Id, "Completed", 0m, 50_000m),
            (cancelled.Id, "Cancelled", 20_000m, 0m),
        }.OrderBy(r => r.Id));
        (await owner.JobAsync(cancelled.Id)).QuarterPlanned.ShouldBe(20_000m, "the cancelled December line is out of Q4");
    }
}

