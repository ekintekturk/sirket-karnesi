using Shouldly;
using SirketKarnesi.Domain.Jobs;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

public sealed class RevenueLineTests
{
    private static RevenueLine November() =>
        RevenueLine.Plan(Guid.CreateVersion7(), Guid.CreateVersion7(), new PlannedLine(new Month(2026, 11), 220_000m));

    [Fact]
    public void A_line_is_pending_until_its_month_ends() =>
        November().StatusOn(new DateOnly(2026, 11, 30)).ShouldBe(new LineStatus(false, 0));

    [Fact]
    public void From_the_next_day_it_is_overdue_with_the_days_since_the_month_ended()
    {
        November().StatusOn(new DateOnly(2026, 12, 1)).ShouldBe(new LineStatus(true, 1));
        November().StatusOn(new DateOnly(2026, 12, 27)).ShouldBe(new LineStatus(true, 27));
    }

    [Fact]
    public void A_new_line_is_pending()
    {
        var line = November();
        line.State.ShouldBe(RevenueLineState.Pending);
        line.Year.ShouldBe(2026);
        line.MonthNumber.ShouldBe(11);
    }
}
