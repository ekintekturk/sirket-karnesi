using FluentValidation;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.History;
using SirketKarnesi.Domain.Jobs;
using SirketKarnesi.Domain.QuotePipeline;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Jobs;

/// <summary>Spec 0007, R4: the template as asked; the fields of the other templates are ignored.</summary>
public sealed record TemplateChoice(AllocationKind Kind, int? Installments, decimal? MonthlyAmount, int? EndYear, int? EndMonth);

public sealed record OpenedJob(Guid Id, string Number);

/// <summary><paramref name="Number"/> is as people read it (İŞ-NNNN).</summary>
public sealed record JobRow(
    Guid Id, string Number, string Title, Guid? QuoteId, string? QuoteNumber, Guid CustomerId, string CustomerName,
    decimal ContractAmount, JobState State, decimal Collected, decimal Remaining, Guid ResponsibleUserId, string ResponsibleName);

/// <summary>R6: the header's active total and count, this month's planned and the overdue amount.</summary>
public sealed record JobPage(
    IReadOnlyList<JobRow> Rows, int TotalRows, int Page, int PageSize, decimal ActiveTotal, int ActiveCount,
    decimal PlannedThisMonth, decimal Overdue);

/// <summary>R5: overdue is computed for the organization's today; spec 0008 adds the line's id, state and collection.</summary>
public sealed record LineEntry(
    Guid Id, int Year, int Month, decimal Amount, RevenueLineState State, bool Overdue, int DaysLate, DateOnly? CollectedOn,
    string? Note);

public sealed record JobSource(Guid QuoteId, string Number, int Revision, decimal Amount);

/// <summary>R7: the job, its source, its template and its lines with this quarter's planned amount.</summary>
/// <remarks>Spec 0008: the version every action names, and what a cancellation would cancel (R6).</remarks>
public sealed record JobDetail(
    JobRow Job, JobSource? Source, int StartYear, int StartMonth, AllocationKind Template, int? Installments,
    decimal? MonthlyAmount, int? EndYear, int? EndMonth, IReadOnlyList<LineEntry> Lines, decimal Overdue,
    int QuarterYear, int Quarter, decimal QuarterPlanned, int Version, int PendingCount, decimal PendingAmount,
    DateOnly Today, DateOnly EarliestCollection);

public sealed record JobLink(Guid QuoteId, Guid JobId, string Number);

/// <summary>R1: from a won quote; amount, customer and responsible person come from the quote.</summary>
[AllowedRoles(Role.Owner)]
public sealed record OpenJobFromQuoteCommand(Guid QuoteId, string Title, int StartYear, int StartMonth, TemplateChoice Template)
    : IRequest<OpenedJob>;

/// <summary>R2: without a quote.</summary>
[AllowedRoles(Role.Owner)]
public sealed record OpenJobCommand(
    Guid CustomerId, string Title, decimal Amount, Guid ResponsibleUserId, int StartYear, int StartMonth, TemplateChoice Template)
    : IRequest<OpenedJob>;

/// <summary>R6, R8: a salesperson sees their own jobs only.</summary>
[AllowedRoles(Role.Owner, Role.Finance, Role.Sales)]
public sealed record ListJobsQuery(Guid? ResponsibleUserId, int Page) : IRequest<JobPage>;

[AllowedRoles(Role.Owner, Role.Finance, Role.Sales)]
public sealed record GetJobQuery(Guid Id) : IRequest<JobDetail>;

/// <summary>R1: the job numbers shown next to won quotes in the pipeline.</summary>
[AllowedRoles(Role.Owner, Role.Finance, Role.Sales)]
public sealed record JobsOfQuotesQuery(IReadOnlyList<Guid> QuoteIds) : IRequest<IReadOnlyList<JobLink>>;

internal static class JobRules
{
    public const int PageSize = 50;

    public static readonly Role[] Responsible = [Role.Owner, Role.Sales];

    public static Error NotFound(string what) => new("not_found", $"The {what} does not exist.");

