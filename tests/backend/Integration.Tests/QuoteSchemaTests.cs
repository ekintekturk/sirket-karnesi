using Npgsql;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// Spec 0006, R2 and R3 held by the database too: a loss reason only and always with Lost, the
/// closing fields only and always with a closed state, the closing user of the same tenant.
/// Run as the application's own account, past the application's checks.
/// </summary>
public sealed class QuoteSchemaTests(DatabaseFixture database)
{
    private static readonly DateTimeOffset At = new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero);

    private const string Close =
        """
        UPDATE quotes SET state = $2, loss_reason = $3, closed_on = $4, closed_at = $5, closed_by_user_id = $6
        WHERE id = $1
        """;

    [Fact]
    public async Task A_lost_quote_needs_its_reason_and_only_a_lost_one_has_one()
    {
        var (tenant, user, quote) = await QuoteAsync();

        foreach (var (state, reason) in new[] { ("Lost", (object)DBNull.Value), ("Won", "Price"), ("Abandoned", "Other") })
        {
            var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(tenant, c =>
                c.RunAsync(Close, quote, state, reason, new DateOnly(2026, 12, 26), At, user)));
            refused.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation, state);
        }

        (await database.AsRuntimeAsync(tenant, c =>
            c.RunAsync(Close, quote, "Lost", "Competitor", new DateOnly(2026, 12, 26), At, user))).ShouldBe(1);
    }

    [Fact]
    public async Task Closing_fields_come_only_and_always_with_a_closed_state()
    {
        var (tenant, user, quote) = await QuoteAsync();

        var missing = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(tenant, c =>
            c.RunAsync(Close, quote, "Won", DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value)));
        missing.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);

        var open = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(tenant, c =>
            c.RunAsync(Close, quote, "Sent", DBNull.Value, new DateOnly(2026, 12, 26), At, user)));
        open.SqlState.ShouldBe(PostgresErrorCodes.CheckViolation);
    }

    [Fact]
    public async Task The_closing_user_belongs_to_the_same_tenant()
    {
        var (tenant, _, quote) = await QuoteAsync();
        var (_, foreignUser, _) = await QuoteAsync();

        var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(tenant, c =>
            c.RunAsync(Close, quote, "Won", DBNull.Value, new DateOnly(2026, 12, 26), At, foreignUser)));

        refused.SqlState.ShouldBe(PostgresErrorCodes.ForeignKeyViolation);
    }

    private async Task<(Guid Tenant, Guid User, Guid Quote)> QuoteAsync()
    {
        var tenant = await database.CreateTenantAsync("Şema");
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
        return (tenant.Id, user, quote);
    }
}
