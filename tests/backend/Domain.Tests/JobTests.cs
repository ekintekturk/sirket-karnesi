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
}
