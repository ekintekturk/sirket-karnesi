namespace SirketKarnesi.Domain.Tenancy;

/// <summary>A customer company of the product: the isolation boundary. Its id is the tenant id.</summary>
public sealed class Organization
{
    public const string DefaultTimeZone = "Europe/Istanbul";
    public const int NameMaxLength = 200;
    public const int TimeZoneMaxLength = 100;

    public Organization(Guid id, string name, string timeZone)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZone);
        Id = id;
        Name = name.Trim();
        TimeZone = timeZone;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public string TimeZone { get; private set; }
}
