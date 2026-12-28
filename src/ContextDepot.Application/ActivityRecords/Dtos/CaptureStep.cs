using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>An observed processing fact. Absent times must not be inferred.</summary>
/// <param name="Stage">The message, routing, processing or completion step.</param>
/// <param name="State">Recorded state: done, waiting, skipped, failed or unknown.</param>
/// <param name="At">UTC observation time when available.</param>
/// <param name="Attempts">Recorded attempts for this stage.</param>
/// <param name="Reason">Public failure or disposition code, when known.</param>
/// <param name="RetryAt">Scheduled retry in UTC, never an observation time.</param>
public sealed record CaptureStep(
    [property: Description("The message, routing, processing or completion step.")] string Stage,
    [property: Description("Recorded state: done, waiting, skipped, failed or unknown.")] string State,
    [property: Description("UTC observation time when available.")] DateTimeOffset? At,
    [property: Description("Recorded attempts for this stage.")] int? Attempts,
    [property: Description("Public failure or disposition code, when known.")] string? Reason,
    [property: Description("Scheduled retry in UTC, never an observation time.")] DateTimeOffset? RetryAt);
