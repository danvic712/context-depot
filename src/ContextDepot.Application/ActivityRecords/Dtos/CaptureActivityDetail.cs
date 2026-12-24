namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Call or turn diagnosis. Expired live links do not invalidate the historical conclusion.</summary>
public sealed record CaptureActivityDetail(DateTimeOffset AsOf, string State, CaptureConclusion? Result = null,
    string? SessionRef = null, string? TurnRef = null, CaptureTurnView? Turn = null);
