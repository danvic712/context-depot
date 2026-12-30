using System.Data;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Infrastructure.ActivityRecords;
using ContextDepot.Infrastructure.AgentSessions;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

internal sealed partial class CaptureActivityRepository
{
    private const string RecoveryPurpose = "capture-workspace-confirmation";

    /// <inheritdoc />
    public Task<WorkspaceRecoveryResult> RecoverAsync(WorkspaceRecoveryRequest request, CancellationToken ct) =>
        Snapshot<WorkspaceRecoveryResult>(async (now, settings) =>
        {
            var anchor = links.Read(CaptureLinks.Turn, request.TurnRef, now) ?? throw Missing();
            if (!anchor.Route || !settings.Enabled) throw Missing();
            var inspect = request.Action == "inspect";
            var ticket = inspect ? null : links.Read(RecoveryPurpose, request.Confirmation, now);
            if (!inspect && (ticket?.Id != anchor.Id || ticket.Key != anchor.Key)) throw Missing();
            await SessionCaptureLocks.LockKeyAsync(db, anchor.Key, ct);
            var route = await db.SessionCaptureTurnRoutes.FromSqlInterpolated($"""
                SELECT * FROM public.session_capture_turn_routes
                WHERE id={anchor.Id} AND access_key_id={anchor.Key} FOR UPDATE
                """).SingleOrDefaultAsync(ct) ?? throw Missing();
            try
            {
                if (request.WorkspaceId is Guid target) await SessionAccessGuard.EnsureAsync(db, anchor.Key, target, ct);
                else await SessionAccessGuard.EnsureAutomaticCaptureAsync(db, anchor.Key, ct);
            }
            catch (ContextDepotApplicationException) { throw Missing(); }
            now = await SessionCaptureLocks.NowAsync(db, ct);
            if (route.ExpiresAt <= now || anchor.Until <= now || ticket?.Until <= now) throw Missing();
            if (!inspect && route.RecoveryRequest == request.RequestId)
            {
                if (request.Action != route.RecoveryAction || request.Action == "assign" && request.WorkspaceId != route.WorkspaceId)
                    throw Missing();
                return new(request.Action == "ignore" ? "ignored" : "accepted");
            }
            var row = await Authorized(anchor, now, settings, ct);
            if (row.Routing != WorkspaceRecoveryPolicy.Waiting || !row.HasAssistant || !row.HasUser ||
                !WorkspaceRecoveryPolicy.CanWait(route, settings, now)) throw Missing();
            var scope = await SessionCaptureInboxRepository.SnapshotAsync(db, new(anchor.Key, anchor.Id), ct);
            var revision = WorkspaceRecoveryPolicy.Revision(scope);
            var until = WorkspaceRecoveryPolicy.Deadline(route, settings)!.Value;
            var ticketUntil = anchor.Until < until ? anchor.Until : until;
            if (inspect)
            {
                var input = await db.SessionCaptureInboxEvents.AsNoTracking().SingleOrDefaultAsync(
                    m => m.TurnRouteId == route.Id && m.AccessKeyId == anchor.Key && m.Phase == "user", ct);
                (string? Topic, Guid? Suggested) hint = default;
                if (input?.EncryptedContent is { } encrypted)
                {
                    try
                    {
                        var user = contentProtector.Unprotect(encrypted);
                        if (CaptureHostProof.Digest(user) == input.ContentHash)
                            hint = RecoveryTopic.Describe(user, scope, new ExtractionPlanValidator(secretDetector));
                    }
                    catch (System.Security.Cryptography.CryptographicException) { /* No preview for an unreadable message. */ }
                }
                now = await SessionCaptureLocks.NowAsync(db, ct);
                if (now >= ticketUntil || !WorkspaceRecoveryPolicy.WithinWindow(route, options.CurrentValue, now)) throw Missing();
                return new("waiting", links.Seal(RecoveryPurpose, anchor with
                {
                    Revision = revision, Confirmation = route.RecoveryRequest, Until = ticketUntil
                }), until, scope.Workspaces.ToDictionary(x => x.Id, x => x.Path),
                    WorkspaceRecoveryPolicy.CanRetry(route, options.CurrentValue, now, scope.Workspaces.Count, revision),
                    route.ResultCode == "workspace_ambiguous",
                    route.LastErrorCode is "no_subject" or "no_candidates" ? route.LastErrorCode : null, ticketUntil, now, hint.Topic, hint.Suggested);
            }
            if (ticket!.Revision != revision || ticket.Confirmation != route.RecoveryRequest) throw Missing();
            var pair = await db.SessionCaptureInboxEvents.Where(x => x.TurnRouteId == anchor.Id).ToArrayAsync(ct);
            now = await SessionCaptureLocks.NowAsync(db, ct);
            if (now >= ticket.Until || !options.CurrentValue.Enabled || !WorkspaceRecoveryPolicy.CanWait(route, options.CurrentValue, now) ||
                pair.Length != 2 || pair.Any(x => x.EncryptedContent == null)) throw Missing();
            switch (request.Action)
            {
                case "assign":
                    if (!scope.Workspaces.Any(w => w.Id == request.WorkspaceId)) throw Missing();
                    WorkspaceRecoveryPolicy.Bind(route, request.WorkspaceId!.Value, "assign", now);
                    break;
                case "retry":
                    if (!WorkspaceRecoveryPolicy.CanRetry(route, options.CurrentValue, now, scope.Workspaces.Count, revision))
                        return new("unchanged");
                    WorkspaceRecoveryPolicy.Retry(route, now);
                    break;
                case "ignore":
                    SessionCaptureInboxRepository.Terminate(route, pair, now, "skipped", route.ResultCode!);
                    break;
                default: throw Missing();
            }
            route.LastErrorCode = null;
            route.RecoveryRequest = request.RequestId;
            route.RecoveryAction = request.Action;
            await db.SaveChangesAsync(ct);
            now = await SessionCaptureLocks.NowAsync(db, ct);
            if (now >= ticket.Until || !WorkspaceRecoveryPolicy.WithinWindow(route, options.CurrentValue, now)) throw Missing();
            return new(request.Action == "ignore" ? "ignored" : "accepted");
        }, ct, IsolationLevel.Serializable);
}
