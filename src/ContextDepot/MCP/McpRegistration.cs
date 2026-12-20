using System.Text.Json;
using System.Text.Json.Serialization;
using ContextDepot.MCP.Tools;
using ModelContextProtocol;
using ModelContextProtocol.AspNetCore;

namespace ContextDepot.MCP;

/// <summary>Registers tools and administrator-approved, immutable Skill snapshots.</summary>
internal static class McpRegistration
{
    /// <summary>Configures the stateless endpoint shared by legacy clients and per-request protocol clients.</summary>
    internal static void AddContextDepotMcp(this IServiceCollection services, string? skillsRoot,
        string[] publishedNames)
    {
        var mcpJsonOptions = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.Never
        };
        var builder = services
            .AddMcpServer(options => options.ServerInstructions = ContextDepotMCPInstructions.Text)
            .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
            .WithTools<ContextTools>(mcpJsonOptions)
            .WithTools<SessionTools>(mcpJsonOptions)
            .WithTools<DocumentTools>(mcpJsonOptions)
            .WithTools<WorkspaceTools>(mcpJsonOptions)
            .WithRequestFilters(filters => filters.AddCallToolFilter(next => (context, cancellationToken) =>
                (context.Services ?? context.Server.Services)?.GetService<MCPActivityFilter>() is { } filter
                    ? filter.InvokeAsync(context, next, cancellationToken)
                    : next(context, cancellationToken)));

        SkillCatalog.Register(builder, skillsRoot, publishedNames);
    }
}
