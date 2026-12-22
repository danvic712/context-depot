using System.Globalization;
using System.Text.RegularExpressions;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Contexts.Contracts;
using ContextDepot.Application.Contexts.Dtos;
using ContextDepot.Application.Contexts.Enums;
using ContextDepot.Application.Shared.Localization;
using ContextDepot.Application.Shared.Safety.Contracts;
using ContextDepot.Domain.Contexts.Enums;

namespace ContextDepot.Application.AgentSessions;

public sealed partial class ExtractionPlanValidator(ISecretDetector secrets)
{
    private static readonly EmbeddedLocaleCatalog Catalog = new(typeof(ExtractionPlanValidator).Assembly);
    private static readonly Regex PersonalDataVocabulary = Vocabulary("SessionMemoryPersonalDataPattern");
    private static readonly Regex UnsafeEvidenceVocabulary = Vocabulary("SessionMemoryUnsafeEvidencePattern");
    private static readonly Regex DecisionVocabulary = Vocabulary("SessionMemoryDecisionPattern");
    private static readonly Regex UnconfirmedDecisionVocabulary = Vocabulary("SessionMemoryUnconfirmedDecisionPattern");

    public ValidatedExtractionPlan Validate(IReadOnlyList<MemoryCandidate> candidates, string user)
    {
        var accepted = new List<ValidatedMemoryCandidate>();
        var rejected = new List<CaptureCandidateResult>();
        for (var i = 0; i < Math.Min(candidates.Count, SessionCaptureOptions.MaxCandidates); i++)
        {
            var item = ValidateStatement(candidates[i], user);
            if (item is null) rejected.Add(new(i, "rejected", CaptureReason.InvalidEvidence));
            else if (!Safe(item)) rejected.Add(new(i, "rejected", CaptureReason.SafetyRejected));
            else if (CaptureQualityPolicy.ContradictsEvidence(item))
                rejected.Add(new(i, "rejected", CaptureReason.SemanticMismatch));
            else accepted.Add(item with { Index = i });
        }
        return new(ValidatedExtractionPlan.CurrentVersion, accepted, rejected);
    }

    private ValidatedMemoryCandidate? ValidateStatement(MemoryCandidate candidate, string user)
    {
        if (candidate is null || !Enum.TryParse<ContextKind>(candidate.Kind, true, out var kind) ||
            kind is not (ContextKind.Fact or ContextKind.Preference or ContextKind.Goal or ContextKind.Decision) ||
            !string.Equals(candidate.Kind, kind.ToString(), StringComparison.OrdinalIgnoreCase) ||
            candidate.Key is not { Length: > 0 and <= 200 } || !KeyPattern().IsMatch(candidate.Key)) return null;
        if (candidate.Summary is null && (candidate.Confidence is < 0.9m or > 1m || candidate.Content != candidate.Evidence)) return null;
        var summary = candidate.Summary ?? candidate.Content;
        if (summary is not { Length: >= 8 and <= 2000 }) return null;
        var quotes = candidate.Quotes ?? new[] { candidate.Evidence };
        if (quotes.Count is < 1 or > 3) return null;
        var fragments = new List<EvidenceFragment>();
        var invalid = false;
        foreach (var quote in quotes.Distinct(StringComparer.Ordinal))
        {
            if (string.IsNullOrEmpty(quote) || quote.Length > 2000 || !IsCompleteStatement(user, quote)) { invalid = true; break; }
            var start = user.IndexOf(quote, StringComparison.Ordinal);
            if (user.IndexOf(quote, start + 1, StringComparison.Ordinal) >= 0 || HasRepeatedStatement(user, quote) ||
                (kind == ContextKind.Decision && UnconfirmedDecisionVocabulary.IsMatch(quote)))
            { invalid = true; break; }
            fragments.Add(new(start, quote.Length, quote));
        }
        fragments.Sort((a, b) => a.Start.CompareTo(b.Start));
        if (invalid || fragments.Count == 0 || fragments.Sum(x => x.Length) > 2000 ||
            fragments.Zip(fragments.Skip(1)).Any(x => x.First.Start + x.First.Length > x.Second.Start)) return null;
        if (kind == ContextKind.Decision && !fragments.Any(x => DecisionVocabulary.IsMatch(x.Text))) return null;
        return new(0, kind.ToString().ToLowerInvariant(), candidate.Key, summary, fragments.ToArray());
    }

