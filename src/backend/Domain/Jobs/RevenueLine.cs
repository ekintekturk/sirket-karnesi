namespace SirketKarnesi.Domain.Jobs;

public enum RevenueLineState
{
    Pending,
    Collected,
    Cancelled,
}

/// <summary>BR-11: overdue is computed from the day, never stored; days count from the month's last day.</summary>
public sealed record LineStatus(bool Overdue, int DaysLate);

/// <summary>One month of a job's revenue plan (BR-10…BR-14).</summary>
public sealed class RevenueLine
{
    public const int NoteMaxLength = 500;

    /// <summary>R2: a collection date goes back to the first day of the month 12 months before the current one.</summary>
    public const int CollectionMonthsBack = 12;

    /// <summary>For the database mapping only.</summary>
    private RevenueLine()
    {
    }

    private RevenueLine(Guid id, Guid tenantId, Guid jobId, Month month, decimal amount)
    {
        Id = id;
        TenantId = tenantId;
        JobId = jobId;
        Year = month.Year;
        MonthNumber = month.Number;
        Amount = amount;
        State = RevenueLineState.Pending;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid JobId { get; private set; }

    public int Year { get; private set; }

    public int MonthNumber { get; private set; }

    public decimal Amount { get; private set; }

    public RevenueLineState State { get; private set; }

    /// <summary>The day the money came, in the organization's time zone; set exactly when collected.</summary>
    public DateOnly? CollectedOn { get; private set; }

    public string? Note { get; private set; }

    public Month Month => new(Year, MonthNumber);

    /// <summary>The earliest collection date on <paramref name="today"/> (R2).</summary>
    public static DateOnly EarliestCollection(DateOnly today) => Month.Of(today).Plus(-CollectionMonthsBack).First;

    /// <summary>A note of only spaces counts as none (G5); otherwise it is kept trimmed.</summary>
    public static string? CleanNote(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    /// <summary>Field → reason for a collection of this line on <paramref name="today"/>; empty when valid (R1–R3).</summary>
    public Dictionary<string, string> CheckCollection(DateOnly date, decimal amount, string? note, DateOnly today)
    {
        var errors = new Dictionary<string, string>();
        if (date > today)
        {
            errors["date"] = "not after today";
        }
        else if (date < EarliestCollection(today))
        {
            errors["date"] = "too early";
        }

        if (amount <= 0)
        {
            errors["amount"] = "above zero";
        }
        else if (decimal.Round(amount, 2) != amount)
        {
            errors["amount"] = "at most 2 decimals";
        }
        else if (amount > Amount)
        {
            errors["amount"] = "at most the line amount";
        }

        if (CleanNote(note) is { Length: > NoteMaxLength })
        {
            errors["note"] = "too long";
        }

        return errors;
    }

    /// <summary>
    /// Collects the line (R1–R3): in full, or in part, which keeps the collected part on this line and
    /// returns the rest as a new pending line of the same month (BR-13), so the job's sum stays (BR-12).
    /// </summary>
    public RevenueLine? Collect(DateOnly date, decimal amount, string? note)
    {
        if (State != RevenueLineState.Pending)
        {
            throw new InvalidOperationException("Only a pending line can be collected.");
        }

        if (amount <= 0 || amount > Amount || decimal.Round(amount, 2) != amount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Above zero, at most the line, 2 decimals.");
        }

        RevenueLine? rest = null;
        if (amount < Amount)
        {
            rest = new RevenueLine(Guid.CreateVersion7(), TenantId, JobId, Month, Amount - amount);
            Amount = amount;
        }

        State = RevenueLineState.Collected;
        CollectedOn = date;
        Note = CleanNote(note);
        return rest;
    }

    /// <summary>R4: back to pending, date and note cleared; a split is not merged back.</summary>
    public void Undo()
    {
        if (State != RevenueLineState.Collected)
        {
            throw new InvalidOperationException("Only a collected line can be undone.");
        }

        State = RevenueLineState.Pending;
        CollectedOn = null;
        Note = null;
    }

    /// <summary>R6, BR-9: a pending line of a cancelled job.</summary>
    public void Cancel()
    {
        if (State != RevenueLineState.Pending)
        {
            throw new InvalidOperationException("Only a pending line can be cancelled.");
        }

        State = RevenueLineState.Cancelled;
    }

    public static RevenueLine Plan(Guid tenantId, Guid jobId, PlannedLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(line.Amount, 0m);
        return new RevenueLine(Guid.CreateVersion7(), tenantId, jobId, line.Month, line.Amount);
    }

    /// <summary>The status on <paramref name="today"/>, a day in the organization's time zone.</summary>
    public LineStatus StatusOn(DateOnly today)
    {
        var last = Month.Last;
        return State == RevenueLineState.Pending && today > last
            ? new LineStatus(true, today.DayNumber - last.DayNumber)
            : new LineStatus(false, 0);
    }
}
