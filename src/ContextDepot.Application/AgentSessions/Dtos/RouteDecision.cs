namespace ContextDepot.Application.AgentSessions.Dtos;

public sealed record RouteDecision(string Decision, Guid? WorkspaceId = null, string? ResultCode = null,
    string ResolverVersion = RoutingCandidatePolicy.Version, DateTimeOffset? NotBefore = null,
    WorkspacePreparation? Preparation = null, ValidatedExtractionPlan? Plan = null)
{
    /// <summary>Authorized project metadata used during this attempt.</summary>
    public string? ProjectRevision { get; init; }
    /// <summary>Transient identity used to detect a rename or move before committing an inline selection.</summary>
    public RoutingWorkspace? SelectedWorkspace { get; init; }
}
