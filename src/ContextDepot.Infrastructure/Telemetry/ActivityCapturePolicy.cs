using System.Text.Json;
using ContextDepot.Domain.Settings;
using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Infrastructure.RuntimeConfiguration;

namespace ContextDepot.Infrastructure.Telemetry;

internal readonly record struct ActivityCapturePolicy(bool CollectionEnabled, bool IncludeKnowledgeDetails, long DisclosureRevision)
{
    public static ActivityCapturePolicy Read(IEnumerable<ApplicationSetting> rows)
    {
        var collection = RequireSetting(rows, ActivityCollectionSetting.Key);
        var disclosure = RequireSetting(rows, ActivityCollectionSetting.IncludeKnowledgeDetailsKey);
        return new(ReadFlag(collection), ReadFlag(disclosure), disclosure.UpdatedAt.UtcTicks);
    }

    private static ApplicationSetting RequireSetting(IEnumerable<ApplicationSetting> rows, string key) =>
        rows.SingleOrDefault(row => row.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) ??
        throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingsMissing) { Data = { ["keys"] = new[] { key } } };

    private static bool ReadFlag(ApplicationSetting setting)
    {
        try
        {
            using var value = JsonDocument.Parse(setting.ValueJson);
            return value.RootElement.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingValueInvalid) { Data = { ["key"] = setting.Key } }
            };
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(InfrastructureErrorCodes.ApplicationSettingJsonInvalid, exception) { Data = { ["key"] = setting.Key } };
        }
    }
}
