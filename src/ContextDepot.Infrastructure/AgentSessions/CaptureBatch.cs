using System.Text.Json;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.Embeddings;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Infrastructure.Repositories;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Verifies a complete turn before acquiring the workspace write lock.</summary>
public sealed class CaptureBatch(ContextDepotDbContext db, SessionCapturePlanRepository plans,
    CaptureVerification verification, ISessionCaptureCallBudget budget, ScopedInferenceRuntimeSnapshot runtime, InferenceRuntimeSnapshotAccessor latest,
    EmbeddingGeneratorService embeddings, CaptureRecall recall, ICaptureEvidenceProtector evidenceProtector,
    IOptionsMonitor<SessionCaptureOptions> options, ReviewCapture reviews, ICaptureMetrics? metrics = null) : ICaptureBatch
{
    /// <inheritdoc />
    public async Task<CaptureProcessingResult> ExecuteAsync(CapturedTurn turn,
        IReadOnlyDictionary<int, PreparedCaptureContext> items, CancellationToken ct)
    {
        recall.ReviewMatches.Clear();
        var plan = turn.Plan!;
        var message = await db.SessionCaptureEvents.AsNoTracking().SingleAsync(x => x.Id == turn.UserEventId, ct);
        var hash = CapturePlanCodec.Hash(CapturePlanCodec.Serialize(plan));
        var lease = new CaptureWorkLease(turn.AccessKeyId, "extraction", turn.UserEventId, turn.LeaseToken!.Value, PlanHash: hash);
        var progress = verification.Read(message.EncryptedProgress, plan);
        if (hash != message.ExtractionPlanHash || progress.PlanHash is not null && progress.PlanHash != hash)
            throw new InvalidOperationException(InfrastructureErrorCodes.SessionMemoryContentUnavailable);
        progress.PlanHash = hash;
        var workspace = turn.WorkspaceId;
        var revision = await db.Workspaces.AsNoTracking().Where(x => x.Id == workspace)
            .Select(x => EF.Property<long>(x, "KnowledgeRevision")).SingleAsync(ct);
        var now = await SessionCaptureLocks.NowAsync(db, ct);
        var active = db.ContextItems.AsNoTracking().Where(x => x.WorkspaceId == workspace && x.Status == ContextStatus.Active);
        var empty = !await active.AnyAsync(ct);
        var candidates = plan.Candidates.Where(x => items.ContainsKey(x.Index)).ToArray();
        var profile = runtime.Value.Embedding;
        var settings = options.CurrentValue;
        var recover = settings.EnableVectorGapRecovery;
        var independent = settings.EnableIndependentAttributes;
        var coverage = !empty && candidates.Length != 0 && profile is not null
            ? await recall.CoverageAsync(workspace, profile.ProfileFingerprint, now, recover, ct) : null;
        var covered = coverage?.Usable == true;
        var slots = candidates.Select(x => x.Index).ToArray();
        if (covered && (progress.Vectors is null || progress.Profile != profile!.ProfileFingerprint ||
            progress.VectorSlots is null || !progress.VectorSlots.SequenceEqual(slots)))
        {
            await verification.SaveAsync(lease, progress, ct);
            var reservation = await budget.TryReserveAsync(lease, ProviderCallKind.CandidateEmbedding, ct);
            if (reservation.Status != "granted") return CaptureTurnWorkflow.Denied(reservation);
            try
            {
                var vectors = await CaptureCall.RunAsync(metrics, ProviderCallKind.CandidateEmbedding,
                    () => embeddings.GenerateAsync(candidates.Select(x => x.Summary).ToArray(), ct));
                progress.Vectors = vectors.Select(v => v.ToArray()).ToArray();
                progress.Profile = profile!.ProfileFingerprint;
                progress.VectorSlots = slots;
                await verification.SaveAsync(lease, progress, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or
                ContextDepotApplicationException
            {
                ErrorCode: ApplicationErrorCodes.EmbeddingGeneratorUnavailable or
                    ApplicationErrorCodes.EmbeddingGeneratorInvalidResponse or ApplicationErrorCodes.EmbeddingDimensionMismatch
            })
            {
                if (message.VerificationAttemptCount + 1 < options.CurrentValue.MaxAttempts)
                    return new(SessionCaptureDisposition.Retry, null, "embedding_unavailable");
                covered = false;
            }
            lease = lease with { ContinuingVerification = true };
        }

        if (message.ProcessingStage == "persistence")
            await verification.SaveAsync(lease, progress, ct);

        return await CaptureTurnWorkflow.RunAsync(turn, items, progress.Verdicts, covered,
            message.VerificationAttemptCount + 1 >= options.CurrentValue.MaxAttempts,
            (candidate, useVectors) => recall.CompareAsync(workspace, candidate,
                useVectors ? progress.Vectors![Array.IndexOf(slots, candidate.Index)] : null,
                empty, now, ct, reviews.Enabled, coverage, independent),
            async pending =>
            {
                await verification.SaveAsync(lease, progress, ct);
                return await verification.VerifyAsync(lease, progress, pending, turn.UserContent, plan, ct);
            }, CommitAsync, empty, independent);

        async Task<CaptureProcessingResult> CommitAsync(CaptureCandidateOutcome[] outcomes)
        {
            var beforeWrite = await SessionCaptureLocks.NowAsync(db, ct);
            if (!options.CurrentValue.Enabled || turn.LeaseUntil <= beforeWrite || turn.EffectiveExpiresAt <= beforeWrite)
                return new(SessionCaptureDisposition.Retry, null, "lease_lost");
            var start = await db.SessionCaptureEvents.Where(x => x.Id == turn.UserEventId && x.LeaseToken == lease.LeaseToken &&
                x.Status == "processing" && x.ExtractionPlanHash == hash && x.PersistenceAttemptCount < options.CurrentValue.PersistenceMaxAttempts)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.ProcessingStage, "persistence")
                    .SetProperty(x => x.PersistenceAttemptCount, x => x.PersistenceAttemptCount + 1), ct);
            if (start != 1) return new(SessionCaptureDisposition.Failed, "retry_exhausted");
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var user = await plans.LockAndValidateAsync(turn, ct);
            if (user is null || user.ExtractionPlanHash != hash) return new(SessionCaptureDisposition.Failed, null, "lease_lost");
            var locked = await db.Database.SqlQuery<long>($"""
                SELECT knowledge_revision AS "Value" FROM public.workspaces WHERE id={workspace} FOR UPDATE
                """).SingleAsync(ct);
            var current = await SessionCaptureLocks.NowAsync(db, ct);
            return await CommitIfCurrentAsync(coverage, recover, options.CurrentValue.EnableVectorGapRecovery,
                profile?.ProfileFingerprint, latest.Current.Embedding?.ProfileFingerprint,
                () => recall.CoverageAsync(workspace, profile!.ProfileFingerprint, current, recover, ct),
                async () => locked == revision && independent == options.CurrentValue.EnableIndependentAttributes &&
                    latest.Current.Chat?.ModelName == runtime.Value.Chat?.ModelName &&
                    latest.Current.Chat?.Endpoint == runtime.Value.Chat?.Endpoint &&
                    !await active.AnyAsync(x => x.ValidFrom > now && x.ValidFrom <= current ||
                        x.ValidUntil > now && x.ValidUntil <= current || x.ExpiresAt > now && x.ExpiresAt <= current, ct),
                PersistAsync);

            async Task<CaptureProcessingResult> PersistAsync()
            {
                reviews.Attach(user, plan, outcomes, progress.Verdicts, recall.ReviewMatches);
                var result = Stage(db, evidenceProtector, turn, user, items, outcomes);
                user.VerifiedAt = progress.VerifiedAt;
                reviews.BindDiagnosis(user, outcomes, recall.ReviewMatches, progress.Verdicts);
                if (!await plans.IsCurrentAsync(turn, ct)) return new(SessionCaptureDisposition.Failed, null, "lease_lost");
                foreach (var row in db.SessionCaptureEvents.Local.Where(x => x.Id == turn.UserEventId || x.Id == turn.AssistantEventId))
                    SessionCapturePolicy.Complete(row, result, SessionCaptureDisposition.Completed, 0, current);
                await db.SaveChangesAsync(ct);
                var finished = await SessionCaptureLocks.NowAsync(db, ct);
                if (CommitFailure(turn, finished, options.CurrentValue, independent, recover) is { } failure)
                    return new(SessionCaptureDisposition.Retry, null, failure);
                await tx.CommitAsync(ct);
                metrics?.Committed(outcomes);
                return new(SessionCaptureDisposition.Completed, result) { Committed = true };
            }
        }
    }

    /// <summary>Recheck live policy after the last database wait. New workspaces have no history to probe.</summary>
    internal static string? CommitFailure(CapturedTurn turn, DateTimeOffset now, SessionCaptureOptions current,
        bool independent, bool? recover)
    {
        if (!current.Enabled || now >= turn.LeaseUntil || now >= turn.EffectiveExpiresAt) return "lease_lost";
        if (independent != current.EnableIndependentAttributes ||
            recover.HasValue && recover.Value != current.EnableVectorGapRecovery) return "knowledge_changed";
        return null;
    }

    /// <summary>Recheck even degraded trial snapshots under the workspace lock.</summary>
    internal static async Task<CaptureProcessingResult> CommitIfCurrentAsync(
        CaptureCoverage? before, bool recover, bool currentRecovery,
        string? profile, string? currentProfile, Func<Task<CaptureCoverage>> probe,
        Func<Task<bool>> knowledgeCurrent, Func<Task<CaptureProcessingResult>> persist)
    {
        if (recover != currentRecovery || profile != currentProfile || !await knowledgeCurrent() ||
            (before is not null && (recover || before.Usable) && !await before.MatchesAsync(probe)))
            return new(SessionCaptureDisposition.Retry, null, "knowledge_changed");

        return await persist();
    }

    internal static string Stage(ContextDepotDbContext db, ICaptureEvidenceProtector protector, CapturedTurn turn,
        SessionCaptureEvent user, IReadOnlyDictionary<int, PreparedCaptureContext> items,
        IReadOnlyList<CaptureCandidateOutcome> outcomes)
    {
        foreach (var result in outcomes.Where(x => x.Outcome == "created"))
        {
            var item = items[result.Index].Context;
            var candidate = turn.Plan!.Candidates.Single(x => x.Index == result.Index);
            if (item.WorkspaceId != turn.WorkspaceId || item.Id != result.ContextId || item.Key != candidate.Key ||
                item.SourceType != SourceType.Agent || item.VerificationStatus != VerificationStatus.Unknown ||
                item.ProvenanceTrust != ProvenanceTrust.Asserted || item.SourceAgent != turn.Agent ||
                item.SourceRef != $"session-capture:{turn.UserEventId}:{turn.AssistantEventId}" ||
                !item.Kind.ToString().Equals(candidate.Kind, StringComparison.OrdinalIgnoreCase) ||
                item.Content != string.Join(' ', candidate.Summary.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
                throw new InvalidOperationException(InfrastructureErrorCodes.SessionMemoryContentUnavailable);
            db.ContextItems.Add(item);
            var fragments = JsonSerializer.Serialize(candidate.Evidence, CapturePlanCodec.Json);
            db.ContextCaptureEvidence.Add(new ContextCaptureEvidence
            {
                ContextId = item.Id,
                WorkspaceId = turn.WorkspaceId,
                AccessKeyId = turn.AccessKeyId,
                UserEventId = turn.UserEventId,
                AssistantEventId = turn.AssistantEventId,
                CandidateIndex = result.Index,
                UserContentHash = user.ContentHash,
                EncryptedFragments = protector.Protect(fragments),
                FragmentsHash = CapturePlanCodec.Hash(fragments),
                ExtractorVersion = turn.Plan.Version,
                CreatedAt = item.CreatedAt
            });
        }
        user.CandidateOutcomesJson = JsonSerializer.Serialize(outcomes, CapturePlanCodec.Json);
        user.EncryptedProgress = null;
        return outcomes.Any(x => x.Outcome == "created") ? "saved" : "skipped_no_new_memory";
    }
}
