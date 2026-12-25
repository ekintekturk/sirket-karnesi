using System.Net;
using System.Net.Http.Json;
using Shouldly;
using SirketKarnesi.Api;
using Xunit;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0005, R3 and AC-3: the light customer card.</summary>
public sealed class CustomerTests(DatabaseFixture database)
{
    [Fact]
    public async Task A_duplicate_name_is_refused_and_the_existing_card_offered()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Müşteri Mükerrer", "owner:Owner", "asli:Sales");
        var vega = await org["owner"].AddCustomerAsync("Vega Lojistik A.Ş.", "Kerem Aydın", "lojistik");

        foreach (var name in new[] { "VEGA LOJİSTİK A.Ş.", "  vega   lojistik a.ş. ", "Vega\tLojistik A.Ş." })
        {
            using var response = await org["asli"].Client.PostAsJsonAsync("/api/customers", new CustomerRequest(name, null, null), Token);
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict, name);
            var offered = (await response.Content.ReadFromJsonAsync<CustomerResponse>(Token))!;
            (offered.Id, offered.Name, offered.Contact).ShouldBe((vega.Id, "Vega Lojistik A.Ş.", "Kerem Aydın"));
            offered.Tags.ShouldBe(["lojistik"]);
        }

        (await database.AdminQueryAsync("SELECT count(*)::text FROM customers WHERE tenant_id = $1", org.Id)).ShouldBe(["1"]);
    }

    [Fact]
    public async Task The_name_is_kept_as_typed()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Müşteri Yazım", "owner:Owner");

        var card = await org["owner"].AddCustomerAsync("  Doruk  GIDA ", " 0212 555 01 41 ", " gıda ", "İzmir");

        card.Name.ShouldBe("Doruk  GIDA");
        card.Contact.ShouldBe("0212 555 01 41");
        card.Tags.ShouldBe(["gıda", "İzmir"]);
        (await database.AdminQueryAsync("SELECT normalized_name FROM customers WHERE id = $1", card.Id)).ShouldBe(["doruk gıda"]);
    }

    [Fact]
    public async Task The_same_name_is_accepted_in_another_organization()
    {
        await using var api = new TestApi(database);
        var a = await CreateAsync(database, api, "Müşteri A", "owner:Owner");
        var b = await CreateAsync(database, api, "Müşteri B", "owner:Owner");

        await a["owner"].AddCustomerAsync("Kuzey Enerji");
        await b["owner"].AddCustomerAsync("Kuzey Enerji");
    }

    [Fact]
    public async Task Search_matches_part_of_the_name_with_turkish_case()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Müşteri Arama", "owner:Owner", "murat:Finance");
        await org["owner"].AddCustomerAsync("İstanbul Isı Sistemleri");
        await org["owner"].AddCustomerAsync("Ilık Su Ltd.");
        await org["owner"].AddCustomerAsync("Atlas Tekstil");
        for (var i = 0; i < 12; i++)
        {
            await org["owner"].AddCustomerAsync($"Seri Müşteri {i:D2}");
        }

        async Task<List<string>> Find(string term) =>
            [.. (await org["murat"].Client.GetFromJsonAsync<List<CustomerResponse>>($"/api/customers?search={Uri.EscapeDataString(term)}", Token))!
                .Select(c => c.Name)];

        (await Find("istanbul")).ShouldBe(["İstanbul Isı Sistemleri"]);
        (await Find("ISI")).ShouldBe(["İstanbul Isı Sistemleri"]);
        (await Find("ılık")).ShouldBe(["Ilık Su Ltd."]);
        (await Find("teks")).ShouldBe(["Atlas Tekstil"]);
        (await Find("%")).ShouldBeEmpty();
        (await Find("seri müşteri")).Count.ShouldBe(10);
    }

    [Fact]
    public async Task An_edit_shows_on_every_quote()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Müşteri Düzenle", "owner:Owner", "asli:Sales");
        var card = await org["owner"].AddCustomerAsync("Vega");
        var first = await org["asli"].OpenQuoteAsync(card.Id);
        var second = await org["owner"].OpenQuoteAsync(card.Id, responsible: org["asli"].UserId);

        using var edited = await org["asli"].Client.PutAsJsonAsync($"/api/customers/{card.Id}",
            new CustomerRequest("Vega Lojistik", "Kerem Aydın", ["lojistik"]), Token);
        edited.StatusCode.ShouldBe(HttpStatusCode.OK);

        foreach (var quote in new[] { first, second })
        {
            var detail = (await org["owner"].Client.GetFromJsonAsync<QuoteDetailResponse>($"/api/quotes/{quote.Id}", Token))!;
            (detail.Customer.Id, detail.Customer.Name, detail.Customer.Contact).ShouldBe((card.Id, "Vega Lojistik", "Kerem Aydın"));
            detail.Customer.Tags.ShouldBe(["lojistik"]);
            detail.Quote.CustomerName.ShouldBe("Vega Lojistik");
        }
    }

    [Fact]
    public async Task An_edit_to_a_taken_name_is_refused()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Müşteri Çakışma", "owner:Owner");
        var vega = await org["owner"].AddCustomerAsync("Vega");
        var doruk = await org["owner"].AddCustomerAsync("Doruk");

        using var response = await org["owner"].Client.PutAsJsonAsync($"/api/customers/{doruk.Id}", new CustomerRequest("VEGA", null, null), Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<CustomerResponse>(Token))!.Id.ShouldBe(vega.Id);
        (await database.AdminQueryAsync("SELECT name FROM customers WHERE id = $1", doruk.Id)).ShouldBe(["Doruk"]);
    }
}
