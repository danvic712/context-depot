using ContextDepot.Application.Settings.Dtos;

namespace ContextDepot.Application.Settings.Contracts;

/// <summary>Persists independent session capture and review switches.</summary>
public interface IAgentSessionSettingsRepository
{
    /// <summary>Read both flags and evidence availability.</summary>
    Task<AgentSessionSettingsDto> GetAsync(CancellationToken cancellationToken);

    /// <summary>Persist exactly the switch specified in the validated request.</summary>
    Task SaveAsync(SaveAgentSessionSettingsRequest request, CancellationToken cancellationToken);
}
