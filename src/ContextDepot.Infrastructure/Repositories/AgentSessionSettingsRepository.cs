using System.Text.Json;
using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

/// <summary>Reads the two independent settings and writes only the requested switch.</summary>
public sealed class AgentSessionSettingsRepository(
    ContextDepotDbContext db, TimeProvider timeProvider, ReviewFingerprintKey keys) : IAgentSessionSettingsRepository
{
    internal const string EnabledKey = "AgentSessions:Enabled";

    /// <inheritdoc />
    public async Task<AgentSessionSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var values = await db.ApplicationSettings.AsNoTracking()
            .Where(row => row.Key == EnabledKey || row.Key == ReviewEvidenceSettings.EnabledKey ||
                row.Key == ReviewEvidenceSettings.SecretKey)
            .ToDictionaryAsync(row => row.Key, row => row.ValueJson, cancellationToken);
        return Read(values, keys);
    }

    internal static AgentSessionSettingsDto Read(Dictionary<string, string> values, ReviewFingerprintKey keys)
    {
        var flag = values.GetValueOrDefault(ReviewEvidenceSettings.EnabledKey);
        var available = (flag is "true" or "false") && keys.ReadKey(values.GetValueOrDefault(ReviewEvidenceSettings.SecretKey)) is not null;
        return new(JsonSerializer.Deserialize<bool>(values[EnabledKey]), flag == "true", available);
    }

    /// <inheritdoc />
    public async Task SaveAsync(SaveAgentSessionSettingsRequest request, CancellationToken cancellationToken)
    {
        var key = request.Enabled.HasValue ? EnabledKey : ReviewEvidenceSettings.EnabledKey;
        var enabled = request.Enabled ?? request.AllowCaptureEvidence!.Value;
        var valueJson = JsonSerializer.Serialize(enabled);
        var now = timeProvider.GetUtcNow();
        var affected = await db.ApplicationSettings.Where(setting => setting.Key == key)
            .ExecuteUpdateAsync(update => update
                .SetProperty(setting => setting.ValueJson, valueJson)
                .SetProperty(setting => setting.UpdatedAt, now), cancellationToken);
        if (affected != 1)
            throw new InvalidOperationException(InfrastructureErrorCodes.AgentSessionSettingMissing);
    }
}
