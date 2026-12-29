using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Infrastructure.Persistence;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>AC-7: without a tenant the database stays silent and the application fails loudly.</summary>
public sealed class MissingTenantContextTests(DatabaseFixture database)
{
    [Fact]
    public async Task The_database_returns_no_rows_and_accepts_no_writes()
    {
        var a = await database.CreateTenantAsync("A");
        var before = await database.SnapshotAsync(a.Id);

        (await database.AsRuntimeAsync(null, c => c.RowsAsync("SELECT id FROM organizations"))).ShouldBeEmpty();
        (await database.AsRuntimeAsync(null, c => c.RowsAsync("SELECT id FROM users"))).ShouldBeEmpty();
        (await database.AsRuntimeAsync(null, c => c.RunAsync("UPDATE users SET name = 'changed'"))).ShouldBe(0);
        (await database.AsRuntimeAsync(null, c => c.RunAsync("DELETE FROM users"))).ShouldBe(0);
        (await Should.ThrowAsync<PostgresException>(() => database.AsRuntimeAsync(null, c => c.RunAsync(
            "INSERT INTO organizations (id, name, time_zone) VALUES ($1, 'X', 'Europe/Istanbul')",
            Guid.CreateVersion7())))).SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
        (await database.SnapshotAsync(a.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task The_application_throws_on_read_and_on_raw_sql()
    {
        await using var services = database.Services();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await Should.ThrowAsync<MissingTenantContextException>(() => db.Users.ToListAsync());
        await Should.ThrowAsync<MissingTenantContextException>(
            () => db.Users.IgnoreQueryFilters().ToListAsync());
        await Should.ThrowAsync<MissingTenantContextException>(
            () => db.Database.ExecuteSqlRawAsync("DELETE FROM users"));
    }

    [Fact]
    public async Task A_tenant_without_its_transaction_is_refused_too()
    {
        await using var services = database.Services();
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Enter(Guid.CreateVersion7());
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await Should.ThrowAsync<MissingTenantContextException>(() => db.Users.ToListAsync()))
            .Message.ShouldContain("transaction");
    }

    [Fact]
    public async Task The_application_throws_on_write_and_nothing_is_stored()
    {
        await using var services = database.Services();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = Guid.CreateVersion7();
        db.Organizations.Add(new Domain.Tenancy.Organization(id, "X", "Europe/Istanbul", TimeProvider.System.GetUtcNow()));

        var thrown = await Should.ThrowAsync<Exception>(() => db.SaveChangesAsync());
        (thrown as MissingTenantContextException ?? thrown.InnerException)
            .ShouldBeOfType<MissingTenantContextException>();
        (await database.SnapshotAsync(id)).ShouldBeEmpty();
    }
}
