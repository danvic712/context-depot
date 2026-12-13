using System.Data;
using System.Text.Json;
using ContextDepot.Application.Reviews;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Infrastructure.Repositories;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Shared.Safety;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Domain.Reviews;
using ContextDepot.Infrastructure.Access;
using ContextDepot.Infrastructure.AgentSessions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ContextDepot.Infrastructure.RuntimeConfiguration;
using ContextDepot.Domain.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextDepot.Infrastructure.Tests.AgentSessions;

public sealed class ReviewSchemaTests
{
    private static ContextDepotDbContext Model() => new(new DbContextOptionsBuilder<ContextDepotDbContext>()
        .UseNpgsql("Host=localhost;Database=model_only;Username=model_only").Options, new WorkspaceAccessContext());

    [Fact]
    public void Migration_enforces_deduplication_and_scopes_targets_without_database_access()
    {
        using var db = Model();
        var migrator = db.GetService<IMigrator>();
        const string previous = "20261211235330_CaptureQuality";
        const string current = "20261212054331_KnowledgeReview";
        var sql = migrator.GenerateScript(previous, current);
        Assert.Contains("(workspace_id, fingerprint)", sql);
        Assert.Contains("(issue_id, request_id)", sql);
        Assert.Contains("FOREIGN KEY (context_id, workspace_id)", sql);
        Assert.Contains("DROP TABLE public.knowledge_review_issues", migrator.GenerateScript(current, previous));
        Assert.Contains("HasUnrestrictedWorkspaceAccess", db.Set<ReviewIssue>().ToQueryString());
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void Review_schema_ships_in_one_migration()
    {
        using var db = Model();
        var migrations = db.Database.GetMigrations().Where(x => x.Contains("KnowledgeReview")).ToArray();
        Assert.Equal("20261212054331_KnowledgeReview", Assert.Single(migrations));
        var sql = db.GetService<IMigrator>().GenerateScript("20261211235330_CaptureQuality", migrations[0]);
        Assert.Contains("source_access_key_id uuid", sql);
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void Expired_legacy_turns_do_not_occupy_discovery_slots()
    {
        var now = DateTimeOffset.UtcNow;
        var eligible = SessionCapturePolicy.WithinRetention(new SessionCaptureOptions { RetentionHours = 1 }, now).Compile();
        var backlog = Enumerable.Range(0, 50).Select(_ => new SessionCaptureEvent { CreatedAt = now.AddHours(-2) });
        var fresh = new SessionCaptureEvent { CreatedAt = now.AddMinutes(-1) };
        Assert.Same(fresh, Assert.Single(backlog.Append(fresh).Where(eligible).Take(50)));
    }

    [Theory]
    [InlineData("open")]
    [InlineData("snoozed")]
    [InlineData("obsolete")]
    [InlineData("closed")]
    public void Review_counts_and_pagination_translate_offline(string status)
    {
        using var db = Model();
        var provider = new EphemeralDataProtectionProvider();
        var capture = new ReviewCapture(db, Settings(provider, false), new SessionContentProtector(provider),
            new CaptureEvidenceProtector(provider), new HighConfidenceSecretDetector(), null!, TimeProvider.System, NullLogger<ReviewCapture>.Instance);
        var repo = new ReviewRepository(db, provider, capture, TimeProvider.System);
        var query = repo.Filtered(new(Status: status), DateTimeOffset.UtcNow);
        var filtered = repo.Filtered(new(Status: status, Source: "capture", Q: "prod_%", CreatedDays: 7,
            Expiry: "expiring", Targets: "multiple"), DateTimeOffset.UtcNow).Select(x => x.Id).Take(20).ToQueryString();
        Assert.Contains("ILIKE", filtered);
        Assert.Contains(@"prod\_\%", filtered);
        Assert.Contains("created_at", filtered);
        Assert.Contains("evidence_expires_at", filtered);
        Assert.DoesNotContain(".content", filtered);
        var counts = query.GroupBy(i => i.WorkspaceId).Select(g => new { g.Key, Total = g.Count(),
            High = g.Count(i => i.Priority == "high") }).ToQueryString();
        var pairs = repo.ScanPairs(Guid.NewGuid(), [Guid.NewGuid()], DateTimeOffset.UtcNow).ToQueryString();
        Assert.Contains("LIMIT 21", pairs);
        Assert.Contains("GROUP BY", counts);
        Assert.DoesNotContain(".content", counts);
        Assert.Contains("LIMIT", query.OrderBy(i => i.Id).Skip(20).Take(21).ToQueryString());
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void Appending_a_decision_to_an_existing_issue_inserts_a_new_action()
    {
        using var db = Model();
        var issue = new ReviewIssue { Id = Guid.CreateVersion7(), WorkspaceId = Guid.CreateVersion7() };
        db.Attach(issue);
        var action = new ReviewAction { Id = Guid.CreateVersion7(), IssueId = issue.Id };
        issue.Actions.Add(action);
        db.ChangeTracker.DetectChanges();
        Assert.Equal(EntityState.Added, db.Entry(action).State);
    }

    private static ReviewEvidenceSettings Settings(IDataProtectionProvider provider, bool enabled)
    {
        var settings = new ReviewEvidenceSettings(new ReviewFingerprintKey(provider), NullLogger<ReviewEvidenceSettings>.Instance);
        settings.Publish([new() { Key = ReviewEvidenceSettings.EnabledKey, ValueJson = JsonSerializer.Serialize(enabled) },
            new() { Key = ReviewEvidenceSettings.SecretKey, ValueJson = settings.Keys.CreateProtectedKey() }]);
        return settings;
    }

    [Fact]
    public void Protected_database_key_survives_reload_and_invalid_settings_revoke_access()
    {
        var provider = new EphemeralDataProtectionProvider();
        var state = Settings(provider, false);
        var encrypted = state.Keys.CreateProtectedKey();
        ApplicationSetting enabled = new() { Key = ReviewEvidenceSettings.EnabledKey, ValueJson = "true" };
        ApplicationSetting secret = new() { Key = ReviewEvidenceSettings.SecretKey, ValueJson = encrypted };
        state.Publish([enabled, secret]);
        var original = Assert.IsType<string>(state.FingerprintKey);
        Assert.DoesNotContain(original, encrypted);
        Assert.NotEqual(original, state.Keys.ReadKey(state.Keys.CreateProtectedKey()));
        Assert.Null(Settings(new EphemeralDataProtectionProvider(), false).Keys.ReadKey(encrypted));
        state.Publish([enabled]);
        Assert.Null(state.FingerprintKey);
        state.Publish([enabled, secret]);
        Assert.Equal(original, state.FingerprintKey);
        enabled.ValueJson = "\"true\"";
        state.Publish([enabled, secret]);
        Assert.Null(state.FingerprintKey);
        enabled.ValueJson = "true";
        state.Publish([enabled, secret]);
        secret.ValueJson = "\"corrupt\"";
        state.Publish([enabled, secret]);
        Assert.Null(state.FingerprintKey);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Only_explicitly_enabled_capture_attaches_protected_attribution(bool expected)
    {
        using var db = Model();
        var provider = new EphemeralDataProtectionProvider();
        var config = Settings(provider, expected);
        var protector = new SessionContentProtector(provider);
        var capture = new ReviewCapture(db, config, protector, new CaptureEvidenceProtector(provider),
            new HighConfidenceSecretDetector(), null!, TimeProvider.System, NullLogger<ReviewCapture>.Instance);
        var user = new SessionCaptureEvent { Id = Guid.NewGuid() };
        var plan = new ValidatedExtractionPlan(ValidatedExtractionPlan.CurrentVersion,
            [new(0, "fact", "project.time", "Use UTC.", []), new(1, "fact", "project.time", "Use PST.", [])], []);
        capture.Attach(user, plan, [new(0, "skipped", Reason: "conflict"), new(1, "skipped", Reason: "conflict")],
            new Dictionary<int, string> { [0] = "conflict", [1] = "conflict" }, []);
        Assert.Equal(expected, user.ReviewBasis != null);
        if (!expected) return;
        var payload = protector.Unprotect(user.ReviewBasis!);
        Assert.DoesNotContain("Use UTC", payload);
        var basis = JsonSerializer.Deserialize<ReviewBasis[]>(payload[64..])!;
        Assert.Equal(2, basis.Length);
        Assert.All(basis, x => Assert.Equal("sameTurn", x.Origin));
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void Failed_review_protection_does_not_attach_partial_plan_or_abort_capture()
    {
        using var db = Model();
        var capture = new ReviewCapture(db, Settings(new EphemeralDataProtectionProvider(), true), new FailedProtector(), null!, null!, null!, TimeProvider.System, NullLogger<ReviewCapture>.Instance);
        var user = new SessionCaptureEvent { Id = Guid.NewGuid() };
        var plan = new ValidatedExtractionPlan(ValidatedExtractionPlan.CurrentVersion,
            [new(0, "fact", "project.time", "Use UTC.", [])], []);
        capture.Attach(user, plan, [new(0, "skipped", Reason: "refinement")],
            new Dictionary<int, string>(), [], storePlan: true);
        Assert.Null(user.EncryptedExtractionPlan);
        Assert.Null(user.ExtractionPlanHash);
        Assert.Null(user.ReviewBasis);
    }

    private sealed class FailedProtector : ContextDepot.Application.AgentSessions.Contracts.ISessionContentProtector
    {
        public string Protect(string content) => throw new System.Security.Cryptography.CryptographicException();
        public string Unprotect(string content) => throw new NotSupportedException();
    }
}
