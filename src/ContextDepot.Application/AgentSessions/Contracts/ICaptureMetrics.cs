using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Application.AgentSessions.Contracts;

/// <summary>Bounded attempt observations. No conversation, provider payload or identifying fields.</summary>
public interface ICaptureMetrics
{
    /// <summary>Record an attempt, optionally timed from a Stopwatch timestamp.</summary>
    void Observe(string stage, string outcome, long started = 0);

    /// <summary>Report the immutable plan once after checkpointing, not on each retry.</summary>
    void Plan(ValidatedExtractionPlan plan)
    {
        Observe("extraction", plan.Candidates.Count + (plan.Rejected?.Count ?? 0) == 0 ? "empty" : "nonempty");
        foreach (var item in plan.Candidates) Observe("validation", "valid");
        foreach (var item in plan.Rejected ?? []) Observe("validation", item.Reason ?? "unknown");
    }

    /// <summary>Only publish final actions after transaction commit.</summary>
    void Committed(IEnumerable<CaptureCandidateOutcome> decisions)
    {
        Observe("commit", "committed");
        foreach (var item in decisions) Observe("candidate", item.Reason ?? item.Outcome);
    }
}
