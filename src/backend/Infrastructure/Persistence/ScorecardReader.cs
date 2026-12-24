using Microsoft.EntityFrameworkCore;
using SirketKarnesi.Application.Scorecard;

namespace SirketKarnesi.Infrastructure.Persistence;

/// <summary>Spec 0003: the caller's organization and user, through the tenant-scoped context (RLS applies).</summary>
internal sealed class ScorecardReader(AppDbContext db) : IScorecardReader
{
    public async Task<ScorecardSubject?> ReadAsync(Guid userId, CancellationToken cancellationToken) =>
        await (from user in db.Users.AsNoTracking()
               join organization in db.Organizations.AsNoTracking() on user.TenantId equals organization.Id
               where user.Id == userId
               select new ScorecardSubject(organization.Name, organization.TimeZone, user.Name, user.Role))
            .SingleOrDefaultAsync(cancellationToken);
}
