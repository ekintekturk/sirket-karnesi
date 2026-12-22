using FluentValidation;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Identity;

/// <summary>Operator command (spec 0002, R6): sets a user's first password, never replaces one.</summary>
public sealed record SetInitialPasswordCommand(Guid OrganizationId, string Email, string Password)
    : IRequest<SetInitialPasswordResult>, IOperatorRequest
{
    Guid IOperatorRequest.TenantId => OrganizationId;
}

/// <summary>False: the user already had a password, and it was left unchanged.</summary>
public sealed record SetInitialPasswordResult(bool Set);

internal sealed class SetInitialPasswordValidator : AbstractValidator<SetInitialPasswordCommand>
{
    public const int MinLength = 12;
    public const int MaxLength = 128;

    public SetInitialPasswordValidator()
    {
        RuleFor(c => c.Email).NotEmpty().EmailAddress().WithMessage("A valid e-mail is required.");
        RuleFor(c => c.Password).Must(p => p is { Length: >= MinLength and <= MaxLength })
            .WithMessage($"The password must be {MinLength} to {MaxLength} characters long.");

        // Input validation, not a character-kind rule: no form field can carry these, and the
        // password is never changed afterwards (spec 0002, R6; VERIFY round 1, L-2).
        RuleFor(c => c.Password).Must(p => p is null || !p.Any(char.IsControl))
            .WithMessage("The password contains a control character, such as a line end (CR) from a Windows .env file or a tab; remove it and run the command again.");
    }
}

internal sealed class SetInitialPasswordHandler(IIdentityStore store, IPasswordHasher hasher)
    : IRequestHandler<SetInitialPasswordCommand, SetInitialPasswordResult>
{
    public async Task<Result<SetInitialPasswordResult>> HandleAsync(
        SetInitialPasswordCommand request, CancellationToken cancellationToken)
    {
        if (await store.FindUserByEmailAsync(User.NormalizeEmail(request.Email), cancellationToken) is not { } user)
        {
            return Result<SetInitialPasswordResult>.Failure(
                new Error("no_such_user", "This organization has no user with that e-mail."));
        }

        if (user.PasswordHash is not null)
        {
            return Result<SetInitialPasswordResult>.Success(new SetInitialPasswordResult(false));
        }

        user.SetInitialPassword(hasher.Hash(request.Password));
        await store.SaveAsync(cancellationToken);
        return Result<SetInitialPasswordResult>.Success(new SetInitialPasswordResult(true));
    }
}
