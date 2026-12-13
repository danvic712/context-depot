using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for row data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewRow(
    [property: Description("Identifier for the issue or target described here.")]
    Guid Id,
    [property: Description("Optimistic issue version. Refresh before resubmitting a stale decision.")]
    int Version,
    [property: Description("Workspace boundary, excluding descendants.")]
    Guid WorkspaceId,
    [property: Description("Display name of the authorized workspace.")]
    string WorkspaceName,
    [property: Description("Safe title of a visible target. Empty when no target is available.")]
    string DisplayTitle,
    [property: Description("Distinct original knowledge records linked to the issue.")]
    int TargetCount,
    [property: Description("Issue category or structured knowledge type for a target.")]
    string Kind,
    [property: Description("Review priority, high or normal.")]
    string Priority,
    [property: Description("Effective state. The closed filter includes resolved, dismissed and obsolete.")]
    string Status,
    [property: Description("Discovery source: report, scan or capture.")]
    string Source,
    [property: Description("UTC issue discovery time.")]
    DateTimeOffset CreatedAt,
    [property: Description("UTC instant when a deferred issue becomes due.")]
    DateTimeOffset? RemindAt,
    [property: Description("UTC deadline for temporary evidence.")]
    DateTimeOffset? EvidenceExpiresAt);
