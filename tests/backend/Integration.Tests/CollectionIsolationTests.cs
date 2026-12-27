using System.Net;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0008, AC-9 and AC-11 (sensitive area: tenant isolation).</summary>
public sealed class CollectionIsolationTests(DatabaseFixture database)
{
    [Fact]
    public async Task Foreign_ids_are_not_found_on_every_action()
    {
        await using var api = new TestApi(database);
        var ours = await PipelineWorld.CreateAsync(database, api, "Bizim İzolasyon", "owner:Owner", "mert:Finance");
        var theirs = await PipelineWorld.CreateAsync(database, api, "Onların İzolasyon", "owner:Owner");
        var (foreign, foreignDetail) = await CollectionTests.JobAsync(theirs["owner"]);
        var collected = await theirs["owner"].CollectAsync(foreign.Id, foreignDetail.Lines[1].Id, foreignDetail.Version, "1")
            .ChangedAsync();
        var (own, ownDetail) = await CollectionTests.JobAsync(ours["owner"]);
        var theirsBefore = await database.JobSnapshotAsync(theirs.Id);
        var oursBefore = await database.JobSnapshotAsync(ours.Id);
        var unknown = Guid.CreateVersion7();

        async Task<string> Answers(Guid job, Guid line, Guid collectedLine)
        {
            var o = ours["owner"];
            var statuses = new[]
            {
                (await o.CollectAsync(job, line, collected, "1").RefusalAsync()).Status,
                (await ours["mert"].CollectAsync(job, line, collected, "1").RefusalAsync()).Status,
                (await o.PreviewAsync(job, line, "1").RefusalAsync()).Status,
                (await o.UndoAsync(job, collectedLine, collected).RefusalAsync()).Status,
                (await o.CompleteAsync(job, collected).RefusalAsync()).Status,
                (await o.CancelJobAsync(job, collected).RefusalAsync()).Status,
                (await o.Client.GetAsync($"/api/jobs/{job}", PipelineWorld.Token)).StatusCode,
            };
            return string.Join(",", statuses);
        }

        var forForeign = await Answers(foreign.Id, foreignDetail.Lines[0].Id, foreignDetail.Lines[1].Id);
        var forUnknown = await Answers(unknown, unknown, unknown);
        forForeign.ShouldBe(forUnknown);
        forForeign.Split(',').ShouldAllBe(s => s == nameof(HttpStatusCode.NotFound));

        // Our job with their line in the address: the line is of another job (and organization).
        (await ours["owner"].CollectAsync(own.Id, foreignDetail.Lines[0].Id, ownDetail.Version, "1").StatusAsync())
            .ShouldBe(HttpStatusCode.NotFound);
        // Review 0008, L-5: the same for the preview, and for undo on their collected line.
        (await ours["owner"].PreviewAsync(own.Id, foreignDetail.Lines[0].Id, "1").StatusAsync())
            .ShouldBe(HttpStatusCode.NotFound);
        (await ours["owner"].UndoAsync(own.Id, foreignDetail.Lines[1].Id, ownDetail.Version).StatusAsync())
            .ShouldBe(HttpStatusCode.NotFound);
        (await database.JobSnapshotAsync(theirs.Id)).ShouldBe(theirsBefore);
        (await database.JobSnapshotAsync(ours.Id)).ShouldBe(oursBefore);
    }

    [Fact]
    public async Task A_line_of_another_job_in_the_address_is_not_found()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Başka İş Satırı", "owner:Owner");
        var (first, firstDetail) = await CollectionTests.JobAsync(org["owner"]);
        var (_, secondDetail) = await CollectionTests.JobAsync(org["owner"]);
        var before = await database.JobSnapshotAsync(org.Id);

        (await org["owner"].CollectAsync(first.Id, secondDetail.Lines[0].Id, firstDetail.Version, "1").StatusAsync())
            .ShouldBe(HttpStatusCode.NotFound);
        (await org["owner"].PreviewAsync(first.Id, secondDetail.Lines[0].Id, "1").StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
        (await org["owner"].UndoAsync(first.Id, secondDetail.Lines[0].Id, firstDetail.Version).StatusAsync())
            .ShouldBe(HttpStatusCode.NotFound);
        (await database.JobSnapshotAsync(org.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task A_hidden_or_unknown_job_reads_the_same()
    {
        // AC-11: unknown, another organization's, and (for Sales) another person's job give one answer.
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Gizli İş", "owner:Owner", "asli:Sales", "ayse:Sales");
        var other = await PipelineWorld.CreateAsync(database, api, "Gizli Başka", "owner:Owner");
        var (foreign, _) = await CollectionTests.JobAsync(other["owner"]);
        var (ayses, _) = await CollectionTests.JobAsync(org["owner"], responsible: org["ayse"].UserId);

        async Task<(HttpStatusCode, string)> Read(PipelineMember member, Guid id)
        {
            using var response = await member.Client.GetAsync($"/api/jobs/{id}", PipelineWorld.Token);
            var body = await response.Content.ReadAsStringAsync(PipelineWorld.Token);
            return (response.StatusCode, System.Text.RegularExpressions.Regex.Replace(body, "\"traceId\":\"[^\"]*\"", ""));
        }

        var unknown = await Read(org["asli"], Guid.CreateVersion7());
        unknown.Item1.ShouldBe(HttpStatusCode.NotFound);
        (await Read(org["asli"], foreign.Id)).ShouldBe(unknown);
        (await Read(org["asli"], ayses.Id)).ShouldBe(unknown);
    }
}
