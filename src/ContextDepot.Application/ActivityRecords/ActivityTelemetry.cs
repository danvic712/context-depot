using System.Text.Json;

namespace ContextDepot.Application.ActivityRecords;

/// <summary>The property allowlist and fixed names for the persisted activity telemetry contract.</summary>
public static class ActivityTelemetry
{
    /// <summary>The instrumentation scope shared by activity spans and metrics.</summary>
    public const string ScopeName = "ContextDepot.ActivityRecords";

    /// <summary>The version of the activity span and event contract.</summary>
    public const string ScopeVersion = "1.0.0";

    /// <summary>The span name for a matched and authenticated MCP call.</summary>
    public const string CallName = "context-depot.mcp.call";

    /// <summary>The event name for one distinct knowledge reference returned by a call.</summary>
    public const string ReturnedName = "context-depot.knowledge.returned";

    /// <summary>The local-only identifier of the authenticating access key.</summary>
    public const string KeyId = "context-depot.access_key.id";

    /// <summary>The registered MCP tool name attribute.</summary>
    public const string Tool = "context-depot.tool.name";

    /// <summary>The normalized self-declared agent tag attribute.</summary>
    public const string Source = "context-depot.agent.source";

    /// <summary>The outcome attribute for a completed MCP call.</summary>
    public const string Outcome = "context-depot.call.outcome";

    /// <summary>The allowlisted failure category attribute; never a raw error message.</summary>
    public const string Error = "context-depot.error.category";

    /// <summary>The count of distinct returned references before any export redaction.</summary>
    public const string ReturnedCount = "context-depot.knowledge.returned_count";

    /// <summary>The workspace identifier attribute on a knowledge event.</summary>
    public const string WorkspaceId = "context-depot.workspace.id";

    /// <summary>The knowledge identifier attribute on a knowledge event.</summary>
    public const string KnowledgeId = "context-depot.knowledge.id";

    /// <summary>The context or document discriminator on a knowledge event.</summary>
    public const string Kind = "context-depot.knowledge.kind";

    /// <summary>The format in which the knowledge was returned.</summary>
    public const string Presentation = "context-depot.knowledge.presentation";

    /// <summary>The distinct document version buckets attributed to a knowledge event.</summary>
    public const string Versions = "context-depot.knowledge.version_buckets";

    /// <summary>The serialized OTLP InstrumentationScope for persisted activity spans.</summary>
    public static string Scope { get; } = JsonSerializer.Serialize(new { name = ScopeName, version = ScopeVersion });
}
