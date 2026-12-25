using System.Globalization;

namespace SirketKarnesi.Domain.QuotePipeline;

/// <summary>BR-2: TKF-YYYY-NNNN, counted per organization and year from 1.</summary>
public readonly record struct QuoteNumber
{
    public QuoteNumber(int year, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 2000);
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        Year = year;
        Sequence = sequence;
    }

    public int Year { get; }

    public int Sequence { get; }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"TKF-{Year:D4}-{Sequence:D4}");
}
