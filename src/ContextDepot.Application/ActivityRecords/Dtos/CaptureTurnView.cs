namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A visible round, including only observed phases and explicitly recorded progress.</summary>
public sealed record CaptureTurnView(string TurnRef, DateTimeOffset ReceivedAt, string? WorkspaceLabel,
    CaptureConclusion Result, string[] Phases, string? RoutingState, string? ProcessingStage,
    DateTimeOffset? NextAttemptAt, bool Matched);
