namespace ContextDepot.Application.AgentSessions.Enums;

/// <summary>Internal pairwise evidence. An occupied key alone cannot identify a review target.</summary>
internal enum CaptureRelation
{
    Independent,
    Equal,
    Converted,
    Occupied,
    Uncertain,
    Conflict,
    Supersedes,
    Refinement
}
