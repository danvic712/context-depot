using ContextDepot.Application.Settings.Dtos;
using ContextDepot.Application;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.IndexRepair;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.Settings;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Domain.Access;
using ContextDepot.Domain.Workspaces;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Infrastructure.Access;
using ContextDepot.Infrastructure.Migrations;
using ContextDepot.Infrastructure.Repositories;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ContextDepot.Infrastructure.Tests;

public sealed class AgentSessionSettingsTests
{
    [Fact]
    public void D01_D02_Terminal_pairs_respect_the_window_both_expiries_and_current_grants()
    {
        var now = DateTimeOffset.UnixEpoch;
        var key = new AccessKey(Guid.NewGuid(), "fixture", "test", "placeholder", now);
        var grants = new List<WorkspaceAccessGrant> { new(key.Id, Guid.NewGuid(), now), new(key.Id, Guid.NewGuid(), now) };
        var events = new List<SessionCaptureEvent>();
        var signatures = new List<CaptureSlotSignature>();
        SessionCaptureEvent Add(string slots, string code, int space = 0)
        {
            var turn = Guid.NewGuid().ToString();
            SessionCaptureEvent Message(string phase) => new()
            {
                Id = Guid.NewGuid(), TurnId = turn, Phase = phase, Status = "completed", ResultCode = code,
                AccessKeyId = key.Id, WorkspaceId = grants[space].WorkspaceId, CaptureExpiresAt = now.AddMinutes(1),
                ProcessedAt = now.AddHours(-24), ExtractorVersion = ValidatedExtractionPlan.CurrentVersion
            };
            var user = Message("user");
            events.Add(user);
            events.Add(Message("assistant"));
            signatures.Add(new(user.Id, slots));
            return user;
        }
        CaptureOutcomeSnapshot Read() => CaptureOutcomeGroup.Summarize(now,
            CaptureOutcomeGroup.GroupVisible(events.AsQueryable(), new[] { key }.AsQueryable(),
                grants.AsQueryable(), signatures.AsQueryable(), new(), now));

        Add("created,reused,conflict", "saved", 1).ExtractorVersion = ValidatedExtractionPlan.EvidenceVersion;
        Add("invalid_evidence", "skipped_no_new_memory");
        Add("", "skipped_no_new_memory").ExtractionReason = "no_durable_knowledge";
        Add("created", "saved").ExtractorVersion = ValidatedExtractionPlan.LegacyVersion;
        Add("", "retry_exhausted").Status = "failed";
        Add("created", "saved").ProcessedAt = now;
        Add("created", "saved").ProcessedAt = now.AddHours(-24).AddTicks(-1);
        Add("created", "saved").Status = "processing";
        Add("created", "saved").SessionId = Guid.NewGuid();
        Add("created", "saved");
        events[^1].CaptureExpiresAt = now;
        Add("created", "saved");
        events.RemoveAt(events.Count - 1);
        var all = Read();
        Assert.Equal(new CaptureTurnCounts(5, 1, 1, 1, 1, 1), all.Turns);
        Assert.Equal(4, all.Candidates!.Total);
        grants.RemoveAt(1);
        var restricted = Read();
        Assert.Equal(4, restricted.Turns!.Total);
        Assert.Equal(1, restricted.Candidates!.Total);
        grants.Clear();
        Assert.Equal(0, Read().Turns!.Total);
    }

