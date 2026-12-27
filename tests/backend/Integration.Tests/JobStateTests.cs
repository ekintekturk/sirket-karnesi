using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0008, AC-6 and AC-7: completing and cancelling a job.</summary>
public sealed class JobStateTests(DatabaseFixture database)
{
    private TestApi Api() => new(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-12-27T09:00:00Z")));

    [Fact]
    public async Task Owner_completes_a_job()
    {
        await using var api = Api();
        var org = await PipelineWorld.CreateAsync(database, api, "Tamamla", "owner:Owner");
        var owner = org["owner"];
        var (job, detail) = await CollectionTests.JobAsync(owner);

        var version = await owner.CompleteAsync(job.Id, detail.Version).ChangedAsync();
        var after = await owner.JobAsync(job.Id);
        (after.Job.State, after.Overdue).ShouldBe(("Completed", 66_666.66m), "pending lines stay overdue");
        (await owner.JobsAsync()).Overdue.ShouldBe(66_666.66m, "a completed job's overdue lines count in the header");

        version = await owner.CollectAsync(job.Id, after.Lines[0].Id, version, "33333.33").ChangedAsync();
        (await owner.CompleteAsync(job.Id, version).RefusalAsync()).ShouldBe((HttpStatusCode.Conflict, "state_changed"));
        version = await owner.CancelJobAsync(job.Id, version).ChangedAsync();
        (await owner.CompleteAsync(job.Id, version).RefusalAsync()).ShouldBe((HttpStatusCode.Conflict, "state_changed"));
    }

    [Fact]
    public async Task Cancel_cancels_pending_lines_and_keeps_collected()
    {
        await using var api = Api();
        var org = await PipelineWorld.CreateAsync(database, api, "İptal", "owner:Owner");
        var owner = org["owner"];
        var (job, detail) = await CollectionTests.JobAsync(owner);
        var version = await owner.CollectAsync(job.Id, detail.Lines[2].Id, detail.Version, "10000").ChangedAsync();

        var seen = await owner.JobAsync(job.Id);
        (seen.PendingCount, seen.PendingAmount).ShouldBe((3, 90_000m), "what the confirmation names");
        version = await owner.CancelJobAsync(job.Id, version).ChangedAsync();

        var after = await owner.JobAsync(job.Id);
        after.Lines.Select(l => (l.Amount, l.State)).ShouldBe([
            (33_333.33m, "Cancelled"), (33_333.33m, "Cancelled"), (10_000m, "Collected"), (23_333.34m, "Cancelled"),
        ]);
        after.ShouldSatisfyAllConditions(
            d => d.Job.State.ShouldBe("Cancelled"),
            d => (d.Job.Collected, d.Job.Remaining, d.Overdue).ShouldBe((10_000m, 0m, 0m)),
            d => d.Lines.ShouldAllBe(l => !l.Overdue),
            d => (d.PendingCount, d.PendingAmount).ShouldBe((0, 0m)));
        after.Lines.Sum(l => l.Amount).ShouldBe(100_000m);

        var before = await database.JobSnapshotAsync(org.Id);
        (await owner.CollectAsync(job.Id, after.Lines[0].Id, version, "1").RefusalAsync())
            .ShouldBe((HttpStatusCode.Conflict, "job_cancelled"));
        (await owner.CancelJobAsync(job.Id, version).RefusalAsync()).ShouldBe((HttpStatusCode.Conflict, "state_changed"));
        (await database.JobSnapshotAsync(org.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task A_job_with_nothing_pending_can_still_be_cancelled()
    {
        await using var api = Api();
        var org = await PipelineWorld.CreateAsync(database, api, "Boş İptal", "owner:Owner");
        var owner = org["owner"];
        var (job, detail) = await CollectionTests.JobAsync(owner, 1_000m, 2);
        var version = detail.Version;
        foreach (var line in detail.Lines)
        {
            version = await owner.CollectAsync(job.Id, line.Id, version, "500").ChangedAsync();
        }

        var seen = await owner.JobAsync(job.Id);
        (seen.PendingCount, seen.PendingAmount).ShouldBe((0, 0m));
        await owner.CancelJobAsync(job.Id, version).ChangedAsync();
        (await owner.JobAsync(job.Id)).Lines.ShouldAllBe(l => l.State == "Collected");
    }
}
