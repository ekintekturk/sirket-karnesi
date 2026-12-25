namespace SirketKarnesi.Domain.QuotePipeline;

/// <summary>One version of a quote (BR-5): append-only, never changed or deleted.</summary>
public sealed class QuoteRevision
{
    public const int ScopeNoteMaxLength = 2000;

    internal QuoteRevision(Guid id, Guid tenantId, Guid quoteId, int revisionNo, decimal amount, string? scopeNote,
        DateOnly createdOn, DateTimeOffset createdAt, Guid createdByUserId)
    {
        Id = id;
        TenantId = tenantId;
        QuoteId = quoteId;
        RevisionNo = revisionNo;
        Amount = amount;
        ScopeNote = scopeNote;
        CreatedOn = createdOn;
        CreatedAt = createdAt;
        CreatedByUserId = createdByUserId;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid QuoteId { get; private set; }

    public int RevisionNo { get; private set; }

    public decimal Amount { get; private set; }

    public string? ScopeNote { get; private set; }

    /// <summary>The day in the organization's time zone.</summary>
    public DateOnly CreatedOn { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid CreatedByUserId { get; private set; }
}
