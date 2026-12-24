using Shouldly;
using SirketKarnesi.Domain.Scorecard;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

/// <summary>Spec 0003, R4 and AC-3: the period is the month of the organization's time zone.</summary>
public sealed class ScorecardPeriodTests
{
    private const string Istanbul = "Europe/Istanbul";

    [Theory]
    [InlineData("2026-11-30T23:30:00+03:00", 2026, 11)]
    [InlineData("2026-12-01T00:00:00+03:00", 2026, 12)]
    [InlineData("2026-12-31T23:59:00+03:00", 2026, 12)]
    [InlineData("2027-01-01T00:00:00+03:00", 2027, 1)]
    public void The_month_changes_at_midnight_in_Istanbul(string instant, int year, int month) =>
        ScorecardPeriod.Of(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture), Istanbul)
            .ShouldBe(new ScorecardPeriod(year, month));

    [Fact]
    public void The_same_instant_is_another_month_in_another_time_zone()
    {
        // 00:00 on 1 December in Istanbul is 16:00 on 30 November in New York.
        var instant = new DateTimeOffset(2026, 11, 30, 21, 0, 0, TimeSpan.Zero);
        ScorecardPeriod.Of(instant, Istanbul).ShouldBe(new ScorecardPeriod(2026, 12));
        ScorecardPeriod.Of(instant, "America/New_York").ShouldBe(new ScorecardPeriod(2026, 11));
    }

    [Fact]
    public void The_server_clock_offset_does_not_matter()
    {
        var utc = new DateTimeOffset(2026, 11, 30, 21, 0, 0, TimeSpan.Zero);
        ScorecardPeriod.Of(utc.ToOffset(TimeSpan.FromHours(-10)), Istanbul)
            .ShouldBe(ScorecardPeriod.Of(utc, Istanbul));
    }

    [Fact]
    public void An_unknown_time_zone_is_an_error_not_a_guess() =>
        Should.Throw<TimeZoneNotFoundException>(() => ScorecardPeriod.Of(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero), "Mars/Olympus"));
}
