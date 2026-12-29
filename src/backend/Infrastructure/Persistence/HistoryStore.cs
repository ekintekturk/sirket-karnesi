using Microsoft.EntityFrameworkCore;
using SirketKarnesi.Application.History;
using SirketKarnesi.Domain.History;

namespace SirketKarnesi.Infrastructure.Persistence;

/// <summary>Spec 0012, through the tenant-scoped context: row-level security and the query filters apply.</summary>
internal sealed class HistoryStore(AppDbContext db) : IHistoryStore
{
    public async Task<Guid?> JobResponsibleAsync(Guid jobId, CancellationToken cancellationToken) =>
        await db.Jobs.AsNoTracking().Where(j => j.Id == jobId).Select(j => (Guid?)j.ResponsibleUserId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<Guid?> QuoteResponsibleAsync(Guid quoteId, CancellationToken cancellationToken) =>
        await db.Quotes.AsNoTracking().Where(q => q.Id == quoteId).Select(q => (Guid?)q.ResponsibleUserId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<(string TimeZone, DateTimeOffset Since)> OrganizationAsync(CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.AsNoTracking().Select(o => new { o.TimeZone, o.EventLogSince })
            .SingleAsync(cancellationToken);
        return (organization.TimeZone, organization.EventLogSince);
    }

    /// <summary>uuid order is byte order, which for version 7 ids is time order; the filters still apply to raw SQL.</summary>
    public async Task<IReadOnlyList<EventEntry>> PageAsync(Guid? jobId, Guid? quoteId, Guid? before, int take,
        CancellationToken cancellationToken)
    {
        var entries = jobId is { } job
            ? before is { } older
                ? db.EventEntries.FromSql($"SELECT * FROM event_entries WHERE job_id = {job} AND id < {older}")
                : db.EventEntries.FromSql($"SELECT * FROM event_entries WHERE job_id = {job}")
            : before is { } olderQuote
                ? db.EventEntries.FromSql($"SELECT * FROM event_entries WHERE quote_id = {quoteId!.Value} AND id < {olderQuote}")
                : db.EventEntries.FromSql($"SELECT * FROM event_entries WHERE quote_id = {quoteId!.Value}");
        return await entries.AsNoTracking().OrderByDescending(e => e.Id).Take(take).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        var ids = userIds.ToList();
        return await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, cancellationToken);
    }
}
