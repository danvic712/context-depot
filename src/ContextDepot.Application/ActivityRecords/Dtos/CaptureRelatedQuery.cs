using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A short-lived reference for one related entry.</summary>
/// <param name="TargetRef">Opaque reference obtained from an authorized candidate.</param>
public sealed record CaptureRelatedQuery(
    [property: Description("Opaque reference obtained from an authorized candidate.")] string TargetRef);
