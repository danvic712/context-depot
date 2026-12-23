using System.ClientModel;
using ContextDepot.Application.Shared.Safety.Contracts;
using System.Net;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Workspaces;
using ContextDepot.Infrastructure.Access;
using ContextDepot.Infrastructure.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ContextDepot.Infrastructure.AgentSessions;

public sealed class SessionCaptureCycleRunner(IServiceScopeFactory scopes,
    IOptionsMonitor<SessionCaptureOptions> options, ILogger<SessionCaptureCycleRunner> logger, TimeProvider? timeProvider = null)
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly SemaphoreSlim serial = new(1);
    private bool routeNext;

    /// <summary>Run scheduled maintenance and bounded processing.</summary>
    public Task RunAsync(CancellationToken cancellationToken) => RunBatchAsync(true, cancellationToken);

    /// <summary>Process a coalesced notification without repeating retention cleanup.</summary>
    public Task WakeAsync(CancellationToken cancellationToken) => RunBatchAsync(false, cancellationToken);

    private async Task RunBatchAsync(bool maintenance, CancellationToken cancellationToken)
    {
        await serial.WaitAsync(cancellationToken);
        try
        {
            await PrepareAsync(maintenance, cancellationToken);
            var started = clock.GetTimestamp();
            var empty = 0;
            var claimed = 0;
            while (options.CurrentValue.Enabled && empty < 2 && claimed < 8 && clock.GetElapsedTime(started) < TimeSpan.FromSeconds(20))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var routing = routeNext;
                routeNext = !routing;
                var worked = routing ? await RouteAsync(cancellationToken) : await ExtractAsync(cancellationToken);
                if (worked) { claimed++; empty = 0; }
                else empty++;
            }
        }
        finally { serial.Release(); }
    }

    private async Task PrepareAsync(bool maintenance, CancellationToken cancellationToken)
    {
        if (maintenance)
        {
            await using var cleanupScope = InternalScope();
            await cleanupScope.ServiceProvider.GetRequiredService<ISessionCaptureRepository>().CleanupAsync(cancellationToken);
            await cleanupScope.ServiceProvider.GetRequiredService<ISessionCaptureInboxRepository>().CleanupAsync(256, cancellationToken);
        }
        if (!options.CurrentValue.Enabled) return;
        RouteLocator[] promotable;
        await using (var scan = InternalScope())
            promotable = (await scan.ServiceProvider.GetRequiredService<ISessionCaptureInboxRepository>().FindPromotableAsync(16, cancellationToken)).ToArray();
        foreach (var locator in promotable)
        {
            await using var promoteScope = InternalScope();
            await promoteScope.ServiceProvider.GetRequiredService<ISessionCaptureInboxRepository>().PromoteAsync(locator, cancellationToken);
        }
    }

    private async Task<bool> ExtractAsync(CancellationToken cancellationToken)
    {
        await using var queueScope = InternalScope();
        var metrics = queueScope.ServiceProvider.GetService<ICaptureMetrics>();
        var queue = queueScope.ServiceProvider.GetRequiredService<ISessionCaptureRepository>();
        var turn = await queue.ClaimAsync(cancellationToken);
        if (turn is null) return false;
        var startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        async Task FinishAsync(CaptureProcessingResult result)
        {
            var persisted = result.Committed ? result.Disposition :
                await queue.FinishAsync(turn, result, cancellationToken);
            metrics?.Observe("processing", persisted?.ToString() ?? "lease_lost", startedAt);
        }

        try
        {
            await using var processingScope = scopes.CreateAsyncScope();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(options.CurrentValue.ExtractionTimeoutSeconds));
            var result = await processingScope.ServiceProvider.GetRequiredService<MemoryCaptureProcessor>().ProcessAsync(turn, timeout.Token);
            await FinishAsync(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (ContextDepotApplicationException exception) when (exception.ErrorCode is ApplicationErrorCodes.WorkspaceUnavailable or ApplicationErrorCodes.SessionUnavailable or ApplicationErrorCodes.SessionCaptureLeaseLost)
        {
            await FinishAsync(new(SessionCaptureDisposition.Completed, "skipped_unauthorized"));
        }
        catch (Exception exception)
        {
            var disposition = ShouldRetry(exception) ? SessionCaptureDisposition.Retry : SessionCaptureDisposition.Failed;
            logger.LogWarning("Session capture processing failed with disposition {Disposition}.", disposition);
            var code = exception switch
            {
                InvalidOperationException { Message: InfrastructureErrorCodes.SessionMemoryChatUnavailable } => "chat_unavailable",
                System.Text.Json.JsonException => "invalid_extraction_response",
                InvalidOperationException { Message: InfrastructureErrorCodes.SessionMemoryContentUnavailable } => "content_unavailable",
                System.Security.Cryptography.CryptographicException => "content_unavailable",
                ContextDepotApplicationException { ErrorCode: ApplicationErrorCodes.ContextCreateOnlyCapacity } => "capacity_deferred",
                _ => "extraction_failed"
            };
            await FinishAsync(new(disposition, disposition == SessionCaptureDisposition.Retry ? null : code, code));
        }
        return true;
    }

    private async Task<bool> RouteAsync(CancellationToken cancellationToken)
    {
        RouteLocator[] locators;
        await using (var scan = InternalScope())
            locators = (await scan.ServiceProvider.GetRequiredService<ISessionCaptureInboxRepository>().FindRoutingCandidatesAsync(64, cancellationToken)).ToArray();
        foreach (var locator in locators)
        {
            await using var workScope = InternalScope();
            var inbox = workScope.ServiceProvider.GetRequiredService<ISessionCaptureInboxRepository>();
            var metrics = workScope.ServiceProvider.GetService<ICaptureMetrics>();
            var lease = await inbox.TryClaimRouteAsync(locator, cancellationToken);
            if (lease is null) continue;
            var startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            RouteDecision decision;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(options.CurrentValue.RoutingTimeoutSeconds));
                var snapshot = await SnapshotAsync(workScope.ServiceProvider.GetRequiredService<ContextDepotDbContext>(), locator, timeout.Token);
                var resumed = lease.EncryptedProgress is null ? null :
                    workScope.ServiceProvider.GetRequiredService<CaptureVerification>().Read(lease.EncryptedProgress).Project;
                var safety = new ExtractionPlanValidator(workScope.ServiceProvider.GetRequiredService<ISecretDetector>());
                decision = !safety.CanSend(lease.UserContent) || !safety.CanSend(lease.AssistantContent)
                    ? new("sensitive") :
                    resumed is not null && (resumed.ParentId is Guid parent
                    ? !snapshot.Workspaces.Any(w => w.Id == parent) : !snapshot.CanCreateRootWorkspaces)
                    ? new("permanent_failure", ResultCode: "skipped_unauthorized") :
                    resumed is not null ? new("prepare", Preparation: resumed) :
                    snapshot.Workspaces.Count == 0 && !snapshot.CanCreateRootWorkspaces
                    ? new("permanent_failure", ResultCode: "skipped_unauthorized") :
                    await workScope.ServiceProvider.GetRequiredService<ISessionWorkspaceRouter>().RouteAsync(lease, snapshot, timeout.Token);
                if (decision.Preparation is not null)
                {
                    var preparation = workScope.ServiceProvider.GetRequiredService<SessionWorkspacePreparation>();
                    var started = await preparation.BeginAsync(lease, decision, cancellationToken);
                    if (started is null)
                    {
                        metrics?.Observe("routing", "lease_lost", startedAt);
                        return true;
                    }
                    if (resumed is null) metrics?.Observe("routing", "prepare");
                    lease = started;
                    decision = await preparation.PrepareAsync(lease, decision, cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception exception)
            {
                var transient = ShouldRetry(exception) || exception is
                    DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } or
                    ContextDepotApplicationException { ErrorCode: ApplicationErrorCodes.WorkspaceConcurrencyConflict };
                decision = new(transient ? "transient_failure" : "permanent_failure", ResultCode:
                    exception is System.Text.Json.JsonException ? "invalid_routing_response" : "routing_unavailable");
                logger.LogWarning("Session routing failed with transient={Transient}.", transient);
            }
            var outcome = decision.Decision == "committed" ? RouteCompletion.Committed :
                await inbox.CompleteRouteAsync(lease, decision, cancellationToken);
            metrics?.Observe("routing", System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(outcome.ToString()), startedAt);
            if (outcome == RouteCompletion.Resolved) await inbox.PromoteAsync(locator, cancellationToken);
            return true;
        }
        return false;
    }

    private static async Task<AuthorizedWorkspaceSnapshot> SnapshotAsync(ContextDepotDbContext db, RouteLocator locator, CancellationToken ct)
    {
        var access = await db.AccessKeys.IgnoreQueryFilters().Where(k => k.Id == locator.KeyId && k.RevokedAt == null)
            .Select(k => new { k.CanCreateRootWorkspaces, Grants = k.WorkspaceGrants.Select(g => g.WorkspaceId).ToArray() })
            .SingleOrDefaultAsync(ct);
        if (access is null) return new(locator.KeyId, []);
        if (access.Grants.Length == 0) return new(locator.KeyId, [], access.CanCreateRootWorkspaces);
        var all = await db.Workspaces.IgnoreQueryFilters().AsNoTracking().ToArrayAsync(ct);
        var paths = new WorkspaceTopology(all.Select(w => new WorkspaceTreeNode(w.Id, w.ParentWorkspaceId, w.Slug))).Paths;
        return new(locator.KeyId, all.Where(w => access.Grants.Contains(w.Id)).OrderBy(w => w.Id).Take(513)
            .Select(w => new RoutingWorkspace(w.Id, w.Name, paths[w.Id], w.Description)).ToArray(), access.CanCreateRootWorkspaces);
    }

    private AsyncServiceScope InternalScope()
    {
        var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<WorkspaceAccessContext>().AllowInternalAccess();
        return scope;
    }

    private static bool ShouldRetry(Exception exception) => exception switch
    {
        OperationCanceledException => true,
        HttpRequestException httpException => httpException.StatusCode is null || IsTransientStatus((int)httpException.StatusCode.Value),
        ClientResultException providerException => IsTransientStatus(providerException.Status),
        DbUpdateException { InnerException: PostgresException { ConstraintName: "ux_context_items_active_key" } } => true,
        NpgsqlException databaseException => databaseException.IsTransient,
        DbUpdateException { InnerException: NpgsqlException databaseException } => databaseException.IsTransient,
        InvalidOperationException { Message: InfrastructureErrorCodes.SessionMemoryChatUnavailable } => true,
        ContextDepotApplicationException { ErrorCode: ApplicationErrorCodes.ContextCreateOnlyCapacity } => true,
        _ => false
    };

    private static bool IsTransientStatus(int status) => status is (int)HttpStatusCode.RequestTimeout or (int)HttpStatusCode.TooManyRequests || status >= 500;
}
