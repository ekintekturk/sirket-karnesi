using Shouldly;
using SirketKarnesi.Domain.Jobs;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

public sealed class JobTests
{
    private static readonly Month Current = new(2026, 12);
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Customer = Guid.CreateVersion7();
    private static readonly Guid Responsible = Guid.CreateVersion7();

    private static JobDraft Draft(string title = "Liman Otomasyon Projesi", decimal amount = 1_100_000m,
        AllocationTemplate? template = null, Month? start = null, Guid? quoteId = null) =>
        new(Customer, quoteId, title, amount, template ?? AllocationTemplate.Equal(5), start ?? new Month(2026, 9), Responsible);

    [Fact]
    public void Opening_makes_an_active_job_with_its_lines()
    {
        var quote = Guid.CreateVersion7();
        var (job, lines) = Job.Open(Guid.CreateVersion7(), Tenant, new JobNumber(55), Draft(quoteId: quote), Current,
            Responsible, DateTimeOffset.UnixEpoch);
        job.Number.ShouldBe("JOB-0055");
        job.State.ShouldBe(JobState.Active);
        job.QuoteId.ShouldBe(quote);
        job.ContractAmount.ShouldBe(1_100_000m);
        lines.Count.ShouldBe(5);
        lines.ShouldAllBe(l => l.JobId == job.Id && l.TenantId == Tenant && l.Amount == 220_000m);
        lines[0].MonthNumber.ShouldBe(9);
    }

    [Fact]
    public void A_monthly_job_takes_its_contract_amount_from_the_months()
    {
        var (job, lines) = Job.Open(Guid.CreateVersion7(), Tenant, new JobNumber(1),
            Draft(amount: 0m, template: AllocationTemplate.Monthly(25_000m, new Month(2027, 6)), start: new Month(2027, 1)),
            Current, Responsible, DateTimeOffset.UnixEpoch);
        job.ContractAmount.ShouldBe(150_000m);
        lines.Count.ShouldBe(6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(1_000_000_000_000)]
    public void The_amount_is_whole_lira_within_the_limit(decimal amount) =>
        Job.Check(Draft(amount: amount), Current).ShouldContainKey("amount");

    [Theory]
    [InlineData(1)]
    [InlineData(999_999_999_999)]
    public void The_limits_themselves_are_accepted(decimal amount) =>
        Job.Check(Draft(amount: amount, template: AllocationTemplate.OneOff), Current).ShouldBeEmpty();

    [Fact]
    public void The_title_is_one_to_two_hundred_characters()
    {
        Job.Check(Draft(title: " "), Current).ShouldContainKey("title");
        Job.Check(Draft(title: new string('a', 201)), Current).ShouldContainKey("title");
        Job.Check(Draft(title: new string('a', 200)), Current).ShouldBeEmpty();
    }

    [Fact]
    public void The_start_month_is_twelve_back_to_twenty_four_ahead()
    {
        Job.Check(Draft(start: Current.Plus(-12)), Current).ShouldBeEmpty();
        Job.Check(Draft(start: Current.Plus(24)), Current).ShouldBeEmpty();
        Job.Check(Draft(start: Current.Plus(-13)), Current).ShouldContainKey("startMonth");
        Job.Check(Draft(start: Current.Plus(25)), Current).ShouldContainKey("startMonth");
    }

    [Fact]
    public void Opening_an_invalid_job_throws() =>
        Should.Throw<ArgumentException>(() => Job.Open(Guid.CreateVersion7(), Tenant, new JobNumber(1), Draft(title: ""),
            Current, Responsible, DateTimeOffset.UnixEpoch));

    // Spec 0008: completing, cancelling, the version, and the sum after any sequence of actions.
    private static (Job Job, List<RevenueLine> Lines) Opened(decimal amount = 100_000m, int installments = 3)
    {
        var (job, lines) = Job.Open(Guid.CreateVersion7(), Tenant, new JobNumber(1),
            Draft(amount: amount, template: AllocationTemplate.Equal(installments)), Current, Responsible, DateTimeOffset.UnixEpoch);
        return (job, lines.ToList());
    }

    [Fact]
    public void Completing_keeps_lines_collectable_and_is_final()
    {
        var (job, _) = Opened();
        job.Complete();
        job.State.ShouldBe(JobState.Completed);
        job.Version.ShouldBe(1);
        job.CanCollect.ShouldBeTrue();
        job.CanUndo.ShouldBeTrue();
        Should.Throw<InvalidOperationException>(job.Complete);
    }

    [Fact]
    public void Cancelling_cancels_pending_lines_and_keeps_collected_ones()
    {
        var (job, lines) = Opened();
        lines[0].Collect(new DateOnly(2026, 12, 1), lines[0].Amount, null);
        job.Complete();
        job.Cancel(lines);
        job.State.ShouldBe(JobState.Cancelled);
        job.Version.ShouldBe(2);
        lines[0].State.ShouldBe(RevenueLineState.Collected);
        lines.Skip(1).ShouldAllBe(l => l.State == RevenueLineState.Cancelled);
        job.CanCollect.ShouldBeFalse();
        job.CanUndo.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => job.Cancel(lines));
        Should.Throw<InvalidOperationException>(job.Complete);
    }

    [Fact]
    public void A_line_of_another_job_is_not_cancelled_with_this_one()
    {
        var (job, _) = Opened();
        var (_, others) = Opened();
        Should.Throw<ArgumentException>(() => job.Cancel(others));
    }

    [Fact]
    public void After_any_sequence_of_actions_the_lines_add_up_to_the_contract_amount()
    {
        var random = new Random(8008); // fixed seed (docs/testing.md)
        var today = new DateOnly(2026, 12, 27);
        for (var run = 0; run < 200; run++)
        {
            var amount = random.Next(18, 5_000_000);
            var (job, lines) = Opened(amount, random.Next(2, 13));
            for (var step = 0; step < 12; step++)
            {
                var pending = lines.Where(l => l.State == RevenueLineState.Pending).ToList();
                var collected = lines.Where(l => l.State == RevenueLineState.Collected).ToList();
                if (pending.Count > 0 && (collected.Count == 0 || random.Next(3) > 0))
                {
                    var line = pending[random.Next(pending.Count)];
                    var cents = (long)(line.Amount * 100);
                    var part = random.Next(2) == 0 ? line.Amount : Math.Max(1, random.NextInt64(1, cents + 1)) / 100m;
                    if (line.Collect(today, part, null) is { } rest)
                    {
                        lines.Add(rest);
                    }
                }
                else if (collected.Count > 0)
                {
                    collected[random.Next(collected.Count)].Undo();
                }

                lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
            }

            job.Cancel(lines);
            lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
        }
    }
}
