using SirketKarnesi.Domain.Jobs;
using SirketKarnesi.Domain.QuotePipeline;

namespace SirketKarnesi.Domain.History;

/// <summary>
/// Spec 0012, R2: the values an action changed, before and after. Each kind fills its own fields
/// (<see cref="EventEntry"/>'s factories); the rest stay empty. Users are kept by id, their names read at
/// display (G4). Money is <c>decimal</c>, never floating point.
/// </summary>
public sealed record EventValues
{
    public int? LineYear { get; init; }

    public int? LineMonth { get; init; }

    /// <summary>The line's, the contract's, the quote's amount, or the pending amount (complete, cancel).</summary>
    public decimal? Amount { get; init; }

    public decimal? Collected { get; init; }

    /// <summary>A partial collection: what stays pending on the new line.</summary>
    public decimal? Rest { get; init; }

    public DateOnly? Date { get; init; }

    public string? Note { get; init; }

    /// <summary>Lines still pending (complete) or cancelled (cancel).</summary>
    public int? Count { get; init; }

    /// <summary>Cancel: the collected amount that stays.</summary>
    public decimal? StillCollected { get; init; }

    public string? PreviousState { get; init; }

    public int? Revision { get; init; }

    public LossReason? Reason { get; init; }

    public AllocationKind? Template { get; init; }

    public int? Installments { get; init; }

    public decimal? MonthlyAmount { get; init; }

    public int? StartYear { get; init; }

    public int? StartMonth { get; init; }

    public int? EndYear { get; init; }

    public int? EndMonth { get; init; }

    public string? QuoteNumber { get; init; }

    public Guid? FromUserId { get; init; }

    public Guid? ToUserId { get; init; }
}
