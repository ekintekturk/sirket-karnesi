using Shouldly;
using SirketKarnesi.Domain.QuotePipeline;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

public sealed class QuoteNumberTests
{
    [Theory]
    [InlineData(2026, 1, "TKF-2026-0001")]
    [InlineData(2026, 41, "TKF-2026-0041")]
    [InlineData(2027, 9999, "TKF-2027-9999")]
    [InlineData(2027, 10000, "TKF-2027-10000")]
    public void The_number_reads_tkf_year_and_four_digits(int year, int sequence, string expected) =>
        new QuoteNumber(year, sequence).ToString().ShouldBe(expected);

    [Fact]
    public void The_sequence_starts_at_one() =>
        Should.Throw<ArgumentOutOfRangeException>(() => new QuoteNumber(2026, 0));
}
