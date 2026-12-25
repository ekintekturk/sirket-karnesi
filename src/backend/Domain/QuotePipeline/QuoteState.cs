namespace SirketKarnesi.Domain.QuotePipeline;

/// <summary>BR-4. This slice (spec 0005) opens quotes in Draft; the others come with spec 0006.</summary>
public enum QuoteState
{
    Draft,
    Sent,
    Revising,
    Won,
    Lost,
    Abandoned,
}
