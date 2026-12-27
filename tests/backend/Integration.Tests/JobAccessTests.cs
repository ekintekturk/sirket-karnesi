using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0007, AC-3 (roles) and AC-9.</summary>
public sealed class JobAccessTests(DatabaseFixture database)
{
    [Fact]
    public async Task Sales_sees_only_its_own_jobs()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Satış İş", "owner:Owner", "asli:Sales", "kerem:Sales");
        var customer = await org["owner"].AddCustomerAsync("Vega Lojistik");
        var asli = await org["owner"].OpenDirectAsync(customer.Id, org["asli"].UserId).CreatedAsync();
        var kerem = await org["owner"].OpenDirectAsync(customer.Id, org["kerem"].UserId).CreatedAsync();

        (await org["asli"].JobsAsync()).Rows.Select(r => r.Id).ShouldBe([asli.Id]);
        (await org["asli"].JobsAsync($"?responsible={org["kerem"].UserId}")).Rows.Select(r => r.Id).ShouldBe([asli.Id]);
        using var foreign = await org["asli"].Client.GetAsync($"/api/jobs/{kerem.Id}", PipelineWorld.Token);
        using var missing = await org["asli"].Client.GetAsync($"/api/jobs/{Guid.CreateVersion7()}", PipelineWorld.Token);
        foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await foreign.ProblemTextAsync()).ShouldBe(await missing.ProblemTextAsync());
    }

    [Fact]
    public async Task Finance_reads_but_cannot_open()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Finans İş", "owner:Owner", "asli:Sales", "murat:Finance");
        var customer = await org["owner"].AddCustomerAsync("Vega Lojistik");
        var job = await org["owner"].OpenDirectAsync(customer.Id, org["asli"].UserId).CreatedAsync();
        var quote = await org["owner"].WonQuoteAsync(customer.Id);
        var before = await database.JobSnapshotAsync(org.Id);

        (await org["murat"].JobsAsync()).Rows.Select(r => r.Id).ShouldBe([job.Id]);
        (await org["murat"].JobAsync(job.Id)).Job.Id.ShouldBe(job.Id);
        foreach (var who in new[] { "murat", "asli" })
        {
            (await org[who].OpenFromQuoteAsync(quote, JobActions.OneOff).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden, who);
            (await org[who].OpenDirectAsync(customer.Id, org["owner"].UserId).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden, who);
        }

        (await database.JobSnapshotAsync(org.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task Other_roles_cannot_open_a_job()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Rol İş", "owner:Owner", "asli:Sales", "murat:Finance", "deniz:Viewer");
        var customer = await org["owner"].AddCustomerAsync("Vega Lojistik");
        var quote = await org["owner"].WonQuoteAsync(customer.Id);
        var before = await database.JobSnapshotAsync(org.Id);

        foreach (var who in new[] { "asli", "murat", "deniz" })
        {
            (await org[who].OpenFromQuoteAsync(quote, JobActions.OneOff).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden, who);
            (await org[who].OpenDirectAsync(customer.Id, org["asli"].UserId).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden, who);
        }

        (await database.JobSnapshotAsync(org.Id)).ShouldBe(before);
        (await org["owner"].OpenFromQuoteAsync(quote, JobActions.OneOff).StatusAsync()).ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Viewer_and_bad_tokens_are_refused()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Görüntüleyici İş", "owner:Owner", "deniz:Viewer");
        var customer = await org["owner"].AddCustomerAsync("Vega Lojistik");
        var job = await org["owner"].OpenDirectAsync(customer.Id, org["owner"].UserId).CreatedAsync();
        var quote = await org["owner"].WonQuoteAsync(customer.Id);
        var before = await database.JobSnapshotAsync(org.Id);

        foreach (var path in new[] { "/api/jobs", $"/api/jobs/{job.Id}" })
        {
            using var response = await org["deniz"].Client.GetAsync(path, PipelineWorld.Token);
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, path);
        }

        (await org["deniz"].OpenFromQuoteAsync(quote, JobActions.OneOff).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden);
        (await org["deniz"].OpenDirectAsync(customer.Id, org["owner"].UserId).StatusAsync()).ShouldBe(HttpStatusCode.Forbidden);

        var token = org["owner"].Client.DefaultRequestHeaders.Authorization!.Parameter!;
        var altered = token[..^4] + (token[^4] == 'A' ? "B" : "A") + token[^3..];
        foreach (AuthenticationHeaderValue? header in new AuthenticationHeaderValue?[] { null, new("Bearer", "not-a-token"), new("Bearer", altered) })
        {
            var client = api.Client("198.18.250.1");
            client.DefaultRequestHeaders.Authorization = header;
            (await client.GetAsync("/api/jobs", PipelineWorld.Token)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await client.PostAsJsonAsync($"/api/quotes/{quote}/job",
                new SirketKarnesi.Api.OpenJobFromQuoteRequest("x", 2026, 12, JobActions.OneOff), PipelineWorld.Token)).StatusCode
                .ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await database.JobSnapshotAsync(org.Id)).ShouldBe(before);
    }
}
