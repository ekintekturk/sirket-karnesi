using System.Net;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0006, AC-3.</summary>
public sealed class QuoteSendingTests(DatabaseFixture database)
{
    [Fact]
    public async Task Send_moves_draft_and_revising_to_sent()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Gönder", "asli:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Lojistik");
        var quote = await org["asli"].OpenQuoteAsync(customer.Id);

        var version = await org["asli"].SendAsync(quote.Id, 0).OkAsync();
        (await org["asli"].DetailAsync(quote.Id)).Quote.State.ShouldBe("Sent");
        version = await org["asli"].ReviseAsync(quote.Id, 1_000m, null, version).OkAsync();
        (await org["asli"].DetailAsync(quote.Id)).Quote.State.ShouldBe("Revising");
        await org["asli"].SendAsync(quote.Id, version).OkAsync();
        (await org["asli"].DetailAsync(quote.Id)).Quote.State.ShouldBe("Sent");
    }

    [Fact]
    public async Task Send_is_refused_on_sent_or_closed()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Gönder Ret", "asli:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Lojistik");
        var (sent, version) = await org["asli"].SentQuoteAsync(customer.Id);
        var before = await database.SnapshotAsync(org.Id);

        (await org["asli"].SendAsync(sent, version).StatusAsync()).ShouldBe(HttpStatusCode.Conflict);
        (await database.SnapshotAsync(org.Id)).ShouldBe(before);

        version = await org["asli"].CloseAsync(sent, "Won", null, null, version).OkAsync();
        before = await database.SnapshotAsync(org.Id);
        (await org["asli"].SendAsync(sent, version).StatusAsync()).ShouldBe(HttpStatusCode.Conflict);
        (await database.SnapshotAsync(org.Id)).ShouldBe(before);
    }
}
