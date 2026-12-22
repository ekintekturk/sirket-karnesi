namespace SirketKarnesi.Domain.Tenancy;

/// <summary>A person in exactly one organization, with exactly one role.</summary>
public sealed class User
{
    public const int NameMaxLength = 200;
    public const int EmailMaxLength = 254;

    public User(Guid id, Guid tenantId, string name, string email, Role role)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(tenantId, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role));
        }

        Id = id;
        TenantId = tenantId;
        Name = name.Trim();
        Email = email.Trim();
        NormalizedEmail = NormalizeEmail(email);
        Role = role;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string Name { get; private set; }

    public string Email { get; private set; }

    /// <summary>The form that must be unique across all organizations (BR-24).</summary>
    public string NormalizedEmail { get; private set; }

    public Role Role { get; private set; }

    /// <summary>Null until the operator sets the initial password (spec 0002).</summary>
    public string? PasswordHash { get; private set; }

    /// <summary>Sets the first password. Replacing one is a different feature (reset), not this.</summary>
    public void SetInitialPassword(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        if (PasswordHash is not null)
        {
            throw new InvalidOperationException("The user already has a password.");
        }

        PasswordHash = passwordHash;
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
