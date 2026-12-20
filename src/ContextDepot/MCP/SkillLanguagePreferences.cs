using System.Text.RegularExpressions;

namespace ContextDepot.MCP;

/// <summary>Normalizes the language ranges of a single MCP discovery request.</summary>
internal sealed partial class SkillLanguagePreferences
{
    private readonly List<string> candidates = [];
    private readonly HashSet<string> excluded = new(StringComparer.Ordinal);

    internal IEnumerable<string> Candidates => candidates;
    internal IEnumerable<string> Excluded => excluded;
    internal string CursorKey => string.Join(",", candidates) + "|" + string.Join(",", excluded.Order(StringComparer.Ordinal));

    // A singleton extension (including private use "x") must be followed by a value.
    [GeneratedRegex(@"\A[a-z]{2,8}(?:-[a-z]{4})?(?:-[a-z]{2}|-[0-9]{3})?(?:-[a-z0-9]{5,8}|-[0-9][a-z0-9]{3})*(?:-[0-9a-wy-z](?:-[a-z0-9]{2,8})+)*(?:-x(?:-[a-z0-9]{1,8})+)?\z",
        RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LanguageTag();

    internal static bool IsValid(string tag) => tag.Length <= 255 && tag.All(char.IsAscii) && LanguageTag().IsMatch(tag);

    internal static SkillLanguagePreferences Parse(HttpRequest? request)
    {
        var result = new SkillLanguagePreferences();
        var ranges = request?.GetTypedHeaders().AcceptLanguage;
        if (ranges is null) return result;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var range in ranges.OrderByDescending(item => item.Quality ?? 1))
        {
            var tag = range.Value.ToString().ToLowerInvariant();
            if (!IsValid(tag)) continue;
            if (range.Quality == 0)
            {
                result.excluded.Add(tag);
                continue;
            }
            var candidate = tag;
            while (seen.Add(candidate))
            {
                result.candidates.Add(candidate);
                var separator = candidate.LastIndexOf('-');
                if (separator < 0) break;
                candidate = candidate[..separator];
            }
            if ((tag is "zh" or "zh-hans" || tag.StartsWith("zh-hans-", StringComparison.Ordinal)) && seen.Add("zh-cn"))
                result.candidates.Add("zh-cn");
        }
        return result;
    }
}
