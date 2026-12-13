using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for evidence data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewEvidence(
    [property: Description("Evidence availability: available, none, expired or unavailable.")]
    string State,
    [property: Description("Authorized summaries or retained knowledge evidence.")]
    ReviewCandidate[] Candidates,
    [property: Description("UTC expiration of this record, source or preview.")]
    DateTimeOffset? ExpiresAt = null);