    [Fact]
    public void Disabled_snapshot_omits_the_entire_breakdown()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new CaptureOutcomeSnapshot(DateTimeOffset.UnixEpoch, false),
            System.Text.Json.JsonSerializerOptions.Web);
        using var parsed = System.Text.Json.JsonDocument.Parse(json);
        Assert.Equal(["asOf", "enabled"], parsed.RootElement.EnumerateObject().Select(x => x.Name));
    }

    [Fact]
    public void Outcome_query_scopes_terminal_pairs_and_groups_without_materializing_content()
    {
        using var db = CreateDb();
        var sql = CaptureOutcomeGroup.Query(db, new(), DateTimeOffset.UtcNow).ToQueryString();
        foreach (var token in new[] { "GROUP BY", "session_id IS NULL", "workspace_access_grants", "revoked_at",
            "processed_at >=", "processed_at <", "capture_expires_at", "jsonb_typeof", "count(DISTINCT", "failed", "completed" })
            Assert.Contains(token, sql);
        foreach (var token in new[] { "encrypted_content", "encrypted_extraction_plan", "review_basis", "contextId" })
            Assert.DoesNotContain(token, sql);
    }

    [Fact]
    public void Outcome_counts_preserve_whole_turn_integrity_and_original_slot_counts()
    {
        var now = DateTimeOffset.UnixEpoch;
        var result = CaptureOutcomeGroup.Summarize(now, [
            new("failed", "created", 1), new("saved", "created,reused,conflict", 1),
            new("none", "invalid_evidence", 1), new("empty", "", 1), new("other", "", 1)]);
        Assert.Equal(now.AddDays(-1), result.WindowStart);
        Assert.Equal(new CaptureTurnCounts(5, 1, 1, 1, 1, 1), result.Turns);
        Assert.Equal(new CaptureCandidateCounts(4, 1, 1, 1, 1, new(1,0,0,0), new(1,0,0,0,0)), result.Candidates);
        var other = CaptureOutcomeGroup.Summarize(now, [
            new("saved", "created,?", 2), new("none", "created", 1), new("saved", "reused", 1),
            new("empty", "created", 1), new("none", "reused,reused", 3)]);
        Assert.Equal(new CaptureTurnCounts(8, 0, 0, 3, 0, 5), other.Turns);
        Assert.Equal(6, other.Candidates!.Reused);
        Assert.Equal(6, other.Candidates.Total);
    }

    [Fact]
    public void Processing_and_timeout_queries_translate_without_reading_messages()
    {
        using var db = CreateDb();
        var sql = AgentSessionSettingsRepository.ProcessingStates(db, new(), DateTimeOffset.UtcNow)
            .GroupBy(x => x).Select(g => new { State = g.Key, Count = g.Count() }).ToQueryString();
        Assert.Contains("GROUP BY", sql);
        Assert.Contains("session_id IS NULL", sql);
        Assert.Contains("workspace_access_grants", sql);
        Assert.DoesNotContain("encrypted_content", sql);
        var query = db.ContextItems.OrderForQuery("orders 生产环境请求超时")
            .Take(10).Select(x => x.Id).ToQueryString();
        Assert.Contains("ORDER BY", query);
        Assert.Contains("LIMIT", query);
    }

    private const string ActivityCollectionKey = "ActivityRecords:CollectionEnabled";

    private static ApplicationSetting[] Records(string? enabled = "false")
    {
        var initial = new AddDatabaseManagedConfiguration().UpOperations.OfType<InsertDataOperation>()
            .Single(operation => operation.Table == "application_settings");
        var records = Enumerable.Range(0, initial.Values.GetLength(0)).Select(row => new ApplicationSetting
        {
            Id = (Guid)initial.Values[row, 0]!, Key = ((string)initial.Values[row, 1]!)["ContextDepot:".Length..],
            UpdatedAt = (DateTimeOffset)initial.Values[row, 2]!, ValueJson = (string)initial.Values[row, 3]!
        }).ToList();
        if (enabled is not null) records.Add(new() { Key = "AgentSessions:Enabled", ValueJson = enabled });
        var activity = new AddOtlpActivityRecords().UpOperations.OfType<InsertDataOperation>()
            .Single(operation => operation.Table == "application_settings");
        for (var row = 0; row < activity.Values.GetLength(0); row++)
            records.Add(new() { Key = (string)activity.Values[row, 1]!, ValueJson = (string)activity.Values[row, 3]! });
        return records.ToArray();
    }

    [Fact]
    public void Snapshot_maps_short_database_keys_to_existing_configuration_paths()
    {
        var records = Records();
        records.Single(record => record.Key == "Appearance:Theme").ValueJson = "\"dark\"";
        records.Single(record => record.Key == "Retrieval:Search:DefaultLimit").ValueJson = "17";
        var snapshot = new DatabaseApplicationSettingsSnapshotBuilder().Build(records);

        Assert.Equal(16, snapshot.Count);
        Assert.Equal("false", snapshot[ActivityCollectionKey]);
        Assert.Equal("dark", snapshot["ContextDepot:Appearance:Theme"]);
        Assert.Equal("17", snapshot["ContextDepot:Retrieval:Search:DefaultLimit"]);
        Assert.False(snapshot.ContainsKey("ContextDepot:IndexRepair:PollIntervalSeconds"));
        Assert.False(snapshot.ContainsKey("IndexRepair:PollIntervalSeconds"));
        Assert.Equal("30", snapshot["ContextDepot:VectorCoverage:CacheDurationSeconds"]);
        Assert.False(snapshot.ContainsKey("Appearance:Theme"));
        Assert.Equal("false", snapshot["AgentSessions:Enabled"]);
    }

    [Fact]
    public void Snapshot_rejects_unmigrated_prefixed_database_keys()
    {
        var records = Records();
        records[0].Key = "ContextDepot:" + records[0].Key;
        Assert.Equal("ApplicationSettingKeyUnsupported", Assert.Throws<InvalidOperationException>(() =>
            new DatabaseApplicationSettingsSnapshotBuilder().Build(records)).Message);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public void Snapshot_accepts_json_boolean(string value) =>
        Assert.Equal(value, new DatabaseApplicationSettingsSnapshotBuilder().Build(Records(value))["AgentSessions:Enabled"]);

    [Theory]
    [InlineData("\"true\"")]
    [InlineData("\"false\"")]
    [InlineData("1")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    public void Snapshot_rejects_non_boolean_enabled(string value) =>
        Assert.Equal("ApplicationSettingValueInvalid", Assert.Throws<InvalidOperationException>(() =>
            new DatabaseApplicationSettingsSnapshotBuilder().Build(Records(value))).Message);

    [Fact]
    public void Snapshot_requires_enabled_key() =>
        Assert.Equal("ApplicationSettingsMissing", Assert.Throws<InvalidOperationException>(() =>
            new DatabaseApplicationSettingsSnapshotBuilder().Build(Records(null))).Message);

    [Fact]
    public void Snapshot_requires_the_migration_seed_for_activity_collection()
    {
        var records = Records().Where(record => record.Key != ActivityCollectionKey);
        var error = Assert.Throws<InvalidOperationException>(() => new DatabaseApplicationSettingsSnapshotBuilder().Build(records));
        Assert.Equal("ApplicationSettingsMissing", error.Message);
        Assert.Contains(ActivityCollectionKey, Assert.IsType<string[]>(error.Data["keys"]));
    }

    [Fact]
    public void Snapshot_accepts_missing_legacy_index_interval()
    {
        var records = Records().Where(record => record.Key != "IndexRepair:PollIntervalSeconds");

        var snapshot = new DatabaseApplicationSettingsSnapshotBuilder().Build(records);

        Assert.Equal(16, snapshot.Count);
        Assert.False(snapshot.ContainsKey("ContextDepot:IndexRepair:PollIntervalSeconds"));
    }

    [Theory]
    [InlineData("IndexRepair:PollIntervalSeconds", "30")]
    [InlineData("indexrepair:pollintervalseconds", "not-json")]
    [InlineData("INDEXREPAIR:POLLINTERVALSECONDS", "null")]
    [InlineData("IndexRepair:PollIntervalSeconds", "{}")]
    [InlineData("IndexRepair:PollIntervalSeconds", "[]")]
    [InlineData("IndexRepair:PollIntervalSeconds", "-1")]
    public void Snapshot_ignores_legacy_index_interval_without_parsing_or_publishing(string key, string value)
    {
        // Keep the seeded legacy record too: obsolete records do not participate in duplicate checks.
        var records = Records().Append(new ApplicationSetting { Key = key, ValueJson = value });

        var snapshot = new DatabaseApplicationSettingsSnapshotBuilder().Build(records);

        Assert.Equal(16, snapshot.Count);
        Assert.DoesNotContain(snapshot.Keys, item => item.Contains("PollIntervalSeconds", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("IndexRepair:Unknown")]
    [InlineData("ContextDepot:IndexRepair:PollIntervalSeconds")]
    [InlineData("IndexRepair:PollIntervalSeconds:Child")]
    [InlineData("IndexRepair:PollIntervalSecondsExtra")]
    [InlineData("IndexRepair:PollIntervalSeconds ")]
    public void Snapshot_rejects_unknown_keys_before_parsing_values(string key)
    {
        var records = Records().Append(new ApplicationSetting { Key = key, ValueJson = "not-json" });

        Assert.Equal("ApplicationSettingKeyUnsupported", Assert.Throws<InvalidOperationException>(() =>
            new DatabaseApplicationSettingsSnapshotBuilder().Build(records)).Message);
    }

    [Fact]
    public void Snapshot_rejects_duplicate_supported_keys_case_insensitively()
    {
        var records = Records().Append(new ApplicationSetting { Key = "indexrepair:batchsize", ValueJson = "32" });

        Assert.Equal("ApplicationSettingKeyDuplicated", Assert.Throws<InvalidOperationException>(() =>
            new DatabaseApplicationSettingsSnapshotBuilder().Build(records)).Message);
    }

    [Theory]
    [InlineData("IndexRepair:BatchSize")]
    [InlineData("IndexRepair:MaxBatchesPerCycle")]
    public void Snapshot_requires_remaining_index_keys(string key)
    {
        var records = Records().Where(record => record.Key != key);

        Assert.Equal("ApplicationSettingsMissing", Assert.Throws<InvalidOperationException>(() =>
            new DatabaseApplicationSettingsSnapshotBuilder().Build(records)).Message);
    }

    [Fact]
    public void Snapshot_rejects_invalid_json_for_supported_keys()
    {
        var records = Records();
        records.Single(record => record.Key == "IndexRepair:BatchSize").ValueJson = "not-json";

        Assert.Equal("ApplicationSettingJsonInvalid", Assert.Throws<InvalidOperationException>(() =>
            new DatabaseApplicationSettingsSnapshotBuilder().Build(records)).Message);
    }

    [Theory]
    [InlineData("IndexRepair:BatchSize", "0")]
    [InlineData("IndexRepair:BatchSize", "257")]
    [InlineData("IndexRepair:MaxBatchesPerCycle", "0")]
    [InlineData("IndexRepair:MaxBatchesPerCycle", "101")]
    public void Snapshot_rejects_invalid_index_batch_settings(string key, string value)
    {
        var records = Records();
        records.Single(record => record.Key == key).ValueJson = value;

        Assert.Equal("IndexRepairSettingsInvalid", Assert.Throws<InvalidOperationException>(() =>
            new DatabaseApplicationSettingsSnapshotBuilder().Build(records)).Message);
    }

    [Theory]
    [InlineData(false, "30")]
    [InlineData(true, "30")]
    [InlineData(false, "not-an-integer")]
    [InlineData(true, "not-an-integer")]
    public void External_legacy_index_interval_is_ignored(bool useEnvironment, string value)
    {
        const string prefix = "CONTEXTDEPOT_LEGACY_INDEX_SETTINGS_TEST_";
        const string variable = prefix + "ContextDepot__IndexRepair__PollIntervalSeconds";
        try
        {
            var builder = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ContextDepot:IndexRepair:BatchSize"] = "7",
                ["ContextDepot:IndexRepair:MaxBatchesPerCycle"] = "2"
            });
            if (useEnvironment)
            {
                Environment.SetEnvironmentVariable(variable, value);
                builder.AddEnvironmentVariables(prefix);
            }
            else
            {
                var json = System.Text.Json.JsonSerializer.Serialize(new
                {
                    ContextDepot = new { IndexRepair = new { PollIntervalSeconds = value } }
                });
                builder.AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
            }

            var configuration = builder.Build();
            using var configurationLifetime = (IDisposable)configuration;
            var services = new ServiceCollection();
            services.AddContextDepotApplication(configuration);
            using var container = services.BuildServiceProvider();

            var options = container.GetRequiredService<IOptions<IndexRepairOptions>>().Value;
            Assert.Equal(7, options.BatchSize);
            Assert.Equal(2, options.MaxBatchesPerCycle);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, null);
        }
    }

    [Theory]
    [InlineData("BatchSizeTypo")]
    [InlineData("PollIntervalSecondsExtra")]
    public void External_index_configuration_still_rejects_unknown_keys(string key)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ContextDepot:IndexRepair:PollIntervalSeconds"] = "ignored",
            ["ContextDepot:IndexRepair:" + key] = "7"
        }).Build();
        using var configurationLifetime = (IDisposable)configuration;
        var services = new ServiceCollection();
        services.AddContextDepotApplication(configuration);
        using var container = services.BuildServiceProvider();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            container.GetRequiredService<IOptions<IndexRepairOptions>>().Value);
        Assert.Contains(key, exception.Message);
    }

    [Theory]
    [InlineData("BatchSize", "0")]
    [InlineData("BatchSize", "257")]
    [InlineData("MaxBatchesPerCycle", "0")]
    [InlineData("MaxBatchesPerCycle", "101")]
    public void External_index_configuration_still_validates_batches_with_legacy_interval(string key, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ContextDepot:IndexRepair:PollIntervalSeconds"] = "ignored",
            ["ContextDepot:IndexRepair:" + key] = value
        }).Build();
        using var configurationLifetime = (IDisposable)configuration;
        var services = new ServiceCollection();
        services.AddContextDepotApplication(configuration);
        using var container = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            container.GetRequiredService<IOptions<IndexRepairOptions>>().Value);
        Assert.Contains(ApplicationErrorCodes.IndexRepairConfigurationInvalid, exception.Failures);
    }

    [Fact]
    public void Index_options_reload_after_filtering_legacy_interval()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ContextDepot:IndexRepair:PollIntervalSeconds"] = "ignored",
            ["ContextDepot:IndexRepair:BatchSize"] = "7",
            ["ContextDepot:IndexRepair:MaxBatchesPerCycle"] = "2"
        }).Build();
        using var configurationLifetime = (IDisposable)configuration;
        var services = new ServiceCollection();
        services.AddContextDepotApplication(configuration);
        using var container = services.BuildServiceProvider();
        var monitor = container.GetRequiredService<IOptionsMonitor<IndexRepairOptions>>();
        Assert.Equal(7, monitor.CurrentValue.BatchSize);
        Assert.Equal(2, monitor.CurrentValue.MaxBatchesPerCycle);

        configuration["ContextDepot:IndexRepair:BatchSize"] = "13";
        configuration["ContextDepot:IndexRepair:MaxBatchesPerCycle"] = "3";
        configuration["ContextDepot:IndexRepair:PollIntervalSeconds"] = "still-ignored";
        configuration.Reload();

        Assert.Equal(13, monitor.CurrentValue.BatchSize);
        Assert.Equal(3, monitor.CurrentValue.MaxBatchesPerCycle);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("301")]
    [InlineData("not-an-integer")]
    public void External_legacy_capture_interval_is_ignored(string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AgentSessions:PollIntervalSeconds"] = value,
            ["AgentSessions:MaxAttempts"] = "4"
        }).Build();
        using var configurationLifetime = (IDisposable)configuration;
        var services = new ServiceCollection();
        services.AddContextDepotApplication(configuration);
        using var container = services.BuildServiceProvider();

        var options = container.GetRequiredService<IOptions<SessionCaptureOptions>>().Value;

        Assert.Equal(4, options.MaxAttempts);
        Assert.False(options.Enabled);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(256, 100)]
    public void Index_batch_validation_accepts_boundaries(int batchSize, int maxBatches)
    {
        var result = new IndexRepairOptionsValidator().Validate(null, new IndexRepairOptions
        {
            BatchSize = batchSize,
            MaxBatchesPerCycle = maxBatches
        });

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("MaxAttempts", "0")]
    [InlineData("MaxAttempts", "6")]
    [InlineData("RetentionHours", "0")]
    [InlineData("RetentionHours", "169")]
    [InlineData("MaxCallsPerHour", "0")]
    [InlineData("MaxCallsPerHour", "301")]
    [InlineData("MaxPendingEventsPerKey", "1")]
    [InlineData("MaxPendingEventsPerKey", "10001")]
    [InlineData("ExtractionTimeoutSeconds", "0")]
    [InlineData("ExtractionTimeoutSeconds", "121")]
    public void Capture_validation_rejects_remaining_out_of_range_settings(string key, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AgentSessions:" + key] = value
        }).Build();
        using var configurationLifetime = (IDisposable)configuration;
        var services = new ServiceCollection();
        services.AddContextDepotApplication(configuration);
        using var container = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            container.GetRequiredService<IOptions<SessionCaptureOptions>>().Value);
        Assert.Contains(ApplicationErrorCodes.InvalidSessionCapture, exception.Failures);
    }

    [Fact]
    public void Migration_is_discoverable_and_inserts_json_false_independent_of_environment()
    {
        using var db = CreateDb();
        Assert.Contains("20261021000000_AddAgentSessionSettings", db.Database.GetMigrations());
        var insert = Assert.Single(new AddAgentSessionSettings().UpOperations.OfType<InsertDataOperation>());
        Assert.Equal("AgentSessions:Enabled", insert.Values[0, 1]);
        Assert.Equal("false", insert.Values[0, 3]);
        Assert.Equal("jsonb", insert.ColumnTypes![3]);
        Assert.Single(new AddAgentSessionSettings().DownOperations.OfType<DeleteDataOperation>());
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.GetService<IMigrator>().GenerateScript("20261020231901_AddAgentSessions", "20261021000000_AddAgentSessionSettings");
        Assert.Contains("AgentSessions:Enabled", sql);
        Assert.Contains("false", sql);
        Assert.DoesNotContain("CREATE TABLE", sql);
    }

    [Fact]
    public void Obsolete_index_interval_migration_is_discoverable_and_only_changes_setting_data()
    {
        const string previous = "20261101153238_AddAutomaticCaptureRoutingAndEvidence";
        const string current = "20261102000000_RemoveIndexRepairPollInterval";
        using var db = CreateDb();
        Assert.Contains(current, db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());
        var migration = new RemoveIndexRepairPollInterval();
        var deletion = Assert.IsType<SqlOperation>(Assert.Single(migration.UpOperations));
        Assert.Equal("DELETE FROM public.application_settings\nWHERE normalized_key = 'indexrepair:pollintervalseconds';",
            deletion.Sql.Replace("\r\n", "\n"));
        var restoration = Assert.IsType<SqlOperation>(Assert.Single(migration.DownOperations));
        Assert.Contains("'IndexRepair:PollIntervalSeconds'", restoration.Sql);
        Assert.Contains("'30'::jsonb", restoration.Sql);
        Assert.Contains("ON CONFLICT DO NOTHING", restoration.Sql);

        var migrator = db.GetService<IMigrator>();
        var upgrade = migrator.GenerateScript(previous, current);
        var downgrade = migrator.GenerateScript(current, previous);
        Assert.Contains(deletion.Sql, upgrade);
        Assert.Contains(restoration.Sql, downgrade);
        Assert.DoesNotContain("CREATE TABLE", upgrade);
        Assert.DoesNotContain("DROP TABLE", downgrade);
    }

    [Fact]
    public void Database_provider_overrides_legacy_enabled_and_reloads_monitor_without_overriding_queue_tuning()
    {
        const string prefix = "CONTEXTDEPOT_SESSION_SETTINGS_TEST_";
        Environment.SetEnvironmentVariable(prefix + "AgentSessions__Enabled", "true");
        Environment.SetEnvironmentVariable(prefix + "AgentSessions__MaxAttempts", "4");
        try
        {
            var source = new DatabaseApplicationSettingsConfigurationSource();
            var configuration = new ConfigurationBuilder().AddEnvironmentVariables(prefix).Add(source).Build();
            using var configurationLifetime = (IDisposable)configuration;
            var provider = source.Provider!;
            provider.Publish(new DatabaseApplicationSettingsSnapshotBuilder().Build(Records()));
            var services = new ServiceCollection();
            services.AddOptions<SessionCaptureOptions>().Bind(configuration.GetSection("AgentSessions"));
            using var container = services.BuildServiceProvider();
            var monitor = container.GetRequiredService<IOptionsMonitor<SessionCaptureOptions>>();
            Assert.False(monitor.CurrentValue.Enabled);
            Assert.Equal(4, monitor.CurrentValue.MaxAttempts);
            provider.Publish(new DatabaseApplicationSettingsSnapshotBuilder().Build(Records("true")));
            Assert.True(monitor.CurrentValue.Enabled);
            provider.Publish(new DatabaseApplicationSettingsSnapshotBuilder().Build(Records()));
            Assert.False(monitor.CurrentValue.Enabled);
            Assert.Equal(4, monitor.CurrentValue.MaxAttempts);
        }
        finally
        {
            Environment.SetEnvironmentVariable(prefix + "AgentSessions__Enabled", null);
            Environment.SetEnvironmentVariable(prefix + "AgentSessions__MaxAttempts", null);
        }
    }

    private static ContextDepotDbContext CreateDb() => new(
        new DbContextOptionsBuilder<ContextDepotDbContext>().UseNpgsql("Host=localhost;Database=unused").Options,
        new WorkspaceAccessContext());

    [Fact]
    public void Every_public_rejection_and_skip_reason_has_one_counter()
    {
        var reasons = new[] { "invalid_evidence", "semantic_mismatch", "insufficient_support", "safety_rejected",
            "conflict", "supersedes", "refinement", "uncertain_relation", "recall_incomplete" };
        var snapshot = CaptureOutcomeGroup.Summarize(DateTimeOffset.UnixEpoch,
            reasons.Select(reason => new CaptureOutcomeGroup("none", reason, 1)));
        var counts = snapshot.Candidates!;
        Assert.Equal(4, counts.Rejected);
        Assert.Equal(5, counts.Skipped);
        var json = System.Text.Json.JsonSerializer.SerializeToElement(counts, System.Text.Json.JsonSerializerOptions.Web);
        var counters = json.GetProperty("rejectionReasons").EnumerateObject()
            .Concat(json.GetProperty("skipReasons").EnumerateObject()).ToArray();
        Assert.Equal(reasons, counters.Select(x => x.Name));
        Assert.All(counters, x => Assert.Equal(1, x.Value.GetInt64()));
    }

    [Fact]
    public void Same_turn_reuse_requires_an_earlier_created_or_reused_slot()
    {
        var result = CaptureOutcomeGroup.Summarize(DateTimeOffset.UnixEpoch, [
            new("none", "same_turn", 1), new("none", "conflict,same_turn", 1),
            new("saved", "same_turn,created", 1), new("none", "reused,same_turn", 1),
            new("saved", "created,same_turn,same_turn", 1)]);
        Assert.Equal(new CaptureTurnCounts(5, 0, 1, 1, 0, 3), result.Turns);
        Assert.Equal(5, result.Candidates!.Total);
        Assert.Equal(4, result.Candidates.Reused);
    }
}