    private static bool HasRepeatedStatement(string user, string quote)
    {
        // A larger quote must not conceal ambiguous repeated sentences. Preserve decimal and version dots.
        foreach (var part in SentenceBoundary().Split(quote))
        {
            var sentence = part.Trim();
            if (sentence.Length < 8 || sentence.Length == quote.Length) continue;
            var offset = user.IndexOf(sentence, StringComparison.Ordinal);
            if (offset >= 0 && user.IndexOf(sentence, offset + 1, StringComparison.Ordinal) >= 0) return true;
        }
        return false;
    }

    [GeneratedRegex(@"(?<=[。！？!?；;\r\n])|(?<=\.)(?=\s|$)", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceBoundary();

    /// <summary>Check the full provider input before reserving a call, including resumed work.</summary>
    public bool CanSend(string? value) => value is null ||
        !secrets.Detect(value).IsSecret && !Credential().IsMatch(value) &&
        !Email().IsMatch(value) && !ContainsPhoneNumber(value);

    private static bool ContainsPhoneNumber(string value)
    {
        // Exclude only valid standalone calendar dates from phone matching. Never alter provider input.
        var text = CalendarDate().Replace(value, m => DateOnly.TryParseExact(m.Value, "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? "#" : m.Value);
        return PhoneNumber().IsMatch(text);
    }

    /// <summary>Never include unsafe generated text in verification, embeddings or storage.</summary>
    public bool Safe(ValidatedMemoryCandidate item) => Allowed(item.Key) && Allowed(item.Summary) &&
        item.Evidence.All(e => Allowed(e.Text));

    private bool Allowed(string value) => CanSend(value) && !UnsafeEvidenceVocabulary.IsMatch(value) &&
        !PersonalDataVocabulary.IsMatch(value);

    [GeneratedRegex(@"(?:token|password|api[_ -]?key|secret|X-ContextDepot-Key|令牌|密码|密钥)\s*[""']?\s*(?:[:=：]|是|为|\bis\b)\s*\S+|(?:^|[^a-z0-9])Bearer\s+[a-z0-9._~+/-]{8,}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Credential();

    internal static bool IsCompleteStatement(string user, string evidence)
    {
        var offset = user.IndexOf(evidence, StringComparison.Ordinal);
        if (offset < 0) return false;
        const string boundaries = "。！？.!?;；\n\r";
        var end = offset + evidence.Length;
        while (offset > 0 && user[offset - 1] is ' ' or '\t' or '\u3000') offset--;
        // A period inside an identifier, decimal or version is not a sentence boundary.
        bool InternalDot(int pos) => pos > 0 && pos + 1 < user.Length && user[pos] == '.' &&
            char.IsLetterOrDigit(user[pos - 1]) && char.IsLetterOrDigit(user[pos + 1]);
        return !InternalDot(offset - 1) && !InternalDot(end - 1) &&
            (offset == 0 || boundaries.Contains(user[offset - 1])) &&
            (end == user.Length || boundaries.Contains(evidence[^1]));
    }

    private static Regex Vocabulary(string key) => new(string.Join("|", Catalog.GetValues(key)),
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    [GeneratedRegex(@"[\w.+-]+@[\w.-]+\.[a-zA-Z]{2,}", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Email();

    [GeneratedRegex(@"(?<![\d+-])[0-9]{4}-[0-9]{2}-[0-9]{2}(?![\d-])", RegexOptions.CultureInvariant)]
    private static partial Regex CalendarDate();

    [GeneratedRegex(@"(?<!\d)\+?\d[\d ()-]{7,}\d(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex PhoneNumber();

    [GeneratedRegex("^[a-z0-9]+(?:[._-][a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}
