using System.Data;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.Reviews;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.Telemetry;
using ContextDepot.Infrastructure.ActivityRecords;
using ContextDepot.Infrastructure.AgentSessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContextDepot.Infrastructure.Repositories;

/// <summary>Projects live turns and archived results through the same current-key and workspace grants.</summary>
internal sealed partial class CaptureActivityRepository(ContextDepotDbContext db, CaptureLinks links, ReviewCapture reviews,
    IOptionsMonitor<SessionCaptureOptions> options, ContextDepot.Application.Reviews.Contracts.IReviewRepository reviewRepository,
    ContextDepot.Application.AgentSessions.Contracts.ISessionContentProtector contentProtector,
    ContextDepot.Application.Shared.Safety.Contracts.ISecretDetector secretDetector) : ICaptureActivityRepository
{
    private readonly CaptureActivityTimeline timeline = new(db, links);

    private static ContextDepotApplicationException Missing() => new(ApplicationErrorCodes.AgentCallNotFound);

    private Task<T> Snapshot<T>(Func<DateTimeOffset, SessionCaptureOptions, Task<T>> query, CancellationToken ct,
        IsolationLevel isolation = IsolationLevel.RepeatableRead) =>
        WithDatabaseErrors(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(isolation, ct);
            var value = await query(await SessionCaptureLocks.NowAsync(db, ct), options.CurrentValue);
            await tx.CommitAsync(ct);
            return value;
        }, ct);

    internal static async Task<T> WithDatabaseErrors<T>(Func<Task<T>> action, CancellationToken ct)
    {
        try { return await action(); }
        catch (Exception ex) when (ex is System.Data.Common.DbException or TimeoutException ||
            ex is DbUpdateException { InnerException: System.Data.Common.DbException or TimeoutException })
        {
            ct.ThrowIfCancellationRequested();
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DatabaseUnavailable);
        }
    }

    public Task<CaptureActivityDetail> CallAsync(SpanIdentity identity, CancellationToken ct) =>
        Snapshot<CaptureActivityDetail>(async (now, settings) =>
        {
            var call = await (from c in db.Set<ActivitySpanRead>()
                join s in db.Spans on new { c.TraceId, c.SpanId } equals new { s.TraceId, s.SpanId }
                where c.TraceId == identity.TraceId && c.SpanId == identity.SpanId && c.ToolName == "session_capture"
                select new { c.AccessKeyId, s.Attributes }).SingleOrDefaultAsync(ct) ?? throw Missing();
            var evt = await db.SpanEvents.AsNoTracking().SingleOrDefaultAsync(e => e.TraceId == identity.TraceId &&
                e.SpanId == identity.SpanId && e.EventIndex == 0, ct);
            var key = call.AccessKeyId;
            if (!await db.AccessKeys.AnyAsync(k => k.Id == key && k.RevokedAt == null, ct))
                return new(now, "unavailable");
            CaptureConclusion? result = null;
            if (evt?.Name == CaptureLinks.Final)
            {
                var saved = CaptureLinks.ReadSnapshot(evt.Attributes);
                if (saved is null || saved.Scope switch
                    {
                        "unbound" => saved.WorkspaceId != null,
                        "bound" => saved.WorkspaceId is not Guid ws ||
                            !await db.WorkspaceAccessGrants.AnyAsync(g => g.AccessKeyId == key && g.WorkspaceId == ws, ct) ||
                            !await db.Workspaces.AnyAsync(w => w.Id == ws, ct),
                        _ => true
                    }) return new(now, "unavailable");
                result = saved.Result;
            }
            var fallback = result != null ? new CaptureActivityDetail(now, "final", result)
                : new CaptureActivityDetail(now, settings.Enabled ? "unavailable" : "disabled");
            if (!settings.Enabled) return fallback;
            var anchor = links.ReadReference(identity, call.Attributes, now);
            if (anchor == null || anchor.Key != key) return fallback;
            var row = await CaptureRows.Query(db, now, settings.RetentionHours, anchor).SingleOrDefaultAsync(ct);
            if (row == null) return fallback;
            var locator = Locator(row, now);
            var turn = (await timeline.ViewsAsync([row], now, null, ct)).Single();
            return new(now, result == null ? "linked" : "final", result ?? turn.Result,
                links.Seal(CaptureLinks.Session, locator), turn.TurnRef, turn);
        }, ct);

    public Task<CaptureActivityPage<CaptureSessionView>> SessionsAsync(CaptureSessionQuery query, ActivityDateRange dates, CancellationToken ct) =>
        Snapshot<CaptureActivityPage<CaptureSessionView>>(async (now, settings) =>
        {
            var zone = dates.TimeZone ?? TimeZoneInfo.Utc;
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
            var window = (dates with { FromDay = dates.FromDay ?? today }).Resolve(now);
            var hours = settings.RetentionHours;
            if (!settings.Enabled) return new(now, false, today, hours);
            var rows = CaptureRows.Query(db, now, hours).Where(x => x.Received >= window.From && x.Received < window.To);
            if (query.Source != null) rows = rows.Where(x => x.Source == query.Source);
            if (query.AccessKeyId.HasValue) rows = rows.Where(x => x.KeyId == query.AccessKeyId);
            if (query.WorkspaceId.HasValue) rows = rows.Where(x => x.WorkspaceId == query.WorkspaceId);
            if (query.UnboundOnly) rows = rows.Where(x => x.WorkspaceId == null);
            var groups = CaptureQualityQuery.Groups(rows, query.Result, query.Reason);
            var total = await groups.LongCountAsync(ct);
            var page = await groups.OrderByDescending(x => x.Last).ThenByDescending(x => x.Anchor)
                .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToArrayAsync(ct);
            var items = await Summaries(rows, page, now, window.From, window.To, query.Result, zone.Id, ct,
                query.WorkspaceId, query.UnboundOnly, query.Reason);
            CaptureOverview? overview = null;
            if (query.IncludeOverview)
            {
                var transaction = db.Database.CurrentTransaction!;
                await transaction.CreateSavepointAsync("quality", ct);
                try
                {
                    overview = await CaptureQualityQuery.OverviewAsync(rows, ct);
                    if (!query.WorkspaceId.HasValue && !query.UnboundOnly)
                    {
                        var routing = await rows.Where(x => x.InitialRouting != null && x.Status != "protected")
                            .GroupBy(x => 1).Select(g => new WorkspaceRoutingCounts(g.Count(),
                                g.Count(x => x.InitialRouting == "resolved"), g.Count(x => x.WorkspaceId != null),
                                g.Count(x => x.Status == "awaitingWorkspace"),
                                g.Count(x => (x.RecoveryAction == "assign" || x.RecoveryAction == "retry" || x.RecoveryAction == "clarified") && x.Routing == "promoted"),
                                g.Count(x => (x.RecoveryAction == "retry" || x.RecoveryAction == "assign" || x.RecoveryAction == "clarified") &&
                                    (x.Routing == "promoted" || !x.Waiting)))).SingleOrDefaultAsync(ct);
                        overview = overview with { Routing = routing };
                    }
                }
                catch (Exception ex) when (!ct.IsCancellationRequested && ex is System.Data.Common.DbException or TimeoutException)
                {
                    // Recover the authorized page in this snapshot without carrying over stale totals.
                    await transaction.RollbackToSavepointAsync("quality", ct);
                }
            }
            var matched = overview != null && query.Result == null && query.Reason.Length == 0 ? overview.TurnCount :
                await CaptureQualityQuery.Matches(rows, query.Result, query.Reason).CountAsync(ct);
            return new(now, true, today, hours, new(items, total, query.Page, query.PageSize),
                QualityVersion: 1, Overview: overview, MatchedTurnCount: matched);
        }, ct);

    private async Task<CaptureSessionView[]> Summaries(IQueryable<CaptureReadRow> rows, CaptureSessionGroup[] groups,
        DateTimeOffset now, DateTimeOffset? from, DateTimeOffset? to, string? filter, string? zone, CancellationToken ct,
        Guid? workspace, bool unbound, string[] reasons)
    {
        if (groups.Length == 0) return [];
        var ids = groups.Select(g => g.GroupId).ToArray();
        var counts = await rows.Where(x => ids.Contains(x.GroupId)).GroupBy(x => new { x.GroupId, x.Status })
            .Select(g => new { g.Key.GroupId, g.Key.Status, Count = g.Count() }).ToArrayAsync(ct);
        var filtered = filter != null || reasons.Length != 0;
        var matches = filtered
            ? await CaptureQualityQuery.Matches(rows.Where(x => ids.Contains(x.GroupId)),
                    filter == CaptureResultFilter.NoCreated ? null : filter, reasons)
                .GroupBy(x => x.GroupId).Select(g => new { Id = g.Key, Count = g.Count(),
                    Focus = g.OrderByDescending(x => x.Received).ThenByDescending(x => x.Id).Select(x => x.Id).First() })
                .ToDictionaryAsync(x => x.Id, ct)
            : groups.ToDictionary(g => g.GroupId, g => new { Id = g.GroupId, Count = g.Total, Focus = Guid.Parse(g.Anchor) });
        var anchors = groups.Select(g => Guid.Parse(g.Anchor)).ToArray();
        var focusIds = matches.Values.Select(x => x.Focus).ToArray();
        var positions = await rows.Where(x => anchors.Contains(x.Id) || focusIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct);
        return groups.Select(g =>
        {
            var a = positions[Guid.Parse(g.Anchor)];
            var locator = new CaptureLocator(Guid.Parse(g.Key), a.Id, a.RouteId.HasValue,
                Deadline(a.Expires, now), from, to, filter, zone, Workspace: workspace, Unbound: unbound, Reasons: reasons);
            var match = matches[g.GroupId];
            var focus = positions[match.Focus];
            return new CaptureSessionView(links.Seal(CaptureLinks.Session, locator), g.Last, g.Source,
                g.Workspaces == 1 ? g.Label : null, g.Workspaces, g.Unbound, g.Total, g.Created, g.Reused, g.Excluded,
                counts.Where(x => x.GroupId == g.GroupId).ToDictionary(x => x.Status, x => x.Count),
                g.Total == 1 ? a.Conclusion().Reason : null, match.Count,
                !filtered ? null : links.Seal(CaptureLinks.Turn, Locator(focus, now, locator)));
        }).ToArray();
    }

    public Task<CaptureActivityPage<CaptureTurnView>> TurnsAsync(CaptureTurnsQuery query, CancellationToken ct) =>
        Snapshot<CaptureActivityPage<CaptureTurnView>>(async (now, settings) =>
        {
            var a = links.Read(CaptureLinks.Session, query.SessionRef, now) ?? throw Missing();
            var hours = settings.RetentionHours;
            var zone = a.Zone == null ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(a.Zone);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
            if (!settings.Enabled) return new(now, false, today, hours);
            var anchor = await CaptureRows.Query(db, now, hours, a).SingleOrDefaultAsync(ct) ?? throw Missing();
            var rows = CaptureSessionGroup.InScope(CaptureRows.Query(db, now, hours), anchor.GroupId, a);
            if (Outside(anchor, a)) throw Missing();
            var group = await CaptureQualityQuery.Groups(rows, a.Filter, a.Reasons ?? []).SingleOrDefaultAsync(ct) ?? throw Missing();
            var summary = (await Summaries(rows, [group], now, a.From, a.To, a.Filter, a.Zone, ct, a.Workspace, a.Unbound, a.Reasons ?? [])).Single();
            int? index = null;
            var page = query.Page;
            if (query.FocusTurnRef is not null)
            {
                var focus = links.Read(CaptureLinks.Turn, query.FocusTurnRef, now) ?? throw Missing();
                var target = await CaptureRows.Query(db, now, hours, focus).SingleOrDefaultAsync(ct) ?? throw Missing();
                if (Outside(target, a) || target.GroupId != anchor.GroupId || target.Received < a.From || target.Received >= a.To) throw Missing();
                var position = await rows.CountAsync(x => x.Received > target.Received ||
                    x.Received == target.Received && x.Id.CompareTo(target.Id) > 0, ct);
                page = position / query.PageSize + 1;
                index = position % query.PageSize;
            }
            var items = await rows.OrderByDescending(x => x.Received).ThenByDescending(x => x.Id)
                .Skip((page - 1) * query.PageSize).Take(query.PageSize).ToArrayAsync(ct);
            return new(now, true, today, hours, new(await timeline.ViewsAsync(items, now, a, ct),
                group.Total, page, query.PageSize), summary, index);
        }, ct);

    public Task<CaptureActivityDetail> TurnAsync(string reference, CancellationToken ct) =>
        Snapshot<CaptureActivityDetail>(async (now, settings) =>
        {
            if (!settings.Enabled) return new(now, "disabled");
            var a = links.Read(CaptureLinks.Turn, reference, now) ?? throw Missing();
            var row = await Authorized(a, now, settings, ct);
            var turn = (await timeline.ViewsAsync([row], now, a, ct)).Single();
            return new(now, "linked", turn.Result, TurnRef: turn.TurnRef, Turn: turn);
        }, ct);

    private async Task<CaptureReadRow> Authorized(CaptureLocator a, DateTimeOffset now, SessionCaptureOptions settings, CancellationToken ct)
    {
        var row = await CaptureRows.Query(db, now, settings.RetentionHours, a).SingleOrDefaultAsync(ct) ?? throw Missing();
        // Recheck the whole session, not just this turn. Another turn may be the match.
        if (Outside(row, a) || row.Received < a.From || row.Received >= a.To) throw Missing();
        if (a.Filter is not null || a.Reasons is { Length: > 0 })
        {
            // Old filtered references without bounds cannot safely reconstruct the original query.
            if (a.From is null || a.To is null) throw Missing();
            var rows = CaptureSessionGroup.InScope(CaptureRows.Query(db, now, settings.RetentionHours), row.GroupId, a);
            if (!await CaptureQualityQuery.Groups(rows, a.Filter, a.Reasons ?? []).AnyAsync(ct)) throw Missing();
        }
        return row;
    }

    private static DateTimeOffset Deadline(DateTimeOffset expires, DateTimeOffset now) =>
        expires < now.AddMinutes(15) ? expires : now.AddMinutes(15);

    private static bool Outside(CaptureReadRow row, CaptureLocator a) =>
        a.Workspace.HasValue && row.WorkspaceId != a.Workspace || a.Unbound && row.WorkspaceId.HasValue;

    internal static CaptureLocator Locator(CaptureReadRow row, DateTimeOffset now, CaptureLocator? scope = null) =>
        new(row.KeyId, row.Id, row.RouteId.HasValue, Deadline(row.Expires, now),
            scope?.From, scope?.To, scope?.Filter, scope?.Zone, Workspace: scope?.Workspace, Unbound: scope?.Unbound ?? false, Reasons: scope?.Reasons);

    private const string Related = "candidate-target";

    /// <inheritdoc />
    public Task<CaptureEvidenceView> CandidateAsync(CaptureCandidateQuery query, CancellationToken ct) =>
        Evidence(query.TurnRef, query.Index, ct);

    /// <inheritdoc />
    public Task<CaptureEvidenceView> RelatedAsync(CaptureRelatedQuery query, CancellationToken ct) =>
        Evidence(query.TargetRef, null, ct);

    private Task<CaptureEvidenceView> Evidence(string reference, int? index, CancellationToken ct) =>
        Snapshot<CaptureEvidenceView>(async (now, settings) =>
        {
            if (!settings.Enabled) throw Missing();
            var a = links.Read(index.HasValue ? CaptureLinks.Turn : Related, reference, now) ?? throw Missing();
            var row = await Authorized(a, now, settings, ct);
            var slot = index ?? a.Candidate ?? throw Missing();
            var decision = row.Conclusion().Candidates?.SingleOrDefault(x => x.Index == slot) ?? throw Missing();
            var until = row.Expires < a.Until ? row.Expires : a.Until;
            var empty = new CaptureEvidenceView(now, until, null, null, []);
            if (!settings.AllowActivityEvidence || !reviews.Enabled || row.UserId == null || row.WorkspaceId == null)
                return empty;
            if (!await reviews.HasEvidenceAccessAsync(ct)) return empty;

            var user = await db.SessionCaptureEvents.AsNoTracking().Where(reviews.WithinRetention(now))
                .SingleOrDefaultAsync(x => x.Id == row.UserId && x.WorkspaceId == row.WorkspaceId &&
                    x.AccessKeyId == row.KeyId && x.Phase == "user" && x.Status == "completed", ct) ?? throw Missing();
            if (a.Revision != CaptureActivityTimeline.Revision(row, user.ExtractionPlanHash)) throw Missing();
            if (reviews.Diagnose(user, decision) is not { } evidence) return empty;

            var ids = evidence.Targets.Keys.Where(id => index.HasValue || id == a.Target).ToArray();
            var items = await db.ContextItems.AsNoTracking()
                .Where(x => x.WorkspaceId == row.WorkspaceId && ids.Contains(x.Id)).ToArrayAsync(ct);
            var observed = await SessionCaptureLocks.NowAsync(db, ct);
            if (observed >= until || !options.CurrentValue.Enabled) throw Missing();
            if (!options.CurrentValue.AllowActivityEvidence || !reviews.Enabled) return empty;
            string? related = null;
            var targets = new List<CaptureTarget>();
            foreach (var item in items.OrderBy(x => x.Id))
            {
                if (!ReviewPolicy.Current(item, observed) || !reviews.SafeContent(item.Content)) continue;
                if (item.ExpiresAt < until) until = item.ExpiresAt.Value;
                if (item.ValidUntil < until) until = item.ValidUntil.Value;
                if (!index.HasValue) { related = item.Content; break; }
                var changed = ReviewPolicy.Snapshot(item) != evidence.Targets[item.Id];
                var token = links.Seal(Related, a with { Target = item.Id, Candidate = slot, Until = until });
                var preview = item.Content.Length <= 180 ? item.Content : item.Content[..180] + "…";
                targets.Add(new(token, changed ? null : preview, changed));
            }
            var review = CaptureReviewPolicy.CanReview(decision) && index.HasValue
                ? await ReviewState(user, a with { Candidate = slot, Until = until }, observed, ct)
                : null;
            // Read committed is intentional: the final checks must see revocations during review lookup.
            if (review?.Until is { } expires && expires < until) until = expires;
            var current = await Authorized(a, await SessionCaptureLocks.NowAsync(db, ct), options.CurrentValue, ct);
            var plan = await db.SessionCaptureEvents.AsNoTracking()
                .Where(x => x.Id == current.UserId && x.EncryptedContent != null && x.EncryptedExtractionPlan != null)
                .Select(x => x.ExtractionPlanHash).SingleOrDefaultAsync(ct);
            if (current.UserId != row.UserId || current.WorkspaceId != row.WorkspaceId || plan == null ||
                a.Revision != CaptureActivityTimeline.Revision(current, plan)) throw Missing();
            if (current.Expires < until) until = current.Expires;
            if (!await reviews.HasEvidenceAccessAsync(ct)) return empty;
            observed = await SessionCaptureLocks.NowAsync(db, ct);
            if (observed >= until || !options.CurrentValue.Enabled) throw Missing();
            if (!options.CurrentValue.AllowActivityEvidence || !reviews.Enabled) return empty;
            return index.HasValue
                ? new(observed, until, evidence.Summary, evidence.Quote, targets.ToArray(), evidence.Conflicts, review)
                : new(observed, until, related, null, []);
        }, ct, IsolationLevel.ReadCommitted);
}
