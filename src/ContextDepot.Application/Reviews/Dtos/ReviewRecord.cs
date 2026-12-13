using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for record data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewRecord(
    [property: Description("Identifier for the issue or target described here.")]
    Guid Id,
    [property: Description("Optional original record title.")]
    string? Title,
    [property: Description("Authorized record body, or user-entered text for correct and supplement only.")]
    string Content,
    [property: Description("Issue category or structured knowledge type for a target.")]
    string Kind,
    [property: Description("Stable record key when present.")]
    string? Key,
    [property: Description("Inclusive UTC start of validity.")]
    DateTimeOffset? ValidFrom,
    [property: Description("Exclusive UTC end of validity.")]
    DateTimeOffset? ValidUntil,
    [property: Description("UTC expiration of this record, source or preview.")]
    DateTimeOffset? ExpiresAt,
    [property: Description("Effective state. The closed filter includes resolved, dismissed and obsolete.")]
    string Status,
    [property: Description("Eligible for ordinary retrieval, without a ranking guarantee.")]
    bool RetrievalEligible,
    [property: Description("Origin of this association. Current suggestions are not original evidence.")]
    string MatchReason);
