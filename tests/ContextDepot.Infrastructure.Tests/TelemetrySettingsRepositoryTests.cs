using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Telemetry.Dtos;
using ContextDepot.Infrastructure.Migrations;
using ContextDepot.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace ContextDepot.Infrastructure.Tests;

public sealed class TelemetrySettingsRepositoryTests
{
    [Fact]
    public void TelemetrySeedMigrationKeepsItsPredecessorsTargetModel()
    {
        var previous = new AddOtlpActivityRecords().TargetModel;
        var target = new AddTelemetrySettings().TargetModel;
        Assert.NotEmpty(target.GetEntityTypes());
        Assert.Equal(previous.ToDebugString(MetadataDebugStringOptions.LongDefault),
            target.ToDebugString(MetadataDebugStringOptions.LongDefault));
    }

    [PostgreSqlFact]
    public async Task Save_SeededRevisionCanBeClaimedByOnlyOneConcurrentWriter()
    {
        await using var fixture = await SetupDatabaseFixture.CreateAsync();
        await using var firstDb = fixture.CreateDb();
        await using var secondDb = fixture.CreateDb();
        var first = new TelemetrySettingsRepository(firstDb, TimeProvider.System);
        var second = new TelemetrySettingsRepository(secondDb, TimeProvider.System);
        Assert.Equal(StoredTelemetrySettings.Default, await first.GetAsync(CancellationToken.None));
        Assert.Equal(6, await firstDb.ApplicationSettings.CountAsync(row => row.Key.StartsWith("Telemetry:")));

        var results = await Task.WhenAll(TrySaveAsync(first, "https://one.example"), TrySaveAsync(second, "https://two.example"));
        var committed = Assert.Single(results.OfType<TelemetrySettingsCommit>());
        Assert.Single(results, result => result is null);
        Assert.Equal(1, committed.Settings.Revision);
        Assert.False(committed.IncludeKnowledgeDetails);
        Assert.Equal(committed.Settings, await first.GetAsync(CancellationToken.None));
        Assert.Equal(committed.Settings, await second.GetAsync(CancellationToken.None));

        var cleared = await first.SaveAsync(1, settings => settings with { Enabled = false, Endpoint = null, ProtectedCredential = null }, CancellationToken.None);
        Assert.Equal(2, cleared.Settings.Revision);
        Assert.Equal(cleared.Settings, await second.GetAsync(CancellationToken.None));
    }

    private static async Task<TelemetrySettingsCommit?> TrySaveAsync(TelemetrySettingsRepository repository, string endpoint)
    {
        try
        {
            return await repository.SaveAsync(0, current => current with
                { Enabled = true, Endpoint = endpoint, ProtectedCredential = "encrypted-test-value" }, CancellationToken.None);
        }
        catch (ContextDepotApplicationException exception) when (exception.ErrorCode == ApplicationErrorCodes.SettingsConflict)
        {
            return null;
        }
    }
}
