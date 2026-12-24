using System.ComponentModel;
using System.Text.Json.Serialization;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Original actions from verifiable turns.</summary>
/// <param name="Total">All reported slots.</param>
/// <param name="Created">New records.</param>
/// <param name="Reused">Existing or same-turn records.</param>
/// <param name="Rejected">Invalid or unsupported candidates.</param>
/// <param name="Skipped">Candidates blocked by comparison.</param>
/// <param name="RejectionReasons">Counts by rejection reason.</param>
/// <param name="SkipReasons">Counts by skip reason.</param>
public sealed record CaptureCandidateCounts(
    [property: Description("All reported slots.")] long Total,
    [property: Description("New records.")] long Created,
    [property: Description("Existing or same-turn records.")] long Reused,
    [property: Description("Invalid or unsupported candidates.")] long Rejected,
    [property: Description("Candidates blocked by comparison.")] long Skipped,
    [property: Description("Counts by rejection reason.")] CaptureRejectionReasons RejectionReasons,
    [property: Description("Counts by skip reason.")] CaptureSkipReasons SkipReasons);
