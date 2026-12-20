using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SirketKarnesi.Application.Abstractions;

namespace SirketKarnesi.Infrastructure.Persistence;

/// <summary>
/// The application fails loudly: no command leaves the context without a tenant and its
/// transaction. The database would answer the same mistake with silence (zero rows).
/// </summary>
internal sealed class TenantGuardInterceptor(ITenantContext tenant) : DbCommandInterceptor
{
    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result) =>
        Guarded(command, result);

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default) => ValueTask.FromResult(Guarded(command, result));

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result) =>
        Guarded(command, result);

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default) => ValueTask.FromResult(Guarded(command, result));

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result) =>
        Guarded(command, result);

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default) => ValueTask.FromResult(Guarded(command, result));

    private T Guarded<T>(DbCommand command, T result)
    {
        if (tenant.TenantId is null)
        {
            throw new MissingTenantContextException("a database command was issued outside a tenant scope.");
        }

        return command.Transaction is null
            ? throw new MissingTenantContextException("a database command was issued outside the tenant transaction.")
            : result;
    }
}
