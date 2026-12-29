using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Api;
using SirketKarnesi.Application.Identity;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// Spec 0008, AC-8. Per L-4 (human, 2026-12-27): AC-8's parenthesis covers reads; every Sales action is
/// forbidden on any job, and a Sales read of another person's job is not found.
/// </summary>
public sealed class CollectionAccessTests(DatabaseFixture database)
{
    [Fact]
    public async Task Sales_actions_are_forbidden_on_any_job()
    {
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-12-27T09:00:00Z")));
        var org = await PipelineWorld.CreateAsync(database, api, "Erişim T", "owner:Owner", "mert:Finance", "asli:Sales",
            "ayse:Sales", "deniz:Viewer");
        var (own, ownDetail) = await CollectionTests.JobAsync(org["owner"], responsible: org["asli"].UserId);
        var (other, otherDetail) = await CollectionTests.JobAsync(org["owner"], responsible: org["ayse"].UserId);
        var collected = await org["owner"].CollectAsync(own.Id, ownDetail.Lines[2].Id, ownDetail.Version, "33333.34").ChangedAsync();
        var before = await database.JobSnapshotAsync(org.Id);

        foreach (var who in new[] { "asli", "deniz" })
        {
            foreach (var (job, line, version) in new[] { (own.Id, ownDetail.Lines[0].Id, collected), (other.Id, otherDetail.Lines[0].Id, otherDetail.Version) })
            {
                var member = org[who];
                (await member.CollectAsync(job, line, version, "1").StatusAsync()).ShouldBe(HttpStatusCode.Forbidden, who);
                (await member.PreviewAsync(job, line, "1").StatusAsync()).ShouldBe(HttpStatusCode.Forbidden, who);
                (await member.UndoAsync(job, line, version).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden, who);
                (await member.CompleteAsync(job, version).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden, who);
                (await member.CancelJobAsync(job, version).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden, who);
            }
        }

        // Finance collects (AC-1) but may not undo, complete or cancel.
        (await org["mert"].UndoAsync(own.Id, ownDetail.Lines[2].Id, collected).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden);
        (await org["mert"].CompleteAsync(own.Id, collected).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden);
        (await org["mert"].CancelJobAsync(own.Id, collected).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden);

        var token = org["owner"].Client.DefaultRequestHeaders.Authorization!.Parameter!;
        var altered = token[..^4] + (token[^4] == 'A' ? "B" : "A") + token[^3..];
        // Review 0008, L-5: an expired session too, older than both the frozen and the real clock.
        var frozen = api.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var now = TimeProvider.System.GetUtcNow();
        var expired = api.Services.GetRequiredService<ITokenIssuer>().IssueAccess(org["owner"].UserId, org.Id,
            Domain.Tenancy.Role.Owner, (frozen < now ? frozen : now).AddMinutes(-16)).Token;
        foreach (AuthenticationHeaderValue? header in new AuthenticationHeaderValue?[]
        {
            null, new("Bearer", "not-a-token"), new("Bearer", expired), new("Bearer", altered),
        })
        {
            var client = api.Client("198.18.250.2");
            client.DefaultRequestHeaders.Authorization = header;
            var line = ownDetail.Lines[0].Id;
            (await client.PostAsJsonAsync($"/api/jobs/{own.Id}/lines/{line}/collection",
                new CollectRequest("2026-12-27", "1", null, collected), PipelineWorld.Token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await client.GetAsync($"/api/jobs/{own.Id}/lines/{line}/collection/preview?amount=1&date=2026-12-27", PipelineWorld.Token))
                .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await client.DeleteAsync($"/api/jobs/{own.Id}/lines/{line}/collection?version={collected}", PipelineWorld.Token))
                .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await client.PostAsJsonAsync($"/api/jobs/{own.Id}/complete", new JobVersionRequest(collected), PipelineWorld.Token))
                .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await client.PostAsJsonAsync($"/api/jobs/{own.Id}/cancel", new JobVersionRequest(collected), PipelineWorld.Token))
                .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await database.JobSnapshotAsync(org.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task Sales_reads_another_s_job_as_not_found()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Erişim Okuma", "owner:Owner", "asli:Sales", "ayse:Sales");
        var (own, _) = await CollectionTests.JobAsync(org["owner"], responsible: org["asli"].UserId);
        var (other, _) = await CollectionTests.JobAsync(org["owner"], responsible: org["ayse"].UserId);

        (await org["asli"].Client.GetAsync($"/api/jobs/{own.Id}", PipelineWorld.Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await org["asli"].Client.GetAsync($"/api/jobs/{other.Id}", PipelineWorld.Token)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
