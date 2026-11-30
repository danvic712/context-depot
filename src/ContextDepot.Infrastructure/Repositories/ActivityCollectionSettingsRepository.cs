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

    private IQueryable<ApplicationSetting> Setting => db.ApplicationSettings
        .Where(row => row.Key == ActivityCollectionSetting.Key);

    private IQueryable<ApplicationSetting> History => db.ApplicationSettings
        .Where(row => row.Key.StartsWith(ActivityCollectionSetting.TransitionKeyPrefix));

    public Task<ActivityCollectionSettings> GetAsync(CancellationToken cancellationToken) =>
        ActivityDatabaseFailure.ExecuteAsync(async () =>
        {
            var setting = await Setting.AsNoTracking()
                .Select(row => new { row.ValueJson, UpdatedAt = History.Any() ? (DateTimeOffset?)row.UpdatedAt : null })
                .SingleAsync(cancellationToken);
            return new ActivityCollectionSettings(JsonSerializer.Deserialize<bool>(setting.ValueJson), setting.UpdatedAt);
        }, cancellationToken);

    public Task<ActivityCollectionSettings> SaveAsync(bool collectionEnabled, CancellationToken cancellationToken) =>
        ActivityDatabaseFailure.ExecuteAsync(
            () => SaveWithRetryAsync(collectionEnabled, cancellationToken),
            cancellationToken);

    private async Task<ActivityCollectionSettings> SaveWithRetryAsync(bool collectionEnabled, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await SaveOnceAsync(collectionEnabled, cancellationToken);
            }
            catch (Exception error) when (IsConcurrentWrite(error))
            {
                if (attempt == MaxSaveAttempts)
                    throw new ContextDepotApplicationException(ApplicationErrorCodes.DatabaseUnavailable);

                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    private async Task<ActivityCollectionSettings> SaveOnceAsync(bool collectionEnabled, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var setting = await Setting.AsNoTracking().SingleAsync(cancellationToken);
        var transitionCount = await History.LongCountAsync(cancellationToken);
        if (JsonSerializer.Deserialize<bool>(setting.ValueJson) == collectionEnabled)
        {
            return new(collectionEnabled, transitionCount == 0 ? null : setting.UpdatedAt);
        }

        var ordinal = checked(transitionCount + 1).ToString("D19", CultureInfo.InvariantCulture);
        var now = timeProvider.GetUtcNow();
        var changedAt = new DateTimeOffset(now.UtcTicks - now.UtcTicks % TimeSpan.TicksPerMicrosecond, TimeSpan.Zero);
        var value = JsonSerializer.Serialize(collectionEnabled);
        await Setting.ExecuteUpdateAsync(update => update
            .SetProperty(row => row.ValueJson, value)
            .SetProperty(row => row.UpdatedAt, changedAt), cancellationToken);

        var boundary = new ApplicationSetting
        {
            Id = idGenerator.NewId(),
            Key = ActivityCollectionSetting.TransitionKeyPrefix + ordinal,
            ValueJson = value,
            UpdatedAt = changedAt
        };
        db.ApplicationSettings.Add(boundary);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            // Do not carry this attempt's history insert into a retry.
            db.Entry(boundary).State = EntityState.Detached;
        }

        await transaction.CommitAsync(cancellationToken);
        return new(collectionEnabled, changedAt);
    }

    private static bool IsConcurrentWrite(Exception error) => error switch
    {
        PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected } => true,
        DbUpdateException or InvalidOperationException when error.InnerException is { } inner => IsConcurrentWrite(inner),
        _ => false
    };
}
