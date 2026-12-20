using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Infrastructure.Persistence;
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
    public async Task The_application_filter_alone_hides_foreign_rows()
    {
        var a = await database.CreateTenantAsync("A");
        var b = await database.CreateTenantAsync("B");

        (await database.PastRowLevelSecurityAsync(
            a.Id, db => db.Organizations.IgnoreQueryFilters().Select(o => o.Id).ToListAsync()))
            .ShouldContain(b.Id, "this connection must see every row, or the test proves nothing");
        (await database.PastRowLevelSecurityAsync(a.Id, db => db.Organizations.Select(o => o.Id).ToListAsync()))
            .ShouldBe([a.Id]);
        (await database.PastRowLevelSecurityAsync(a.Id, db => db.Users.Select(u => u.Email).ToListAsync()))
            .ShouldBe([a.Email]);
    }

    [Fact]
    public async Task Every_entity_has_a_tenant_filter()
    {
        await using var services = database.Services();
        await using var scope = services.CreateAsyncScope();
        var entities = scope.ServiceProvider.GetRequiredService<AppDbContext>().Model.GetEntityTypes().ToList();
        entities.ShouldNotBeEmpty();
        entities.Where(e => e.GetDeclaredQueryFilters().Count == 0).Select(e => e.Name).ShouldBeEmpty();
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
