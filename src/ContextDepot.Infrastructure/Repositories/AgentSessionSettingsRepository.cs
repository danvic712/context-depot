using ContextDepot.Application.Shared.Exceptions;
using System.Text.Json;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Infrastructure.AgentSessions;
using Microsoft.Extensions.Options;
using ContextDepot.Application.Settings.Contracts;
using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Repositories;

/// <summary>Reads independent settings and writes only the requested switch.</summary>
public sealed class AgentSessionSettingsRepository(
    ContextDepotDbContext db, TimeProvider timeProvider, ReviewFingerprintKey keys, IOptionsMonitor<SessionCaptureOptions> options) : IAgentSessionSettingsRepository
{
    /// <inheritdoc />
    public async Task<CaptureOutcomeSnapshot> GetOutcomesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var snapshot = await db.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.RepeatableRead, cancellationToken);
            var now = await SessionCaptureLocks.NowAsync(db, cancellationToken);
            var settings = options.CurrentValue;
            if (!settings.Enabled) return new(now, false);
            var counts = await CaptureOutcomeGroup.Query(db, settings, now).ToListAsync(cancellationToken);
            await snapshot.CommitAsync(cancellationToken);
            return CaptureOutcomeGroup.Summarize(now, counts);
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or TimeoutException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DatabaseUnavailable);
        }
    }

    /// <inheritdoc />
    public async Task<CaptureProcessingSnapshot> GetProcessingAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var snapshot = await db.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.RepeatableRead, cancellationToken);
            var now = await SessionCaptureLocks.NowAsync(db, cancellationToken);
            var settings = options.CurrentValue;
            if (!settings.Enabled) return new(now, false);
            var counts = await ProcessingStates(db, settings, now)
                .GroupBy(state => state).Select(g => new { State = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.State, x => x.Count, cancellationToken);
            await snapshot.CommitAsync(cancellationToken);
            return new(now, true, counts.GetValueOrDefault("queued"), counts.GetValueOrDefault("processing"),
                counts.GetValueOrDefault("deferred"));
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or TimeoutException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new ContextDepotApplicationException(ApplicationErrorCodes.DatabaseUnavailable);
        }
    }

    internal static IQueryable<string> ProcessingStates(ContextDepotDbContext db, SessionCaptureOptions settings, DateTimeOffset now)
    {
        return from pair in CapturePair.Eligible(db.SessionCaptureEvents, settings, now)
                    let u = pair.User
                    let b = pair.Assistant
                    where db.AccessKeys.Any(k => k.Id == u.AccessKeyId && k.RevokedAt == null) &&
                        db.WorkspaceAccessGrants.Any(g => g.AccessKeyId == u.AccessKeyId && g.WorkspaceId == u.WorkspaceId)
                    select pair.Running ? "processing" :
                        (u.Status == "pending" && u.NextAttemptAt > now || b.Status == "pending" && b.NextAttemptAt > now)
                            ? "deferred" : "queued";
    }

    internal const string HoursKey = "AgentSessions:WorkspaceRecoveryHours";
    internal const string InlineKey = "AgentSessions:EnableInlineProjectRouting";
    internal const string ActivityEvidenceKey = "AgentSessions:AllowActivityEvidence";
    internal const string EnabledKey = "AgentSessions:Enabled";

    internal static readonly string[] CaptureKeys =
    [
        EnabledKey, InlineKey, "AgentSessions:EnableWorkspaceRecovery",
        "AgentSessions:EnableShortSummaries",
        "AgentSessions:EnableDecisionReview",
        "AgentSessions:EnableQuoteRecovery",
        "AgentSessions:EnableEvidenceIds",
        "AgentSessions:EnableIndependentAttributes",
        ActivityEvidenceKey,
        "AgentSessions:EnableVectorGapRecovery",
    ];

    /// <inheritdoc />
    public async Task<AgentSessionSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var values = await SessionSettingsStorage.ExecuteAsync(() => db.ApplicationSettings.AsNoTracking()
            .Where(row => CaptureKeys.Contains(row.Key) || row.Key == HoursKey || row.Key == ReviewEvidenceSettings.EnabledKey ||
                row.Key == ReviewEvidenceSettings.SecretKey)
            .ToDictionaryAsync(row => row.Key, row => row.ValueJson, cancellationToken), cancellationToken);
        return Read(values, keys);
    }

    internal static AgentSessionSettingsDto Read(Dictionary<string, string> values, ReviewFingerprintKey keys)
    {
        var flag = values.GetValueOrDefault(ReviewEvidenceSettings.EnabledKey);
        var available = (flag is "true" or "false") && keys.ReadKey(values.GetValueOrDefault(ReviewEvidenceSettings.SecretKey)) is not null;
        bool ReadSwitch(string field) => values.GetValueOrDefault("AgentSessions:" + field) switch
        {
            "true" => true,
            "false" => false,
            _ => throw new ContextDepotApplicationException(ApplicationErrorCodes.DatabaseUnavailable)
        };
        return new(ReadSwitch(nameof(AgentSessionSettingsDto.Enabled)), flag == "true", available,
            WorkspaceRecoveryHours: int.TryParse(values.GetValueOrDefault(HoursKey), out var hours) && hours is >= 1 and <= 24 ? hours : 24,
            EnableWorkspaceRecovery: ReadSwitch(nameof(AgentSessionSettingsDto.EnableWorkspaceRecovery)),
            EnableInlineProjectRouting: ReadSwitch(nameof(AgentSessionSettingsDto.EnableInlineProjectRouting)),
            EnableShortSummaries: ReadSwitch(nameof(AgentSessionSettingsDto.EnableShortSummaries)),
            EnableDecisionReview: ReadSwitch(nameof(AgentSessionSettingsDto.EnableDecisionReview)),
            EnableQuoteRecovery: ReadSwitch(nameof(AgentSessionSettingsDto.EnableQuoteRecovery)),
            EnableEvidenceIds: ReadSwitch(nameof(AgentSessionSettingsDto.EnableEvidenceIds)),
            EnableIndependentAttributes: ReadSwitch(nameof(AgentSessionSettingsDto.EnableIndependentAttributes)),
            AllowActivityEvidence: ReadSwitch(nameof(AgentSessionSettingsDto.AllowActivityEvidence)),
            EnableVectorGapRecovery: ReadSwitch(nameof(AgentSessionSettingsDto.EnableVectorGapRecovery)));
    }

    /// <summary>Use the same validated key and value for storage and local publication.</summary>
    internal static (string Key, bool Value) Setting(SaveAgentSessionSettingsRequest request)
    {
        if (request.Changes().ToArray() is not [var change])
            throw new ContextDepotApplicationException(ApplicationErrorCodes.InvalidRequest);
        var key = change.Field == nameof(request.AllowCaptureEvidence)
            ? ReviewEvidenceSettings.EnabledKey : "AgentSessions:" + change.Field;
        return (key, change.Value);
    }

    /// <inheritdoc />
    public async Task SaveAsync(SaveAgentSessionSettingsRequest request, CancellationToken cancellationToken)
    {
        var (key, valueJson) = request.WorkspaceRecoveryHours is int hours
            ? (HoursKey, JsonSerializer.Serialize(hours)) : SwitchValue(request);
        static (string, string) SwitchValue(SaveAgentSessionSettingsRequest change)
        {
            var (field, enabled) = Setting(change);
            return (field, JsonSerializer.Serialize(enabled));
        }
        var now = timeProvider.GetUtcNow();
        await SessionSettingsStorage.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
            var affected = await db.ApplicationSettings.Where(setting => setting.Key == key)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(setting => setting.ValueJson, valueJson)
                    .SetProperty(setting => setting.UpdatedAt, now), cancellationToken);
            if (affected != 1) throw new ContextDepotApplicationException(ApplicationErrorCodes.DatabaseUnavailable);
            // Shortening remains effective across restarts and rapid disable/enable cycles.
            if (request.EnableWorkspaceRecovery == false || request.WorkspaceRecoveryHours.HasValue)
            {
                var limit = request.WorkspaceRecoveryHours ?? 0;
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE public.session_capture_turn_routes
                    SET confirmation_until = created_at + {limit} * interval '1 hour'
                    WHERE workspace_id IS NULL AND state NOT IN ('failed','skipped','promoted')
                      AND confirmation_until > created_at + {limit} * interval '1 hour'
                    """, cancellationToken);
                await db.Database.ExecuteSqlRawAsync("""
                    WITH ended AS (
                      UPDATE public.session_capture_turn_routes
                      SET state='skipped',result_code=coalesce(result_code,initial_routing),
                          lease_token=NULL,lease_until=NULL,encrypted_routing_vector=NULL,
                          routing_vector_hash=NULL,routing_embedding_fingerprint=NULL
                      WHERE initial_routing IS NOT NULL AND workspace_id IS NULL
                        AND state IN ('awaiting_workspace','pending','resolving') AND confirmation_until<=clock_timestamp()
                      RETURNING id
                    )
                    UPDATE public.session_capture_inbox_events SET encrypted_content=NULL, content_purged_at=clock_timestamp()
                    WHERE turn_route_id IN (SELECT id FROM ended)
                    """, cancellationToken);
            }
            await tx.CommitAsync(cancellationToken);
            return affected;
        }, cancellationToken);
    }
}
