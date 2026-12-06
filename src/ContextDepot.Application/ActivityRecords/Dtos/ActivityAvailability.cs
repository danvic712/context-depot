using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>The current collection state and the registered tool filters.</summary>
/// <param name="CollectionEnabled">Whether newly entered calls are collected.</param>
/// <param name="CurrentDayUtc">The current UTC calendar day.</param>
/// <param name="ToolNames">Stable tool names registered on the MCP server.</param>
/// <param name="CurrentDay">The server's current calendar day in the requested time zone.</param>
public sealed record ActivityAvailability(
    [property: Description("Whether newly entered calls are collected.")] bool CollectionEnabled,
    [property: Description("The current UTC calendar day.")] DateOnly CurrentDayUtc,
    [property: Description("Stable tool names registered on the MCP server.")] IReadOnlyList<string> ToolNames,
    [property: Description("The current calendar day in the requested time zone; UTC when omitted.")] DateOnly CurrentDay);
