using Shouldly;
using SirketKarnesi.Domain.Tenancy;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

public sealed class UserTests
{
    [Theory]
    [InlineData("AYSE@Ornek.test", "ayse@ornek.test")]
    [InlineData("  info@ornek.test ", "info@ornek.test")]
    [InlineData("INFO@ORNEK.TEST", "info@ornek.test")]
    public void Email_is_normalized_the_same_way_in_every_culture(string email, string expected)
    {
        var before = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
        try
        {
            User.NormalizeEmail(email).ShouldBe(expected);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_user_needs_an_organization_and_a_known_role()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            new User(Guid.CreateVersion7(), Guid.Empty, "Ad", "a@ornek.test", Role.Owner));
        Should.Throw<ArgumentOutOfRangeException>(() =>
            new User(Guid.CreateVersion7(), Guid.CreateVersion7(), "Ad", "a@ornek.test", (Role)99));
    }
}