    public static Error Invalid(string why) => new("validation", why);

    public static Error AlreadyOpened() => new("conflict", "the quote already has a job");

    public static string Describe(Dictionary<string, string> errors) =>
        string.Join("; ", errors.Select(e => $"{e.Key}: {e.Value}"));

    public static DateOnly Today(TimeProvider time, string timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(timeZone)).DateTime);

    public static bool MaySee(ICallerIdentity caller, Guid responsibleUserId) =>
        caller.Role != Role.Sales || caller.UserId == responsibleUserId;

    public static AllocationTemplate Template(TemplateChoice choice) => choice.Kind switch
    {
        AllocationKind.OneOff => AllocationTemplate.OneOff,
        AllocationKind.EqualInstallments => AllocationTemplate.Equal(choice.Installments ?? 0),
        _ => AllocationTemplate.Monthly(choice.MonthlyAmount ?? 0m, new Month(choice.EndYear!.Value, choice.EndMonth!.Value)),
    };

    /// <summary>Spec 0008, R8: collected and remaining from the lines; cancelled lines count in neither.</summary>
    public static JobRow Row(StoredJobRow row) => new(
        row.Id, JobNumber.Display(row.Number), row.Title, row.QuoteId, row.QuoteNumber, row.CustomerId, row.CustomerName,
        row.ContractAmount, row.State, row.Collected, row.Remaining, row.ResponsibleUserId, row.ResponsibleName);

    /// <summary>Checks the draft for this month in the organization's time zone and opens the job.</summary>
    /// <remarks>Spec 0012: the opening's entry, with the quote's number for a quote's job, is saved with the job.</remarks>
    public static async Task<Result<OpenedJob>> OpenAsync(IJobStore store, ICallerTenant tenant, ICallerIdentity caller,
        TimeProvider time, IEventLog log, JobDraft draft, string? quoteNumber, CancellationToken cancellationToken)
    {
        var today = Today(time, await store.TimeZoneAsync(cancellationToken));
        var current = Month.Of(today);
        var errors = Job.Check(draft, current);
        if (errors.Count > 0)
        {
            return Result<OpenedJob>.Failure(Invalid(Describe(errors)));
        }

        var number = await store.NextNumberAsync(cancellationToken);
        var now = time.GetUtcNow();
        var (job, lines) = Job.Open(Guid.CreateVersion7(), tenant.TenantId!.Value, number, draft, current,
            caller.UserId!.Value, now);
        log.Record(EventEntry.JobOpened(job, quoteNumber, caller.UserId!.Value, now));
        return await store.AddJobAsync(job, lines, cancellationToken) switch
        {
            JobSave.Saved => Result<OpenedJob>.Success(new OpenedJob(job.Id, JobNumber.Display(job.Number))),
            JobSave.QuoteHasJob => Result<OpenedJob>.Failure(AlreadyOpened()),
            _ => Result<OpenedJob>.Failure(NotFound("customer, quote or user")),
        };
    }
}

/// <summary>The shape of the template fields; the limits that need the start month are the domain's.</summary>
internal static class TemplateShape
{
    public static bool IsMonth(int year, int month) => year is >= 2000 and <= 9999 && month is >= 1 and <= 12;

    public static bool IsComplete(TemplateChoice? choice) => choice is not null && choice.Kind switch
    {
        AllocationKind.OneOff => true,
        AllocationKind.EqualInstallments => choice.Installments is not null,
        AllocationKind.MonthlyRecurring => choice.MonthlyAmount is not null
            && choice.EndYear is { } y && choice.EndMonth is { } m && IsMonth(y, m),
        _ => false,
    };
}

internal sealed class OpenJobFromQuoteValidator : AbstractValidator<OpenJobFromQuoteCommand>
{
    public OpenJobFromQuoteValidator()
    {
        RuleFor(c => c).Must(c => TemplateShape.IsMonth(c.StartYear, c.StartMonth)).WithMessage("startMonth: a month");
        RuleFor(c => c.Template).Must(TemplateShape.IsComplete).WithMessage("template: incomplete");
        RuleFor(c => c.Template).Must(t => t is null || t.Kind != AllocationKind.MonthlyRecurring)
            .WithMessage("template: monthly recurring is for jobs without a quote");
    }
}

