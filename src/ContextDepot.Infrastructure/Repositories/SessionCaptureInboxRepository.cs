using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using ContextDepot.Application.Shared.Safety.Contracts;
using System.Text;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Infrastructure.AgentSessions;
using ContextDepot.Application.Workspaces;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

namespace ContextDepot.Infrastructure.Repositories;

public sealed partial class SessionCaptureInboxRepository(ContextDepotDbContext db, ISessionContentProtector protector,
    IOptionsMonitor<SessionCaptureOptions> options, ScopedInferenceRuntimeSnapshot runtime,
    ILogger<SessionCaptureInboxRepository> logger, ISecretDetector secrets, IHttpContextAccessor? http = null,
    IOptionsMonitor<Dictionary<string, CaptureHostRegistration>>? registrations = null) : ISessionCaptureInboxRepository
{
    public async Task<SessionCaptureReceipt> AcceptAsync(AuthorizedCaptureEnvelope envelope, CancellationToken cancellationToken)
    {
        var first = envelope.Messages[0];
        db.ChangeTracker.Clear();
        var header = http?.HttpContext?.Request.Headers[CaptureHostProof.Header].ToString();
        var isolation = string.IsNullOrEmpty(header) ? System.Data.IsolationLevel.ReadCommitted : System.Data.IsolationLevel.Serializable;
        await using var transaction = await db.Database.BeginTransactionAsync(isolation, cancellationToken);
        await LockKeyAsync(first.AccessKeyId, cancellationToken);
        if (!options.CurrentValue.Enabled) return new("disabled");
        try { await SessionAccessGuard.EnsureAutomaticCaptureAsync(db, first.AccessKeyId, cancellationToken); }
        catch (ContextDepotApplicationException) { throw Unavailable(); }
        var now = await NowAsync(cancellationToken);
        if (!options.CurrentValue.Enabled) return new("disabled");
        if (await db.AgentSessions.IgnoreQueryFilters().AnyAsync(s => s.AccessKeyId == first.AccessKeyId &&
            s.Agent == first.Agent && s.ClientSessionId == first.ClientSessionId, cancellationToken))
            throw new ContextDepotApplicationException(ApplicationErrorCodes.SessionUnavailable);
        var route = await db.SessionCaptureTurnRoutes.IgnoreQueryFilters().SingleOrDefaultAsync(r => r.AccessKeyId == first.AccessKeyId && r.Agent == first.Agent && r.ClientSessionId == first.ClientSessionId && r.TurnId == first.TurnId, cancellationToken);
        var existing = await db.SessionCaptureInboxEvents.IgnoreQueryFilters().Where(e => e.AccessKeyId == first.AccessKeyId && e.Agent == first.Agent && e.ClientSessionId == first.ClientSessionId &&
            (e.TurnId == first.TurnId || envelope.Messages.Select(m => m.EventId).Contains(e.EventId))).ToArrayAsync(cancellationToken);
        foreach (var message in envelope.Messages)
        {
            var matches = existing.Where(e => e.EventId == message.EventId || (e.TurnId == message.TurnId && e.Phase == message.Phase)).ToArray();
            if (matches.Any(e => e.TurnId != message.TurnId || e.Phase != message.Phase || e.EventId != message.EventId || e.ContentHash != message.ContentHash)) throw Conflict();
        }
        if (route?.State != "promoted" && await db.SessionCaptureEvents.IgnoreQueryFilters().AnyAsync(e => e.AccessKeyId == first.AccessKeyId && e.Agent == first.Agent && e.ClientSessionId == first.ClientSessionId &&
            (e.TurnId == first.TurnId || envelope.Messages.Select(m => m.EventId).Contains(e.EventId)), cancellationToken)) throw Conflict();
        var proof = string.IsNullOrEmpty(header) || registrations is null ? null :
            CaptureHostProof.Verify(header, registrations.CurrentValue, envelope, now);
        if (!string.IsNullOrEmpty(header) && proof is null) throw Unavailable();
        if (route is not null && route.HostRevision != proof?.Node) throw Conflict();
        var firstDelivery = route is null;
        ProjectSuggestion? suggestion = null;
        if (route is null)
        {
            DateTimeOffset? confirmationUntil = null;
            if (options.CurrentValue.EnableWorkspaceRecovery)
            {
                // Serialize admission with opt-out and window changes without locking unrelated turns.
                var limits = await db.Database.SqlQueryRaw<int>("""
                    SELECT CASE WHEN value='true'::jsonb THEN 24 ELSE (value::text)::int END AS "Value"
                    FROM public.application_settings
                    WHERE key IN ('AgentSessions:EnableWorkspaceRecovery','AgentSessions:WorkspaceRecoveryHours')
                      AND value <> 'false'::jsonb ORDER BY key FOR SHARE
                    """).ToArrayAsync(cancellationToken);
                if (limits.Length == 2)
                    confirmationUntil = now.AddHours(Math.Min(limits.Min(), WorkspaceRecoveryPolicy.Hours(options.CurrentValue)));
            }
            route = new SessionCaptureTurnRoute
            {
                Id = Guid.NewGuid(),
                AccessKeyId = first.AccessKeyId,
                Agent = first.Agent,
                ClientSessionId = first.ClientSessionId,
                TurnId = first.TurnId,
                CreatedAt = now,
                ExpiresAt = now.AddHours(options.CurrentValue.RetentionHours),
                NextAttemptAt = now,
                HostRevision = proof?.Node,
                ConfirmationUntil = confirmationUntil,
                State = "waiting_user"
            };
            db.SessionCaptureTurnRoutes.Add(route);
        }
        if (route.ExpiresAt <= now && route.State is not ("promoted" or "skipped" or "failed"))
            Terminate(route, existing, now, "skipped", "skipped_expired");
        var additions = envelope.Messages.Where(m => !existing.Any(e => e.Phase == m.Phase && e.TurnId == m.TurnId)).ToArray();
        var terminal = route.State is "skipped" or "failed";
        if (route.State == "promoted" && additions.Length > 0) throw Conflict();
        if (!terminal && !envelope.Sensitive && additions.Length > 0)
        {
            var pendingInbox = await db.SessionCaptureInboxEvents.IgnoreQueryFilters().CountAsync(e => e.AccessKeyId == first.AccessKeyId &&
                db.SessionCaptureTurnRoutes.IgnoreQueryFilters().Any(r => r.Id == e.TurnRouteId && r.State != "skipped" && r.State != "failed" && r.State != "promoted"), cancellationToken);
            var pendingQueue = await db.SessionCaptureEvents.IgnoreQueryFilters().CountAsync(e => e.AccessKeyId == first.AccessKeyId &&
                (e.Status == "pending" || e.Status == "processing"), cancellationToken);
            if (pendingInbox + pendingQueue + additions.Length > options.CurrentValue.MaxPendingEventsPerKey)
                throw new ContextDepotApplicationException(ApplicationErrorCodes.SessionCaptureCapacity);
        }
        foreach (var message in additions)
        {
            message.TurnRouteId = route.Id;
            message.CreatedAt = now;
            if (terminal || envelope.Sensitive) { message.EncryptedContent = null; message.ContentPurgedAt = now; }
            db.SessionCaptureInboxEvents.Add(message);
        }
        var all = existing.Where(e => e.TurnRouteId == route.Id).Concat(additions).ToArray();
        if (!terminal && route.State != "promoted")
        {
            if (envelope.Sensitive) Terminate(route, all, now, "skipped", "skipped_sensitive");
            else if (route.State == "waiting_user" && all.Any(e => e.Phase == "user")) route.State = "pending";
        }
        if (firstDelivery && proof != null && route.State == "pending")
            suggestion = await LinkAtAdmissionAsync(route, all, proof, new ExtractionPlanValidator(secrets), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (firstDelivery && proof is not null)
        {
            var commitTime = await NowAsync(cancellationToken);
            var settings = options.CurrentValue;
            if (!settings.Enabled || route.ExpiresAt <= commitTime || commitTime.ToUnixTimeSeconds() > proof.IssuedAt + 30)
                throw Unavailable();
            if (route.RecoveryAction == "clarifier")
            {
                var source = db.SessionCaptureTurnRoutes.Local.Single(r => r.Id == route.HostParentId);
                if (!WorkspaceRecoveryPolicy.WithinWindow(source, settings, commitTime)) throw Unavailable();
            }
        }
        await transaction.CommitAsync(cancellationToken);
        var receipt = all.Single(e => e.Phase == first.Phase);
        return new(route.State is "skipped" or "failed" ? "skipped" : "accepted", receipt.Id, route.Id, route.State == WorkspaceRecoveryPolicy.Waiting ? null : route.ResultCode)
        {
            ProjectSuggestion = suggestion,
            LinkUntil = route.ExpiresAt,
            BecameReady = additions.Length > 0 && all.Length == 2 && route.State is "pending" or "resolved"
        };
    }

    public async Task<IReadOnlyList<RouteLocator>> FindRoutingCandidatesAsync(int limit, CancellationToken cancellationToken)
    {
        var now = await NowAsync(cancellationToken);
        return await db.SessionCaptureTurnRoutes.IgnoreQueryFilters().AsNoTracking().Where(r =>
            ((r.State == "pending" && r.NextAttemptAt <= now) || (r.State == "resolving" && r.LeaseUntil < now)) &&
            db.SessionCaptureInboxEvents.IgnoreQueryFilters().Count(e => e.TurnRouteId == r.Id) == 2)
            .OrderBy(r => r.NextAttemptAt).ThenBy(r => r.CreatedAt).ThenBy(r => r.Id).Take(Math.Min(limit, 64))
            .Select(r => new RouteLocator(r.AccessKeyId, r.Id)).ToArrayAsync(cancellationToken);
    }

    /// <summary>Read current grants and paths, locking the hierarchy during the inline commit.</summary>
    internal static async Task<AuthorizedWorkspaceSnapshot> SnapshotAsync(ContextDepotDbContext db, RouteLocator locator, CancellationToken cancellationToken)
    {
        var access = await db.AccessKeys.IgnoreQueryFilters().Where(k => k.Id == locator.KeyId && k.RevokedAt == null)
            .Select(k => new { k.CanCreateRootWorkspaces, Grants = k.WorkspaceGrants.Select(g => g.WorkspaceId).ToArray() })
            .SingleOrDefaultAsync(cancellationToken);
        if (access is null) return new(locator.KeyId, []);
        if (access.Grants.Length == 0) return new(locator.KeyId, [], access.CanCreateRootWorkspaces);
        var ids = access.Grants.Order().Take(513).ToArray();
        var rows = await db.Workspaces.IgnoreQueryFilters().AsNoTracking().ToArrayAsync(cancellationToken);
        var topology = new WorkspaceTopology(rows.Select(w => new WorkspaceTreeNode(w.Id, w.ParentWorkspaceId, w.Slug)));
        if (db.Database.CurrentTransaction is not null)
        {
            // Under serializable isolation a concurrent rename or move must invalidate this snapshot.
            var ancestors = topology.AncestorsIncludingSelf(ids).ToArray();
            await db.Database.SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM public.workspaces WHERE id = ANY({ancestors}) ORDER BY id FOR SHARE
                """).ToArrayAsync(cancellationToken);
        }
        var granted = ids.ToHashSet();
        return new(locator.KeyId, rows.Where(w => granted.Contains(w.Id)).OrderBy(w => w.Id)
            .Select(w => new RoutingWorkspace(w.Id, w.Name, topology.Paths[w.Id], w.Description, w.ProjectAliases.Length == 0 ? null : w.ProjectAliases)).ToArray(), access.CanCreateRootWorkspaces);
    }

    public async Task<RouteLease?> TryClaimRouteAsync(RouteLocator locator, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await TryLockKeyAsync(locator, cancellationToken)) return null;
        var route = await LockRouteAsync(locator, cancellationToken);
        var now = await NowAsync(cancellationToken);
        if (route is null || !options.CurrentValue.Enabled ||
            !((route.State == "pending" && route.NextAttemptAt <= now) || (route.State == "resolving" && route.LeaseUntil < now))) return null;
        var messages = await MessagesAsync(route.Id, cancellationToken);
        if (route.ExpiresAt <= now) Terminate(route, messages, now, "skipped", messages.Length == 2 ? "skipped_expired" : "skipped_incomplete");
        else if (messages.Length != 2) return null;
        else if (route.InitialRouting is not null && !WorkspaceRecoveryPolicy.CanWait(route, options.CurrentValue, now))
            Terminate(route, messages, now, "skipped", route.InitialRouting);
        else if (Exhausted(route)) Terminate(route, messages, now, "failed", "retry_exhausted");
        else if (!await AuthorizedAsync(locator.KeyId, null, cancellationToken)) Terminate(route, messages, now, "skipped", "skipped_unauthorized");
        else
        {
            var user = messages.SingleOrDefault(m => m.Phase == "user");
            string text;
            string assistant;
            try
            {
                text = Decrypt(user);
                assistant = Decrypt(messages.SingleOrDefault(m => m.Phase == "assistant"));
            }
            catch (CryptographicException)
            {
                Terminate(route, messages, now, "failed", "content_unavailable");
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return null;
            }
            // Stop before a provider call, including retries with saved routing progress.
            if (RoutingEvidence.RefusesAssignment(text))
            {
                Terminate(route, messages, now, "skipped", "workspace_no_match");
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return null;
            }
            var inlineEnabled = options.CurrentValue.EnableInlineProjectRouting;
            var semantic = runtime.Value.Embedding is not null;
            if (route.EncryptedProgress is null)
                route.ResolverVersion = InlineProject.Pin(route.ResolverVersion, text, inlineEnabled, semantic);
            if (!InlineProject.CanResume(route.ResolverVersion, inlineEnabled, semantic, route.EncryptedProgress is not null))
            {
                Terminate(route, messages, now, "skipped", "workspace_no_match");
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return null;
            }
            route.State = "resolving";
            route.LeaseToken = Guid.NewGuid();
            route.LeaseUntil = now.AddSeconds(route.EncryptedProgress is null
                ? options.CurrentValue.RoutingLeaseSeconds : options.CurrentValue.ExtractionTimeoutSeconds + 60);
            route.LastAttemptAt = now;
            if (route.EncryptedProgress is null) route.AttemptCount++;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(locator, route.LeaseToken.Value, route.LeaseUntil.Value, route.ExpiresAt, text, user!.ContentHash,
                route.EncryptedRoutingVector, route.RoutingVectorHash, route.RoutingEmbeddingFingerprint, assistant, route.EncryptedProgress, route.ResolverVersion, route.InitialRouting is not null);
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<bool> StoreRoutingVectorAsync(RouteLease lease, string encryptedVector, string hash, string fingerprint, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockKeyAsync(lease.Locator.KeyId, cancellationToken);
        var route = await LockRouteAsync(lease.Locator, cancellationToken);
        var now = await NowAsync(cancellationToken);
        if (!ValidLease(route, lease, now) || !options.CurrentValue.Enabled) return false;
        route!.EncryptedRoutingVector = encryptedVector;
        route.RoutingVectorHash = hash;
        route.RoutingEmbeddingFingerprint = fingerprint;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<RouteCompletion> CompleteRouteAsync(RouteLease lease, RouteDecision decision, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var isolation = InlineProject.IsInline(lease.ResolverVersion) || decision.Decision == "resolved"
            ? System.Data.IsolationLevel.Serializable : System.Data.IsolationLevel.ReadCommitted;
        await using var transaction = await db.Database.BeginTransactionAsync(isolation, cancellationToken);
        await LockKeyAsync(lease.Locator.KeyId, cancellationToken);
        var route = await LockRouteAsync(lease.Locator, cancellationToken);
        var now = await NowAsync(cancellationToken);
        if (route is null || route.State != "resolving" || route.LeaseToken != lease.LeaseToken || route.LeaseUntil <= now) return RouteCompletion.LeaseLost;
        var messages = await MessagesAsync(route.Id, cancellationToken);
        var paused = false;
        if (route.ExpiresAt <= now) Terminate(route, messages, now, "skipped", "skipped_expired");
        else if (!await AuthorizedAsync(route.AccessKeyId, decision.WorkspaceId, cancellationToken))
            Terminate(route, messages, now, "skipped", "skipped_unauthorized");
        else if (!options.CurrentValue.Enabled)
        {
            paused = true;
            route.State = "pending"; route.NextAttemptAt = now.AddMinutes(2); ClearLease(route);
        }
        else
        {
            if (route.InitialRouting is not null && !WorkspaceRecoveryPolicy.CanWait(route, options.CurrentValue, now))
                decision = new("expired");
            var inline = InlineProject.IsInline(route.ResolverVersion);
            if (!inline) route.ResolverVersion = decision.ResolverVersion;
            else if (!options.CurrentValue.EnableInlineProjectRouting)
                decision = new("no_match");
            switch (decision.Decision)
            {
                case "resolved" when decision.WorkspaceId is Guid workspaceId:
                    await SessionAccessGuard.EnsureAsync(db, route.AccessKeyId, workspaceId, cancellationToken);
                    now = await NowAsync(cancellationToken);
                    if (!ValidLease(route, lease, now) || !options.CurrentValue.Enabled) return RouteCompletion.LeaseLost;
                    if (!inline && decision.ProjectRevision is not null)
                    {
                        var current = await SnapshotAsync(db, lease.Locator, cancellationToken);
                        now = await NowAsync(cancellationToken);
                        if (!ValidLease(route, lease, now)) return RouteCompletion.LeaseLost;
                        if (lease.ExistingOnly && !WorkspaceRecoveryPolicy.CanWait(route, options.CurrentValue, now))
                        {
                            Terminate(route, messages, now, "skipped", "skipped_expired");
                            break;
                        }
                        if (decision.ProjectRevision != WorkspaceRecoveryPolicy.Revision(current))
                        {
                            decision = decision with { Decision = "ambiguous" };
                            goto case "ambiguous";
                        }
                    }
                    if (inline)
                    {
                        var fresh = await SnapshotAsync(db, lease.Locator, cancellationToken);
                        now = await NowAsync(cancellationToken);
                        var settings = options.CurrentValue;
                        if (!ValidLease(route, lease, now) || !settings.Enabled) return RouteCompletion.LeaseLost;
                        if (lease.ExistingOnly && !WorkspaceRecoveryPolicy.WithinWindow(route, settings, now))
                        {
                            Terminate(route, messages, now, "skipped", "skipped_expired");
                            break;
                        }
                        var rejection = InlineRejection(lease, decision, fresh, settings);
                        if (rejection is not null)
                        {
                            Terminate(route, messages, now, "skipped", rejection);
                            break;
                        }
                    }
                    if (decision.Plan is { } plan)
                    {
                        if (route.PersistenceAttemptCount >= options.CurrentValue.PersistenceMaxAttempts)
                        {
                            Terminate(route, messages, now, "failed", "retry_exhausted");
                            break;
                        }
                        var plaintext = CapturePlanCodec.Serialize(plan);
                        route.EncryptedExtractionPlan = protector.Protect(plaintext);
                        route.ExtractionPlanHash = CapturePlanCodec.Hash(plaintext);
                    }
                    route.InitialRouting ??= "resolved";
                    route.WorkspaceId = workspaceId; route.State = "resolved"; route.ResolvedAt = now; route.ResultCode = null;
                    ClearLease(route); ClearVector(route); break;
                case "sensitive": Terminate(route, messages, now, "skipped", "skipped_sensitive"); break;
                case "no_memory": route.ExtractionReason = decision.ResultCode ?? "no_durable_knowledge"; Terminate(route, messages, now, "skipped", "skipped_no_new_memory"); break;
                case "no_match":
                case "ambiguous":
                    var reason = decision.Decision == "ambiguous" ? "workspace_ambiguous" : "workspace_no_match";
                    if (decision.ResultCode == "workspace_no_match" || inline && !options.CurrentValue.EnableInlineProjectRouting)
                    {
                        Terminate(route, messages, now, "skipped", reason);
                        break;
                    }
                    route.InitialRouting ??= reason;
                    if (WorkspaceRecoveryPolicy.CanWait(route, options.CurrentValue, now) &&
                        messages.Length == 2 && messages.All(m => m.EncryptedContent is not null))
                    {
                        route.State = WorkspaceRecoveryPolicy.Waiting;
                        route.ResultCode = reason;
                        route.LastErrorCode = decision.ResultCode is "no_subject" or "no_candidates" ? decision.ResultCode : null;
                        route.ProjectRevision = decision.ProjectRevision;
                        route.ConfirmationUntil = WorkspaceRecoveryPolicy.Deadline(route, options.CurrentValue);
                        ClearLease(route);
                        ClearVector(route);
                    }
                    else Terminate(route, messages, now, "skipped", reason);
                    break;
                case "expired": Terminate(route, messages, now, "skipped", "skipped_expired"); break;
                case "budget_deferred":
                    if (route.EncryptedProgress is null) route.AttemptCount = Math.Max(0, route.AttemptCount - 1);
                    route.State = "pending"; route.NextAttemptAt = decision.NotBefore ?? now.AddMinutes(2); ClearLease(route); break;
                case "transient_failure" when !Exhausted(route):
                    route.State = "pending"; route.LastErrorCode = decision.ResultCode ?? "routing_unavailable";
                    route.NextAttemptAt = now.AddMinutes(2); ClearLease(route); break;
                default:
                    route.LastErrorCode = decision.ResultCode;
                    Terminate(route, messages, now, "failed", decision.Decision == "transient_failure" ? "retry_exhausted" : decision.ResultCode ?? "invalid_routing_response"); break;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        now = await NowAsync(cancellationToken);
        if (route.State == "resolved" && (lease.ExistingOnly && !WorkspaceRecoveryPolicy.WithinWindow(route, options.CurrentValue, now) ||
            InlineProject.IsInline(route.ResolverVersion) &&
            !options.CurrentValue.EnableInlineProjectRouting || !options.CurrentValue.Enabled || route.ExpiresAt <= now || lease.LeaseUntil <= now))
            return RouteCompletion.LeaseLost;
        await transaction.CommitAsync(cancellationToken);
        return CommittedOutcome(route, paused, decision.Decision == "budget_deferred");
    }

    internal static string? InlineRejection(RouteLease lease, RouteDecision decision,
        AuthorizedWorkspaceSnapshot fresh, SessionCaptureOptions settings)
    {
        if (!settings.EnableInlineProjectRouting || fresh.KeyId != lease.Locator.KeyId ||
            decision.SelectedWorkspace?.Id != decision.WorkspaceId ||
            InlineProject.Parse(lease.UserContent) is not { } project) return "workspace_no_match";
        return project.Rejection(decision.SelectedWorkspace, fresh);
    }

    internal static RouteCompletion CommittedOutcome(SessionCaptureTurnRoute route, bool paused, bool deferred) =>
        (route.State, route.ResultCode) switch
        {
            ("resolved", _) => RouteCompletion.Resolved,
            ("pending", _) when paused => RouteCompletion.Paused,
            ("pending", _) when deferred => RouteCompletion.BudgetDeferred,
            (WorkspaceRecoveryPolicy.Waiting, _) => RouteCompletion.AwaitingWorkspace,
            ("pending", _) => RouteCompletion.TransientFailure,
            ("skipped", "skipped_expired") => RouteCompletion.Expired,
            (_, "skipped_unauthorized") => RouteCompletion.Unauthorized,
            ("skipped", "skipped_sensitive") => RouteCompletion.Sensitive,
            ("skipped", "skipped_no_new_memory") => RouteCompletion.NoMemory,
            ("skipped", "workspace_no_match") => RouteCompletion.NoMatch,
            ("skipped", "workspace_ambiguous") => RouteCompletion.Ambiguous,
            ("failed", "retry_exhausted") => RouteCompletion.RetryExhausted,
            _ => RouteCompletion.PermanentFailure
        };

    public async Task<IReadOnlyList<RouteLocator>> FindPromotableAsync(int limit, CancellationToken cancellationToken) =>
        await db.SessionCaptureTurnRoutes.IgnoreQueryFilters().AsNoTracking().Where(r => r.State == "resolved" &&
            db.SessionCaptureInboxEvents.IgnoreQueryFilters().Count(e => e.TurnRouteId == r.Id) == 2)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).Take(limit)
            .Select(r => new RouteLocator(r.AccessKeyId, r.Id)).ToArrayAsync(cancellationToken);

    public async Task<bool> PromoteAsync(RouteLocator locator, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockKeyAsync(locator.KeyId, cancellationToken);
        var route = await LockRouteAsync(locator, cancellationToken);
        if (route is null) return false;
        var messages = await MessagesAsync(route.Id, cancellationToken);
        if (route.State == "promoted")
            return await db.SessionCaptureEvents.IgnoreQueryFilters().CountAsync(e => messages.Select(m => m.Id).Contains(e.Id) && e.AccessKeyId == route.AccessKeyId && e.WorkspaceId == route.WorkspaceId, cancellationToken) == 2;
        if (route.State != "resolved" || route.WorkspaceId is not Guid workspaceId || messages.Length != 2) return false;
        var now = await NowAsync(cancellationToken);
        if (route.ExpiresAt <= now) Terminate(route, messages, now, "skipped", "skipped_expired");
        else if (!await AuthorizedAsync(route.AccessKeyId, workspaceId, cancellationToken)) Terminate(route, messages, now, "skipped", "skipped_unauthorized");
        else if (!options.CurrentValue.Enabled) return false;
        else
        {
            string? version = null;
            try
            {
                var safety = new ExtractionPlanValidator(secrets);
                if (messages.Any(message => !safety.CanSend(Decrypt(message))))
                {
                    Terminate(route, messages, now, "skipped", "skipped_sensitive");
                    await db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return false;
                }
                if (route.EncryptedExtractionPlan is not null)
                    version = CapturePlanCodec.Read(protector.Unprotect(route.EncryptedExtractionPlan),
                        route.ExtractionPlanHash ?? string.Empty).Version;
            }
            catch (Exception ex) when (ex is CryptographicException or InvalidOperationException or System.Text.Json.JsonException)
            {
                Terminate(route, messages, now, "failed", "content_unavailable");
                await db.SaveChangesAsync(cancellationToken); await transaction.CommitAsync(cancellationToken); return false;
            }
            await SessionAccessGuard.EnsureAsync(db, route.AccessKeyId, workspaceId, cancellationToken);
            now = await NowAsync(cancellationToken);
            if (!options.CurrentValue.Enabled || route.ExpiresAt <= now) return false;
            if (await db.SessionCaptureEvents.IgnoreQueryFilters().AnyAsync(e => e.AccessKeyId == route.AccessKeyId &&
                e.Agent == route.Agent && e.ClientSessionId == route.ClientSessionId && (e.TurnId == route.TurnId || messages.Select(m => m.EventId).Contains(e.EventId)), cancellationToken)) throw Conflict();
            var progress = ReadStageTimes(route);
            foreach (var message in messages)
            {
                var hasPlan = message.Phase == "user" && route.EncryptedExtractionPlan is not null;
                var row = new SessionCaptureEvent
                {
                    Id = message.Id,
                    AccessKeyId = route.AccessKeyId,
                    WorkspaceId = workspaceId,
                    Agent = route.Agent,
                    ClientSessionId = route.ClientSessionId,
                    TurnId = route.TurnId,
                    Phase = message.Phase,
                    EventId = message.EventId,
                    EncryptedContent = message.EncryptedContent,
                    ContentHash = message.ContentHash,
                    CreatedAt = route.CreatedAt,
                    CaptureExpiresAt = route.ExpiresAt,
                    NextAttemptAt = now,
                    EncryptedExtractionPlan = hasPlan ? route.EncryptedExtractionPlan : null,
                    ExtractedAt = hasPlan ? progress?.ExtractedAt : null,
                    VerifiedAt = hasPlan ? progress?.VerifiedAt : null,
                    ExtractionPlanHash = hasPlan ? route.ExtractionPlanHash : null,
                    ExtractorVersion = hasPlan ? version : null,
                    EncryptedProgress = hasPlan ? route.EncryptedProgress : null,
                    ProcessingStage = hasPlan ? "verification" : null
                };
                if (hasPlan) SessionCapturePolicy.TransferAttempts(route, row);
                db.SessionCaptureEvents.Add(row);
            }
            route.State = "promoted"; route.PromotedAt = now; ClearVector(route); ClearPlan(route); Purge(messages, now);
        }
        await db.SaveChangesAsync(cancellationToken);
        if (route.State == "promoted" && (!options.CurrentValue.Enabled || route.ExpiresAt <= await NowAsync(cancellationToken)))
            return false;
        await transaction.CommitAsync(cancellationToken);
        return route.State == "promoted";
    }

    public async Task<int> CleanupAsync(int limit, CancellationToken cancellationToken)
    {
        var now = await NowAsync(cancellationToken);
        var enabled = options.CurrentValue.EnableWorkspaceRecovery;
        var cutoff = now.AddHours(-WorkspaceRecoveryPolicy.Hours(options.CurrentValue));
        var locators = await db.SessionCaptureTurnRoutes.IgnoreQueryFilters().AsNoTracking().Where(r =>
            (r.ExpiresAt <= now || (r.State == WorkspaceRecoveryPolicy.Waiting || r.InitialRouting != null && r.WorkspaceId == null) &&
                (!enabled || r.ConfirmationUntil <= now || r.CreatedAt <= cutoff ||
                 !db.AccessKeys.IgnoreQueryFilters().Any(k => k.Id == r.AccessKeyId && k.RevokedAt == null &&
                     (k.CanCreateRootWorkspaces || k.WorkspaceGrants.Any())))) &&
            r.State != "promoted" && r.State != "skipped" && r.State != "failed").OrderBy(r => r.ExpiresAt).Take(limit)
            .Select(r => new RouteLocator(r.AccessKeyId, r.Id)).ToArrayAsync(cancellationToken);
        var count = 0;
        foreach (var locator in locators)
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (!await TryLockKeyAsync(locator, cancellationToken)) continue;
            var route = await LockRouteAsync(locator, cancellationToken);
            now = await NowAsync(cancellationToken);
            if (route is null || route.State is "promoted" or "skipped" or "failed") continue;
            if (route.ExpiresAt > now && (route.WorkspaceId != null || route.InitialRouting == null ||
                WorkspaceRecoveryPolicy.Deadline(route, options.CurrentValue) > now &&
                await AuthorizedAsync(route.AccessKeyId, null, cancellationToken))) continue;
            var messages = await MessagesAsync(route.Id, cancellationToken);
            Terminate(route, messages, now, "skipped", WorkspaceRecoveryPolicy.CleanupReason(route, messages.Length));
            await db.SaveChangesAsync(cancellationToken); await transaction.CommitAsync(cancellationToken); count++;
        }
        return count;
    }

    private Task<SessionCaptureTurnRoute?> LockRouteAsync(RouteLocator locator, CancellationToken ct) =>
        db.SessionCaptureTurnRoutes.FromSqlInterpolated($"SELECT * FROM public.session_capture_turn_routes WHERE id={locator.RouteId} AND access_key_id={locator.KeyId} FOR UPDATE")
            .IgnoreQueryFilters().SingleOrDefaultAsync(ct);
    private Task<SessionCaptureInboxEvent[]> MessagesAsync(Guid routeId, CancellationToken ct) =>
        db.SessionCaptureInboxEvents.IgnoreQueryFilters().Where(e => e.TurnRouteId == routeId).OrderBy(e => e.Id).ToArrayAsync(ct);
    private Task<DateTimeOffset> NowAsync(CancellationToken ct) => db.Database.SqlQueryRaw<DateTimeOffset>("SELECT clock_timestamp() AS \"Value\"").SingleAsync(ct);
    private Task LockKeyAsync(Guid key, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(hashtextextended({$"session-capture:{key}"},0))", ct);
    private Task<bool> TryLockKeyAsync(RouteLocator locator, CancellationToken ct) => db.Database.SqlQuery<bool>(
        $"SELECT pg_try_advisory_xact_lock(hashtextextended({$"session-capture:{locator.KeyId}"},0)) AS \"Value\"").SingleAsync(ct);
    private async Task<bool> AuthorizedAsync(Guid key, Guid? workspace, CancellationToken ct) =>
        await db.AccessKeys.IgnoreQueryFilters().AnyAsync(k => k.Id == key && k.RevokedAt == null &&
            ((workspace == null && k.CanCreateRootWorkspaces) || db.WorkspaceAccessGrants.IgnoreQueryFilters().Any(g =>
                g.AccessKeyId == key && (workspace == null || g.WorkspaceId == workspace))), ct);
    private string Decrypt(SessionCaptureInboxEvent? message)
    {
        if (message?.EncryptedContent is null) throw new CryptographicException();
        var text = protector.Unprotect(message.EncryptedContent);
        if (Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))) != message.ContentHash) throw new CryptographicException();
        return text;
    }
    internal static bool ValidLease(SessionCaptureTurnRoute? route, RouteLease lease, DateTimeOffset now) => route is not null &&
        route.State == "resolving" && route.LeaseToken == lease.LeaseToken && route.LeaseUntil > now && route.ExpiresAt > now;
    /// <summary>Carry only observed times from the plan that is being promoted.</summary>
    private CaptureProgress? ReadStageTimes(SessionCaptureTurnRoute route)
    {
        if (route.EncryptedProgress == null || route.ExtractionPlanHash == null) return null;
        try
        {
            var progress = System.Text.Json.JsonSerializer.Deserialize<CaptureProgress>(
                protector.Unprotect(route.EncryptedProgress), CapturePlanCodec.Json);
            return progress?.PlanHash == route.ExtractionPlanHash ? progress : null;
        }
        catch (Exception ex) when (ex is CryptographicException or System.Text.Json.JsonException or FormatException)
        {
            logger.LogWarning("Could not restore optional capture timestamps after {FailureType}", ex.GetType().Name);
            return null;
        }
    }

    private bool Exhausted(SessionCaptureTurnRoute route) => route.ProcessingStage switch
    {
        "extraction" => route.ExtractionAttemptCount >= options.CurrentValue.MaxAttempts,
        "verification" => route.VerificationAttemptCount >= options.CurrentValue.MaxAttempts,
        "persistence" => route.PersistenceAttemptCount >= options.CurrentValue.PersistenceMaxAttempts,
        _ => route.AttemptCount >= options.CurrentValue.RoutingMaxAttempts
    };

    private static void ClearLease(SessionCaptureTurnRoute route) { route.LeaseToken = null; route.LeaseUntil = null; }
    private static void ClearVector(SessionCaptureTurnRoute route)
    { route.EncryptedRoutingVector = null; route.RoutingVectorHash = null; route.RoutingEmbeddingFingerprint = null; }
    private static void ClearPlan(SessionCaptureTurnRoute route)
    { route.EncryptedExtractionPlan = null; route.ExtractionPlanHash = null; route.EncryptedProgress = null; }
    private static void Purge(IEnumerable<SessionCaptureInboxEvent> messages, DateTimeOffset now)
    { foreach (var message in messages) { message.EncryptedContent = null; message.ContentPurgedAt = now; } }
    internal static void Terminate(SessionCaptureTurnRoute route, IEnumerable<SessionCaptureInboxEvent> messages, DateTimeOffset now, string state, string code)
    { route.State = state; route.ResultCode = code; ClearLease(route); ClearVector(route); ClearPlan(route); Purge(messages, now); }
    private static ContextDepotApplicationException Conflict() => new(ApplicationErrorCodes.SessionCaptureConflict);
    private static ContextDepotApplicationException Unavailable() => new(ApplicationErrorCodes.SessionCaptureUnavailable);
}
