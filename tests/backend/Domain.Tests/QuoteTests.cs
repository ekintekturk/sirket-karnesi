using Shouldly;
using SirketKarnesi.Domain.QuotePipeline;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

public sealed class QuoteTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Customer = Guid.CreateVersion7();
    private static readonly Guid Ayse = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);

    private static (Quote Quote, QuoteRevision R0) Open(decimal amount = 395_000m) =>
        Quote.Open(Guid.CreateVersion7(), Tenant, new QuoteNumber(2026, 41), Customer, "Depo Otomasyon Sistemi",
            amount, "60 gün teslim", Ayse, Ayse, new DateOnly(2026, 12, 25), Now);

    [Fact]
    public void A_quote_opens_in_draft_with_its_first_revision()
    {
        var (quote, r0) = Open();

        quote.State.ShouldBe(QuoteState.Draft);
        quote.Number.ShouldBe("TKF-2026-0041");
        quote.Amount.ShouldBe(395_000m);
        quote.CurrentRevision.ShouldBe(0);
        quote.ResponsibleUserId.ShouldBe(Ayse);
        quote.OpenedOn.ShouldBe(new DateOnly(2026, 12, 25));
        r0.QuoteId.ShouldBe(quote.Id);
        r0.TenantId.ShouldBe(Tenant);
        r0.RevisionNo.ShouldBe(0);
        r0.Amount.ShouldBe(395_000m);
        r0.ScopeNote.ShouldBe("60 gün teslim");
        r0.CreatedOn.ShouldBe(new DateOnly(2026, 12, 25));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1000.50")]
    [InlineData("1000000000000")]
    public void An_amount_is_whole_lira_above_zero_and_within_the_limit(string amount) =>
        Quote.Check("Başlık", decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), null)
            .ShouldContainKey("amount");

    [Fact]
    public void The_largest_amount_and_one_lira_are_accepted()
    {
        Quote.Check("Başlık", 999_999_999_999m, null).ShouldBeEmpty();
        Quote.Check("Başlık", 1m, null).ShouldBeEmpty();
    }

    [Fact]
    public void Title_and_scope_note_have_their_limits()
    {
        Quote.Check(" ", 1m, null).ShouldContainKey("title");
        Quote.Check(new string('a', 201), 1m, null).ShouldContainKey("title");
        Quote.Check("Başlık", 1m, new string('n', 2001)).ShouldContainKey("scopeNote");
        Quote.Check(new string('a', 200), 1m, new string('n', 2000)).ShouldBeEmpty();
    }

    [Fact]
    public void An_invalid_quote_is_never_built() =>
        Should.Throw<ArgumentException>(() => Open(0m));

    [Fact]
    public void A_quote_is_handed_to_another_person()
    {
        var (quote, _) = Open();
        var asli = Guid.CreateVersion7();

        quote.HandTo(asli);

        quote.ResponsibleUserId.ShouldBe(asli);
    }

    private static readonly DateOnly Day = new(2026, 12, 26);

    private static (Quote Quote, QuoteRevision Latest) Sent()
    {
        var (quote, r0) = Open();
        quote.Send();
        return (quote, r0);
    }

    [Fact]
    public void A_revision_gets_the_next_number_and_becomes_the_amount()
    {
        var (quote, r0) = Open();

        var r1 = quote.Revise(r0, 380_000m, "60 gün teslim", Day, Now, Ayse);

        r1.RevisionNo.ShouldBe(1);
        r1.Amount.ShouldBe(380_000m);
        r1.CreatedOn.ShouldBe(Day);
        quote.CurrentRevision.ShouldBe(1);
        quote.Amount.ShouldBe(380_000m);
        r0.Amount.ShouldBe(395_000m);
    }

    [Fact]
    public void A_revision_keeps_a_draft_in_draft_and_moves_a_sent_quote_to_revising()
    {
        var (draft, d0) = Open();
        draft.Revise(d0, 1m, null, Day, Now, Ayse);
        draft.State.ShouldBe(QuoteState.Draft);

        var (sent, s0) = Sent();
        var s1 = sent.Revise(s0, 1m, null, Day, Now, Ayse);
        sent.State.ShouldBe(QuoteState.Revising);
        sent.Revise(s1, 2m, null, Day, Now, Ayse);
        sent.State.ShouldBe(QuoteState.Revising);
    }

    [Theory]
    [InlineData("395000", "60 gün teslim")]
    [InlineData("395000", "  60 gün teslim  ")]
    public void An_unchanged_revision_is_refused(string amount, string note)
    {
        var (_, r0) = Open();

        Quote.CheckRevision(r0, decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), note)
            .ShouldContainKey("amount");
    }

    [Fact]
    public void A_revision_that_changes_the_amount_or_the_note_is_accepted()
    {
        var (_, r0) = Open();

        Quote.CheckRevision(r0, 395_001m, "60 gün teslim").ShouldBeEmpty();
        Quote.CheckRevision(r0, 395_000m, "45 gün teslim").ShouldBeEmpty();
        Quote.CheckRevision(r0, 0m, "x").ShouldContainKey("amount");
        Quote.CheckRevision(r0, 1m, new string('n', 2001)).ShouldContainKey("scopeNote");
    }

    [Fact]
    public void Sending_moves_draft_and_revising_to_sent_only()
    {
        var (quote, r0) = Open();
        quote.CanSend.ShouldBeTrue();
        quote.Send();
        quote.State.ShouldBe(QuoteState.Sent);
        quote.CanSend.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(quote.Send);

        quote.Revise(r0, 1m, null, Day, Now, Ayse);
        quote.CanSend.ShouldBeTrue();
        quote.Send();
        quote.State.ShouldBe(QuoteState.Sent);
    }

    [Fact]
    public void A_sent_quote_closes_as_won_lost_or_abandoned_and_keeps_the_result()
    {
        var (won, _) = Sent();
        won.Close(QuoteState.Won, null, "imzalandı", Day, Now, Ayse);
        won.State.ShouldBe(QuoteState.Won);
        won.OutcomeNote.ShouldBe("imzalandı");
        won.ClosedOn.ShouldBe(Day);
        won.ClosedAt.ShouldBe(Now);
        won.ClosedByUserId.ShouldBe(Ayse);
        won.LossReason.ShouldBeNull();

        var (lost, _) = Sent();
        lost.Close(QuoteState.Lost, LossReason.Competitor, null, Day, Now, Ayse);
        lost.State.ShouldBe(QuoteState.Lost);
        lost.LossReason.ShouldBe(LossReason.Competitor);
        lost.OutcomeNote.ShouldBeNull();

        var (abandoned, _) = Sent();
        abandoned.Close(QuoteState.Abandoned, null, null, Day, Now, Ayse);
        abandoned.State.ShouldBe(QuoteState.Abandoned);
    }

    [Fact]
    public void A_draft_closes_only_as_abandoned()
    {
        var (draft, _) = Open();

        Quote.CheckClose(draft.State, QuoteState.Won, null, null).ShouldContainKey("outcome");
        Quote.CheckClose(draft.State, QuoteState.Lost, LossReason.Price, null).ShouldContainKey("outcome");
        Quote.CheckClose(draft.State, QuoteState.Abandoned, null, null).ShouldBeEmpty();
    }

    [Fact]
    public void The_reason_belongs_to_lost_alone_and_the_note_has_a_limit()
    {
        Quote.CheckClose(QuoteState.Sent, QuoteState.Lost, null, null).ShouldContainKey("reason");
        Quote.CheckClose(QuoteState.Sent, QuoteState.Won, LossReason.Price, null).ShouldContainKey("reason");
        Quote.CheckClose(QuoteState.Sent, QuoteState.Abandoned, LossReason.Other, null).ShouldContainKey("reason");
        Quote.CheckClose(QuoteState.Sent, QuoteState.Lost, LossReason.Timing, new string('n', 501)).ShouldContainKey("note");
        Quote.CheckClose(QuoteState.Sent, QuoteState.Lost, LossReason.Timing, new string('n', 500)).ShouldBeEmpty();
        Quote.CheckClose(QuoteState.Sent, QuoteState.Sent, null, null).ShouldContainKey("outcome");
    }

    [Fact]
    public void A_closed_quote_takes_no_revision_sending_hand_over_or_second_result()
    {
        var (quote, r0) = Sent();
        quote.Close(QuoteState.Lost, LossReason.Price, null, Day, Now, Ayse);

        quote.State.IsClosed().ShouldBeTrue();
        quote.CanSend.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => quote.Revise(r0, 1m, null, Day, Now, Ayse));
        Should.Throw<InvalidOperationException>(quote.Send);
        Should.Throw<InvalidOperationException>(() => quote.HandTo(Guid.CreateVersion7()));
        Should.Throw<InvalidOperationException>(() => quote.Close(QuoteState.Won, null, null, Day, Now, Ayse));
        Quote.CheckClose(quote.State, QuoteState.Won, null, null).ShouldContainKey("outcome");
    }

    [Fact]
    public void Every_change_raises_the_version()
    {
        var (quote, r0) = Open();
        quote.Version.ShouldBe(0);

        var r1 = quote.Revise(r0, 1m, null, Day, Now, Ayse);
        quote.Version.ShouldBe(1);
        quote.Send();
        quote.Version.ShouldBe(2);
        quote.HandTo(Guid.CreateVersion7());
        quote.Version.ShouldBe(3);
        quote.Revise(r1, 2m, null, Day, Now, Ayse);
        quote.Version.ShouldBe(4);
        quote.Close(QuoteState.Abandoned, null, null, Day, Now, Ayse);
        quote.Version.ShouldBe(5);
    }
}
