namespace SirketKarnesi.Domain.QuotePipeline;

/// <summary>BR-4; the moves are in <see cref="Quote"/> (spec 0006, R2).</summary>
public enum QuoteState
{
    Draft,
    Sent,
    Revising,
    Won,
    Lost,
    Abandoned,
}

public static class QuoteStates
{
    /// <summary>Won, Lost and Abandoned are final.</summary>
    public static bool IsClosed(this QuoteState state) =>
        state is QuoteState.Won or QuoteState.Lost or QuoteState.Abandoned;
}
