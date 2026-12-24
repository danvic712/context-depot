using System.Text.Json;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.Contexts.Contracts;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Shared.Safety.Contracts;

namespace ContextDepot.Application.AgentSessions;

public sealed class MemoryCaptureProcessor(ISessionCaptureAuthorization authorization,
    IMemoryExtractionService extraction, IContextAppService contexts, ISecretDetector secrets,
    ISessionCapturePlanRepository plans, ISessionCaptureCallBudget budget, ICaptureBatch batch,
    Microsoft.Extensions.Options.IOptionsSnapshot<SessionCaptureOptions>? options = null,
    ICaptureMetrics? metrics = null)
{
    /// <summary>Run a reserved extraction. Invalid JSON has no plan, unlike a valid empty response.</summary>
    public static async Task<ValidatedExtractionPlan?> ExtractPlanAsync(IMemoryExtractionService extractor,
        ExtractionPlanValidator validator, string user, string assistant, ICaptureMetrics? metrics, CancellationToken cancellationToken)
    {
        try
        {
            var candidates = await extractor.ExtractAsync(user, assistant, cancellationToken);
            return validator.Validate(candidates, user);
        }
        catch (JsonException)
        {
            metrics?.Observe("extraction", "invalid_response");
            return null;
        }
    }

    public async Task<CaptureProcessingResult> ProcessAsync(CapturedTurn turn, CancellationToken cancellationToken)
    {
        var workspace = await authorization.AuthorizeAsync(turn, cancellationToken);
        if (workspace is null) return new(SessionCaptureDisposition.Completed, "skipped_unauthorized");
        var validator = new ExtractionPlanValidator(secrets, options?.Value);
        if (!validator.CanSend(turn.UserContent) || !validator.CanSend(turn.AssistantContent))
            return new(SessionCaptureDisposition.Completed, "skipped_sensitive");
        var plan = turn.Plan;
        if (plan is null)
        {
            if (turn.LeaseToken is not Guid token) return new(SessionCaptureDisposition.Failed, null, "lease_lost");
            var reservation = await budget.TryReserveAsync(new(turn.AccessKeyId, "extraction", turn.UserEventId, token),
                ProviderCallKind.ExtractionChat, cancellationToken);
            if (reservation.Status != "granted") return reservation.Status switch
            {
                "exhausted" => new(SessionCaptureDisposition.Failed, "retry_exhausted"),
                "expired" => new(SessionCaptureDisposition.Completed, "skipped_expired"),
                "lease_lost" => new(SessionCaptureDisposition.Failed, null, "lease_lost"),
                _ => new(SessionCaptureDisposition.Retry, null, "budget_wait", reservation.WaitUntil)
            };
            plan = await ExtractPlanAsync(extraction, validator, turn.UserContent, turn.AssistantContent, metrics, cancellationToken);
            if (plan is null) return new(SessionCaptureDisposition.Failed, "invalid_extraction_response");
            var stored = await plans.StorePlanAsync(turn, plan, cancellationToken);
            if (stored.Status != "committed") return new(SessionCaptureDisposition.Failed, null, stored.Status);
            metrics?.Plan(plan);
            turn = turn with { Plan = plan };
        }
        if (plan.Candidates.Any(x => !validator.Safe(x)))
            return new(SessionCaptureDisposition.Completed, "skipped_sensitive");
        if (plan.Version is ValidatedExtractionPlan.CurrentVersion or ValidatedExtractionPlan.EvidenceVersion)
        {
            workspace = await authorization.AuthorizeAsync(turn, cancellationToken);
            if (workspace is null) return new(SessionCaptureDisposition.Completed, "skipped_unauthorized");
            return await batch.ExecuteAsync(turn, Prepare(contexts, turn, workspace), cancellationToken);
        }
        if (plan.Version != ValidatedExtractionPlan.LegacyVersion)
            return new(SessionCaptureDisposition.Failed, "content_unavailable");
        var created = false;
        foreach (var candidate in plan.Candidates.OrderBy(x => x.Index))
        {
            workspace = await authorization.AuthorizeAsync(turn, cancellationToken);
            if (workspace is null) return new(SessionCaptureDisposition.Failed, created ? "saved" : "skipped_unauthorized", "skipped_unauthorized");
            PreparedCaptureContext prepared;
            try { prepared = contexts.PrepareCaptureContext(turn, candidate, workspace); }
            catch (ContextDepotApplicationException)
            {
                var rejected = await plans.RejectCandidateAsync(turn, candidate.Index, CaptureReason.SafetyRejected, cancellationToken);
                if (rejected.Status != "committed") return new(SessionCaptureDisposition.Failed, created ? "saved" : null, rejected.Status);
                continue;
            }
            var outcome = await plans.SaveCandidateAsync(turn, candidate.Index, prepared, cancellationToken);
            created |= outcome.Outcome == "created";
        }
        // Finish re-aggregates durable outcomes, including successes from earlier attempts.
        return new(SessionCaptureDisposition.Completed, created ? "saved" : "skipped_no_new_memory");
    }

    /// <summary>Only validated contexts can enter the write set. Missing slots are reported as safety rejections.</summary>
    public static Dictionary<int, PreparedCaptureContext> Prepare(IContextAppService service, CapturedTurn turn, string path)
    {
        var items = new Dictionary<int, PreparedCaptureContext>();
        foreach (var candidate in turn.Plan!.Candidates)
        {
            try { items.Add(candidate.Index, service.PrepareCaptureContext(turn, candidate, path)); }
            catch (ContextDepotApplicationException) { /* The batch records the rejected index without the unsafe payload. */ }
        }
        return items;
    }
}
