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
            if (basis.Count == 0) return;
            var serialized = storePlan ? CapturePlanCodec.Serialize(plan) : null;
            var hash = serialized == null ? user.ExtractionPlanHash : CapturePlanCodec.Hash(serialized);
            var encrypted = serialized == null ? null : protector.Protect(serialized);
            var payload = protector.Protect(ReviewPolicy.Hash(new { user.Id, ExtractionPlanHash = hash }) + JsonSerializer.Serialize(basis));
            if (storePlan)
            {
                user.EncryptedExtractionPlan = encrypted;
                user.ExtractionPlanHash = hash;
            }
            user.ReviewBasis = payload;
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
        if (CapturePlanCodec.Hash(raw) != user.ContentHash) throw new CryptographicException();
        return indices.Select(i =>
        {
            var c = plan.Candidates.Single(x => x.Index == i);
            if (secrets.Detect(c.Summary).IsSecret || secrets.Detect(c.Key).IsSecret || c.Evidence.Any(e =>
                e.Start > raw.Length - e.Length || raw.Substring(e.Start, e.Length) != e.Text || secrets.Detect(e.Text).IsSecret))
                throw new CryptographicException();
            return new ReviewCandidate(i, c.Summary, c.Key, c.Kind, c.Evidence.Select(e => e.Text).ToArray());
        }).ToArray();
    }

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

    internal async Task DiscoverAsync(Guid id, IReviewRepository repository, CancellationToken ct)
    {
        var user = await db.SessionCaptureEvents.SingleAsync(x => x.Id == id, ct);
        var now = clock.GetUtcNow();
        var fingerprintKey = settings.FingerprintKey;
        if (user.ReviewCheckedAt != null || user.ReviewBasis == null || Deadline(user) <= now || fingerprintKey is null) return;
        await GuardAsync(user.AccessKeyId, user.WorkspaceId, ct);
        var payload = protector.Unprotect(user.ReviewBasis);
        if (!payload.StartsWith(ReviewPolicy.Hash(new { user.Id, user.ExtractionPlanHash }), StringComparison.Ordinal)) throw new CryptographicException();
        var entries = JsonSerializer.Deserialize<ReviewBasis[]>(payload[64..])!;
        foreach (var group in entries.GroupBy(x => x.Group ?? x.Index))
        {
            var first = group.First();
            var origin = ReviewPolicy.GroupOrigin(group);
            var indices = group.Select(x => x.Index).Order().ToArray();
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
            await repository.InsertAsync(issue, ct);
        }
        user.ReviewCheckedAt = now;
        user.ReviewBasis = null;
    }
}
