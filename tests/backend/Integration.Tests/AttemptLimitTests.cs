using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Infrastructure.Identity;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0002, AC-7, AC-8 and AC-11: the attempt limits, through the real API and Redis.</summary>
public sealed class AttemptLimitTests(DatabaseFixture database)
{
    private const string Wrong = "yanlis-parola-1234";

    [Fact]
    public void The_defaults_are_the_values_of_the_spec()
    {
        var limits = new AttemptLimits();
        (limits.PairFailures, limits.PairBlock).ShouldBe((5, TimeSpan.FromMinutes(15)));
        (limits.AttemptsPerMinute, limits.AttemptWindow).ShouldBe((30, TimeSpan.FromMinutes(1)));
        (limits.FailuresPerHour, limits.FailureWindow).ShouldBe((100, TimeSpan.FromHours(1)));
        (limits.AccountFreeFailures, limits.AccountFirstWait, limits.AccountMaxWait)
            .ShouldBe((5, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(8)));
        limits.AccountMemory.ShouldBe(TimeSpan.FromMinutes(15));
        limits.KnownAddressLifetime.ShouldBe(TimeSpan.FromDays(30));
    }

    [Fact]
    public async Task Five_failures_block_the_pair_for_fifteen_minutes_even_with_the_right_password()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Limit A");
        await using var api = new TestApi(database);
        using var client = api.Client(Peer());
        for (var i = 0; i < 5; i++)
        {
            (await client.SignInAsync(tenant.Email, Wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var refused = await client.SignInAsync(tenant.Email, DatabaseFixture.Password);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.GetValues("Retry-After").Single().ShouldBe("900");
        refused.Credential().ShouldBeNull();

        // Meanwhile the same account signs in from another address.
        (await api.Client(Peer()).SignInAsync(tenant.Email, DatabaseFixture.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task After_the_block_the_right_password_works_again()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Limit B");
        await using var api = new TestApi(database, Limits(new AttemptLimits { PairBlock = TimeSpan.FromSeconds(2) }));
        using var client = api.Client(Peer());
        for (var i = 0; i < 5; i++)
        {
            await client.SignInAsync(tenant.Email, Wrong);
        }

        (await client.SignInAsync(tenant.Email, DatabaseFixture.Password)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        await Task.Delay(TimeSpan.FromSeconds(2.5), TestContext.Current.CancellationToken);
        (await client.SignInAsync(tenant.Email, DatabaseFixture.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Failures_from_many_addresses_make_the_account_wait_longer_except_from_a_known_address()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Limit C");
        await using var api = new TestApi(database);
        var known = Peer();
        (await api.Client(known).SignInAsync(tenant.Email, DatabaseFixture.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);

        for (var i = 0; i < 5; i++)
        {
            (await api.Client(Peer()).SignInAsync(tenant.Email, Wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await api.Client(Peer()).SignInAsync(tenant.Email, DatabaseFixture.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        for (var i = 0; i < 5; i++)
        {
            (await api.Client(Peer()).SignInAsync(tenant.Email, Wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        foreach (var wait in new[] { 1, 2, 4, 8, 8 })
        {
            (await api.Client(Peer()).SignInAsync(tenant.Email, Wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            using var refused = await api.Client(Peer()).SignInAsync(tenant.Email, DatabaseFixture.Password);
            refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
            refused.Headers.GetValues("Retry-After").Single().ShouldBe($"{wait}");

            // Refused attempts are neither counted nor do they extend the wait.
            using var again = await api.Client(Peer()).SignInAsync(tenant.Email, Wrong);
            int.Parse(again.Headers.GetValues("Retry-After").Single()).ShouldBeLessThanOrEqualTo(wait);
            await Task.Delay(TimeSpan.FromSeconds(wait) + TimeSpan.FromMilliseconds(150), TestContext.Current.CancellationToken);
        }

        (await api.Client(Peer()).SignInAsync(tenant.Email, Wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await api.Client(Peer()).SignInAsync(tenant.Email, DatabaseFixture.Password)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await api.Client(known).SignInAsync(tenant.Email, DatabaseFixture.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>Review 0002, H-1: attempts sent at once cannot all pass before the first is counted.</summary>
    [Fact]
    public async Task Parallel_wrong_attempts_on_one_pair_are_let_through_five_times_only()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Limit G");
        await using var api = new TestApi(database);
        var peer = Peer();
        var answers = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => api.Client(peer).SignInAsync(tenant.Email, Wrong)));

        answers.Count(a => a.StatusCode == HttpStatusCode.Unauthorized).ShouldBe(5);
        answers.Count(a => a.StatusCode == HttpStatusCode.TooManyRequests).ShouldBe(7);
    }

    /// <summary>Review 0002, H-1: once the account waits, a burst from new addresses gets one attempt.</summary>
    [Fact]
    public async Task After_five_failures_a_parallel_burst_from_new_addresses_gets_one_attempt()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Limit H");
        await using var api = new TestApi(database);
        for (var i = 0; i < 5; i++)
        {
            (await api.Client(Peer()).SignInAsync(tenant.Email, Wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var answers = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => api.Client(Peer()).SignInAsync(tenant.Email, Wrong)));

        answers.Count(a => a.StatusCode == HttpStatusCode.Unauthorized).ShouldBe(1);
        answers.Count(a => a.StatusCode == HttpStatusCode.TooManyRequests).ShouldBe(11);
    }

    /// <summary>
    /// VERIFY round 1, L-1 (AC-8): refusals by the pair block and by both address limits are neither
    /// counted nor extend the wait. Short windows; Retry-After shrinks and the limit ends on time.
    /// </summary>
    public static TheoryData<string> Refusers => new() { "pair block", "attempts per minute", "failures per hour" };

    [Theory]
    [MemberData(nameof(Refusers))]
    public async Task A_refused_attempt_neither_counts_nor_extends_the_wait(string limit)
    {
        // The limiter keeps its windows as Redis key lifetimes, which a fake clock cannot move; the window
        // is long enough that two admitted attempts and four refusals 0.5 s apart fit with seconds to spare.
        var window = TimeSpan.FromSeconds(6);
        var limits = limit switch
        {
            "pair block" => new AttemptLimits { PairFailures = 2, PairBlock = window },
            "attempts per minute" => new AttemptLimits { AttemptsPerMinute = 2, AttemptWindow = window },
            _ => new AttemptLimits { FailuresPerHour = 2, FailureWindow = window },
        };
        var tenant = await database.CreateSignedUpTenantAsync("Limit I");
        await using var api = new TestApi(database, Limits(limits));
        using var client = api.Client(Peer());
        for (var i = 0; i < 2; i++)
        {
            (await client.SignInAsync(tenant.Email, Wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        // The first refusal says when the limit ends; refusals after it must not move that moment.
        var firstRefusal = TimeProvider.System.GetTimestamp();
        var waits = new List<int>();
        for (var i = 0; i < 4; i++)
        {
            using var refused = await client.SignInAsync(tenant.Email, Wrong);
            refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
            waits.Add(int.Parse(refused.Headers.GetValues("Retry-After").Single()));
            await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
        }

        waits.ShouldBe(waits.OrderByDescending(w => w).ToList());
        waits[^1].ShouldBeLessThan(waits[0]);

        var end = TimeSpan.FromSeconds(waits[0]) + TimeSpan.FromMilliseconds(300);
        await Task.Delay(end - TimeProvider.System.GetElapsedTime(firstRefusal), TestContext.Current.CancellationToken);
        (await client.SignInAsync(tenant.Email, DatabaseFixture.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_address_is_stopped_after_thirty_attempts_a_minute()
    {
        await using var api = new TestApi(database);
        using var client = api.Client(Peer());
        for (var i = 0; i < 30; i++)
        {
            (await client.SignInAsync(Unknown(), Wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var refused = await client.SignInAsync(Unknown(), Wrong);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        int.Parse(refused.Headers.GetValues("Retry-After").Single()).ShouldBeInRange(1, 60);
    }

    [Fact]
    public async Task An_address_is_stopped_after_its_failures_of_the_hour()
    {
        await using var api = new TestApi(database, Limits(new AttemptLimits { FailuresPerHour = 4 }));
        using var client = api.Client(Peer());
        for (var i = 0; i < 4; i++)
        {
            (await client.SignInAsync(Unknown(), Wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var refused = await client.SignInAsync(Unknown(), Wrong);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        int.Parse(refused.Headers.GetValues("Retry-After").Single()).ShouldBeInRange(3590, 3600);
    }

    [Fact]
    public async Task An_unknown_e_mail_is_limited_exactly_like_a_known_one()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Limit D");
        await using var api = new TestApi(database);
        var answers = new List<string>();
        foreach (var email in new[] { tenant.Email, Unknown() })
        {
            using var client = api.Client(Peer());
            var statuses = new List<int>();
            for (var i = 0; i < 6; i++)
            {
                using var response = await client.SignInAsync(email, Wrong);
                statuses.Add((int)response.StatusCode);
                if (i == 5)
                {
                    statuses.Add(int.Parse(response.Headers.GetValues("Retry-After").Single()));
                }
            }

            answers.Add(string.Join(",", statuses));
        }

        answers.ShouldBe(["401,401,401,401,401,429,900", "401,401,401,401,401,429,900"]);
    }

    [Fact]
    public async Task Only_keyed_digests_are_stored_and_a_known_address_is_kept_thirty_days()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Limit E");
        await using var api = new TestApi(database);
        var peer = Peer();
        await api.Client(peer).SignInAsync(tenant.Email, Wrong);
        (await api.Client(peer).SignInAsync(tenant.Email, DatabaseFixture.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var keys = await database.RedisKeysAsync();
        keys.ShouldNotBeEmpty();
        keys.ShouldAllBe(k => !k.Key.Contains(peer) && !k.Key.Contains(tenant.Email) && !k.Key.Contains(tenant.Email.Split('@')[0]));
        keys.Where(k => k.Key.StartsWith("sk:attempt:known-address:", StringComparison.Ordinal))
            .Select(k => k.MillisecondsLeft)
            .ShouldContain(left => left > TimeSpan.FromDays(30).TotalMilliseconds - 60_000
                && left <= TimeSpan.FromDays(30).TotalMilliseconds);
        keys.ShouldAllBe(k => k.MillisecondsLeft > 0);
    }

    [Fact]
    public async Task Without_the_counters_nobody_signs_in_and_an_open_session_still_renews()
    {
        var tenant = await database.CreateSignedUpTenantAsync("Limit F");
        await using var api = new TestApi(database);
        using var client = api.Client(Peer());
        (await client.SignInAsync(tenant.Email, DatabaseFixture.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await database.PauseRedisAsync();
        try
        {
            var started = TimeProvider.System.GetTimestamp();
            using var refused = await api.Client(Peer()).SignInAsync(tenant.Email, DatabaseFixture.Password);
            refused.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            refused.Credential().ShouldBeNull();
            TimeProvider.System.GetElapsedTime(started).ShouldBeLessThan(TimeSpan.FromSeconds(10));
            (await client.RenewAsync()).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            await database.UnpauseRedisAsync();
        }
    }

    private static Action<IServiceCollection> Limits(AttemptLimits limits) => services => services.AddSingleton(limits);

    private static string Unknown() => $"{Guid.NewGuid():N}@ornek.test";

    private static string Peer() => $"10.{Random.Shared.Next(1, 255)}.{Random.Shared.Next(1, 255)}.{Random.Shared.Next(1, 255)}";
}
