using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Domain.Reviews;
using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Application.Reviews;

/// <summary>Deterministic discovery, version identity and effective lifecycle shared by capture and management.</summary>
public static class ReviewPolicy
{
    /// <summary>Reject malformed review input.</summary>
    public static ContextDepotApplicationException Invalid() => new(ApplicationErrorCodes.InvalidResourceQuery);
    /// <summary>Require a fresh preview when the authorized state changes.</summary>
    public static ContextDepotApplicationException Conflict() => new(ApplicationErrorCodes.ContextConcurrencyConflict);
    /// <summary>Hide absent and unauthorized resources behind the same response.</summary>
    public static ContextDepotApplicationException Missing() => new(ApplicationErrorCodes.ContextNotFound);
    /// <summary>Hash the canonical server-side representation used for review proofs.</summary>
    public static string Hash(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    /// <summary>Identify the immutable knowledge version and its lifecycle.</summary>
    public static string Snapshot(ContextItem x) => Hash(new { x.Id, x.Kind, x.Key, x.Title, x.Content, x.Status, x.ValidFrom, x.ValidUntil, x.ExpiresAt });
    /// <summary>Check retrieval eligibility at a single point in time.</summary>
    public static bool Current(ContextItem x, DateTimeOffset now) => x.Status == ContextStatus.Active &&
        !(x.ValidFrom > now || x.ValidUntil <= now || x.ExpiresAt <= now);

    /// <summary>Prefer invalidated targets over expired evidence.</summary>
    public static string? Obsolete(ReviewIssue issue, DateTimeOffset now)
    {
        if (issue.Status is not ("open" or "snoozed")) return issue.ObsoleteReason;
        if (issue.Targets.Any(x => x.Context.Status == ContextStatus.Superseded)) return "targetSuperseded";
        if (issue.Targets.Any(x => x.Context.Status == ContextStatus.Archived)) return "targetArchived";
        if (issue.Targets.Any(x => !Current(x.Context, now) || Snapshot(x.Context) != x.SnapshotHash)) return "targetChanged";
        return issue.EvidenceExpiresAt <= now ? "evidenceExpired" : null;
    }

    /// <summary>Resolve the effective status before background housekeeping.</summary>
    public static string Status(ReviewIssue issue, DateTimeOffset now) => Obsolete(issue, now) != null ? "obsolete" :
        issue.Status == "snoozed" && issue.RemindAt <= now ? "open" : issue.Status;

    /// <summary>Canonicalize whitespace and Unicode without removing qualifiers.</summary>
    public static string Normalize(string text) => string.Join(' ', text.Normalize(NormalizationForm.FormC)
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Only consider identical conditions with a single isolated value or explicit polarity change.</summary>
    public static string? Compare(string first, string second)
    {
        var a = Normalize(first);
        var b = Normalize(second);
        if (a == b) return "duplicate";
        const string number = @"(?<![\d.a-zA-Z_/-])\d+(?:\.\d+)?(?![\d.a-zA-Z_/-]|年|月|日)";
        var left = Regex.Matches(a, number);
        var right = Regex.Matches(b, number);
        if (left.Count == right.Count && left.Count > 0 && !Regex.IsMatch(a + b, @"版本|version", RegexOptions.IgnoreCase))
        {
            for (var i = 0; i < left.Count; i++)
            {
                var x = left[i];
                var y = right[i];
                if (x.Value == y.Value) continue;
                if (Regex.IsMatch(a[(x.Index + x.Length)..], @"^\s*[年月日]")) break;
                if (a[..x.Index] == b[..y.Index] && a[(x.Index + x.Length)..] == b[(y.Index + y.Length)..] &&
                    decimal.TryParse(x.Value, System.Globalization.CultureInfo.InvariantCulture, out var l) &&
                    decimal.TryParse(y.Value, System.Globalization.CultureInfo.InvariantCulture, out var r) && l != r) return "conflict";
                break;
            }
        }
        return Opposite(a, b) || Opposite(b, a) ? "conflict" : null;
    }

    private static bool Opposite(string a, string b)
    {
        foreach (Match m in Regex.Matches(a, "不允许|禁止"))
            if (a[..m.Index] + "允许" + a[(m.Index + m.Length)..] == b) return true;
        return false;
    }

    /// <summary>Group skipped candidates using only evidence from their original turn.</summary>
    public static List<ReviewBasis> AttributeCandidates(ValidatedExtractionPlan plan, CaptureCandidateOutcome[] outcomes,
        IReadOnlyDictionary<int, string> verdicts, IReadOnlyDictionary<int, ReviewBasis> matches)
    {
        var pending = outcomes.Where(x => x.Outcome == "skipped" && x.Reason is
            "conflict" or "supersedes" or "refinement" or "uncertain_relation" or "recall_incomplete").ToArray();
        if (pending.Length == 0) return [];
        var conflicts = plan.Candidates.Where(c => pending.Any(o => o.Index == c.Index && o.Reason == "conflict")).ToArray();
        // Keep disjoint contradictions separate. A verifier can also report an unpaired set.
        var groups = new Dictionary<int, int>();
        foreach (var a in conflicts)
            foreach (var b in conflicts.Where(x => x.Index > a.Index))
            {
                if (CaptureQualityPolicy.CompareTurn([a, b]).Count == 0) continue;
                var left = groups.GetValueOrDefault(a.Index, a.Index);
                var right = groups.GetValueOrDefault(b.Index, b.Index);
                var root = Math.Min(left, right);
                foreach (var key in groups.Where(x => x.Value == left || x.Value == right).Select(x => x.Key).ToArray())
                    groups[key] = root;
                groups[a.Index] = groups[b.Index] = root;
            }
        var unpaired = conflicts.Where(c => !groups.ContainsKey(c.Index) && verdicts.GetValueOrDefault(c.Index) == "conflict").ToArray();
        if (unpaired.Length > 1)
            foreach (var candidate in unpaired) groups[candidate.Index] = unpaired.Min(x => x.Index);

        var basis = new List<ReviewBasis>();
        foreach (var item in pending)
        {
            var found = matches.GetValueOrDefault(item.Index);
            var known = found != null && found.Reason == item.Reason && found.Targets.Count > 0;
            string? origin = null;
            int? group = null;
            if (item.Reason == "conflict")
            {
                if (groups.TryGetValue(item.Index, out var root))
                {
                    origin = known ? "unknown" : "sameTurn";
                    group = root;
                }
                else if (known && verdicts.GetValueOrDefault(item.Index) != "conflict") origin = "existingKnowledge";
                else
                {
                    origin = "unknown";
                    group = -1;
                }
            }
            basis.Add(new(item.Index, item.Reason!, origin, known ? found!.Targets : [], found?.Truncated == true, group));
        }
        return basis;
    }

    /// <summary>Mixed or uncertain evidence cannot authorize a direct adoption.</summary>
    public static string? GroupOrigin(IEnumerable<ReviewBasis> group) =>
        group.Any(x => x.Origin == "unknown") ? "unknown" : group.First().Origin;

    /// <summary>Keep incomplete capture attribution even if a later search returns fewer matches.</summary>
    public static string ComparisonStatus(IEnumerable<ReviewBasis> group, int count) =>
        count > 5 || group.Any(x => x.Truncated || x.Reason == "recall_incomplete") ? "truncated" : "complete";

    /// <summary>Renew expired evidence only when all original versions remain current.</summary>
    public static void ReopenIfExpired(ReviewIssue old, ReviewIssue issue, DateTimeOffset now)
    {
        if (issue.UserEventId != null && Obsolete(old, now) == "evidenceExpired" &&
            old.Targets.All(t => Current(t.Context, now) && Snapshot(t.Context) == t.SnapshotHash))
        {
            old.SourceAccessKeyId = issue.SourceAccessKeyId;
            old.UserEventId = issue.UserEventId;
            old.CandidateIndices = issue.CandidateIndices;
            old.EvidenceExpiresAt = issue.EvidenceExpiresAt;
            old.ComparisonStatus = issue.ComparisonStatus;
            old.ObsoleteReason = null;
            old.RemindAt = old.ClosedAt = null;
            old.Status = "open";
            old.Version++;
            old.Actions.Add(new ReviewAction
            {
                Id = Guid.CreateVersion7(),
                RequestId = Guid.CreateVersion7(),
                Actor = "system",
                Action = "reopen",
                ActedAt = now,
                ResultVersion = old.Version,
                ResultStatus = old.Status
            });
        }
    }

    /// <summary>Build a deduplicated issue from current, same-workspace targets.</summary>
    public static ReviewIssue Create(Guid workspace, string source, string kind, IEnumerable<ContextItem> targets,
        DateTimeOffset now, string? basis = null)
    {
        var issue = new ReviewIssue
        {
            Id = Guid.CreateVersion7(),
            WorkspaceId = workspace,
            Source = source,
            Kind = kind,
            Version = 1,
            CreatedAt = now,
            Status = "open",
            ComparisonStatus = "complete",
            Priority = kind is "conflict" or "supersedes" or "factualError" ? "high" : "normal"
        };
        foreach (var item in targets.OrderBy(t => t.Id))
        {
            if (item.WorkspaceId != workspace || !Current(item, now)) throw Conflict();
            issue.Targets.Add(new ReviewTarget
            {
                Id = Guid.CreateVersion7(),
                IssueId = issue.Id,
                WorkspaceId = workspace,
                ContextId = item.Id,
                SnapshotHash = Snapshot(item),
                Context = item
            });
        }
        issue.Fingerprint = Hash(new { kind, basis, targets = issue.Targets.Select(x => x.SnapshotHash) });
        return issue;
    }
}
