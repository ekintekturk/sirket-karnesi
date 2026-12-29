using System.Globalization;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.History;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.History;

/// <summary>An entry as the history shows it: its time already in the organization's zone, users by current name.</summary>
public sealed record HistoryEntry(Guid Id, string At, EventKind Kind, string ActorName, EventValues Values, string? FromName,
    string? ToName);

/// <summary>Since: the day the record starts, in the organization's time zone (R5).</summary>
public sealed record HistoryPage(string Since, IReadOnlyList<HistoryEntry> Entries, bool HasMore);

/// <summary>Spec 0012, R6, R7: the Owner and Finance read a job's history; Sales sees its own jobs but not their history.</summary>
[AllowedRoles(Role.Owner, Role.Finance, Role.Sales)]
public sealed record JobHistoryQuery(Guid JobId, Guid? Before) : IRequest<HistoryPage>;

/// <summary>Spec 0012, R6, R7: the Owner reads every quote's history, Sales its own quotes'; Finance none.</summary>
[AllowedRoles(Role.Owner, Role.Finance, Role.Sales)]
public sealed record QuoteHistoryQuery(Guid QuoteId, Guid? Before) : IRequest<HistoryPage>;

internal static class HistoryRules
{
    /// <summary>R6, G2: 50 at a time.</summary>
    public const int PageSize = 50;

    public static Error NotFound(string what) => new("not_found", $"The {what} does not exist.");

    public static Error Forbidden() => new("forbidden", "This history is not readable for your role.");

    /// <summary>A Sales user's reads stop at its own records; others are as not found (404).</summary>
    public static bool MaySee(ICallerIdentity caller, Guid responsibleUserId) =>
        caller.Role != Role.Sales || caller.UserId == responsibleUserId;

    public static async Task<Result<HistoryPage>> PageAsync(IHistoryStore store, Guid? jobId, Guid? quoteId, Guid? before,
        CancellationToken cancellationToken)
    {
        var (timeZone, since) = await store.OrganizationAsync(cancellationToken);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        var found = await store.PageAsync(jobId, quoteId, before, PageSize + 1, cancellationToken);
        var entries = found.Take(PageSize).ToList();
        var names = await store.NamesAsync(
            [.. entries.SelectMany(e => new[] { e.ActorUserId, e.Values.FromUserId, e.Values.ToUserId })
                .OfType<Guid>().Distinct()], cancellationToken);
        return Result<HistoryPage>.Success(new HistoryPage(
            Local(since, zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            [.. entries.Select(e => new HistoryEntry(e.Id,
                Local(e.At, zone).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture), e.Kind,
                names.GetValueOrDefault(e.ActorUserId, string.Empty), e.Values,
                Name(names, e.Values.FromUserId), Name(names, e.Values.ToUserId)))],
            found.Count > PageSize));
    }

    /// <summary>AC-9: the wall-clock time in the organization's zone, sent without an offset so no browser converts it.</summary>
    private static DateTime Local(DateTimeOffset at, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(at, zone).DateTime;

    private static string? Name(IReadOnlyDictionary<Guid, string> names, Guid? id) =>
        id is { } known ? names.GetValueOrDefault(known, string.Empty) : null;
}

internal sealed class JobHistoryHandler(IHistoryStore store, ICallerIdentity caller) : IRequestHandler<JobHistoryQuery, HistoryPage>
{
    public async Task<Result<HistoryPage>> HandleAsync(JobHistoryQuery request, CancellationToken cancellationToken)
    {
        if (await store.JobResponsibleAsync(request.JobId, cancellationToken) is not { } responsible
            || !HistoryRules.MaySee(caller, responsible))
        {
            return Result<HistoryPage>.Failure(HistoryRules.NotFound("job"));
        }

        return caller.Role == Role.Sales
            ? Result<HistoryPage>.Failure(HistoryRules.Forbidden())
            : await HistoryRules.PageAsync(store, request.JobId, null, request.Before, cancellationToken);
    }
}

internal sealed class QuoteHistoryHandler(IHistoryStore store, ICallerIdentity caller) : IRequestHandler<QuoteHistoryQuery, HistoryPage>
{
    public async Task<Result<HistoryPage>> HandleAsync(QuoteHistoryQuery request, CancellationToken cancellationToken)
    {
        if (await store.QuoteResponsibleAsync(request.QuoteId, cancellationToken) is not { } responsible
            || !HistoryRules.MaySee(caller, responsible))
        {
            return Result<HistoryPage>.Failure(HistoryRules.NotFound("quote"));
        }

        return caller.Role == Role.Finance
            ? Result<HistoryPage>.Failure(HistoryRules.Forbidden())
            : await HistoryRules.PageAsync(store, null, request.QuoteId, request.Before, cancellationToken);
    }
}
