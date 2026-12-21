using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Infrastructure.Identity;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// Spec 0002, AC-4, the secondary proof, full profile only: the three failing paths take comparable
/// time. The primary proof is that each makes one hash computation (Application.Tests).
/// The run alternates the paths, so a slow moment of the machine hits all three alike.
/// </summary>
public sealed class SignInTimingTests(DatabaseFixture database)
{
    private const int Attempts = 50;

    [Fact]
    public async Task Unknown_e_mail_wrong_password_and_no_password_take_comparable_time()
    {
        var known = await database.CreateSignedUpTenantAsync("Timing A");
        var withoutPassword = await database.CreateTenantAsync("Timing B");
        await using var api = new TestApi(database, services => services.AddSingleton(new AttemptLimits
        {
            AttemptsPerMinute = 100_000,
            FailuresPerHour = 100_000,
            PairFailures = 100_000,
            AccountFreeFailures = 100_000,
        }));
        using var client = api.Client("192.0.2.81");
        var emails = new[] { $"{Guid.NewGuid():N}@ornek.test", known.Email, withoutPassword.Email };
        var times = emails.Select(_ => new List<double>()).ToArray();

        foreach (var email in emails)
        {
            (await client.SignInAsync(email, "yanlis-parola-1234")).Dispose();
        }

        for (var round = 0; round < Attempts; round++)
        {
            for (var path = 0; path < emails.Length; path++)
            {
                var started = Stopwatch.GetTimestamp();
                using var response = await client.SignInAsync(emails[path], "yanlis-parola-1234");
                times[path].Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                ((int)response.StatusCode).ShouldBe(401);
            }
        }

        var medians = times.Select(Median).ToArray();
        var allowed = Math.Max(0.25 * medians.Min(), 20);
        (medians.Max() - medians.Min()).ShouldBeLessThanOrEqualTo(allowed, string.Join(" / ", medians.Select(m => $"{m:F1} ms")));
    }

    private static double Median(List<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }
}
