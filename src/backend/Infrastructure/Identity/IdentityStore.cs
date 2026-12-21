using Microsoft.EntityFrameworkCore;
using SirketKarnesi.Application.Identity;
using SirketKarnesi.Domain.Identity;
using SirketKarnesi.Domain.Tenancy;
using SirketKarnesi.Infrastructure.Persistence;

namespace SirketKarnesi.Infrastructure.Identity;

/// <summary>Users and sessions through the tenant-scoped context: both isolation layers apply.</summary>
internal sealed class IdentityStore(AppDbContext db) : IIdentityStore
{
    public async Task<Role?> FindRoleAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => (Role?)u.Role)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<User?> FindUserByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        db.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

    public async Task<CurrentSession?> GetCurrentAsync(Guid userId, CancellationToken cancellationToken) =>
        await (from user in db.Users.AsNoTracking()
               join organization in db.Organizations.AsNoTracking() on user.TenantId equals organization.Id
               where user.Id == userId
               select new CurrentSession(organization.Id, organization.Name, user.Id, user.Name, user.Role))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<SignInSession?> FindSessionAsync(byte[] credentialHash, CancellationToken cancellationToken) =>
        db.SignInSessions.AsNoTracking().SingleOrDefaultAsync(s => s.CredentialHash == credentialHash, cancellationToken);

    public async Task AddSessionAsync(SignInSession session, CancellationToken cancellationToken) =>
        await db.SignInSessions.AddAsync(session, cancellationToken);

    public async Task<bool> TryUseSessionAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.SignInSessions
            .Where(s => s.Id == sessionId && s.UsedAt == null && s.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.UsedAt, now), cancellationToken) == 1;

    /// <summary>A transaction-scoped advisory lock: released at commit or rollback, never left behind.</summary>
    public Task LockFamilyAsync(Guid familyId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({familyId.ToString()}, 2))", cancellationToken);

    public Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.SignInSessions
            .Where(s => s.FamilyId == familyId && s.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now), cancellationToken);

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
