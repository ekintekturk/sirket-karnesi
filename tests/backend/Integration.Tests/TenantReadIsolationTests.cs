using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>AC-5: a tenant reads its own organization and users, never another's.</summary>
public sealed class TenantReadIsolationTests(DatabaseFixture database)
{
    [Fact]
    public async Task Through_the_application_only_own_rows_are_visible()
    {
        var a = await database.CreateTenantAsync("A");
        var b = await database.CreateTenantAsync("B");

        (await database.InTenantAsync(a.Id, db => db.Organizations.Select(o => o.Id).ToListAsync()))
            .ShouldBe([a.Id]);
        (await database.InTenantAsync(a.Id, db => db.Users.Select(u => u.Email).ToListAsync()))
            .ShouldBe([a.Email]);
        (await database.InTenantAsync(b.Id, db => db.Users.Select(u => u.Email).ToListAsync()))
            .ShouldBe([b.Email]);
    }

    [Fact]
    public async Task With_the_application_filter_switched_off_only_own_rows_are_visible()
    {
        var a = await database.CreateTenantAsync("A");
        await database.CreateTenantAsync("B");

        (await database.InTenantAsync(
            a.Id, db => db.Organizations.IgnoreQueryFilters().Select(o => o.Id).ToListAsync())).ShouldBe([a.Id]);
        (await database.InTenantAsync(
            a.Id, db => db.Users.IgnoreQueryFilters().Select(u => u.Email).ToListAsync())).ShouldBe([a.Email]);
    }

    [Fact]
    public async Task Asking_for_a_foreign_row_by_id_finds_nothing()
    {
        var a = await database.CreateTenantAsync("A");
        var b = await database.CreateTenantAsync("B");

        (await database.AsRuntimeAsync(a.Id, c => c.RowsAsync("SELECT id FROM organizations WHERE id = $1", b.Id)))
            .ShouldBeEmpty();
        (await database.AsRuntimeAsync(a.Id, c => c.RowsAsync("SELECT id FROM users WHERE tenant_id = $1", b.Id)))
            .ShouldBeEmpty();
    }
}
