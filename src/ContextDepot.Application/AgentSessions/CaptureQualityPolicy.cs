using System.Text.RegularExpressions;
using ContextDepot.Application.Retrieval;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Bootstrap;
using ContextDepot.Domain.Contexts;

namespace ContextDepot.Application.AgentSessions;

/// <summary>Conservative comparison. Similarity identifies records to inspect, never permission to overwrite.</summary>
public static partial class CaptureQualityPolicy
{
    public const int Limit = 20;
    // Conservative candidate floor, independent of workspace selection. Never a reuse threshold.
    public const double SemanticThreshold = 0.75;

    private static string Normalize(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    private static string[] Values(string text) => Quantity().Matches(text).Select(x => x.Value.Replace(" ", "")).ToArray();

    // Only classify explicit, unambiguous environment markers. Other scopes require verification.
    private static string? EnvironmentOf(string text)
    {
        var production = Production().IsMatch(text);
        var development = Development().IsMatch(text);
        return production == development ? null : production ? "prod" : "dev";
    }

    private static bool SeparateScopes(string key, string text, string otherKey, string other) =>
        key != otherKey && EnvironmentOf(text) is { } left && EnvironmentOf(other) is { } right && left != right;

    private static bool SwappedValues(string evidence, string summary)
    {
        if (!Production().IsMatch(evidence) || !Development().IsMatch(evidence)) return false;
        var clauses = Clause().Split(evidence);
        foreach (var statement in Clause().Split(summary))
        {
            if (EnvironmentOf(statement) is not { } scope || Values(statement) is not [var value]) continue;
            var matches = clauses.Where(x => EnvironmentOf(x) == scope).ToArray();
            if (matches is [var original] && Values(original) is [var expected] && expected != value &&
                clauses.Any(x => EnvironmentOf(x) is { } other && other != scope && Values(x).Contains(value)))
                return true;
        }
        return false;
    }

    /// <summary>Reject provable contradictions before any model verdict can override them.</summary>
    public static bool ContradictsEvidence(ValidatedMemoryCandidate item)
    {
        var text = string.Join(" ", item.Evidence.Select(x => x.Text));
        var original = Values(text);
        var summary = Values(item.Summary);
        return summary.Any(n => !original.Contains(n)) || SwappedValues(text, item.Summary) ||
            (original.Length == 1 && summary.Length == 0 && item.Evidence.Count == 1 && !Complex().IsMatch(text)) ||
            (Negative().IsMatch(text) != Negative().IsMatch(item.Summary) &&
                !Complex().IsMatch(text) && item.Evidence.Count == 1);
    }

    /// <summary>Only explicit, single-statement preferences are eligible for the literal fast path.</summary>
    public static bool NeedsVerification(ValidatedMemoryCandidate item) =>
        item.Kind != "preference" || !DurablePreference().IsMatch(item.Summary) ||
        item.Evidence.Count != 1 || item.Evidence[0].Text != item.Summary || Complex().IsMatch(item.Summary) ||
        ExtractionPlanValidator.ReviewVocabulary.IsMatch(item.Summary) ||
        Values(item.Summary).Length > 1 || item.Summary.Contains('?') || item.Summary.Contains('？');

    /// <summary>Same-kind reuse requires literal equivalence or a grounded, same-key timeout conversion.</summary>
    public static bool Equivalent(ValidatedMemoryCandidate a, ValidatedMemoryCandidate b) =>
        a.Kind == b.Kind && (Normalize(a.Summary) == Normalize(b.Summary) ||
            a.Key == b.Key && RequestTimeout.Supported(a) is { } value && value == RequestTimeout.Supported(b));

    /// <summary>Only explicit, evidence-backed subject identifiers can rule out an unrelated namespace.</summary>
    public static string? Subject(ValidatedMemoryCandidate candidate)
    {
        var parts = candidate.Key.Split('.');
        if (parts.Length < 2 || parts[0].Length < 3 || parts[0] is "project" or "user" or "default") return null;
        return candidate.Evidence.Any(x => RoutingCandidatePolicy.ContainsExact(x.Text, parts[0])) &&
            RoutingCandidatePolicy.ContainsExact(candidate.Summary, parts[0]) ? parts[0] : null;
    }

    [GeneratedRegex(@"^(?:我(?:一直|长期)偏好|I always prefer )[\p{L}\p{N} _-]+[。.]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DurablePreference();

    [GeneratedRegex(@"(?<timeout>超时|\btimeouts?\b)|(?<retry>重试|\bretr(?:y|ies)\b)|(?<deploy>部署|\bdeploy(?:ment)?s?\b)|(?<cache>缓存|\bcach(?:e|ing)\b)|(?<database>数据库|\bdatabases?\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Property();

    private static string? AttributeOf(string text)
    {
        var names = Property().Matches(text).SelectMany(m => m.Groups.Cast<Group>().Skip(1))
            .Where(g => g.Success).Select(g => g.Name).Distinct().ToArray();
        return names is [var name] ? name : null;
    }

    private static bool Independent(string key, string text, string otherKey, string other) =>
        SeparateScopes(key, text, otherKey, other) ||
        key != otherKey && AttributeOf(text) is { } left && AttributeOf(other) is { } right && left != right;

    private static bool DistinctSubjects(ValidatedMemoryCandidate a, ValidatedMemoryCandidate b) =>
        Subject(a) is { } left && Subject(b) is { } right && left != right &&
        !RoutingCandidatePolicy.ContainsExact(a.Summary, right) &&
        !RoutingCandidatePolicy.ContainsExact(b.Summary, left);

    private static bool Incompatible(string text, string other) =>
        Negative().IsMatch(text) != Negative().IsMatch(other) ||
        Values(text).Length > 0 && Values(other).Length > 0 && !Values(text).SequenceEqual(Values(other));

    private static bool Related(string key, string text, string otherKey, string other)
    {
        if (key == otherKey || Normalize(text) == Normalize(other)) return true;
        var left = BootstrapQueryTokenizer.Tokenize(text);
        var right = BootstrapQueryTokenizer.Tokenize(other);
        int hits = BootstrapQueryTokenizer.CountMatches(left, right);
        return hits >= 2 && (hits >= Math.Min(left.Count, right.Count) * .35 ||
            key.Split('.').Intersect(otherKey.Split('.')).Count() >= 2);
    }

    /// <summary>Resolve all pairs before staging any writes, including nonadjacent duplicates and conflicts.</summary>
    public static Dictionary<int, CaptureCandidateOutcome> CompareTurn(IReadOnlyList<ValidatedMemoryCandidate> items)
    {
        var results = new Dictionary<int, CaptureCandidateOutcome>();
        foreach (var a in items)
            foreach (var b in items.Where(b => b.Index > a.Index))
            {
                if (Equivalent(a, b) || DistinctSubjects(a, b) || Independent(a.Key, a.Summary, b.Key, b.Summary)) continue;
                var sharedProperty = AttributeOf(a.Summary) is { } property && property == AttributeOf(b.Summary);
                if (!sharedProperty && !Related(a.Key, a.Summary, b.Key, b.Summary)) continue;
                if (!Incompatible(a.Summary, b.Summary) && a.Key != b.Key) continue;
                results[a.Index] = new(a.Index, "skipped", Reason: "conflict");
                results[b.Index] = new(b.Index, "skipped", Reason: "conflict");
            }
        return results;
    }

    /// <summary>Plan verification once from prepared candidates and the full user turn.</summary>
    public static ValidatedMemoryCandidate[] Required(IReadOnlyList<ValidatedMemoryCandidate> candidates,
        IReadOnlyDictionary<int, CaptureCandidateOutcome> proposed, string user) =>
        candidates.Where(x => candidates.Count > 1 || x.Summary != user.Trim() ||
            NeedsVerification(x) || proposed[x.Index].Outcome == "skipped").ToArray();

    /// <summary>Apply verification before grouping. Rejected evidence cannot suppress an independent fact.</summary>
    public static CaptureCandidateOutcome[] Decide(ValidatedExtractionPlan plan,
        IReadOnlyDictionary<int, PreparedCaptureContext> prepared, IReadOnlyDictionary<int, CaptureCandidateOutcome> proposed,
        IReadOnlyDictionary<int, string> verdicts, string user = "")
    {
        var outcomes = (plan.Rejected ?? []).ToDictionary(x => x.Index, x => new CaptureCandidateOutcome(x.Index, "rejected", Reason: x.Reason));
        var ready = plan.Candidates.Where(x => prepared.ContainsKey(x.Index)).ToArray();
        var required = Required(ready, proposed, user);
        foreach (var candidate in plan.Candidates)
        {
            var i = candidate.Index;
            if (!prepared.ContainsKey(i)) outcomes[i] = new(i, "rejected", Reason: "safety_rejected");
            else if (verdicts.TryGetValue(i, out var verdict) && verdict is not ("supported" or "conflict"))
                outcomes[i] = new(i, "rejected", Reason: verdict == "contradicted" ? "semantic_mismatch" : "insufficient_support");
            else if (verdict == "conflict") outcomes[i] = new(i, "skipped", Reason: "conflict");
            else if (verdict is null && required.Contains(candidate))
                outcomes[i] = new(i, "rejected", Reason: "insufficient_support");
        }
        var eligible = plan.Candidates.Where(x => !outcomes.ContainsKey(x.Index)).ToArray();
        foreach (var pair in CompareTurn(eligible)) outcomes[pair.Key] = pair.Value;
        foreach (var item in eligible)
        {
            var i = item.Index;
            if (outcomes.ContainsKey(i)) continue;
            var group = eligible.Where(x => Equivalent(item, x)).ToArray();
            var decisions = group.Select(x => outcomes.GetValueOrDefault(x.Index) ?? proposed[x.Index]).ToArray();
            var first = decisions.FirstOrDefault(x => x.Outcome == "skipped") ?? decisions[0];
            if (first.Outcome != "skipped" && decisions.Any(x => x.Outcome != first.Outcome || x.ContextId != first.ContextId))
                first = new(i, "skipped", Reason: "uncertain_relation");
            outcomes[i] = first with { Index = i, ContextId = first.Outcome == "created" ? prepared[i].Context.Id : first.ContextId };
            foreach (var other in group.Skip(1))
                outcomes[other.Index] = first.Outcome == "skipped" ? first with { Index = other.Index } :
                    new(other.Index, "reused", outcomes[i].ContextId, "same_turn");
        }
        return outcomes.Values.OrderBy(x => x.Index).ToArray();
    }

    /// <summary>Classify a bounded workspace-local result without replacing previous knowledge.</summary>
    public static CaptureCandidateOutcome Compare(ValidatedMemoryCandidate item, IReadOnlyList<ContextItem> matches,
        bool truncated, bool degraded, bool empty, DateTimeOffset now)
    {
        CaptureCandidateOutcome Skip(string reason) => new(item.Index, "skipped", Reason: reason);
        if (truncated) return Skip("recall_incomplete");
        var equivalent = new List<ContextItem>();
        var reasons = new HashSet<string>();
        var timeout = degraded ? null : RequestTimeout.Supported(item);
        foreach (var old in matches.OrderBy(x => x.Id))
        {
            // Only separate grounded service identities. A different key alone is insufficient.
            var previous = timeout is null ? null : RequestTimeout.Parse(old.Content);
            if (timeout is not null && previous is not null && item.Key != old.Key &&
                !string.Equals(timeout.Subject, previous.Subject, StringComparison.OrdinalIgnoreCase) &&
                item.Key.StartsWith(timeout.Subject + ".", StringComparison.OrdinalIgnoreCase) &&
                old.Key?.StartsWith(previous.Subject + ".", StringComparison.OrdinalIgnoreCase) == true)
                continue;
            if (Independent(item.Key, item.Summary, old.Key ?? "", old.Content)) continue;
            if (old.ValidFrom > now || old.ValidUntil <= now || old.ExpiresAt <= now)
            {
                reasons.Add("uncertain_relation");
                continue;
            }
            if (old.Kind.ToString().Equals(item.Kind, StringComparison.OrdinalIgnoreCase) &&
                (Normalize(item.Summary) == Normalize(old.Content) ||
                 old.Key == item.Key && timeout is not null && timeout == previous))
            {
                equivalent.Add(old);
                continue;
            }
            if (!Related(item.Key, item.Summary, old.Key ?? "", old.Content))
            {
                reasons.Add("uncertain_relation");
                continue;
            }
            var evidence = string.Join(" ", item.Evidence.Select(e => e.Text));
            if (Change().IsMatch(evidence) && Values(old.Content).Any(v => Values(evidence).Contains(v) && !Values(item.Summary).Contains(v)))
                reasons.Add("supersedes");
            else if (Negative().IsMatch(item.Summary) != Negative().IsMatch(old.Content) ||
                !Values(old.Content).SequenceEqual(Values(item.Summary))) reasons.Add("conflict");
            else reasons.Add(Complex().IsMatch(item.Summary) ? "refinement" : "uncertain_relation");
        }
        if (reasons.Count > 0)
            return Skip(reasons.Contains("conflict") ? "conflict" :
                reasons.Count == 1 ? reasons.Single() : "uncertain_relation");
        if (equivalent.Count == 1 && (!degraded || equivalent[0].Key == item.Key))
            return new(item.Index, "reused", equivalent[0].Id);
        if (equivalent.Count != 0 || (degraded && !empty)) return Skip("uncertain_relation");
        return new(item.Index, "created");
    }

    [GeneratedRegex(@"生产(?:环境)?|\bprod(?:uction)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Production();
    [GeneratedRegex(@"开发环境|开发(?=\s*\d)|\bdev(?:elopment)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Development();
    [GeneratedRegex(@"[，,、；;。\r\n]")]
    private static partial Regex Clause();
    [GeneratedRegex(@"[+-]?\d+(?:\.\d+)*(?: *(?:毫秒|秒|分钟|小时|天|%|ms\b|seconds?\b|minutes?\b|hours?\b|[smh]\b))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Quantity();
    [GeneratedRegex(@"禁止|不允许|不得|不能|不再|不准|不使用|无需|不可|严禁|\b(?:no|never|not|without|forbid\w*|disabled|prohibited)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Negative();
    [GeneratedRegex(@"如果|除非|仅限|但|例外|改为|改成|[，,；;：:]|\b(?:if|only|unless|except|but|when|instead)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Complex();
    [GeneratedRegex(@"改为|改成|调整为|替换|\b(?:change[ds]?|replace[ds]?|instead)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Change();
}
