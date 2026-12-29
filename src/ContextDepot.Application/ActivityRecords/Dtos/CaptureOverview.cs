using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Visible capture counts independent of paging.</summary>
/// <param name="TurnCount">Distinct visible logical turns in this bucket.</param>
/// <param name="SessionCount">Distinct sessions with at least one affected turn.</param>
/// <param name="Created">Turns with new knowledge and total entries created.</param>
/// <param name="Reused">Turns with reuse and total entries reused.</param>
/// <param name="Exclusions">Turns with skipped or rejected candidates and total exclusions.</param>
/// <param name="Failures">Failed or incomplete turns and affected sessions.</param>
/// <param name="Reasons">Nonzero public reason counts ordered by affected turns.</param>
/// <param name="Routing">Automatic routing totals when the full scope is visible.</param>
public sealed record CaptureOverview(
    [property: Description("Distinct visible logical turns in this bucket.")] int TurnCount,
    [property: Description("Distinct sessions with at least one affected turn.")] int SessionCount,
    [property: Description("Turns with new knowledge and total entries created.")] CaptureMetric Created,
    [property: Description("Turns with reuse and total entries reused.")] CaptureMetric Reused,
    [property: Description("Turns with skipped or rejected candidates and total exclusions.")] CaptureMetric Exclusions,
    [property: Description("Failed or incomplete turns and affected sessions.")] CaptureMetric Failures,
    [property: Description("Nonzero public reason counts ordered by affected turns.")] CaptureReasonCount[] Reasons,
    [property: Description("Routing counts for all workspaces.")] WorkspaceRoutingCounts? Routing = null);
