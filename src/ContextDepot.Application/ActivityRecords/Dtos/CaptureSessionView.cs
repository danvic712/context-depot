using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A summary of all visible turns in a matching session.</summary>
/// <param name="SessionRef">An opaque session reference valid for up to 15 minutes. Repeat the query after it expires.</param>
/// <param name="LastTurnAt">The time in UTC when the latest visible turn was first accepted.</param>
/// <param name="Source">The capture host. Possible values are codex, pi, thinkrail and unknown.</param>
/// <param name="WorkspaceLabel">The name of the sole bound workspace. Omitted when there are no bound workspaces or more than one.</param>
/// <param name="WorkspaceCount">The number of distinct workspaces bound to visible turns.</param>
/// <param name="HasUnbound">Whether any visible turn has no workspace binding.</param>
/// <param name="TurnCount">The total number of visible turns in the query range.</param>
/// <param name="CreatedCount">Confirmed knowledge entries created across visible turns. Check statusCounts for unfinished turns even when this count is zero.</param>
/// <param name="ReusedCount">Confirmed knowledge entries reused across visible turns. Check statusCounts for unfinished turns even when this count is zero.</param>
/// <param name="ExclusionCount">The number of rejected or skipped candidates.</param>
/// <param name="StatusCounts">The number of visible turns in each status. Each turn counts once.</param>
/// <param name="Reason">The public reason code for a single visible turn with one unambiguous reason. Omitted otherwise.</param>
/// <param name="MatchedTurnCount">Matching turns within this session.</param>
/// <param name="FocusTurnRef">Temporary locator of the latest matching turn.</param>
public sealed record CaptureSessionView(
    [property: Description("An opaque session reference valid for up to 15 minutes. Repeat the query after it expires.")] string SessionRef,
    [property: Description("The time in UTC when the latest visible turn was first accepted.")] DateTimeOffset LastTurnAt,
    [property: Description("The capture host. Possible values are codex, pi, thinkrail and unknown.")] string Source,
    [property: Description("The name of the sole bound workspace. Omitted when there are no bound workspaces or more than one.")] string? WorkspaceLabel,
    [property: Description("The number of distinct workspaces bound to visible turns.")] int WorkspaceCount,
    [property: Description("Whether any visible turn has no workspace binding.")] bool HasUnbound,
    [property: Description("The total number of visible turns in the query range.")] int TurnCount,
    [property: Description("Confirmed knowledge entries created across visible turns. Check statusCounts for unfinished turns even when this count is zero.")] int CreatedCount,
    [property: Description("Confirmed knowledge entries reused across visible turns. Check statusCounts for unfinished turns even when this count is zero.")] int ReusedCount,
    [property: Description("The number of rejected or skipped candidates.")] int ExclusionCount,
    [property: Description("The number of visible turns in each status. Each turn counts once.")] Dictionary<string, int> StatusCounts,
    [property: Description("The public reason code for a single visible turn with one unambiguous reason. Omitted otherwise.")] string? Reason = null,
    [property: Description("Matching turns within this session.")] int? MatchedTurnCount = null,
    [property: Description("Temporary locator of the latest matching turn.")] string? FocusTurnRef = null);
