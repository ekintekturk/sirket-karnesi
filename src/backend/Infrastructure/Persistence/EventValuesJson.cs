using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SirketKarnesi.Domain.History;

namespace SirketKarnesi.Infrastructure.Persistence;

/// <summary>
/// Spec 0012: an entry's values as one JSON object. Numbers are written as strings, so money keeps its exact
/// decimal digits (never floating point); enums by name; empty fields are left out.
/// </summary>
internal static class EventValuesJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.WriteAsString | JsonNumberHandling.AllowReadingFromString,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static readonly ValueConverter<EventValues, string> Converter = new(
        values => JsonSerializer.Serialize(values, Options),
        json => JsonSerializer.Deserialize<EventValues>(json, Options) ?? new EventValues());

    /// <summary>The record compares by value; an entry is never changed after it is made.</summary>
    public static readonly ValueComparer<EventValues> Comparer = new(
        (a, b) => Equals(a, b),
        values => values.GetHashCode(),
        values => values);
}
