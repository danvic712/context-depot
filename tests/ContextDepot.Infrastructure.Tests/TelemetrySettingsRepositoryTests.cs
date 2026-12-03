using ContextDepot.Infrastructure.Migrations;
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
}
