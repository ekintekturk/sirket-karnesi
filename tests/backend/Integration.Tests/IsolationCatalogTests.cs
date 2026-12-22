using Npgsql;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>AC-9: asks the database itself, so a table added later cannot be forgotten.</summary>
public sealed class IsolationCatalogTests(DatabaseFixture database)
{
    /// <summary>Tables without tenant data. The application account has no rights on them.</summary>
    private const string NoTenantData = "'__EFMigrationsHistory'";

    /// <summary>
    /// The sign-in exception (spec 0002, R7): one read policy on users for the lookup role only,
    /// reached only through its function. Any other shape of it counts as an ordinary extra policy.
    /// </summary>
    private const string IsSignInLookup =
        """
        (c.relname = 'users' AND p.polname = 'sign_in_lookup' AND p.polcmd = 'r' AND p.polpermissive
         AND p.polroles = ARRAY[(SELECT oid FROM pg_roles WHERE rolname = 'app_sign_in_lookup')]
         AND pg_get_expr(p.polqual, p.polrelid) = 'true' AND p.polwithcheck IS NULL)
        """;

    /// <summary>
    /// A table passes only with exactly one policy, for every command and every role, whose two
    /// clauses are our expression and nothing else. Policies are combined with OR, so a second one
    /// could only open a gap; the sign-in exception above is the one allowed addition.
    /// </summary>
    private const string TablesWithoutIsolation =
        $"""
        SELECT c.relname::text
        FROM pg_class c
        JOIN pg_namespace n ON n.oid = c.relnamespace
        CROSS JOIN LATERAL (SELECT format(
          '(%s = (NULLIF(current_setting(''app.tenant_id''::text, true), ''''::text))::uuid)',
          CASE c.relname WHEN 'organizations' THEN 'id' ELSE 'tenant_id' END) AS rule) expected
        WHERE c.relkind IN ('r', 'p', 'm', 'v', 'f')
          AND n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg_toast%'
          AND c.relname NOT IN ({NoTenantData})
          AND NOT (
            c.relrowsecurity AND c.relforcerowsecurity
            AND (SELECT count(*) FROM pg_policy p WHERE p.polrelid = c.oid AND NOT {IsSignInLookup}) = 1
            AND EXISTS (
              SELECT 1 FROM pg_policy p
              WHERE p.polrelid = c.oid AND p.polcmd = '*' AND p.polroles = ARRAY[0]::oid[]
                AND pg_get_expr(p.polqual, p.polrelid) = expected.rule
                AND pg_get_expr(p.polwithcheck, p.polrelid) = expected.rule))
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
    public async Task The_sign_in_exception_exists_once_on_users_only() =>
        (await database.AdminQueryAsync(
            """
            SELECT c.relname::text FROM pg_policy p JOIN pg_class c ON c.oid = p.polrelid
            WHERE p.polroles @> ARRAY[(SELECT oid FROM pg_roles WHERE rolname = 'app_sign_in_lookup')]
            """)).ShouldBe(["users"]);

    [Fact]
    public async Task A_new_table_without_isolation_is_reported()
    {
        await using var connection = new NpgsqlConnection(database.AdminConnection);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await connection.RunAsync("CREATE TABLE forgotten (id uuid PRIMARY KEY, tenant_id uuid NOT NULL)");
        (await connection.RowsAsync(TablesWithoutIsolation)).ShouldContain("forgotten");
    }

    [Theory]
    [InlineData("CREATE POLICY extra ON users USING (coalesce(current_setting('app.tenant_id', true), '') IS NOT NULL)")]
    [InlineData("CREATE POLICY extra ON users FOR SELECT USING (true)")]
    [InlineData("ALTER POLICY tenant_isolation ON users WITH CHECK (current_setting('app.tenant_id', true) IS NOT NULL)")]
    [InlineData("ALTER POLICY tenant_isolation ON users TO app_migrator")]
    [InlineData("ALTER TABLE users NO FORCE ROW LEVEL SECURITY")]
    [InlineData("ALTER POLICY sign_in_lookup ON users TO app_runtime")]
    [InlineData("ALTER POLICY sign_in_lookup ON users TO app_sign_in_lookup, app_runtime")]
    [InlineData("ALTER POLICY sign_in_lookup ON users TO public")]
    public async Task A_weakened_table_is_reported(string change)
    {
        await using var connection = new NpgsqlConnection(database.AdminConnection);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await connection.RunAsync(change);
        (await connection.RowsAsync(TablesWithoutIsolation)).ShouldBe(["users"]);
    }

    [Fact]
    public async Task Only_the_server_superuser_bypasses_isolation_and_truncate_is_not_granted()
    {
        (await database.AdminQueryAsync(
            "SELECT rolname::text FROM pg_roles WHERE rolcanlogin AND (rolsuper OR rolbypassrls)"))
            .ShouldBe(["postgres"]);

        // TRUNCATE is not subject to row-level security.
        (await database.AdminQueryAsync(
            """
            SELECT c.relname::text FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p')
              AND has_table_privilege('app_runtime', c.oid, 'TRUNCATE')
            """)).ShouldBeEmpty();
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
