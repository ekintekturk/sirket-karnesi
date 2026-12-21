using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace SirketKarnesi.Infrastructure.Identity;

/// <summary>
/// The two secrets of sign-in, read when first needed: a host without them still starts, and sign-in
/// then answers with the service error. Every key used for digests is derived from one secret, one
/// purpose each.
/// </summary>
public sealed class AuthSettings(IConfiguration configuration)
{
    public const string Issuer = "sirket-karnesi";
    public const string Audience = "sirket-karnesi-app";
    public const string TokenKeySetting = "Auth:TokenKey";
    public const string DigestKeySetting = "Auth:DigestKey";

    private readonly Lazy<byte[]> _tokenKey = new(() => Read(configuration, TokenKeySetting));
    private readonly Lazy<byte[]> _digestKey = new(() => Read(configuration, DigestKeySetting));

    /// <summary>Unchangeable for a running host: a random key when the setting is missing, so no token validates.</summary>
    private readonly Lazy<SymmetricSecurityKey> _validationKey = new(() =>
        new SymmetricSecurityKey(TryRead(configuration, TokenKeySetting) ?? RandomNumberGenerator.GetBytes(32)));

    internal SymmetricSecurityKey SigningKey => new(_tokenKey.Value);

    /// <summary>Lifetime is judged by the application's clock, the one that issued the token.</summary>
    public TokenValidationParameters ValidationParameters(TimeProvider time) => new()
    {
        LifetimeValidator = (notBefore, expires, _, _) =>
            time.GetUtcNow().UtcDateTime is var now && expires is { } end && now < end && (notBefore is not { } start || start <= now),
        ValidIssuer = Issuer,
        ValidAudience = Audience,
        IssuerSigningKey = _validationKey.Value,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = TimeSpan.Zero,
        RequireExpirationTime = true,
        RequireSignedTokens = true,
        NameClaimType = "sub",
        RoleClaimType = "role",
    };

    internal byte[] DerivedKey(string purpose) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, _digestKey.Value, 32, info: Encoding.UTF8.GetBytes(purpose));

    private static byte[] Read(IConfiguration configuration, string setting) =>
        TryRead(configuration, setting) ?? throw new SettingException(
            $"Missing or invalid setting '{setting}': a base64 value of at least 32 bytes, from user-secrets or an environment variable.");

    private static byte[]? TryRead(IConfiguration configuration, string setting)
    {
        var value = configuration[setting];
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var buffer = new byte[value.Length];
        return Convert.TryFromBase64String(value.Trim(), buffer, out var length) && length >= 32 ? buffer[..length] : null;
    }
}
