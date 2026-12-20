using System.Globalization;
using SirketKarnesi.Api;
using SirketKarnesi.Application;
using SirketKarnesi.Infrastructure;
using SirketKarnesi.Infrastructure.Telemetry;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddTelemetry(builder.Configuration, "sirket-karnesi-api");
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "Şirket Karnesi API";
    document.Servers?.Clear();
    return Task.CompletedTask;
}));

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapSystemStatus();
app.Run();

namespace SirketKarnesi.Api
{
    /// <summary>Names this assembly for the tests.</summary>
    public sealed class ApiHost;
}
