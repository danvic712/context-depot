using System.Globalization;
using System.Text.Json.Serialization;

namespace ContextDepot.Domain.Telemetry;

/// <summary>An OTLP KeyValue with a ProtoJSON AnyValue, restricted here to the types currently emitted.</summary>
/// <param name="Key">The unique attribute name in its container.</param>
/// <param name="Value">The ProtoJSON representation of the typed AnyValue.</param>
public sealed record OtlpAttribute([property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("value")] object Value)
{
    /// <summary>Creates a string-valued attribute.</summary>
    public static OtlpAttribute Text(string key, string value) => new(key, new { stringValue = value });

    /// <summary>Creates an OTLP int64 attribute using a decimal string as required by ProtoJSON.</summary>
    public static OtlpAttribute Integer(string key, long value) => new(key, new { intValue = value.ToString(CultureInfo.InvariantCulture) });

    /// <summary>Creates an array-valued attribute preserving the order of the supplied strings.</summary>
    public static OtlpAttribute TextArray(string key, IEnumerable<string> values) =>
        new(key, new { arrayValue = new { values = values.Select(value => new { stringValue = value }) } });
}
