using ContextDepot.Application.AgentSessions.Dtos;

namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Protected, resumable work. No dialogue or related Context content goes into the receipt.</summary>
internal sealed class CaptureProgress
{
    public string? PlanHash { get; set; }
    public WorkspacePreparation? Project { get; set; }
    public ValidatedExtractionPlan? ProjectPlan { get; set; }
    public string? VerificationProfile { get; set; }
    public string? Profile { get; set; }
    public int[]? VectorSlots { get; set; }
    public float[][]? Vectors { get; set; }
    public Dictionary<int, string> Verdicts { get; set; } = [];
}
