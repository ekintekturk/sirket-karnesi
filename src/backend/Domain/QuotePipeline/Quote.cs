namespace SirketKarnesi.Domain.QuotePipeline;

/// <summary>An offer to a customer with a revision chain (docs/domain.md, BR-2…BR-6).</summary>
public sealed class Quote
{
    public const int TitleMaxLength = 200;
    public const decimal MaxAmount = 999_999_999_999m;

    /// <summary>For the database mapping only.</summary>
    private Quote()
    {
        Number = string.Empty;
        Title = string.Empty;
    }

    private Quote(Guid id, Guid tenantId, QuoteNumber number, Guid customerId, string title, decimal amount,
        Guid responsibleUserId, Guid createdByUserId, DateOnly openedOn, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        Number = number.ToString();
        Year = number.Year;
        Sequence = number.Sequence;
        CustomerId = customerId;
        Title = title;
        Amount = amount;
        ResponsibleUserId = responsibleUserId;
        CreatedByUserId = createdByUserId;
        OpenedOn = openedOn;
        CreatedAt = createdAt;
        State = QuoteState.Draft;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Number { get; private set; }

    public int Year { get; private set; }

    public int Sequence { get; private set; }

    public Guid CustomerId { get; private set; }

    public string Title { get; private set; }

    public QuoteState State { get; private set; }

    /// <summary>The latest revision's amount (BR-5).</summary>
    public decimal Amount { get; private set; }

    public int CurrentRevision { get; private set; }

    public Guid ResponsibleUserId { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    /// <summary>The day it was opened, in the organization's time zone: age and period filter.</summary>
    public DateOnly OpenedOn { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Opens a quote in Draft with its first revision R0 (spec 0005, R1).</summary>
    public static (Quote Quote, QuoteRevision R0) Open(Guid id, Guid tenantId, QuoteNumber number, Guid customerId,
        string title, decimal amount, string? scopeNote, Guid responsibleUserId, Guid createdByUserId,
        DateOnly openedOn, DateTimeOffset createdAt)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(tenantId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(customerId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(responsibleUserId, Guid.Empty);
        var errors = Check(title, amount, scopeNote);
        if (errors.Count > 0)
        {
            throw new ArgumentException($"Invalid quote: {string.Join(", ", errors.Keys)}.");
        }

        var note = string.IsNullOrWhiteSpace(scopeNote) ? null : scopeNote.Trim();
        var quote = new Quote(id, tenantId, number, customerId, title.Trim(), amount, responsibleUserId,
            createdByUserId, openedOn, createdAt);
        var r0 = new QuoteRevision(Guid.CreateVersion7(), tenantId, id, 0, amount, note, openedOn, createdAt, createdByUserId);
        return (quote, r0);
    }

    /// <summary>Field → reason; empty when valid.</summary>
    public static Dictionary<string, string> Check(string? title, decimal amount, string? scopeNote)
    {
        var errors = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(title))
        {
            errors["title"] = "required";
        }
        else if (title.Trim().Length > TitleMaxLength)
        {
            errors["title"] = "too long";
        }

        if (!IsValidAmount(amount))
        {
            errors["amount"] = "whole lira above zero, at most 999,999,999,999";
        }

        if (scopeNote is not null && scopeNote.Trim().Length > QuoteRevision.ScopeNoteMaxLength)
        {
            errors["scopeNote"] = "too long";
        }

        return errors;
    }

    public static bool IsValidAmount(decimal amount) =>
        amount > 0 && amount <= MaxAmount && decimal.Truncate(amount) == amount;

    /// <summary>Owner hands the quote to another Owner or Sales user; the application checks the role.</summary>
    public void HandTo(Guid responsibleUserId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(responsibleUserId, Guid.Empty);
        ResponsibleUserId = responsibleUserId;
    }
}
