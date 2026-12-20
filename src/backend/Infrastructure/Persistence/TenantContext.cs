using SirketKarnesi.Application.Abstractions;

namespace SirketKarnesi.Infrastructure.Persistence;

/// <summary>Set by <see cref="TenantScope"/> only, for the length of its transaction.</summary>
internal sealed class TenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }

    internal void Enter(Guid tenantId)
    {
        if (TenantId is not null)
        {
            throw new InvalidOperationException("A tenant scope is already open.");
        }

        TenantId = tenantId;
    }

    internal void Leave() => TenantId = null;
}
