using Npgsql;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// Spec 0007, AC-10 held by the database: a job refers to a quote and a customer of its own
/// organization only, a quote has at most one job, and the application's own account can neither
/// change nor delete a job or a line. Run as that account, past the application's checks.
/// </summary>
public sealed class JobSchemaTests(DatabaseFixture database)
{
    private const string InsertJob =
        """
        INSERT INTO jobs (id, tenant_id, number, sequence, customer_id, quote_id, title, contract_amount, state,
            start_year, start_month, template, responsible_user_id, created_by_user_id, created_at)
        VALUES ($1, $2, $3, $4, $5, $6, 'İş', 1000, 'Active', 2026, 12, 'OneOff', $7, $7, now())
        """;

    [Fact]
    public async Task A_job_refers_to_a_quote_and_customer_of_its_own_organization_only()
    {
        var own = await WorldAsync();
        var foreign = await WorldAsync();

        foreach (var (customer, quote) in new[] { (foreign.Customer, own.Quote), (own.Customer, foreign.Quote) })
        {
            var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(own.Tenant, c =>
                c.RunAsync(InsertJob, Guid.CreateVersion7(), own.Tenant, "JOB-0001", 1, customer, quote, own.User)));
            refused.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
        }
    }

    [Fact]
    public async Task A_quote_has_at_most_one_job()
    {
        var w = await WorldAsync();
        await database.AsRuntimeAsync(w.Tenant, c =>
            c.RunAsync(InsertJob, Guid.CreateVersion7(), w.Tenant, "JOB-0001", 1, w.Customer, w.Quote, w.User));

        var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(w.Tenant, c =>
            c.RunAsync(InsertJob, Guid.CreateVersion7(), w.Tenant, "JOB-0002", 2, w.Customer, w.Quote, w.User)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task The_application_cannot_change_or_delete_a_job_or_a_line()
    {
        var w = await WorldAsync();
        var job = Guid.CreateVersion7();
        await database.AsRuntimeAsync(w.Tenant, async c =>
        {
            await c.RunAsync(InsertJob, job, w.Tenant, "JOB-0001", 1, w.Customer, DBNull.Value, w.User);
            return await c.RunAsync(
                "INSERT INTO revenue_lines (id, tenant_id, job_id, year, month_number, amount, state) VALUES ($1, $2, $3, 2026, 12, 1000, 'Pending')",
                Guid.CreateVersion7(), w.Tenant, job);
        });

        foreach (var statement in new[]
        {
            // Plan 0008 (approved): a split writes a line's amount, so the amount statement gave way to the
            // reference columns; no DELETE check is removed.
            "UPDATE jobs SET title = 'x'", "UPDATE jobs SET tenant_id = id", "DELETE FROM jobs",
            "UPDATE revenue_lines SET job_id = id", "UPDATE revenue_lines SET tenant_id = id", "DELETE FROM revenue_lines",
        })
        {
            var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(w.Tenant, c => c.RunAsync(statement)));
            refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege, statement);
        }
    }

    [Fact]
    public async Task Line_amounts_and_job_numbers_keep_their_shape()
    {
        var w = await WorldAsync();
        var badNumber = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(w.Tenant, c =>
            c.RunAsync(InsertJob, Guid.CreateVersion7(), w.Tenant, "İŞ-0001", 1, w.Customer, DBNull.Value, w.User)));
        badNumber.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
        var shortNumber = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(w.Tenant, c =>
            c.RunAsync(InsertJob, Guid.CreateVersion7(), w.Tenant, "JOB-1000", 10_000, w.Customer, DBNull.Value, w.User)));
        shortNumber.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);

        var job = Guid.CreateVersion7();
        var zero = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(w.Tenant, async c =>
        {
            await c.RunAsync(InsertJob, job, w.Tenant, "JOB-0001", 1, w.Customer, DBNull.Value, w.User);
            return await c.RunAsync(
                "INSERT INTO revenue_lines (id, tenant_id, job_id, year, month_number, amount, state) VALUES ($1, $2, $3, 2026, 12, 0, 'Pending')",
                Guid.CreateVersion7(), w.Tenant, job);
        }));
        zero.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }

    [Fact]
    public async Task The_job_number_grows_past_four_digits()
    {
        // BR-2: beyond 9999 the width grows; PostgreSQL's lpad would cut "10000" to "1000" (T21).
        var w = await WorldAsync();
        (await database.AsRuntimeAsync(w.Tenant, c =>
            c.RunAsync(InsertJob, Guid.CreateVersion7(), w.Tenant, "JOB-10000", 10_000, w.Customer, DBNull.Value, w.User)))
            .ShouldBe(1);
    }

    [Fact]
    public async Task The_application_may_update_only_the_columns_a_collection_needs()
    {
        // Spec 0008, plan: column grants — the exact list, so a wider grant is a red test.
        var granted = await database.AdminQueryAsync(
            """
            SELECT table_name || '.' || column_name FROM information_schema.column_privileges
            WHERE grantee = 'app_runtime' AND privilege_type = 'UPDATE' AND table_name IN ('jobs', 'revenue_lines')
            ORDER BY 1
            """);
        granted.ShouldBe(["jobs.state", "jobs.version", "revenue_lines.amount", "revenue_lines.collected_on",
            "revenue_lines.note", "revenue_lines.state"]);
    }

    [Fact]
    public async Task A_collected_line_has_its_date_and_only_it_a_note()
    {
        var w = await WorldAsync();
        var job = Guid.CreateVersion7();
        await database.AsRuntimeAsync(w.Tenant, c => c.RunAsync(InsertJob, job, w.Tenant, "JOB-0001", 1, w.Customer, DBNull.Value, w.User));
        foreach (var values in new[]
        {
            "'Collected', NULL, NULL", "'Pending', DATE '2026-12-01', NULL", "'Pending', NULL, 'not'", "'Done', NULL, NULL",
        })
        {
            var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(w.Tenant, c => c.RunAsync(
                $"INSERT INTO revenue_lines (id, tenant_id, job_id, year, month_number, amount, state, collected_on, note) VALUES ($1, $2, $3, 2026, 12, 1000, {values})",
                Guid.CreateVersion7(), w.Tenant, job)));
            refused.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation, values);
        }

        (await database.AsRuntimeAsync(w.Tenant, c => c.RunAsync(
            "INSERT INTO revenue_lines (id, tenant_id, job_id, year, month_number, amount, state, collected_on, note) VALUES ($1, $2, $3, 2026, 12, 1000, 'Collected', DATE '2026-12-01', 'Havale')",
            Guid.CreateVersion7(), w.Tenant, job))).ShouldBe(1);
        var badState = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(w.Tenant, c =>
            c.RunAsync("UPDATE jobs SET state = 'Paused'")));
        badState.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }

    private async Task<(Guid Tenant, Guid User, Guid Customer, Guid Quote)> WorldAsync()
    {
        var tenant = await database.CreateTenantAsync("İş şeması");
        var user = Guid.Parse((await database.AdminQueryAsync("SELECT id::text FROM users WHERE tenant_id = $1", tenant.Id)).Single());
        var customer = Guid.CreateVersion7();
        var quote = Guid.CreateVersion7();
        await database.AsRuntimeAsync(tenant.Id, async c =>
        {
            await c.RunAsync("INSERT INTO customers (id, tenant_id, name, normalized_name, tags) VALUES ($1, $2, 'M', 'm', '{}')",
                customer, tenant.Id);
            return await c.RunAsync(
                """
                INSERT INTO quotes (id, tenant_id, number, year, sequence, customer_id, title, state, amount,
                    current_revision, responsible_user_id, created_by_user_id, opened_on, created_at)
                VALUES ($1, $2, 'TKF-2026-0001', 2026, 1, $3, 'Teklif', 'Sent', 1000, 0, $4, $4, DATE '2026-12-25', now())
                """, quote, tenant.Id, customer, user);
        });
        return (tenant.Id, user, customer, quote);
    }
}
