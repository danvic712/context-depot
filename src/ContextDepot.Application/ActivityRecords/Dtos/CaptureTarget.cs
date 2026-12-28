using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A reference to a currently authorized entry.</summary>
/// <param name="TargetRef">Short-lived opaque navigation reference.</param>
/// <param name="Summary">Bounded preview only for the original version.</param>
/// <param name="Updated">Whether the original version has changed.</param>
public sealed record CaptureTarget(
    [property: Description("Short-lived opaque navigation reference.")] string TargetRef,
    [property: Description("Bounded preview only for the original version.")] string? Summary,
    [property: Description("Whether the original version has changed.")] bool Updated);
