using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0007, AC-5.</summary>
public sealed class JobNumberingTests(DatabaseFixture database)
{
    [Fact]
    public async Task Jobs_opened_at_once_get_consecutive_numbers()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Numara", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Kuzey Enerji");

        var opened = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            org["owner"].OpenDirectAsync(customer.Id, org["owner"].UserId).CreatedAsync()));

        opened.Select(o => o.Number).Order(StringComparer.Ordinal)
            .ShouldBe(Enumerable.Range(1, 20).Select(n => $"İŞ-{n:D4}"));
        (await database.AdminQueryAsync("SELECT number FROM jobs WHERE tenant_id = $1 ORDER BY number", org.Id))
            .ShouldBe(Enumerable.Range(1, 20).Select(n => $"JOB-{n:D4}"));
    }

    [Fact]
    public async Task Organizations_count_separately()
    {
        await using var api = new TestApi(database);
        var a = await PipelineWorld.CreateAsync(database, api, "Numara A", "owner:Owner");
        var b = await PipelineWorld.CreateAsync(database, api, "Numara B", "owner:Owner");
        var ca = await a["owner"].AddCustomerAsync("Kuzey Enerji");
        var cb = await b["owner"].AddCustomerAsync("Kuzey Enerji");

        (await a["owner"].OpenDirectAsync(ca.Id, a["owner"].UserId).CreatedAsync()).Number.ShouldBe("İŞ-0001");
        (await a["owner"].OpenDirectAsync(ca.Id, a["owner"].UserId).CreatedAsync()).Number.ShouldBe("İŞ-0002");
        (await b["owner"].OpenDirectAsync(cb.Id, b["owner"].UserId).CreatedAsync()).Number.ShouldBe("İŞ-0001");
    }
}
