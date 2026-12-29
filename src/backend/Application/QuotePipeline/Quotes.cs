using FluentValidation;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.History;
using SirketKarnesi.Domain.QuotePipeline;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.QuotePipeline;

public enum StateFilter
{
    Open,
    Draft,
    Sent,
    Revising,
    Won,
    Lost,
    Abandoned,
    All,
}

public enum PeriodFilter
{
    All,
    ThisQuarter,
    LastQuarter,
    ThisYear,
}

/// <summary>Age in whole days in the organization's time zone; null for a closed quote.</summary>
public sealed record QuoteRow(
    Guid Id, string Number, string Title, int CurrentRevision, Guid CustomerId, string CustomerName, decimal Amount,
    QuoteState State, int? AgeDays, Guid ResponsibleUserId, string ResponsibleName);

/// <summary>
/// Spec 0006, R5: this quarter's won and lost quotes by closing day; a rate is null ("—") when none is
/// won or lost. Rates are fractions (0.75 = %75).
/// </summary>
public sealed record QuarterFigures(int Year, int Quarter, int Won, int Lost, decimal? WinRateByCount, decimal? WinRateByAmount);

public sealed record QuotePage(
    IReadOnlyList<QuoteRow> Rows, decimal OpenTotal, int OpenCount, int TotalRows, int? Page, int PageSize,
    QuarterFigures Figures);

public sealed record RevisionEntry(int RevisionNo, decimal Amount, string? ScopeNote, DateOnly CreatedOn);

/// <summary>A closed quote's result (spec 0006, R3).</summary>
public sealed record QuoteResult(QuoteState Outcome, LossReason? Reason, string? Note, DateOnly ClosedOn, string ClosedByName);

/// <summary><paramref name="Version"/> is what an action sends back (spec 0006, R4).</summary>
public sealed record QuoteDetail(
    QuoteRow Quote, CustomerCard Customer, IReadOnlyList<RevisionEntry> Revisions, int Version, QuoteResult? Result);

/// <summary>An action's answer: the quote's version after it.</summary>
public sealed record QuoteChanged(int Version);

public sealed record OpenedQuote(Guid Id, string Number);

/// <summary>R5, R6: the pipeline as the caller may see it; a salesperson sees their own quotes only.</summary>
[AllowedRoles(Role.Owner, Role.Sales, Role.Finance)]
public sealed record ListQuotesQuery(StateFilter State, PeriodFilter Period, Guid? ResponsibleUserId, int? Page) : IRequest<QuotePage>;

[AllowedRoles(Role.Owner, Role.Sales, Role.Finance)]
public sealed record GetQuoteQuery(Guid Id) : IRequest<QuoteDetail>;

/// <summary>R1: a salesperson is always the responsible person; the owner may name an Owner or Sales user.</summary>
[AllowedRoles(Role.Owner, Role.Sales)]
public sealed record OpenQuoteCommand(Guid CustomerId, string Title, decimal Amount, string? ScopeNote, Guid? ResponsibleUserId)
    : IRequest<OpenedQuote>;

[AllowedRoles(Role.Owner)]
public sealed record HandOverQuoteCommand(Guid QuoteId, Guid ResponsibleUserId) : IRequest<bool>;

/// <summary>Spec 0006, R1: a new revision; <paramref name="Version"/> is the one the user saw.</summary>
[AllowedRoles(Role.Owner, Role.Sales)]
public sealed record ReviseQuoteCommand(Guid QuoteId, decimal Amount, string? ScopeNote, int Version) : IRequest<QuoteChanged>;

/// <summary>Spec 0006, R2: Draft or Revising becomes Sent.</summary>
[AllowedRoles(Role.Owner, Role.Sales)]
public sealed record SendQuoteCommand(Guid QuoteId, int Version) : IRequest<QuoteChanged>;

/// <summary>Spec 0006, R2, R3: the final result.</summary>
[AllowedRoles(Role.Owner, Role.Sales)]
public sealed record CloseQuoteCommand(Guid QuoteId, QuoteState Outcome, LossReason? Reason, string? Note, int Version)
    : IRequest<QuoteChanged>;

/// <summary>The people a quote can be given to: the responsible filter and the owner's choice.</summary>
[AllowedRoles(Role.Owner, Role.Finance)]
public sealed record ListResponsiblesQuery : IRequest<IReadOnlyList<PipelinePerson>>;

internal static class Pipeline
{
    public const int PageSize = 50;

    public static readonly Role[] Responsible = [Role.Owner, Role.Sales];

    public static readonly QuoteState[] OpenStates = [QuoteState.Draft, QuoteState.Sent, QuoteState.Revising];

