using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Call or turn diagnosis. Expired live links do not invalidate the historical conclusion.</summary>
/// <param name="AsOf">The database snapshot time in UTC.</param>
/// <param name="State">The capture state. final indicates a retained result, linked a live turn, disabled that session memory is off, and unavailable that no result is visible.</param>
/// <param name="Result">The authorized outcome or current progress. Omitted when unavailable.</param>
/// <param name="SessionRef">An opaque session reference valid for up to 15 minutes. Repeat the query after it expires.</param>
/// <param name="TurnRef">An opaque turn reference valid for up to 15 minutes. Repeat the query after it expires.</param>
/// <param name="Turn">The live turn if still visible. The retained result remains available after the turn expires.</param>
public sealed record CaptureActivityDetail(
    [property: Description("The database snapshot time in UTC.")] DateTimeOffset AsOf,
    [property: Description("The capture state. final indicates a retained result, linked a live turn, disabled that session memory is off, and unavailable that no result is visible.")] string State,
    [property: Description("The authorized outcome or current progress. Omitted when unavailable.")] CaptureConclusion? Result = null,
    [property: Description("An opaque session reference valid for up to 15 minutes. Repeat the query after it expires.")] string? SessionRef = null,
    [property: Description("An opaque turn reference valid for up to 15 minutes. Repeat the query after it expires.")] string? TurnRef = null,
    [property: Description("The live turn if still visible. The retained result remains available after the turn expires.")] CaptureTurnView? Turn = null);
