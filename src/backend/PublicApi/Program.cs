using System.Globalization;
using SirketKarnesi.Infrastructure.Telemetry;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);
builder.Services.AddTelemetry(builder.Configuration, "sirket-karnesi-public-api");
builder.Services.AddProblemDetails();

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));
app.Run();

namespace SirketKarnesi.PublicApi
{
    /// <summary>Names this assembly for the tests.</summary>
    public sealed class PublicApiHost;
}