internal sealed class OpenJobValidator : AbstractValidator<OpenJobCommand>
{
    public OpenJobValidator()
    {
        RuleFor(c => c.CustomerId).NotEmpty().WithMessage("customer: required");
        RuleFor(c => c.ResponsibleUserId).NotEmpty().WithMessage("responsible: required");
        RuleFor(c => c).Must(c => TemplateShape.IsMonth(c.StartYear, c.StartMonth)).WithMessage("startMonth: a month");
        RuleFor(c => c.Template).Must(TemplateShape.IsComplete).WithMessage("template: incomplete");
    }
}

internal sealed class OpenJobFromQuoteHandler(
    IJobStore store, ICallerTenant tenant, ICallerIdentity caller, TimeProvider time, IEventLog log)
    : IRequestHandler<OpenJobFromQuoteCommand, OpenedJob>
{
    public async Task<Result<OpenedJob>> HandleAsync(OpenJobFromQuoteCommand request, CancellationToken cancellationToken)
    {
        if (await store.LockQuoteAsync(request.QuoteId, cancellationToken) is not { } quote)
        {
            return Result<OpenedJob>.Failure(JobRules.NotFound("quote"));
        }

        if (quote.State != QuoteState.Won)
        {
            return Result<OpenedJob>.Failure(JobRules.Invalid("quote: only a won quote opens a job"));
        }

        if (quote.HasJob)
        {
            return Result<OpenedJob>.Failure(JobRules.AlreadyOpened());
        }

        var draft = new JobDraft(quote.CustomerId, quote.Id, request.Title, quote.Amount, JobRules.Template(request.Template),
            new Month(request.StartYear, request.StartMonth), quote.ResponsibleUserId);
        return await JobRules.OpenAsync(store, tenant, caller, time, log, draft, quote.Number, cancellationToken);
    }
}

internal sealed class OpenJobHandler(
    IJobStore store, ICallerTenant tenant, ICallerIdentity caller, TimeProvider time, IEventLog log)
    : IRequestHandler<OpenJobCommand, OpenedJob>
{
    public async Task<Result<OpenedJob>> HandleAsync(OpenJobCommand request, CancellationToken cancellationToken)
    {
        if (!await store.CustomerExistsAsync(request.CustomerId, cancellationToken))
        {
            return Result<OpenedJob>.Failure(JobRules.NotFound("customer"));
        }

        if (await store.GetPersonAsync(request.ResponsibleUserId, cancellationToken) is not { } person)
        {
            return Result<OpenedJob>.Failure(JobRules.NotFound("user"));
        }

        if (!JobRules.Responsible.Contains(person.Role))
        {
            return Result<OpenedJob>.Failure(JobRules.Invalid("responsible: an Owner or Sales user"));
        }

        var draft = new JobDraft(request.CustomerId, null, request.Title, request.Amount, JobRules.Template(request.Template),
            new Month(request.StartYear, request.StartMonth), person.Id);
        return await JobRules.OpenAsync(store, tenant, caller, time, log, draft, null, cancellationToken);
    }
}

