using System.Text.RegularExpressions;
using System.Text;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.Contexts.Contracts;
using ContextDepot.Application.Shared.Safety.Contracts;
using ContextDepot.Application.Workspaces.Contracts;
using ContextDepot.Application.Workspaces.Enums;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Domain.Workspaces;
using ContextDepot.Infrastructure.Access;
using ContextDepot.Infrastructure.Repositories;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Keep proposed projects in the encrypted inbox until first knowledge can commit with the grant.</summary>
public sealed partial class SessionWorkspacePreparation(ContextDepotDbContext db, IServiceScopeFactory scopes,
    ISessionCaptureCallBudget budget, IMemoryExtractionService extraction, ISecretDetector secrets,
    IOptionsMonitor<SessionCaptureOptions> options, CaptureVerification verification, ICaptureEvidenceProtector evidenceProtector,
    ISessionContentProtector protector, InferenceRuntimeSnapshotAccessor latest, ScopedInferenceRuntimeSnapshot runtime,
    ICaptureMetrics? metrics = null, IOptionsSnapshot<SessionCaptureOptions>? snapshot = null)
{
    /// <summary>Atomically checkpoint the selected project and invalidate the short routing lease.</summary>
    internal async Task<RouteLease?> BeginAsync(RouteLease lease, RouteDecision decision, CancellationToken ct)
    {
        if (lease.EncryptedProgress is not null) return lease;
        var progress = new CaptureProgress { Project = decision.Preparation };
        var encrypted = protector.Protect(System.Text.Json.JsonSerializer.Serialize(progress, CapturePlanCodec.Json));
        var token = Guid.NewGuid();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await SessionCaptureLocks.LockKeyAsync(db, lease.Locator.KeyId, ct);
        await SessionAccessGuard.EnsureAutomaticCaptureAsync(db, lease.Locator.KeyId, ct);
        var now = await SessionCaptureLocks.NowAsync(db, ct);
        if (!options.CurrentValue.Enabled) return null;
        var deadline = now.AddSeconds(options.CurrentValue.ExtractionTimeoutSeconds + 60);
        if (deadline > lease.ExpiresAt) deadline = lease.ExpiresAt;
        var changed = await db.SessionCaptureTurnRoutes.IgnoreQueryFilters().Where(r => r.Id == lease.Locator.RouteId &&
            r.AccessKeyId == lease.Locator.KeyId && r.State == "resolving" && r.EncryptedProgress == null &&
            r.LeaseToken == lease.LeaseToken && r.LeaseUntil > now && r.ExpiresAt > now)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.LeaseToken, token).SetProperty(x => x.LeaseUntil, deadline)
                .SetProperty(x => x.EncryptedProgress, encrypted).SetProperty(x => x.ProcessingStage, "extraction")
                .SetProperty(x => x.ResolverVersion, decision.ResolverVersion), ct);
        if (changed != 1) return null;
        await transaction.CommitAsync(ct);
        return lease with { LeaseToken = token, LeaseUntil = deadline, EncryptedProgress = encrypted };
    }

    /// <summary>Resume extraction or verification and stage first knowledge without a separate workspace commit.</summary>
    public async Task<RouteDecision> PrepareAsync(RouteLease lease, RouteDecision decision, CancellationToken cancellationToken)
    {
        if (lease.AssistantContent is null || decision.Preparation is not { } preparation)
            return new("permanent_failure", ResultCode: "invalid_routing_response");

        var validator = new ExtractionPlanValidator(secrets, snapshot?.Value ?? options.CurrentValue);
        if (!validator.CanSend(lease.UserContent) || !validator.CanSend(lease.AssistantContent)) return new("sensitive");
        var remaining = lease.LeaseUntil - await SessionCaptureLocks.NowAsync(db, cancellationToken);
        if (remaining <= TimeSpan.Zero) return new("transient_failure", ResultCode: "lease_lost");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Min(remaining.TotalSeconds, options.CurrentValue.ExtractionTimeoutSeconds)));
        var ct = timeout.Token;

        var locator = lease.Locator;
        var owner = new CaptureWorkLease(locator.KeyId, "route", locator.RouteId, lease.LeaseToken);
        var progress = verification.Read(lease.EncryptedProgress);
        if (progress.Project != preparation) return Unavailable();
        var plan = progress.ProjectPlan;
        if (plan is null)
        {
            var reservation = await budget.TryReserveAsync(owner, ProviderCallKind.ExtractionChat, ct);
            if (reservation.Status != "granted") return SessionCapturePolicy.ReservationDecision(reservation);
            plan = await MemoryCaptureProcessor.ExtractPlanAsync(extraction, validator,
                lease.UserContent, lease.AssistantContent, metrics, ct);
            if (plan is null) return new("permanent_failure", ResultCode: "invalid_extraction_response");
            if (!validator.MatchesSource(plan, lease.UserContent)) return Unavailable();
            verification.BindPlan(progress, plan);
            progress.ProjectPlan = plan;
            progress.PlanHash = CapturePlanCodec.Hash(CapturePlanCodec.Serialize(plan));
            await verification.SaveAsync(owner, progress, ct, extracted: true);
            metrics?.Plan(plan);
        }
        if (plan.Candidates.Any(x => !validator.Safe(x))) return new("sensitive");
        if (progress.PlanHash != CapturePlanCodec.Hash(CapturePlanCodec.Serialize(plan))) return Unavailable();
        RouteDecision Nothing() => new("no_memory", ResultCode: plan.Candidates.Count + (plan.Rejected?.Count ?? 0) == 0
            ? "no_durable_knowledge" : "no_eligible_memory", ResolverVersion: decision.ResolverVersion);
        if (plan.Candidates.Count == 0) return Nothing();
        if (plan.Candidates.Any(candidate => !candidate.Evidence.Any(fragment =>
                RoutingCandidatePolicy.ContainsExact(fragment.Text, preparation.Name))))
            return new("no_match", ResolverVersion: decision.ResolverVersion);

        // Verify before any workspace, binding or grant can be persisted.
        owner = owner with { PlanHash = progress.PlanHash };
        if (plan.Candidates.Any(x => !progress.Verdicts.ContainsKey(x.Index)))
            await verification.SaveAsync(owner, progress, ct);
        var check = await verification.VerifyAsync(owner, progress, plan.Candidates, lease.UserContent, plan, ct);
        if (check?.Status == "incomplete") return new("transient_failure", ResultCode: "invalid_verification_response");
        if (check is not null) return SessionCapturePolicy.ReservationDecision(check);
        if (!plan.Candidates.Any(x => progress.Verdicts.GetValueOrDefault(x.Index) == "supported")) return Nothing();
        var started = await db.SessionCaptureTurnRoutes.IgnoreQueryFilters().Where(r => r.Id == locator.RouteId &&
            r.AccessKeyId == locator.KeyId && r.State == "resolving" && r.LeaseToken == lease.LeaseToken &&
            r.PersistenceAttemptCount < options.CurrentValue.PersistenceMaxAttempts)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.ProcessingStage, "persistence")
                .SetProperty(x => x.PersistenceAttemptCount, x => x.PersistenceAttemptCount + 1), ct);
        if (started != 1) return new("permanent_failure", ResultCode: "retry_exhausted");

        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ContextDepotDbContext>();
        await using var transaction = await store.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await SessionCaptureLocks.LockKeyAsync(store, locator.KeyId, ct);
        var route = await store.SessionCaptureTurnRoutes.FromSqlInterpolated(
            $"SELECT * FROM public.session_capture_turn_routes WHERE id={locator.RouteId} FOR UPDATE")
            .IgnoreQueryFilters().SingleAsync(ct);
        var now = await SessionCaptureLocks.NowAsync(store, ct);
        if (route.AccessKeyId != locator.KeyId || route.State != "resolving" || route.LeaseToken != lease.LeaseToken ||
            route.LeaseUntil <= now || route.ExpiresAt <= now || !options.CurrentValue.Enabled) return Unavailable();
        var key = await store.AccessKeys.IgnoreQueryFilters().AsNoTracking()
            .Include(item => item.WorkspaceGrants).SingleOrDefaultAsync(item => item.Id == locator.KeyId && item.RevokedAt == null, ct);
        if (key is null) return Unavailable();
        var grants = key.WorkspaceGrants.Select(item => item.WorkspaceId).ToArray();
        if (preparation.ParentId is Guid requestedParent ? !grants.Contains(requestedParent) : !key.CanCreateRootWorkspaces)
            return Unavailable();
        scope.ServiceProvider.GetRequiredService<WorkspaceAccessContext>().Initialize(new(key.Id, grants, grants, key.CanCreateRootWorkspaces, key.AccessVersion));
        var workspaces = scope.ServiceProvider.GetRequiredService<IWorkspaceAppService>();
        var slug = ProjectSlug(preparation.Name);
        var path = slug;
        if (preparation.ParentId is Guid parentId)
        {
            var parent = await workspaces.GetAsync(parentId, ct);
            if (parent is null) return Unavailable();
            path = $"{parent.Path}/{slug}";
        }
        var ensured = await workspaces.EnsureAsync(new(new(WorkspaceSubjectType.Project, slug), path, preparation.Name), ct);
        var workspace = ensured.Workspace;
        if (!workspace.Path.Equals(path, StringComparison.OrdinalIgnoreCase) ||
            !workspace.Name.Equals(preparation.Name, StringComparison.OrdinalIgnoreCase)) return Unavailable();
        if (ensured.Outcome != EnsureWorkspaceOutcome.Created)
        {
            // Roll back any tentative binding, then use the ordinary existing-space comparison path.
            return new("resolved", workspace.Id, ResolverVersion: decision.ResolverVersion, Plan: plan);
        }
        await SessionAccessGuard.EnsureAsync(store, locator.KeyId, workspace.Id, ct);
        var messages = await store.SessionCaptureInboxEvents.IgnoreQueryFilters().Where(e => e.TurnRouteId == route.Id).ToArrayAsync(ct);
        var input = messages.Single(x => x.Phase == "user");
        var reply = messages.Single(x => x.Phase == "assistant");
        if (messages.Length != 2 || input.ContentHash != lease.UserContentHash ||
            reply.ContentHash != CapturePlanCodec.Hash(lease.AssistantContent)) return Unavailable();
        var turn = new CapturedTurn(input.Id, reply.Id, locator.KeyId, workspace.Id, lease.LeaseUntil,
            lease.UserContent, lease.AssistantContent, route.Agent, lease.LeaseToken, route.ExpiresAt, plan);
        var items = MemoryCaptureProcessor.Prepare(scope.ServiceProvider.GetRequiredService<IContextAppService>(), turn, path);
        var independent = options.CurrentValue.EnableIndependentAttributes;
        var outcomes = CaptureQualityPolicy.Decide(plan, items,
            plan.Candidates.ToDictionary(x => x.Index, x => new CaptureCandidateOutcome(x.Index, "created")), progress.Verdicts,
            independentAttributes: independent);
        if (!outcomes.Any(x => x.Outcome == "created")) return Nothing();
        foreach (var message in messages)
        {
            var row = new SessionCaptureEvent
            {
                Id = message.Id,
                AccessKeyId = locator.KeyId,
                WorkspaceId = workspace.Id,
                Agent = route.Agent,
                ClientSessionId = route.ClientSessionId,
                TurnId = route.TurnId,
                Phase = message.Phase,
                EventId = message.EventId,
                ContentHash = message.ContentHash,
                EncryptedContent = message.EncryptedContent,
                CreatedAt = route.CreatedAt,
                CaptureExpiresAt = route.ExpiresAt,
                NextAttemptAt = now
            };
            if (message.Phase == "user")
            {
                row.ExtractedAt = progress.ExtractedAt;
                row.VerifiedAt = progress.VerifiedAt;
                row.ExtractorVersion = plan.Version;
                row.ProcessingStage = "persistence";
                SessionCapturePolicy.TransferAttempts(route, row);
                var reviews = scope.ServiceProvider.GetRequiredService<ReviewCapture>();
                reviews.Attach(row, plan, outcomes, progress.Verdicts, [], storePlan: true);
                CaptureBatch.Stage(store, evidenceProtector, turn, row, items, outcomes);
                reviews.BindDiagnosis(row, outcomes, [], progress.Verdicts);
            }
            SessionCapturePolicy.Complete(row, "saved", SessionCaptureDisposition.Completed, 0, now);
            store.SessionCaptureEvents.Add(row);
            message.EncryptedContent = null;
            message.ContentPurgedAt = now;
        }
        route.WorkspaceId = workspace.Id;
        route.InitialRouting ??= "resolved";
        route.State = "promoted";
        route.ResolverVersion = decision.ResolverVersion;
        route.ResolvedAt = route.PromotedAt = now;
        route.EncryptedProgress = route.EncryptedRoutingVector = route.RoutingVectorHash = route.RoutingEmbeddingFingerprint = null;
        route.LeaseToken = null;
        route.LeaseUntil = null;
        await store.SaveChangesAsync(ct);
        now = await SessionCaptureLocks.NowAsync(store, ct);
        if (latest.Current.Chat?.ModelName != runtime.Value.Chat?.ModelName ||
            latest.Current.Chat?.Endpoint != runtime.Value.Chat?.Endpoint)
            return new("transient_failure", ResultCode: "knowledge_changed");
        if (CaptureBatch.CommitFailure(turn, now, options.CurrentValue, independent, recover: null) is { } failure)
            return new("transient_failure", ResultCode: failure);
        await transaction.CommitAsync(ct);
        metrics?.Committed(outcomes);
        return new("committed", workspace.Id);
    }

    private static RouteDecision Unavailable() => new("permanent_failure", ResultCode: "workspace_unavailable");

    private static string ProjectSlug(string name)
    {
        var normalized = name.Normalize(NormalizationForm.FormC);
        if (SlugSource().IsMatch(normalized))
        {
            var slug = SlugSeparator().Replace(CamelBoundary().Replace(normalized, "$1-$2").ToLowerInvariant(), "-").Trim('-');
            if (slug.Length <= 100) return slug;
        }
        return $"project-{CapturePlanCodec.Hash(normalized)[..20].ToLowerInvariant()}";
    }

    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9._ -]*$")]
    private static partial Regex SlugSource();

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex CamelBoundary();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugSeparator();
}
