namespace SirketKarnesi.Application.Identity;

/// <summary>What sign-in may know about a user before the tenant is known (spec 0002, R7).</summary>
public sealed record SignInIdentity(Guid UserId, Guid TenantId, string? PasswordHash);

/// <summary>
/// The only exception to tenant isolation: one user by exact, normalized e-mail. Used by sign-in only
/// (an architecture test holds the list of its users).
/// </summary>
public interface ISignInLookup
{
    Task<SignInIdentity?> FindAsync(string normalizedEmail, CancellationToken cancellationToken);
}
