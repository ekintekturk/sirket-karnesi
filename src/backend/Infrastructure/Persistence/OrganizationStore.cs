using Microsoft.EntityFrameworkCore;
using Npgsql;
using SirketKarnesi.Application.Tenancy;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Infrastructure.Persistence;

internal sealed class OrganizationStore(AppDbContext db) : IOrganizationStore
{
    public async Task<(Organization Organization, IReadOnlyList<User> Users)?> FindCurrentAsync(
        CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return organization is null
            ? null
            : (organization, await db.Users.AsNoTracking().ToListAsync(cancellationToken));
    }

    private static AddOutcome? OutcomeOf(PostgresException violation) => violation.ConstraintName switch
    {
        AppDbContext.UniqueEmailIndex => AddOutcome.EmailInUse,
        AppDbContext.OrganizationKey => AddOutcome.AlreadyExists,
        _ => null,
    };

    public async Task<AddOutcome> TryAddAsync(
        Organization organization, IReadOnlyList<User> users, CancellationToken cancellationToken)
    {
        db.Organizations.Add(organization);
        db.Users.AddRange(users);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return AddOutcome.Added;
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violation
            && OutcomeOf(violation) is not null)
        {
            return OutcomeOf(violation)!.Value;
        }
    }
}
