using System.Net;
using System.Net.Http.Json;
using Shouldly;
using SirketKarnesi.Api;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0006: the three actions over HTTP, as the pipeline page sends them.</summary>
internal static class QuoteActions
{
    public static async Task<QuoteDetailResponse> DetailAsync(this PipelineMember member, Guid quoteId)
    {
        using var response = await member.Client.GetAsync($"/api/quotes/{quoteId}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<QuoteDetailResponse>(Token))!;
    }

    public static Task<HttpResponseMessage> ReviseAsync(
        this PipelineMember member, Guid quoteId, decimal amount, string? scopeNote, int version) =>
        member.Client.PostAsJsonAsync($"/api/quotes/{quoteId}/revisions", new ReviseRequest(amount, scopeNote, version), Token);

    public static Task<HttpResponseMessage> SendAsync(this PipelineMember member, Guid quoteId, int version) =>
        member.Client.PostAsJsonAsync($"/api/quotes/{quoteId}/send", new SendRequest(version), Token);

    public static Task<HttpResponseMessage> CloseAsync(
        this PipelineMember member, Guid quoteId, string outcome, string? reason, string? note, int version) =>
        member.Client.PostAsJsonAsync($"/api/quotes/{quoteId}/close", new CloseRequest(outcome, reason, note, version), Token);

    /// <summary>Asserts success and gives the new version.</summary>
    public static async Task<int> OkAsync(this Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        return (await response.Content.ReadFromJsonAsync<QuoteChangedResponse>(Token))!.Version;
    }

    public static async Task<HttpStatusCode> StatusAsync(this Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        return response.StatusCode;
    }

    /// <summary>A quote opened and sent: GÖNDERİLDİ at R0, with its version.</summary>
    public static async Task<(Guid Id, int Version)> SentQuoteAsync(this PipelineMember member, Guid customerId, decimal amount = 395_000m)
    {
        var quote = await member.OpenQuoteAsync(customerId, amount);
        var version = await member.SendAsync(quote.Id, 0).OkAsync();
        return (quote.Id, version);
    }
}
