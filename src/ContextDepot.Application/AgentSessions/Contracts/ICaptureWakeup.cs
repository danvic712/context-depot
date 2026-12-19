namespace ContextDepot.Application.AgentSessions.Contracts;

/// <summary>Coalesce post-commit notifications without carrying conversation data.</summary>
public interface ICaptureWakeup
{
    /// <summary>Request a background scan without waiting for completion.</summary>
    void Signal();
}
