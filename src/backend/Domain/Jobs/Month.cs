namespace SirketKarnesi.Domain.Jobs;

/// <summary>A calendar month: a revenue line's period (BR-11, BR-12).</summary>
public readonly record struct Month : IComparable<Month>
{
    public Month(int year, int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 2000);
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 12);
        Year = year;
        Number = number;
    }

    public int Year { get; }

    public int Number { get; }

    public DateOnly First => new(Year, Number, 1);

    public DateOnly Last => First.AddMonths(1).AddDays(-1);

    public static Month Of(DateOnly day) => new(day.Year, day.Month);

    public Month Plus(int months) => Of(First.AddMonths(months));

    /// <summary>Months from <paramref name="from"/> to <paramref name="to"/>, both included; 0 when to is earlier.</summary>
    public static int Count(Month from, Month to) => Math.Max(0, Index(to) - Index(from) + 1);

    public int CompareTo(Month other) => Index(this).CompareTo(Index(other));

    public static bool operator <(Month left, Month right) => left.CompareTo(right) < 0;

    public static bool operator >(Month left, Month right) => left.CompareTo(right) > 0;

    public static bool operator <=(Month left, Month right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Month left, Month right) => left.CompareTo(right) >= 0;

    private static int Index(Month month) => (month.Year * 12) + month.Number - 1;
}
