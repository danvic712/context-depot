using System.ComponentModel;
using System.Text.Json.Serialization;

namespace ContextDepot.Application.Settings.Dtos;

/// <summary>Visible paired turns completed within the last 24 hours.</summary>
/// <param name="AsOf">Exclusive UTC database snapshot time.</param>
/// <param name="Enabled">Whether session capture is enabled.</param>
/// <param name="WindowStart">Inclusive UTC time, omitted when disabled.</param>
/// <param name="Turns">Counts by turn, omitted when disabled.</param>
/// <param name="Candidates">Counts by validated slot, omitted when disabled.</param>
/// <param name="WithoutCreatedBreakdown">Partition of turns without creation, omitted when disabled.</param>
public sealed record CaptureOutcomeSnapshot(
    [property: Description("Exclusive UTC database snapshot time.")] DateTimeOffset AsOf,
    [property: Description("Whether session capture is enabled.")] bool Enabled,
    [property: Description("Inclusive UTC time, omitted when disabled."), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? WindowStart = null,
    [property: Description("Counts by turn, omitted when disabled."), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CaptureTurnCounts? Turns = null,
    [property: Description("Counts by validated slot, omitted when disabled."), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CaptureCandidateCounts? Candidates = null,
    [property: Description("Partition of turns.withoutCreated, omitted when disabled."), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CaptureWithoutCreatedBreakdown? WithoutCreatedBreakdown = null);
