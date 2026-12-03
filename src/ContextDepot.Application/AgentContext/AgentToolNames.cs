namespace ContextDepot.Application.AgentContext;

/// <summary>Stable MCP names shared by tool registration and knowledge delivery eligibility.</summary>
public static class AgentToolNames
{
    /// <summary>The `context_bootstrap` MCP tool name.</summary>
    public const string Bootstrap = "context_bootstrap";

    /// <summary>The `context_search` MCP tool name.</summary>
    public const string Search = "context_search";

    /// <summary>The `context_get` MCP tool name.</summary>
    public const string ContextGet = "context_get";

    /// <summary>The `document_get` MCP tool name.</summary>
    public const string DocumentGet = "document_get";

    /// <summary>The `session_recall` MCP tool name.</summary>
    public const string Recall = "session_recall";

    /// <summary>Whether a successful invocation is allowed to register delivered knowledge.</summary>
    /// <param name="toolName">The registered MCP tool name.</param>
    /// <returns><see langword="true"/> when the tool is one of the five knowledge-delivery read exits.</returns>
    public static bool DeliversKnowledge(string toolName) => toolName is Bootstrap or Search or ContextGet or DocumentGet or Recall;
}
