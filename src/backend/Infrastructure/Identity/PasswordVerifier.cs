using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using SirketKarnesi.Domain.Tenancy;
using IPasswordHasher = SirketKarnesi.Application.Identity.IPasswordHasher;

namespace SirketKarnesi.Infrastructure.Identity;

/// <summary>
/// ASP.NET Core Identity's hasher (PBKDF2-HMAC-SHA512, docs/security.md). Without a hash it checks a
/// fake one made the same way, so an unknown e-mail costs what a wrong password costs (spec 0002, R5).
/// </summary>
internal sealed class PasswordVerifier : IPasswordHasher
{
    private readonly PasswordHasher<User> _hasher = new();
    private readonly string _fakeHash;

    public PasswordVerifier() =>
        _fakeHash = _hasher.HashPassword(null!, Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)));

    public string Hash(string password) => _hasher.HashPassword(null!, password);

    public bool Verify(string? passwordHash, string password)
    {
        var result = _hasher.VerifyHashedPassword(null!, passwordHash ?? _fakeHash, password);
        return passwordHash is not null && result != PasswordVerificationResult.Failed;
    }
}
