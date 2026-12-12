using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Infrastructure.AgentSessions;
using ContextDepot.Infrastructure.Repositories;
using Microsoft.AspNetCore.DataProtection;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Domain.Contexts;
using ContextDepot.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ContextDepot.Infrastructure.Tests.AgentSessions;

public sealed class AutomaticCaptureSchemaTests
{
    private static ContextDepotDbContext CreateDb() => new(new DbContextOptionsBuilder<ContextDepotDbContext>()
        .UseNpgsql("Host=localhost;Database=model_only;Username=model_only").Options, new WorkspaceAccessContext());

    [Fact]
    public void Mixed_results_stage_only_created_items_and_their_original_evidence_without_opening_a_connection()
    {
        using var db = CreateDb();
        var protector = new CaptureEvidenceProtector(new EphemeralDataProtectionProvider());
        const string text = "Use UTC time.";
        var plan = new ValidatedExtractionPlan(ValidatedExtractionPlan.CurrentVersion,
            [new(1, "fact", "project.time", text, [new(0, text.Length, text)]),
             new(2, "fact", "project.other", "Other fact.", [new(14, 11, "Other fact.")])],
            [new(0, "rejected", "invalid_evidence")]);
        var turn = new CapturedTurn(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            DateTimeOffset.UtcNow.AddMinutes(1), text + " Other fact.", "ok", "codex", Plan: plan);
        var user = new SessionCaptureEvent { Id = turn.UserEventId, ContentHash = CapturePlanCodec.Hash(turn.UserContent) };
        var item = new ContextItem(Guid.NewGuid(), turn.WorkspaceId, ContextKind.Fact, "project.time", null, text, DateTimeOffset.UtcNow);
        item.ConfigureProvenance(VerificationStatus.Unknown, ProvenanceTrust.Asserted, SourceType.Agent, turn.Agent,
            $"session-capture:{turn.UserEventId}:{turn.AssistantEventId}");
        var status = CaptureBatch.Stage(db, protector, turn, user,
            new Dictionary<int, PreparedCaptureContext> { [1] = new(item) },
            [new(0, "rejected", Reason: "invalid_evidence"), new(1, "created", item.Id), new(2, "skipped", Reason: "conflict")]);
        Assert.Equal("saved", status);
        Assert.Same(item, Assert.Single(db.ContextItems.Local));
        var evidence = Assert.Single(db.ContextCaptureEvidence.Local);
        Assert.Equal(1, evidence.CandidateIndex);
        Assert.Equal(item.Id, evidence.ContextId);
        Assert.Contains(text, protector.Unprotect(evidence.EncryptedFragments));
        Assert.DoesNotContain(text, user.CandidateOutcomesJson);
        Assert.Equal(3, SessionCaptureStatusRepository.PublicResults(user.CandidateOutcomesJson).Length);
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void Quality_migration_only_needs_columns_and_indexes()
    {
        using var db = CreateDb();
        const string before = "20261201110000_AddTelemetrySettings";
        const string after = "20261211235330_CaptureQuality";
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript(before, after);
        var down = migrator.GenerateScript(after, before);
        Assert.Contains("USING gin", up, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("FUNCTION", up + down, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("TRIGGER", up + down, StringComparison.OrdinalIgnoreCase);
        foreach (var name in new[] { "ix_capture_text", "ix_capture_properties", "capture_text", "capture_properties", "knowledge_revision", "encrypted_progress" })
        {
            Assert.Contains(name, up);
            Assert.Contains(name, down);
        }
    }

    [Fact]
    public void Capture_terms_are_deduplicated_and_shared_by_indexing_and_lookup()
    {
        Assert.Equal(["30", "postgresql", "境禁", "环境", "禁止"],
            CaptureTerms.Split("PostgreSQL 环境禁止 postgresql 30 30 !"));
        Assert.Empty(CaptureTerms.Split("a 单 1"));
        Assert.Empty(CaptureTerms.Split(new string('a', 4096)));
    }

    [Fact]
    public void Knowledge_changes_group_revisions_and_tokenize_before_saving()
    {
        using var db = CreateDb();
        var workspace = Guid.CreateVersion7();
        ContextItem Make(Guid id) => new(Guid.CreateVersion7(), id, ContextKind.Fact, "Orders.retry", "UTC",
            "生产环境禁止自动部署 PostgreSQL", DateTimeOffset.UtcNow);
        var item = Make(workspace);
        item.SetTags("""["\u6d4b\u8bd5"]""");
        var other = Guid.CreateVersion7();
        db.ContextItems.AddRange(item, Make(workspace), Make(other));
        Assert.Equal(new[] { workspace, other }.Order(), db.PrepareKnowledgeChanges());
        var entry = db.Entry(item);
        Assert.Equal(CaptureTerms.Split(item.Content), entry.Property<string[]>("CaptureText").CurrentValue);
        Assert.Equal(CaptureTerms.Split("Orders.retry UTC 测试"), entry.Property<string[]>("CaptureProperties").CurrentValue);
        db.ChangeTracker.AcceptAllChanges();
        Assert.Empty(db.PrepareKnowledgeChanges());
        item.SetTags("""["queue"]""");
        Assert.Equal([workspace], db.PrepareKnowledgeChanges());
        Assert.Contains("queue", entry.Property<string[]>("CaptureProperties").CurrentValue);
        db.ChangeTracker.AcceptAllChanges();
        item.MarkArchived(DateTimeOffset.UtcNow);
        Assert.Equal([workspace], db.PrepareKnowledgeChanges());
        db.ChangeTracker.AcceptAllChanges();
        db.Remove(item);
        Assert.Equal([workspace], db.PrepareKnowledgeChanges());
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void Backfill_only_does_not_advance_knowledge_revision()
    {
        using var db = CreateDb();
        var item = new ContextItem(Guid.CreateVersion7(), Guid.CreateVersion7(), ContextKind.Fact, "test", null,
            "Use UTC", DateTimeOffset.UtcNow);
        db.Attach(item);
        db.Entry(item).Property("CaptureText").CurrentValue = CaptureTerms.Split(item.Content);
        db.Entry(item).Property("CaptureProperties").CurrentValue = CaptureTerms.Properties(item);
        Assert.Empty(db.PrepareKnowledgeChanges());
        Assert.Equal(EntityState.Modified, db.Entry(item).State);
    }

    [Fact]
    public void Inbox_foreign_key_covers_the_entire_route_identity_and_does_not_bind_a_session()
    {
        using var db = CreateDb();
        var inbox = db.Model.FindEntityType(typeof(SessionCaptureInboxEvent))!;
        var fk = Assert.Single(inbox.GetForeignKeys());
        Assert.Equal(new[] { "TurnRouteId", "AccessKeyId", "Agent", "ClientSessionId", "TurnId" }, fk.Properties.Select(p => p.Name));
        Assert.Equal(typeof(SessionCaptureTurnRoute), fk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.Contains(inbox.GetIndexes(), x => x.IsUnique && x.Properties.Select(p => p.Name).SequenceEqual(new[] { "TurnRouteId", "Phase" }));
        Assert.NotEmpty(inbox.GetDeclaredQueryFilters());
    }

    [Fact]
    public void Evidence_is_context_scoped_and_only_context_physical_deletion_cascades()
    {
        using var db = CreateDb();
        var evidence = db.Model.FindEntityType(typeof(ContextCaptureEvidence))!;
        Assert.Equal("ContextId", Assert.Single(evidence.FindPrimaryKey()!.Properties).Name);
        var context = Assert.Single(evidence.GetForeignKeys(), x => x.PrincipalEntityType.ClrType == typeof(ContextItem));
        Assert.Equal(new[] { "ContextId", "WorkspaceId" }, context.Properties.Select(p => p.Name));
        Assert.Equal(DeleteBehavior.Cascade, context.DeleteBehavior);
        Assert.All(evidence.GetForeignKeys().Where(x => x != context), x => Assert.Equal(DeleteBehavior.Restrict, x.DeleteBehavior));
        Assert.DoesNotContain("CurrentAccessKeyId", Assert.Single(evidence.GetDeclaredQueryFilters()).Expression!.ToString());
        Assert.Contains("AccessibleWorkspaceIds", Assert.Single(evidence.GetDeclaredQueryFilters()).Expression!.ToString());
    }

    [Fact]
    public void Migration_contains_three_tables_usage_backfill_and_preserves_legacy_leases()
    {
        using var db = CreateDb();
        var script = db.GetService<IMigrator>().GenerateScript();
        // Use the complete script to avoid coupling this test to the preceding migration timestamp.
        Assert.Contains("CREATE TABLE public.session_capture_turn_routes", script);
        Assert.Contains("CREATE TABLE public.session_capture_inbox_events", script);
        Assert.Contains("CREATE TABLE public.context_capture_evidence", script);
        Assert.Contains("provider_call_count = attempt_count", script);
        Assert.Contains("CURRENT_TIMESTAMP", script);
        Assert.DoesNotContain("SET lease_token", script);
    }

    [Fact]
    public void Model_includes_token_plan_and_nonnegative_counter_constraints()
    {
        using var db = CreateDb();
        var model = db.GetService<IDesignTimeModel>().Model;
        var events = model.FindEntityType(typeof(SessionCaptureEvent))!;
        Assert.Equal("jsonb", events.FindProperty("CandidateOutcomesJson")!.GetColumnType());
        Assert.Contains(events.GetCheckConstraints(), x => x.Name == "ck_capture_event_user_fields");
        Assert.Contains(events.GetCheckConstraints(), x => x.Name == "ck_capture_event_plan");
        var route = model.FindEntityType(typeof(SessionCaptureTurnRoute))!;
        Assert.Contains(route.GetCheckConstraints(), x => x.Name == "ck_capture_route_lease");
        Assert.Contains(route.GetCheckConstraints(), x => x.Name == "ck_capture_route_counts");
    }
}
