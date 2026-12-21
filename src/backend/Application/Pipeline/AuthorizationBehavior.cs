using System.Collections.Concurrent;
using System.Reflection;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Pipeline;

/// <summary>
/// Default deny: a tenant request runs only for the roles it names. Requests without tenant data and
/// operator commands pass; without any caller the tenant behavior that follows throws.
/// </summary>
internal sealed class AuthorizationBehavior<TRequest, TResponse>(ICallerIdentity caller)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private static readonly ConcurrentDictionary<Type, IReadOnlyList<Role>?> Declared = new();

    public Task<Result<TResponse>> HandleAsync(
        TRequest request,
        Func<CancellationToken, Task<Result<TResponse>>> next,
        CancellationToken cancellationToken)
    {
        if (request is ITenantlessRequest or IOperatorRequest)
        {
            return next(cancellationToken);
        }

        var allowed = Declared.GetOrAdd(
            request.GetType(), static type => type.GetCustomAttribute<AllowedRolesAttribute>()?.Roles);
        if (allowed is null)
        {
            return Task.FromResult(Forbidden());
        }

        return caller.Role is not { } role || allowed.Contains(role)
            ? next(cancellationToken)
            : Task.FromResult(Forbidden());
    }

    private static Result<TResponse> Forbidden() =>
        Result<TResponse>.Failure(new Error("forbidden", "This action is not allowed for your role."));
}
