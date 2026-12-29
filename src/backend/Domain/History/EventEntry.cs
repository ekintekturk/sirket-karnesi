using SirketKarnesi.Domain.Jobs;
using SirketKarnesi.Domain.QuotePipeline;

namespace SirketKarnesi.Domain.History;

/// <summary>Spec 0012, R1: the actions that leave an entry.</summary>
public enum EventKind
{
    JobOpened,
    LineCollected,
    CollectionUndone,
    JobCompleted,
    JobCancelled,
    QuoteSent,
    QuoteHandedOver,
    QuoteWon,
    QuoteLost,
    QuoteAbandoned,
}

/// <summary>
/// One entry of the EventLog (spec 0012): who did what, when, to which job or quote, with the values the
/// action changed (R2). Append-only (R4): no setter and no method changes it once made, and the database
/// grants no UPDATE or DELETE. Every "before" value is taken before the action changes the entity.
/// </summary>
public sealed class EventEntry
{
    /// <summary>For the database mapping only.</summary>
    private EventEntry()
    {
        Values = new EventValues();
    }

    private EventEntry(Guid tenantId, EventKind kind, Guid actorUserId, DateTimeOffset at, Guid? jobId, Guid? quoteId,
        Guid? lineId, EventValues values)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(tenantId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(actorUserId, Guid.Empty);
        if (jobId.HasValue == quoteId.HasValue || (lineId.HasValue && !jobId.HasValue))
        {
            throw new ArgumentException("An entry is about exactly one job or quote; a line only with its job.");
        }

        Id = Guid.CreateVersion7(at);
        TenantId = tenantId;
        Kind = kind;
        ActorUserId = actorUserId;
        At = at;
        JobId = jobId;
        QuoteId = quoteId;
        LineId = lineId;
        Values = values;
    }

    /// <summary>Time-ordered (UUID v7), so the newest entries come first by id.</summary>
    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public EventKind Kind { get; private set; }

    public Guid ActorUserId { get; private set; }

    public DateTimeOffset At { get; private set; }

    public Guid? JobId { get; private set; }

    public Guid? QuoteId { get; private set; }

    public Guid? LineId { get; private set; }

    public EventValues Values { get; private set; }

    /// <summary>R2: contract amount, template, start month and, for a quote's job, the quote number.</summary>
    public static EventEntry JobOpened(Job job, string? quoteNumber, Guid actorUserId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(job);
        return new EventEntry(job.TenantId, EventKind.JobOpened, actorUserId, at, job.Id, null, null, new EventValues
        {
            Amount = job.ContractAmount,
            Template = job.Template,
            Installments = job.Installments,
            MonthlyAmount = job.MonthlyAmount,
            StartYear = job.StartYear,
            StartMonth = job.StartMonth,
            EndYear = job.EndYear,
            EndMonth = job.EndMonth,
            QuoteNumber = quoteNumber,
        });
    }

    /// <summary>R2: taken before <see cref="RevenueLine.Collect"/>; the rest is what a partial collection leaves.</summary>
    public static EventEntry Collected(RevenueLine line, DateOnly date, decimal amount, string? note, Guid actorUserId,
        DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new EventEntry(line.TenantId, EventKind.LineCollected, actorUserId, at, line.JobId, null, line.Id, new EventValues
        {
            LineYear = line.Year,
            LineMonth = line.MonthNumber,
            Amount = line.Amount,
            Collected = amount,
            Rest = line.Amount - amount,
            Date = date,
            Note = RevenueLine.CleanNote(note),
        });
    }

    /// <summary>R2: taken before <see cref="RevenueLine.Undo"/>, which clears the date and the note.</summary>
    public static EventEntry CollectionUndone(RevenueLine line, Guid actorUserId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new EventEntry(line.TenantId, EventKind.CollectionUndone, actorUserId, at, line.JobId, null, line.Id, new EventValues
        {
            LineYear = line.Year,
            LineMonth = line.MonthNumber,
            Collected = line.Amount,
            Date = line.CollectedOn,
            Note = line.Note,
        });
    }

    /// <summary>R2: the pending lines that stay collectable.</summary>
    public static EventEntry JobCompleted(Job job, IEnumerable<RevenueLine> lines, Guid actorUserId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(job);
        var pending = Pending(lines);
        return new EventEntry(job.TenantId, EventKind.JobCompleted, actorUserId, at, job.Id, null, null, new EventValues
        {
            Count = pending.Count,
            Amount = pending.Sum(l => l.Amount),
        });
    }

    /// <summary>R2: taken before <see cref="Job.Cancel"/>: the state before, the lines it cancels, what stays collected.</summary>
    public static EventEntry JobCancelled(Job job, IEnumerable<RevenueLine> lines, Guid actorUserId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(lines);
        var all = lines.ToList();
        var pending = Pending(all);
        return new EventEntry(job.TenantId, EventKind.JobCancelled, actorUserId, at, job.Id, null, null, new EventValues
        {
            PreviousState = job.State.ToString(),
            Count = pending.Count,
            Amount = pending.Sum(l => l.Amount),
            StillCollected = all.Where(l => l.State == RevenueLineState.Collected).Sum(l => l.Amount),
        });
    }

    /// <summary>R2: the revision and amount sent.</summary>
    public static EventEntry QuoteSent(Quote quote, Guid actorUserId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return new EventEntry(quote.TenantId, EventKind.QuoteSent, actorUserId, at, null, quote.Id, null, new EventValues
        {
            Revision = quote.CurrentRevision,
            Amount = quote.Amount,
        });
    }

    /// <summary>R2: taken before <see cref="Quote.HandTo"/>; handing to the same user is no change and no entry (G6).</summary>
    public static EventEntry QuoteHandedOver(Quote quote, Guid toUserId, Guid actorUserId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (quote.ResponsibleUserId == toUserId)
        {
            throw new ArgumentException("Handing a quote to its current responsible user changes nothing.", nameof(toUserId));
        }

        return new EventEntry(quote.TenantId, EventKind.QuoteHandedOver, actorUserId, at, null, quote.Id, null, new EventValues
        {
            FromUserId = quote.ResponsibleUserId,
            ToUserId = toUserId,
        });
    }

    /// <summary>R2: the latest revision and amount, and for lost the reason (BR-6).</summary>
    public static EventEntry QuoteClosed(Quote quote, QuoteState outcome, LossReason? reason, Guid actorUserId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var kind = outcome switch
        {
            QuoteState.Won => EventKind.QuoteWon,
            QuoteState.Lost => EventKind.QuoteLost,
            QuoteState.Abandoned => EventKind.QuoteAbandoned,
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Only a closing outcome."),
        };
        return new EventEntry(quote.TenantId, kind, actorUserId, at, null, quote.Id, null, new EventValues
        {
            Revision = quote.CurrentRevision,
            Amount = quote.Amount,
            Reason = kind == EventKind.QuoteLost ? reason : null,
        });
    }

    private static List<RevenueLine> Pending(IEnumerable<RevenueLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return [.. lines.Where(l => l.State == RevenueLineState.Pending)];
    }
}
