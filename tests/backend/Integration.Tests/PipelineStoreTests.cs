using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Api;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.QuotePipeline;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.QuotePipeline;
using SirketKarnesi.Infrastructure.Persistence;
using Xunit;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0005: the store inside one tenant scope, where a failure rolls the whole request back.</summary>
public sealed class PipelineStoreTests(DatabaseFixture database)
{
    /// <summary>AC-2 (R2, no gaps): the counter is raised, then the database refuses the quote; nothing stays.</summary>
    [Fact]
    public async Task A_refused_quote_after_the_counter_was_raised_leaves_no_gap()
    {
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-06-01T09:00:00Z")));
        var a = await CreateAsync(database, api, "Sayaç Geri A", "owner:Owner");
        var b = await CreateAsync(database, api, "Sayaç Geri B", "owner:Owner");
        var foreign = await b["owner"].AddCustomerAsync("Başka Kurumun Müşterisi");

        var outcome = await InScopeAsync(a.Id, async store =>
        {
            var number = await store.NextNumberAsync(2026, Token);
            number.ToString().ShouldBe("TKF-2026-0001");
            var (quote, r0) = Quote.Open(Guid.CreateVersion7(), a.Id, number, foreign.Id, "Teklif", 1000m, null,
                a["owner"].UserId, a["owner"].UserId, new DateOnly(2026, 6, 1), DateTimeOffset.UnixEpoch);
            var saved = await store.AddQuoteAsync(quote, r0, Token);
            return Result<QuoteSave>.Failure(new Error("not_found", saved.ToString()));
        });

        outcome.Error!.Message.ShouldBe(nameof(QuoteSave.ReferenceNotFound));
        (await database.AdminQueryAsync("SELECT count(*)::text FROM quote_number_counters WHERE tenant_id = $1", a.Id)).ShouldBe(["0"]);
        (await database.AdminQueryAsync("SELECT count(*)::text FROM quotes WHERE tenant_id = $1", a.Id)).ShouldBe(["0"]);
        var customer = await a["owner"].AddCustomerAsync("Vega");
        (await a["owner"].OpenQuoteAsync(customer.Id)).Number.ShouldBe("TKF-2026-0001");
    }

    /// <summary>T18 investigation (review L-7): after a refused SaveChanges, can the same scope still read?</summary>
    [Fact]
    public async Task The_scope_can_still_read_after_a_refused_save()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Kaydetme Sonrası", "owner:Owner");
        await org["owner"].AddCustomerAsync("Vega Lojistik");

        var count = await InScopeAsync(org.Id, async (IServiceProvider services) =>
        {
            var db = services.GetRequiredService<AppDbContext>();
            db.Customers.Add(new Customer(Guid.CreateVersion7(), org.Id, "VEGA LOJİSTİK", null, []));
            await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Token));
            db.ChangeTracker.Clear();
            return Result<int>.Success(await db.Customers.CountAsync(Token));
        });

        count.Value.ShouldBe(1);
    }

    [Fact]
    public async Task A_null_tag_is_not_a_server_error()
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, "Boş Etiket", "owner:Owner");

        using var response = await org["owner"].Client.PostAsync("/api/customers",
            new StringContent("""{"name":"Vega","contact":null,"tags":[null," lojistik "]}""", System.Text.Encoding.UTF8, "application/json"),
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        (await response.Content.ReadFromJsonAsync<CustomerResponse>(Token))!.Tags.ShouldBe(["lojistik"]);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("100001")]
    [InlineData("2147483647")]
    public async Task A_page_out_of_range_is_refused(string page)
    {
        await using var api = new TestApi(database);
        var org = await CreateAsync(database, api, $"Sayfa {page}", "owner:Owner");

        using var response = await org["owner"].Client.GetAsync($"/api/quotes?state=all&page={page}", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private Task<Result<T>> InScopeAsync<T>(Guid tenantId, Func<IPipelineStore, Task<Result<T>>> work) =>
        InScopeAsync(tenantId, (IServiceProvider services) => work(services.GetRequiredService<IPipelineStore>()));

    private async Task<Result<T>> InScopeAsync<T>(Guid tenantId, Func<IServiceProvider, Task<Result<T>>> work)
    {
        await using var services = database.Services();
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ITenantScope>()
            .ExecuteAsync(tenantId, _ => work(scope.ServiceProvider), Token);
    }
}
