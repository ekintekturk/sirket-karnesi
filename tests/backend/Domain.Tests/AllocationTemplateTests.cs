using Shouldly;
using SirketKarnesi.Domain.Jobs;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

public sealed class AllocationTemplateTests
{
    private static readonly Month January = new(2027, 1);

    [Fact]
    public void One_off_is_one_line_in_the_start_month() =>
        AllocationTemplate.OneOff.Allocate(250_000m, January).ShouldBe([new PlannedLine(January, 250_000m)]);

    [Fact]
    public void Equal_installments_put_the_remainder_on_the_last_line() =>
        AllocationTemplate.Equal(3).Allocate(100_000m, January).ShouldBe([
            new PlannedLine(new Month(2027, 1), 33_333.33m),
            new PlannedLine(new Month(2027, 2), 33_333.33m),
            new PlannedLine(new Month(2027, 3), 33_333.34m),
        ]);

    [Fact]
    public void Rounding_is_half_away_from_zero() =>
        // ₺1.001 / 8 = ₺125,125: the midpoint goes up to ₺125,13 (to even would be ₺125,12); the last takes ₺125,09.
        AllocationTemplate.Equal(8).Allocate(1_001m, January).Select(l => l.Amount)
            .ShouldBe([125.13m, 125.13m, 125.13m, 125.13m, 125.13m, 125.13m, 125.13m, 125.09m]);

    [Fact]
    public void Monthly_recurring_repeats_the_amount_to_the_end_month()
    {
        var template = AllocationTemplate.Monthly(25_000m, new Month(2027, 6));
        template.ContractAmount(0m, January).ShouldBe(150_000m);
        var lines = template.Allocate(template.ContractAmount(0m, January), January);
        lines.Count.ShouldBe(6);
        lines.ShouldAllBe(l => l.Amount == 25_000m);
        lines[^1].Month.ShouldBe(new Month(2027, 6));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(61)]
    public void Installments_are_two_to_sixty(int n) =>
        AllocationTemplate.Equal(n).Check(100_000m, January).ShouldContainKey("installments");

    [Fact]
    public void Monthly_refuses_an_end_before_the_start_too_many_months_and_a_total_over_the_limit()
    {
        AllocationTemplate.Monthly(25_000m, new Month(2026, 12)).Check(0m, January).ShouldContainKey("endMonth");
        AllocationTemplate.Monthly(25_000m, January.Plus(60)).Check(0m, January).ShouldContainKey("endMonth");
        AllocationTemplate.Monthly(25_000m, January.Plus(59)).Check(0m, January).ShouldBeEmpty();
        AllocationTemplate.Monthly(500_000_000_000m, January.Plus(1)).Check(0m, January).ShouldContainKey("amount");
        AllocationTemplate.Monthly(0m, January.Plus(1)).Check(0m, January).ShouldContainKey("monthlyAmount");
        AllocationTemplate.Monthly(10.5m, January.Plus(1)).Check(0m, January).ShouldContainKey("monthlyAmount");
    }

    [Fact]
    public void An_amount_too_small_for_its_installments_is_refused() =>
        AllocationTemplate.Equal(60).Check(1m, January).ShouldContainKey("installments");

    [Fact]
    public void The_lines_always_add_up_to_the_amount()
    {
        decimal[] amounts = [17_000m, 100_000m, 1_100_000m, 999_999_999_999m, 123_457m, 7_777_777m];
        foreach (var amount in amounts)
        {
            for (var n = 2; n <= 60; n++)
            {
                var lines = AllocationTemplate.Equal(n).Allocate(amount, January);
                lines.Count.ShouldBe(n);
                lines.Sum(l => l.Amount).ShouldBe(amount);
                lines.ShouldAllBe(l => l.Amount > 0 && decimal.Round(l.Amount, 2) == l.Amount);
            }
        }
    }
}
