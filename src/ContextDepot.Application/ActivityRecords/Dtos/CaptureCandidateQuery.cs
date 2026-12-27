using System.ComponentModel;
using System.Text.Json.Serialization;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A candidate in a currently authorized turn.</summary>
/// <param name="TurnRef">Opaque reference from live turn details.</param>
/// <param name="Index">Zero-based committed candidate index from zero through two.</param>
public sealed record CaptureCandidateQuery(
    [property: Description("Opaque reference from live turn details.")] string TurnRef,
    [property: Description("Zero-based committed candidate index from zero through two.")]
    [property: JsonRequired] int Index);
