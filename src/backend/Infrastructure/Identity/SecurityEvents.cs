using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using SirketKarnesi.Application.Identity;

namespace SirketKarnesi.Infrastructure.Identity;

/// <summary>
/// Spec 0002, R8: security events in the application log. The address only as a keyed digest, which
/// lets events from one address be grouped without showing it; no e-mail, password or token.
/// </summary>
internal sealed partial class SecurityEvents(ILogger<SecurityEvents> logger, AuthSettings settings) : ISecurityEvents
{
    private const string AddressPurpose = "event-address";

    public void Record(SecurityEvent kind, Guid? userId, Guid? organizationId, string? address)
    {
        string digest;
        try
        {
            digest = address is null
                ? "-"
                : Convert.ToHexStringLower(
                    HMACSHA256.HashData(settings.DerivedKey(AddressPurpose), Encoding.UTF8.GetBytes(address)).AsSpan(0, 16));
        }
        catch (SettingException)
        {
            digest = "unavailable";
        }

        Log(logger, kind, userId?.ToString() ?? "-", organizationId?.ToString() ?? "-", digest);
    }

    [LoggerMessage(EventId = 4000, Level = LogLevel.Information,
        Message = "Security event {SecurityEvent}: user {UserId}, organization {OrganizationId}, address digest {AddressDigest}")]
    private static partial void Log(
        ILogger logger, SecurityEvent securityEvent, string userId, string organizationId, string addressDigest);
}
