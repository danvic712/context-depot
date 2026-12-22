using System.Text.Json.Serialization;

namespace ContextDepot.Application.AgentSessions.Dtos;

public sealed record CaptureCandidateOutcome(int Index, string Outcome, Guid? ContextId = null, string? Reason = null)
{
    /// <summary>Transient identity for comparing historical blockers before commit.</summary>
    [JsonIgnore] public Guid? Blocker { get; init; }

    /// <summary>Marks decisions blocked by another candidate in this turn.</summary>
    [JsonIgnore] public bool TurnBlocked { get; init; }
}
