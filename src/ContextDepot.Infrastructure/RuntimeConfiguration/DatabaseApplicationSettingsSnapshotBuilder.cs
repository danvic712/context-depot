using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Application.Retrieval;
using System.Text.Json;
using ContextDepot.Application.Embeddings;
using ContextDepot.Application.IndexRepair;
using ContextDepot.Application.Settings;
using ContextDepot.Domain.Settings;
using ContextDepot.Infrastructure.Options;
using Microsoft.Extensions.Configuration;

namespace ContextDepot.Infrastructure.RuntimeConfiguration;

public sealed class DatabaseApplicationSettingsSnapshotBuilder
{
    private static readonly IReadOnlyDictionary<string, string> SupportedKeys = BuildSupportedKeys();

    private static IReadOnlyDictionary<string, string> BuildSupportedKeys()
    {
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Retrieval:Semantic:ScopeTopK"] = "ContextDepot:Retrieval:Semantic:ScopeTopK",
            ["Retrieval:Semantic:CandidateTopKPerSource"] = "ContextDepot:Retrieval:Semantic:CandidateTopKPerSource",
            ["Retrieval:Semantic:OversampleFactor"] = "ContextDepot:Retrieval:Semantic:OversampleFactor",
            ["Retrieval:Semantic:RetrievalLexicalFallbackThreshold"] = "ContextDepot:Retrieval:Semantic:RetrievalLexicalFallbackThreshold",
            ["Retrieval:Semantic:DedupSimilarityThreshold"] = "ContextDepot:Retrieval:Semantic:DedupSimilarityThreshold",
            ["Retrieval:Semantic:DedupTokenOverlapThreshold"] = "ContextDepot:Retrieval:Semantic:DedupTokenOverlapThreshold",
            ["Retrieval:Search:DefaultLimit"] = "ContextDepot:Retrieval:Search:DefaultLimit",
            ["Retrieval:Search:MaxLimit"] = "ContextDepot:Retrieval:Search:MaxLimit",
            ["IndexRepair:BatchSize"] = "ContextDepot:IndexRepair:BatchSize",
            ["IndexRepair:MaxBatchesPerCycle"] = "ContextDepot:IndexRepair:MaxBatchesPerCycle",
            ["VectorCoverage:CacheDurationSeconds"] = "ContextDepot:VectorCoverage:CacheDurationSeconds",
            ["Appearance:Language"] = "ContextDepot:Appearance:Language",
            ["Appearance:Theme"] = "ContextDepot:Appearance:Theme",
            [ActivityCollectionSetting.Key] = ActivityCollectionSetting.Key,
            [ActivityCollectionSetting.IncludeKnowledgeDetailsKey] = ActivityCollectionSetting.IncludeKnowledgeDetailsKey
        };
        keys.Add(Repositories.AgentSessionSettingsRepository.HoursKey, Repositories.AgentSessionSettingsRepository.HoursKey);
        foreach (var key in Repositories.AgentSessionSettingsRepository.CaptureKeys) keys.Add(key, key);
        return keys;
    }

    public IReadOnlyDictionary<string, string?> Build(IEnumerable<ApplicationSetting> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var record in records)
        {
            if (record.Key.Equals("IndexRepair:PollIntervalSeconds", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!SupportedKeys.TryGetValue(record.Key, out var canonicalKey))
            {
                throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingKeyUnsupported) { Data = { ["key"] = record.Key } };
            }

            if (!values.TryAdd(canonicalKey, ConvertJsonScalar(record.Key, record.ValueJson)))
            {
                throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingKeyDuplicated) { Data = { ["key"] = record.Key } };
            }
        }

        var missingKeys = SupportedKeys.Values
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(key => !values.ContainsKey(key))
            .ToArray();
        if (missingKeys.Length > 0)
        {
            throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingsMissing) { Data = { ["keys"] = missingKeys } };
        }

        ValidateOptions(values);
        return values;
    }

    private static string ConvertJsonScalar(string key, string valueJson)
    {
        try
        {
            using var document = JsonDocument.Parse(valueJson);
            if (key.Equals(Repositories.AgentSessionSettingsRepository.HoursKey, StringComparison.OrdinalIgnoreCase) &&
                (document.RootElement.ValueKind != JsonValueKind.Number || !document.RootElement.TryGetInt32(out var hours) || hours is < 1 or > 24))
                throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingValueInvalid);
            if ((Repositories.AgentSessionSettingsRepository.CaptureKeys.Contains(key, StringComparer.OrdinalIgnoreCase) ||
                key.Equals(ActivityCollectionSetting.Key, StringComparison.OrdinalIgnoreCase) ||
                key.Equals(ActivityCollectionSetting.IncludeKnowledgeDetailsKey, StringComparison.OrdinalIgnoreCase)) &&
                document.RootElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingValueInvalid) { Data = { ["key"] = key } };
            }

            return document.RootElement.ValueKind switch
            {
                JsonValueKind.String => document.RootElement.GetString()!,
                JsonValueKind.Number => document.RootElement.GetRawText(),
                JsonValueKind.True => bool.TrueString.ToLowerInvariant(),
                JsonValueKind.False => bool.FalseString.ToLowerInvariant(),
                _ => throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingValueInvalid) { Data = { ["key"] = key } }
            };
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingJsonInvalid, exception) { Data = { ["key"] = key } };
        }
    }

    private static void ValidateOptions(IReadOnlyDictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

        var retrieval = Bind<RetrievalOptions>(configuration, "ContextDepot:Retrieval");
        if (!new RetrievalOptionsValidator().Validate(null, retrieval).Succeeded)
        {
            throw new InvalidOperationException(InfrastructureErrorCodes.RetrievalSettingsInvalid);
        }

        var indexRepair = Bind<IndexRepairOptions>(configuration, "ContextDepot:IndexRepair");
        if (!new IndexRepairOptionsValidator().Validate(null, indexRepair).Succeeded)
        {
            throw new InvalidOperationException(InfrastructureErrorCodes.IndexRepairSettingsInvalid);
        }

        var vectorCoverage = Bind<VectorCoverageOptions>(configuration, "ContextDepot:VectorCoverage");
        if (!new VectorCoverageOptionsValidator().Validate(null, vectorCoverage).Succeeded)
        {
            throw new InvalidOperationException(InfrastructureErrorCodes.VectorCoverageSettingsInvalid);
        }

        var appearance = Bind<AppearanceOptions>(configuration, "ContextDepot:Appearance");
        if (!new AppearanceOptionsValidator().Validate(null, appearance).Succeeded)
        {
            throw new InvalidOperationException(InfrastructureErrorCodes.AppearanceSettingsInvalid);
        }
    }

    private static T Bind<T>(IConfiguration configuration, string sectionName)
        where T : new()
    {
        var options = new T();
        configuration.GetSection(sectionName).Bind(
            options,
            binder => binder.ErrorOnUnknownConfiguration = true);
        return options;
    }
}
