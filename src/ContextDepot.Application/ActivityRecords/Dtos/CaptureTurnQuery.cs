using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Short-lived locator from a visible turn.</summary>
/// <param name="TurnRef">An opaque turn reference valid for up to 15 minutes. Repeat the query after it expires.</param>
public sealed record CaptureTurnQuery(
    [property: Description("An opaque turn reference valid for up to 15 minutes. Repeat the query after it expires.")] string TurnRef);