internal sealed class ListJobsHandler(IJobStore store, ICallerIdentity caller, TimeProvider time)
    : IRequestHandler<ListJobsQuery, JobPage>
{
    public async Task<Result<JobPage>> HandleAsync(ListJobsQuery request, CancellationToken cancellationToken)
    {
        var responsible = caller.Role == Role.Sales ? caller.UserId : request.ResponsibleUserId;
        var page = Math.Max(1, request.Page);
        var stored = await store.ListJobsAsync(responsible, page, JobRules.PageSize, cancellationToken);
        var current = Month.Of(JobRules.Today(time, await store.TimeZoneAsync(cancellationToken)));
        // Spec 0008, M-3: planned keeps collected lines, overdue counts pending lines of ended months on
        // active and completed jobs (a cancelled job has none left); cancelled lines are in neither.
        var lines = await store.PlanLinesAsync(responsible, cancellationToken);
        var planned = lines.Where(l => l.Year == current.Year && l.Month == current.Number).Sum(l => l.Amount);
        var overdue = lines.Where(l => l.State == RevenueLineState.Pending && new Month(l.Year, l.Month) < current)
            .Sum(l => l.Amount);
        return Result<JobPage>.Success(new JobPage(stored.Rows.Select(JobRules.Row).ToList(), stored.TotalRows, page,
            JobRules.PageSize, stored.ActiveTotal, stored.ActiveCount, planned, overdue));
    }
}

internal sealed class GetJobHandler(IJobStore store, ICallerIdentity caller, TimeProvider time)
    : IRequestHandler<GetJobQuery, JobDetail>
{
    public async Task<Result<JobDetail>> HandleAsync(GetJobQuery request, CancellationToken cancellationToken)
    {
        if (await store.GetJobAsync(request.Id, cancellationToken) is not { } row
            || !JobRules.MaySee(caller, row.ResponsibleUserId)
            || await store.GetJobEntityAsync(request.Id, cancellationToken) is not { } job)
        {
            return Result<JobDetail>.Failure(JobRules.NotFound("job"));
        }

        var today = JobRules.Today(time, await store.TimeZoneAsync(cancellationToken));
        var quarter = Quarter.Of(today);
        var lines = (await store.LinesAsync(job.Id, cancellationToken))
            .OrderBy(l => l.Year).ThenBy(l => l.MonthNumber).ThenBy(l => l.Id)
            .Select(l => (Line: l, Status: l.StatusOn(today)))
            .ToList();
        var source = job.QuoteId is { } quoteId && await store.SourceAsync(quoteId, cancellationToken) is { } s
            ? new JobSource(s.QuoteId, s.Number, s.Revision, s.Amount)
            : null;
        var quarterPlanned = lines
            .Where(x => x.Line.State != RevenueLineState.Cancelled && Quarter.Of(x.Line.Month.First) == quarter)
            .Sum(x => x.Line.Amount);
        var pending = lines.Where(x => x.Line.State == RevenueLineState.Pending).ToList();
        return Result<JobDetail>.Success(new JobDetail(JobRules.Row(row), source, job.StartYear, job.StartMonth, job.Template,
            job.Installments, job.MonthlyAmount, job.EndYear, job.EndMonth,
            lines.Select(x => new LineEntry(x.Line.Id, x.Line.Year, x.Line.MonthNumber, x.Line.Amount, x.Line.State,
                x.Status.Overdue, x.Status.DaysLate, x.Line.CollectedOn, x.Line.Note)).ToList(),
            lines.Where(x => x.Status.Overdue).Sum(x => x.Line.Amount), quarter.Year, quarter.Number, quarterPlanned,
            job.Version, pending.Count, pending.Sum(x => x.Line.Amount), today, RevenueLine.EarliestCollection(today)));
    }
}

internal sealed class JobsOfQuotesHandler(IJobStore store, ICallerIdentity caller)
    : IRequestHandler<JobsOfQuotesQuery, IReadOnlyList<JobLink>>
{
    public async Task<Result<IReadOnlyList<JobLink>>> HandleAsync(JobsOfQuotesQuery request, CancellationToken cancellationToken)
    {
        var jobs = request.QuoteIds.Count == 0 ? [] : await store.JobsOfQuotesAsync(request.QuoteIds, cancellationToken);
        return Result<IReadOnlyList<JobLink>>.Success(jobs
            .Where(j => j.QuoteId is not null && JobRules.MaySee(caller, j.ResponsibleUserId))
            .Select(j => new JobLink(j.QuoteId!.Value, j.Id, JobNumber.Display(j.Number)))
            .ToList());
    }
}
