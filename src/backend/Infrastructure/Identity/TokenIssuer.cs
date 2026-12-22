using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SirketKarnesi.Application.Identity;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Infrastructure.Identity;

/// <summary>
/// Access: a JWT valid for 15 minutes (docs/security.md). Renewal credential: the tenant id and 32 random
/// bytes, signed, so the tenant it names can be trusted before any lookup (ADR 0002).
/// </summary>
internal sealed class TokenIssuer(AuthSettings settings) : ITokenIssuer
{
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(15);
    private const string CredentialPurpose = "renewal-credential";

    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public IssuedAccess IssueAccess(Guid userId, Guid tenantId, Role role, DateTimeOffset now)
    {
        var expires = now + AccessLifetime;
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = AuthSettings.Issuer,
            Audience = AuthSettings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            Subject = new ClaimsIdentity([
                new Claim("sub", userId.ToString()),
                new Claim("tid", tenantId.ToString()),
                new Claim("role", role.ToString()),
            ]),
            SigningCredentials = new SigningCredentials(settings.SigningKey, SecurityAlgorithms.HmacSha256),
        });
        return new IssuedAccess(token, expires);
    }

    public IssuedCredential NewCredential(Guid tenantId)
    {
        var payload = new byte[48];
        tenantId.TryWriteBytes(payload);
        RandomNumberGenerator.Fill(payload.AsSpan(16));
        var value = $"{Base64UrlEncoder.Encode(payload)}.{Base64UrlEncoder.Encode(Mac(payload))}";
        return new IssuedCredential(value, Hash(value));
    }

    public VerifiedCredential? Verify(string credential)
    {
        if (string.IsNullOrEmpty(credential) || credential.Length > 200 || credential.Split('.') is not [var body, var mac])
        {
            return null;
        }

        try
        {
            var payload = Base64UrlEncoder.DecodeBytes(body);
            return payload.Length == 48 && CryptographicOperations.FixedTimeEquals(Mac(payload), Base64UrlEncoder.DecodeBytes(mac))
                ? new VerifiedCredential(new Guid(payload.AsSpan(0, 16)), Hash(credential))
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private byte[] Mac(byte[] payload) => HMACSHA256.HashData(settings.DerivedKey(CredentialPurpose), payload);

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
