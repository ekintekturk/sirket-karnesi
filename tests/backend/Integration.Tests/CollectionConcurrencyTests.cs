using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// Spec 0008, AC-4: two actions on one job at the same moment. The job's row lock orders them; the state
/// and then the version refuse the second, which writes nothing (plan 0008, step 6).
/// </summary>
public sealed class CollectionConcurrencyTests(DatabaseFixture database)
{
    private const int Rounds = 8;

    private TestApi Api() => new(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-12-27T09:00:00Z")));

    [Fact]
    public async Task The_same_line_collected_twice_is_collected_once()
    {
        await using var api = Api();
        var org = await PipelineWorld.CreateAsync(database, api, "Yarış Tahsilat", "owner:Owner", "mert:Finance");
        for (var round = 0; round < Rounds; round++)
        {
            var (job, detail) = await CollectionTests.JobAsync(org["owner"]);
            var line = detail.Lines[0];
            var answers = await Task.WhenAll(
                org["owner"].CollectAsync(job.Id, line.Id, detail.Version, "10000").RefusalAsync(),
                org["mert"].CollectAsync(job.Id, line.Id, detail.Version, "10000").RefusalAsync());

            answers.Order().ToArray().ShouldBe([(HttpStatusCode.OK, null), (HttpStatusCode.Conflict, "line_collected")], $"round {round}");
            var after = await org["owner"].JobAsync(job.Id);
            after.Lines.Count.ShouldBe(4, "one split, not two");
            after.Lines.Sum(l => l.Amount).ShouldBe(100_000m);
        }
    }

    [Fact]
    public async Task A_collection_and_a_cancel_leave_one_outcome()
    {
        await using var api = Api();
        var org = await PipelineWorld.CreateAsync(database, api, "Yarış İptal", "owner:Owner", "mert:Finance");
        for (var round = 0; round < Rounds; round++)
        {
            var (job, detail) = await CollectionTests.JobAsync(org["owner"]);
            var line = detail.Lines[0];
            var answers = await Task.WhenAll(
                org["mert"].CollectAsync(job.Id, line.Id, detail.Version, "33333.33").RefusalAsync(),
                org["owner"].CancelJobAsync(job.Id, detail.Version).RefusalAsync());

            var after = await org["owner"].JobAsync(job.Id);
            if (answers[0].Status == HttpStatusCode.OK)
            {
                answers[1].ShouldBe((HttpStatusCode.Conflict, "state_changed"), $"round {round}: collection first");
                (after.Job.State, after.Lines[0].State).ShouldBe(("Active", "Collected"));
            }
            else
            {
                answers.ShouldBe([(HttpStatusCode.Conflict, "job_cancelled"), (HttpStatusCode.OK, null)], $"round {round}: cancel first");
                (after.Job.State, after.Lines[0].State).ShouldBe(("Cancelled", "Cancelled"));
            }

            after.Lines.Sum(l => l.Amount).ShouldBe(100_000m);
        }
    }

    [Fact]
    public async Task A_complete_and_a_cancel_let_one_through()
    {
        await using var api = Api();
        var org = await PipelineWorld.CreateAsync(database, api, "Yarış Durum", "owner:Owner");
        for (var round = 0; round < Rounds; round++)
        {
            var (job, detail) = await CollectionTests.JobAsync(org["owner"]);
            var answers = await Task.WhenAll(
                org["owner"].CompleteAsync(job.Id, detail.Version).RefusalAsync(),
                org["owner"].CancelJobAsync(job.Id, detail.Version).RefusalAsync());

            answers.Order().ToArray().ShouldBe([(HttpStatusCode.OK, null), (HttpStatusCode.Conflict, "state_changed")], $"round {round}");
            var state = (await org["owner"].JobAsync(job.Id)).Job.State;
            state.ShouldBe(answers[0].Status == HttpStatusCode.OK ? "Completed" : "Cancelled");
        }
    }

    [Fact]
    public async Task A_collection_and_an_undo_of_the_same_line_let_one_through()
    {
        await using var api = Api();
        var org = await PipelineWorld.CreateAsync(database, api, "Yarış Geri Al", "owner:Owner", "mert:Finance");
        for (var round = 0; round < Rounds; round++)
        {
            var (job, detail) = await CollectionTests.JobAsync(org["owner"]);
            var line = detail.Lines[0];
            var collected = await org["owner"].CollectAsync(job.Id, line.Id, detail.Version, "33333.33").ChangedAsync();

            // Finance collects from the older screen (it still shows the line pending) while the Owner undoes.
            var answers = await Task.WhenAll(
                org["mert"].CollectAsync(job.Id, line.Id, detail.Version, "33333.33").RefusalAsync(),
                org["owner"].UndoAsync(job.Id, line.Id, collected).RefusalAsync());

            answers[1].ShouldBe((HttpStatusCode.OK, null), $"round {round}");
            answers[0].Status.ShouldBe(HttpStatusCode.Conflict);
            answers[0].Code.ShouldBeOneOf("line_collected", "state_changed");
            (await org["owner"].JobAsync(job.Id)).Lines[0].State.ShouldBe("Pending");
        }
    }

    [Fact]
    public async Task Each_order_of_a_collection_and_an_undo_gets_its_own_refusal()
    {
        // Plan 0008, round 3 L-1: the stale collection is refused by the line's state when it runs first,
        // by the version when the undo has run.
        await using var api = Api();
        var org = await PipelineWorld.CreateAsync(database, api, "Sıra", "owner:Owner", "mert:Finance");
        var (job, detail) = await CollectionTests.JobAsync(org["owner"]);
        var line = detail.Lines[0];
        var collected = await org["owner"].CollectAsync(job.Id, line.Id, detail.Version, "33333.33").ChangedAsync();

        (await org["mert"].CollectAsync(job.Id, line.Id, detail.Version, "33333.33").RefusalAsync())
            .ShouldBe((HttpStatusCode.Conflict, "line_collected"), "collection first");
        await org["owner"].UndoAsync(job.Id, line.Id, collected).ChangedAsync();
        (await org["mert"].CollectAsync(job.Id, line.Id, detail.Version, "33333.33").RefusalAsync())
            .ShouldBe((HttpStatusCode.Conflict, "state_changed"), "undo first");
    }

    [Fact]
    public async Task A_cancel_from_before_a_partial_collection_cancels_nothing()
    {
        await using var api = Api();
        var org = await PipelineWorld.CreateAsync(database, api, "Eski İptal", "owner:Owner", "mert:Finance");
        var (job, detail) = await CollectionTests.JobAsync(org["owner"]);
        await org["mert"].CollectAsync(job.Id, detail.Lines[0].Id, detail.Version, "10000").ChangedAsync();
        var before = await database.JobSnapshotAsync(org.Id);

        (await org["owner"].CancelJobAsync(job.Id, detail.Version).RefusalAsync())
            .ShouldBe((HttpStatusCode.Conflict, "state_changed"));
        (await database.JobSnapshotAsync(org.Id)).ShouldBe(before);
    }
}
