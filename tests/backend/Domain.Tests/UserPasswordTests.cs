using Shouldly;
using SirketKarnesi.Domain.Tenancy;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

/// <summary>Spec 0002, R6: the initial password is set once and never replaced here.</summary>
public sealed class UserPasswordTests
{
    private static User NewUser() => new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Ad", "a@ornek.test", Role.Owner);

    [Fact]
    public void A_new_user_has_no_password_until_one_is_set()
    {
        var user = NewUser();
        user.PasswordHash.ShouldBeNull();
        user.SetInitialPassword("hash");
        user.PasswordHash.ShouldBe("hash");
    }

    [Fact]
    public void An_existing_password_is_never_replaced()
    {
        var user = NewUser();
        user.SetInitialPassword("first");
        Should.Throw<InvalidOperationException>(() => user.SetInitialPassword("second"));
        user.PasswordHash.ShouldBe("first");
    }
}
