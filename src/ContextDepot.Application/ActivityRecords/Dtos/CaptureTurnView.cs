using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A visible turn, including only observed phases and explicitly recorded progress.</summary>
/// <param name="TurnRef">An opaque turn reference valid for up to 15 minutes. Repeat the query after it expires.</param>
/// <param name="ReceivedAt">The time in UTC when this turn was first accepted.</param>
/// <param name="WorkspaceLabel">The name of the workspace bound to this turn. Omitted for unbound turns.</param>
/// <param name="Result">The authorized outcome or current progress of this turn.</param>
/// <param name="Phases">The message phases received for this turn. Possible values are user and assistant.</param>
/// <param name="RoutingState">The automatic workspace routing state. Possible values are waiting_user, pending, awaiting_workspace, resolving, resolved, promoted, skipped and failed. Omitted for explicit workspace selection.</param>
/// <param name="ProcessingStage">The observed processing stage, if known. Possible values are extraction, verification and persistence.</param>
/// <param name="NextAttemptAt">The scheduled retry time in UTC. Omitted when no retry is scheduled.</param>
/// <param name="Matched">Whether this turn matches the session result filter.</param>
/// <param name="Timeline">Temporary processing facts for a live turn.</param>
/// <param name="MatchedReasons">Selected reason codes present on this turn.</param>
/// <param name="MatchedCandidateIndices">Original zero-based indices matching selected reasons.</param>
/// <param name="WorkspaceSource">Confirmed source of a bound workspace when recorded.</param>
public sealed record CaptureTurnView(
    [property: Description("An opaque turn reference valid for up to 15 minutes. Repeat the query after it expires.")] string TurnRef,
    [property: Description("The time in UTC when this turn was first accepted.")] DateTimeOffset ReceivedAt,
    [property: Description("The name of the workspace bound to this turn. Omitted for unbound turns.")] string? WorkspaceLabel,
    [property: Description("The authorized outcome or current progress of this turn.")] CaptureConclusion Result,
    [property: Description("The message phases received for this turn. Possible values are user and assistant.")] string[] Phases,
    [property: Description("The automatic workspace routing state. Possible values are waiting_user, pending, awaiting_workspace, resolving, resolved, promoted, skipped and failed. Omitted for explicit workspace selection.")] string? RoutingState,
    [property: Description("The observed processing stage, if known. Possible values are extraction, verification and persistence.")] string? ProcessingStage,
    [property: Description("The scheduled retry time in UTC. Omitted when no retry is scheduled.")] DateTimeOffset? NextAttemptAt,
    [property: Description("Whether this turn matches the session result filter.")] bool Matched,
    [property: Description("Temporary processing facts for a live turn.")] CaptureTimeline? Timeline = null,
    [property: Description("Selected reason codes present on this turn.")] string[]? MatchedReasons = null,
    [property: Description("Original zero-based indices matching selected reasons.")] int[]? MatchedCandidateIndices = null,
    [property: Description("Assignment source: inherited, clarified, clarifier, assign or retry.")] string? WorkspaceSource = null);
