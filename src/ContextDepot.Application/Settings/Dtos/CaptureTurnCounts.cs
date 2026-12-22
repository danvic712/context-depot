using System.ComponentModel;
using System.Text.Json.Serialization;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Mutually exclusive turn outcomes.</summary>
/// <param name="Total">All visible terminal turns.</param>
/// <param name="Failed">Either message failed.</param>
/// <param name="WithCreated">At least one new record.</param>
/// <param name="WithoutCreated">Valid candidates without a new record.</param>
/// <param name="NoDurableKnowledge">Empty extraction.</param>
/// <param name="Other">Legacy or unverifiable results.</param>
public sealed record CaptureTurnCounts(
    [property: Description("All visible terminal turns.")] long Total,
    [property: Description("Either message failed.")] long Failed,
    [property: Description("At least one new record.")] long WithCreated,
    [property: Description("Valid candidates without a new record.")] long WithoutCreated,
    [property: Description("Empty extraction.")] long NoDurableKnowledge,
    [property: Description("Legacy or unverifiable results.")] long Other);
