namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>The current collection state and the registered tool filters.</summary>
/// <param name="CollectionEnabled">Whether newly entered calls are collected.</param>
/// <param name="CurrentDayUtc">The current UTC calendar day.</param>
/// <param name="ToolNames">Stable tool names registered on the MCP server.</param>
public sealed record ActivityAvailability(bool CollectionEnabled, DateOnly CurrentDayUtc, IReadOnlyList<string> ToolNames);
