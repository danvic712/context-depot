namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>All currently visible rounds in a matching session, never just matching candidates.</summary>
public sealed record CaptureSessionView(string SessionRef, DateTimeOffset LastTurnAt, string Source,
    string? WorkspaceLabel, int WorkspaceCount, bool HasUnbound, int TurnCount,
    int CreatedCount, int ReusedCount, int ExclusionCount, Dictionary<string,int> StatusCounts);
