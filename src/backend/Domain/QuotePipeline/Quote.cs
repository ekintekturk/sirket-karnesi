namespace SirketKarnesi.Domain.QuotePipeline;

/// <summary>An offer to a customer with a revision chain (docs/domain.md, BR-2…BR-6).</summary>
public sealed class Quote
{
    public const int TitleMaxLength = 200;
    public const decimal MaxAmount = 999_999_999_999m;
    public const int OutcomeNoteMaxLength = 500;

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

    /// <summary>Goes up on every change; an action names the version its user saw (spec 0006, R4).</summary>
    public int Version { get; private set; }

    public LossReason? LossReason { get; private set; }

    public string? OutcomeNote { get; private set; }

    /// <summary>The closing day in the organization's time zone: the quarter figures use it.</summary>
    public DateOnly? ClosedOn { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public Guid? ClosedByUserId { get; private set; }

    public bool CanSend => State is QuoteState.Draft or QuoteState.Revising;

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

        var note = CleanNote(scopeNote);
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
        RefuseWhenClosed();
        ResponsibleUserId = responsibleUserId;
        Version++;
    }

    /// <summary>Field → reason for a new revision after <paramref name="latest"/>; empty when valid.</summary>
    public static Dictionary<string, string> CheckRevision(QuoteRevision latest, decimal amount, string? scopeNote)
    {
        ArgumentNullException.ThrowIfNull(latest);
        var errors = new Dictionary<string, string>();
        if (!IsValidAmount(amount))
        {
            errors["amount"] = "whole lira above zero, at most 999,999,999,999";
        }
        else if (amount == latest.Amount && CleanNote(scopeNote) == latest.ScopeNote)
        {
            errors["amount"] = "unchanged: change the amount or the scope note";
        }

        if (scopeNote is not null && scopeNote.Trim().Length > QuoteRevision.ScopeNoteMaxLength)
        {
            errors["scopeNote"] = "too long";
        }

        return errors;
    }

    /// <summary>Adds the next revision (BR-5): Draft stays Draft, Sent and Revising become Revising.</summary>
    public QuoteRevision Revise(QuoteRevision latest, decimal amount, string? scopeNote, DateOnly day,
        DateTimeOffset at, Guid byUserId)
    {
        RefuseWhenClosed();
        ArgumentNullException.ThrowIfNull(latest);
        if (latest.QuoteId != Id || latest.RevisionNo != CurrentRevision)
        {
            throw new InvalidOperationException("Not the latest revision of this quote.");
        }

        var errors = CheckRevision(latest, amount, scopeNote);
        if (errors.Count > 0)
        {
            throw new ArgumentException($"Invalid revision: {string.Join(", ", errors.Keys)}.");
        }

        CurrentRevision++;
        Amount = amount;
        if (State is QuoteState.Sent)
        {
            State = QuoteState.Revising;
        }

        Version++;
        return new QuoteRevision(Guid.CreateVersion7(), TenantId, Id, CurrentRevision, amount, CleanNote(scopeNote), day,
            at, byUserId);
    }

    /// <summary>Marks the quote as given to the customer: Draft and Revising become Sent.</summary>
    public void Send()
    {
        if (!CanSend)
        {
            throw new InvalidOperationException($"A quote in {State} cannot be sent.");
        }

        State = QuoteState.Sent;
        Version++;
    }

    /// <summary>Field → reason for closing from <paramref name="current"/>; empty when valid (spec 0006, R2, R3).</summary>
    public static Dictionary<string, string> CheckClose(QuoteState current, QuoteState outcome, LossReason? reason,
        string? note)
    {
        var errors = new Dictionary<string, string>();
        var allowed = current switch
        {
            QuoteState.Draft => outcome is QuoteState.Abandoned,
            QuoteState.Sent or QuoteState.Revising => outcome.IsClosed(),
            _ => false,
        };
        if (!allowed)
        {
            errors["outcome"] = current is QuoteState.Draft ? "a draft closes only as abandoned" : "not allowed";
        }

        if (outcome is QuoteState.Lost && reason is null)
        {
            errors["reason"] = "required";
        }
        else if (outcome is not QuoteState.Lost && reason is not null)
        {
            errors["reason"] = "only for a lost quote";
        }

        if (note is not null && note.Trim().Length > OutcomeNoteMaxLength)
        {
            errors["note"] = "too long";
        }

        return errors;
    }

    /// <summary>Records the final result; there is no way back (spec 0006, R2).</summary>
    public void Close(QuoteState outcome, LossReason? reason, string? note, DateOnly day, DateTimeOffset at,
        Guid byUserId)
    {
        RefuseWhenClosed();
        ArgumentOutOfRangeException.ThrowIfEqual(byUserId, Guid.Empty);
        var errors = CheckClose(State, outcome, reason, note);
        if (errors.Count > 0)
        {
            throw new ArgumentException($"Invalid result: {string.Join(", ", errors.Keys)}.");
        }

        State = outcome;
        LossReason = reason;
        OutcomeNote = CleanNote(note);
        ClosedOn = day;
        ClosedAt = at;
        ClosedByUserId = byUserId;
        Version++;
    }

    private void RefuseWhenClosed()
    {
        if (State.IsClosed())
        {
            throw new InvalidOperationException("The quote is closed.");
        }
    }

    private static string? CleanNote(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim();
}
