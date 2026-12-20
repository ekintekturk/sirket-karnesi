using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;

namespace SirketKarnesi.Application.Pipeline;

/// <summary>Opens the tenant scope. A request that declares nothing needs a tenant: no tenant, no run.</summary>
internal sealed class TenantBehavior<TRequest, TResponse>(ITenantScope scope, ICallerTenant caller)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public Task<Result<TResponse>> HandleAsync(
        TRequest request,
        Func<CancellationToken, Task<Result<TResponse>>> next,
        CancellationToken cancellationToken)
    {
        if (request is ITenantlessRequest)
        {
            return next(cancellationToken);
        }

        var tenantId = request is IOperatorRequest named ? named.TenantId : caller.TenantId;
        if (tenantId is null || tenantId == Guid.Empty)
        {
            throw new MissingTenantContextException(typeof(TRequest).Name);
        }

        return scope.ExecuteAsync(tenantId.Value, next, cancellationToken);
    }
}
