using System.Text.Json.Serialization;
namespace ContextDepot.Application.AgentSessions.Dtos;

/// <summary>Immutable extraction result. Omit the new field when reserializing a v1 plan.</summary>
public sealed record ValidatedExtractionPlan(string Version, IReadOnlyList<ValidatedMemoryCandidate> Candidates,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<CaptureCandidateResult>? Rejected = null)
{
    public const string CurrentVersion = "capture-summary-v2";
    public const string LegacyVersion = "capture-summary-v1";
}
