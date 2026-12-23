using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Application.AgentSessions;

/// <summary>Per-request source map. Coordinates always refer to the original UTF-16 string.</summary>
public static class CaptureSentences
{
    /// <summary>Keep quoted material, code and ambiguous dotted tokens intact.</summary>
    public static IReadOnlyList<EvidenceFragment> Split(string user)
    {
        var result = new List<EvidenceFragment>();
        var start = 0;
        void Add(int end)
        {
            while (start < end && user[start] is ' ' or '\t' or '　') start++;
            while (end > start && user[end - 1] is ' ' or '\t' or '　') end--;
            if (end > start) result.Add(new(start, end - start, user[start..end]));
        }

        var stack = new Stack<char>();
        const string open = "「『“‘（(【[\"\x60";
        const string close = "」』”’）)】]\"\x60";
        for (var i = 0; i < user.Length; i++)
        {
            var c = user[i];
            if (stack.TryPeek(out var expected) && c == expected) { stack.Pop(); continue; }
            var index = open.IndexOf(c);
            if (index >= 0) { stack.Push(close[index]); continue; }
            if (stack.Count != 0) continue;
            if (c is not ('。' or '！' or '？' or '!' or '?' or '；' or ';' or '\r' or '\n') &&
                !(c == '.' && (i + 1 == user.Length || char.IsWhiteSpace(user[i + 1])) &&
                    PlainPeriod(user.AsSpan(start, i - start + 1)))) continue;
            // A run such as "！？" belongs to one statement. Never expose the prefix as evidence.
            if (IsTerminal(c))
                while (i + 1 < user.Length && IsTerminal(user[i + 1])) i++;
            Add(c is '\r' or '\n' ? i : i + 1);
            start = i + 1;
        }
        Add(user.Length);
        return result;
    }

    internal static bool IsTerminal(char c) => c is '。' or '！' or '？' or '!' or '?' or '.';

    internal static bool HasRepeatedStatement(string user, string quote)
    {
        // Compare complete statements only. A shorter statement can be a suffix of a different rule.
        var parts = Split(quote);
        if (parts.Count < 2) return false;
        var quoted = parts.Select(part => Stem(part.Text)).Where(s => s.Any(char.IsLetterOrDigit))
            .ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in Split(user))
        {
            var key = Stem(part.Text);
            if (quoted.Contains(key) && !seen.Add(key)) return true;
        }
        return false;
    }

    internal static bool ContainsQuestion(string text) => Split(text).Any(part => IsQuestion(part.Text));

    private static bool IsQuestion(string text)
    {
        var value = text.AsSpan().TrimEnd();
        for (var i = value.Length - 1; i >= 0 && IsTerminal(value[i]); i--)
            if (value[i] is '?' or '？') return true;
        return false;
    }

    private static bool PlainPeriod(ReadOnlySpan<char> text)
    {
        var word = text[(text.LastIndexOfAny(' ', '\t', '\n') + 1)..];
        return word.Length > 2 && !word[..^1].Contains('.') && char.IsLetter(word[^2]) &&
            word.ToString().ToLowerInvariant() is not ("mr." or "mrs." or "dr." or "ms." or "prof." or "etc." or "vs.");
    }

    private static string Stem(string text) =>
        text.Length > 1 && !IsTerminal(text[^2]) &&
        (text[^1] == '。' || text[^1] == '.' && PlainPeriod(text)) ? text[..^1] : text;

    /// <summary>Require a single complete source interval, even when the provider gave an exact quote.</summary>
    public static EvidenceFragment? Resolve(IReadOnlyList<EvidenceFragment> source, string quote, bool recover)
    {
        if (string.IsNullOrEmpty(quote) || quote.Length > 2000) return null;
        var value = recover ? quote.Trim(' ', '\t', '　') : quote;
        var stem = Stem(value);
        EvidenceFragment? found = null;
        foreach (var part in source)
        {
            if (Stem(part.Text) != stem) continue;
            if (found != null) return null;
            found = part;
        }
        return found != null && (found.Text == value || recover && value == stem) ? found : null;
    }
}
