using System.Diagnostics;

namespace SirketKarnesi.Application.Pipeline;

public static class ApplicationTelemetry
{
    public const string SourceName = "SirketKarnesi.Application";

    internal static readonly ActivitySource Source = new(SourceName);
}