    public static DateOnly Today(TimeProvider time, string timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(timeZone)).DateTime);

    public static QuoteRow Row(StoredQuoteRow row, DateOnly today) => new(
        row.Id, row.Number, row.Title, row.CurrentRevision, row.CustomerId, row.CustomerName, row.Amount, row.State,
        OpenStates.Contains(row.State) ? today.DayNumber - row.OpenedOn.DayNumber : null,
        row.ResponsibleUserId, row.ResponsibleName);

    /// <summary>A salesperson's reads are limited to their own quotes; others are as not found.</summary>
    public static bool MaySee(ICallerIdentity caller, Guid responsibleUserId) =>
        caller.Role != Role.Sales || caller.UserId == responsibleUserId;

    public static Error Forbidden(string why) => new("forbidden", why);

    public static Error Invalid(string why) => new("validation", why);

    /// <summary>Spec 0006, R4: closed, or changed since the user saw it.</summary>
    public static Error Changed(string why) => new("conflict", why);

    /// <summary>The locked quote the caller may act on, or why not: not found, or a conflict.</summary>
    public static async Task<(Quote? Quote, Error? Error)> LockAsync(
        IPipelineStore store, ICallerIdentity? caller, Guid id, int? version, CancellationToken cancellationToken)
    {
        if (await store.LockQuoteAsync(id, cancellationToken) is not { } quote
            || (caller is not null && !MaySee(caller, quote.ResponsibleUserId)))
        {
            return (null, Cards.NotFound("quote"));
        }

        if (quote.State.IsClosed())
        {
            return (null, Changed("the quote is closed"));
        }

        return version is { } seen && seen != quote.Version
            ? (null, Changed("the quote has changed"))
            : (quote, null);
    }

    public static Result<QuoteChanged> Saved(QuoteSave outcome, Quote quote) => outcome switch
    {
        QuoteSave.Saved => Result<QuoteChanged>.Success(new QuoteChanged(quote.Version)),
        QuoteSave.Conflict => Result<QuoteChanged>.Failure(Changed("the quote has changed")),
        _ => Result<QuoteChanged>.Failure(Cards.NotFound("quote")),
    };
}

internal sealed class OpenQuoteValidator : AbstractValidator<OpenQuoteCommand>
{
    public OpenQuoteValidator()
    {
        RuleFor(c => c.CustomerId).NotEmpty().WithMessage("customer: required");
        RuleFor(c => c).Must(c => Quote.Check(c.Title, c.Amount, c.ScopeNote).Count == 0)
            .WithMessage(c => Cards.Describe(Quote.Check(c.Title, c.Amount, c.ScopeNote)));
    }
}

internal sealed class OpenQuoteHandler(IPipelineStore store, ICallerTenant tenant, ICallerIdentity caller, TimeProvider time)
    : IRequestHandler<OpenQuoteCommand, OpenedQuote>
{
    public async Task<Result<OpenedQuote>> HandleAsync(OpenQuoteCommand request, CancellationToken cancellationToken)
    {
        var me = caller.UserId!.Value;
        var responsible = request.ResponsibleUserId ?? me;
        if (caller.Role == Role.Sales && responsible != me)
        {
            return Result<OpenedQuote>.Failure(Pipeline.Forbidden("A salesperson opens quotes for themselves only."));
        }

        if (await store.GetCustomerAsync(request.CustomerId, cancellationToken) is null)
        {
            return Result<OpenedQuote>.Failure(Cards.NotFound("customer"));
        }

        if (responsible != me)
        {
            if (await store.GetPersonAsync(responsible, cancellationToken) is not { } person)
            {
                return Result<OpenedQuote>.Failure(Cards.NotFound("user"));
            }

            if (!Pipeline.Responsible.Contains(person.Role))
            {
                return Result<OpenedQuote>.Failure(Pipeline.Invalid("responsible: an Owner or Sales user"));
            }
        }

        var now = time.GetUtcNow();
        var today = Pipeline.Today(time, await store.TimeZoneAsync(cancellationToken));
        var number = await store.NextNumberAsync(today.Year, cancellationToken);
        var (quote, r0) = Quote.Open(Guid.CreateVersion7(), tenant.TenantId!.Value, number, request.CustomerId, request.Title,
            request.Amount, request.ScopeNote, responsible, me, today, now);
        return await store.AddQuoteAsync(quote, r0, cancellationToken) == QuoteSave.Saved
            ? Result<OpenedQuote>.Success(new OpenedQuote(quote.Id, quote.Number))
            : Result<OpenedQuote>.Failure(Cards.NotFound("customer or user"));
    }
}

