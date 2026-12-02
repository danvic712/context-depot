using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using ContextDepot.Infrastructure.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextDepot.Infrastructure.Tests;

public sealed class ActivityCollectionSettingsPublicationTests
{
    [Fact]
    public async Task SaveAndPublishAsync_PublishesConfirmedDisableWithoutRereadingTheDatabase()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var provider = new DatabaseApplicationSettingsConfigurationProvider();
        provider.Publish(new Dictionary<string, string?>
        {
            [ActivityCollectionSetting.Key] = "true",
            ["AgentSessions:Enabled"] = "true"
        });
        var telemetry = new TelemetryRuntimeState(TimeProvider.System);
        telemetry.Publish(capture: new ActivityCapturePolicy(true, false, 0));
        var publisher = new DatabaseApplicationSettingsSnapshotLoader(services.GetRequiredService<IServiceScopeFactory>(),
            provider, new(), NullLogger<DatabaseApplicationSettingsSnapshotLoader>.Instance, telemetry);
        using var request = new CancellationTokenSource();
        var saved = new ActivityCollectionSettings(false, true, DateTimeOffset.UnixEpoch);

        var result = await publisher.SaveAndPublishAsync(token =>
        {
            Assert.Equal(request.Token, token);
            request.Cancel();
            return Task.FromResult((saved, 1L));
        }, request.Token);

        Assert.Equal(saved, result);
        Assert.False(telemetry.Capture().CollectionEnabled);
        Assert.True(telemetry.Capture().IncludeKnowledgeDetails);
        Assert.True(provider.TryGet(ActivityCollectionSetting.Key, out var enabled));
        Assert.Equal("false", enabled);
        Assert.True(provider.TryGet(ActivityCollectionSetting.IncludeKnowledgeDetailsKey, out var includeDetails));
        Assert.Equal("true", includeDetails);
        Assert.True(provider.TryGet("AgentSessions:Enabled", out var sessions));
        Assert.Equal("true", sessions);
    }
}
