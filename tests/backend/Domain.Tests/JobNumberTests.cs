using Shouldly;
using SirketKarnesi.Domain.Jobs;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

public sealed class JobNumberTests
{
    [Theory]
    [InlineData(1, "JOB-0001", "İŞ-0001")]
    [InlineData(55, "JOB-0055", "İŞ-0055")]
    [InlineData(10000, "JOB-10000", "İŞ-10000")]
    public void The_number_is_stored_as_job_and_shown_as_is(int sequence, string stored, string shown)
    {
        var number = new JobNumber(sequence);
        number.ToString().ShouldBe(stored);
        JobNumber.Display(stored).ShouldBe(shown);
    }

    [Fact]
    public void The_sequence_starts_at_one() => Should.Throw<ArgumentOutOfRangeException>(() => new JobNumber(0));
}
