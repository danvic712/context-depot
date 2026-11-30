using ContextDepot.Application.Shared.Dtos;

namespace ContextDepot.Application.ActivityRecords.Contracts;

/// <summary>Provides stable MCP tool names from the Host's registered primitive collection.</summary>
public interface IActivityToolCatalog
{
    /// <summary>Reads the names currently registered on the MCP server.</summary>
    IReadOnlyList<string> GetToolNames();
}
