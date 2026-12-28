using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Live metadata only.</summary>
/// <param name="Steps">Observed steps in chronological order.</param>
/// <param name="Extractor">Recorded extractor version when recognized.</param>
/// <param name="Source">Public client category.</param>
/// <param name="Until">UTC expiry of the live reference.</param>
public sealed record CaptureTimeline(
    [property: Description("Observed steps in chronological order.")] CaptureStep[] Steps,
    [property: Description("Recorded extractor version when recognized.")] string? Extractor,
    [property: Description("Public client category.")] string Source,
    [property: Description("UTC expiry of the live reference.")] DateTimeOffset Until);
