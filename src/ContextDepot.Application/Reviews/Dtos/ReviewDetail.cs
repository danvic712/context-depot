using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for detail data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewDetail(
    [property: Description("Current issue metadata without protected excerpts.")]
    ReviewRow Issue,
    [property: Description("Issue category or reason an action cannot be used.")]
    string Reason,
    [property: Description("Authorized versions and their match reasons.")]
    ReviewRecord[] Targets,
    [property: Description("Time-limited source material permitted by the current access check.")]
    ReviewEvidence Evidence,
    [property: Description("Server-calculated decisions with disabled reasons.")]
    ReviewOption[] AllowedActions,
    [property: Description("Previous decisions in reverse chronological order.")]
    ReviewResult[] History,
    [property: Description("Comparison coverage: complete, truncated, or unavailable.")]
    string ComparisonStatus,
    [property: Description("A write requires a fresh selection proof and explicit confirmation.")]
    bool RequiresTargetConfirmation,
    [property: Description("sameTurn, existingKnowledge or unknown for capture conflicts.")]
    string? ConflictOrigin,
    [property: Description("Reason an unresolved issue was invalidated.")]
    string? ObsoleteReason,
    [property: Description("Short-lived selection proof from the latest authorized detail.")]
    string? TargetToken,
    [property: Description("UTC server time used to calculate the remaining display lease.")]
    DateTimeOffset ServerNow,
    [property: Description("UTC display deadline. Hide evidence until reauthorized after this instant.")]
    DateTimeOffset? AccessValidUntil);
