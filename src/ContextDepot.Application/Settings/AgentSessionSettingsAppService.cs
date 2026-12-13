using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application.Shared.Validation;
using FluentValidation;

namespace ContextDepot.Application.Settings;

/// <summary>Coordinates independent changes to capture and evidence access.</summary>
public sealed class AgentSessionSettingsAppService(
    IAgentSessionSettingsRepository repository,
    IValidator<SaveAgentSessionSettingsRequest> validator,
    IAgentSessionSettingsPublisher publisher)
{
    /// <summary>Read stored switches and local evidence readiness without disclosing the key.</summary>
    public Task<AgentSessionSettingsDto> GetAsync(CancellationToken cancellationToken) =>
        repository.GetAsync(cancellationToken);

    /// <summary>Validate and publish one switch, then return the authoritative settings.</summary>
    public async Task<AgentSessionSettingsDto> SaveAsync(SaveAgentSessionSettingsRequest request, CancellationToken cancellationToken)
    {
        await validator.ValidateBusinessRulesAsync(request, cancellationToken);
        await publisher.SaveAndPublishSessionAsync(request, token => repository.SaveAsync(request, token), cancellationToken);
        return await repository.GetAsync(cancellationToken);
    }
}
