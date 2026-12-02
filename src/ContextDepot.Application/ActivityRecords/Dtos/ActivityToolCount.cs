using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>The recorded delivery count for one tool.</summary>
/// <param name="ToolName">The registered MCP tool name.</param>
/// <param name="ServedCount">Recorded deliveries by the tool.</param>
public sealed record ActivityToolCount(
    [property: Description("The registered MCP tool name.")] string ToolName,
    [property: Description("Recorded deliveries by the tool.")] long ServedCount);
