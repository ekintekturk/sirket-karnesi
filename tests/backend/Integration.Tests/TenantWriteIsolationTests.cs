using Npgsql;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>AC-6: inside tenant A nothing can be created in, moved to, changed or deleted in B.</summary>
public sealed class TenantWriteIsolationTests(DatabaseFixture database)
{
    private const string InsertUser =
        """
        INSERT INTO users (id, tenant_id, name, email, normalized_email, role)
        VALUES ($1, $2, 'X', $3, $3, 'Viewer')
        """;

    [Fact]
    public async Task Creating_a_row_for_another_tenant_is_refused()
    {
        var (a, b, before) = await ArrangeAsync();
        await ShouldBeRefusedAsync(a, c => c.RunAsync(
            InsertUser, Guid.CreateVersion7(), b.Id, $"{Guid.NewGuid():N}@ornek.test"));
        await ShouldBeRefusedAsync(a, c => c.RunAsync(
            "INSERT INTO organizations (id, name, time_zone) VALUES ($1, 'X', 'Europe/Istanbul')",
            Guid.CreateVersion7()));
        (await database.SnapshotAsync(b.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task Moving_a_row_to_another_tenant_is_refused()
    {
        var (a, b, before) = await ArrangeAsync();
        await ShouldBeRefusedAsync(a, c => c.RunAsync("UPDATE users SET tenant_id = $1", b.Id));
        (await database.SnapshotAsync(b.Id)).ShouldBe(before);
    }

    [Theory]
    [InlineData("UPDATE users SET name = 'changed' WHERE tenant_id = $1")]
    [InlineData("UPDATE organizations SET name = 'changed' WHERE id = $1")]
    [InlineData("DELETE FROM users WHERE tenant_id = $1")]
    [InlineData("DELETE FROM organizations WHERE id = $1")]
    public async Task Changing_or_deleting_a_foreign_row_has_no_effect(string sql)
    {
        var (a, b, before) = await ArrangeAsync();
        (await database.AsRuntimeAsync(a.Id, c => c.RunAsync(sql, b.Id))).ShouldBe(0);
        (await database.SnapshotAsync(b.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task The_same_statements_do_work_on_own_rows()
    {
        var a = await database.CreateTenantAsync("A");
        (await database.AsRuntimeAsync(a.Id, c => c.RunAsync("UPDATE users SET name = 'changed'"))).ShouldBe(1);
        (await database.AsRuntimeAsync(a.Id, c => c.RunAsync("DELETE FROM users"))).ShouldBe(1);
    }

    private async Task<(TestTenant A, TestTenant B, string Before)> ArrangeAsync()
    {
        var a = await database.CreateTenantAsync("A");
        var b = await database.CreateTenantAsync("B");
        var before = await database.SnapshotAsync(b.Id);
        before.ShouldNotBeEmpty();
        return (a, b, before);
    }

    private async Task ShouldBeRefusedAsync(TestTenant tenant, Func<NpgsqlConnection, Task<int>> write)
    {
        var refused = await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(tenant.Id, write));
        refused.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
    }
}
