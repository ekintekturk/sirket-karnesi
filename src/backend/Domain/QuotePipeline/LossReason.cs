namespace SirketKarnesi.Domain.QuotePipeline;

/// <summary>Why a quote was lost (spec 0006, R3): fiyat, rakip, zamanlama, diğer.</summary>
public enum LossReason
{
    Price,
    Competitor,
    Timing,
    Other,
}
