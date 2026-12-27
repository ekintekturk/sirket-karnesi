using SirketKarnesi.Domain.Jobs;
using SirketKarnesi.Domain.QuotePipeline;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Jobs;

/// <summary>A user named on a job.</summary>
public sealed record JobPerson(Guid Id, string Name, Role Role);

/// <summary>What opening a job needs from its quote, read under the quote's row lock (spec 0007, R1).</summary>
public sealed record QuoteForJob(
    Guid Id, string Number, string Title, QuoteState State, decimal Amount, int CurrentRevision, Guid CustomerId,
    Guid ResponsibleUserId, bool HasJob);

public enum JobSave
{
    Saved,

    /// <summary>The database refused a reference: the customer, quote or a user is not of this tenant.</summary>
    ReferenceNotFound,

    /// <summary>Another request opened a job for this quote first.</summary>
    QuoteHasJob,
}

public sealed record StoredJobRow(
    Guid Id, string Number, string Title, Guid? QuoteId, string? QuoteNumber, Guid CustomerId, string CustomerName,
    decimal ContractAmount, JobState State, Guid ResponsibleUserId, string ResponsibleName);

public sealed record StoredJobPage(IReadOnlyList<StoredJobRow> Rows, int TotalRows, decimal ActiveTotal, int ActiveCount);

/// <summary>A pending line of an active job, for the list's header figures.</summary>
public sealed record StoredLine(int Year, int Month, decimal Amount);

/// <summary>The quote a job came from, as the detail shows it.</summary>
public sealed record StoredJobSource(Guid QuoteId, string Number, int Revision, decimal Amount);

/// <summary>Spec 0007: jobs of the current tenant only (row-level security and filters).</summary>
public interface IJobStore
{
    Task<string> TimeZoneAsync(CancellationToken cancellationToken);

    /// <summary>The quote locked for this request's transaction (<c>FOR UPDATE</c>), read after the lock.</summary>
    Task<QuoteForJob?> LockQuoteAsync(Guid quoteId, CancellationToken cancellationToken);

    Task<bool> CustomerExistsAsync(Guid customerId, CancellationToken cancellationToken);

    Task<JobPerson?> GetPersonAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The next number, under the counter's row lock, in the current transaction (BR-3).</summary>
    Task<JobNumber> NextNumberAsync(CancellationToken cancellationToken);

    Task<JobSave> AddJobAsync(Job job, IReadOnlyList<RevenueLine> lines, CancellationToken cancellationToken);

    Task<StoredJobPage> ListJobsAsync(Guid? responsibleUserId, int page, int pageSize, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredLine>> PendingLinesAsync(Guid? responsibleUserId, CancellationToken cancellationToken);

    Task<StoredJobRow?> GetJobAsync(Guid id, CancellationToken cancellationToken);

    Task<Job?> GetJobEntityAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<RevenueLine>> LinesAsync(Guid jobId, CancellationToken cancellationToken);

    Task<StoredJobSource?> SourceAsync(Guid quoteId, CancellationToken cancellationToken);

    /// <summary>The jobs of the given quotes; a quote without a job is left out.</summary>
    Task<IReadOnlyList<StoredJobRow>> JobsOfQuotesAsync(IReadOnlyList<Guid> quoteIds, CancellationToken cancellationToken);
}
