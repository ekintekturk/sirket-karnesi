using Microsoft.EntityFrameworkCore;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;

namespace SirketKarnesi.Infrastructure.Persistence;

/// <summary>
/// One transaction in one tenant. The tenant id is transaction-local, so a pooled connection
/// cannot carry it to the next user (Known trap T2).
/// </summary>
internal sealed class TenantScope(AppDbContext db, TenantContext context) : ITenantScope
{
    public async Task<Result<T>> ExecuteAsync<T>(
        Guid tenantId,
        Func<CancellationToken, Task<Result<T>>> work,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(tenantId, Guid.Empty);
        context.Enter(tenantId);
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.ExecuteSqlAsync(
                $"SELECT set_config('app.tenant_id', {tenantId.ToString()}, true)", cancellationToken);
            var result = await work(cancellationToken);
            if (result.IsSuccess)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
        }
        finally
        {
            db.ChangeTracker.Clear();
            context.Leave();
        }
    }
}
