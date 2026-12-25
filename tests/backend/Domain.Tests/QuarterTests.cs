using Shouldly;
using SirketKarnesi.Domain.QuotePipeline;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

public sealed class QuarterTests
{
    [Theory]
    [InlineData(2026, 1, 1, 1)]
    [InlineData(2026, 3, 31, 1)]
    [InlineData(2026, 4, 1, 2)]
    [InlineData(2026, 6, 30, 2)]
    [InlineData(2026, 7, 1, 3)]
    [InlineData(2026, 10, 1, 4)]
    [InlineData(2026, 12, 31, 4)]
    public void A_day_belongs_to_its_calendar_quarter(int year, int month, int day, int number)
    {
        var quarter = Quarter.Of(new DateOnly(year, month, day));

        quarter.Year.ShouldBe(year);
        quarter.Number.ShouldBe(number);
    }

    [Fact]
    public void A_quarter_knows_its_first_and_last_day()
    {
        var q1 = Quarter.Of(new DateOnly(2027, 2, 14));

        q1.First.ShouldBe(new DateOnly(2027, 1, 1));
        q1.Last.ShouldBe(new DateOnly(2027, 3, 31));
        Quarter.Of(new DateOnly(2026, 11, 2)).Last.ShouldBe(new DateOnly(2026, 12, 31));
    }
}
