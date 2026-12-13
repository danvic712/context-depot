using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for batch data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewBatch(
    [property: Description("Number of left-hand records scanned in this batch.")]
    int Examined,
    [property: Description("Newly discovered issues, excluding already known fingerprints.")]
    int Created,
    [property: Description("Previously reported matches encountered in the batch.")]
    int Existing,
    [property: Description("One or more comparisons were capped in this batch.")]
    bool Truncated,
    [property: Description("Opaque next batch token, absent when the result set is exhausted.")]
    string? NextCursor);
