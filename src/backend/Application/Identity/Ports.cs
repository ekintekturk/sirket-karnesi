using SirketKarnesi.Domain.Identity;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Identity;

/// <summary>Password hashing. <see cref="Verify"/> costs the same whether or not a hash exists (spec 0002, R5).</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    /// <summary>Exactly one hash computation: against a fake hash when there is none.</summary>
    bool Verify(string? passwordHash, string password);
}

/// <summary>Spec 0002, R4: the attempt limits. Refusals answer at once and are never counted.</summary>
public interface IAttemptLimiter
{
    /// <summary>Counts the attempt if every limit allows it, else says how long to wait.</summary>
    Task<AttemptDecision> BeginAsync(string normalizedEmail, string address, CancellationToken cancellationToken);

    Task FailedAsync(string normalizedEmail, string address, CancellationToken cancellationToken);

    Task SucceededAsync(string normalizedEmail, string address, CancellationToken cancellationToken);
}

public readonly record struct AttemptDecision(TimeSpan RetryAfter)
{
    public bool Allowed => RetryAfter <= TimeSpan.Zero;
}

/// <summary>The attempt counters cannot be reached: nobody signs in (spec 0002, R9).</summary>
public sealed class AttemptLimiterUnavailableException(Exception inner)
    : Exception("The attempt counters are unavailable.", inner);

public sealed record IssuedAccess(string Token, DateTimeOffset ExpiresAt);

/// <summary>A renewal credential: the value goes to the browser, only its hash is stored.</summary>
public sealed record IssuedCredential(string Value, byte[] Hash);

/// <summary>A credential whose signature holds: its tenant can be trusted.</summary>
public sealed record VerifiedCredential(Guid TenantId, byte[] Hash);

public interface ITokenIssuer
{
    IssuedAccess IssueAccess(Guid userId, Guid tenantId, Role role, DateTimeOffset now);

    IssuedCredential NewCredential(Guid tenantId);

    /// <summary>Null for anything not issued by <see cref="NewCredential"/> with the current key.</summary>
    VerifiedCredential? Verify(string credential);
}

public sealed record CurrentSession(Guid OrganizationId, string OrganizationName, Guid UserId, string UserName, Role Role);

/// <summary>Users and sessions of the current tenant; used inside a tenant scope only.</summary>
public interface IIdentityStore
{
    Task<Role?> FindRoleAsync(Guid userId, CancellationToken cancellationToken);

    Task<User?> FindUserByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);

    Task<CurrentSession?> GetCurrentAsync(Guid userId, CancellationToken cancellationToken);

    Task<SignInSession?> FindSessionAsync(byte[] credentialHash, CancellationToken cancellationToken);

    Task AddSessionAsync(SignInSession session, CancellationToken cancellationToken);

    /// <summary>Marks the session used unless it already is: false means a second use.</summary>
    Task<bool> TryUseSessionAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Holds the session family until the transaction ends: renewal, reuse and sign-out of one family run
    /// one after another, so a revoke sees every successor (review 0002, M-1).
    /// </summary>
    Task LockFamilyAsync(Guid familyId, CancellationToken cancellationToken);

    Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken);

    Task SaveAsync(CancellationToken cancellationToken);
}

public enum SecurityEvent
{
    SignedIn,
    SignInFailed,
    SignInRefusedByLimit,
    RenewalReused,
    SignedOut,
}

/// <summary>Spec 0002, R8: never an e-mail, an address, a password or a token.</summary>
public interface ISecurityEvents
{
    void Record(SecurityEvent kind, Guid? userId, Guid? organizationId, string? address);
}
