using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>The recorded delivery count for one presentation.</summary>
/// <param name="Presentation">The knowledge presentation format.</param>
/// <param name="ServedCount">Recorded deliveries in this format.</param>
public sealed record ActivityPresentationCount(
    [property: Description("The knowledge presentation format.")] string Presentation,
    [property: Description("Recorded deliveries in this format.")] long ServedCount);
