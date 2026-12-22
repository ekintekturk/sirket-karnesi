using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Pipeline;

/// <summary>Outside a signed-in request (operator commands, tests) there is no caller.</summary>
internal sealed class NoCallerTenant : ICallerTenant, ICallerIdentity
{
    public Guid? TenantId => null;

    public Guid? UserId => null;

    public Role? Role => null;
}