internal sealed class ListQuotesHandler(IPipelineStore store, ICallerIdentity caller, TimeProvider time)
    : IRequestHandler<ListQuotesQuery, QuotePage>
{
    public async Task<Result<QuotePage>> HandleAsync(ListQuotesQuery request, CancellationToken cancellationToken)
    {
        var today = Pipeline.Today(time, await store.TimeZoneAsync(cancellationToken));
        var (from, before) = Range(request.Period, today);
        var responsible = caller.Role == Role.Sales ? caller.UserId : request.ResponsibleUserId;
        var states = request.State switch
        {
            StateFilter.Open => Pipeline.OpenStates,
            StateFilter.All => Enum.GetValues<QuoteState>(),
            var one => [Enum.Parse<QuoteState>(one.ToString())],
        };
        int? page = request.State == StateFilter.Open ? null : Math.Max(1, request.Page ?? 1);
        var stored = await store.ListQuotesAsync(
            new QuoteSelection(states, from, before, responsible, page, Pipeline.PageSize), cancellationToken);
        var quarter = Quarter.Of(today);
        var figures = await store.FiguresAsync(quarter.First, quarter.Last, responsible, cancellationToken);
        return Result<QuotePage>.Success(new QuotePage(
            stored.Rows.Select(r => Pipeline.Row(r, today)).ToList(), stored.OpenTotal, stored.OpenCount, stored.TotalRows,
            page, Pipeline.PageSize, Figures(quarter, figures)));
    }

    /// <summary>Spec 0006, R5: abandoned quotes count in neither; no won or lost quote gives null.</summary>
    internal static QuarterFigures Figures(Quarter quarter, StoredFigures stored)
    {
        var closed = stored.Won + stored.Lost;
        var amount = stored.WonAmount + stored.LostAmount;
        return new QuarterFigures(quarter.Year, quarter.Number, stored.Won, stored.Lost,
            closed == 0 ? null : (decimal)stored.Won / closed,
            closed == 0 || amount == 0 ? null : stored.WonAmount / amount);
    }

    /// <summary>R5: by the day the quote was opened, in the organization's time zone.</summary>
    internal static (DateOnly? From, DateOnly? Before) Range(PeriodFilter period, DateOnly today)
    {
        var quarter = new DateOnly(today.Year, ((today.Month - 1) / 3 * 3) + 1, 1);
        return period switch
        {
            PeriodFilter.ThisQuarter => (quarter, quarter.AddMonths(3)),
            PeriodFilter.LastQuarter => (quarter.AddMonths(-3), quarter),
            PeriodFilter.ThisYear => (new DateOnly(today.Year, 1, 1), new DateOnly(today.Year + 1, 1, 1)),
            _ => (null, null),
        };
    }
}

internal sealed class GetQuoteHandler(IPipelineStore store, ICallerIdentity caller, TimeProvider time)
    : IRequestHandler<GetQuoteQuery, QuoteDetail>
{
    public async Task<Result<QuoteDetail>> HandleAsync(GetQuoteQuery request, CancellationToken cancellationToken)
    {
        if (await store.GetQuoteAsync(request.Id, cancellationToken) is not { } quote
            || !Pipeline.MaySee(caller, quote.ResponsibleUserId)
            || await store.GetCustomerAsync(quote.CustomerId, cancellationToken) is not { } customer)
        {
            return Result<QuoteDetail>.Failure(Cards.NotFound("quote"));
        }

        var responsible = await store.GetPersonAsync(quote.ResponsibleUserId, cancellationToken);
        var today = Pipeline.Today(time, await store.TimeZoneAsync(cancellationToken));
        var row = Pipeline.Row(new StoredQuoteRow(quote.Id, quote.Number, quote.Title, quote.CurrentRevision, customer.Id,
            customer.Name, quote.Amount, quote.State, quote.OpenedOn, quote.ResponsibleUserId, responsible?.Name ?? string.Empty), today);
        var revisions = (await store.RevisionsAsync(quote.Id, cancellationToken))
            .Select(r => new RevisionEntry(r.RevisionNo, r.Amount, r.ScopeNote, r.CreatedOn)).ToList();
        QuoteResult? result = null;
        if (quote is { ClosedOn: { } closedOn, ClosedByUserId: { } closedBy })
        {
            var closer = await store.GetPersonAsync(closedBy, cancellationToken);
            result = new QuoteResult(quote.State, quote.LossReason, quote.OutcomeNote, closedOn, closer?.Name ?? string.Empty);
        }

        return Result<QuoteDetail>.Success(new QuoteDetail(row, Cards.Of(customer), revisions, quote.Version, result));
    }
}

