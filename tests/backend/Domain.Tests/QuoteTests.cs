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
}
