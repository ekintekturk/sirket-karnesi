namespace SirketKarnesi.Domain.Jobs;

/// <summary>A revenue line before it is stored: its month and planned amount.</summary>
public sealed record PlannedLine(Month Month, decimal Amount);
