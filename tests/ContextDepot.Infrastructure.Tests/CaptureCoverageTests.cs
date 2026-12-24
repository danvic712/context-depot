using ContextDepot.Infrastructure.Repositories;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.IndexRepair.Dtos;
using ContextDepot.Application.Embeddings;
using ContextDepot.Application.SemanticRetrieval.Contracts;
using ContextDepot.Infrastructure.VectorStore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ContextDepot.Infrastructure.Access;
using Microsoft.EntityFrameworkCore;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Infrastructure.AgentSessions;

namespace ContextDepot.Infrastructure.Tests;

/// <summary>Replay gap boundaries and ensure supplemental rows can veto reuse.</summary>
public sealed class CaptureCoverageTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Recheck_live_comparison_policy_after_writes_before_commit(bool original)
    {
        var now = DateTimeOffset.UnixEpoch;
        var turn = new CapturedTurn(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            now.AddMinutes(1), "user", "assistant", EffectiveExpiresAt: now.AddMinutes(5));
        var current = new SessionCaptureOptions
        {
            Enabled = true, EnableVectorGapRecovery = original, EnableIndependentAttributes = original,
            EnableShortSummaries = true, EnableDecisionReview = true, EnableEvidenceIds = true, EnableQuoteRecovery = true
        };
        string? Check(bool creating = false) => CaptureBatch.CommitFailure(turn, now, current, original, creating ? null : original);
        Assert.Null(Check());
        Assert.Null(Check(creating: true));
        current.EnableVectorGapRecovery = !original;
        Assert.Equal("knowledge_changed", Check());
        Assert.Null(Check(creating: true));
        current.EnableVectorGapRecovery = original;
        current.EnableIndependentAttributes = !original;
        Assert.Equal("knowledge_changed", Check());
        Assert.Equal("knowledge_changed", Check(creating: true));
        Assert.Equal("lease_lost", CaptureBatch.CommitFailure(turn, turn.LeaseUntil, current, original, original));
        current.Enabled = false;
        Assert.Equal("lease_lost", Check(creating: true));
    }

    [Fact]
    public void Probe_sql_restricts_workspace_time_and_size_without_opening_a_connection()
    {
        using var db = new ContextDepotDbContext(
            new DbContextOptionsBuilder<ContextDepotDbContext>().UseNpgsql("Host=localhost;Database=unused").Options,
            new WorkspaceAccessContext());
        Assert.Contains("20261217090000_AddCaptureFingerprint", db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = CaptureRecall.GapQuery(db, "test_vectors", Guid.NewGuid(), DateTimeOffset.UnixEpoch).ToQueryString();
        Assert.Contains("lower(v.embedding_input_hash)", sql);
        Assert.Contains("xmin", PostgreSqlIndexRepairRepository.ContextPage(db, null, 32, DateTimeOffset.UnixEpoch, true).ToQueryString());
        Assert.DoesNotContain("xmin", PostgreSqlIndexRepairRepository.ContextPage(db, null, 32, DateTimeOffset.UnixEpoch, false).ToQueryString());
        Assert.Contains("v.workspace_id=c.workspace_id", sql);
        Assert.Contains("WHERE c.workspace_id=@", sql);
        Assert.Contains("c.status='Active'", sql);
        Assert.Contains("c.valid_from <=", sql);
        Assert.Contains("c.valid_until >", sql);
        Assert.Contains("c.expires_at >", sql);
        Assert.Contains("p.slug || '/' || l.path", sql);
        Assert.Contains("c.capture_fingerprint IS DISTINCT FROM", sql);
        Assert.DoesNotContain("sha256", sql);
        Assert.DoesNotContain("c.content", sql);
        Assert.Contains("ORDER BY c.id LIMIT @", sql);
        Assert.Equal(5, CaptureCoverage.MaxGaps);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(5, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    public void Every_missing_row_participates_in_the_decision(int count, bool conflict)
    {
        var workspace = Guid.NewGuid();
        var now = DateTimeOffset.UnixEpoch;
        const string key = "orders.prod.timeout", text = "orders 生产环境请求超时为 60000 毫秒。";
        var item = new ValidatedMemoryCandidate(0, "fact", key, text, [new(0, text.Length, text)]);
        var old = new ContextItem(Guid.NewGuid(), workspace, ContextKind.Fact, key, null,
            "orders 生产环境请求超时为 60 秒。", now);
        var gaps = Enumerable.Range(0, count).Select(i => new ContextItem(Guid.NewGuid(), workspace,
            ContextKind.Fact, $"legacy.entry{i}", null, conflict && i == count - 1
                ? "Production request timeout is ninety seconds." : "开发环境缓存为 20 秒。", now)).ToArray();
        var rows = gaps.Append(old).Concat(Enumerable.Range(0, 9999 - count).Select(i =>
            new ContextItem(Guid.NewGuid(), workspace, ContextKind.Fact, $"cache.entry{i}", null,
                "开发环境缓存为 20 秒。", now))).ToDictionary(x => x.Id);
        var missing = gaps.Select(x => x.Id).ToHashSet();
        var snapshot = CaptureCoverage.FromProbe(rows.Keys.Where(missing.Contains).Order().Take(6)
            .Select(x => (Guid?)x).ToArray());
        var words = CaptureTerms.Split(text);
        var properties = CaptureTerms.Split(key);
        var hits = rows.Values.Where(x => x.Key == key ||
            CaptureTerms.Split(x.Content).Intersect(words).Take(2).Count() == 2 ||
            CaptureTerms.Properties(x).Intersect(properties).Take(2).Count() == 2).Select(x => x.Id).ToArray();
        Assert.Equal([old.Id], hits);
        var merged = CaptureCoverage.Merge(hits, snapshot.Gaps);
        Assert.NotNull(merged);
        Assert.Equal(snapshot.Usable ? count + 1 : 1, merged.Length);
        var outcome = CaptureQualityPolicy.Compare(item, merged.Select(id => rows[id]).ToArray(),
            false, !snapshot.Usable, false, now);
        Assert.Equal(conflict ? "skipped" : "reused", outcome.Outcome);
        if (conflict) Assert.Equal("uncertain_relation", outcome.Reason);
        else Assert.Equal(old.Id, outcome.ContextId);
    }

    [Theory]
    [InlineData(6, false, false)]
    [InlineData(6, true, false)]
    [InlineData(1, true, true)]
    [InlineData(1, false, true)]
    public async Task Incomplete_probe_cannot_authorize_literal_reuse(int count, bool hidden, bool stale)
    {
        var workspace = Guid.NewGuid();
        var now = DateTimeOffset.UnixEpoch;
        const string key = "orders.prod.timeout", text = "orders 生产环境请求超时为 60000 毫秒。";
        var item = new ValidatedMemoryCandidate(0, "fact", key, text, [new(0, text.Length, text)]);
        var old = new ContextItem(Guid.NewGuid(), workspace, ContextKind.Fact, key, null, text, now);
        Assert.Equal("reused", CaptureQualityPolicy.Compare(item, [old], false, true, false, now).Outcome);
        var rows = Enumerable.Range(0, 9999).Select(i => new ContextItem(Guid.NewGuid(), workspace,
            ContextKind.Fact, $"legacy.entry{i}", null, hidden && i == count - 1
                ? "Orders production request timeout is ninety seconds." : "开发环境缓存为 20 秒。", now)).Append(old).ToArray();
        var probe = rows.Take(count).Select(x => (Guid?)x.Id).ToList();
        if (stale) probe.Add(null);
        var snapshot = CaptureCoverage.FromProbe(probe.ToArray());
        using var db = new ContextDepotDbContext(
            new DbContextOptionsBuilder<ContextDepotDbContext>().UseNpgsql("Host=localhost;Database=unused").Options,
            new WorkspaceAccessContext());
        var recall = new CaptureRecall(db, Mock.Of<ISemanticRetrievalRepository>(),
            Microsoft.Extensions.Options.Options.Create(new PostgreSqlVectorStoreOptions()), NullLogger<CaptureRecall>.Instance);
        var result = await recall.CompareAsync(workspace, item, null, false, now, default, coverage: snapshot);
        Assert.Equal("recall_incomplete", result.Reason);
        Assert.Null(result.ContextId);
    }

    [Fact]
    public void Uncertain_gap_is_not_a_proven_conflict()
    {
        const string key = "orders.timeout", text = "orders 生产环境请求超时为 60 秒。";
        var item = new ValidatedMemoryCandidate(0, "fact", key, text, [new(0, text.Length, text)]);
        var workspace = Guid.NewGuid();
        var now = DateTimeOffset.UnixEpoch;
        ContextItem Row(string k, string value) => new(Guid.NewGuid(), workspace, ContextKind.Fact, k, null, value, now);
        CaptureCandidateOutcome Compare(ContextItem other) =>
            CaptureQualityPolicy.Compare(item, [Row(key, text), other], false, false, false, now);
        Assert.Equal("uncertain_relation", Compare(Row("legacy.entry", "Billing service uses UTC for timestamps.")).Reason);
        Assert.Equal("reused", Compare(Row("billing.timeout", "billing 生产环境请求超时为 90 秒。")).Outcome);
        Assert.Equal("conflict", Compare(Row("legacy.entry", "orders 生产环境请求超时为 90 秒。")).Reason);
    }

    [Fact]
    public void Stale_overflow_and_changed_snapshots_fail_closed()
    {
        Assert.False(new SessionCaptureOptions().EnableVectorGapRecovery);
        var ids = Enumerable.Range(0, 61).Select(_ => Guid.NewGuid()).ToArray();
        Assert.Equal(CaptureCoverage.State.Stale, CaptureCoverage.FromProbe([ids[0], null]).Status);
        Assert.False(CaptureCoverage.FromProbe(ids.Take(6).Select(x => (Guid?)x).ToArray()).Usable);
        Assert.Equal(ids, CaptureCoverage.Merge(ids, [ids[0]]));
        Assert.Null(CaptureCoverage.Merge(ids, [Guid.NewGuid()]));
    }

    [Fact]
    public async Task Commit_guard_rechecks_degraded_and_usable_snapshots_and_rejects_configuration_changes()
    {
        var gap = CaptureCoverage.FromProbe([Guid.NewGuid()]);
        var overflow = CaptureCoverage.FromProbe(Enumerable.Range(0, 6).Select(_ => (Guid?)Guid.NewGuid()).ToArray());
        var calls = 0;
        var writes = 0;
        async Task<bool> Check(CaptureCoverage before, CaptureCoverage after, bool enabled = true, string profile = "one")
        {
            var result = await CaptureBatch.CommitIfCurrentAsync(before, true, enabled, "one", profile, () =>
            {
                calls++;
                return Task.FromResult(after);
            }, () => Task.FromResult(true), () =>
            {
                writes++;
                return Task.FromResult(new CaptureProcessingResult(SessionCaptureDisposition.Completed));
            });
            return result.Disposition == SessionCaptureDisposition.Completed;
        }
        Assert.False(await Check(gap, gap, false));
        Assert.False(await Check(gap, gap, profile: "two"));
        Assert.Equal(0, calls);
        Assert.False(await Check(overflow, gap));
        Assert.False(await Check(gap, CaptureCoverage.FromProbe([])));
        Assert.False(await Check(gap, CaptureCoverage.FromProbe([Guid.NewGuid()])));
        Assert.False(await Check(gap, new(CaptureCoverage.State.Failed, [])));
        Assert.False(await Check(CaptureCoverage.FromProbe([null]), gap));
        Assert.Equal(0, writes);
        Assert.True(await Check(gap, gap));
        Assert.Equal(1, writes);
        Assert.Equal(6, calls);
    }

    [Theory]
    [InlineData("a.b", "orders 请求超时")]
    [InlineData("orders.timeout", "A B C D E")]
    public async Task Missing_lane_terms_prevent_writes_even_with_a_vector(string key, string summary)
    {
        using var db = new ContextDepotDbContext(
            new DbContextOptionsBuilder<ContextDepotDbContext>().UseNpgsql("Host=localhost;Database=unused").Options,
            new WorkspaceAccessContext());
        var recall = new CaptureRecall(db, Mock.Of<ISemanticRetrievalRepository>(),
            Microsoft.Extensions.Options.Options.Create(new PostgreSqlVectorStoreOptions()), NullLogger<CaptureRecall>.Instance);
        var result = await recall.CompareAsync(Guid.NewGuid(), new(0, "fact", key, summary, []),
            [1f], false, DateTimeOffset.UnixEpoch, default, coverage: CaptureCoverage.FromProbe([Guid.NewGuid()]));
        Assert.Equal("skipped", result.Outcome);
        Assert.Equal("recall_incomplete", result.Reason);
    }

    [Fact]
    public void Fingerprint_uses_full_path_and_canonical_line_endings_and_tags()
    {
        var row = new ContextEmbeddingRepairCandidate(Guid.NewGuid(), Guid.NewGuid(), "projects/orders",
            ContextKind.Fact, "service.name", "First\r\nSecond", """[" z ","a","z"]""", "Value");
        var builder = new ContextEmbeddingTextBuilder();
        var normalized = row with { Title = "First\nSecond", TagsJson = """["a","z"]""" };
        Assert.Equal(row.BuildInput(builder), normalized.BuildInput(builder));
        Assert.NotEqual(row.BuildInput(builder), (row with { WorkspacePath = "orders" }).BuildInput(builder));
    }

    [Fact]
    public async Task Retry_after_repair_reuses_verification_and_stages_once()
    {
        const string text = "orders 生产环境请求超时为 60 秒。";
        var candidate = new ValidatedMemoryCandidate(0, "fact", "orders.timeout", text, [new(0, text.Length, text)]);
        var now = DateTimeOffset.UnixEpoch;
        var turn = new CapturedTurn(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            now.AddMinutes(1), text, "ok", Plan: new(ValidatedExtractionPlan.CurrentVersion, [candidate]));
        var items = new Dictionary<int, PreparedCaptureContext>
        {
            [0] = new(new ContextItem(Guid.NewGuid(), turn.WorkspaceId, ContextKind.Fact, candidate.Key, null, text, now))
        };
        var verdicts = new Dictionary<int, string>();
        var calls = 0;
        var writes = 0;
        var complete = CaptureCoverage.FromProbe([]);
        Task<CaptureProcessingResult> Run(CaptureCoverage before) =>
            CaptureTurnWorkflow.RunAsync(turn, items, verdicts, true, false,
                (item, _) => Task.FromResult(CaptureQualityPolicy.Compare(item, [], false, false, false, now)),
                pending =>
                {
                    calls++;
                    verdicts[Assert.Single(pending).Index] = "supported";
                    return Task.FromResult<BudgetReservation?>(null);
                },
                results => CaptureBatch.CommitIfCurrentAsync(before, true, true, "one", "one",
                    () => Task.FromResult(complete), () => Task.FromResult(true), () =>
                    {
                        Assert.Equal("created", Assert.Single(results).Outcome);
                        writes++;
                        return Task.FromResult(new CaptureProcessingResult(SessionCaptureDisposition.Completed, "saved"));
                    }));
        Assert.Equal("knowledge_changed", (await Run(CaptureCoverage.FromProbe([Guid.NewGuid()]))).LastErrorCode);
        Assert.Equal(0, writes);
        Assert.Equal("saved", (await Run(complete)).ResultCode);
        Assert.Equal(1, calls);
        Assert.Equal(1, writes);
    }
}
