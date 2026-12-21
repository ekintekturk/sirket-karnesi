using FluentValidation;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Identity;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Identity;

/// <summary>Spec 0002, R1: sign-in with e-mail and password. Its tenant comes from the lookup, never from the caller.</summary>
public sealed record SignInCommand(string Email, string Password, string Address)
    : IRequest<SignInOutcome>, ITenantlessRequest;

public enum SignInResult
{
    SignedIn,
    WrongCredentials,
    Refused,
    Unavailable,
}

public sealed record SignInOutcome(
    SignInResult Result, IssuedAccess? Access = null, IssuedCredential? Credential = null,
    DateTimeOffset? SessionExpiresAt = null, TimeSpan RetryAfter = default);

internal sealed class SignInValidator : AbstractValidator<SignInCommand>
{
    /// <summary>Longer input is not hashed: it could only cost time.</summary>
    public const int PasswordInputMaxLength = 1024;

    public SignInValidator()
    {
        RuleFor(c => c.Email).NotEmpty().EmailAddress().MaximumLength(User.EmailMaxLength)
            .WithMessage("A valid e-mail is required.");
        RuleFor(c => c.Password).NotEmpty().MaximumLength(PasswordInputMaxLength)
            .WithMessage("A password is required.");
    }
}

internal sealed class SignInHandler(
    ISignInLookup lookup,
    IPasswordHasher hasher,
    IAttemptLimiter limiter,
    ITokenIssuer tokens,
    ITenantScope scope,
    IIdentityStore store,
    ISecurityEvents events,
    TimeProvider time) : IRequestHandler<SignInCommand, SignInOutcome>
{
    public async Task<Result<SignInOutcome>> HandleAsync(SignInCommand request, CancellationToken cancellationToken)
    {
        var email = User.NormalizeEmail(request.Email);
        AttemptDecision decision;
        try
        {
            decision = await limiter.BeginAsync(email, request.Address, cancellationToken);
        }
        catch (AttemptLimiterUnavailableException)
        {
            return Outcome(SignInResult.Unavailable);
        }

        if (!decision.Allowed)
        {
            events.Record(SecurityEvent.SignInRefusedByLimit, null, null, request.Address);
            return Outcome(SignInResult.Refused, retryAfter: decision.RetryAfter);
        }

        var identity = await lookup.FindAsync(email, cancellationToken);
        if (!hasher.Verify(identity?.PasswordHash, request.Password) || identity is null)
        {
            try
            {
                await limiter.FailedAsync(email, request.Address, cancellationToken);
            }
            catch (AttemptLimiterUnavailableException)
            {
                return Outcome(SignInResult.Unavailable);
            }

            events.Record(SecurityEvent.SignInFailed, identity?.UserId, identity?.TenantId, request.Address);
            return Outcome(SignInResult.WrongCredentials);
        }

        var signedIn = await scope.ExecuteAsync(identity.TenantId, async ct =>
        {
            if (await store.FindRoleAsync(identity.UserId, ct) is not { } role)
            {
                return Result<SignInOutcome>.Failure(new Error("unknown_user", "The user does not exist."));
            }

            var now = time.GetUtcNow();
            var credential = tokens.NewCredential(identity.TenantId);
            var session = SignInSession.Start(identity.TenantId, identity.UserId, credential.Hash, now);
            await store.AddSessionAsync(session, ct);
            await store.SaveAsync(ct);
            return Result<SignInOutcome>.Success(new SignInOutcome(
                SignInResult.SignedIn,
                tokens.IssueAccess(identity.UserId, identity.TenantId, role, now),
                credential,
                session.ExpiresAt));
        }, cancellationToken);

        if (!signedIn.IsSuccess)
        {
            // The user vanished between lookup and scope: answer as for any wrong credentials.
            return Outcome(SignInResult.WrongCredentials);
        }

        try
        {
            await limiter.SucceededAsync(email, request.Address, cancellationToken);
        }
        catch (AttemptLimiterUnavailableException)
        {
            // The session exists; only the counters missed the success.
        }

        events.Record(SecurityEvent.SignedIn, identity.UserId, identity.TenantId, request.Address);
        return signedIn;
    }

    private static Result<SignInOutcome> Outcome(SignInResult result, TimeSpan retryAfter = default) =>
        Result<SignInOutcome>.Success(new SignInOutcome(result, RetryAfter: retryAfter));
}
