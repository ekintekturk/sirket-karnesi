using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Shouldly;
using SirketKarnesi.Api;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// Spec 0005, AC-9 (database part): row-level security does not apply to foreign key checks, so the
/// composite (tenant_id, id) keys must refuse a row of A that points at a row of B. Run as the
/// application's own account, past the application's filters.
/// </summary>
public sealed class QuotePipelineIsolationTests(DatabaseFixture database)
{
    private const string InsertCustomer =
        "INSERT INTO customers (id, tenant_id, name, normalized_name, tags) VALUES ($1, $2, 'Müşteri', $3, '{}')";

    private const string InsertQuote =
        """
        INSERT INTO quotes (id, tenant_id, number, year, sequence, customer_id, title, state, amount,
            current_revision, responsible_user_id, created_by_user_id, opened_on, created_at)
        VALUES ($1, $2, $3, 2026, 1, $4, 'Teklif', 'Draft', 1000, 0, $5, $5, DATE '2026-12-25', now())
        """;

    private const string InsertRevision =
        """
        INSERT INTO quote_revisions (id, tenant_id, quote_id, revision_no, amount, created_on, created_at, created_by_user_id)
        VALUES ($1, $2, $3, 0, 1000, DATE '2026-12-25', now(), $4)
        """;

    [Fact]
    public async Task A_quote_cannot_point_at_a_foreign_customer()
    {
        var (a, b) = await TwoTenantsAsync();
        var foreignCustomer = await AddCustomerAsync(b);
        var before = await database.SnapshotAsync(b.Tenant.Id);

        var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(a.Tenant.Id, c =>
            c.RunAsync(InsertQuote, Guid.CreateVersion7(), a.Tenant.Id, "TKF-2026-0001", foreignCustomer, a.UserId)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
        (await database.SnapshotAsync(b.Tenant.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task A_quote_cannot_name_a_foreign_user_as_responsible()
    {
        var (a, b) = await TwoTenantsAsync();
        var customer = await AddCustomerAsync(a);

        var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(a.Tenant.Id, c =>
            c.RunAsync(InsertQuote, Guid.CreateVersion7(), a.Tenant.Id, "TKF-2026-0001", customer, b.UserId)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task A_revision_cannot_point_at_a_foreign_quote()
    {
        var (a, b) = await TwoTenantsAsync();
        var foreignQuote = await AddQuoteAsync(b);

        var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(a.Tenant.Id, c =>
            c.RunAsync(InsertRevision, Guid.CreateVersion7(), a.Tenant.Id, foreignQuote, a.UserId)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    [Fact]
    public async Task The_same_references_work_inside_one_tenant()
    {
        var (a, _) = await TwoTenantsAsync();
        var quote = await AddQuoteAsync(a);

        (await database.AsRuntimeAsync(a.Tenant.Id, c =>
            c.RunAsync(InsertRevision, Guid.CreateVersion7(), a.Tenant.Id, quote, a.UserId))).ShouldBe(1);
    }

    [Theory]
    [InlineData("UPDATE quote_revisions SET amount = 1")]
    [InlineData("DELETE FROM quote_revisions")]
    public async Task Revisions_cannot_be_changed_or_deleted(string sql)
    {
        var (a, _) = await TwoTenantsAsync();
        var quote = await AddQuoteAsync(a);
        await database.AsRuntimeAsync(a.Tenant.Id, c =>
            c.RunAsync(InsertRevision, Guid.CreateVersion7(), a.Tenant.Id, quote, a.UserId));

        var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(a.Tenant.Id, c => c.RunAsync(sql)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Theory]
    [InlineData("UPDATE customers SET name = 'changed' WHERE tenant_id = $1")]
    [InlineData("UPDATE quotes SET title = 'changed' WHERE tenant_id = $1")]
    [InlineData("UPDATE quote_number_counters SET last_sequence = 99 WHERE tenant_id = $1")]
    public async Task Another_tenants_rows_are_not_reached(string sql)
    {
        var (a, b) = await TwoTenantsAsync();
        await AddQuoteAsync(b);
        await database.AsRuntimeAsync(b.Tenant.Id, c =>
            c.RunAsync("INSERT INTO quote_number_counters (tenant_id, year, last_sequence) VALUES ($1, 2026, 1)", b.Tenant.Id));
        var before = await database.SnapshotAsync(b.Tenant.Id);

        (await database.AsRuntimeAsync(a.Tenant.Id, c => c.RunAsync(sql, b.Tenant.Id))).ShouldBe(0);
        (await database.SnapshotAsync(b.Tenant.Id)).ShouldBe(before);
    }

    /// <summary>AC-9: B's ids on every operation of A answer exactly like ids that do not exist.</summary>
    [Fact]
    public async Task Foreign_ids_are_not_found_on_every_endpoint()
    {
        await using var api = new TestApi(database);
        var a = await PipelineWorld.CreateAsync(database, api, "İzolasyon A", "owner:Owner");
        var b = await PipelineWorld.CreateAsync(database, api, "İzolasyon B", "owner:Owner", "asli:Sales");
        var bCustomer = await b["owner"].AddCustomerAsync("Gizli Müşteri B");
        var bQuote = await b["owner"].OpenQuoteAsync(bCustomer.Id);
        var aCustomer = await a["owner"].AddCustomerAsync("Vega A");
        var aQuote = await a["owner"].OpenQuoteAsync(aCustomer.Id);
        var before = await database.SnapshotAsync(b.Id);
        var missing = Guid.CreateVersion7();

        IEnumerable<(string Name, Func<Guid, HttpRequestMessage> Request)> operations =
        [
            ("read quote", id => new(HttpMethod.Get, $"/api/quotes/{id}")),
            ("edit customer", id => new(HttpMethod.Put, $"/api/customers/{id}") { Content = JsonContent.Create(new CustomerRequest("Ele geçti", null, null)) }),
            ("open for customer", id => new(HttpMethod.Post, "/api/quotes") { Content = JsonContent.Create(new OpenQuoteRequest(id, "T", 1000m, null, null)) }),
            ("hand over quote", id => new(HttpMethod.Put, $"/api/quotes/{id}/responsible") { Content = JsonContent.Create(new HandOverRequest(a["owner"].UserId)) }),
            ("hand over to user", id => new(HttpMethod.Put, $"/api/quotes/{aQuote.Id}/responsible") { Content = JsonContent.Create(new HandOverRequest(id)) }),
            ("open for user", id => new(HttpMethod.Post, "/api/quotes") { Content = JsonContent.Create(new OpenQuoteRequest(aCustomer.Id, "T", 1000m, null, id)) }),
        ];
        var foreignIds = new Dictionary<string, Guid>
        {
            ["read quote"] = bQuote.Id,
            ["edit customer"] = bCustomer.Id,
            ["open for customer"] = bCustomer.Id,
            ["hand over quote"] = bQuote.Id,
            ["hand over to user"] = b["asli"].UserId,
            ["open for user"] = b["asli"].UserId,
        };

        foreach (var (name, request) in operations)
        {
            using var foreign = await a["owner"].Client.SendAsync(request(foreignIds[name]), PipelineWorld.Token);
            using var absent = await a["owner"].Client.SendAsync(request(missing), PipelineWorld.Token);
            foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound, name);
            absent.StatusCode.ShouldBe(HttpStatusCode.NotFound, name);
            var text = await foreign.ProblemTextAsync();
            text.ShouldBe(await absent.ProblemTextAsync(), name);
            text.ShouldNotContain("Gizli");
        }

        (await database.SnapshotAsync(b.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task Nothing_foreign_in_list_header_or_search()
    {
        await using var api = new TestApi(database);
        var a = await PipelineWorld.CreateAsync(database, api, "Görünmez A", "owner:Owner");
        var b = await PipelineWorld.CreateAsync(database, api, "Görünmez B", "owner:Owner");
        var bCustomer = await b["owner"].AddCustomerAsync("Ortak Ad Gizli");
        await b["owner"].OpenQuoteAsync(bCustomer.Id, 900_000m);

        var page = await a["owner"].ListAsync("?state=all");
        (page.Rows.Count, page.OpenTotal, page.OpenCount, page.TotalRows).ShouldBe((0, 0m, 0, 0));
        (await a["owner"].Client.GetFromJsonAsync<List<CustomerResponse>>("/api/customers?search=gizli", PipelineWorld.Token))!
            .ShouldBeEmpty();
        (await a["owner"].Client.GetFromJsonAsync<List<PersonResponse>>("/api/quotes/responsibles", PipelineWorld.Token))!
            .Select(p => p.Id).ShouldBe([a["owner"].UserId]);

        await a["owner"].AddCustomerAsync("Ortak Ad Gizli"); // the same name is free in A
    }

    private sealed record Member(TestTenant Tenant, Guid UserId);

    private async Task<(Member A, Member B)> TwoTenantsAsync()
    {
        async Task<Member> One(string name)
        {
            var tenant = await database.CreateTenantAsync(name);
            var user = await database.AdminQueryAsync("SELECT id::text FROM users WHERE tenant_id = $1", tenant.Id);
            return new Member(tenant, Guid.Parse(user.Single()));
        }

        return (await One("Teklif A"), await One("Teklif B"));
    }

    private async Task<Guid> AddCustomerAsync(Member member)
    {
        var id = Guid.CreateVersion7();
        await database.AsRuntimeAsync(member.Tenant.Id, c => c.RunAsync(InsertCustomer, id, member.Tenant.Id, $"müşteri {id:N}"));
        return id;
    }

    private async Task<Guid> AddQuoteAsync(Member member)
    {
        var customer = await AddCustomerAsync(member);
        var id = Guid.CreateVersion7();
        await database.AsRuntimeAsync(member.Tenant.Id, c =>
            c.RunAsync(InsertQuote, id, member.Tenant.Id, $"TKF-2026-{Random.Shared.Next(1, 9999):D4}", customer, member.UserId));
        return id;
    }
}
