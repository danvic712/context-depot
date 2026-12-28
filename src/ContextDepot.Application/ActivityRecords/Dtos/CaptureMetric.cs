using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Distinct affected turns and associated item or session counts.</summary>
/// <param name="TurnCount">Distinct visible logical turns in this bucket.</param>
/// <param name="ItemCount">Number of confirmed candidate actions, omitted for failures.</param>
/// <param name="SessionCount">Distinct sessions with at least one affected turn.</param>
public sealed record CaptureMetric(
    [property: Description("Distinct visible logical turns in this bucket.")] int TurnCount,
    [property: Description("Number of confirmed candidate actions, omitted for failures.")] int? ItemCount,
    [property: Description("Distinct sessions with at least one affected turn.")] int? SessionCount);
