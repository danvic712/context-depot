using ContextDepot.Application.ActivityRecords.Contracts;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

namespace ContextDepot.MCP;

internal sealed class MCPRegisteredToolCatalog(IOptions<McpServerOptions> options) : IActivityToolCatalog
{
    public IReadOnlyList<string> GetToolNames() =>
        options.Value.ToolCollection?.Select(tool => tool.ProtocolTool.Name).ToArray() ?? [];
}
