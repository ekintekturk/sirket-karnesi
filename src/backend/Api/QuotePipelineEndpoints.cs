using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.QuotePipeline;
using SirketKarnesi.Domain.Common;

namespace SirketKarnesi.Api;

public sealed record CustomerResponse(Guid Id, string Name, string? Contact, IReadOnlyList<string> Tags);

public sealed record CustomerRequest(string Name, string? Contact, IReadOnlyList<string>? Tags);

public sealed record QuoteRowResponse(
    Guid Id, string Number, string Title, int CurrentRevision, Guid CustomerId, string CustomerName, decimal Amount,
    string State, int? AgeDays, Guid ResponsibleUserId, string ResponsibleName);

public sealed record QuotePageResponse(
    IReadOnlyList<QuoteRowResponse> Rows, decimal OpenTotal, int OpenCount, int TotalRows, int? Page, int PageSize);

public sealed record RevisionResponse(int RevisionNo, decimal Amount, string? ScopeNote, DateOnly CreatedOn);

public sealed record QuoteDetailResponse(QuoteRowResponse Quote, CustomerResponse Customer, IReadOnlyList<RevisionResponse> Revisions);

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
        quotes.MapPost("", OpenQuoteAsync).WithName("OpenQuote")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound);
        quotes.MapPut("/{id:guid}/responsible", HandOverAsync).WithName("HandOverQuote")
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound);
    }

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
        return TypedResults.Ok(new QuotePageResponse(p.Rows.Select(Row).ToList(), p.OpenTotal, p.OpenCount, p.TotalRows, p.Page, p.PageSize));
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
        return TypedResults.Ok(new QuoteDetailResponse(Row(detail.Quote), Card(detail.Customer),
            detail.Revisions.Select(r => new RevisionResponse(r.RevisionNo, r.Amount, r.ScopeNote, r.CreatedOn)).ToList()));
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

    private static QuoteRowResponse Row(QuoteRow row) => new(row.Id, row.Number, row.Title, row.CurrentRevision, row.CustomerId,
        row.CustomerName, row.Amount, row.State.ToString(), row.AgeDays, row.ResponsibleUserId, row.ResponsibleName);

    private static ProblemHttpResult Problem(Error error) => TypedResults.Problem(
        statusCode: error.Code switch
        {
            "forbidden" => StatusCodes.Status403Forbidden,
            "validation" => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status404NotFound,
        },
        detail: error.Code == "validation" ? error.Message : null);
}
