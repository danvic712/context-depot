using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.Shared.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Reserves exactly one external provider request, shared by routing and extraction.</summary>
public sealed class SessionCaptureCallBudget(ContextDepotDbContext db, IOptionsMonitor<SessionCaptureOptions> options,
    ISessionContentProtector protector, ICaptureMetrics? metrics = null) : ISessionCaptureCallBudget
{
    public async Task<BudgetReservation> TryReserveAsync(CaptureWorkLease lease, ProviderCallKind kind, CancellationToken cancellationToken)
    {
        var result = await ReserveAsync(lease, kind, cancellationToken);
        metrics?.Observe(kind.ToString(), result.Status);
        return result;
    }

    private async Task<BudgetReservation> ReserveAsync(CaptureWorkLease lease, ProviderCallKind kind, CancellationToken cancellationToken)
    {
        var verifying = kind is ProviderCallKind.VerificationChat or ProviderCallKind.CandidateEmbedding;
        if (lease.OwnerKind is not ("route" or "extraction") ||
            (lease.OwnerKind == "extraction" && !verifying && kind != ProviderCallKind.ExtractionChat))
            return new("lease_lost");
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await SessionCaptureLocks.LockKeyAsync(db, lease.KeyId, cancellationToken);
        var route = lease.OwnerKind == "route" ? (await db.SessionCaptureTurnRoutes.FromSqlInterpolated(
            $"SELECT * FROM public.session_capture_turn_routes WHERE id = {lease.OwnerId} FOR UPDATE")
            .IgnoreQueryFilters().ToArrayAsync(cancellationToken)).SingleOrDefault() : null;
        var message = lease.OwnerKind == "extraction" ? (await db.SessionCaptureEvents.FromSqlInterpolated(
            $"SELECT * FROM public.session_capture_events WHERE id = {lease.OwnerId} FOR UPDATE")
            .IgnoreQueryFilters().ToArrayAsync(cancellationToken)).SingleOrDefault() : null;
        if (route is not null) await db.Entry(route).ReloadAsync(cancellationToken);
        if (message is not null) await db.Entry(message).ReloadAsync(cancellationToken);
        try
        {
            if (message is not null) await SessionAccessGuard.EnsureAsync(db, lease.KeyId, message.WorkspaceId, cancellationToken);
            else
            {
                await SessionAccessGuard.EnsureAutomaticCaptureAsync(db, lease.KeyId, cancellationToken);
            }
        }
        catch (ContextDepotApplicationException) { return new("lease_lost"); }
        // Authorization row locks can wait beyond the lease/deadline or a settings change.
        // Validate against database time and settings only after every blocking lock is held.
        var now = await SessionCaptureLocks.NowAsync(db, cancellationToken);
        var settings = options.CurrentValue;
        if (!settings.Enabled) return new("lease_lost");
        if (route?.InitialRouting is not null && !WorkspaceRecoveryPolicy.CanWait(route, settings, now))
            return new("expired");
        var expires = route?.ExpiresAt ?? message?.CaptureExpiresAt ?? message?.CreatedAt.AddHours(settings.RetentionHours);
        if (expires is not null && expires <= now) return new("expired");
        if (route is not null)
        {
            if (route.AccessKeyId != lease.KeyId || route.State != "resolving" ||
                route.LeaseToken != lease.LeaseToken || route.LeaseUntil == null || route.LeaseUntil <= now) return new("lease_lost");
        }
        else if (message is null || message.AccessKeyId != lease.KeyId ||
            message.Phase != "user" || message.Status != "processing" || message.LeaseToken != lease.LeaseToken ||
            message.LeaseUntil is null || message.LeaseUntil <= now || verifying != (message.EncryptedExtractionPlan != null)) return new("lease_lost");
        if (route is not null)
        {
            var progress = route.EncryptedProgress is null ? null :
                System.Text.Json.JsonSerializer.Deserialize<CaptureProgress>(protector.Unprotect(route.EncryptedProgress), CapturePlanCodec.Json);
            if (kind is ProviderCallKind.RoutingChat or ProviderCallKind.RoutingEmbedding)
            {
                if (route.EncryptedProgress is not null || route.ProcessingStage is not null) return new("lease_lost");
                if (RoutingDenied(route.ResolverVersion, settings) is { } denied) return denied;
            }
            else if (progress?.Project is null || verifying != (progress.ProjectPlan is not null) ||
                progress.PlanHash != lease.PlanHash || (!verifying && route.ProcessingStage != "extraction"))
                return new("lease_lost");
        }
        if (verifying && (lease.PlanHash is null || (message is not null && message.ExtractionPlanHash != lease.PlanHash)))
            return new("lease_lost");
        if (verifying && ((message?.ProcessingStage ?? route?.ProcessingStage) != "verification" ||
            (message?.VerificationAttemptCount ?? route!.VerificationAttemptCount) >= settings.MaxAttempts &&
            !lease.ContinuingVerification)) return new("exhausted");
        if (kind == ProviderCallKind.ExtractionChat &&
            (message?.AttemptCount ?? route!.ExtractionAttemptCount) >= settings.MaxAttempts) return new("exhausted");
        var until = await FindWaitUntilAsync(db, lease.KeyId, settings.MaxCallsPerHour, now, cancellationToken);
        if (until is not null)
        {
            var deferred = Defer(until.Value, expires);
            if (deferred.Status == "expired") return deferred;
            if (message is not null)
            {
                // Persist the precise boundary for Finish; waiting consumes neither a call nor an attempt.
                if (lease.ContinuingVerification && message.VerificationAttemptCount > 0)
                    message.VerificationAttemptCount--;
                message.NextAttemptAt = until.Value;
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            return deferred;
        }
        if (route is not null)
        {
            route.ProviderCallCount++;
            route.LastProviderCallAt = now;
            if (kind == ProviderCallKind.ExtractionChat) route.ExtractionAttemptCount++;
            if (verifying && !lease.ContinuingVerification) route.VerificationAttemptCount++;
        }
        else
        {
            message!.ProviderCallCount++;
            message.LastProviderCallAt = now;
            if (!verifying) { message.AttemptCount++; message.ProcessingStage = "extraction"; }
            else if (!lease.ContinuingVerification) message.VerificationAttemptCount++;
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new("granted");
    }
    internal static async Task<DateTimeOffset?> FindWaitUntilAsync(ContextDepotDbContext db, Guid keyId,
        int maxCalls, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var since = now.AddHours(-1);
        var routes = await db.SessionCaptureTurnRoutes.IgnoreQueryFilters().Where(x => x.AccessKeyId == keyId && x.LastProviderCallAt >= since && x.ProviderCallCount > 0)
            .Select(x => new { Count = x.ProviderCallCount, At = x.LastProviderCallAt!.Value }).ToArrayAsync(cancellationToken);
        var events = await db.SessionCaptureEvents.IgnoreQueryFilters().Where(x => x.AccessKeyId == keyId && x.Phase == "user" && x.LastProviderCallAt >= since && x.ProviderCallCount > 0)
            .Select(x => new { Count = x.ProviderCallCount, At = x.LastProviderCallAt!.Value }).ToArrayAsync(cancellationToken);
        return WaitBoundary(routes.Concat(events).Select(x => (x.Count, x.At)), maxCalls, now);
    }

    /// <summary>Recheck after the authorization locks, before reserving either routing call.</summary>
    internal static BudgetReservation? RoutingDenied(string? version, SessionCaptureOptions settings) =>
        InlineProject.IsInline(version) && !settings.EnableInlineProjectRouting ? new("no_match") : null;

    internal static BudgetReservation Defer(DateTimeOffset until, DateTimeOffset? expires) =>
        expires <= until ? new("expired") : new("wait", until);

    // Each contributing row releases its cumulative reservations together at the end of its window.
    internal static DateTimeOffset? WaitBoundary(IEnumerable<(int Count, DateTimeOffset At)> rows,
        int maxCalls, DateTimeOffset now)
    {
        var contributors = rows.Where(x => x.At >= now.AddHours(-1) && x.Count > 0).ToArray();
        return contributors.Sum(x => (long)x.Count) < maxCalls ? null :
            contributors.Min(x => x.At).AddHours(1).AddMilliseconds(1);
    }

}
