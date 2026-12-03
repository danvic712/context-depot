using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>What is known about observation in a requested interval.</summary>
/// <param name="Status">One of complete, partial, unknown or disabled.</param>
/// <param name="EffectiveFrom">The inclusive UTC observation boundary, if any.</param>
/// <param name="EffectiveTo">The exclusive UTC observation boundary, no later than the query's asOf.</param>
/// <param name="Reasons">Stable qualifiers for the coverage status.</param>
public sealed record ActivityCoverage(
    [property: Description("One of complete, partial, unknown or disabled.")] string Status,
    [property: Description("The inclusive UTC observation boundary, if any.")] DateTimeOffset? EffectiveFrom,
    [property: Description("The exclusive UTC observation boundary, no later than the query's asOf.")] DateTimeOffset? EffectiveTo,
    [property: Description("Stable qualifiers for the coverage status.")] IReadOnlyList<string> Reasons);
