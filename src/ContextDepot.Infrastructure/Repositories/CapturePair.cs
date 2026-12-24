using ContextDepot.Application.AgentSessions;
using ContextDepot.Domain.AgentSessions;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

/// <summary>Shared SQL projection of paired turns, including in-flight final attempts.</summary>
internal sealed class CapturePair
{
    public required SessionCaptureEvent User { get; init; }
    public required SessionCaptureEvent Assistant { get; init; }
    public required bool Running { get; init; }

    /// <summary>Callers supply the access scope and apply their own due-time filter.</summary>
    internal static IQueryable<CapturePair> Retained(IQueryable<SessionCaptureEvent> source,
        SessionCaptureOptions settings, DateTimeOffset now)
    {
        var events = source.AsNoTracking().Where(SessionCapturePolicy.WithinRetention(settings, now));
        return from u in events
                    join b in events on new { u.AccessKeyId, u.WorkspaceId, u.Agent, u.ClientSessionId, u.TurnId }
                        equals new { b.AccessKeyId, b.WorkspaceId, b.Agent, b.ClientSessionId, b.TurnId }
                    where u.SessionId == b.SessionId && u.Phase == "user" && b.Phase == "assistant"
                    let running = u.Status == "processing" && b.Status == "processing" &&
                        u.LeaseToken != null && u.LeaseToken == b.LeaseToken && u.LeaseUntil > now && b.LeaseUntil > now
                    select new CapturePair { User = u, Assistant = b, Running = running };
    }

    internal static IQueryable<CapturePair> Eligible(IQueryable<SessionCaptureEvent> source,
        SessionCaptureOptions settings, DateTimeOffset now)
    {
        var active = source.Where(e => e.Status == "pending" || e.Status == "processing");
        return from pair in Retained(active, settings, now)
                    let u = pair.User
                    let b = pair.Assistant
                    let running = pair.Running
                    where running || ((u.Status == "pending" || u.LeaseUntil <= now) &&
                        (b.Status == "pending" || b.LeaseUntil <= now) &&
                        (u.EncryptedExtractionPlan == null ? u.AttemptCount < settings.MaxAttempts :
                         u.PersistenceAttemptCount < settings.PersistenceMaxAttempts &&
                         (u.Status != "processing" || u.ProcessingStage != "verification" ||
                          u.VerificationAttemptCount < settings.MaxAttempts)))
                    select new CapturePair { User = u, Assistant = b, Running = running };
    }
}
