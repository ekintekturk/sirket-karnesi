using Npgsql;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>AC-9: asks the database itself, so a table added later cannot be forgotten.</summary>
public sealed class IsolationCatalogTests(DatabaseFixture database)
{
    /// <summary>Tables without tenant data. The application account has no rights on them.</summary>
    private const string NoTenantData = "'__EFMigrationsHistory'";

    private const string TablesWithoutIsolation =
        $"""
        SELECT c.relname::text
        FROM pg_class c
        JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE c.relkind IN ('r', 'p', 'm', 'v', 'f')
          AND n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg_toast%'
          AND c.relname NOT IN ({NoTenantData})
          AND NOT (
            c.relrowsecurity AND c.relforcerowsecurity
            AND EXISTS (SELECT 1 FROM pg_policy p WHERE p.polrelid = c.oid)
            AND NOT EXISTS (
              SELECT 1 FROM pg_policy p
              WHERE p.polrelid = c.oid AND (
                p.polqual IS NULL OR p.polwithcheck IS NULL
                OR pg_get_expr(p.polqual, p.polrelid) NOT LIKE '%app.tenant_id%'
                OR pg_get_expr(p.polwithcheck, p.polrelid) NOT LIKE '%app.tenant_id%')))
        ORDER BY 1
        """;

    [Fact]
    public async Task Every_table_forces_isolation_for_reads_and_writes()
    {
        (await database.AdminQueryAsync("SELECT tablename::text FROM pg_tables WHERE schemaname = 'public'"))
            .ShouldContain("users");
        (await database.AdminQueryAsync(TablesWithoutIsolation)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_new_table_without_isolation_is_reported()
    {
        await using var connection = new NpgsqlConnection(database.AdminConnection);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await connection.RunAsync("CREATE TABLE forgotten (id uuid PRIMARY KEY, tenant_id uuid NOT NULL)");
        (await connection.RowsAsync(TablesWithoutIsolation)).ShouldContain("forgotten");
    }

    [Fact]
    public async Task The_application_account_owns_nothing_and_cannot_bypass_isolation()
    {
        (await database.AdminQueryAsync(
            """
            SELECT c.relname::text FROM pg_class c JOIN pg_roles r ON r.oid = c.relowner
            WHERE r.rolname = 'app_runtime'
            """)).ShouldBeEmpty();
        (await database.AdminQueryAsync(
            """
            SELECT rolname::text FROM pg_roles
            WHERE rolname IN ('app_runtime', 'app_migrator')
              AND NOT (rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb)
            ORDER BY 1
            """)).ShouldBe(["app_migrator", "app_runtime"]);
        (await database.AdminQueryAsync(
            "SELECT 1 FROM pg_auth_members m JOIN pg_roles r ON r.oid = m.member WHERE r.rolname = 'app_runtime'"))
            .ShouldBeEmpty();
        (await database.AdminQueryAsync(
            $"""
            SELECT has_table_privilege('app_runtime', c.oid, 'SELECT, INSERT, UPDATE, DELETE')::text
            FROM pg_class c WHERE c.relname IN ({NoTenantData})
            """)).ShouldAllBe(allowed => allowed == "false");
        (await database.AdminQueryAsync("SELECT has_schema_privilege('app_runtime', 'public', 'CREATE')::text"))
            .ShouldBe(["false"]);
    }
}
