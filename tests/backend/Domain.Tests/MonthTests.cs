using Shouldly;
using SirketKarnesi.Domain.Jobs;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

public sealed class MonthTests
{
    [Fact]
    public void A_month_knows_its_days_and_neighbours()
    {
        var february = new Month(2028, 2);
        february.First.ShouldBe(new DateOnly(2028, 2, 1));
        february.Last.ShouldBe(new DateOnly(2028, 2, 29));
        new Month(2026, 12).Plus(1).ShouldBe(new Month(2027, 1));
        new Month(2027, 1).Plus(-13).ShouldBe(new Month(2025, 12));
        Month.Of(new DateOnly(2026, 9, 30)).ShouldBe(new Month(2026, 9));
    }

    [Fact]
    public void Months_count_inclusively_and_compare_in_time()
    {
        Month.Count(new Month(2027, 1), new Month(2027, 6)).ShouldBe(6);
        Month.Count(new Month(2026, 11), new Month(2027, 2)).ShouldBe(4);
        (new Month(2026, 12) < new Month(2027, 1)).ShouldBeTrue();
        (new Month(2027, 1) <= new Month(2027, 1)).ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    public void A_month_number_is_one_to_twelve(int number) =>
        Should.Throw<ArgumentOutOfRangeException>(() => new Month(2026, number));
}
