using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Reviews;
using ContextDepot.Application.Reviews.Contracts;
using ContextDepot.Application.Reviews.Dtos;
using ContextDepot.Application.Shared.Safety.Contracts;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Domain.Reviews;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using ContextDepot.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Gates temporary evidence separately from management access. Only protected pointers survive the capture transaction.</summary>
public sealed class ReviewCapture(ContextDepotDbContext db, ReviewEvidenceSettings settings, ISessionContentProtector protector,
    ICaptureEvidenceProtector evidence, ISecretDetector secrets, IOptionsMonitor<SessionCaptureOptions> options, TimeProvider clock, ILogger<ReviewCapture> logger)
{
    internal bool Enabled => settings.FingerprintKey is not null;

    internal void Attach(SessionCaptureEvent user, ValidatedExtractionPlan plan, CaptureCandidateOutcome[] outcomes,
        IReadOnlyDictionary<int, string> verdicts, Dictionary<int, ReviewBasis> matches, bool storePlan = false)
    {
        if (!Enabled) return;
        try
        {
            var basis = ReviewPolicy.AttributeCandidates(plan, outcomes, verdicts, matches);
            if (basis.Count == 0 && !(storePlan && options.CurrentValue.AllowActivityEvidence)) return;
            var serialized = storePlan ? CapturePlanCodec.Serialize(plan) : null;
            var hash = serialized == null ? user.ExtractionPlanHash : CapturePlanCodec.Hash(serialized);
            var encrypted = serialized == null ? null : protector.Protect(serialized);
            var payload = protector.Protect(ReviewPolicy.Hash(new { user.Id, ExtractionPlanHash = hash }) + JsonSerializer.Serialize(basis));
            if (storePlan)
            {
                user.EncryptedExtractionPlan = encrypted;
                user.ExtractionPlanHash = hash;
            }
            if (basis.Count > 0) user.ReviewBasis = payload;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogWarning("Skipped optional review attribution after {FailureType}", ex.GetType().Name);
        }
    }

    internal System.Linq.Expressions.Expression<Func<SessionCaptureEvent, bool>> WithinRetention(DateTimeOffset now) =>
        SessionCapturePolicy.WithinRetention(options.CurrentValue, now);

    private DateTimeOffset Deadline(SessionCaptureEvent user) => user.CaptureExpiresAt ?? user.CreatedAt.AddHours(options.CurrentValue.RetentionHours);

    private async Task GuardAsync(Guid key, Guid workspace, CancellationToken ct)
    {
        try { await SessionAccessGuard.EnsureAsync(db, key, workspace, ct); }
        catch (Application.Shared.Exceptions.ContextDepotApplicationException) { throw ReviewPolicy.Missing(); }
    }

    private ReviewCandidate[] Candidates(SessionCaptureEvent user, int[] indices)
    {
        var plan = CapturePlanCodec.Read(protector.Unprotect(user.EncryptedExtractionPlan!), user.ExtractionPlanHash!);
        var raw = protector.Unprotect(user.EncryptedContent!);
        if (CapturePlanCodec.Hash(raw) != user.ContentHash || secrets.Detect(raw).IsSecret) throw new CryptographicException();
        return indices.Select(i =>
        {
            var c = plan.Candidates.Single(x => x.Index == i);
            if (secrets.Detect(c.Summary).IsSecret || secrets.Detect(c.Key).IsSecret || c.Evidence.Any(e =>
                e.Start > raw.Length - e.Length || raw.Substring(e.Start, e.Length) != e.Text || secrets.Detect(e.Text).IsSecret))
                throw new CryptographicException();
            return new ReviewCandidate(i, c.Summary, c.Key, c.Kind, c.Evidence.Select(e => e.Text).ToArray());
        }).ToArray();
    }

    // Bind decisions and pointers to their source. Never persist a second copy of the text.
    // JSONB does not preserve property order or whitespace. Bind typed, persisted fields only.
    private string Binding(SessionCaptureEvent user, CaptureCandidateOutcome[] outcomes) => ReviewPolicy.Hash(new
    {
        user.Id, user.AccessKeyId, user.WorkspaceId, user.ContentHash, user.ExtractionPlanHash, outcomes, settings.FingerprintKey
    });

    private sealed record Diagnosis(Dictionary<int, Dictionary<Guid, string>> Targets, int[] Conflicts, Dictionary<int, Guid>? Reviews = null);

    internal void BindDiagnosis(SessionCaptureEvent user, CaptureCandidateOutcome[] outcomes, Dictionary<int, ReviewBasis> matches,
        IReadOnlyDictionary<int, string>? verdicts = null)
    {
        if (!Enabled || !options.CurrentValue.AllowActivityEvidence || user.ExtractionPlanHash is null || outcomes.Length == 0) return;
        try
        {
            var conflicts = outcomes.Where(x => x.Reason == CaptureReason.Conflict &&
                (x.TurnBlocked || verdicts?.GetValueOrDefault(x.Index) == "conflict")).Select(x => x.Index).ToArray();
            var targets = new Dictionary<int, Dictionary<Guid, string>>();
            foreach (var item in outcomes)
            {
                if (item.TurnBlocked || conflicts.Contains(item.Index) || item.Reason == CaptureReason.SameTurn) continue;
                if (item.Outcome == "created" && db.ContextItems.Local.FirstOrDefault(x => x.Id == item.ContextId) is { } created)
                    targets[item.Index] = new() { [created.Id] = ReviewPolicy.Snapshot(created) };
                else if (matches.TryGetValue(item.Index, out var match) && match.Reason == (item.Reason ?? item.Outcome))
                    targets[item.Index] = match.Targets.Where(x => item.Outcome != "reused" || x.Key == item.ContextId)
                        .Take(5).ToDictionary(x => x.Key, x => x.Value);
            }
            user.DiagnosticBasis = protector.Protect(Binding(user, outcomes) + JsonSerializer.Serialize(new Diagnosis(targets, conflicts)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogWarning("Skipped optional capture diagnosis after {FailureType}", ex.GetType().Name);
        }
    }

    internal (string Summary, string Quote, Dictionary<Guid, string> Targets, int[] Conflicts)? Diagnose(
        SessionCaptureEvent user, CaptureCandidateResult decision)
    {
        if (!Enabled || !options.CurrentValue.AllowActivityEvidence || user.DiagnosticBasis is null ||
            user.ContentPurgedAt != null || user.EncryptedContent == null || user.EncryptedExtractionPlan == null ||
            user.ExtractionPlanHash == null || decision.Reason is CaptureReason.InvalidEvidence or CaptureReason.SafetyRejected)
            return null;
        try
        {
            var payload = protector.Unprotect(user.DiagnosticBasis);
            var outcomes = JsonSerializer.Deserialize<CaptureCandidateOutcome[]>(user.CandidateOutcomesJson, CapturePlanCodec.Json);
            if (outcomes == null || !payload.StartsWith(Binding(user, outcomes), StringComparison.Ordinal)) return null;
            var outcome = outcomes.SingleOrDefault(x => x.Index == decision.Index);
            if (outcome == null) return null;
            if (outcome.Outcome != decision.Outcome || outcome.Reason != decision.Reason) return null;
            var candidate = Candidates(user, [decision.Index]).Single();
            var quote = candidate.Fragments.Where(x => !string.IsNullOrWhiteSpace(x)).MinBy(x => x.Length);
            if (quote is null || quote.Length > 300 || string.IsNullOrWhiteSpace(candidate.Summary)) return null;
            var diagnosis = JsonSerializer.Deserialize<Diagnosis>(payload[64..])!;
            var others = diagnosis.Conflicts.Contains(decision.Index)
                ? diagnosis.Conflicts.Where(i => i != decision.Index).ToArray() : [];
            return (candidate.Summary, quote, diagnosis.Targets.GetValueOrDefault(decision.Index) ?? [], others);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or InvalidOperationException or FormatException)
        {
            logger.LogWarning("Capture evidence validation failed with {FailureType}", ex.GetType().Name);
            return null;
        }
    }

    internal async Task<bool> HasEvidenceAccessAsync(CancellationToken ct)
    {
        var key = settings.FingerprintKey;
        if (key == null || !options.CurrentValue.AllowActivityEvidence) return false;
        var grants = await db.ApplicationSettings.AsNoTracking()
            .Where(x => x.Key == AgentSessionSettingsRepository.ActivityEvidenceKey || x.Key == ReviewEvidenceSettings.EnabledKey ||
                x.Key == ReviewEvidenceSettings.SecretKey || x.Key == AgentSessionSettingsRepository.EnabledKey)
            .ToDictionaryAsync(x => x.Key, x => x.ValueJson, ct);
        return grants.GetValueOrDefault(AgentSessionSettingsRepository.EnabledKey) == "true" &&
            grants.GetValueOrDefault(AgentSessionSettingsRepository.ActivityEvidenceKey) == "true" &&
            grants.GetValueOrDefault(ReviewEvidenceSettings.EnabledKey) == "true" &&
            settings.Keys.ReadKey(grants.GetValueOrDefault(ReviewEvidenceSettings.SecretKey)) == key;
    }

    internal bool SafeContent(string content) => !secrets.Detect(content).IsSecret;

    internal async Task<ReviewEvidence> ReadAsync(ReviewIssue issue, DateTimeOffset now, CancellationToken ct)
    {
        if (!Enabled)
        {
            if (issue.Source == "capture") throw ReviewPolicy.Missing();
            return new("none", []);
        }
        try
        {
            if (issue.Source != "capture")
            {
                var ids = issue.Targets.Select(t => t.ContextId).ToArray();
                var saved = await db.ContextCaptureEvidence.Where(e => ids.Contains(e.ContextId) && e.WorkspaceId == issue.WorkspaceId &&
                    db.WorkspaceAccessGrants.Any(g => g.WorkspaceId == e.WorkspaceId && g.AccessKeyId == e.AccessKeyId &&
                        g.AccessKey!.RevokedAt == null)).ToArrayAsync(ct);
                var list = new List<ReviewCandidate>();
                foreach (var s in saved.OrderBy(x => x.ContextId))
                {
                    await GuardAsync(s.AccessKeyId, issue.WorkspaceId, ct);
                    var raw = evidence.Unprotect(s.EncryptedFragments);
                    if (CapturePlanCodec.Hash(raw) != s.FragmentsHash) throw new CryptographicException();
                    var parts = JsonSerializer.Deserialize<EvidenceFragment[]>(raw, CapturePlanCodec.Json)!;
                    if (parts.Any(p => secrets.Detect(p.Text).IsSecret)) throw new CryptographicException();
                    list.Add(new(s.CandidateIndex, "", s.ContextId.ToString(), "saved", parts.Select(p => p.Text).ToArray()));
                }
                return new(list.Count == 0 ? "none" : "available", list.ToArray());
            }
            if (issue.EvidenceExpiresAt <= now || issue.UserEventId == null) return new("expired", []);
            var user = await db.SessionCaptureEvents.SingleOrDefaultAsync(x => x.Id == issue.UserEventId &&
                x.WorkspaceId == issue.WorkspaceId && x.AccessKeyId == issue.SourceAccessKeyId && x.Status == "completed" && x.Phase == "user", ct) ?? throw ReviewPolicy.Missing();
            await GuardAsync(user.AccessKeyId, issue.WorkspaceId, ct);
            if (user.EncryptedContent == null || user.EncryptedExtractionPlan == null || Deadline(user) <= clock.GetUtcNow())
                return new("expired", []);
            return new("available", Candidates(user, issue.CandidateIndices!), Deadline(user));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or InvalidOperationException)
        {
            return new("unavailable", []);
        }
    }

    internal async IAsyncEnumerable<ReviewIssue> PendingAsync(SessionCaptureEvent user,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct, int? selected = null)
    {
        var id = user.Id;
        var now = clock.GetUtcNow();
        var fingerprintKey = settings.FingerprintKey;
        if (user.ReviewCheckedAt != null || user.ReviewBasis == null || Deadline(user) <= now || fingerprintKey is null) yield break;
        await GuardAsync(user.AccessKeyId, user.WorkspaceId, ct);
        var payload = protector.Unprotect(user.ReviewBasis);
        if (!payload.StartsWith(ReviewPolicy.Hash(new { user.Id, user.ExtractionPlanHash }), StringComparison.Ordinal)) throw new CryptographicException();
        var entries = JsonSerializer.Deserialize<ReviewBasis[]>(payload[64..])!;
        foreach (var group in entries.GroupBy(x => x.Group ?? x.Index))
        {
            var first = group.First();
            var origin = ReviewPolicy.GroupOrigin(group);
            var indices = group.Select(x => x.Index).Order().ToArray();
            if (selected.HasValue && !indices.Contains(selected.Value)) continue;
            var candidates = Candidates(user, indices);
            var snapshots = group.SelectMany(x => x.Targets).DistinctBy(x => x.Key).Take(6).ToArray();
            var ids = snapshots.Select(x => x.Key).ToArray();
            var items = await db.ContextItems.Where(x => ids.Contains(x.Id) && x.WorkspaceId == user.WorkspaceId).ToArrayAsync(ct);
            if (items.Length != ids.Length || items.Any(x => !ReviewPolicy.Current(x, now) ||
                snapshots.Single(s => s.Key == x.Id).Value != ReviewPolicy.Snapshot(x))) continue;
            var data = ReviewPolicy.Hash(new
            {
                user.AccessKeyId,
                origin,
                values = candidates.Select(x =>
                ReviewPolicy.Hash(new { x.Kind, x.Key, x.Summary, x.Fragments })).Order()
            });
            var fingerprint = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(fingerprintKey), Encoding.UTF8.GetBytes(data)));
            var issue = ReviewPolicy.Create(user.WorkspaceId, "capture", first.Reason, items.OrderBy(x => x.Id).Take(5), now, fingerprint);
            issue.ConflictOrigin = origin;
            issue.SourceAccessKeyId = user.AccessKeyId;
            issue.UserEventId = id;
            issue.CandidateIndices = indices;
            issue.EvidenceExpiresAt = Deadline(user);
            issue.ComparisonStatus = ReviewPolicy.ComparisonStatus(group, items.Length);
            yield return issue;
        }
    }

    internal Guid? LinkedIssue(SessionCaptureEvent user, int index)
    {
        if (user.DiagnosticBasis == null) return null;
        var payload = protector.Unprotect(user.DiagnosticBasis);
        var links = JsonSerializer.Deserialize<Diagnosis>(payload[64..])?.Reviews;
        return links != null && links.TryGetValue(index, out var id) ? id : null;
    }

    internal void BindIssue(SessionCaptureEvent user, int[] indices, Guid id)
    {
        if (user.DiagnosticBasis == null) return;
        try
        {
            var payload = protector.Unprotect(user.DiagnosticBasis);
            var diagnosis = JsonSerializer.Deserialize<Diagnosis>(payload[64..])!;
            var references = diagnosis.Reviews ?? [];
            foreach (var index in indices) references[index] = id;
            user.DiagnosticBasis = protector.Protect(payload[..64] + JsonSerializer.Serialize(diagnosis with { Reviews = references }));
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or ArgumentException)
        {
            logger.LogWarning("Could not bind optional activity review metadata.");
        }
    }

    // Leave every unconfirmed group available for background discovery.
    internal void CompleteDiscovery(SessionCaptureEvent user, int[]? consumed)
    {
        if (consumed != null)
        {
            var payload = protector.Unprotect(user.ReviewBasis!);
            var remaining = JsonSerializer.Deserialize<ReviewBasis[]>(payload[64..])!.Where(x => !consumed.Contains(x.Index)).ToArray();
            if (remaining.Length > 0)
            {
                user.ReviewBasis = protector.Protect(payload[..64] + JsonSerializer.Serialize(remaining));
                return;
            }
        }
        user.ReviewCheckedAt = clock.GetUtcNow();
        user.ReviewBasis = null;
    }

    internal async Task<ReviewReported?> DiscoverAsync(Guid id, IReviewRepository repository, CancellationToken ct, int? selected = null)
    {
        var user = (await SessionCaptureLocks.LockTurnAsync(db, id, id, ct)).Single();
        if (user.ReviewCheckedAt != null || user.ReviewBasis == null || !Enabled || Deadline(user) <= clock.GetUtcNow()) return null;
        ReviewReported? result = null;
        int[] consumed = [];
        await foreach (var issue in PendingAsync(user, ct, selected))
        {
            result = await repository.InsertAsync(issue, ct);
            consumed = issue.CandidateIndices!;
            BindIssue(user, consumed, result.Id);
        }
        if (selected.HasValue && result == null) throw ReviewPolicy.Conflict();
        CompleteDiscovery(user, selected.HasValue ? consumed : null);
        return result;
    }
}
