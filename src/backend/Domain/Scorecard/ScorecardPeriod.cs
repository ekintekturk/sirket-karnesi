namespace SirketKarnesi.Domain.Scorecard;

/// <summary>Spec 0003, R4: the scorecard's period, a calendar month of the organization's time zone.</summary>
public sealed record ScorecardPeriod(int Year, int Month)
{
    /// <summary>
    /// The month <paramref name="instant"/> falls in, in <paramref name="timeZoneId"/>. An unknown zone
    /// throws: a fallback zone would show a wrong month without anyone noticing.
    /// </summary>
    public static ScorecardPeriod Of(DateTimeOffset instant, string timeZoneId)
    {
        var local = TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId));
        return new ScorecardPeriod(local.Year, local.Month);
    }
}
