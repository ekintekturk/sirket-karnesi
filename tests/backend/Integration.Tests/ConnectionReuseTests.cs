using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Infrastructure.Persistence;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// AC-8: one physical connection, used twice. The pool's own reset is switched off, so what keeps
/// the tenant from leaking is our transaction-local setting and nothing else.
/// </summary>
public sealed class ConnectionReuseTests(DatabaseFixture database)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reused_connection_carries_no_tenant(bool firstUseFails)
    {
        var a = await database.CreateTenantAsync("A");
        var oneConnection = new NpgsqlConnectionStringBuilder(database.RuntimeConnection)
        {
            MaxPoolSize = 1,
            NoResetOnClose = true,
        }.ConnectionString;
        await using var services = database.Services(oneConnection);

        string? firstProcess = null;
        var first = UseAsync(services, a.Id, async db =>
        {
            firstProcess = (await db.Database
                .SqlQueryRaw<string>("SELECT pg_backend_pid()::text AS \"Value\"").ToListAsync()).Single();
            (await db.Users.CountAsync()).ShouldBe(1);
            if (firstUseFails)
            {
                await db.Database.ExecuteSqlRawAsync("SELECT 1/0");
            }
        });
        if (firstUseFails)
        {
            await Should.ThrowAsync<PostgresException>(() => first);
        }
        else
        {
            await first;
        }

        await using var connection = await services.GetRequiredService<NpgsqlDataSource>()
            .OpenConnectionAsync(TestContext.Current.CancellationToken);
        (await connection.RowsAsync("SELECT pg_backend_pid()::text")).ShouldBe([firstProcess!]);
        (await connection.RowsAsync("SELECT coalesce(current_setting('app.tenant_id', true), '')")).ShouldBe([""]);
        (await connection.RowsAsync("SELECT id FROM users")).ShouldBeEmpty();
    }

    private static async Task UseAsync(IServiceProvider services, Guid tenantId, Func<AppDbContext, Task> work)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await scope.ServiceProvider.GetRequiredService<ITenantScope>().ExecuteAsync(
            tenantId,
            async _ =>
            {
                await work(db);
                return Result<bool>.Success(true);
            },
            CancellationToken.None);
    }
}
