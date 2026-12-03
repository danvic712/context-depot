using System.Text.Json;

namespace ContextDepot.Domain.ActivityRecords;

/// <summary>Stable wire values and conversions for the activity stores and HTTP endpoints.</summary>
public static class ActivityCodes
{
    /// <summary>The HTTP header carrying an optional client-declared agent source tag.</summary>
    public const string Header = "X-ContextDepot-Agent";

    /// <summary>The filter and reserved value representing an unattributed agent source (`NULL`).</summary>
    public const string UnknownSource = "unknown";

    /// <summary>The aggregate version bucket and default version filter representing all versions.</summary>
    public const string AllVersions = "all";

    /// <summary>The version bucket and filter value for deliveries without a known content hash.</summary>
    public const string UnknownVersion = "unknown";

    /// <summary>The version kind indicating a known SHA-256 content hash.</summary>
    public const string KnownVersion = "known";

    /// <summary>The coverage status indicating continuous, verified collection across the effective window.</summary>
    public const string CoverageComplete = "complete";

    /// <summary>The coverage status indicating collection was disabled across the effective window with no observed records.</summary>
    public const string CoverageDisabled = "disabled";

    /// <summary>The coverage status indicating collection continuity cannot be verified across the effective window.</summary>
    public const string CoverageUnknown = "unknown";

    /// <summary>The coverage reason indicating the window includes time before collection was first enabled.</summary>
    public const string BeforeCollection = "beforeCollection";

    /// <summary>The coverage reason indicating collection was disabled during part or all of the window.</summary>
    public const string CollectionDisabled = "collectionDisabled";

    /// <summary>The coverage reason indicating continuous collection cannot be proved for an enabled interval.</summary>
    public const string UnknownCoverageReason = "coverageUnknown";

    /// <summary>The adoption status indicating downstream adoption is not observed by the server.</summary>
    public const string AdoptionNotObserved = "notObserved";

    /// <summary>The required character length of a lowercase SHA-256 hexadecimal version hash.</summary>
    public const int HashLength = 64;

    /// <summary>Converts a typed activity value to its camel-case database and JSON code.</summary>
    /// <typeparam name="T">The activity enum type.</typeparam>
    /// <param name="value">The enum value to format.</param>
    /// <returns>The camel-case wire code.</returns>
    public static string ToCode<T>(this T value) where T : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    /// <summary>Accepts only the exact declared wire names, not enum ordinals or alternate spellings.</summary>
    /// <typeparam name="T">The activity enum type.</typeparam>
    /// <param name="code">The wire code to parse.</param>
    /// <returns>The matching enum value, or <see langword="null"/> when unrecognized.</returns>
    public static T? Parse<T>(string? code) where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
        {
            if (value.ToCode() == code)
                return value;
        }
        return null;
    }

    /// <summary>Identifies the presentations that can carry a Markdown version hash.</summary>
    /// <param name="presentation">The knowledge presentation kind.</param>
    /// <returns><see langword="true"/> for Markdown excerpt or full-document presentations.</returns>
    public static bool IsDocument(this KnowledgePresentation presentation) =>
        presentation is KnowledgePresentation.Excerpt or KnowledgePresentation.FullDocument;

    /// <summary>Determines whether the supplied value is a SHA-256 hash representation.</summary>
    /// <param name="value">The candidate hash string.</param>
    /// <returns><see langword="true"/> when the value is 64 ASCII hexadecimal characters.</returns>
    public static bool IsVersionHash(string? value) => value is { Length: HashLength } && value.All(char.IsAsciiHexDigit);
}
