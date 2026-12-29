using SirketKarnesi.Domain.History;

namespace SirketKarnesi.Application.History;

/// <summary>Spec 0012: the EventLog of the current tenant only (row-level security and filters).</summary>
public interface IHistoryStore
{
    /// <summary>The job's responsible user, or null when there is no such job in this organization.</summary>
    Task<Guid?> JobResponsibleAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>The quote's responsible user, or null when there is no such quote in this organization.</summary>
    Task<Guid?> QuoteResponsibleAsync(Guid quoteId, CancellationToken cancellationToken);

    /// <summary>The organization's time zone and the moment its EventLog starts (R5).</summary>
    Task<(string TimeZone, DateTimeOffset Since)> OrganizationAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Newest first: at most <paramref name="take"/> entries of the job or the quote, older than
    /// <paramref name="before"/> when given (ids are time-ordered).
    /// </summary>
    Task<IReadOnlyList<EventEntry>> PageAsync(Guid? jobId, Guid? quoteId, Guid? before, int take, CancellationToken cancellationToken);

    /// <summary>The current names of these users (G4).</summary>
    Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
