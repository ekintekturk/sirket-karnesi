namespace SirketKarnesi.Domain.QuotePipeline;

/// <summary>A calendar quarter (spec 0006, R5: the header's figures).</summary>
public readonly record struct Quarter(int Year, int Number)
{
    public static Quarter Of(DateOnly day) => new(day.Year, ((day.Month - 1) / 3) + 1);

    public DateOnly First => new(Year, ((Number - 1) * 3) + 1, 1);

    public DateOnly Last => First.AddMonths(3).AddDays(-1);
}
