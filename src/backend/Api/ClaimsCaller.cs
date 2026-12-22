using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Api;

/// <summary>
/// The caller from the verified access token only (spec 0002, R2). Tenant, user and role come from the
/// same token; if one of them is unusable, there is no caller at all.
/// </summary>
internal sealed class ClaimsCaller(IHttpContextAccessor accessor) : ICallerTenant, ICallerIdentity
{
    private readonly Lazy<(Guid Tenant, Guid User, Role Role)?> _caller = new(() => Read(accessor.HttpContext));

    public Guid? TenantId => _caller.Value?.Tenant;

    public Guid? UserId => _caller.Value?.User;

    public Role? Role => _caller.Value?.Role;

    private static (Guid, Guid, Role)? Read(HttpContext? context)
    {
        var user = context?.User;
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        return Guid.TryParse(user.FindFirst("tid")?.Value, out var tenant) && tenant != Guid.Empty
            && Guid.TryParse(user.FindFirst("sub")?.Value, out var id) && id != Guid.Empty
            && Enum.GetValues<Role>().FirstOrDefault(r => r.ToString() == user.FindFirst("role")?.Value) is var role
            && role != default
                ? (tenant, id, role)
                : null;
    }
}
