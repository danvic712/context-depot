using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for summary data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewSummary(
    [property: Description("Number of distinct visible issues due for review.")]
    int OpenCount,
    [property: Description("High-priority issues currently due.")]
    int HighPriorityCount,
    [property: Description("Due issues whose evidence expires within one day.")]
    int ExpiringWithin24hCount,
    [property: Description("Up to three highest-priority issues without candidate or quote text.")]
    ReviewRow[] PreviewItems,
    [property: Description("Open counts grouped by workspace.")]
    ReviewCount[] Workspaces);
