using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Application.Identity;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0006, AC-8 and AC-11.</summary>
public sealed class QuoteActionAccessTests(DatabaseFixture database)
{
    private static IEnumerable<(string Name, Func<PipelineMember, Task<HttpResponseMessage>> Send)> Actions(Guid quote, int version) =>
    [
        ("revise", m => m.ReviseAsync(quote, 1_000m, null, version)),
        ("send", m => m.SendAsync(quote, version)),
        ("close", m => m.CloseAsync(quote, "Lost", "Price", null, version)),
    ];

    [Fact]
    public async Task Sales_cannot_act_on_another_salespersons_quote()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Satış Eylem", "asli:Sales", "kerem:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Lojistik");
        var quote = await org["asli"].OpenQuoteAsync(customer.Id);
        var before = await database.SnapshotAsync(org.Id);

        foreach (var (name, send) in Actions(quote.Id, 0))
        {
            using var foreign = await send(org["kerem"]);
            using var missing = await Actions(Guid.CreateVersion7(), 0).Single(a => a.Name == name).Send(org["kerem"]);
            foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound, name);
            (await foreign.ProblemTextAsync()).ShouldBe(await missing.ProblemTextAsync(), name);
        }

        (await database.SnapshotAsync(org.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task Finance_and_viewer_are_refused_every_action()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Finans Eylem", "owner:Owner", "murat:Finance", "deniz:Viewer");
        var customer = await org["owner"].AddCustomerAsync("Vega Lojistik");
        var (quote, version) = await org["owner"].SentQuoteAsync(customer.Id);
        var before = await database.SnapshotAsync(org.Id);

        foreach (var who in new[] { "murat", "deniz" })
        {
            foreach (var (name, send) in Actions(quote, version))
            {
                using var response = await send(org[who]);
                response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, $"{who} {name}");
            }
        }

        (await database.SnapshotAsync(org.Id)).ShouldBe(before);
        var seen = await org["murat"].DetailAsync(quote);
        seen.Quote.State.ShouldBe("Sent");
        (await org["murat"].ListAsync()).Figures.ShouldNotBeNull();
    }

    [Fact]
    public async Task No_or_bad_token_changes_nothing()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Oturumsuz Eylem", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Vega Lojistik");
        var (quote, version) = await org["owner"].SentQuoteAsync(customer.Id);
        var before = await database.SnapshotAsync(org.Id);
        var valid = org["owner"].Client.DefaultRequestHeaders.Authorization!.Parameter!;
        var tokens = api.Services.GetRequiredService<ITokenIssuer>();
        var expired = tokens.IssueAccess(org["owner"].UserId, org.Id, Domain.Tenancy.Role.Owner,
            TimeProvider.System.GetUtcNow().AddMinutes(-16)).Token;
        var parts = valid.Split('.');
        parts[2] = new string(parts[2].Reverse().ToArray());
        var altered = string.Join('.', parts);

        foreach (var header in new AuthenticationHeaderValue?[]
        {
            null, new("Bearer", "bozuk.jeton.degeri"), new("Bearer", expired), new("Bearer", altered),
        })
        {
            var stranger = new PipelineMember(Guid.Empty, Domain.Tenancy.Role.Owner, "x@ornek.test", api.Client("198.18.250.1"));
            stranger.Client.DefaultRequestHeaders.Authorization = header;
            foreach (var (name, send) in Actions(quote, version))
            {
                using var response = await send(stranger);
                response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, name);
            }
        }

        (await database.SnapshotAsync(org.Id)).ShouldBe(before);
    }
}
