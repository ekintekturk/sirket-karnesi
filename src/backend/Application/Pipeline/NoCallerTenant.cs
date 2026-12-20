using SirketKarnesi.Application.Abstractions;

namespace SirketKarnesi.Application.Pipeline;

/// <summary>Until sign-in exists (spec 0002) no caller has a tenant, so tenant requests fail.</summary>
internal sealed class NoCallerTenant : ICallerTenant
{
    public Guid? TenantId => null;
}
