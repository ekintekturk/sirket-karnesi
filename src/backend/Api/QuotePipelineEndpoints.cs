using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.History;
using SirketKarnesi.Application.Jobs;
using SirketKarnesi.Application.QuotePipeline;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.QuotePipeline;

namespace SirketKarnesi.Api;

public sealed record CustomerResponse(Guid Id, string Name, string? Contact, IReadOnlyList<string> Tags);

public sealed record CustomerRequest(string Name, string? Contact, IReadOnlyList<string>? Tags);

public sealed record QuoteRowResponse(
    Guid Id, string Number, string Title, int CurrentRevision, Guid CustomerId, string CustomerName, decimal Amount,
    string State, int? AgeDays, Guid ResponsibleUserId, string ResponsibleName, Guid? JobId = null, string? JobNumber = null);

/// <summary>Rates are fractions (0.75 = %75); null when no quote was won or lost this quarter.</summary>
public sealed record FiguresResponse(int Year, int Quarter, int Won, int Lost, decimal? WinRateByCount, decimal? WinRateByAmount);

public sealed record QuotePageResponse(
    IReadOnlyList<QuoteRowResponse> Rows, decimal OpenTotal, int OpenCount, int TotalRows, int? Page, int PageSize,
    FiguresResponse Figures);

public sealed record RevisionResponse(int RevisionNo, decimal Amount, string? ScopeNote, DateOnly CreatedOn);

/// <summary>Outcome: Won, Lost or Abandoned; reason: Price, Competitor, Timing or Other.</summary>
public sealed record QuoteResultResponse(string Outcome, string? Reason, string? Note, DateOnly ClosedOn, string ClosedByName);

public sealed record QuoteDetailResponse(
    QuoteRowResponse Quote, CustomerResponse Customer, IReadOnlyList<RevisionResponse> Revisions, int Version,
    QuoteResultResponse? Result);

public sealed record ReviseRequest(decimal Amount, string? ScopeNote, int Version);

public sealed record SendRequest(int Version);

/// <summary>Outcome: Won, Lost or Abandoned; reason (Lost only): Price, Competitor, Timing or Other.</summary>
public sealed record CloseRequest(string Outcome, string? Reason, string? Note, int Version);

public sealed record QuoteChangedResponse(int Version);

public sealed record OpenQuoteRequest(Guid CustomerId, string Title, decimal Amount, string? ScopeNote, Guid? ResponsibleUserId);

public sealed record OpenedQuoteResponse(Guid Id, string Number);

public sealed record HandOverRequest(Guid ResponsibleUserId);

public sealed record PersonResponse(Guid Id, string Name, string Role);

/// <summary>
/// Spec 0005. Nothing here names an organization: the tenant comes from the verified token only, and
/// another organization's id is answered exactly like an id that does not exist (404).
/// </summary>
internal static class QuotePipelineEndpoints
{
    /// <summary>50 rows a page: far beyond any organization's quotes, and the offset stays small.</summary>
    private const int MaxPage = 100_000;

