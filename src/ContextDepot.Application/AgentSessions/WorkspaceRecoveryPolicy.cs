using System.Security.Cryptography;
using System.Text.Json;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Domain.AgentSessions;

namespace ContextDepot.Application.AgentSessions;

/// <summary>Only complete, still-authorized pairs admitted under opt-in may wait.</summary>
public static class WorkspaceRecoveryPolicy
{
    /// <summary>Nonterminal state while awaiting a workspace.</summary>
    public const string Waiting = "awaiting_workspace";

    /// <summary>Bound the opt-in window by the original retention policy.</summary>
    public static int Hours(SessionCaptureOptions settings) =>
        Math.Clamp(Math.Min(settings.WorkspaceRecoveryHours, settings.RetentionHours), 1, 24);

    /// <summary>Never extend a previously admitted deadline.</summary>
    public static DateTimeOffset? Deadline(SessionCaptureTurnRoute route, SessionCaptureOptions settings)
    {
        if (!settings.EnableWorkspaceRecovery || route.ConfirmationUntil is not { } limit) return null;
        var configured = route.CreatedAt.AddHours(Hours(settings));
        return new[] { configured, limit, route.ExpiresAt }.Min();
    }

    /// <summary>Detect changes to the authorized workspace metadata.</summary>
    public static string Revision(AuthorizedWorkspaceSnapshot scope) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(scope.Workspaces)));

    /// <summary>Only allow unresolved ordinary turns without a prepared extraction plan.</summary>
    public static bool CanWait(SessionCaptureTurnRoute route, SessionCaptureOptions settings, DateTimeOffset now) =>
        route.State is not ("skipped" or "failed" or "resolved" or "promoted") &&
        route.WorkspaceId is null && route.EncryptedProgress is null && route.EncryptedExtractionPlan is null &&
        Deadline(route, settings) > now &&
        (!InlineProject.IsInline(route.ResolverVersion) || settings.EnableInlineProjectRouting);

    /// <summary>Retain only a complete, readable pair after an ordinary unsuccessful route.</summary>
    public static bool TryWait(SessionCaptureTurnRoute route, RouteDecision decision,
        IReadOnlyList<SessionCaptureInboxEvent> messages, SessionCaptureOptions settings, DateTimeOffset now)
    {
        if (decision.Decision is not ("no_match" or "ambiguous") || decision.ResultCode == "workspace_no_match" ||
            !settings.Enabled || InlineProject.IsInline(route.ResolverVersion) && !settings.EnableInlineProjectRouting)
            return false;

        var reason = decision.Decision == "ambiguous" ? "workspace_ambiguous" : "workspace_no_match";
        route.InitialRouting ??= reason;
        if (!CanWait(route, settings, now) || messages.Count != 2 ||
            !messages.Any(m => m.Phase == "user" && m.EncryptedContent != null) ||
            !messages.Any(m => m.Phase == "assistant" && m.EncryptedContent != null)) return false;

        route.State = Waiting;
        route.ResultCode = reason;
        route.LastErrorCode = decision.ResultCode is "no_subject" or "no_candidates" ? decision.ResultCode : null;
        route.ProjectRevision = decision.ProjectRevision;
        route.ConfirmationUntil = Deadline(route, settings);
        return true;
    }

    /// <summary>Do not spend a retry on the same workspace snapshot or a truncated scope.</summary>
    public static bool CanRetry(SessionCaptureTurnRoute route, SessionCaptureOptions settings, DateTimeOffset now,
        int workspaceCount, string revision) =>
        settings.Enabled && route.State == Waiting && CanWait(route, settings, now) &&
        workspaceCount is > 0 and <= 512 && route.ProjectRevision is not null &&
        route.ProjectRevision != revision && route.AttemptCount < settings.RoutingMaxAttempts;

    /// <summary>Recheck the original window after lock waits and saves, including a just-resolved turn.</summary>
    public static bool WithinWindow(SessionCaptureTurnRoute route, SessionCaptureOptions settings, DateTimeOffset now) =>
        settings.Enabled && Deadline(route, settings) > now &&
        (!InlineProject.IsInline(route.ResolverVersion) || settings.EnableInlineProjectRouting);

    /// <summary>Use the original routing result only while still awaiting a destination.</summary>
    public static string CleanupReason(SessionCaptureTurnRoute route, int messageCount) =>
        route.WorkspaceId is null && route.InitialRouting is "workspace_no_match" or "workspace_ambiguous"
            ? route.InitialRouting : messageCount < 2 ? "skipped_incomplete" : "skipped_expired";

    /// <summary>Requeue only a waiting turn with newly verified routing evidence.</summary>
    public static void Retry(SessionCaptureTurnRoute route, DateTimeOffset now)
    {
        if (route.State != Waiting || route.WorkspaceId.HasValue || !(route.ConfirmationUntil > now))
            throw new ContextDepotApplicationException(ApplicationErrorCodes.SessionCaptureConflict);
        route.State = "pending";
        route.NextAttemptAt = now;
        route.ResultCode = null;
    }

    /// <summary>Resolve one eligible route, preserving its original result, budget and retention.</summary>
    public static void Bind(SessionCaptureTurnRoute route, Guid target, string action, DateTimeOffset now)
    {
        var eligible = action switch
        {
            "assign" => route.State == Waiting && route.ConfirmationUntil > now,
            "clarified" => route.State == Waiting && route.ResultCode == "workspace_no_match" &&
                route.ConfirmationUntil > now,
            "inherited" or "clarifier" => route.State == "pending",
            _ => false
        };
        if (!eligible || route.WorkspaceId.HasValue || route.ExpiresAt <= now || target == Guid.Empty)
            throw new ContextDepotApplicationException(ApplicationErrorCodes.SessionCaptureConflict);
        route.WorkspaceId = target;
        route.State = "resolved";
        route.ResolvedAt = now;
        route.InitialRouting ??= "resolved";
        route.ResultCode = null;
        route.LastErrorCode = null;
        route.RecoveryAction = action;
    }
}
