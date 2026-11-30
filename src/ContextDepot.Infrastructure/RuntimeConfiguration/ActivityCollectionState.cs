using ContextDepot.Application.Settings.Contracts;

namespace ContextDepot.Infrastructure.RuntimeConfiguration;

internal sealed class ActivityCollectionState(DatabaseApplicationSettingsConfigurationProvider settings) : IActivityCollectionState
{
    public bool CollectionEnabled => settings.TryGet(ActivityCollectionSetting.Key, out var value) &&
        bool.TryParse(value, out var enabled) && enabled;
}
