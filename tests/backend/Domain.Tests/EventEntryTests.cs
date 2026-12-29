using Shouldly;
using SirketKarnesi.Domain.History;
using SirketKarnesi.Domain.Jobs;
using SirketKarnesi.Domain.QuotePipeline;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

/// <summary>Spec 0012, R1, R2: each action's entry, with the values taken before the action changes anything.</summary>
public sealed class EventEntryTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Actor = Guid.CreateVersion7();
    private static readonly Guid Responsible = Guid.CreateVersion7();
    private static readonly DateTimeOffset At = new(2027, 1, 31, 23, 30, 0, TimeSpan.Zero);

    private static (Job Job, IReadOnlyList<RevenueLine> Lines) OpenJob(AllocationTemplate template, decimal amount = 1_100_000m) =>
        Job.Open(Guid.CreateVersion7(), Tenant, new JobNumber(7),
            new JobDraft(Guid.CreateVersion7(), null, "Liman", amount, template, new Month(2026, 9), Responsible),
            new Month(2026, 12), Actor, At);

    private static Quote OpenQuote() =>
        Quote.Open(Guid.CreateVersion7(), Tenant, new QuoteNumber(2026, 41), Guid.CreateVersion7(), "Depo", 480_000m, null,
            Responsible, Actor, new DateOnly(2026, 12, 1), At).Quote;

    [Fact]
    public void An_opened_job_keeps_its_amount_template_and_months()
    {
        var (job, _) = OpenJob(AllocationTemplate.Monthly(10_000m, new Month(2027, 2)), 0m);
        var entry = EventEntry.JobOpened(job, "TKF-2026-0041", Actor, At);
        entry.Kind.ShouldBe(EventKind.JobOpened);
        entry.TenantId.ShouldBe(Tenant);
        entry.JobId.ShouldBe(job.Id);
        entry.QuoteId.ShouldBeNull();
        entry.LineId.ShouldBeNull();
        entry.ActorUserId.ShouldBe(Actor);
        entry.At.ShouldBe(At);
        entry.Values.ShouldBe(new EventValues
        {
            Amount = 60_000m,
            Template = AllocationKind.MonthlyRecurring,
            MonthlyAmount = 10_000m,
            StartYear = 2026,
            StartMonth = 9,
            EndYear = 2027,
            EndMonth = 2,
            QuoteNumber = "TKF-2026-0041",
        });
    }

    [Fact]
    public void An_installment_job_keeps_its_installments() =>
        EventEntry.JobOpened(OpenJob(AllocationTemplate.Equal(5)).Job, null, Actor, At).Values.Installments.ShouldBe(5);

    [Fact]
    public void A_partial_collection_keeps_the_line_amount_the_collected_part_and_the_rest()
    {
        var line = OpenJob(AllocationTemplate.Equal(5)).Lines[0];
        var entry = EventEntry.Collected(line, new DateOnly(2026, 12, 20), 100_000m, "  havale  ", Actor, At);
        line.Collect(new DateOnly(2026, 12, 20), 100_000m, "havale");
        entry.Kind.ShouldBe(EventKind.LineCollected);
        entry.LineId.ShouldBe(line.Id);
        entry.JobId.ShouldBe(line.JobId);
        entry.Values.ShouldBe(new EventValues
        {
            LineYear = 2026,
            LineMonth = 9,
            Amount = 220_000m,
            Collected = 100_000m,
            Rest = 120_000m,
            Date = new DateOnly(2026, 12, 20),
            Note = "havale",
        });
    }

    [Fact]
    public void A_full_collection_leaves_no_rest() =>
        EventEntry.Collected(OpenJob(AllocationTemplate.Equal(5)).Lines[0], new DateOnly(2026, 12, 20), 220_000m, " ", Actor, At)
            .Values.ShouldSatisfyAllConditions(v => v.Rest.ShouldBe(0m), v => v.Note.ShouldBeNull());

    [Fact]
    public void An_undo_keeps_the_date_amount_and_note_it_clears()
    {
        var line = OpenJob(AllocationTemplate.Equal(5)).Lines[0];
        line.Collect(new DateOnly(2026, 12, 20), 220_000m, "havale");
        var entry = EventEntry.CollectionUndone(line, Actor, At);
        line.Undo();
        entry.Kind.ShouldBe(EventKind.CollectionUndone);
        entry.Values.ShouldBe(new EventValues
        {
            LineYear = 2026,
            LineMonth = 9,
            Collected = 220_000m,
            Date = new DateOnly(2026, 12, 20),
            Note = "havale",
        });
    }

    [Fact]
    public void Completing_counts_the_lines_that_stay_pending()
    {
        var (job, lines) = OpenJob(AllocationTemplate.Equal(5));
        lines[0].Collect(new DateOnly(2026, 12, 20), 220_000m, null);
        var entry = EventEntry.JobCompleted(job, lines, Actor, At);
        entry.Values.ShouldBe(new EventValues { Count = 4, Amount = 880_000m });
    }

    [Fact]
    public void Cancelling_keeps_the_state_before_what_it_cancels_and_what_stays_collected()
    {
        var (job, lines) = OpenJob(AllocationTemplate.Equal(5));
        lines[0].Collect(new DateOnly(2026, 12, 20), 220_000m, null);
        job.Complete();
        var entry = EventEntry.JobCancelled(job, lines, Actor, At);
        job.Cancel(lines);
        entry.Kind.ShouldBe(EventKind.JobCancelled);
        entry.Values.ShouldBe(new EventValues
        {
            PreviousState = nameof(JobState.Completed),
            Count = 4,
            Amount = 880_000m,
            StillCollected = 220_000m,
        });
    }

    [Fact]
    public void Cancelling_with_nothing_pending_says_zero()
    {
        var (job, lines) = OpenJob(AllocationTemplate.OneOff);
        lines[0].Collect(new DateOnly(2026, 12, 20), 1_100_000m, null);
        EventEntry.JobCancelled(job, lines, Actor, At).Values
            .ShouldBe(new EventValues { PreviousState = nameof(JobState.Active), Count = 0, Amount = 0m, StillCollected = 1_100_000m });
    }

    [Fact]
    public void A_sent_quote_keeps_its_revision_and_amount()
    {
        var quote = OpenQuote();
        var entry = EventEntry.QuoteSent(quote, Actor, At);
        entry.Kind.ShouldBe(EventKind.QuoteSent);
        entry.QuoteId.ShouldBe(quote.Id);
        entry.JobId.ShouldBeNull();
        entry.Values.ShouldBe(new EventValues { Revision = 0, Amount = 480_000m });
    }

    [Fact]
    public void A_hand_over_keeps_both_users_and_refuses_the_same_user()
    {
        var quote = OpenQuote();
        var next = Guid.CreateVersion7();
        EventEntry.QuoteHandedOver(quote, next, Actor, At).Values
            .ShouldBe(new EventValues { FromUserId = Responsible, ToUserId = next });
        Should.Throw<ArgumentException>(() => EventEntry.QuoteHandedOver(quote, Responsible, Actor, At));
    }

    [Theory]
    [InlineData(QuoteState.Won, EventKind.QuoteWon)]
    [InlineData(QuoteState.Abandoned, EventKind.QuoteAbandoned)]
    public void A_closed_quote_keeps_its_revision_and_amount(QuoteState outcome, EventKind kind)
    {
        var entry = EventEntry.QuoteClosed(OpenQuote(), outcome, LossReason.Price, Actor, At);
        entry.Kind.ShouldBe(kind);
        entry.Values.ShouldBe(new EventValues { Revision = 0, Amount = 480_000m });
    }

    [Fact]
    public void A_lost_quote_keeps_its_reason() =>
        EventEntry.QuoteClosed(OpenQuote(), QuoteState.Lost, LossReason.Competitor, Actor, At).Values.Reason
            .ShouldBe(LossReason.Competitor);

    [Fact]
    public void Only_a_closing_outcome_makes_a_closing_entry() =>
        Should.Throw<ArgumentOutOfRangeException>(() => EventEntry.QuoteClosed(OpenQuote(), QuoteState.Sent, null, Actor, At));

    [Fact]
    public void Entries_are_time_ordered_by_id()
    {
        var quote = OpenQuote();
        var first = EventEntry.QuoteSent(quote, Actor, At);
        var later = EventEntry.QuoteSent(quote, Actor, At.AddMilliseconds(1));
        later.Id.CompareTo(first.Id).ShouldBePositive();
    }
}