internal sealed class HandOverQuoteHandler(IPipelineStore store, ICallerIdentity caller, TimeProvider time, IEventLog log)
    : IRequestHandler<HandOverQuoteCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(HandOverQuoteCommand request, CancellationToken cancellationToken)
    {
        var (quote, refused) = await Pipeline.LockAsync(store, null, request.QuoteId, null, cancellationToken);
        if (quote is null)
        {
            return Result<bool>.Failure(refused!);
        }

        if (await store.GetPersonAsync(request.ResponsibleUserId, cancellationToken) is not { } person)
        {
            return Result<bool>.Failure(Cards.NotFound("user"));
        }

        if (!Pipeline.Responsible.Contains(person.Role))
        {
            return Result<bool>.Failure(Pipeline.Invalid("responsible: an Owner or Sales user"));
        }

        if (person.Id == quote.ResponsibleUserId)
        {
            // Spec 0012, G6: the same user changes nothing and leaves no entry.
            return Result<bool>.Success(true);
        }

        log.Record(EventEntry.QuoteHandedOver(quote, person.Id, caller.UserId!.Value, time.GetUtcNow()));
        quote.HandTo(person.Id);
        return await store.SaveQuoteAsync(quote, cancellationToken) == QuoteSave.Saved
            ? Result<bool>.Success(true)
            : Result<bool>.Failure(Cards.NotFound("user"));
    }
}

internal sealed class ListResponsiblesHandler(IPipelineStore store) : IRequestHandler<ListResponsiblesQuery, IReadOnlyList<PipelinePerson>>
{
    public async Task<Result<IReadOnlyList<PipelinePerson>>> HandleAsync(ListResponsiblesQuery request, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<PipelinePerson>>.Success(await store.ListPeopleAsync(Pipeline.Responsible, cancellationToken));
}

internal sealed class ReviseQuoteHandler(IPipelineStore store, ICallerIdentity caller, TimeProvider time)
    : IRequestHandler<ReviseQuoteCommand, QuoteChanged>
{
    public async Task<Result<QuoteChanged>> HandleAsync(ReviseQuoteCommand request, CancellationToken cancellationToken)
    {
        var (quote, refused) = await Pipeline.LockAsync(store, caller, request.QuoteId, request.Version, cancellationToken);
        if (quote is null)
        {
            return Result<QuoteChanged>.Failure(refused!);
        }

        var latest = (await store.RevisionsAsync(quote.Id, cancellationToken)).Single(r => r.RevisionNo == quote.CurrentRevision);
        var errors = Quote.CheckRevision(latest, request.Amount, request.ScopeNote);
        if (errors.Count > 0)
        {
            return Result<QuoteChanged>.Failure(Pipeline.Invalid(Cards.Describe(errors)));
        }

        var today = Pipeline.Today(time, await store.TimeZoneAsync(cancellationToken));
        var revision = quote.Revise(latest, request.Amount, request.ScopeNote, today, time.GetUtcNow(), caller.UserId!.Value);
        return Pipeline.Saved(await store.SaveActionAsync(revision, cancellationToken), quote);
    }
}

internal sealed class SendQuoteHandler(IPipelineStore store, ICallerIdentity caller, TimeProvider time, IEventLog log)
    : IRequestHandler<SendQuoteCommand, QuoteChanged>
{
    public async Task<Result<QuoteChanged>> HandleAsync(SendQuoteCommand request, CancellationToken cancellationToken)
    {
        var (quote, refused) = await Pipeline.LockAsync(store, caller, request.QuoteId, request.Version, cancellationToken);
        if (quote is null)
        {
            return Result<QuoteChanged>.Failure(refused!);
        }

        if (!quote.CanSend)
        {
            return Result<QuoteChanged>.Failure(Pipeline.Changed("the quote is already sent"));
        }

        quote.Send();
        log.Record(EventEntry.QuoteSent(quote, caller.UserId!.Value, time.GetUtcNow()));
        return Pipeline.Saved(await store.SaveActionAsync(null, cancellationToken), quote);
    }
}

internal sealed class CloseQuoteHandler(IPipelineStore store, ICallerIdentity caller, TimeProvider time, IEventLog log)
    : IRequestHandler<CloseQuoteCommand, QuoteChanged>
{
    public async Task<Result<QuoteChanged>> HandleAsync(CloseQuoteCommand request, CancellationToken cancellationToken)
    {
        var (quote, refused) = await Pipeline.LockAsync(store, caller, request.QuoteId, request.Version, cancellationToken);
        if (quote is null)
        {
            return Result<QuoteChanged>.Failure(refused!);
        }

        var errors = Quote.CheckClose(quote.State, request.Outcome, request.Reason, request.Note);
        if (errors.Count > 0)
        {
            return Result<QuoteChanged>.Failure(Pipeline.Invalid(Cards.Describe(errors)));
        }

        var today = Pipeline.Today(time, await store.TimeZoneAsync(cancellationToken));
        var now = time.GetUtcNow();
        log.Record(EventEntry.QuoteClosed(quote, request.Outcome, request.Reason, caller.UserId!.Value, now));
        quote.Close(request.Outcome, request.Reason, request.Note, today, now, caller.UserId!.Value);
        return Pipeline.Saved(await store.SaveActionAsync(null, cancellationToken), quote);
    }
}
