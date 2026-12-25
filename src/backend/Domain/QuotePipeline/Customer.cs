using System.Text;

namespace SirketKarnesi.Domain.QuotePipeline;

/// <summary>A light customer card (docs/domain.md): name, one contact line, tags. Never deleted.</summary>
public sealed class Customer
{
    public const int NameMaxLength = 200;
    public const int ContactMaxLength = 200;
    public const int MaxTags = 10;
    public const int TagMaxLength = 40;

    /// <summary>For the database mapping only.</summary>
    private Customer()
    {
        Name = string.Empty;
        NormalizedName = string.Empty;
        Tags = [];
    }

    public Customer(Guid id, Guid tenantId, string name, string? contact, IReadOnlyList<string> tags)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(tenantId, Guid.Empty);
        Id = id;
        TenantId = tenantId;
        Name = string.Empty;
        NormalizedName = string.Empty;
        Tags = [];
        Edit(name, contact, tags);
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary>As typed (trimmed at the ends only), and shown so.</summary>
    public string Name { get; private set; }

    /// <summary>The form that is unique per organization and that the search reads (spec 0005, R3).</summary>
    public string NormalizedName { get; private set; }

    public string? Contact { get; private set; }

    public List<string> Tags { get; private set; }

    public void Edit(string name, string? contact, IReadOnlyList<string> tags)
    {
        var errors = Check(name, contact, tags);
        if (errors.Count > 0)
        {
            throw new ArgumentException($"Invalid customer card: {string.Join(", ", errors.Keys)}.");
        }

        Name = name.Trim();
        NormalizedName = NormalizeName(name);
        Contact = string.IsNullOrWhiteSpace(contact) ? null : contact.Trim();
        Tags = CleanTags(tags);
    }

    /// <summary>Field → reason; empty when the card is valid.</summary>
    public static Dictionary<string, string> Check(string? name, string? contact, IReadOnlyList<string>? tags)
    {
        var errors = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(name))
        {
            errors["name"] = "required";
        }
        else if (name.Trim().Length > NameMaxLength)
        {
            errors["name"] = "too long";
        }

        if (contact is not null && contact.Trim().Length > ContactMaxLength)
        {
            errors["contact"] = "too long";
        }

        var clean = CleanTags(tags ?? []);
        if (clean.Count > MaxTags || clean.Any(t => t.Length > TagMaxLength))
        {
            errors["tags"] = "too many or too long";
        }

        return errors;
    }

    /// <summary>
    /// Trim, one space for any run of white space, lower case with Turkish rules (İ→i, I→ı) whatever
    /// the culture or the server's globalization data.
    /// </summary>
    public static string NormalizeName(string name)
    {
        var builder = new StringBuilder(name.Length);
        var space = false;
        foreach (var c in name.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                space = true;
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(c switch
            {
                'I' => 'ı',
                'İ' => 'i',
                _ => char.ToLowerInvariant(c),
            });
        }

        return builder.ToString();
    }

    /// <summary>A JSON body may carry null inside the list whatever the annotation says: it is no tag.</summary>
    private static List<string> CleanTags(IReadOnlyList<string?> tags) =>
        tags.OfType<string>().Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).ToList();
}
