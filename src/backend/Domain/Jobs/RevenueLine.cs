namespace SirketKarnesi.Domain.Jobs;

public enum RevenueLineState
{
    Pending,
}

/// <summary>BR-11: overdue is computed from the day, never stored; days count from the month's last day.</summary>
public sealed record LineStatus(bool Overdue, int DaysLate);

/// <summary>One month of a job's revenue plan (BR-10…BR-12).</summary>
public sealed class RevenueLine
{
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

    public Month Month => new(Year, MonthNumber);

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
