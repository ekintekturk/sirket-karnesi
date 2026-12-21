using Shouldly;
using SirketKarnesi.Domain.Identity;
using SirketKarnesi.Domain.Tenancy;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

/// <summary>Spec 0002, R3: a renewal credential works once; a family lives at most 14 days from sign-in.</summary>
public sealed class SignInSessionTests
{
    private static readonly DateTimeOffset SignedIn = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static SignInSession Start() =>
        SignInSession.Start(Guid.CreateVersion7(), Guid.CreateVersion7(), new byte[32], SignedIn);

    [Fact]
    public void A_family_ends_fourteen_days_after_sign_in_and_renewal_does_not_extend_it()
    {
        var first = Start();
        first.ExpiresAt.ShouldBe(SignedIn.AddDays(14));
        var next = first.Renew(new byte[32], SignedIn.AddDays(13));
        next.ExpiresAt.ShouldBe(first.ExpiresAt);
        next.FamilyId.ShouldBe(first.FamilyId);
        next.IsUsable(SignedIn.AddDays(14)).ShouldBeFalse();
        next.IsUsable(SignedIn.AddDays(14).AddTicks(-1)).ShouldBeTrue();
    }

    [Fact]
    public void A_credential_works_once()
    {
        var first = Start();
        first.Renew(new byte[32], SignedIn.AddMinutes(10));
        first.IsUsable(SignedIn.AddMinutes(11)).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => first.Renew(new byte[32], SignedIn.AddMinutes(12)));
    }

    [Fact]
    public void A_revoked_session_is_not_usable()
    {
        var first = Start();
        first.Revoke(SignedIn.AddMinutes(1));
        first.IsUsable(SignedIn.AddMinutes(2)).ShouldBeFalse();
    }
}
