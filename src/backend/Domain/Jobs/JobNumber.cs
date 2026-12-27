using System.Globalization;

namespace SirketKarnesi.Domain.Jobs;

/// <summary>BR-2, BR-3: stored JOB-NNNN, counted per organization from 1 and never reset; shown İŞ-NNNN.</summary>
public readonly record struct JobNumber
{
    private const string StoredPrefix = "JOB-";

    public JobNumber(int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        Sequence = sequence;
    }

    public int Sequence { get; }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{StoredPrefix}{Sequence:D4}");

    /// <summary>The stored number as people read it.</summary>
    public static string Display(string stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        return stored.StartsWith(StoredPrefix, StringComparison.Ordinal) ? "İŞ-" + stored[StoredPrefix.Length..] : stored;
    }
}
