using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Reviews;
using ContextDepot.Infrastructure.ActivityRecords;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

/// <summary>Projects already authorized capture rows without loading conversation content.</summary>
internal sealed class CaptureActivityTimeline(ContextDepotDbContext db, CaptureLinks links)
{
    internal sealed record Facts(DateTimeOffset Created, DateTimeOffset? Extracted, DateTimeOffset? Verified,
        int Extraction, int Verification, int Persistence, string? Error, string? Version, string? PlanHash);

    internal sealed record RouteFacts(DateTimeOffset? Resolved, DateTimeOffset? Promoted, int Attempts,
        string? Error, int Extraction, int Verification, int Persistence);

    internal static string Revision(CaptureReadRow row, string? hash) =>
        ReviewPolicy.Hash(new { row.UserId, row.Slots, row.Completed, hash });

    // Only project metadata for the bounded, already authorized page. Never load a plan or a message here.
    internal async Task<CaptureTurnView[]> ViewsAsync(CaptureReadRow[] rows, DateTimeOffset now, CaptureLocator? scope, CancellationToken ct)
    {
        if (rows.Length == 0) return [];
        var ids = rows.SelectMany(r => new[] { r.UserId, r.AssistantId }).OfType<Guid>().ToArray();
        var routes = rows.Select(r => r.RouteId).OfType<Guid>().ToArray();
        var messages = await db.SessionCaptureEvents.AsNoTracking().Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, Data = new Facts(x.CreatedAt, x.ExtractedAt, x.VerifiedAt, x.AttemptCount,
                x.VerificationAttemptCount, x.PersistenceAttemptCount, x.LastErrorCode, x.ExtractorVersion, x.ExtractionPlanHash) })
            .ToDictionaryAsync(x => x.Id, x => x.Data, ct);
        var routing = await db.SessionCaptureTurnRoutes.AsNoTracking().Where(x => routes.Contains(x.Id))
            .Select(x => new { x.Id, Data = new RouteFacts(x.ResolvedAt, x.PromotedAt, x.AttemptCount, x.LastErrorCode,
                x.ExtractionAttemptCount, x.VerificationAttemptCount, x.PersistenceAttemptCount) })
            .ToDictionaryAsync(x => x.Id, x => x.Data, ct);
        var inbox = await db.SessionCaptureInboxEvents.AsNoTracking().Where(x => routes.Contains(x.TurnRouteId))
            .Select(x => new { x.TurnRouteId, x.Phase, x.CreatedAt }).ToArrayAsync(ct);

        return rows.Select(r =>
        {
            var u = messages.GetValueOrDefault(r.UserId.GetValueOrDefault());
            var a = messages.GetValueOrDefault(r.AssistantId.GetValueOrDefault());
            DateTimeOffset? Received(string phase, Facts? message) => r.RouteId is null ? message?.Created :
                inbox.Where(x => x.TurnRouteId == r.RouteId && x.Phase == phase).Min(x => (DateTimeOffset?)x.CreatedAt);
            var locator = CaptureActivityRepository.Locator(r, now, scope) with { Revision = Revision(r, u?.PlanHash) };
            var timeline = Timeline(r, u, routing.GetValueOrDefault(r.RouteId.GetValueOrDefault()),
                Received("user", u), Received("assistant", a), locator.Until);
            return View(r, locator) with { Timeline = timeline };
        }).ToArray();
    }

    internal static CaptureTimeline Timeline(CaptureReadRow r, Facts? user, RouteFacts? route,
        DateTimeOffset? userAt, DateTimeOffset? assistantAt, DateTimeOffset until)
    {
        var steps = new List<CaptureStep>();
        void Add(string stage, string state, DateTimeOffset? at = null, int? count = null, string? reason = null) =>
            steps.Add(new(stage, state, at, count > 0 ? count : null, reason, state == "waiting" && r.Status == "retry" ? r.Retry : null));

        if (r.HasUser) Add("user", "done", userAt);
        if (r.HasAssistant) Add("assistant", "done", assistantAt);
        if (r.RouteId is null && r.WorkspaceId.HasValue) Add("specified", "done", r.Received);
        if (route?.Resolved != null) Add("routing", "done", route.Resolved, route.Attempts);
        if (route?.Promoted != null) Add("handoff", "done", route.Promoted);
        if (user?.Extracted != null) Add("extraction", "done", user.Extracted, user.Extraction);
        if (user?.Verified != null) Add("verification", "done", user.Verified, user.Verification);

        var stage = r.Stage is "extraction" or "verification" or "persistence" ? r.Stage :
            r.RouteId != null && route?.Resolved == null ? "routing" : "processing";
        // A promoted event starts a separate processing phase. Do not attribute an old routing error to it.
        var error = user == null ? route?.Error : user.Error;
        var attempts = stage switch
        {
            "routing" => route?.Attempts,
            "extraction" => user?.Extraction ?? route?.Extraction,
            "verification" => user?.Verification ?? route?.Verification,
            "persistence" => user?.Persistence ?? route?.Persistence,
            _ => null
        };
        if (r.Status is "waitingUser" or "waitingAssistant") Add(r.Status, "waiting");
        else if (r.Status == "failed") Add(stage, "failed", r.Completed, attempts, r.Conclusion().Reason);
        else if (r.Waiting) Add(r.Status == "handoff" ? "handoff" : stage, "waiting", null, attempts,
            CaptureReadRow.PublicFailure(error) || error is "budget_wait" or "embedding_unavailable" or "vector_search_failed"
                ? error : null);
        else if (r.Status is "noMatch" or "ambiguous") Add("routing", "skipped", r.Completed, route?.Attempts, r.Status);
        else if (r.Status is "empty" or "noEligible" or "protected" or "expired" or "incomplete")
            Add("completion", "skipped", r.Completed, reason: r.Status);
        else if (r.Status == "unknown") Add("completion", "unknown", r.Completed);
        else Add("completion", "done", r.Completed, user?.Persistence);

        var version = user?.Version is ValidatedExtractionPlan.CurrentVersion or ValidatedExtractionPlan.EvidenceVersion
            or ValidatedExtractionPlan.LegacyVersion ? user.Version : null;
        return new(steps.OrderBy(x => x.At ?? DateTimeOffset.MaxValue).ToArray(), version, r.Source, until);
    }

    internal CaptureTurnView View(CaptureReadRow row, CaptureLocator locator)
    {
        var reasons = MatchingReasons(row, locator);
        var matched = (locator.Reasons is not { Length: > 0 } || reasons.Length > 0) && MatchesResult(row, locator);
        if (!matched) reasons = [];
        var result = row.Conclusion();
        var indices = result.Candidates?.Where(c => reasons.Contains(c.Outcome + "." + c.Reason))
            .Select(c => c.Index).ToArray() ?? [];
        return new(links.Seal(CaptureLinks.Turn, locator), row.Received, row.Label, result,
            [.. row.HasUser ? new[] { "user" } : Array.Empty<string>(), .. row.HasAssistant ? new[] { "assistant" } : Array.Empty<string>()],
            row.Routing, row.Stage is "verification" or "extraction" or "persistence" ? row.Stage : null,
            row.Status == "retry" ? row.Retry : null, matched, MatchedReasons: reasons, MatchedCandidateIndices: indices,
            WorkspaceSource: row.WorkspaceId != null && row.RecoveryAction is "assign" or "inherited" or "clarified" or "clarifier" or "retry"
                ? row.RecoveryAction : null);
    }

    private static string[] MatchingReasons(CaptureReadRow row, CaptureLocator locator) =>
        CaptureQualityQuery.Reasons(row.Status, row.Code, row.Slots).Intersect(locator.Reasons ?? []).ToArray();

    private static bool MatchesResult(CaptureReadRow row, CaptureLocator locator) =>
        locator.Filter switch
            {
                CaptureResultFilter.HasReused => row.Reused > 0,
                CaptureResultFilter.HasCreated => row.Created > 0,
                CaptureResultFilter.HasExclusions => row.Excluded > 0,
                CaptureResultFilter.Waiting => row.Waiting,
                CaptureResultFilter.Failed => row.Status is "failed" or "incomplete",
                CaptureResultFilter.Awaiting => row.Status == "awaitingWorkspace",
                CaptureResultFilter.Unmatched => row.Status is "noMatch" or "ambiguous",
                CaptureResultFilter.Unknown => row.Status == "unknown",
                CaptureResultFilter.NoCreated => row.Created == 0 && !row.Waiting && row.Status is not ("failed" or "incomplete" or "unknown"),
                _ => locator.Reasons is { Length: > 0 }
            };
}
