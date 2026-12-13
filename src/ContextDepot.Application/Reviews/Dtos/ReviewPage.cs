using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for page data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewPage(
    [property: Description("Visible issues in priority and expiry order.")]
    ReviewRow[] Items,
    [property: Description("Opaque next batch token, absent when the result set is exhausted.")]
    string? NextCursor);
