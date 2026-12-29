using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.History;
using SirketKarnesi.Application.Jobs;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Jobs;

namespace SirketKarnesi.Api;

/// <summary>Template: OneOff, EqualInstallments (installments) or MonthlyRecurring (monthlyAmount, endYear, endMonth).</summary>
public sealed record TemplateRequest(string Kind, int? Installments, decimal? MonthlyAmount, int? EndYear, int? EndMonth);

public sealed record OpenJobFromQuoteRequest(string Title, int StartYear, int StartMonth, TemplateRequest Template);

public sealed record OpenJobRequest(
    Guid CustomerId, string Title, decimal Amount, Guid ResponsibleUserId, int StartYear, int StartMonth, TemplateRequest Template);

/// <summary><paramref name="Number"/> as people read it: İŞ-NNNN.</summary>
public sealed record OpenedJobResponse(Guid Id, string Number);

public sealed record JobRowResponse(
    Guid Id, string Number, string Title, Guid? QuoteId, string? QuoteNumber, Guid CustomerId, string CustomerName,
    decimal ContractAmount, string State, decimal Collected, decimal Remaining, Guid ResponsibleUserId, string ResponsibleName);

public sealed record JobPageResponse(
    IReadOnlyList<JobRowResponse> Rows, int TotalRows, int Page, int PageSize, decimal ActiveTotal, int ActiveCount,
    decimal PlannedThisMonth, decimal Overdue);

/// <summary>
/// Overdue is computed for today in the organization's time zone; days count from the month's last day.
/// State: Pending, Collected or Cancelled; CollectedOn as YYYY-MM-DD (spec 0008).
/// </summary>
public sealed record RevenueLineResponse(
    Guid Id, int Year, int Month, decimal Amount, string State, bool Overdue, int DaysLate, string? CollectedOn, string? Note);

public sealed record JobSourceResponse(Guid QuoteId, string Number, int Revision, decimal Amount);

/// <summary>
/// Version: what every action on the job names (spec 0008); pending count and amount: what a cancel cancels;
/// today and the earliest collection date in the organization's time zone, as YYYY-MM-DD (R2).
/// </summary>
public sealed record JobDetailResponse(
    JobRowResponse Job, JobSourceResponse? Source, int StartYear, int StartMonth, string Template, int? Installments,
    decimal? MonthlyAmount, int? EndYear, int? EndMonth, IReadOnlyList<RevenueLineResponse> Lines, decimal Overdue,
    int QuarterYear, int Quarter, decimal QuarterPlanned, int Version, int PendingCount, decimal PendingAmount, string Today,
    string EarliestCollection);

/// <summary>Date as YYYY-MM-DD; amount as a culture-invariant string ("10000.50"); the job version the caller saw.</summary>
public sealed record CollectRequest(string Date, string Amount, string? Note, int Version);

public sealed record JobVersionRequest(int Version);

public sealed record JobChangedResponse(int Version);

/// <summary>CountsIn: the month the collection counts in (BR-14).</summary>
public sealed record CollectionPreviewResponse(decimal Collected, decimal Rest, int CountsInYear, int CountsInMonth);

/// <summary>Spec 0012, R2: the values of an entry; amounts as decimals, a date as YYYY-MM-DD, users by current name.</summary>
public sealed record HistoryValuesResponse(
    int? LineYear, int? LineMonth, decimal? Amount, decimal? Collected, decimal? Rest, string? Date, string? Note, int? Count,
    decimal? StillCollected, string? PreviousState, int? Revision, string? Reason, string? Template, int? Installments,
    decimal? MonthlyAmount, int? StartYear, int? StartMonth, int? EndYear, int? EndMonth, string? QuoteNumber, string? FromName,
    string? ToName);

/// <summary>At: the organization's wall-clock time as YYYY-MM-DDTHH:mm, with no offset (AC-9).</summary>
public sealed record HistoryEntryResponse(Guid Id, string At, string Kind, string ActorName, HistoryValuesResponse Values);

