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

    // Spec 0008: collecting, undoing and cancelling a line.
    private static readonly DateOnly Today = new(2026, 12, 27);

    private static RevenueLine Line(decimal amount) =>
        RevenueLine.Plan(Guid.CreateVersion7(), Guid.CreateVersion7(), new PlannedLine(new Month(2026, 11), amount));

    [Fact]
    public void A_full_collection_marks_the_line_and_leaves_no_rest()
    {
        var line = Line(33_333.34m);
        var rest = line.Collect(new DateOnly(2026, 12, 3), 33_333.34m, "  Havale  ");
        rest.ShouldBeNull();
        line.State.ShouldBe(RevenueLineState.Collected);
        line.Amount.ShouldBe(33_333.34m);
        line.CollectedOn.ShouldBe(new DateOnly(2026, 12, 3));
        line.Note.ShouldBe("Havale");
        line.StatusOn(Today).Overdue.ShouldBeFalse();
    }

    [Fact]
    public void A_partial_collection_splits_the_line_in_the_same_month()
    {
        var line = Line(33_333.34m);
        var rest = line.Collect(Today, 10_000m, null).ShouldNotBeNull();
        line.Amount.ShouldBe(10_000m);
        line.State.ShouldBe(RevenueLineState.Collected);
        rest.Amount.ShouldBe(23_333.34m);
        rest.State.ShouldBe(RevenueLineState.Pending);
        rest.Month.ShouldBe(line.Month);
        rest.JobId.ShouldBe(line.JobId);
        rest.TenantId.ShouldBe(line.TenantId);
        rest.Id.ShouldNotBe(line.Id);
        rest.StatusOn(Today).ShouldBe(new LineStatus(true, 27));
    }

    [Theory]
    [InlineData("0", "amount")]
    [InlineData("-1", "amount")]
    [InlineData("33333.35", "amount")]
    [InlineData("10.001", "amount")]
    public void Wrong_amounts_are_refused(string amount, string field) =>
        Line(33_333.34m).CheckCollection(Today, decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), null, Today)
            .ShouldContainKey(field);

    [Theory]
    [InlineData("0.01")]
    [InlineData("33333.33")]
    [InlineData("33333.34")]
    public void Amounts_up_to_the_line_are_accepted(string amount) =>
        Line(33_333.34m).CheckCollection(Today, decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), null, Today)
            .ShouldBeEmpty();

    [Fact]
    public void The_date_runs_from_twelve_months_back_to_today()
    {
        var line = Line(1_000m);
        RevenueLine.EarliestCollection(Today).ShouldBe(new DateOnly(2025, 12, 1));
        line.CheckCollection(Today, 1m, null, Today).ShouldBeEmpty();
        line.CheckCollection(new DateOnly(2025, 12, 1), 1m, null, Today).ShouldBeEmpty();
        line.CheckCollection(Today.AddDays(1), 1m, null, Today)["date"].ShouldBe("not after today");
        line.CheckCollection(new DateOnly(2025, 11, 30), 1m, null, Today)["date"].ShouldBe("too early");
    }

    [Fact]
    public void A_note_is_at_most_five_hundred_characters_and_spaces_count_as_none()
    {
        var line = Line(1_000m);
        line.CheckCollection(Today, 1m, new string('a', 500), Today).ShouldBeEmpty();
        line.CheckCollection(Today, 1m, new string('a', 501), Today).ShouldContainKey("note");
        RevenueLine.CleanNote("   ").ShouldBeNull();
    }

    [Fact]
    public void Undo_makes_the_line_pending_again_without_date_or_note()
    {
        var line = Line(1_000m);
        line.Collect(Today, 400m, "kısmi");
        line.Undo();
        line.State.ShouldBe(RevenueLineState.Pending);
        line.CollectedOn.ShouldBeNull();
        line.Note.ShouldBeNull();
        line.Amount.ShouldBe(400m);
        line.StatusOn(Today).Overdue.ShouldBeTrue();
    }

    [Fact]
    public void Only_a_pending_line_is_collected_or_cancelled_and_only_a_collected_one_undone()
    {
        var line = Line(1_000m);
        Should.Throw<InvalidOperationException>(line.Undo);
        line.Collect(Today, 1_000m, null);
        Should.Throw<InvalidOperationException>(() => line.Collect(Today, 1m, null));
        Should.Throw<InvalidOperationException>(line.Cancel);
        var other = Line(1_000m);
        other.Cancel();
        other.State.ShouldBe(RevenueLineState.Cancelled);
        other.StatusOn(Today).Overdue.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => other.Collect(Today, 1m, null));
    }
}
