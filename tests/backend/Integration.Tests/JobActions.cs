using System.Net;
using System.Net.Http.Json;
using Shouldly;
using SirketKarnesi.Api;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0007: the job requests over HTTP, as the pages send them.</summary>
internal static class JobActions
{
    public static readonly TemplateRequest OneOff = new("OneOff", null, null, null, null);

    public static TemplateRequest Equal(int n) => new("EqualInstallments", n, null, null, null);

    public static TemplateRequest Monthly(decimal amount, int endYear, int endMonth) =>
        new("MonthlyRecurring", null, amount, endYear, endMonth);

    public static Task<HttpResponseMessage> OpenFromQuoteAsync(this PipelineMember member, Guid quoteId,
        TemplateRequest? template = null, string title = "Depo Otomasyon Sistemi", int startYear = 2026, int startMonth = 12) =>
        member.Client.PostAsJsonAsync($"/api/quotes/{quoteId}/job",
            new OpenJobFromQuoteRequest(title, startYear, startMonth, template ?? Equal(5)), Token);

    public static Task<HttpResponseMessage> OpenDirectAsync(this PipelineMember member, Guid customerId, Guid responsible,
        decimal amount = 100_000m, TemplateRequest? template = null, string title = "Aylık Bakım Desteği", int startYear = 2026,
        int startMonth = 12) =>
        member.Client.PostAsJsonAsync("/api/jobs",
            new OpenJobRequest(customerId, title, amount, responsible, startYear, startMonth, template ?? OneOff), Token);

    public static async Task<OpenedJobResponse> CreatedAsync(this Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<OpenedJobResponse>(Token))!;
    }

    public static async Task<JobDetailResponse> JobAsync(this PipelineMember member, Guid jobId)
    {
        using var response = await member.Client.GetAsync($"/api/jobs/{jobId}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<JobDetailResponse>(Token))!;
    }

    public static async Task<JobPageResponse> JobsAsync(this PipelineMember member, string query = "")
    {
        using var response = await member.Client.GetAsync($"/api/jobs{query}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<JobPageResponse>(Token))!;
    }

    /// <summary>A won quote: opened, sent and closed as Kazanıldı by its owner.</summary>
    public static async Task<Guid> WonQuoteAsync(this PipelineMember member, Guid customerId, decimal amount = 1_100_000m)
    {
        var (quote, version) = await member.SentQuoteAsync(customerId, amount);
        await member.CloseAsync(quote, "Won", null, null, version).OkAsync();
        return quote;
    }

    /// <summary>The tenant's rows, the job tables included (the shipped snapshot predates them).</summary>
    public static async Task<string> JobSnapshotAsync(this DatabaseFixture database, Guid tenantId) =>
        await database.SnapshotAsync(tenantId) + "\n" + string.Join("\n", await database.AdminQueryAsync(
            """
            SELECT j::text FROM jobs j WHERE j.tenant_id = $1
            UNION ALL SELECT l::text FROM revenue_lines l WHERE l.tenant_id = $1
            UNION ALL SELECT n::text FROM job_number_counters n WHERE n.tenant_id = $1 ORDER BY 1
            """, tenantId));
}
