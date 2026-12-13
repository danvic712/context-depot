using System.Data;
using System.Security.Cryptography;
using ContextDepot.Application.Reviews;
using ContextDepot.Application.Reviews.Contracts;
using ContextDepot.Application.Reviews.Dtos;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Domain.Reviews;
using ContextDepot.Infrastructure.AgentSessions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static ContextDepot.Application.Reviews.ReviewPolicy;

namespace ContextDepot.Infrastructure.Repositories;

/// <summary>Serializes review decisions against knowledge writes and replays concurrent duplicates.</summary>
internal sealed class ReviewRepository(ContextDepotDbContext db, IDataProtectionProvider provider,
    ReviewCapture capture, TimeProvider clock) : IReviewRepository
{
    private readonly IDataProtector tokens = provider.CreateProtector("ContextDepot.Web.Review.v1");
    public string Seal(string value) => tokens.Protect(value);
    public string Open(string token)
    {
        try { return tokens.Unprotect(token); }
        catch (CryptographicException) { throw Invalid(); }
    }

    public async Task<T> AtomicAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            try
            {
                var result = await action();
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return result;
            }
            catch (Exception e) when (e is DbUpdateConcurrencyException ||
                e.GetBaseException() is PostgresException { SqlState: "40001" or "23505" or "40P01" })
            {
                db.ChangeTracker.Clear();
                if (attempt >= 1) throw Conflict();
            }
        }
    }

    public async Task<long> RevisionAsync(Guid workspace, CancellationToken ct) =>
        await db.Workspaces.Where(x => x.Id == workspace).Select(x => (long?)EF.Property<long>(x, "KnowledgeRevision"))
            .SingleOrDefaultAsync(ct) ?? throw Missing();

    public async Task<ContextItem> ItemAsync(Guid id, Guid? workspace, CancellationToken ct) =>
        await db.ContextItems.SingleOrDefaultAsync(x => x.Id == id && (workspace == null || x.WorkspaceId == workspace), ct) ?? throw Missing();

    public Task<ContextItem[]> BatchAsync(Guid workspace, Guid? after, DateTimeOffset now, CancellationToken ct) =>
        db.ContextItems.Where(x => x.WorkspaceId == workspace && x.Status == ContextStatus.Active &&
            (x.ValidFrom == null || x.ValidFrom <= now) && (x.ValidUntil == null || x.ValidUntil > now) &&
            (x.ExpiresAt == null || x.ExpiresAt > now) && x.Id.CompareTo(after.GetValueOrDefault()) > 0)
            .OrderBy(x => x.Id).Take(51).ToArrayAsync(ct);

    public Task<ContextItem[]> MatchesAsync(Guid workspace, string text, string? candidateKey, DateTimeOffset now, CancellationToken ct)
    {
        var terms = CaptureTerms.Split(text);
        var key = candidateKey ?? "";
        var normalized = Normalize(text);
        return db.ContextItems.FromSqlInterpolated($"""
            SELECT c.* FROM public.context_items c
            WHERE workspace_id={workspace} AND status='Active'
              AND (valid_from IS NULL OR valid_from <= {now}) AND (valid_until IS NULL OR valid_until > {now})
              AND (expires_at IS NULL OR expires_at > {now})
              AND (key = {key} OR capture_text && {terms}::text[] OR normalize(trim(regexp_replace(content,'[[:space:]]+',' ','g')))={normalized})
            ORDER BY coalesce(key = {key},false) DESC, (normalize(trim(regexp_replace(content,'[[:space:]]+',' ','g')))={normalized}) DESC,
                (SELECT count(*) FROM unnest(capture_text) AS term WHERE term=ANY({terms}::text[])) DESC, id LIMIT 21
            """).ToArrayAsync(ct);
    }

    private IQueryable<ReviewIssue> Visible(ReviewFilter f)
    {
        var q = db.Set<ReviewIssue>().AsQueryable();
        if (f.WorkspaceId.HasValue) q = q.Where(x => x.WorkspaceId == f.WorkspaceId);
        if (f.ContextId.HasValue) q = q.Where(x => x.Targets.Any(t => t.ContextId == f.ContextId));
        if (f.Kind != null) q = q.Where(x => x.Kind == f.Kind);
        if (f.Priority != null) q = q.Where(x => x.Priority == f.Priority);
        var enabled = capture.Enabled;
        // The event pointer is cleared on expiry. Keep the grant boundary on redacted history.
        q = q.Where(x => x.Source != "capture" || (enabled && db.WorkspaceAccessGrants.Any(g =>
            g.WorkspaceId == x.WorkspaceId && g.AccessKeyId == x.SourceAccessKeyId && g.AccessKey!.RevokedAt == null)));
        return q;
    }

    public Task<ReviewIssue?> FindAsync(Guid id, CancellationToken ct) =>
        Visible(new()).Include(x => x.Actions).Include(x => x.Workspace)
            .Include(x => x.Targets).ThenInclude(x => x.Context).AsSplitQuery().SingleOrDefaultAsync(x => x.Id == id, ct);

    // Knowledge versions are immutable. Lifecycle and validity changes take effect before cleanup.
    internal IQueryable<ReviewIssue> Filtered(ReviewFilter f, DateTimeOffset now)
    {
        var q = Visible(f).AsNoTracking();
        if (f.Source != null) q = q.Where(x => x.Source == f.Source);
        if (f.CreatedDays is int days)
        {
            var since = now.AddDays(-days);
            q = q.Where(x => x.CreatedAt >= since);
        }
        var cutoff = now.AddDays(1);
        q = f.Expiry switch
        {
            "expiring" => q.Where(x => x.EvidenceExpiresAt > now && x.EvidenceExpiresAt <= cutoff),
            "expired" => q.Where(x => x.EvidenceExpiresAt <= now),
            "none" => q.Where(x => x.EvidenceExpiresAt == null),
            _ => q
        };
        q = f.Targets switch
        {
            "none" => q.Where(x => !x.Targets.Any()),
            "single" => q.Where(x => x.Targets.Count == 1),
            "multiple" => q.Where(x => x.Targets.Count > 1),
            _ => q
        };
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var pattern = "%" + f.Q.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            q = q.Where(x => EF.Functions.ILike(x.Workspace.Name, pattern, "\\") ||
                x.Targets.Any(t => (t.Context.Title != null && EF.Functions.ILike(t.Context.Title, pattern, "\\")) ||
                    (t.Context.Key != null && EF.Functions.ILike(t.Context.Key, pattern, "\\"))));
        }
        if (f.Status is "resolved" or "dismissed") return q.Where(x => x.Status == f.Status);
        if (f.Status != "closed") q = q.Where(x => x.Status != "resolved" && x.Status != "dismissed");
        var closed = f.Status is "closed" or "obsolete";
        q = q.Where(x => closed == ((x.Status != "open" && x.Status != "snoozed") ||
            (x.EvidenceExpiresAt != null && x.EvidenceExpiresAt <= now) ||
            x.Targets.Any(t => t.Context.Status != ContextStatus.Active ||
                t.Context.ValidFrom > now || t.Context.ValidUntil <= now || t.Context.ExpiresAt <= now)));
        if (closed) return q;
        return f.Status == "snoozed" ? q.Where(x => x.Status == "snoozed" && x.RemindAt > now) :
            q.Where(x => x.Status == "open" || x.RemindAt <= now);
    }

    public async Task<ReviewSummary> CountsAsync(ReviewFilter f, DateTimeOffset now, CancellationToken ct)
    {
        var cutoff = now.AddDays(1);
        var counts = await Filtered(f, now).GroupBy(x => x.WorkspaceId)
            .Select(g => new { g.Key, Total = g.Count(), High = g.Count(i => i.Priority == "high"),
                Expiring = g.Count(i => i.EvidenceExpiresAt <= cutoff) }).ToArrayAsync(ct);
        return new(counts.Sum(x => x.Total), counts.Sum(x => x.High), counts.Sum(x => x.Expiring), [],
            counts.Select(x => new ReviewCount(x.Key, x.Total)).ToArray());
    }

    public Task<ReviewIssue[]> PageAsync(ReviewFilter f, DateTimeOffset now, int skip, int take, CancellationToken ct) =>
        Filtered(f, now).OrderByDescending(x => x.Priority == "high").ThenBy(x => x.EvidenceExpiresAt == null)
            .ThenBy(x => x.EvidenceExpiresAt).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id).Skip(skip).Take(take)
            .Include(x => x.Workspace).Include(x => x.Targets).ThenInclude(x => x.Context)
            .AsSplitQuery().ToArrayAsync(ct);

    public async Task<Dictionary<Guid, ContextItem[]>> ScanMatchesAsync(Guid workspace, Guid[] ids, DateTimeOffset now, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        // LATERAL bounds each left record independently. Load each matching entity only once.
        var pairs = await ScanPairs(workspace, ids, now).ToArrayAsync(ct);
        var rightIds = pairs.Select(x => x.RightId).Distinct().ToArray();
        var items = await db.ContextItems.Where(x => x.WorkspaceId == workspace && rightIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct);
        return pairs.GroupBy(x => x.LeftId).ToDictionary(g => g.Key, g => g.Select(x => items[x.RightId]).ToArray());
    }

    internal IQueryable<ReviewMatchPair> ScanPairs(Guid workspace, Guid[] ids, DateTimeOffset now) =>
        db.Database.SqlQuery<ReviewMatchPair>($"""
            SELECT a.id AS "LeftId", ranked.id AS "RightId"
            FROM public.context_items a
            CROSS JOIN LATERAL (
                SELECT b.id, normalized.body = normalized.original AS identical,
                    (SELECT count(*) FROM unnest(b.capture_text) AS term WHERE term = ANY(a.capture_text)) AS hits
                FROM public.context_items b
                CROSS JOIN LATERAL (SELECT normalize(trim(regexp_replace(b.content,'[[:space:]]+',' ','g'))) AS body,
                    normalize(trim(regexp_replace(a.content,'[[:space:]]+',' ','g'))) AS original) normalized
                WHERE b.workspace_id = a.workspace_id AND b.kind = a.kind AND b.id > a.id AND b.status = 'Active'
                  AND (b.valid_from IS NULL OR b.valid_from <= {now}) AND (b.valid_until IS NULL OR b.valid_until > {now})
                  AND (b.expires_at IS NULL OR b.expires_at > {now})
                  AND (a.capture_text && b.capture_text OR normalized.body = normalized.original)
                ORDER BY identical DESC, hits DESC, b.id LIMIT 21
            ) ranked
            WHERE a.workspace_id = {workspace} AND a.id = ANY({ids})
            ORDER BY a.id, ranked.identical DESC, ranked.hits DESC, ranked.id
            """);

    public async Task<int> InsertScanAsync(Guid workspace, ReviewIssue[] issues, CancellationToken ct)
    {
        if (issues.Length == 0) return 0;
        var fingerprints = issues.Select(i => i.Fingerprint).ToArray();
        var set = db.Set<ReviewIssue>();
        var seen = await set.Where(x => x.WorkspaceId == workspace && fingerprints.Contains(x.Fingerprint))
            .Select(x => x.Fingerprint).ToHashSetAsync(ct);
        var pending = issues.Where(x => seen.Add(x.Fingerprint)).ToArray();
        set.AddRange(pending);
        return pending.Length;
    }

    public async Task<ReviewReported> InsertAsync(ReviewIssue issue, CancellationToken ct)
    {
        var set = db.Set<ReviewIssue>();
        var old = set.Local.FirstOrDefault(x => x.Fingerprint == issue.Fingerprint && x.WorkspaceId == issue.WorkspaceId)
            ?? await set.Include(x => x.Targets).ThenInclude(x => x.Context).SingleOrDefaultAsync(x =>
                x.WorkspaceId == issue.WorkspaceId && x.Fingerprint == issue.Fingerprint, ct);
        if (old == null)
        {
            set.Add(issue);
            return new(issue.Id, "open", true);
        }
        ReopenIfExpired(old, issue, clock.GetUtcNow());
        return new(old.Id, Status(old, clock.GetUtcNow()), false);
    }

    public Task<ReviewEvidence> EvidenceAsync(ReviewIssue issue, DateTimeOffset now, CancellationToken ct) =>
        capture.ReadAsync(issue, now, ct);

    public async Task SaveAsync(ContextItem? item, CancellationToken ct)
    {
        // Flush the old active key before inserting its replacement. Both saves use the same transaction.
        if (item?.Key != null && item.SupersedesId != null) await db.SaveChangesAsync(ct);
        if (item != null) db.ContextItems.Add(item);
        await db.SaveChangesAsync(ct);
    }
}
