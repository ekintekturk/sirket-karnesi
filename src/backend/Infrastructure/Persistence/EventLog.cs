using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.History;

namespace SirketKarnesi.Infrastructure.Persistence;

/// <summary>
/// Spec 0012: stages the entry in the request's context; the action's own <c>SaveChanges</c> writes both inside
/// the tenant transaction. A refused save clears the context, so the entry goes with the action (R3).
/// </summary>
internal sealed class EventLog(AppDbContext db) : IEventLog
{
    public void Record(EventEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        db.EventEntries.Add(entry);
    }
}
