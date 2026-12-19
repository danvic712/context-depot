using System.Text.Json.Serialization;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Counts of visible, paired turns, never individual messages.</summary>
/// <param name="AsOf">Database snapshot time in UTC.</param>
/// <param name="Enabled">Whether the local capture processor is enabled.</param>
/// <param name="Queued">Due turns without a valid lease.</param>
/// <param name="Processing">Turns with a valid processing lease.</param>
/// <param name="Deferred">Pending turns scheduled for later.</param>
public sealed record CaptureProcessingSnapshot(DateTimeOffset AsOf, bool Enabled,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Queued = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Processing = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Deferred = null);
