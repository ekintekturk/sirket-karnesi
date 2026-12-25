using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Api;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0006, AC-7: the quarter by closing day in the organization's time zone.</summary>
public sealed class QuoteFiguresTests(DatabaseFixture database)
{
    [Fact]
    public async Task The_quarter_follows_the_closing_day_in_the_organization_time_zone()
    {
        var clock = QuoteTests.Clock("2026-03-31T20:30:00Z");
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(clock));
        var org = await PipelineWorld.CreateAsync(database, api, "Çeyrek", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Vega Lojistik");
        var (march, v1) = await org["owner"].SentQuoteAsync(customer.Id, 100_000m);
        var (april, v2) = await org["owner"].SentQuoteAsync(customer.Id, 300_000m);

        await org["owner"].CloseAsync(march, "Won", null, null, v1).OkAsync();
        (await org["owner"].ListAsync()).Figures.ShouldBe(new FiguresResponse(2026, 1, 1, 0, 1m, 1m),
            "23:30 on 31 March in Istanbul is still Q1");

        clock.Advance(TimeSpan.FromHours(1));
        await org["owner"].SignInAgainAsync();
        await org["owner"].CloseAsync(april, "Lost", "Price", null, v2).OkAsync();
        (await org["owner"].DetailAsync(april)).Result!.ClosedOn.ShouldBe(new DateOnly(2026, 4, 1));
        (await org["owner"].ListAsync()).Figures.ShouldBe(new FiguresResponse(2026, 2, 0, 1, 0m, 0m),
            "00:30 on 1 April in Istanbul is Q2, though it is still 31 March in UTC");
    }

    [Fact]
    public async Task Abandoned_counts_in_neither_and_none_gives_a_dash()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Vazgeçildi", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Vega Lojistik");
        (await org["owner"].ListAsync()).Figures.ShouldSatisfyAllConditions(
            f => (f.Won, f.Lost).ShouldBe((0, 0)), f => f.WinRateByCount.ShouldBeNull(), f => f.WinRateByAmount.ShouldBeNull());

        var (quote, version) = await org["owner"].SentQuoteAsync(customer.Id);
        await org["owner"].CloseAsync(quote, "Abandoned", null, null, version).OkAsync();

        var figures = (await org["owner"].ListAsync()).Figures;
        (figures.Won, figures.Lost, figures.WinRateByCount, figures.WinRateByAmount).ShouldBe((0, 0, (decimal?)null, (decimal?)null));
    }

    [Fact]
    public async Task Figures_follow_role_and_responsible_filter()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Oran", "owner:Owner", "asli:Sales", "murat:Finance");
        var customer = await org["owner"].AddCustomerAsync("Vega Lojistik");
        foreach (var (who, outcome, amount) in new[]
        {
            ("asli", "Won", 300_000m), ("asli", "Won", 100_000m), ("asli", "Lost", 200_000m), ("owner", "Lost", 400_000m),
        })
        {
            var (quote, version) = await org[who].SentQuoteAsync(customer.Id, amount);
            await org[who].CloseAsync(quote, outcome, outcome == "Lost" ? "Price" : null, null, version).OkAsync();
        }

        var all = (await org["murat"].ListAsync()).Figures;
        (all.Won, all.Lost, all.WinRateByCount, all.WinRateByAmount).ShouldBe((2, 2, 0.5m, 0.4m));

        var asli = (await org["asli"].ListAsync($"?responsible={org["owner"].UserId}")).Figures;
        (asli.Won, asli.Lost, asli.WinRateByAmount).ShouldBe((2, 1, 400_000m / 600_000m), "Sales sees own, whatever the filter");

        var filtered = (await org["owner"].ListAsync($"?responsible={org["owner"].UserId}&state=draft&period=lastQuarter")).Figures;
        (filtered.Won, filtered.Lost).ShouldBe((0, 1), "the responsible filter applies, state and period do not");
    }
}
