using Npgsql;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// AC-13: the one way to a user before the tenant is known (R7). Exact e-mail, at most one user,
/// three values; nothing else is reachable through it.
/// </summary>
public sealed class SignInLookupTests(DatabaseFixture database)
{
    private const string Lookup = "SELECT * FROM sign_in.find_sign_in_identity($1)";

    [Fact]
    public async Task It_returns_three_values_of_exactly_one_user_without_a_tenant()
    {
        var tenant = await database.CreateTenantAsync("Lookup A");
        await database.AdminQueryAsync("UPDATE users SET password_hash = 'h' WHERE tenant_id = $1 RETURNING 1", tenant.Id);

        var rows = await database.AsRuntimeAsync(null, async connection =>
        {
            await using var command = new NpgsqlCommand(Lookup, connection);
            command.Parameters.Add(new NpgsqlParameter { Value = tenant.Email });
            await using var reader = await command.ExecuteReaderAsync();
            var found = new List<string>();
            while (await reader.ReadAsync())
            {
                reader.FieldCount.ShouldBe(3);
                Enumerable.Range(0, 3).Select(reader.GetName)
                    .ShouldBe(["user_id", "tenant_id", "password_hash"]);
                found.Add($"{reader.GetGuid(1)} {reader.GetString(2)}");
            }

            return found;
        });

        rows.ShouldBe([$"{tenant.Id} h"]);
    }

    [Theory]
    [InlineData("%")]
    [InlineData("%@ornek.test")]
    [InlineData("_%")]
    [InlineData("")]
    public async Task A_pattern_or_an_empty_value_finds_nobody(string pattern)
    {
        await database.CreateTenantAsync("Lookup B");
        (await database.AsRuntimeAsync(null, connection => connection.RowsAsync(Lookup, pattern))).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_e_mail_must_match_exactly_in_its_stored_form()
    {
        var tenant = await database.CreateTenantAsync("Lookup C");
        (await database.AsRuntimeAsync(null, connection => connection.RowsAsync(Lookup, tenant.Email.ToUpperInvariant())))
            .ShouldBeEmpty();
        (await database.AsRuntimeAsync(null, connection => connection.RowsAsync(Lookup, $" {tenant.Email}")))
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_tenant_the_application_account_still_reads_no_user_directly()
    {
        await database.CreateTenantAsync("Lookup D");
        (await database.AsRuntimeAsync(null, connection => connection.RowsAsync("SELECT id::text FROM users")))
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task The_lookup_role_cannot_sign_in_bypass_isolation_or_read_other_columns()
    {
        (await database.AdminQueryAsync(
            """
            SELECT (rolcanlogin OR rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb)::text
            FROM pg_roles WHERE rolname = 'app_sign_in_lookup'
            """)).ShouldBe(["false"]);
        (await database.AdminQueryAsync(
            """
            SELECT a.attname::text FROM pg_attribute a
            WHERE a.attrelid = 'public.users'::regclass AND a.attnum > 0 AND NOT a.attisdropped
              AND has_column_privilege('app_sign_in_lookup', 'public.users', a.attname, 'SELECT')
            ORDER BY 1
            """)).ShouldBe(["id", "normalized_email", "password_hash", "tenant_id"]);
        (await database.AdminQueryAsync(
            """
            SELECT c.relname::text FROM pg_class c JOIN pg_roles r ON r.oid = c.relowner
            WHERE r.rolname = 'app_sign_in_lookup'
            """)).ShouldBeEmpty();
        (await database.AdminQueryAsync(
            """
            SELECT r.rolname::text FROM pg_auth_members m
            JOIN pg_roles g ON g.oid = m.roleid JOIN pg_roles r ON r.oid = m.member
            WHERE g.rolname = 'app_sign_in_lookup' AND m.inherit_option
            """)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Only_the_application_account_may_run_it_with_a_fixed_search_path()
    {
        (await database.AdminQueryAsync(
            """
            SELECT format('%s|%s|%s', pg_get_userbyid(p.proowner), p.prosecdef::text, array_to_string(p.proconfig, ';'))
            FROM pg_proc p WHERE p.proname = 'find_sign_in_identity'
            """)).ShouldBe(["app_sign_in_lookup|true|search_path=pg_catalog, pg_temp"]);
        (await database.AdminQueryAsync(
            """
            SELECT r.rolname::text FROM pg_roles r
            WHERE has_function_privilege(r.oid, 'sign_in.find_sign_in_identity(text)', 'EXECUTE')
              AND NOT r.rolsuper AND r.rolname NOT IN ('app_sign_in_lookup')
            ORDER BY 1
            """)).ShouldBe(["app_runtime"]);
        (await database.AdminQueryAsync(
            "SELECT p.prosrc FROM pg_proc p WHERE p.proname = 'find_sign_in_identity'"))
            .ShouldHaveSingleItem().ShouldContain("public.users");
    }

    /// <summary>The SECURITY DEFINER search_path trap: a table planted in pg_temp is never used.</summary>
    [Fact]
    public async Task A_table_planted_in_the_temporary_schema_is_not_used()
    {
        await using var connection = new NpgsqlConnection(database.AdminConnection);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await connection.RunAsync(
            "CREATE TEMP TABLE users (id uuid, tenant_id uuid, password_hash text, normalized_email text)");
        await connection.RunAsync(
            "INSERT INTO pg_temp.users VALUES (gen_random_uuid(), gen_random_uuid(), 'planted', 'planted@ornek.test')");
        (await connection.RowsAsync(Lookup, "planted@ornek.test")).ShouldBeEmpty();
    }
}
