using ContextDepot.Application.AgentSessions;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Reasons for withholding writes.</summary>
/// <param name="Conflict">conflict counts contradictory claims.</param>
/// <param name="Supersedes">supersedes counts explicit replacements.</param>
/// <param name="Refinement">refinement counts additional conditions.</param>
/// <param name="UncertainRelation">uncertain_relation counts ambiguous matches.</param>
/// <param name="RecallIncomplete">recall_incomplete counts incomplete comparisons.</param>
public sealed record CaptureSkipReasons(
    [property: Description("conflict counts contradictory claims."), JsonPropertyName(CaptureReason.Conflict)] long Conflict,
    [property: Description("supersedes counts explicit replacements."), JsonPropertyName(CaptureReason.Supersedes)] long Supersedes,
    [property: Description("refinement counts additional conditions."), JsonPropertyName(CaptureReason.Refinement)] long Refinement,
    [property: Description("uncertain_relation counts ambiguous matches."), JsonPropertyName(CaptureReason.UncertainRelation)] long UncertainRelation,
    [property: Description("recall_incomplete counts incomplete comparisons."), JsonPropertyName(CaptureReason.RecallIncomplete)] long RecallIncomplete);
