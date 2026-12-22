using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Identity;

/// <summary>Spec 0002, R3: renews the session; a second use of one credential ends its whole family.</summary>
public sealed record RenewSessionCommand(string Credential, string Address) : IRequest<RenewOutcome>, ITenantlessRequest;

public sealed record RenewOutcome(
    bool Renewed, IssuedAccess? Access = null, IssuedCredential? Credential = null, DateTimeOffset? SessionExpiresAt = null);

/// <summary>Spec 0002, R1: signing out revokes this device's session family on the server.</summary>
public sealed record SignOutCommand(string Credential, string Address) : IRequest<bool>, ITenantlessRequest;

/// <summary>Spec 0002, AC-1: who is signed in, and in which organization; from the token only.</summary>
[AllowedRoles(Role.Owner, Role.Sales, Role.Finance, Role.Viewer)]
public sealed record GetCurrentSessionQuery : IRequest<CurrentSession>;

internal sealed class RenewSessionHandler(
    ITokenIssuer tokens, ITenantScope scope, IIdentityStore store, ISecurityEvents events, TimeProvider time)
    : IRequestHandler<RenewSessionCommand, RenewOutcome>
{
    private static readonly RenewOutcome Refused = new(false);

    public async Task<Result<RenewOutcome>> HandleAsync(RenewSessionCommand request, CancellationToken cancellationToken)
    {
        if (tokens.Verify(request.Credential) is not { } verified)
        {
            return Result<RenewOutcome>.Success(Refused);
        }

        // Every path commits: a detected reuse must revoke the family even though the renewal fails.
        return await scope.ExecuteAsync(verified.TenantId, async ct =>
        {
            var now = time.GetUtcNow();
            if (await store.FindSessionAsync(verified.Hash, ct) is not { FamilyId: var familyId })
            {
                return Result<RenewOutcome>.Success(Refused);
            }

            // Read again under the family's lock: a sign-out or another renewal may have just finished.
            await store.LockFamilyAsync(familyId, ct);
            var session = (await store.FindSessionAsync(verified.Hash, ct))!;
            if (session.UsedAt is not null)
            {
                await ReuseAsync(session.FamilyId, session.UserId, verified.TenantId, request.Address, now, ct);
                return Result<RenewOutcome>.Success(Refused);
            }

            if (!session.IsUsable(now) || await store.FindRoleAsync(session.UserId, ct) is not { } role)
            {
                return Result<RenewOutcome>.Success(Refused);
            }

            var credential = tokens.NewCredential(verified.TenantId);
            var next = session.Renew(credential.Hash, now);
            if (!await store.TryUseSessionAsync(session.Id, now, ct))
            {
                return Result<RenewOutcome>.Success(Refused);
            }

            await store.AddSessionAsync(next, ct);
            await store.SaveAsync(ct);
            return Result<RenewOutcome>.Success(new RenewOutcome(
                true, tokens.IssueAccess(session.UserId, verified.TenantId, role, now), credential, next.ExpiresAt));
        }, cancellationToken);
    }

    private async Task ReuseAsync(
        Guid familyId, Guid userId, Guid tenantId, string address, DateTimeOffset now, CancellationToken ct)
    {
        await store.RevokeFamilyAsync(familyId, now, ct);
        events.Record(SecurityEvent.RenewalReused, userId, tenantId, address);
    }
}

internal sealed class SignOutHandler(
    ITokenIssuer tokens, ITenantScope scope, IIdentityStore store, ISecurityEvents events, TimeProvider time)
    : IRequestHandler<SignOutCommand, bool>
{
    public async Task<Result<bool>> HandleAsync(SignOutCommand request, CancellationToken cancellationToken)
    {
        if (tokens.Verify(request.Credential) is not { } verified)
        {
            return Result<bool>.Success(false);
        }

        return await scope.ExecuteAsync(verified.TenantId, async ct =>
        {
            if (await store.FindSessionAsync(verified.Hash, ct) is not { } session)
            {
                return Result<bool>.Success(false);
            }

            await store.LockFamilyAsync(session.FamilyId, ct);
            await store.RevokeFamilyAsync(session.FamilyId, time.GetUtcNow(), ct);
            events.Record(SecurityEvent.SignedOut, session.UserId, verified.TenantId, request.Address);
            return Result<bool>.Success(true);
        }, cancellationToken);
    }
}

internal sealed class GetCurrentSessionHandler(IIdentityStore store, ICallerIdentity caller)
    : IRequestHandler<GetCurrentSessionQuery, CurrentSession>
{
    public async Task<Result<CurrentSession>> HandleAsync(GetCurrentSessionQuery request, CancellationToken cancellationToken) =>
        caller.UserId is { } userId && await store.GetCurrentAsync(userId, cancellationToken) is { } current
            ? Result<CurrentSession>.Success(current)
            : Result<CurrentSession>.Failure(new Error("not_found", "The session's user does not exist."));
}
