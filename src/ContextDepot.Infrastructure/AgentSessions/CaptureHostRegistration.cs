namespace ContextDepot.Infrastructure.AgentSessions;

/// <summary>Private server-side registration for a single host and MCP key.</summary>
public sealed class CaptureHostRegistration
{
    /// <summary>Identifier of the MCP access key, never its credential.</summary>
    public string? KeyId { get; set; }

    /// <summary>Independent host secret encoded as 64 hexadecimal characters.</summary>
    public string? Secret { get; set; }
}
