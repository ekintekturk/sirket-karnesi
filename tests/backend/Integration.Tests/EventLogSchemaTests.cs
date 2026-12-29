using Npgsql;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// Spec 0012, AC-5 and AC-8 held by the database: an entry can be added and read, never changed or deleted,
/// and refers to a job, quote, line and user of its own organization only. Run as the application's
/// account, past the application's checks.
/// </summary>
public sealed class EventLogSchemaTests(DatabaseFixture database)
{
    private const string InsertEntry =
        """
        INSERT INTO event_entries (id, tenant_id, kind, actor_user_id, at, job_id, quote_id, line_id, "values")
        VALUES ($1, $2, $3, $4, now(), $5, $6, $7, '{}'::jsonb)
        """;

    [Fact]
    public async Task The_application_adds_and_reads_an_entry_but_cannot_change_or_delete_one()
    {
        var w = await WorldAsync();
        (await database.AsRuntimeAsync(w.Tenant, c =>
            c.RunAsync(InsertEntry, Guid.CreateVersion7(), w.Tenant, "JobOpened", w.User, w.Job, DBNull.Value, DBNull.Value)))
            .ShouldBe(1);
        (await database.AsRuntimeAsync(w.Tenant, c => c.RowsAsync("SELECT kind FROM event_entries"))).ShouldBe(["JobOpened"]);

        foreach (var statement in new[]
        {
            "UPDATE event_entries SET kind = 'JobCompleted'", "UPDATE event_entries SET \"values\" = '{}'::jsonb",
            "UPDATE event_entries SET tenant_id = id", "DELETE FROM event_entries", "TRUNCATE event_entries",
        })
        {
            var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(w.Tenant, c => c.RunAsync(statement)));
            refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege, statement);
        }
    }

    [Fact]
    public async Task The_application_may_only_read_and_add_entries()
    {
        var granted = await database.AdminQueryAsync(
            """
            SELECT privilege_type FROM information_schema.table_privileges
            WHERE grantee = 'app_runtime' AND table_name = 'event_entries' ORDER BY 1
            """);
        granted.ShouldBe(["INSERT", "SELECT"]);
        (await database.AdminQueryAsync(
            """
            SELECT column_name FROM information_schema.column_privileges
            WHERE grantee = 'app_runtime' AND table_name = 'event_entries' AND privilege_type = 'UPDATE'
            """)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_entry_refers_to_a_job_quote_line_and_user_of_its_own_organization_only()
    {
        var own = await WorldAsync();
        var foreign = await WorldAsync();

        foreach (var (actor, job, quote, line) in new[]
        {
            (foreign.User, (object)own.Job, (object)DBNull.Value, (object)DBNull.Value),
            (own.User, foreign.Job, DBNull.Value, DBNull.Value),
            (own.User, DBNull.Value, foreign.Quote, DBNull.Value),
            (own.User, own.Job, DBNull.Value, foreign.Line),
        })
        {
            var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(own.Tenant, c =>
                c.RunAsync(InsertEntry, Guid.CreateVersion7(), own.Tenant, "LineCollected", actor, job, quote, line)));
            refused.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
        }

        var otherTenant = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(own.Tenant, c =>
            c.RunAsync(InsertEntry, Guid.CreateVersion7(), foreign.Tenant, "JobOpened", foreign.User, foreign.Job, DBNull.Value,
                DBNull.Value)));
        otherTenant.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task An_entry_has_a_known_kind_and_exactly_one_subject()
    {
        var w = await WorldAsync();
        foreach (var (kind, job, quote, line) in new[]
        {
            ("Renamed", (object)w.Job, (object)DBNull.Value, (object)DBNull.Value),
            ("JobOpened", DBNull.Value, DBNull.Value, DBNull.Value),
            ("JobOpened", w.Job, w.Quote, DBNull.Value),
            ("QuoteSent", DBNull.Value, w.Quote, w.Line),
        })
        {
            var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(w.Tenant, c =>
                c.RunAsync(InsertEntry, Guid.CreateVersion7(), w.Tenant, kind, w.User, job, quote, line)));
            refused.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation, kind);
        }
    }

    private async Task<(Guid Tenant, Guid User, Guid Quote, Guid Job, Guid Line)> WorldAsync()
    {
        var tenant = await database.CreateTenantAsync("Olay şeması");
        var user = Guid.Parse((await database.AdminQueryAsync("SELECT id::text FROM users WHERE tenant_id = $1", tenant.Id)).Single());
        var customer = Guid.CreateVersion7();
        var quote = Guid.CreateVersion7();
        var job = Guid.CreateVersion7();
        var line = Guid.CreateVersion7();
        await database.AsRuntimeAsync(tenant.Id, async c =>
        {
            await c.RunAsync("INSERT INTO customers (id, tenant_id, name, normalized_name, tags) VALUES ($1, $2, 'M', 'm', '{}')",
                customer, tenant.Id);
            await c.RunAsync(
                """
                INSERT INTO quotes (id, tenant_id, number, year, sequence, customer_id, title, state, amount,
                    current_revision, responsible_user_id, created_by_user_id, opened_on, created_at)
                VALUES ($1, $2, 'TKF-2026-0001', 2026, 1, $3, 'Teklif', 'Sent', 1000, 0, $4, $4, DATE '2026-12-25', now())
                """, quote, tenant.Id, customer, user);
            await c.RunAsync(
                """
                INSERT INTO jobs (id, tenant_id, number, sequence, customer_id, title, contract_amount, state,
                    start_year, start_month, template, responsible_user_id, created_by_user_id, created_at)
                VALUES ($1, $2, 'JOB-0001', 1, $3, 'İş', 1000, 'Active', 2026, 12, 'OneOff', $4, $4, now())
                """, job, tenant.Id, customer, user);
            return await c.RunAsync(
                "INSERT INTO revenue_lines (id, tenant_id, job_id, year, month_number, amount, state) VALUES ($1, $2, $3, 2026, 12, 1000, 'Pending')",
                line, tenant.Id, job);
        });
        return (tenant.Id, user, quote, job, line);
    }
}
