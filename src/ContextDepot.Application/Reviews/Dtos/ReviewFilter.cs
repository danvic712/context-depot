using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for filter data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewFilter(
    [property: Description("Workspace boundary, excluding descendants.")]
    Guid? WorkspaceId = null,
    [property: Description("Existing knowledge record in the managed workspace.")]
    Guid? ContextId = null,
    [property: Description("Effective state. The closed filter includes resolved, dismissed and obsolete.")]
    string? Status = null,
    [property: Description("Issue category or structured knowledge type for a target.")]
    string? Kind = null,
    [property: Description("Review priority, high or normal.")]
    string? Priority = null,
    [property: Description("Opaque continuation from the preceding response with unchanged filters.")]
    string? Cursor = null,
    [property: Description("Page size between 1 and 50, default 20.")]
    int Limit = 20,
    [property: Description("Include up to three visible pending issues in the summary.")]
    bool IncludePreview = false,
    [property: Description("Literal case-insensitive substring of a workspace name, target title or key. Up to 120 characters.")]
    string? Q = null,
    [property: Description("Issue origin: report, scan or capture.")]
    string? Source = null,
    [property: Description("Rolling creation window in days: 1, 7, 30 or 90.")]
    int? CreatedDays = null,
    [property: Description("Evidence deadline: expiring (next 24 hours), expired, or none (no deadline).")]
    string? Expiry = null,
    [property: Description("Number of linked knowledge records: none, single or multiple.")]
    string? Targets = null);
