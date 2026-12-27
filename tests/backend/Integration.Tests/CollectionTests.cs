using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Api;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0008, AC-1, AC-2, AC-3, AC-5: collecting, splitting, the date window and undoing.</summary>
public sealed class CollectionTests(DatabaseFixture database)
{
    /// <summary>₺100.000 in 3 installments from October 2026: ₺33.333,33, ₺33.333,33, ₺33.333,34.</summary>
    internal static async Task<(OpenedJobResponse Job, JobDetailResponse Detail)> JobAsync(PipelineMember owner,
        decimal amount = 100_000m, int installments = 3, int startYear = 2026, int startMonth = 10, Guid? responsible = null)
    {
        var customer = await owner.AddCustomerAsync($"Müşteri {Guid.NewGuid():N}"[..20]);
        var job = await owner.OpenDirectAsync(customer.Id, responsible ?? owner.UserId, amount, JobActions.Equal(installments),
            startYear: startYear, startMonth: startMonth).CreatedAsync();
        return (job, await owner.JobAsync(job.Id));
    }

    private static TestApi Api(DatabaseFixture database, string instant = "2026-12-27T09:00:00Z") =>
        new(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock(instant)));

    [Fact]
    public async Task Owner_and_Finance_collect_a_line_in_full()
    {
        await using var api = Api(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Tahsilat", "owner:Owner", "mert:Finance");
        var (job, detail) = await JobAsync(org["owner"]);
        detail.Overdue.ShouldBe(66_666.66m);
        var december = detail.Lines[2];

        var version = await org["owner"].CollectAsync(job.Id, december.Id, detail.Version, "33333.34", "2026-12-20", "  Havale  ")
            .ChangedAsync();
        await org["mert"].CollectAsync(job.Id, detail.Lines[1].Id, version, "33333.33", "2026-12-21").ChangedAsync();

        var after = await org["owner"].JobAsync(job.Id);
        after.Lines.Select(l => (l.Amount, l.State, l.CollectedOn, l.Note)).ShouldBe([
            (33_333.33m, "Pending", null, null),
            (33_333.33m, "Collected", "2026-12-21", null),
            (33_333.34m, "Collected", "2026-12-20", "Havale"),
        ]);
        after.ShouldSatisfyAllConditions(
            d => (d.Job.Collected, d.Job.Remaining, d.Overdue).ShouldBe((66_666.67m, 33_333.33m, 33_333.33m)),
            d => d.Lines[1].Overdue.ShouldBeFalse(),
            d => d.Version.ShouldBe(2),
            d => (d.PendingCount, d.PendingAmount).ShouldBe((1, 33_333.33m)),
            d => (d.Today, d.EarliestCollection).ShouldBe(("2026-12-27", "2025-12-01")));
        var page = await org["mert"].JobsAsync();
        var row = page.Rows.Single(r => r.Id == job.Id);
        (row.Collected, row.Remaining, page.Overdue).ShouldBe((66_666.67m, 33_333.33m, 33_333.33m));
    }

    [Fact]
    public async Task A_partial_collection_splits_the_line()
    {
        await using var api = Api(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Kısmi", "owner:Owner");
        var owner = org["owner"];
        var (job, detail) = await JobAsync(owner);
        var december = detail.Lines[2];

        foreach (var amount in new[] { "0", "-1", "33333.35", "10.001", "1,5", "" })
        {
            (await owner.CollectAsync(job.Id, december.Id, detail.Version, amount).StatusAsync())
                .ShouldBe(HttpStatusCode.BadRequest, amount);
        }

        using (var preview = await owner.PreviewAsync(job.Id, december.Id, "10000"))
        {
            preview.StatusCode.ShouldBe(HttpStatusCode.OK);
            var shown = (await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<CollectionPreviewResponse>(
                preview.Content, PipelineWorld.Token))!;
            shown.ShouldBe(new CollectionPreviewResponse(10_000m, 23_333.34m, 2026, 12));
        }

        var version = await owner.CollectAsync(job.Id, december.Id, detail.Version, "10000").ChangedAsync();
        var after = await owner.JobAsync(job.Id);
        after.Lines.Select(l => (l.Year, l.Month, l.Amount, l.State)).ShouldBe([
            (2026, 10, 33_333.33m, "Pending"),
            (2026, 11, 33_333.33m, "Pending"),
            (2026, 12, 10_000m, "Collected"),
            (2026, 12, 23_333.34m, "Pending"),
        ], "the remainder stays in December, under its collected part");
        after.Lines.Sum(l => l.Amount).ShouldBe(100_000m);

        var rest = after.Lines[3];
        await owner.CollectAsync(job.Id, rest.Id, version, "0.01").ChangedAsync();
        var last = (await owner.JobAsync(job.Id)).Lines.Last();
        (last.Amount, last.State).ShouldBe((23_333.33m, "Pending"));
        var shape = await database.AdminQueryAsync(
            "SELECT DISTINCT tenant_id::text || '/' || job_id::text FROM revenue_lines WHERE job_id = $1", job.Id);
        shape.ShouldBe([$"{org.Id}/{job.Id}"], "every split line keeps the job's organization and job");
        (await owner.JobAsync(job.Id)).Lines.Sum(l => l.Amount).ShouldBe(100_000m);
    }

    [Fact]
    public async Task The_collection_window_follows_the_organization_time_zone()
    {
        // 22:30 UTC on 30 November: 01:30 on 1 December in Istanbul, 17:30 on 30 November in New York.
        await using var api = Api(database, "2026-11-30T22:30:00Z");
        var istanbul = await PipelineWorld.CreateInZoneAsync(database, api, "İstanbul T", "Europe/Istanbul", "owner:Owner");
        var newYork = await PipelineWorld.CreateInZoneAsync(database, api, "New York T", "America/New_York", "owner:Owner");

        async Task<HttpStatusCode[]> Try(PipelineOrg org, params string[] dates)
        {
            var (job, detail) = await JobAsync(org["owner"], 1_000m, 2, 2026, 10);
            var statuses = new List<HttpStatusCode>();
            foreach (var date in dates)
            {
                statuses.Add(await org["owner"].PreviewAsync(job.Id, detail.Lines[0].Id, "1", date).StatusAsync());
            }

            return [.. statuses];
        }

        // Today, tomorrow, the first day 12 months back, the last day of the month before it.
        (await Try(istanbul, "2026-12-01", "2026-12-02", "2025-12-01", "2025-11-30")).ShouldBe(
            [HttpStatusCode.OK, HttpStatusCode.BadRequest, HttpStatusCode.OK, HttpStatusCode.BadRequest]);
        (await Try(newYork, "2026-11-30", "2026-12-01", "2025-11-01", "2025-10-31")).ShouldBe(
            [HttpStatusCode.OK, HttpStatusCode.BadRequest, HttpStatusCode.OK, HttpStatusCode.BadRequest]);
    }

    [Fact]
    public async Task A_collection_counts_in_the_month_of_its_date()
    {
        await using var api = Api(database, "2027-01-05T09:00:00Z");
        var org = await PipelineWorld.CreateAsync(database, api, "Ocak", "owner:Owner");
        var (job, detail) = await JobAsync(org["owner"], 40_000m, 2, 2026, 12);
        var december = detail.Lines[0];

        using (var preview = await org["owner"].PreviewAsync(job.Id, december.Id, "20000", "2027-01-03"))
        {
            var shown = (await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<CollectionPreviewResponse>(
                preview.Content, PipelineWorld.Token))!;
            (shown.CountsInYear, shown.CountsInMonth).ShouldBe((2027, 1));
        }

        await org["owner"].CollectAsync(job.Id, december.Id, detail.Version, "20000", "2027-01-03").ChangedAsync();
        var line = (await org["owner"].JobAsync(job.Id)).Lines[0];
        (line.Year, line.Month, line.CollectedOn).ShouldBe((2026, 12, "2027-01-03"));
    }

    [Fact]
    public async Task Owner_undoes_a_collection()
    {
        await using var api = Api(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Geri Al", "owner:Owner");
        var owner = org["owner"];
        var (job, detail) = await JobAsync(owner);
        var november = detail.Lines[1];
        var version = await owner.CollectAsync(job.Id, november.Id, detail.Version, "33333.33", note: "yanlış").ChangedAsync();

        await owner.UndoAsync(job.Id, november.Id, version).ChangedAsync();
        var after = await owner.JobAsync(job.Id);
        var line = after.Lines[1];
        (line.State, line.CollectedOn, line.Note, line.Overdue, line.DaysLate).ShouldBe(("Pending", null, null, true, 27));
        (after.Job.Collected, after.Job.Remaining, after.Overdue).ShouldBe((0m, 100_000m, 66_666.66m));
    }

    [Fact]
    public async Task Undo_is_refused_on_a_cancelled_job_and_for_other_roles()
    {
        await using var api = Api(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Geri Alma Yok", "owner:Owner", "mert:Finance", "asli:Sales",
            "deniz:Viewer");
        var owner = org["owner"];
        var (job, detail) = await JobAsync(owner, responsible: org["asli"].UserId);
        var line = detail.Lines[0];
        var version = await owner.CollectAsync(job.Id, line.Id, detail.Version, "33333.33").ChangedAsync();
        var before = await database.JobSnapshotAsync(org.Id);

        foreach (var who in new[] { "mert", "asli", "deniz" })
        {
            (await org[who].UndoAsync(job.Id, line.Id, version).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden, who);
        }

        (await database.JobSnapshotAsync(org.Id)).ShouldBe(before);
        version = await owner.CancelJobAsync(job.Id, version).ChangedAsync();
        var cancelled = await database.JobSnapshotAsync(org.Id);
        (await owner.UndoAsync(job.Id, line.Id, version).RefusalAsync()).ShouldBe((HttpStatusCode.Conflict, "state_changed"));
        (await database.JobSnapshotAsync(org.Id)).ShouldBe(cancelled);
    }
}
