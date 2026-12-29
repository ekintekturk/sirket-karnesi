using FluentValidation;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Tenancy;

/// <summary>Operator command: creates an organization with its users, or recognizes a repeat.</summary>
public sealed record CreateOrganizationCommand(
    Guid Id, string Name, string TimeZone, IReadOnlyList<NewUser> Users)
    : IRequest<CreateOrganizationResult>, IOperatorRequest
{
    Guid IOperatorRequest.TenantId => Id;
}

public sealed record NewUser(string Name, string Email, string Role);

public sealed record CreateOrganizationResult(bool Created);

public interface IOrganizationStore
{
    /// <summary>The organization of the current tenant with its users, or null.</summary>
    Task<(Organization Organization, IReadOnlyList<User> Users)?> FindCurrentAsync(
        CancellationToken cancellationToken);

    Task<AddOutcome> TryAddAsync(
        Organization organization, IReadOnlyList<User> users, CancellationToken cancellationToken);
}

public enum AddOutcome
{
    Added,

    /// <summary>An e-mail is already used, in this or any other organization.</summary>
    EmailInUse,

    /// <summary>The same organization was created by another run in the meantime.</summary>
    AlreadyExists,
}

internal sealed class CreateOrganizationValidator : AbstractValidator<CreateOrganizationCommand>
{
    public CreateOrganizationValidator()
    {
        RuleFor(c => c.Id).Must(id => id.Version == 7)
            .WithMessage("The organization id must be a version 7 UUID.");
        RuleFor(c => c.Name).NotEmpty().MaximumLength(Organization.NameMaxLength)
            .WithMessage("The organization needs a name of at most 200 characters.");
        RuleFor(c => c.Name).Must(HasNoControlCharacters)
            .WithMessage("The organization name must not contain control characters.");
        RuleFor(c => c.TimeZone).Must(zone => TimeZoneInfo.TryFindSystemTimeZoneById(zone ?? "", out _))
            .WithMessage("The time zone is unknown.");
        RuleFor(c => c.Users).NotEmpty().WithMessage("At least one user is required.");
        RuleFor(c => c.Users)
            .Must(users => users.Select(u => User.NormalizeEmail(u.Email ?? "")).Distinct().Count() == users.Count)
            .WithMessage("Two users have the same e-mail.")
            .When(c => c.Users is not null);
        RuleForEach(c => c.Users).ChildRules(user =>
        {
            user.RuleFor(u => u.Name).NotEmpty().MaximumLength(User.NameMaxLength)
                .WithMessage("Every user needs a name of at most 200 characters.");
            user.RuleFor(u => u.Email).NotEmpty().EmailAddress().MaximumLength(User.EmailMaxLength)
                .WithMessage("Every user needs a valid e-mail.");
            user.RuleFor(u => u).Must(u => HasNoControlCharacters(u.Name) && HasNoControlCharacters(u.Email))
                .WithMessage("A user's name and e-mail must not contain control characters.");
            user.RuleFor(u => u.Role).Must(role => Roles.TryParse(role, out _))
                .WithMessage(u => $"Unknown role '{u.Role}': use Owner, Sales, Finance or Viewer.");
        });
    }

    private static bool HasNoControlCharacters(string? text) => text?.Any(char.IsControl) != true;
}

internal static class Roles
{
    /// <summary>Accepts the names only: Enum.TryParse would also accept numbers.</summary>
    public static bool TryParse(string? value, out Role role)
    {
        role = default;
        foreach (var candidate in Enum.GetValues<Role>())
        {
            if (string.Equals(candidate.ToString(), value, StringComparison.Ordinal))
            {
                role = candidate;
                return true;
            }
        }

        return false;
    }
}

internal sealed class CreateOrganizationHandler(IOrganizationStore store, TimeProvider time)
    : IRequestHandler<CreateOrganizationCommand, CreateOrganizationResult>
{
    public async Task<Result<CreateOrganizationResult>> HandleAsync(
        CreateOrganizationCommand request, CancellationToken cancellationToken)
    {
        var organization = new Organization(request.Id, request.Name, request.TimeZone, time.GetUtcNow());
        var users = request.Users.Select(ToUser).ToList();

        if (await store.FindCurrentAsync(cancellationToken) is { } existing)
        {
            return Compare(existing);
        }

        return await store.TryAddAsync(organization, users, cancellationToken) switch
        {
            AddOutcome.Added => Result<CreateOrganizationResult>.Success(new CreateOrganizationResult(true)),
            AddOutcome.EmailInUse => Fail("email_in_use", "One of the e-mail addresses is already in use."),
            _ => await store.FindCurrentAsync(cancellationToken) is { } winner
                ? Compare(winner)
                : Fail("organization_busy", "This organization is being changed by another run; try again."),
        };

        Result<CreateOrganizationResult> Compare((Organization Organization, IReadOnlyList<User> Users) found) =>
            IsSame(found.Organization, found.Users, organization, users)
                ? Result<CreateOrganizationResult>.Success(new CreateOrganizationResult(false))
                : Fail("organization_differs", "This organization already exists with different data.");

        User ToUser(NewUser user)
        {
            _ = Roles.TryParse(user.Role, out var role);
            return new User(Guid.CreateVersion7(), request.Id, user.Name, user.Email, role);
        }
    }

    private static Result<CreateOrganizationResult> Fail(string code, string message) =>
        Result<CreateOrganizationResult>.Failure(new Error(code, message));

    private static bool IsSame(
        Organization a, IReadOnlyList<User> usersOfA, Organization b, IReadOnlyList<User> usersOfB) =>
        a.Name == b.Name
        && a.TimeZone == b.TimeZone
        && usersOfA.Select(Key).ToHashSet().SetEquals(usersOfB.Select(Key));

    private static (string Email, string Name, Role Role) Key(User user) =>
        (user.NormalizedEmail, user.Name, user.Role);
}
