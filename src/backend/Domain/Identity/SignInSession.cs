namespace SirketKarnesi.Domain.Identity;

/// <summary>
/// One renewal credential of a signed-in device. Every renewal replaces it with the next one of the
/// same family; the family ends 14 days after sign-in, whatever happens in between (spec 0002, R3).
/// Only the credential's hash is kept.
/// </summary>
public sealed class SignInSession
{
    public static readonly TimeSpan FamilyLifetime = TimeSpan.FromDays(14);

    private SignInSession(
        Guid id, Guid tenantId, Guid userId, Guid familyId, byte[] credentialHash, DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(tenantId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(userId, Guid.Empty);
        ArgumentNullException.ThrowIfNull(credentialHash);
        ArgumentOutOfRangeException.ThrowIfNotEqual(credentialHash.Length, 32);
        Id = id;
        TenantId = tenantId;
        UserId = userId;
        FamilyId = familyId;
        CredentialHash = credentialHash;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public Guid FamilyId { get; private set; }

    /// <summary>SHA-256 of the credential; the credential itself is never stored.</summary>
    public byte[] CredentialHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public static SignInSession Start(Guid tenantId, Guid userId, byte[] credentialHash, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), tenantId, userId, Guid.CreateVersion7(), credentialHash, now, now + FamilyLifetime);

    public bool IsUsable(DateTimeOffset now) => UsedAt is null && RevokedAt is null && now < ExpiresAt;

    /// <summary>Uses this credential up and returns its successor in the same family.</summary>
    public SignInSession Renew(byte[] nextCredentialHash, DateTimeOffset now)
    {
        if (!IsUsable(now))
        {
            throw new InvalidOperationException("The session cannot be renewed.");
        }

        UsedAt = now;
        return new SignInSession(
            Guid.CreateVersion7(), TenantId, UserId, FamilyId, nextCredentialHash, now, ExpiresAt);
    }

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
