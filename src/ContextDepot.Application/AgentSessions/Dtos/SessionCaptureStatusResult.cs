namespace ContextDepot.Application.AgentSessions.Dtos;

/// <summary>Authorized snapshot of one capture receipt. Counts exclude verification and persistence.</summary>
/// <param name="ProcessingStage">Current or last extraction, verification or persistence stage. Null before extraction or for legacy receipts.</param>
/// <param name="ExtractionReason">Turn-level reason for an empty extraction or an ineligible new project, when known.</param>
/// <param name="CandidateResults">Terminal decisions by original index. Null means unavailable. An empty list means no candidates.</param>
/// <param name="AwaitingWorkspace">True while a management decision is pending.</param>
/// <param name="ConfirmationUntil">Last possible UTC confirmation deadline.</param>
public sealed record SessionCaptureStatusResult(Guid? ReceiptId, Guid? TurnReceiptId,
    string RoutingState, string ProcessingState, string? ResultCode, string? LastErrorCode,
    string? Workspace, IReadOnlyList<SessionCapturePhaseStatus> Messages,
    IReadOnlyList<Guid> CreatedContextIds, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt,
    DateTimeOffset? NextAttemptAt, int RoutingAttempts, int ExtractionAttempts,
    string? ProcessingStage = null, string? ExtractionReason = null,
    IReadOnlyList<CaptureCandidateResult>? CandidateResults = null, bool? AwaitingWorkspace = null, DateTimeOffset? ConfirmationUntil = null);
