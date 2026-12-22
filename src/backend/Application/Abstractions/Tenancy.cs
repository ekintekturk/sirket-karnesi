using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Abstractions;

/// <summary>The tenant of the verified caller; null when there is none.</summary>
public interface ICallerTenant
{
    Guid? TenantId { get; }
}

/// <summary>Who the verified caller is; nulls when there is none. Read from the same token as the tenant.</summary>
public interface ICallerIdentity
{
    Guid? UserId { get; }

    Role? Role { get; }
}

/// <summary>The tenant the current unit of work runs in; null outside a tenant scope.</summary>
public interface ITenantContext
{
    Guid? TenantId { get; }
}

/// <summary>Runs work in one tenant, in one transaction: committed on success, else rolled back.</summary>
public interface ITenantScope
{
    Task<Result<T>> ExecuteAsync<T>(
        Guid tenantId,
        Func<CancellationToken, Task<Result<T>>> work,
        CancellationToken cancellationToken);
}

/// <summary>Tenant data was about to be used without a tenant: always a defect, never expected.</summary>
public sealed class MissingTenantContextException(string detail)
    : InvalidOperationException($"No tenant context: {detail}");
