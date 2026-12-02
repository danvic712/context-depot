using ContextDepot.Application.Telemetry.Dtos;
using ContextDepot.Application.Telemetry.Contracts;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.Settings;
using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using ContextDepot.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

internal sealed class TelemetrySettingsRepository(ContextDepotDbContext db, TimeProvider clock) : ITelemetrySettingsRepository
{
    private IQueryable<ApplicationSetting> Rows => db.ApplicationSettings.Where(row => TelemetrySettingRows.Keys.Contains(row.Key));

    public Task<StoredTelemetrySettings> GetAsync(CancellationToken cancellationToken) => ActivityDatabaseFailure.ExecuteAsync(async () =>
        Read(await Rows.AsNoTracking().ToArrayAsync(cancellationToken)), cancellationToken);

    public Task<TelemetrySettingsCommit> SaveAsync(long revision, Func<StoredTelemetrySettings, StoredTelemetrySettings> update,
        CancellationToken cancellationToken) => ActivityDatabaseFailure.ExecuteAsync(() => SaveCoreAsync(revision, update, cancellationToken), cancellationToken);

    private async Task<TelemetrySettingsCommit> SaveCoreAsync(long revision, Func<StoredTelemetrySettings, StoredTelemetrySettings> update,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var snapshot = await db.ApplicationSettings.Where(row => TelemetrySettingRows.Keys.Contains(row.Key) ||
            row.Key == ActivityCollectionSetting.Key || row.Key == ActivityCollectionSetting.IncludeKnowledgeDetailsKey).AsNoTracking().ToArrayAsync(cancellationToken);
        var activity = ActivityCapturePolicy.Read(snapshot);
        var rows = snapshot.Where(row => TelemetrySettingRows.Keys.Contains(row.Key))
            .ToDictionary(row => row.Key, StringComparer.Ordinal);
        var current = Read(rows.Values);
        if (revision != current.Revision) throw new ContextDepotApplicationException(ApplicationErrorCodes.SettingsConflict);
        var next = update(current);
        if (next != current)
        {
            next = next with { Revision = checked(current.Revision + 1) };
            var now = clock.GetUtcNow();
            // The first update atomically claims the revision. Other Hosts cannot commit until
            // this transaction finishes, and a stale compare-and-swap changes zero rows.
            var values = TelemetrySettingRows.Serialize(next);
            var previousRevision = rows[TelemetrySettingRows.RevisionKey].ValueJson;
            var newRevision = values[TelemetrySettingRows.RevisionKey];
            if (await Rows.Where(row => row.Key == TelemetrySettingRows.RevisionKey && row.ValueJson == previousRevision)
                .ExecuteUpdateAsync(change => change.SetProperty(row => row.ValueJson, newRevision)
                    .SetProperty(row => row.UpdatedAt, now), cancellationToken) != 1)
                throw new ContextDepotApplicationException(ApplicationErrorCodes.SettingsConflict);

            var changed = new List<ApplicationSetting>();
            try
            {
                foreach (var (key, value) in values)
                {
                    if (key == TelemetrySettingRows.RevisionKey || rows[key].ValueJson == value) continue;
                    var row = db.Attach(rows[key]);
                    changed.Add(row.Entity);
                    row.Entity.ValueJson = value;
                    row.Entity.UpdatedAt = now;
                }
                await db.SaveChangesAsync(cancellationToken);
            }
            finally
            {
                foreach (var row in changed) db.Entry(row).State = EntityState.Detached;
            }
        }
        await transaction.CommitAsync(cancellationToken);
        return new(next, activity.CollectionEnabled, activity.IncludeKnowledgeDetails, activity.DisclosureRevision);
    }

    private static StoredTelemetrySettings Read(IEnumerable<ApplicationSetting> rows) => TelemetrySettingRows.Read(rows) ??
        throw new ContextDepotApplicationException(ApplicationErrorCodes.DatabaseUnavailable);
}
