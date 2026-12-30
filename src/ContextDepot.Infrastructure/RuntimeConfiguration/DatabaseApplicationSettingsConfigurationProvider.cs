using System.Text.Json;
using ContextDepot.Application.AgentSessions;
using Microsoft.Extensions.Configuration;
using ContextDepot.Application.Settings.Dtos;

namespace ContextDepot.Infrastructure.RuntimeConfiguration;

public sealed class DatabaseApplicationSettingsConfigurationProvider : ConfigurationProvider
{
    public bool HasPublishedSnapshot { get; private set; }

    /// <summary>Only explicit database publication can replace the snapshot, including during host reloads.</summary>
    public override void Set(string key, string? value)
    {
        // IConfiguration forwards indexer writes to every provider. This source is read-only.
    }

    public bool HasSameSnapshot(IReadOnlyDictionary<string, string?> candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (!HasPublishedSnapshot || Data.Count != candidate.Count)
        {
            return false;
        }

        return candidate.All(pair =>
            Data.TryGetValue(pair.Key, out var currentValue) &&
            string.Equals(currentValue, pair.Value, StringComparison.Ordinal));
    }

    public void Publish(IReadOnlyDictionary<string, string?> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Data = new Dictionary<string, string?>(snapshot, StringComparer.OrdinalIgnoreCase);
        HasPublishedSnapshot = true;
        OnReload();
    }

    /// <summary>Read all capture switches from one database snapshot. Keep capture off until it is published.</summary>
    internal void ConfigureSessionCapture(SessionCaptureOptions options)
    {
        var snapshot = Data;
        bool Read(string field) => snapshot.TryGetValue("AgentSessions:" + field, out var value) && value == "true";
        options.Enabled = Read(nameof(options.Enabled));
        options.WorkspaceRecoveryHours = snapshot.TryGetValue(Repositories.AgentSessionSettingsRepository.HoursKey, out var configured) &&
            int.TryParse(configured, out var hours) ? hours : 24;
        options.EnableWorkspaceRecovery = Read(nameof(options.EnableWorkspaceRecovery));
        options.EnableInlineProjectRouting = Read(nameof(options.EnableInlineProjectRouting));
        options.EnableShortSummaries = Read(nameof(options.EnableShortSummaries));
        options.EnableDecisionReview = Read(nameof(options.EnableDecisionReview));
        options.EnableQuoteRecovery = Read(nameof(options.EnableQuoteRecovery));
        options.EnableEvidenceIds = Read(nameof(options.EnableEvidenceIds));
        options.EnableIndependentAttributes = Read(nameof(options.EnableIndependentAttributes));
        options.AllowActivityEvidence = Read(nameof(options.AllowActivityEvidence));
        options.EnableVectorGapRecovery = Read(nameof(options.EnableVectorGapRecovery));
    }

    internal void PublishSessionMemory<T>(string key, T enabled)
    {
        var snapshot = new Dictionary<string, string?>(Data, StringComparer.OrdinalIgnoreCase)
        {
            [key] = JsonSerializer.Serialize(enabled)
        };
        if (!HasSameSnapshot(snapshot)) Publish(snapshot);
    }

    internal void PublishActivityCollection(ActivityCollectionSettings settings)
    {
        var snapshot = new Dictionary<string, string?>(Data, StringComparer.OrdinalIgnoreCase)
        {
            [ActivityCollectionSetting.Key] = JsonSerializer.Serialize(settings.CollectionEnabled),
            [ActivityCollectionSetting.IncludeKnowledgeDetailsKey] = JsonSerializer.Serialize(settings.IncludeKnowledgeDetails)
        };
        if (!HasSameSnapshot(snapshot)) Publish(snapshot);
    }
}
