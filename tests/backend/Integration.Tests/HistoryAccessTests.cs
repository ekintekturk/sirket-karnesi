using System.Net;
using Shouldly;
using Xunit;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// Spec 0012, AC-7 (R7): the Owner reads every history; Finance the jobs'; Sales its own quotes' only, never a
/// job's; Viewer none. A job or quote the user cannot see stays not found.
/// </summary>
public sealed class HistoryAccessTests(DatabaseFixture database)
{
    private static readonly string[] Team = ["owner:Owner", "asli:Sales", "kerem:Sales", "murat:Finance", "deniz:Viewer"];

    [Fact]
    public async Task Each_role_reads_the_histories_its_role_allows()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Geçmiş Erişim", Team);
        var customer = await org["owner"].AddCustomerAsync("Vega");
        var aslisQuote = await org["asli"].OpenQuoteAsync(customer.Id);
        var aslisJob = await org["owner"].OpenDirectAsync(customer.Id, org["asli"].UserId).CreatedAsync();

        foreach (var (member, quote, job) in new[]
        {
            ("owner", HttpStatusCode.OK, HttpStatusCode.OK),
            ("murat", HttpStatusCode.Forbidden, HttpStatusCode.OK),
            ("asli", HttpStatusCode.OK, HttpStatusCode.Forbidden),
            ("kerem", HttpStatusCode.NotFound, HttpStatusCode.NotFound),
            ("deniz", HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
        })
        {
            (await org[member].QuoteHistoryAsync(aslisQuote.Id).StatusAsync()).ShouldBe(quote, $"{member} quote");
            (await org[member].JobHistoryAsync(aslisJob.Id).StatusAsync()).ShouldBe(job, $"{member} job");
        }
    }

    [Fact]
    public async Task A_missing_id_is_not_found_and_no_token_is_unauthorized()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Geçmiş Yok", "owner:Owner");
        (await org["owner"].QuoteHistoryAsync(Guid.CreateVersion7()).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
        (await org["owner"].JobHistoryAsync(Guid.CreateVersion7()).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);

        using var anonymous = api.Client("198.18.250.1");
        using var quote = await anonymous.GetAsync($"/api/quotes/{Guid.CreateVersion7()}/history", Token);
        using var job = await anonymous.GetAsync($"/api/jobs/{Guid.CreateVersion7()}/history", Token);
        (quote.StatusCode, job.StatusCode).ShouldBe((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized));
    }
}
