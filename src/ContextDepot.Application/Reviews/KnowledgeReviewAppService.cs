using System.Text.Json;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.Contexts;
using ContextDepot.Application.Contexts.Dtos;
using ContextDepot.Application.Reviews.Contracts;
using ContextDepot.Application.Reviews.Dtos;
using ContextDepot.Application.Shared.Runtime;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Application.Shared.Safety.Contracts;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Domain.Reviews;
using static ContextDepot.Application.Reviews.ReviewPolicy;

namespace ContextDepot.Application.Reviews;

/// <summary>Authorizes management operations, resolves current evidence and commits one explicit decision.</summary>
public sealed class KnowledgeReviewAppService(IReviewRepository repo, IWorkspaceAccessContext access,
    ContextAppService contexts, ISecretDetector secrets, TimeProvider clock)
{
    private static readonly string[] Actions = ["keep", "adopt", "correct", "supplement", "archive", "dismiss", "snooze"];
    private Task<T> Manage<T>(Func<Task<T>> run, CancellationToken ct)
    {
        ManagementAccess.RequireManagement(access);
        return repo.AtomicAsync(run, ct);
    }

    private ReviewRow Row(ReviewIssue i, DateTimeOffset now)
    {
        var target = i.Targets.OrderBy(t => t.ContextId).FirstOrDefault()?.Context;
        string? title = null;
        if (target != null)
        {
            title = new[] { target.Title, target.Key, target.Content }.FirstOrDefault(s =>
                !string.IsNullOrWhiteSpace(s) && !secrets.Detect(s).IsSecret) ?? target.Kind.ToString();
            if (title.Length > 40) title = title[..(char.IsHighSurrogate(title[39]) ? 39 : 40)] + "…";
        }
        return new(i.Id, i.Version, i.WorkspaceId, i.Workspace.Name, title ?? "", i.Targets.Count, i.Kind, i.Priority,
            Status(i, now), i.Source, i.CreatedAt, i.RemindAt, i.EvidenceExpiresAt);
    }

    /// <summary>Counts authorized, due issues once, independently of their target count.</summary>
    public Task<ReviewSummary> SummaryAsync(ReviewFilter f, CancellationToken ct) => Manage(async () =>
    {
        var now = clock.GetUtcNow();
        var open = f with { Status = "open" };
        ValidateFilter(open);
        var counts = await repo.CountsAsync(open, now, ct);
        if (!f.IncludePreview || counts.OpenCount == 0) return counts;
        var items = await repo.PageAsync(open, now, 0, 3, ct);
        return counts with { PreviewItems = items.Select(i => Row(i, now)).ToArray() };
    }, ct);

    private static void ValidateFilter(ReviewFilter f)
    {
        if (f.Status is not (null or "open" or "snoozed" or "closed" or "resolved" or "dismissed" or "obsolete") ||
            f.Priority is not (null or "high" or "normal") ||
            f.Source is not (null or "report" or "scan" or "capture") ||
            f.CreatedDays is not (null or 1 or 7 or 30 or 90) ||
            f.Expiry is not (null or "expiring" or "expired" or "none") ||
            f.Targets is not (null or "none" or "single" or "multiple") ||
            f.Q is { Length: > 120 } || f.Q?.Contains('\0') == true) throw Invalid();
    }

    private string Cursor(string? token, string scope)
    {
        if (token == null) return "";
        var value = repo.Open(token);
        if (!value.StartsWith(scope + ":", StringComparison.Ordinal)) throw Invalid();
        return value[(scope.Length + 1)..];
    }

    /// <summary>Returns an ordered page. A changed anchor requires refreshing the queue.</summary>
    public Task<ReviewPage> ListAsync(ReviewFilter f, CancellationToken ct) => Manage(async () =>
    {
        if (f.Limit is < 1 or > 50) throw Invalid();
        var scope = Hash(f with { Cursor = null });
        ValidateFilter(f);
        var anchor = Cursor(f.Cursor, scope);
        var offset = 0;
        var parts = anchor.Split(':');
        if (anchor != "" && (parts.Length != 2 || !int.TryParse(parts[0], out offset) || offset < 1)) throw Invalid();
        var now = clock.GetUtcNow();
        var overlap = offset > 0 ? 1 : 0;
        var rows = await repo.PageAsync(f, now, offset - overlap, f.Limit + overlap + 1, ct);
        if (overlap != 0 && (rows.Length == 0 || Hash(Row(rows[0], now)) != parts[1])) throw Conflict();
        var page = rows.Skip(overlap).Take(f.Limit).Select(i => Row(i, now)).ToArray();
        return new ReviewPage(page, rows.Length > f.Limit + overlap ?
            repo.Seal($"{scope}:{offset + page.Length}:{Hash(page[^1])}") : null);
    }, ct);

    /// <summary>Reports a current record, optionally alongside another record in the same workspace.</summary>
    public Task<ReviewReported> ReportAsync(ReviewReport input, CancellationToken ct) => Manage(async () =>
    {
        if (input.Kind is not ("factualError" or "scope" or "evidenceMismatch" or "outdated" or "ownership" or "language")
            || input.ContextId == input.RelatedContextId) throw Invalid();
        var item = await repo.ItemAsync(input.ContextId, null, ct);
        var items = new List<ContextItem> { item };
        if (input.RelatedContextId is Guid other) items.Add(await repo.ItemAsync(other, item.WorkspaceId, ct));
        return await repo.InsertAsync(Create(item.WorkspaceId, "report", input.Kind, items, clock.GetUtcNow()), ct);
    }, ct);

    /// <summary>Checks a bounded batch without external inference or changes to the knowledge itself.</summary>
    public Task<ReviewBatch> ScanAsync(ReviewScan input, CancellationToken ct) => Manage(async () =>
    {
        var now = clock.GetUtcNow();
        var revision = await repo.RevisionAsync(input.WorkspaceId, ct);
        var scope = Hash(new { input.WorkspaceId, rule = 1 });
        var cursor = Cursor(input.Cursor, scope);
        Guid? after = null;
        if (cursor != "")
        {
            var parts = cursor.Split(':');
            if (parts.Length != 2 || !Guid.TryParse(parts[1], out var last)) throw Invalid();
            if (parts[0] != revision.ToString()) throw Conflict();
            after = last;
        }
        var batch = await repo.BatchAsync(input.WorkspaceId, after, now, ct);
        var candidates = await repo.ScanMatchesAsync(input.WorkspaceId, batch.Take(50).Select(x => x.Id).ToArray(), now, ct);
        var issues = new List<ReviewIssue>();
        foreach (var left in batch.Take(50))
        {
            if (!candidates.TryGetValue(left.Id, out var matches)) continue;
            foreach (var right in matches.Take(20))
                if (Compare(left.Content, right.Content) is string kind)
                    issues.Add(Create(input.WorkspaceId, "scan", kind, [left, right], now));
        }
        var created = await repo.InsertScanAsync(input.WorkspaceId, issues.ToArray(), ct);
        var existing = issues.Count - created;
        var truncated = candidates.Values.Any(x => x.Length > 20);
        return new ReviewBatch(Math.Min(50, batch.Length), created, existing, truncated, batch.Length > 50 ?
            repo.Seal($"{scope}:{revision}:{batch[49].Id}") : null);
    }, ct);

    private async Task<ReviewIssue> IssueAsync(Guid id, CancellationToken ct) =>
        await repo.FindAsync(id, ct) ?? throw Missing();

    private static ReviewResult Result(ReviewAction a) =>
        new(a.IssueId, a.ResultStatus, a.ResultVersion, a.Action, a.ActedAt, a.TargetId, a.ResultContextId, a.RemindAt, a.RequestId);

    /// <summary>Refreshes source authorization and target identity before exposing actions.</summary>
    public Task<ReviewDetail> DetailAsync(Guid id, Guid? targetId, CancellationToken ct) => Manage(async () =>
        await DetailAsync(await IssueAsync(id, ct), targetId, ct), ct);

    private async Task<ReviewDetail> DetailAsync(ReviewIssue issue, Guid? targetId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var row = Row(issue, now);
        var evidence = await repo.EvidenceAsync(issue, now, ct);
        var comparison = issue.ComparisonStatus;
        if (issue.Source == "capture" && evidence.State != "available" && row.Status is "open" or "snoozed") comparison = "unavailable";
        var items = issue.Targets.Select(t => t.Context).OrderBy(t => t.Id).ToList();
        var candidate = issue.Source == "capture" ? evidence.Candidates.FirstOrDefault() : null;
        if (candidate != null && row.Status is "open" or "snoozed")
        {
            foreach (var entry in evidence.Candidates)
            {
                foreach (var match in await repo.MatchesAsync(issue.WorkspaceId, entry.Summary, entry.Key, now, ct))
                {
                    if (items.Any(x => x.Id == match.Id)) continue;
                    if (items.Count >= 5) { comparison = "truncated"; break; }
                    items.Add(match);
                }
                if (items.Count >= 5 && comparison == "truncated") break;
            }
        }
        if (targetId.HasValue && issue.Source != "capture" && !items.Any(x => x.Id == targetId)) throw Invalid();
        if (targetId.HasValue && items.All(x => x.Id != targetId))
        {
            var selected = await repo.ItemAsync(targetId.Value, issue.WorkspaceId, ct);
            if (!Current(selected, now)) throw Conflict();
            items.Add(selected);
        }
        bool Original(Guid id) => issue.Targets.Any(t => t.ContextId == id);
        var target = targetId.HasValue ? items.Single(x => x.Id == targetId) :
            items.Count == 1 && Original(items[0].Id) ? items[0] : null;
        var records = items.Select(t => new ReviewRecord(t.Id, t.Title, t.Content, t.Kind.ToString().ToLowerInvariant(), t.Key,
            t.ValidFrom, t.ValidUntil, t.ExpiresAt, t.Status.ToString(), Current(t, now),
            Original(t.Id) ? issue.Source : t.Id == targetId ? "selected" : "recommended")).ToArray();
        // Older captures can include an unrelated original selected solely by a shared key.
        var unrelated = candidate != null && target != null &&
            CaptureQualityPolicy.DifferentTargets(candidate.Summary, target.Content);
        var needs = unrelated || issue.ConflictOrigin is "unknown" or "sameTurn" || items.Count != 1 || target == null || !Original(target.Id) || comparison != "complete";
        var terminal = row.Status is not ("open" or "snoozed");
        var ambiguous = issue.ConflictOrigin is "unknown" or "sameTurn";
        string? Reason(string name)
        {
            if (terminal) return "closed";
            if (issue.Source == "capture" && evidence.State != "available") return "unavailable";
            if (name is "dismiss" or "snooze") return null;
            if (name == "keep") return issue.Targets.Count == 0 ? "target" : null;
            if (comparison == "unavailable") return "unavailable";
            if (target == null || !Current(target, now) || target.Kind == ContextKind.Observation) return "target";
            if (name == "correct") return null;
            if (unrelated || ambiguous || (issue.Source == "capture" && !Original(target.Id))) return "unknown";
            if (name == "archive") return null;
            if (comparison != "complete") return "truncated";
            if (name == "supplement") return issue.Kind == "conflict" ? "conflict" : null;
            return candidate != null && evidence.Candidates.Length == 1 && candidate.Key == target.Key &&
                candidate.Kind == target.Kind.ToString().ToLowerInvariant() ? null : "incompatible";
        }
        var actions = Actions.Select(a => new ReviewOption(a, Reason(a) == null, Reason(a))).ToArray();
        var revision = await repo.RevisionAsync(issue.WorkspaceId, ct);
        var expiry = evidence.ExpiresAt < now.AddMinutes(5) ? evidence.ExpiresAt.Value : now.AddMinutes(5);
        var token = targetId.HasValue && !terminal ? Lease(TargetHash(issue, records, comparison, targetId, revision, actions), expiry) : null;
        return new(row, issue.Kind, records, evidence, actions, issue.Actions.OrderByDescending(a => a.ActedAt).Select(Result).ToArray(),
            comparison, needs, issue.ConflictOrigin, Obsolete(issue, now), token, now,
            evidence.State == "available" ? (expiry < now.AddSeconds(30) ? expiry : now.AddSeconds(30)) : null);
    }

    private static string TargetHash(ReviewIssue i, ReviewRecord[] records, string comparison, Guid? target, long revision, ReviewOption[] options) =>
        Hash(new { purpose = "target", i.Id, i.Version, i.WorkspaceId, revision, records, comparison, target, options, i.ConflictOrigin, i.CandidateIndices });

    private string Lease(string hash, DateTimeOffset expires) => repo.Seal($"{hash}:{expires.UtcTicks}");

    private void Verify(string? token, string hash, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(token)) throw Invalid();
        var value = repo.Open(token).Split(':');
        if (value.Length != 2 || value[0] != hash || !long.TryParse(value[1], out var end) || now.UtcTicks >= end) throw Conflict();
    }

    /// <summary>Computes effects without persisting the proposed knowledge.</summary>
    public Task<ReviewPreview> PreviewAsync(Guid id, ReviewCommand command, CancellationToken ct) =>
        Manage(async () => (await PrepareAsync(await IssueAsync(id, ct), command, false, ct)).Preview, ct);

    private async Task<(ReviewPreview Preview, ContextItem? Target, ContextItem? Item)> PrepareAsync(
        ReviewIssue issue, ReviewCommand c, bool commit, CancellationToken ct)
    {
        var writing = c.Action is "correct" or "archive" or "adopt" or "supplement";
        if (!Actions.Contains(c.Action) || writing != c.TargetId.HasValue ||
            (c.Action is "correct" or "supplement" ? string.IsNullOrWhiteSpace(c.Content) : c.Content != null) ||
            (c.Action == "snooze" ? c.Days is not (1 or 7) : c.Days != null) ||
            (c.Action == "supplement") != c.CoexistenceConfirmed ||
            !commit && (c.RequestId != null || c.PreviewToken != null)) throw Invalid();
        if (c.Version != issue.Version) throw Conflict();
        var d = await DetailAsync(issue, c.TargetId, ct);
        if (!d.AllowedActions.Any(x => x.Name == c.Action && x.Enabled)) throw Conflict();
        var revision = await repo.RevisionAsync(issue.WorkspaceId, ct);
        var targetHash = TargetHash(issue, d.Targets, d.ComparisonStatus, c.TargetId, revision, d.AllowedActions);
        var now = clock.GetUtcNow();
        if (writing && d.RequiresTargetConfirmation)
        {
            if (!c.TargetConfirmed) throw Invalid();
            Verify(c.TargetToken, targetHash, now);
        }
        else if (c.TargetConfirmed || c.TargetToken != null) throw Invalid();
        var target = c.TargetId is Guid id ? await repo.ItemAsync(id, issue.WorkspaceId, ct) : null;
        var content = c.Action == "adopt" ? d.Evidence.Candidates.Single().Summary : c.Content;
        ContextItem? next = null;
        if (target != null && content != null)
        {
            var add = c.Action == "supplement";
            var command = new SaveContextCommand(issue.Workspace.Slug, add ? ContextKind.Fact : target.Kind, content,
                add ? null : target.Key, add ? null : target.Title, add ? null : JsonSerializer.Deserialize<string[]>(target.TagsJson),
                add ? (short)50 : target.Importance, add ? null : target.Confidence, null,
                VerificationStatus.Explicit, ProvenanceTrust.Asserted, SourceType.User,
                ValidFrom: add ? null : target.ValidFrom, ValidUntil: add ? null : target.ValidUntil, ExpiresAt: add ? null : target.ExpiresAt,
                MetadataJson: add ? "{}" : target.MetadataJson, IsTrustedServer: true);
            next = contexts.PrepareContext(command, issue.WorkspaceId, issue.Workspace.Slug);
            if (Normalize(target.Content) == Normalize(next.Content)) throw Invalid();
            if (add)
            {
                var matches = await repo.MatchesAsync(issue.WorkspaceId, next.Content, null, now, ct);
                if (matches.Length > 20 || matches.Append(target).Any(x => Compare(x.Content, next.Content) != null)) throw Conflict();
            }
            else next.SetSupersedes(target.Id);
        }
        var expires = issue.EvidenceExpiresAt < now.AddMinutes(5) ? issue.EvidenceExpiresAt.Value : now.AddMinutes(5);
        var hash = Hash(new { purpose = "decision", targetHash, d.Evidence, command = Business(c), after = next?.Content });
        // Sign the exact reminder shown to the reviewer, including its UTC timestamp.
        DateTimeOffset? reminder = c.Days.HasValue ? now.AddDays(c.Days.Value) : null;
        if (commit)
        {
            if (string.IsNullOrEmpty(c.PreviewToken)) throw Invalid();
            var proof = repo.Open(c.PreviewToken).Split(':');
            if (proof.Length != 3 || proof[0] != hash || !long.TryParse(proof[1], out var deadline) ||
                clock.GetUtcNow().UtcTicks >= deadline || !long.TryParse(proof[2], out var ticks)) throw Conflict();
            expires = new DateTimeOffset(deadline, TimeSpan.Zero);
            reminder = ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
        var status = c.Action switch { "dismiss" => "dismissed", "snooze" => "snoozed", _ => "resolved" };
        var preview = new ReviewPreview(repo.Seal($"{hash}:{expires.UtcTicks}:{reminder?.UtcTicks ?? 0}"), expires, target?.Content, next?.Content,
            d.Targets.Where(x => x.Id != c.TargetId || c.Action == "supplement").Select(x => x.Id).ToArray(),
            c.Action switch { "adopt" or "correct" => "replace", "archive" => "remove", "supplement" => "add", _ => "none" },
            status, reminder, now, d.AccessValidUntil);
        return (preview, target, next);
    }

    private static string Business(ReviewCommand c) => Hash(c with { RequestId = null, TargetToken = null, PreviewToken = null });

    /// <summary>Replay a previous request before checking expired preview leases. All mutations share one transaction.</summary>
    public Task<ReviewResult> DecideAsync(Guid id, ReviewCommand c, CancellationToken ct) => Manage(async () =>
    {
        if (c.RequestId is not Guid request || request == Guid.Empty) throw Invalid();
        var issue = await IssueAsync(id, ct);
        var digest = Business(c);
        var prior = issue.Actions.SingleOrDefault(x => x.RequestId == request);
        if (prior != null) return prior.CommandHash == digest ? Result(prior) : throw Conflict();
        var (preview, target, next) = await PrepareAsync(issue, c, true, ct);
        var now = clock.GetUtcNow();
        var affected = issue.Targets.Select(t => t.Context).ToList();
        if (target != null) affected.Add(target);
        if (affected.Any(x => !Current(x, now))) throw Conflict();
        // A blocked save can cross a deadline. Check timestamps again without treating our own lifecycle changes as conflicts.
        var deadline = affected.SelectMany(x => new[] { x.ValidUntil, x.ExpiresAt })
            .Append(issue.EvidenceExpiresAt).Append(preview.ExpiresAt).Min();
        if (deadline <= now) throw Conflict();
        if (preview.RetrievalImpact == "replace") target!.MarkSuperseded(now);
        if (c.Action == "archive") target!.MarkArchived(now);
        issue.Version++;
        issue.Status = preview.Status;
        issue.RemindAt = preview.RemindAt;
        issue.ClosedAt = issue.Status == "snoozed" ? null : now;
        var action = new ReviewAction
        {
            Id = Guid.CreateVersion7(),
            IssueId = id,
            RequestId = request,
            CommandHash = digest,
            Action = c.Action,
            Actor = "web",
            ActedAt = now,
            TargetId = c.TargetId,
            ResultContextId = next?.Id,
            ResultStatus = issue.Status,
            ResultVersion = issue.Version,
            RemindAt = issue.RemindAt
        };
        issue.Actions.Add(action);
        await repo.SaveAsync(next, ct);
        if (deadline <= clock.GetUtcNow()) throw Conflict();
        return Result(action);
    }, ct);
}