/// <summary>Since: the day the record starts (R5); newest first, 50 at a time; the next page is asked with ?before=the last id.</summary>
public sealed record HistoryResponse(string Since, IReadOnlyList<HistoryEntryResponse> Entries, bool HasMore);

/// <summary>
/// Spec 0007. Nothing here names an organization: the tenant comes from the verified token only, and
/// another organization's id is answered exactly like an id that does not exist (404).
/// </summary>
internal static class JobEndpoints
{
    private const int MaxPage = 100_000;

    public static void MapJobs(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/api/quotes/{id:guid}/job", OpenFromQuoteAsync).WithName("OpenJobFromQuote").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        var jobs = routes.MapGroup("/api/jobs").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);
        jobs.MapGet("", ListAsync).WithName("ListJobs").ProducesProblem(StatusCodes.Status400BadRequest);
        jobs.MapGet("/{id:guid}", GetAsync).WithName("GetJob").ProducesProblem(StatusCodes.Status404NotFound);
        jobs.MapGet("/{id:guid}/history", HistoryAsync).WithName("GetJobHistory").ProducesProblem(StatusCodes.Status404NotFound);
        jobs.MapPost("", OpenAsync).WithName("OpenJob")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound);

        // Spec 0008. A refusal (409) carries its code: line_collected, job_cancelled or state_changed.
        var actions = jobs.MapGroup("").ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        actions.MapPost("/{id:guid}/lines/{lineId:guid}/collection", CollectAsync).WithName("CollectLine")
            .ProducesProblem(StatusCodes.Status400BadRequest);
        actions.MapGet("/{id:guid}/lines/{lineId:guid}/collection/preview", PreviewAsync).WithName("PreviewCollection")
            .ProducesProblem(StatusCodes.Status400BadRequest);
        actions.MapDelete("/{id:guid}/lines/{lineId:guid}/collection", UndoAsync).WithName("UndoCollection");
        actions.MapPost("/{id:guid}/complete", CompleteAsync).WithName("CompleteJob");
        actions.MapPost("/{id:guid}/cancel", CancelAsync).WithName("CancelJob");
    }

    private static async Task<Results<Ok<JobChangedResponse>, ProblemHttpResult>> CollectAsync(
        IDispatcher dispatcher, Guid id, Guid lineId, CollectRequest body, CancellationToken cancellationToken)
    {
        if (!TryDate(body.Date, out var date) || !TryAmount(body.Amount, out var amount))
        {
            return Problem(new Error("validation", "date: YYYY-MM-DD; amount: digits with an optional '.' and decimals"));
        }

        return Changed(await dispatcher.SendAsync(
            new CollectLineCommand(id, lineId, date, amount, body.Note, body.Version), cancellationToken));
    }

    private static async Task<Results<Ok<CollectionPreviewResponse>, ProblemHttpResult>> PreviewAsync(
        IDispatcher dispatcher, Guid id, Guid lineId, [FromQuery] string? date, [FromQuery] string? amount,
        CancellationToken cancellationToken)
    {
        if (!TryDate(date, out var day) || !TryAmount(amount, out var value))
        {
            return Problem(new Error("validation", "date: YYYY-MM-DD; amount: digits with an optional '.' and decimals"));
        }

        var result = await dispatcher.SendAsync(new PreviewCollectionQuery(id, lineId, day, value), cancellationToken);
        return result.IsSuccess
            ? TypedResults.Ok(new CollectionPreviewResponse(result.Value.Collected, result.Value.Rest, result.Value.CountsInYear,
                result.Value.CountsInMonth))
            : Problem(result.Error!);
    }

    private static async Task<Results<Ok<JobChangedResponse>, ProblemHttpResult>> UndoAsync(
        IDispatcher dispatcher, Guid id, Guid lineId, [FromQuery] int version, CancellationToken cancellationToken) =>
        Changed(await dispatcher.SendAsync(new UndoCollectionCommand(id, lineId, version), cancellationToken));

    private static async Task<Results<Ok<JobChangedResponse>, ProblemHttpResult>> CompleteAsync(
        IDispatcher dispatcher, Guid id, JobVersionRequest body, CancellationToken cancellationToken) =>
        Changed(await dispatcher.SendAsync(new CompleteJobCommand(id, body.Version), cancellationToken));

    private static async Task<Results<Ok<JobChangedResponse>, ProblemHttpResult>> CancelAsync(
        IDispatcher dispatcher, Guid id, JobVersionRequest body, CancellationToken cancellationToken) =>
        Changed(await dispatcher.SendAsync(new CancelJobCommand(id, body.Version), cancellationToken));

    private static async Task<Results<Ok<HistoryResponse>, ProblemHttpResult>> HistoryAsync(
        IDispatcher dispatcher, Guid id, [FromQuery] Guid? before, CancellationToken cancellationToken) =>
        History(await dispatcher.SendAsync(new JobHistoryQuery(id, before), cancellationToken), Problem);

    /// <summary>Spec 0012: one shape for the job's and the quote's history.</summary>
    internal static Results<Ok<HistoryResponse>, ProblemHttpResult> History(Result<HistoryPage> result,
        Func<Error, ProblemHttpResult> problem)
    {
        if (!result.IsSuccess)
        {
            return problem(result.Error!);
        }

        var page = result.Value;
        return TypedResults.Ok(new HistoryResponse(page.Since, [.. page.Entries.Select(e => new HistoryEntryResponse(e.Id, e.At,
            e.Kind.ToString(), e.ActorName, new HistoryValuesResponse(e.Values.LineYear, e.Values.LineMonth, e.Values.Amount,
                e.Values.Collected, e.Values.Rest, e.Values.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), e.Values.Note,
                e.Values.Count, e.Values.StillCollected, e.Values.PreviousState, e.Values.Revision, e.Values.Reason?.ToString(),
                e.Values.Template?.ToString(), e.Values.Installments, e.Values.MonthlyAmount, e.Values.StartYear, e.Values.StartMonth,
                e.Values.EndYear, e.Values.EndMonth, e.Values.QuoteNumber, e.FromName, e.ToName)))], page.HasMore));
    }

    private static Results<Ok<JobChangedResponse>, ProblemHttpResult> Changed(Result<JobChanged> result) =>
        result.IsSuccess ? TypedResults.Ok(new JobChangedResponse(result.Value.Version)) : Problem(result.Error!);

    private static bool TryDate(string? text, out DateOnly date) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    /// <summary>Plain digits and an optional point (trap T4: never the server's culture); the limits are the domain's.</summary>
    private static bool TryAmount(string? text, out decimal amount)
    {
        amount = 0m;
        return text is { Length: > 0 and <= 20 }
            && text.All(c => char.IsAsciiDigit(c) || c == '.')
            && decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount);
    }

    /// <summary>R1: 409 when the quote already has a job.</summary>
    private static async Task<Results<Created<OpenedJobResponse>, ProblemHttpResult>> OpenFromQuoteAsync(
        IDispatcher dispatcher, Guid id, OpenJobFromQuoteRequest body, CancellationToken cancellationToken)
    {
        if (!TryTemplate(body.Template, out var template))
        {
            return Problem(new Error("validation", "template: OneOff, EqualInstallments or MonthlyRecurring"));
        }

        return Opened(await dispatcher.SendAsync(
            new OpenJobFromQuoteCommand(id, body.Title, body.StartYear, body.StartMonth, template), cancellationToken));
    }

    private static async Task<Results<Created<OpenedJobResponse>, ProblemHttpResult>> OpenAsync(
        IDispatcher dispatcher, OpenJobRequest body, CancellationToken cancellationToken)
    {
        if (!TryTemplate(body.Template, out var template))
        {
            return Problem(new Error("validation", "template: OneOff, EqualInstallments or MonthlyRecurring"));
        }

        return Opened(await dispatcher.SendAsync(new OpenJobCommand(body.CustomerId, body.Title, body.Amount,
            body.ResponsibleUserId, body.StartYear, body.StartMonth, template), cancellationToken));
    }

    private static async Task<Results<Ok<JobPageResponse>, ProblemHttpResult>> ListAsync(
        IDispatcher dispatcher, [FromQuery] Guid? responsible, [FromQuery] int? page, CancellationToken cancellationToken)
    {
        if (page is < 1 or > MaxPage)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, detail: "page: 1 to 100000");
        }

        var result = await dispatcher.SendAsync(new ListJobsQuery(responsible, page ?? 1), cancellationToken);
        if (!result.IsSuccess)
        {
            return Problem(result.Error!);
        }

        var p = result.Value;
        return TypedResults.Ok(new JobPageResponse(p.Rows.Select(Row).ToList(), p.TotalRows, p.Page, p.PageSize, p.ActiveTotal,
            p.ActiveCount, p.PlannedThisMonth, p.Overdue));
    }

    private static async Task<Results<Ok<JobDetailResponse>, ProblemHttpResult>> GetAsync(
        IDispatcher dispatcher, Guid id, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new GetJobQuery(id), cancellationToken);
        if (!result.IsSuccess)
        {
            return Problem(result.Error!);
        }

        var d = result.Value;
        return TypedResults.Ok(new JobDetailResponse(Row(d.Job),
            d.Source is { } s ? new JobSourceResponse(s.QuoteId, s.Number, s.Revision, s.Amount) : null,
            d.StartYear, d.StartMonth, d.Template.ToString(), d.Installments, d.MonthlyAmount, d.EndYear, d.EndMonth,
            d.Lines.Select(l => new RevenueLineResponse(l.Id, l.Year, l.Month, l.Amount, l.State.ToString(), l.Overdue, l.DaysLate,
                l.CollectedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), l.Note)).ToList(),
            d.Overdue, d.QuarterYear, d.Quarter, d.QuarterPlanned, d.Version, d.PendingCount, d.PendingAmount,
            d.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            d.EarliestCollection.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
    }

    /// <summary>The exact name only (trap T20).</summary>
    private static bool TryTemplate(TemplateRequest? request, out TemplateChoice choice)
    {
        choice = null!;
        if (request is null)
        {
            return false;
        }

        foreach (var kind in Enum.GetValues<AllocationKind>())
        {
            if (string.Equals(kind.ToString(), request.Kind, StringComparison.Ordinal))
            {
                choice = new TemplateChoice(kind, request.Installments, request.MonthlyAmount, request.EndYear, request.EndMonth);
                return true;
            }
        }

        return false;
    }

    private static Results<Created<OpenedJobResponse>, ProblemHttpResult> Opened(Result<OpenedJob> result) =>
        result.IsSuccess
            ? TypedResults.Created($"/api/jobs/{result.Value.Id}", new OpenedJobResponse(result.Value.Id, result.Value.Number))
            : Problem(result.Error!);

    private static JobRowResponse Row(JobRow r) => new(r.Id, r.Number, r.Title, r.QuoteId, r.QuoteNumber, r.CustomerId,
        r.CustomerName, r.ContractAmount, r.State.ToString(), r.Collected, r.Remaining, r.ResponsibleUserId, r.ResponsibleName);

    private static readonly string[] Refusals = ["line_collected", "job_cancelled", "state_changed"];

    /// <summary>A refusal of spec 0008 carries its code, so the screen can say which (plan 0008, L-2).</summary>
    private static ProblemHttpResult Problem(Error error) => TypedResults.Problem(
        statusCode: error.Code switch
        {
            "forbidden" => StatusCodes.Status403Forbidden,
            "validation" => StatusCodes.Status400BadRequest,
            "conflict" => StatusCodes.Status409Conflict,
            _ when Refusals.Contains(error.Code) => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status404NotFound,
        },
        detail: error.Code == "validation" ? error.Message : null,
        extensions: Refusals.Contains(error.Code) ? new Dictionary<string, object?> { ["code"] = error.Code } : null);
}
