namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>What is known about observation in a requested interval.</summary>
/// <param name="Status">One of complete, partial, unknown or disabled.</param>
/// <param name="EffectiveFrom">The inclusive UTC observation boundary, if any.</param>
/// <param name="EffectiveTo">The exclusive UTC observation boundary, no later than the query's asOf.</param>
/// <param name="Reasons">Stable qualifiers for the coverage status.</param>
public sealed record ActivityCoverage(string Status, DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveTo,
    IReadOnlyList<string> Reasons);
