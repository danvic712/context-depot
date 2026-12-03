using ContextDepot.Domain.ActivityRecords;
namespace ContextDepot.Application.ActivityRecords;

/// <summary>Validates untrusted Agent labels without treating them as caller identity.</summary>
public static class ActivityAgentSource
{
    /// <summary>Returns a canonical label, or null if the supplied value cannot be retained.</summary>
    /// <param name="value">A single optional header or filter value.</param>
    /// <returns>The ASCII lowercase label or null, including for the reserved value unknown.</returns>
    public static string? Normalize(string? value)
    {
        if (value is null)
            return null;

        var label = value.AsSpan().Trim(" \t");
        if (label.Length is < 1 or > 64 || !char.IsAsciiLetterOrDigit(label[0]))
            return null;

        foreach (var character in label[1..])
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('.' or '_' or '-'))
                return null;
        }

        return label.Equals(ActivityCodes.UnknownSource, StringComparison.OrdinalIgnoreCase) ? null : label.ToString().ToLowerInvariant();
    }
}
