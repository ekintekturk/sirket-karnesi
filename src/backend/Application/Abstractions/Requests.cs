using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Abstractions;

/// <summary>A command or query. Unless marked otherwise it runs inside the caller's tenant.</summary>
public interface IRequest<TResponse>;

/// <summary>Marks a request that touches no tenant data and needs no tenant context.</summary>
public interface ITenantlessRequest;

/// <summary>Marks an operator request that names its tenant itself. Handled only by the Cli.</summary>
public interface IOperatorRequest
{
    Guid TenantId { get; }
}

/// <summary>
/// The roles that may run a tenant request (docs/domain.md, RBAC matrix). A tenant request without
/// it is refused for everyone: default deny (docs/security.md).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AllowedRolesAttribute(params Role[] roles) : Attribute
{
    public IReadOnlyList<Role> Roles { get; } = roles;
}

public interface IRequestHandler<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    Task<Result<TResponse>> HandleAsync(TRequest request, CancellationToken cancellationToken);
}

/// <summary>One link of the chain around every handler, in registration order.</summary>
public interface IPipelineBehavior<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    Task<Result<TResponse>> HandleAsync(
        TRequest request,
        Func<CancellationToken, Task<Result<TResponse>>> next,
        CancellationToken cancellationToken);
}

public interface IDispatcher
{
    Task<Result<TResponse>> SendAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default);
}
