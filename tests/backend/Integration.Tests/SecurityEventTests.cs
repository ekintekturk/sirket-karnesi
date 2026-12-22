using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// Spec 0002, AC-14: every security event is recorded with its fields, and no password, token, e-mail
/// or plain address appears in any log line or span, whatever happens.
/// </summary>
public sealed class SecurityEventTests(DatabaseFixture database)
{
    [Fact]
    public async Task Events_are_recorded_and_nothing_secret_or_personal_leaks()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Events A");
        var logs = new Capture();
        var spans = new ConcurrentQueue<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => spans.Enqueue(
                $"{activity.Source.Name} {activity.DisplayName} {string.Join(" ", activity.TagObjects.Select(t => $"{t.Key}={t.Value}"))} " +
                string.Join(" ", activity.Events.Select(e => e.Name + string.Join(" ", e.Tags.Select(t => $"{t.Key}={t.Value}"))))),
        };
        ActivitySource.AddActivityListener(listener);
        await using var api = new TestApi(database, services => services.AddSingleton<ILoggerProvider>(logs));
        const string peer = "203.0.113.99";
        using var client = api.Client(peer);
        var secrets = new List<string> { DatabaseFixture.Password, "yanlis-parola-1234", tenant.Email, peer }; // gitleaks:allow — made-up test values

        (await client.SignInAsync(tenant.Email, "yanlis-parola-1234")).Dispose();
        using var signedIn = await client.SignInAsync(tenant.Email, DatabaseFixture.Password);
        var first = signedIn.Credential()!;
        secrets.AddRange([first, await signedIn.AccessTokenAsync()]);
        using var renewed = await client.RenewAsync();
        secrets.AddRange([renewed.Credential()!, await renewed.AccessTokenAsync()]);
        using var thief = api.Client("203.0.113.98");
        thief.DefaultRequestHeaders.Add("Cookie", $"sk_renewal={first}");
        (await thief.RenewAsync()).Dispose();
        using var other = api.Client("203.0.113.97");
        for (var i = 0; i < 6; i++)
        {
            (await other.SignInAsync(tenant.Email, "yanlis-parola-1234")).Dispose();
        }

        using var again = await client.SignInAsync(tenant.Email, DatabaseFixture.Password);
        (await client.PostAsync("/api/auth/sign-out", null, TestContext.Current.CancellationToken)).Dispose();
        secrets.AddRange(["203.0.113.98", "203.0.113.97", tenant.Email.ToUpperInvariant(), tenant.Email.Split('@')[0]]);

        var events = logs.Lines.Where(l => l.EventId == 4000).Select(l => l.Text).ToList();
        foreach (var kind in new[] { "SignInFailed", "SignedIn", "RenewalReused", "SignInRefusedByLimit", "SignedOut" })
        {
            events.ShouldContain(text => text.Contains($"Security event {kind}:"), kind);
        }

        events.Where(e => e.Contains("SignedIn:")).ShouldAllBe(e =>
            e.Contains($"organization {tenant.Id}") && e.Contains("address digest ") && !e.Contains("address digest -"));

        var everything = logs.Lines.Select(l => l.Text).Concat(spans).ToList();
        everything.ShouldNotBeEmpty();
        foreach (var secret in secrets)
        {
            everything.Where(text => text.Contains(secret, StringComparison.OrdinalIgnoreCase)).ShouldBeEmpty(secret);
        }
    }

    private sealed class Capture : ILoggerProvider
    {
        public ConcurrentQueue<(int EventId, string Text)> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Logger(Capture capture, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                capture.Lines.Enqueue((eventId.Id, $"{category} {formatter(state, exception)} {state} {exception}"));
        }
    }
}
