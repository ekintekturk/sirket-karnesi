namespace SirketKarnesi.Domain.Tenancy;

/// <summary>A customer company of the product: the isolation boundary. Its id is the tenant id.</summary>
public sealed class Organization
{
    public const string DefaultTimeZone = "Europe/Istanbul";
    public const int NameMaxLength = 200;
    public const int TimeZoneMaxLength = 100;

    /// <param name="eventLogSince">When its EventLog starts: the organization's creation (spec 0012, R5, G3).</param>
    public Organization(Guid id, string name, string timeZone, DateTimeOffset eventLogSince)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZone);
        Id = id;
        Name = name.Trim();
        TimeZone = timeZone;
        EventLogSince = eventLogSince;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public string TimeZone { get; private set; }

    /// <summary>
    /// Spec 0012, R5: actions before it have no entries. Organizations older than the EventLog got the
    /// migration's time; a new one its creation time.
    /// </summary>
    public DateTimeOffset EventLogSince { get; private set; }
}
