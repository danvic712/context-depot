using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Application.AgentSessions;

/// <summary>Run one comparison and verification attempt before handing the complete result to atomic persistence.</summary>
public static class CaptureTurnWorkflow
{
    /// <summary>Repeat recall after concurrent changes. Reuse only checkpointed evidence verdicts.</summary>
    public static async Task<CaptureProcessingResult> RunAsync(CapturedTurn turn,
        IReadOnlyDictionary<int, PreparedCaptureContext> items, IReadOnlyDictionary<int, string> verdicts,
        bool useVectors, bool finalAttempt,
        Func<ValidatedMemoryCandidate, bool, Task<CaptureCandidateOutcome>> compare,
        Func<ValidatedMemoryCandidate[], Task<BudgetReservation?>> verify,
        Func<CaptureCandidateOutcome[], Task<CaptureProcessingResult>> commit, bool empty = false,
        bool independentAttributes = false)
    {
        var plan = turn.Plan!;
        var ready = plan.Candidates.Where(x => items.ContainsKey(x.Index)).ToArray();
        var proposed = new Dictionary<int, CaptureCandidateOutcome>();
        try
        {
            foreach (var item in ready) proposed[item.Index] = await compare(item, useVectors);
        }
        catch (ContextDepotApplicationException ex) when (useVectors && ex.ErrorCode == ApplicationErrorCodes.VectorSearchFailed)
        {
            if (!finalAttempt) return new(SessionCaptureDisposition.Retry, null, "vector_search_failed");
            useVectors = false;
            // Never mix complete and degraded decisions from different attempts.
            foreach (var item in ready) proposed[item.Index] = await compare(item, false);
        }

        var pending = ready.Where(x => !verdicts.ContainsKey(x.Index)).ToArray();
        if (pending.Length > 0)
        {
            if (await verify(pending) is { } deferred) return Denied(deferred);
            if (pending.Any(x => !verdicts.ContainsKey(x.Index))) return Denied(new("incomplete"));
        }
        var decisions = CaptureQualityPolicy.Decide(plan, items, proposed, verdicts, allowConversion: empty || useVectors,
            independentAttributes: independentAttributes);
        try
        {
            return await commit(decisions);
        }
        catch (ContextDepotApplicationException ex) when (ex.ErrorCode is
            ApplicationErrorCodes.SessionUnavailable or ApplicationErrorCodes.WorkspaceUnavailable)
        {
            // The commit guard rechecks the live grant after provider calls and rolls back on revocation.
            return new(SessionCaptureDisposition.Completed, "skipped_unauthorized");
        }
    }

    /// <summary>Stop processing when a required provider call cannot run.</summary>
    public static CaptureProcessingResult Denied(BudgetReservation result) => result.Status switch
    {
        "expired" => new(SessionCaptureDisposition.Completed, "skipped_expired"),
        "wait" => new(SessionCaptureDisposition.Retry, null, "budget_wait", result.WaitUntil),
        "incomplete" => new(SessionCaptureDisposition.Retry, null, "invalid_verification_response"),
        "exhausted" => new(SessionCaptureDisposition.Failed, "retry_exhausted"),
        _ => new(SessionCaptureDisposition.Failed, null, "lease_lost")
    };
}
