using System.Text.Json.Serialization;
using ContextDepot.Application.AgentSessions.Enums;
namespace ContextDepot.Application.AgentSessions.Dtos;

/// <summary>Immutable extraction result. Omit the new field when reserializing a v1 plan.</summary>
public sealed record ValidatedExtractionPlan(string Version, IReadOnlyList<ValidatedMemoryCandidate> Candidates,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<CaptureCandidateResult>? Rejected = null)
{
    /// <summary>Absent on v1/v2 and original v3 plans. Preserve their canonical bytes and prompt.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CaptureReviewHints? ReviewHints { get; init; }

    /// <summary>Opt-in whole-turn plan with relaxed statement validation and mandatory review.</summary>
    public const string EvidenceVersion = "capture-summary-v3";
    public const string CurrentVersion = "capture-summary-v2";
    public const string LegacyVersion = "capture-summary-v1";
}
