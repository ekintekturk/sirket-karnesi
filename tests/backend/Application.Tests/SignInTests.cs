using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.Identity;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Identity;
using SirketKarnesi.Domain.Tenancy;
using Xunit;

namespace SirketKarnesi.Application.Tests;

/// <summary>
/// Spec 0002, AC-4, the primary proof: an unknown e-mail, a user without a password and a wrong
/// password each make exactly one password computation and give the same outcome.
/// </summary>
public sealed class SignInTests
{
    private const string Known = "ayse@ornek.test";
    private const string WithoutPassword = "deniz@ornek.test";

    [Theory]
    [InlineData("nobody@ornek.test", "any-password")]
    [InlineData(WithoutPassword, "any-password")]
    [InlineData(Known, "wrong-password")]
    public async Task Every_failing_path_computes_one_hash_and_answers_alike(string email, string password)
    {
        var (dispatcher, hasher, limiter) = Build();
        var result = await dispatcher.SendAsync(
            new SignInCommand(email, password, "192.0.2.1"), TestContext.Current.CancellationToken);

        result.Value.ShouldBe(new SignInOutcome(SignInResult.WrongCredentials));
        hasher.Calls.ShouldBe(1);
        limiter.Log.ShouldBe(["begin", "failed"]);
    }

    [Fact]
    public async Task The_right_password_signs_in_with_one_hash_computation()
    {
        var (dispatcher, hasher, limiter) = Build();
        var result = await dispatcher.SendAsync(
            new SignInCommand("AYSE@Ornek.test", "right-password", "192.0.2.1"), TestContext.Current.CancellationToken);

        result.Value.Result.ShouldBe(SignInResult.SignedIn);
        hasher.Calls.ShouldBe(1);
        limiter.Log.ShouldBe(["begin", "succeeded"]);
    }

    [Fact]
    public async Task A_refused_attempt_checks_no_password_and_counts_nothing()
    {
        var (dispatcher, hasher, limiter) = Build(TimeSpan.FromSeconds(4));
        var result = await dispatcher.SendAsync(
            new SignInCommand(Known, "right-password", "192.0.2.1"), TestContext.Current.CancellationToken);

        result.Value.ShouldBe(new SignInOutcome(SignInResult.Refused, RetryAfter: TimeSpan.FromSeconds(4)));
        hasher.Calls.ShouldBe(0);
        limiter.Log.ShouldBe(["begin"]);
    }

    private static (IDispatcher, CountingHasher, RecordingLimiter) Build(TimeSpan wait = default)
    {
        var hasher = new CountingHasher();
        var limiter = new RecordingLimiter(wait);
        var tenant = Guid.CreateVersion7();
        var services = new ServiceCollection();
        services.AddSingleton<IPasswordHasher>(hasher);
        services.AddSingleton<IAttemptLimiter>(limiter);
        services.AddSingleton<ISignInLookup>(new Lookup(new Dictionary<string, SignInIdentity>
        {
            [Known] = new(Guid.CreateVersion7(), tenant, "hash-of-right-password"),
            [WithoutPassword] = new(Guid.CreateVersion7(), tenant, null),
        }));
        services.AddSingleton<ITokenIssuer, Tokens>();
        services.AddSingleton<ITenantScope, PassThroughScope>();
        services.AddSingleton<IIdentityStore, Store>();
        services.AddSingleton<ISecurityEvents, NoEvents>();
        services.AddApplication();
        return (services.BuildServiceProvider().GetRequiredService<IDispatcher>(), hasher, limiter);
    }

    private sealed class CountingHasher : IPasswordHasher
    {
        public int Calls { get; private set; }

        public string Hash(string password) => "hash-of-" + password;

        public bool Verify(string? passwordHash, string password)
        {
            Calls++;
            return passwordHash == Hash(password);
        }
    }

    private sealed class RecordingLimiter(TimeSpan wait) : IAttemptLimiter
    {
        public List<string> Log { get; } = [];

        public Task<AttemptDecision> BeginAsync(string normalizedEmail, string address, CancellationToken cancellationToken)
        {
            Log.Add("begin");
            return Task.FromResult(new AttemptDecision(wait));
        }

        public Task FailedAsync(string normalizedEmail, string address, CancellationToken cancellationToken)
        {
            Log.Add("failed");
            return Task.CompletedTask;
        }

        public Task SucceededAsync(string normalizedEmail, string address, CancellationToken cancellationToken)
        {
            Log.Add("succeeded");
            return Task.CompletedTask;
        }
    }

    private sealed class Lookup(Dictionary<string, SignInIdentity> users) : ISignInLookup
    {
        public Task<SignInIdentity?> FindAsync(string normalizedEmail, CancellationToken cancellationToken) =>
            Task.FromResult(users.GetValueOrDefault(normalizedEmail));
    }

    private sealed class Tokens : ITokenIssuer
    {
        public IssuedAccess IssueAccess(Guid userId, Guid tenantId, Role role, DateTimeOffset now) => new("token", now);

        public IssuedCredential NewCredential(Guid tenantId) => new("credential", new byte[32]);

        public VerifiedCredential? Verify(string credential) => null;
    }

    private sealed class PassThroughScope : ITenantScope
    {
        public Task<Result<T>> ExecuteAsync<T>(
            Guid tenantId, Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken) =>
            work(cancellationToken);
    }

    private sealed class Store : IIdentityStore
    {
        public Task<Role?> FindRoleAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<Role?>(Role.Owner);

        public Task<User?> FindUserByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
            Task.FromResult<User?>(null);

        public Task<CurrentSession?> GetCurrentAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<CurrentSession?>(null);

        public Task<SignInSession?> FindSessionAsync(byte[] credentialHash, CancellationToken cancellationToken) =>
            Task.FromResult<SignInSession?>(null);

        public Task AddSessionAsync(SignInSession session, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> TryUseSessionAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(true);

        public Task LockFamilyAsync(Guid familyId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task SaveAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class NoEvents : ISecurityEvents
    {
        public void Record(SecurityEvent kind, Guid? userId, Guid? organizationId, string? address)
        {
        }
    }
}
