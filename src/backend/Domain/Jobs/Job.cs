namespace SirketKarnesi.Domain.Jobs;

public enum JobState
{
    Active,
    Completed,
    Cancelled,
}

/// <summary>What the person opening a job chose (spec 0007, R1, R2, R4).</summary>
public sealed record JobDraft(
    Guid CustomerId, Guid? QuoteId, string Title, decimal Amount, AllocationTemplate Template, Month Start,
    Guid ResponsibleUserId);

/// <summary>A job and its revenue plan (docs/domain.md, BR-7…BR-12).</summary>
public sealed class Job
{
    public const int TitleMaxLength = 200;
    public const decimal MaxAmount = 999_999_999_999m;
    public const int MonthsBack = 12;
    public const int MonthsAhead = 24;

    /// <summary>For the database mapping only.</summary>
    private Job()
    {
        Number = string.Empty;
        Title = string.Empty;
    }

    private Job(Guid id, Guid tenantId, JobNumber number, JobDraft draft, decimal contractAmount, Guid createdByUserId,
        DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        Number = number.ToString();
        Sequence = number.Sequence;
        CustomerId = draft.CustomerId;
        QuoteId = draft.QuoteId;
        Title = draft.Title.Trim();
        ContractAmount = contractAmount;
        State = JobState.Active;
        StartYear = draft.Start.Year;
        StartMonth = draft.Start.Number;
        Template = draft.Template.Kind;
        Installments = draft.Template.Kind == AllocationKind.EqualInstallments ? draft.Template.Installments : null;
        MonthlyAmount = draft.Template.Kind == AllocationKind.MonthlyRecurring ? draft.Template.MonthlyAmount : null;
        EndYear = draft.Template.EndMonth?.Year;
        EndMonth = draft.Template.EndMonth?.Number;
        ResponsibleUserId = draft.ResponsibleUserId;
        CreatedByUserId = createdByUserId;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Number { get; private set; }

    public int Sequence { get; private set; }

    public Guid CustomerId { get; private set; }

    /// <summary>The won quote it came from; at most one job per quote.</summary>
    public Guid? QuoteId { get; private set; }

    public string Title { get; private set; }

    public decimal ContractAmount { get; private set; }

    public JobState State { get; private set; }

    /// <summary>Raised by every write to the job or one of its lines; an action names the one it saw (spec 0008, H-1).</summary>
    public int Version { get; private set; }

    public int StartYear { get; private set; }

    public int StartMonth { get; private set; }

    public AllocationKind Template { get; private set; }

    public int? Installments { get; private set; }

    public decimal? MonthlyAmount { get; private set; }

    public int? EndYear { get; private set; }

    public int? EndMonth { get; private set; }

    public Guid ResponsibleUserId { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Month Start => new(StartYear, StartMonth);

    public static bool IsValidAmount(decimal amount) =>
        amount > 0 && amount <= MaxAmount && decimal.Truncate(amount) == amount;

    /// <summary>Field → reason; empty when valid. <paramref name="current"/> is this month in the organization's time zone.</summary>
    public static Dictionary<string, string> Check(JobDraft draft, Month current)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var errors = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(draft.Title))
        {
            errors["title"] = "required";
        }
        else if (draft.Title.Trim().Length > TitleMaxLength)
        {
            errors["title"] = "too long";
        }

        if (draft.Start < current.Plus(-MonthsBack) || draft.Start > current.Plus(MonthsAhead))
        {
            errors["startMonth"] = "12 months back to 24 months ahead";
        }

        if (draft.Template.Kind != AllocationKind.MonthlyRecurring && !IsValidAmount(draft.Amount))
        {
            errors["amount"] = "whole lira above zero, at most 999,999,999,999";
        }

        foreach (var (field, reason) in draft.Template.Check(draft.Amount, draft.Start))
        {
            errors.TryAdd(field, reason);
        }

        return errors;
    }

    /// <summary>Opens an active job with its pending lines; the application has checked the draft.</summary>
    public static (Job Job, IReadOnlyList<RevenueLine> Lines) Open(Guid id, Guid tenantId, JobNumber number, JobDraft draft,
        Month current, Guid createdByUserId, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(tenantId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(draft.CustomerId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(draft.ResponsibleUserId, Guid.Empty);
        var errors = Check(draft, current);
        if (errors.Count > 0)
        {
            throw new ArgumentException($"Invalid job: {string.Join(", ", errors.Keys)}.");
        }

        var amount = draft.Template.ContractAmount(draft.Amount, draft.Start);
        var job = new Job(id, tenantId, number, draft, amount, createdByUserId, createdAt);
        var lines = draft.Template.Allocate(amount, draft.Start).Select(l => RevenueLine.Plan(tenantId, id, l)).ToList();
        return (job, lines);
    }

    /// <summary>R1, R6: nothing is collected on a cancelled job.</summary>
    public bool CanCollect => State != JobState.Cancelled;

    /// <summary>R4: a collection is undone on an active or completed job.</summary>
    public bool CanUndo => State != JobState.Cancelled;

    public bool CanComplete => State == JobState.Active;

    public bool CanCancel => State != JobState.Cancelled;

    /// <summary>A line of this job was written: the version the next action must name moves on.</summary>
    public void Touch() => Version++;

    /// <summary>R5, R7: an active job becomes completed; its pending lines stay collectable.</summary>
    public void Complete()
    {
        if (!CanComplete)
        {
            throw new InvalidOperationException("Only an active job can be completed.");
        }

        State = JobState.Completed;
        Touch();
    }

    /// <summary>R6, BR-9: the job and its pending lines are cancelled; collected lines stay.</summary>
    public void Cancel(IEnumerable<RevenueLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (!CanCancel)
        {
            throw new InvalidOperationException("A cancelled job cannot be cancelled again.");
        }

        foreach (var line in lines)
        {
            if (line.JobId != Id)
            {
                throw new ArgumentException("A line of another job.", nameof(lines));
            }

            if (line.State == RevenueLineState.Pending)
            {
                line.Cancel();
            }
        }

        State = JobState.Cancelled;
        Touch();
    }
}
