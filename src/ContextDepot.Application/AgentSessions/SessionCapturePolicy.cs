using System.Linq.Expressions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Domain.AgentSessions;

namespace ContextDepot.Application.AgentSessions;

/// <summary>Capture lifecycle decisions shared by atomic repository operations.</summary>
public static class SessionCapturePolicy
{
    /// <summary>Map denied reservations without rescheduling work beyond retention.</summary>
    public static RouteDecision ReservationDecision(BudgetReservation reservation) => reservation.Status switch
    {
        "no_match" => new("no_match", ResultCode: "workspace_no_match"),
        "wait" => new("budget_deferred", ResultCode: "budget_deferred", NotBefore: reservation.WaitUntil),
        "expired" => new("expired", ResultCode: "skipped_expired"),
        "exhausted" => new("permanent_failure", ResultCode: "retry_exhausted"),
        _ => new("transient_failure", ResultCode: "lease_lost")
    };

    /// <summary>Transfer every consumed attempt when a proposed project resolves to an existing workspace.</summary>
    public static void TransferAttempts(SessionCaptureTurnRoute route, SessionCaptureEvent user)
    {
        user.AttemptCount = route.ExtractionAttemptCount;
        user.VerificationAttemptCount = route.VerificationAttemptCount;
        user.PersistenceAttemptCount = route.PersistenceAttemptCount;
    }

    public static void Purge(SessionCaptureEvent message, DateTimeOffset now)
    {
        message.ExtractedAt = null;
        message.VerifiedAt = null;
        message.DiagnosticBasis = null;
        message.ReviewBasis = null;
        message.EncryptedContent = null;
        message.ContentPurgedAt ??= now;
        message.EncryptedExtractionPlan = null;
        message.EncryptedProgress = null;
        message.ExtractionPlanHash = null;
    }

    public static void ApplyLateArrival(SessionCaptureEvent message, bool hasTerminalPartner, DateTimeOffset now)
    {
        if (!hasTerminalPartner) return;
        Complete(message, "skipped_incomplete", SessionCaptureDisposition.Completed, 0, now);
        Purge(message, now);
    }

    public static Expression<Func<SessionCaptureEvent, bool>> RequiresCleanup(SessionCaptureOptions options, DateTimeOffset now)
    {
        var cutoff = now.AddHours(-options.RetentionHours);
        return e => (e.CaptureExpiresAt != null && e.CaptureExpiresAt <= now &&
                (e.EncryptedContent != null || e.EncryptedExtractionPlan != null || e.EncryptedProgress != null || e.Status == "pending" || e.Status == "processing")) ||
            (e.CaptureExpiresAt == null && ((e.CreatedAt < cutoff && (e.Status == "pending" ||
                (e.Status == "processing" && e.LeaseUntil <= now))) ||
                ((e.Status == "completed" || e.Status == "failed") && e.ProcessedAt < cutoff && e.EncryptedContent != null))) ||
            (e.Status == "processing" && e.LeaseUntil <= now &&
                ((e.EncryptedExtractionPlan == null && e.AttemptCount >= options.MaxAttempts) ||
                 (e.EncryptedExtractionPlan != null && (e.PersistenceAttemptCount >= options.PersistenceMaxAttempts ||
                     (e.ProcessingStage == "verification" && e.VerificationAttemptCount >= options.MaxAttempts)))));
    }

    /// <summary>Only a lost verification lease exhausts verification here. Pending work can reuse saved verdicts.</summary>
    public static bool Exhausted(SessionCaptureEvent message, SessionCaptureOptions options) =>
        message.EncryptedExtractionPlan == null ? message.AttemptCount >= options.MaxAttempts :
        message.PersistenceAttemptCount >= options.PersistenceMaxAttempts ||
        (message.Status == "processing" && message.ProcessingStage == "verification" &&
            message.VerificationAttemptCount >= options.MaxAttempts);

    public static void Cleanup(SessionCaptureEvent message, bool hasPartner, SessionCaptureOptions options, DateTimeOffset now)
    {
        var expired = message.CaptureExpiresAt is { } deadline ? deadline <= now : message.CreatedAt < now.AddHours(-options.RetentionHours);
        if (expired && (message.Status == "pending" || message.Status == "processing") &&
            (message.CaptureExpiresAt is not null || message.Status != "processing" || message.LeaseUntil <= now))
        {
            Complete(message, hasPartner ? "skipped_expired" : "skipped_incomplete", SessionCaptureDisposition.Completed, options.MaxAttempts, now);
            Purge(message, now);
        }
        else if (message.Status == "processing" && message.LeaseUntil <= now &&
            Exhausted(message, options))
            Complete(message, "retry_exhausted", SessionCaptureDisposition.Failed, options.MaxAttempts, now);
        if ((message.Status == "completed" || message.Status == "failed") &&
            (message.CaptureExpiresAt is { } expires ? expires <= now : message.ProcessedAt < now.AddHours(-options.RetentionHours)))
            Purge(message, now);
    }

    public static Expression<Func<SessionCaptureEvent, bool>> WithinRetention(SessionCaptureOptions options, DateTimeOffset now)
    {
        var cutoff = now.AddHours(-options.RetentionHours);
        return e => e.CaptureExpiresAt != null ? e.CaptureExpiresAt > now : e.CreatedAt >= cutoff;
    }

    public static DateTimeOffset? TryClaim(IReadOnlyList<SessionCaptureEvent> messages, int recentAttempts,
        SessionCaptureOptions options, DateTimeOffset now)
    {
        if (messages.Any(e => e.CaptureExpiresAt is { } deadline ? deadline <= now : e.CreatedAt < now.AddHours(-options.RetentionHours))) return null;
        var leaseUntil = now.AddSeconds(options.ExtractionTimeoutSeconds + 60);
        var token = Guid.NewGuid();
        foreach (var message in messages)
        {
            message.Status = "processing";
            message.LeaseToken = token;
            message.LeaseUntil = leaseUntil;
        }
        return leaseUntil;
    }

    public static void Complete(SessionCaptureEvent message, string? resultCode, SessionCaptureDisposition disposition,
        int maxAttempts, DateTimeOffset now)
    {
        message.Status = disposition switch
        {
            SessionCaptureDisposition.Retry when message.AttemptCount < maxAttempts => "pending",
            SessionCaptureDisposition.Retry or SessionCaptureDisposition.Failed => "failed",
            _ => "completed"
        };
        message.ResultCode = message.Status == "pending" ? null : resultCode;
        message.NextAttemptAt = now.AddMinutes(2);
        message.ProcessedAt = now;
        message.LeaseUntil = null;
        message.LeaseToken = null;
    }
}
