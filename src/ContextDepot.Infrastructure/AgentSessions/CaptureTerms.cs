using System.Text.Json;
using System.Text.RegularExpressions;
using ContextDepot.Domain.Contexts;

namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Use the same tokenizer for stored knowledge and incoming candidate queries.</summary>
internal static partial class CaptureTerms
{
    internal static string[] Properties(ContextItem item)
    {
        using var tags = JsonDocument.Parse(item.TagsJson);
        var values = tags.RootElement.ValueKind == JsonValueKind.Array
            ? string.Join(" ", tags.RootElement.EnumerateArray().Select(x => x.ToString()))
            : tags.RootElement.ToString();
        return Split($"{item.Key} {item.Title} {values}");
    }

    internal static string[] Split(string source)
    {
        var terms = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match match in Tokens().Matches(source))
        {
            var token = match.Value;
            // Do not turn a large opaque identifier into an oversized GIN index entry.
            if (char.IsAscii(token[0]))
            {
                if (token.Length <= 256) terms.Add(token.ToLowerInvariant());
            }
            else for (var index = 1; index < token.Length; index++)
                terms.Add(token.Substring(index - 1, 2));
        }
        return terms.Order(StringComparer.Ordinal).ToArray();
    }

    [GeneratedRegex("[A-Za-z0-9]{2,}|[㐀-鿿]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex Tokens();
}
