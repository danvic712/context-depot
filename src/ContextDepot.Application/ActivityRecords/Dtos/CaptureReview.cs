using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Temporary review state for an authorized candidate.</summary>
/// <param name="State">Availability of this group: eligible, linked or unavailable.</param>
/// <param name="Status">Effective review status: open, snoozed, resolved, dismissed or obsolete.</param>
/// <param name="ReviewRef">Opaque reference for resolving a linked review before expiry.</param>
/// <param name="RequestRef">Opaque confirmation reference for the indicated candidate group.</param>
/// <param name="CandidateIndices">Zero-based indices in the original extraction plan.</param>
/// <param name="SnoozedUntil">UTC reminder time for a snoozed issue.</param>
/// <param name="RequestId">Server-issued identifier bound to this confirmation.</param>
/// <param name="AsOf">Server observation time for a linked review in UTC.</param>
/// <param name="Until">Earliest UTC expiry across both linked sources.</param>
public sealed record CaptureReview(
    [property: Description("Availability of this group: eligible, linked or unavailable.")] string State,
    [property: Description("Effective review status: open, snoozed, resolved, dismissed or obsolete.")] string? Status = null,
    [property: Description("Opaque reference for resolving a linked review before expiry.")] string? ReviewRef = null,
    [property: Description("Opaque confirmation reference for the indicated candidate group.")] string? RequestRef = null,
    [property: Description("Zero-based indices in the original extraction plan.")] int[]? CandidateIndices = null,
    [property: Description("UTC reminder time for a snoozed issue.")] DateTimeOffset? SnoozedUntil = null,
    [property: Description("Server-issued confirmation identifier.")] Guid? RequestId = null,
    [property: Description("Server observation time for a linked review in UTC.")] DateTimeOffset? AsOf = null,
    [property: Description("Earliest UTC expiry across both linked sources.")] DateTimeOffset? Until = null);
