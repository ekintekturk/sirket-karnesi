using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using SirketKarnesi.Api;
using SirketKarnesi.Application;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Infrastructure;
using SirketKarnesi.Infrastructure.Identity;
using SirketKarnesi.Infrastructure.Telemetry;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ClaimsCaller>();
builder.Services.AddScoped<ICallerTenant>(provider => provider.GetRequiredService<ClaimsCaller>());
builder.Services.AddScoped<ICallerIdentity>(provider => provider.GetRequiredService<ClaimsCaller>());
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddTelemetry(builder.Configuration, "sirket-karnesi-api");
builder.Services.AddProblemDetails();

// The tenant comes from this token only (spec 0002, R2); every endpoint needs it unless it says otherwise.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.RequireHttpsMetadata = false;
});
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<AuthSettings, TimeProvider>((options, settings, time) =>
        options.TokenValidationParameters = settings.ValidationParameters(time));
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// The client address counts only from a configured proxy (spec 0002, R4a); nothing is trusted by default.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    foreach (var proxy in (builder.Configuration["Auth:KnownProxies"] ?? "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        options.KnownProxies.Add(IPAddress.Parse(proxy));
    }
});
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "Şirket Karnesi API";
    document.Servers?.Clear();
    return Task.CompletedTask;
}));

var app = builder.Build();
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapSystemStatus();
app.MapAuth();
app.MapScorecard();
app.MapQuotePipeline();
app.MapJobs();
app.Run();

namespace SirketKarnesi.Api
{
    /// <summary>Names this assembly for the tests.</summary>
    public sealed class ApiHost;
}