    public static void MapQuotePipeline(this IEndpointRouteBuilder routes)
    {
        var customers = routes.MapGroup("/api/customers").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);
        customers.MapGet("", FindCustomersAsync).WithName("FindCustomers");
        customers.MapPost("", CreateCustomerAsync).WithName("CreateCustomer")
            .ProducesProblem(StatusCodes.Status400BadRequest);
        customers.MapPut("/{id:guid}", EditCustomerAsync).WithName("EditCustomer")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound);

        var quotes = routes.MapGroup("/api/quotes").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized).ProducesProblem(StatusCodes.Status403Forbidden);
        quotes.MapGet("", ListQuotesAsync).WithName("ListQuotes").ProducesProblem(StatusCodes.Status400BadRequest);
        quotes.MapGet("/responsibles", ListResponsiblesAsync).WithName("ListResponsibles");
        quotes.MapGet("/{id:guid}", GetQuoteAsync).WithName("GetQuote").ProducesProblem(StatusCodes.Status404NotFound);
        quotes.MapGet("/{id:guid}/history", HistoryAsync).WithName("GetQuoteHistory").ProducesProblem(StatusCodes.Status404NotFound);
        quotes.MapPost("", OpenQuoteAsync).WithName("OpenQuote")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound);
        quotes.MapPut("/{id:guid}/responsible", HandOverAsync).WithName("HandOverQuote")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        quotes.MapPost("/{id:guid}/revisions", ReviseAsync).WithName("ReviseQuote")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        quotes.MapPost("/{id:guid}/send", SendAsync).WithName("SendQuote")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        quotes.MapPost("/{id:guid}/close", CloseAsync).WithName("CloseQuote")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>Spec 0006, R1: 409 when the quote changed since the user saw it, or is closed.</summary>
    private static async Task<Results<Ok<QuoteChangedResponse>, ProblemHttpResult>> ReviseAsync(
        IDispatcher dispatcher, Guid id, ReviseRequest body, CancellationToken cancellationToken) =>
        Changed(await dispatcher.SendAsync(new ReviseQuoteCommand(id, body.Amount, body.ScopeNote, body.Version), cancellationToken));

    private static async Task<Results<Ok<QuoteChangedResponse>, ProblemHttpResult>> SendAsync(
        IDispatcher dispatcher, Guid id, SendRequest body, CancellationToken cancellationToken) =>
        Changed(await dispatcher.SendAsync(new SendQuoteCommand(id, body.Version), cancellationToken));

    /// <summary>Spec 0006, R2, R3: an unknown outcome or reason is a field error at its field.</summary>
    private static async Task<Results<Ok<QuoteChangedResponse>, ProblemHttpResult>> CloseAsync(
        IDispatcher dispatcher, Guid id, CloseRequest body, CancellationToken cancellationToken)
    {
        if (!TryName<QuoteState>(body.Outcome, out var outcome) || !outcome.IsClosed())
        {
            return Problem(new Error("validation", "outcome: Won, Lost or Abandoned"));
        }

        LossReason? reason = null;
        if (body.Reason is not null)
        {
            if (!TryName<LossReason>(body.Reason, out var parsed))
            {
                return Problem(new Error("validation", "reason: Price, Competitor, Timing or Other"));
            }

            reason = parsed;
        }

        return Changed(await dispatcher.SendAsync(
            new CloseQuoteCommand(id, outcome, reason, body.Note, body.Version), cancellationToken));
    }

    /// <summary>
    /// The exact name only (trap T20): Enum.TryParse would also take numbers, spaces and comma lists,
    /// OR-ing a list into one value.
    /// </summary>
    private static bool TryName<T>(string? value, out T result)
        where T : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<T>())
        {
            if (string.Equals(candidate.ToString(), value, StringComparison.Ordinal))
            {
                result = candidate;
                return true;
            }
        }

        result = default;
        return false;
    }

    private static Results<Ok<QuoteChangedResponse>, ProblemHttpResult> Changed(Result<QuoteChanged> result) =>
        result.IsSuccess ? TypedResults.Ok(new QuoteChangedResponse(result.Value.Version)) : Problem(result.Error!);

    private static async Task<Results<Ok<IReadOnlyList<CustomerResponse>>, ProblemHttpResult>> FindCustomersAsync(
        IDispatcher dispatcher, [FromQuery] string? search, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new FindCustomersQuery(search), cancellationToken);
        return result.IsSuccess
            ? TypedResults.Ok<IReadOnlyList<CustomerResponse>>(result.Value.Select(Card).ToList())
            : Problem(result.Error!);
    }

    private static async Task<Results<Created<CustomerResponse>, Conflict<CustomerResponse>, ProblemHttpResult>> CreateCustomerAsync(
        IDispatcher dispatcher, CustomerRequest body, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new CreateCustomerCommand(body.Name, body.Contact, body.Tags), cancellationToken);
        if (!result.IsSuccess)
        {
            return Problem(result.Error!);
        }

        if (result.Value is { Saved: { } saved })
        {
            return TypedResults.Created($"/api/customers/{saved.Id}", Card(saved));
        }

        return result.Value.Existing is { } existing ? TypedResults.Conflict(Card(existing)) : DuplicateWithoutCard();
    }

    private static async Task<Results<Ok<CustomerResponse>, Conflict<CustomerResponse>, ProblemHttpResult>> EditCustomerAsync(
        IDispatcher dispatcher, Guid id, CustomerRequest body, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new EditCustomerCommand(id, body.Name, body.Contact, body.Tags), cancellationToken);
        if (!result.IsSuccess)
        {
            return Problem(result.Error!);
        }

        if (result.Value is { Saved: { } saved })
        {
            return TypedResults.Ok(Card(saved));
        }

        return result.Value.Existing is { } existing ? TypedResults.Conflict(Card(existing)) : DuplicateWithoutCard();
    }

    private static async Task<Results<Ok<QuotePageResponse>, ProblemHttpResult>> ListQuotesAsync(
        IDispatcher dispatcher, [FromQuery] string? state, [FromQuery] string? period, [FromQuery] Guid? responsible,
        [FromQuery] int? page, CancellationToken cancellationToken)
    {
        if (page is < 1 or > MaxPage)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, detail: "page: 1 to 100000");
        }

        if (!Enum.TryParse<StateFilter>(state ?? nameof(StateFilter.Open), ignoreCase: true, out var stateFilter)
            || !Enum.IsDefined(stateFilter)
            || !Enum.TryParse<PeriodFilter>(period ?? nameof(PeriodFilter.All), ignoreCase: true, out var periodFilter)
            || !Enum.IsDefined(periodFilter)
            || int.TryParse(state, out _) || int.TryParse(period, out _))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, detail: "Unknown state or period.");
        }

        var result = await dispatcher.SendAsync(new ListQuotesQuery(stateFilter, periodFilter, responsible, page), cancellationToken);
        if (!result.IsSuccess)
        {
            return Problem(result.Error!);
        }

        var p = result.Value;
        var f = p.Figures;
        var jobs = await JobsAsync(dispatcher, p.Rows, cancellationToken);
        return TypedResults.Ok(new QuotePageResponse(p.Rows.Select(r => Row(r, jobs)).ToList(), p.OpenTotal, p.OpenCount, p.TotalRows,
            p.Page, p.PageSize, new FiguresResponse(f.Year, f.Quarter, f.Won, f.Lost, f.WinRateByCount, f.WinRateByAmount)));
    }

    private static async Task<Results<Ok<IReadOnlyList<PersonResponse>>, ProblemHttpResult>> ListResponsiblesAsync(
        IDispatcher dispatcher, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new ListResponsiblesQuery(), cancellationToken);
        return result.IsSuccess
            ? TypedResults.Ok<IReadOnlyList<PersonResponse>>(
                result.Value.Select(p => new PersonResponse(p.Id, p.Name, p.Role.ToString())).ToList())
            : Problem(result.Error!);
    }

    private static async Task<Results<Ok<QuoteDetailResponse>, ProblemHttpResult>> GetQuoteAsync(
        IDispatcher dispatcher, Guid id, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new GetQuoteQuery(id), cancellationToken);
        if (!result.IsSuccess)
        {
            return Problem(result.Error!);
        }

        var detail = result.Value;
        var jobs = await JobsAsync(dispatcher, [detail.Quote], cancellationToken);
        return TypedResults.Ok(new QuoteDetailResponse(Row(detail.Quote, jobs), Card(detail.Customer),
            detail.Revisions.Select(r => new RevisionResponse(r.RevisionNo, r.Amount, r.ScopeNote, r.CreatedOn)).ToList(),
            detail.Version,
            detail.Result is { } r
                ? new QuoteResultResponse(r.Outcome.ToString(), r.Reason?.ToString(), r.Note, r.ClosedOn, r.ClosedByName)
                : null));
    }

    private static async Task<Results<Created<OpenedQuoteResponse>, ProblemHttpResult>> OpenQuoteAsync(
        IDispatcher dispatcher, OpenQuoteRequest body, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(
            new OpenQuoteCommand(body.CustomerId, body.Title, body.Amount, body.ScopeNote, body.ResponsibleUserId), cancellationToken);
        return result.IsSuccess
            ? TypedResults.Created($"/api/quotes/{result.Value.Id}", new OpenedQuoteResponse(result.Value.Id, result.Value.Number))
            : Problem(result.Error!);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> HandOverAsync(
        IDispatcher dispatcher, Guid id, HandOverRequest body, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new HandOverQuoteCommand(id, body.ResponsibleUserId), cancellationToken);
        return result.IsSuccess ? TypedResults.NoContent() : Problem(result.Error!);
    }

    /// <summary>A name taken by a concurrent request whose card cannot be read: refused without a card.</summary>
    private static ProblemHttpResult DuplicateWithoutCard() => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict);

    private static CustomerResponse Card(CustomerCard card) => new(card.Id, card.Name, card.Contact, card.Tags);

    /// <summary>Spec 0007, R1: a won quote's job, asked of the Jobs feature through its request.</summary>
    private static async Task<IReadOnlyDictionary<Guid, JobLink>> JobsAsync(
        IDispatcher dispatcher, IReadOnlyList<QuoteRow> rows, CancellationToken cancellationToken)
    {
        var won = rows.Where(r => r.State == QuoteState.Won).Select(r => r.Id).ToList();
        if (won.Count == 0)
        {
            return new Dictionary<Guid, JobLink>();
        }

        var result = await dispatcher.SendAsync(new JobsOfQuotesQuery(won), cancellationToken);
        return result.IsSuccess ? result.Value.ToDictionary(j => j.QuoteId) : new Dictionary<Guid, JobLink>();
    }

    private static QuoteRowResponse Row(QuoteRow row, IReadOnlyDictionary<Guid, JobLink> jobs) => new(row.Id, row.Number, row.Title,
        row.CurrentRevision, row.CustomerId, row.CustomerName, row.Amount, row.State.ToString(), row.AgeDays, row.ResponsibleUserId,
        row.ResponsibleName, jobs.GetValueOrDefault(row.Id)?.JobId, jobs.GetValueOrDefault(row.Id)?.Number);

    /// <summary>Spec 0012: the quote's history, in the job history's shape.</summary>
    private static async Task<Results<Ok<HistoryResponse>, ProblemHttpResult>> HistoryAsync(
        IDispatcher dispatcher, Guid id, [FromQuery] Guid? before, CancellationToken cancellationToken) =>
        JobEndpoints.History(await dispatcher.SendAsync(new QuoteHistoryQuery(id, before), cancellationToken), Problem);

    private static ProblemHttpResult Problem(Error error) => TypedResults.Problem(
        statusCode: error.Code switch
        {
            "forbidden" => StatusCodes.Status403Forbidden,
            "validation" => StatusCodes.Status400BadRequest,
            "conflict" => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status404NotFound,
        },
        detail: error.Code == "validation" ? error.Message : null);
}
