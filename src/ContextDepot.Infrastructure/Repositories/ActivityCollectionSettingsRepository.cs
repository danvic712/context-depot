using System.Data;
using System.Globalization;
using System.Text.Json;
using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Domain.Settings;
using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ContextDepot.Infrastructure.Repositories;

internal sealed class ActivityCollectionSettingsRepository(
    ContextDepotDbContext db, TimeProvider timeProvider, IIdGenerator idGenerator) : IActivityCollectionSettingsRepository
{
    private const int MaxSaveAttempts = 3;

    private IQueryable<ApplicationSetting> Settings => db.ApplicationSettings
        .Where(row => row.Key == ActivityCollectionSetting.Key || row.Key == ActivityCollectionSetting.IncludeKnowledgeDetailsKey);

    private IQueryable<ApplicationSetting> History => db.ApplicationSettings
        .Where(row => row.Key.StartsWith(ActivityCollectionSetting.TransitionKeyPrefix));

    public Task<ActivityCollectionSettings> GetAsync(CancellationToken cancellationToken) =>
        ActivityDatabaseFailure.ExecuteAsync(async () =>
        {
            // Read both knobs and the coverage baseline in one statement.
            var rows = await Settings.AsNoTracking().Select(row => new
            {
                row.Key, row.ValueJson, UpdatedAt = History.Any() ? (DateTimeOffset?)row.UpdatedAt : null
            }).ToArrayAsync(cancellationToken);
            var collection = rows.Single(row => row.Key == ActivityCollectionSetting.Key);
            var details = rows.Single(row => row.Key == ActivityCollectionSetting.IncludeKnowledgeDetailsKey);
            return new ActivityCollectionSettings(Parse(collection.ValueJson), Parse(details.ValueJson), collection.UpdatedAt);
        }, cancellationToken);

    public Task<(ActivityCollectionSettings Settings, long DisclosureRevision)> SaveAsync(SaveActivityCollectionRequest request, CancellationToken cancellationToken) =>
        ActivityDatabaseFailure.ExecuteAsync(() => SaveWithRetryAsync(request, cancellationToken), cancellationToken);

    private async Task<(ActivityCollectionSettings Settings, long DisclosureRevision)> SaveWithRetryAsync(SaveActivityCollectionRequest request, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await SaveOnceAsync(request, cancellationToken);
            }
            catch (Exception error) when (IsConcurrentWrite(error))
            {
                if (attempt == MaxSaveAttempts)
                    throw new ContextDepotApplicationException(ApplicationErrorCodes.DatabaseUnavailable);

                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    private async Task<(ActivityCollectionSettings Settings, long DisclosureRevision)> SaveOnceAsync(SaveActivityCollectionRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var rows = await Settings.AsNoTracking().ToArrayAsync(cancellationToken);
        var collection = rows.Single(row => row.Key == ActivityCollectionSetting.Key);
        var details = rows.Single(row => row.Key == ActivityCollectionSetting.IncludeKnowledgeDetailsKey);
        var currentCollection = Parse(collection.ValueJson);
        var currentDetails = Parse(details.ValueJson);
        var collectionEnabled = request.CollectionEnabled ?? currentCollection;
        var includeDetails = request.IncludeKnowledgeDetails ?? currentDetails;
        var transitionCount = await History.LongCountAsync(cancellationToken);
        DateTimeOffset? updatedAt = transitionCount == 0 ? null : collection.UpdatedAt;
        var now = timeProvider.GetUtcNow();
        var changedAt = new DateTimeOffset(now.UtcTicks - now.UtcTicks % TimeSpan.TicksPerMicrosecond, TimeSpan.Zero);
        var detailsChangedAt = details.UpdatedAt;
        if (includeDetails != currentDetails)
        {
            detailsChangedAt = changedAt > detailsChangedAt ? changedAt : detailsChangedAt.AddTicks(TimeSpan.TicksPerMicrosecond);
            await UpdateAsync(details.Key, includeDetails, detailsChangedAt, cancellationToken);
        }

        if (collectionEnabled != currentCollection)
        {
            await UpdateAsync(collection.Key, collectionEnabled, changedAt, cancellationToken);
            updatedAt = changedAt;
            var boundary = new ApplicationSetting
            {
                Id = idGenerator.NewId(),
                Key = ActivityCollectionSetting.TransitionKeyPrefix + checked(transitionCount + 1).ToString("D19", CultureInfo.InvariantCulture),
                ValueJson = JsonSerializer.Serialize(collectionEnabled),
                UpdatedAt = changedAt
            };
            db.ApplicationSettings.Add(boundary);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            finally
            {
                db.Entry(boundary).State = EntityState.Detached;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return (new(collectionEnabled, includeDetails, updatedAt), detailsChangedAt.UtcTicks);
    }

    private Task<int> UpdateAsync(string key, bool value, DateTimeOffset updatedAt, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(value);
        return Settings.Where(row => row.Key == key).ExecuteUpdateAsync(update => update
            .SetProperty(row => row.ValueJson, json).SetProperty(row => row.UpdatedAt, updatedAt), cancellationToken);
    }

    private static bool Parse(string json) => JsonSerializer.Deserialize<bool>(json);

    private static bool IsConcurrentWrite(Exception error) => error switch
    {
        PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected } => true,
        DbUpdateException or InvalidOperationException when error.InnerException is { } inner => IsConcurrentWrite(inner),
        _ => false
    };
}
