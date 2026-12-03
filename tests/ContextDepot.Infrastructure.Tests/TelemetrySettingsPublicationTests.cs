using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Domain.Settings;
using ContextDepot.Application.Telemetry.Dtos;
using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using ContextDepot.Infrastructure.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextDepot.Infrastructure.Tests;

public sealed class TelemetrySettingsPublicationTests
{
    [Fact]
    public async Task Save_PublishesOnlyCommittedSettingsEvenIfTheRequestWasCanceled()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var runtime = new TelemetryRuntimeState(TimeProvider.System);
        var provider = new DatabaseApplicationSettingsConfigurationProvider();
        var publisher = new DatabaseApplicationSettingsSnapshotLoader(services.GetRequiredService<IServiceScopeFactory>(),
            provider, new(), NullLogger<DatabaseApplicationSettingsSnapshotLoader>.Instance, runtime);
        using var request = new CancellationTokenSource();
        var committed = new TaskCompletionSource<TelemetrySettingsCommit>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stored = new StoredTelemetrySettings(true, "https://collector.example", true, false, 1, "encrypted-value");

        var save = publisher.SaveAndPublishTelemetryAsync(_ => committed.Task, request.Token);
        Assert.False(runtime.Capture().SendsTraces);
        request.Cancel();
        committed.SetResult(new(stored, false, false, 42));
        Assert.Equal(stored, await save);
        var current = runtime.Capture();
        Assert.True(current.SendsTraces);
        Assert.False(current.SendsMetrics);
        Assert.Equal(1, current.Epoch);
        Assert.Equal(1, current.DisclosureEpoch);
        Assert.False(provider.TryGet("Telemetry:ProtectedCredential", out _));
    }

    [Fact]
    public async Task DisclosureChange_UpdatesOnlyTheProductFenceAndDoesNotResetTheGlobalWindow()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var runtime = new TelemetryRuntimeState(TimeProvider.System);
        var publisher = new DatabaseApplicationSettingsSnapshotLoader(services.GetRequiredService<IServiceScopeFactory>(),
            new(), new(), NullLogger<DatabaseApplicationSettingsSnapshotLoader>.Instance, runtime);
        var stored = new StoredTelemetrySettings(true, "https://collector.example", true, true, 1, null);
        await publisher.SaveAndPublishTelemetryAsync(_ => Task.FromResult(new TelemetrySettingsCommit(stored, false, false, 0)), CancellationToken.None);
        var global = runtime.Capture();
        await publisher.SaveAndPublishAsync(_ => Task.FromResult((new ActivityCollectionSettings(true, true, null), 20L)), CancellationToken.None);
        var entered = runtime.Capture();
        await publisher.SaveAndPublishAsync(_ => Task.FromResult((new ActivityCollectionSettings(true, false, null), 21L)), CancellationToken.None);
        var next = runtime.Capture();
        Assert.True(entered.CollectionEnabled);
        Assert.True(next.CollectionEnabled);
        Assert.True(entered.IncludeKnowledgeDetails);
        Assert.False(next.IncludeKnowledgeDetails);
        Assert.Equal(1, entered.DisclosureEpoch);
        Assert.Equal(2, next.DisclosureEpoch);
        Assert.Equal(global.Epoch, next.Epoch);
        Assert.Equal(global.StartedAt, next.StartedAt);
    }

    [Theory]
    [InlineData(null, InfrastructureErrorCodes.ApplicationSettingsMissing)]
    [InlineData("truex", InfrastructureErrorCodes.ApplicationSettingJsonInvalid)]
    [InlineData("\"true\"", InfrastructureErrorCodes.ApplicationSettingValueInvalid)]
    public void CapturePolicy_RejectsMissingOrMalformedActivityFlags(string? value, string errorCode)
    {
        var rows = new List<ApplicationSetting> { new() { Key = ActivityCollectionSetting.Key, ValueJson = " true " } };
        if (value is not null) rows.Add(new() { Key = ActivityCollectionSetting.IncludeKnowledgeDetailsKey, ValueJson = value });
        var failure = Assert.Throws<InvalidOperationException>(() => ActivityCapturePolicy.Read(rows));
        Assert.Equal(errorCode, failure.Message);
    }

    [Fact]
    public void ScalarRows_RoundTripClearedFieldsAndRejectIncompleteSnapshots()
    {
        var stored = new StoredTelemetrySettings(false, null, false, true, 2, null);
        var values = TelemetrySettingRows.Serialize(stored);
        var rows = values.Select(pair => new ApplicationSetting { Key = pair.Key, ValueJson = pair.Value }).ToArray();
        Assert.DoesNotContain("null", values.Values);
        Assert.Equal(stored, TelemetrySettingRows.Read(rows));
        Assert.Null(TelemetrySettingRows.Read([]));
        Assert.Null(TelemetrySettingRows.Read(rows.Take(5)));
        rows.Single(row => row.Key == "Telemetry:Endpoint").ValueJson = "\"http://collector.example\"";
        Assert.Null(TelemetrySettingRows.Read(rows));
    }
}
