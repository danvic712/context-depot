using System.Security.Cryptography;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Infrastructure.AgentSessions;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

public sealed partial class SessionCaptureInboxRepository
{
    // Resolve the direct edge while holding the original key lock. No worker ever follows client-supplied links.
    private async Task<ProjectSuggestion?> LinkAtAdmissionAsync(SessionCaptureTurnRoute current,
        SessionCaptureInboxEvent[] pair, CaptureHostProof proof, ExtractionPlanValidator safety, CancellationToken ct)
    {
        var user = Decrypt(pair.Single(m => m.Phase == "user"));
        if (RoutingEvidence.RefusesAssignment(user) || !safety.CanSend(user) || !safety.CanSend(Decrypt(pair.Single(m => m.Phase == "assistant")))) return null;
        var now = await NowAsync(ct);
        current.HostProject = proof.Project;
        var recent = db.SessionCaptureTurnRoutes.IgnoreQueryFilters().AsNoTracking().Where(r =>
            r.AccessKeyId == current.AccessKeyId && r.Agent == current.Agent &&
            r.HostProject == proof.Project && r.ExpiresAt > now);
        var samples = await recent.Where(r => r.State == "promoted" && r.RecoveryAction == "assign" && r.WorkspaceId != null)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).Take(32)
            .Select(r => new { r.ClientSessionId, Target = r.WorkspaceId!.Value }).ToArrayAsync(ct);
        var suggested = WorkspaceContinuity.Recommend(samples.Select(x => (x.ClientSessionId, x.Target)).ToArray());
        if (proof.Parent is null && suggested is null) return null;
        var scope = await SnapshotAsync(db, new(current.AccessKeyId, current.Id), ct);
        if (scope.Workspaces.Count is 0 or > 512) return null;
        var workspace = scope.Workspaces.SingleOrDefault(w => w.Id == suggested);
        var parentNode = proof.ParentNode;
        var parent = parentNode is null ? null : await recent.Where(r =>
            r.ClientSessionId == current.ClientSessionId && r.HostRevision == parentNode &&
            r.TurnId != current.TurnId).Select(r => (Guid?)r.Id).SingleOrDefaultAsync(ct);
        if (parent is Guid id)
        {
            var source = await LockRouteAsync(new(current.AccessKeyId, id), ct);
            if (source is not null && source.ExpiresAt > now && source.HostRevision == parentNode &&
                !await db.SessionCaptureTurnRoutes.IgnoreQueryFilters().AnyAsync(r => r.HostParentId == id &&
                    r.AccessKeyId == current.AccessKeyId && r.HostProject == proof.Project, ct))
            {
                current.HostParentId = id;
                if (source.State == "promoted" && source.WorkspaceId is Guid target &&
                    scope.Workspaces.Any(w => w.Id == target) && WorkspaceContinuity.Inherits(user, scope))
                {
                    var events = await db.SessionCaptureEvents.IgnoreQueryFilters().Where(e =>
                        e.AccessKeyId == current.AccessKeyId && e.Agent == current.Agent && e.SessionId == null &&
                        e.ClientSessionId == current.ClientSessionId && e.TurnId == source.TurnId &&
                        e.WorkspaceId == target && e.CaptureExpiresAt > now && e.Status != "failed" &&
                        e.ResultCode != "skipped_sensitive" && e.ResultCode != "skipped_unauthorized")
                        .Select(e => e.Phase).ToArrayAsync(ct);
                    if (events.Length == 2 && events.Contains("user") && events.Contains("assistant"))
                    {
                        await SessionAccessGuard.EnsureAsync(db, current.AccessKeyId, target, ct);
                        now = await NowAsync(ct);
                        if (source.ExpiresAt > now && options.CurrentValue.Enabled)
                            WorkspaceRecoveryPolicy.Bind(current, target, "inherited", now);
                    }
                }
                else if (source.State == WorkspaceRecoveryPolicy.Waiting && source.ResultCode == "workspace_no_match" &&
                    WorkspaceRecoveryPolicy.CanWait(source, options.CurrentValue, now) &&
                    WorkspaceContinuity.ClarifiedTarget(user, scope) is { } clarification)
                {
                    await SessionAccessGuard.EnsureAsync(db, current.AccessKeyId, clarification.Target, ct);
                    var messages = await MessagesAsync(source.Id, ct);
                    if (messages.Length == 2 && messages.All(m => m.EncryptedContent != null))
                    {
                        try
                        {
                            var original = Decrypt(messages.Single(m => m.Phase == "user"));
                            now = await NowAsync(ct);
                            if (options.CurrentValue.Enabled && WorkspaceRecoveryPolicy.CanWait(source, options.CurrentValue, now) &&
                                safety.CanSend(original) && safety.CanSend(Decrypt(messages.Single(m => m.Phase == "assistant"))) &&
                                WorkspaceContinuity.SupportsRecovery(original, clarification.Term, scope))
                            {
                                WorkspaceRecoveryPolicy.Bind(source, clarification.Target, "clarified", now);
                                WorkspaceRecoveryPolicy.Bind(current, clarification.Target, "clarifier", now);
                            }
                        }
                        catch (CryptographicException) { Terminate(source, messages, now, "failed", "content_unavailable"); }
                    }
                }
            }
        }
        if ((await NowAsync(ct)).ToUnixTimeSeconds() > proof.IssuedAt + 30) throw Unavailable();
        if (workspace is null || current.WorkspaceId is Guid resolved && resolved != workspace.Id ||
            scope.Workspaces.Any(w => w.Id != workspace.Id && WorkspaceContinuity.NamesProject(user, w)) ||
            await recent.AnyAsync(r => r.State == "promoted" && r.WorkspaceId != workspace.Id, ct)) return null;
        return new(workspace.Id, workspace.Path, samples.Length);
    }
}
