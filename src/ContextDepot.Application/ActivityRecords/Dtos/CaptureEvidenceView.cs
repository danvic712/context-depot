using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Temporary evidence, omitted when unavailable.</summary>
/// <param name="AsOf">Server observation time in UTC.</param>
/// <param name="Until">UTC expiry of the evidence.</param>
/// <param name="Summary">Authorized candidate summary or current related knowledge.</param>
/// <param name="Quote">Shortest verified supporting fragment.</param>
/// <param name="Targets">Verified related entries, if any.</param>
/// <param name="Conflicts">Other zero-based candidate indices in the same confirmed conflict group.</param>
/// <param name="Review">Authorized review availability for this candidate group.</param>
public sealed record CaptureEvidenceView(
    [property: Description("Server observation time in UTC.")] DateTimeOffset AsOf,
    [property: Description("UTC expiry of the evidence.")] DateTimeOffset Until,
    [property: Description("Authorized candidate summary or current related knowledge.")] string? Summary,
    [property: Description("Shortest verified supporting fragment.")] string? Quote,
    [property: Description("Verified related entries, if any.")] CaptureTarget[] Targets,
    [property: Description("Other zero-based candidate indices in the same confirmed conflict group.")] int[]? Conflicts = null,
    [property: Description("Authorized review availability for this candidate group.")] CaptureReview? Review = null);
