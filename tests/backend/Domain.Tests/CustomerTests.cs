using Shouldly;
using SirketKarnesi.Domain.QuotePipeline;
using Xunit;

namespace SirketKarnesi.Domain.Tests;

public sealed class CustomerTests
{
    [Theory]
    [InlineData("Vega Lojistik", "vega lojistik")]
    [InlineData("  VEGA   lojistik ", "vega lojistik")]
    [InlineData("İSTANBUL Isı", "istanbul ısı")]
    [InlineData("ılık ISI", "ılık ısı")]
    [InlineData("Ayşe\tÇiçek", "ayşe çiçek")]
    public void The_name_is_normalized_with_turkish_rules_in_every_culture(string name, string expected)
    {
        var before = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            Customer.NormalizeName(name).ShouldBe(expected);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Fact]
    public void The_name_is_kept_as_typed_and_the_normalized_copy_beside_it()
    {
        var customer = new Customer(Guid.CreateVersion7(), Guid.CreateVersion7(), "  Vega  Lojistik A.Ş. ", null, []);

        customer.Name.ShouldBe("Vega  Lojistik A.Ş.");
        customer.NormalizedName.ShouldBe("vega lojistik a.ş.");
    }

    [Fact]
    public void Contact_and_tags_are_trimmed_and_empty_tags_dropped()
    {
        var customer = new Customer(Guid.CreateVersion7(), Guid.CreateVersion7(), "Vega", "  Kerem Aydın ", [" lojistik ", "", "İstanbul", "lojistik"]);

        customer.Contact.ShouldBe("Kerem Aydın");
        customer.Tags.ShouldBe(["lojistik", "İstanbul"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_customer_needs_a_name(string name) =>
        Customer.Check(name, null, []).ShouldContainKey("name");

    [Fact]
    public void Each_field_has_its_limit()
    {
        Customer.Check(new string('a', 201), null, []).ShouldContainKey("name");
        Customer.Check(new string('a', 200), new string('b', 201), []).ShouldContainKey("contact");
        Customer.Check("Vega", null, Enumerable.Range(0, 11).Select(i => $"t{i}").ToList()).ShouldContainKey("tags");
        Customer.Check("Vega", null, [new string('t', 41)]).ShouldContainKey("tags");
        Customer.Check(new string('a', 200), new string('b', 200), Enumerable.Range(0, 10).Select(i => new string('t', 40)[..(39 - i)]).ToList())
            .ShouldBeEmpty();
    }

    [Fact]
    public void An_invalid_card_is_never_built() =>
        Should.Throw<ArgumentException>(() => new Customer(Guid.CreateVersion7(), Guid.CreateVersion7(), " ", null, []));

    [Fact]
    public void An_edit_changes_the_card_and_its_normalized_name()
    {
        var customer = new Customer(Guid.CreateVersion7(), Guid.CreateVersion7(), "Vega", null, []);

        customer.Edit("Vega Lojistik", "0212 555 01 41", ["lojistik"]);

        customer.Name.ShouldBe("Vega Lojistik");
        customer.NormalizedName.ShouldBe("vega lojistik");
        customer.Contact.ShouldBe("0212 555 01 41");
        customer.Tags.ShouldBe(["lojistik"]);
    }
}
