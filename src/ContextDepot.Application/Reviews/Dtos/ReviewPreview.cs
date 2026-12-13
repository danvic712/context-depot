using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for preview data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewPreview(
    [property: Description("Time-limited proof of the exact previewed command, required on commit.")]
    string PreviewToken,
    [property: Description("UTC expiration of this record, source or preview.")]
    DateTimeOffset ExpiresAt,
    [property: Description("Current target content prior to the proposed change.")]
    string? Before,
    [property: Description("Proposed user-approved text for replacement or addition.")]
    string? After,
    [property: Description("Identifiers not removed from ordinary retrieval by this decision.")]
    Guid[] Retained,
    [property: Description("Expected effect: replace, add, remove or none.")]
    string RetrievalImpact,
    [property: Description("Effective state. The closed filter includes resolved, dismissed and obsolete.")]
    string Status,
    [property: Description("UTC instant when a deferred issue becomes due.")]
    DateTimeOffset? RemindAt,
    [property: Description("UTC server time used to calculate the remaining display lease.")]
    DateTimeOffset ServerNow,
    [property: Description("UTC display deadline. Hide evidence until reauthorized after this instant.")]
    DateTimeOffset? AccessValidUntil);
