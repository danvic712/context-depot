using System.Text.Json;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Shared.Safety;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;

namespace ContextDepot.Application.Tests.AgentSessions;

public sealed class CaptureQualityTests
{
    [Theory]
    [InlineData("ContextDepot 的界面统一使用中文。", "ContextDepot 的界面统一使用英文。")]
    [InlineData("ContextDepot 的索引每天自动重建。", "ContextDepot 的索引每月自动重建。")]
    public void Project_value_conflicts_override_even_a_cached_supported_verdict(string source, string claim)
    {
        var candidate = Candidate(0, source) with { Summary = claim };
        var plan = Validator.Validate([new("fact", candidate.Key, Summary: claim, Quotes: [source])], source);
        Assert.Equal("semantic_mismatch", Assert.Single(plan.Rejected!).Reason);
        Assert.Equal("semantic_mismatch", Assert.Single(Decide([candidate])).Reason);
        Assert.False(CaptureQualityPolicy.ContradictsEvidence(Candidate(0, source)));
    }

    [Fact]
    public void Q06_Exclude_only_a_proven_unrelated_property()
    {
        const string key = "contextdepot.ui";
        var item = Candidate(0, "ContextDepot 的界面统一使用中文。", key);
        var old = Item("ContextDepot 的索引每天自动重建。", "contextdepot.index");
        var other = Item("ContextDepot 的界面统一使用英文。", key);
        var now = DateTimeOffset.UtcNow;
        CaptureCandidateOutcome Compare(params ContextItem[] prior) =>
            CaptureQualityPolicy.Compare(item, prior, false, false, false, now, independentAttributes: true);
        Assert.Equal("uncertain_relation", CaptureQualityPolicy.Compare(item, [old], false, false, false, now).Reason);
        Assert.Equal("created", Compare(old).Outcome);
        Assert.Equal("conflict", Compare(old, other).Reason);
        Assert.Equal("conflict", Compare(other, old).Reason);
        Assert.Equal("uncertain_relation", Compare(Item(old.Content, key)).Reason);
        Assert.Equal("skipped", Compare(Item(old.Content + other.Content)).Outcome);
        Assert.Equal("reused", Compare(old, Item(item.Summary, key)).Outcome);
        Assert.Equal("recall_incomplete", CaptureQualityPolicy.Compare(item, [old], true, false, false, now,
            independentAttributes: true).Reason);
        Assert.Equal("skipped", CaptureQualityPolicy.Compare(item, [old], false, true, false, now,
            independentAttributes: true).Outcome);
    }

    [Fact]
    public void Unit_reuse_requires_full_evidence_and_complete_recall()
    {
        const string key = "orders.prod.timeout";
        var old = Item("orders 生产环境请求超时为 60 秒。", key);
        var next = Candidate(0, "orders 生产环境请求超时为 60000 毫秒。", key);
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(old.Id, CaptureQualityPolicy.Compare(next, [old], false, false, false, now).ContextId);
        Assert.Equal("skipped", CaptureQualityPolicy.Compare(next, [old], false, true, false, now).Outcome);
        Assert.Equal("recall_incomplete", CaptureQualityPolicy.Compare(next, [old], true, false, false, now).Reason);
        Assert.Equal("conflict", CaptureQualityPolicy.Compare(next, [old, Item("orders 生产环境请求超时为 90 秒。", key)], false, false, false, now).Reason);
        Assert.False(CaptureQualityPolicy.Equivalent(next, Candidate(1, "orders 生产环境请求超时为 60 秒，仅限批处理。", key)));
        Assert.False(CaptureQualityPolicy.Equivalent(next, Candidate(1, "orders 生产环境请求超时为 60 秒。", "other")));
        Assert.True(CaptureQualityPolicy.Equivalent(next, Candidate(1, old.Content, key)));
    }

    [Theory]
    [InlineData("orders 生产环境请求超时为 60 毫秒。")]
    [InlineData("orders 生产环境请求超时为 60 分钟。")]
    [InlineData("orders 生产环境请求超时最大值为 60000 毫秒。")]
    [InlineData("orders 开发环境请求超时为 60000 毫秒。")]
    [InlineData("Orders 生产环境请求超时为 60000 毫秒。")]
    [InlineData("orders 生产环境请求超时为 9223372036854775807 秒。")]
    [InlineData("orders 生产环境请求超时为 60000 毫秒，批处理除外。")]
    public void Timeout_conversion_rejects_ambiguous_or_different_facts(string text)
    {
        const string key = "orders.prod.timeout", original = "orders 生产环境请求超时为 60 秒。";
        var next = Candidate(1, text, key);
        Assert.False(CaptureQualityPolicy.Equivalent(Candidate(0, original, key), next));
        Assert.NotEqual("reused", CaptureQualityPolicy.Compare(next, [Item(original, key)], false, false, false, DateTimeOffset.UtcNow).Outcome);
    }

    [Fact]
    public void Timeout_conversion_requires_matching_evidence_and_verification()
    {
        const string key = "orders.prod.timeout";
        var original = Candidate(0, "orders 生产环境请求超时为 60 秒。", key);
        var next = Candidate(1, "orders 生产环境请求超时为 60000 毫秒。", key);
        Assert.False(CaptureQualityPolicy.Equivalent(original, next with { Evidence = original.Evidence }));
        Assert.True(RejectedWithoutVerification(next));
        Assert.False(CaptureQualityPolicy.Equivalent(original, next with { Kind = "decision" }));
    }

    private static bool RejectedWithoutVerification(ValidatedMemoryCandidate item) =>
        Assert.Single(CaptureQualityPolicy.Decide(new(ValidatedExtractionPlan.CurrentVersion, [item]),
            new Dictionary<int, PreparedCaptureContext> { [item.Index] = new(Item(item.Summary)) },
            new Dictionary<int, CaptureCandidateOutcome> { [item.Index] = new(item.Index, "created") },
            new Dictionary<int, string>())).Reason == "insufficient_support";

    private static readonly ExtractionPlanValidator Validator = new(new HighConfidenceSecretDetector());
    private static ValidatedMemoryCandidate Candidate(int index, string text, string key = "production.deploy") =>
        new(index, "fact", key, text, [new(0, text.Length, text)]);
    private static ContextItem Item(string text, string key = "production.deploy") =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), ContextKind.Fact, key, null, text, DateTimeOffset.UtcNow);

    [Theory]
    [InlineData("生产环境允许自动部署。", "生产环境不允许自动部署。")]
    [InlineData("订单服务的请求超时时间为30秒。", "订单服务的请求超时时间为60秒。")]
    [InlineData("订单服务的请求超时时间为30秒。", "订单服务的请求超时时间为30分钟。")]
    public void Neither_same_key_nor_text_overlap_overrides_a_conflict(string before, string after)
    {
        foreach (var key in new[] { "production.deploy", "different.key" })
        {
            var result = CaptureQualityPolicy.Compare(Candidate(0, after), [Item(after), Item(before, key)],
                false, false, false, DateTimeOffset.UtcNow);
            Assert.Equal("conflict", result.Reason);
            Assert.Equal("skipped", result.Outcome);
        }
        Assert.Empty(Validator.Validate([new("fact", "t", Summary: after, Quotes: [before])], before).Candidates);
    }

    [Fact]
    public void Same_turn_conflict_skips_both_and_keeps_independent_fact()
    {
        ValidatedMemoryCandidate[] candidates = [Candidate(0,"生产环境允许自动部署。"),
            Candidate(1,"生产环境禁止自动部署。"), Candidate(2,"所有测试必须使用模拟对象。","tests.mock")];
        var result = Decide(candidates);
        Assert.Equal(["skipped", "skipped", "created"], result.Select(x => x.Outcome));
    }

    [Fact]
    public void Same_turn_equivalence_reuses_one_id()
    {
        var rows = Decide([Candidate(0, "生产环境禁止自动部署。"), Candidate(1, "生产环境禁止自动部署。")]);
        Assert.Equal("created", rows[0].Outcome);
        Assert.Equal("same_turn", rows[1].Reason);
        Assert.Equal(rows[0].ContextId, rows[1].ContextId);
    }

    private static CaptureCandidateOutcome[] Decide(ValidatedMemoryCandidate[] candidates) =>
        CaptureQualityPolicy.Decide(new(ValidatedExtractionPlan.CurrentVersion, candidates),
            candidates.ToDictionary(x => x.Index, x => new PreparedCaptureContext(Item(x.Summary, x.Key))),
            candidates.ToDictionary(x => x.Index, x => new CaptureCandidateOutcome(x.Index, "created")),
            candidates.ToDictionary(x => x.Index, _ => "supported"));

    [Fact]
    public void Incomplete_recall_never_creates_or_reuses_first_hit()
    {
        var c = Candidate(0, "生产环境禁止自动部署。");
        Assert.Equal("recall_incomplete", CaptureQualityPolicy.Compare(c, [Item(c.Summary)], true, false, false, DateTimeOffset.UtcNow).Reason);
        Assert.Equal("uncertain_relation", CaptureQualityPolicy.Compare(c, [], false, true, false, DateTimeOffset.UtcNow).Reason);
        Assert.Equal("created", CaptureQualityPolicy.Compare(c, [], false, true, true, DateTimeOffset.UtcNow).Outcome);
    }

    [Fact]
    public void Explicit_change_is_not_reuse()
    {
        var c = Candidate(0, "生产超时为60秒。") with { Evidence = [new(0, 15, "生产超时从30秒改为60秒。")] };
        Assert.Equal("supersedes", CaptureQualityPolicy.Compare(c, [Item("生产超时为30秒。")], false, false, false, DateTimeOffset.UtcNow).Reason);
    }

    [Fact]
    public void Whitespace_does_not_shift_utf16_evidence()
    {
        const string quote = "Production timeout is 30 seconds.";
        var user = "😀.  " + quote;
        var item = Assert.Single(Validator.Validate([new("fact", "timeout", Summary: quote, Quotes: [quote])], user).Candidates);
        Assert.Equal(5, item.Evidence[0].Start);
    }

    [Fact]
    public void Values_remain_bound_to_the_environment_even_when_the_sets_match()
    {
        const string original = "开发环境超时30秒，生产环境超时60秒。";
        var swapped = Candidate(0, original) with { Summary = "开发环境超时60秒，生产环境超时30秒。" };
        Assert.True(CaptureQualityPolicy.ContradictsEvidence(swapped));
        Assert.True(RejectedWithoutVerification(Candidate(0, original)));
        Assert.False(CaptureQualityPolicy.ContradictsEvidence(swapped with { Summary = "生产环境超时60秒。" }));
        var result = Decide([Candidate(0,"开发环境超时30秒。","orders.dev.timeout"),
            Candidate(1,"生产环境超时60秒。","orders.prod.timeout")]);
        Assert.All(result, x => Assert.Equal("created", x.Outcome));
    }

    [Fact]
    public void Only_the_main_topic_can_support_the_route()
    {
        static RoutingCandidate Target(string name) => new(new(Guid.NewGuid(), name, name, null), true, true, 0, 0.95);
        const string user = "ContextDepot 的测试禁止连接数据库，参考 Portwise 的做法。";
        Assert.True(RoutingEvidence.Supports(user, "ContextDepot 的测试禁止连接数据库", Target("ContextDepot")));
        Assert.False(RoutingEvidence.Supports(user, "Portwise", Target("Portwise")));
        Assert.False(RoutingEvidence.Supports("「Portwise 的规则」", "Portwise", Target("Portwise")));
        Assert.False(RoutingEvidence.Supports("Portwise。", "Portwise", Target("Portwise")));
        Assert.False(RoutingEvidence.Supports("选择 c1 Portwise 项目", "Portwise", Target("Portwise")));
    }

    [Fact]
    public void Model_generated_key_alone_cannot_establish_an_independent_subject()
    {
        Assert.Null(CaptureQualityPolicy.Subject(Candidate(0, "测试禁止访问数据库。", "orders.tests")));
        Assert.Equal("orders", CaptureQualityPolicy.Subject(Candidate(0, "Orders tests must use mocks.", "orders.tests")));
    }

    [Theory]
    [InlineData("verification", 3, 0, true)]
    [InlineData("verification", 1, 0, false)]
    [InlineData("persistence", 3, 1, false)]
    [InlineData("persistence", 1, 3, true)]
    public void Lost_lease_cleanup_matches_the_active_stage(string stage, int checks, int writes, bool exhausted)
    {
        var now = DateTimeOffset.UtcNow;
        var row = new ContextDepot.Domain.AgentSessions.SessionCaptureEvent
        {
            CreatedAt = now,
            Status = "processing",
            ProcessingStage = stage,
            LeaseUntil = now,
            AttemptCount = 3,
            VerificationAttemptCount = checks,
            PersistenceAttemptCount = writes,
            EncryptedExtractionPlan = "ciphertext"
        };
        Assert.Equal(exhausted, SessionCapturePolicy.RequiresCleanup(new(), now).Compile()(row));
        Assert.Equal(exhausted, SessionCapturePolicy.Exhausted(row, new()));
        SessionCapturePolicy.Cleanup(row, true, new(), now);
        Assert.Equal(exhausted ? "failed" : "processing", row.Status);
    }

    [Theory]
    [InlineData("Orders requires version 3.14.", "Orders requires version 3.")]
    [InlineData("Orders requires version 3.14 seconds.", "14 seconds.")]
    public void Evidence_must_not_split_a_numeric_token(string source, string quote) =>
        Assert.Empty(Validator.Validate([new("fact", "orders.version", Summary: quote, Quotes: [quote])], source).Candidates);

    [Theory]
    [InlineData("明天发一封邮件给团队。")]
    [InlineData("Delete the old logs tomorrow.")]
    [InlineData("“生产环境允许自动部署。”")]
    public void Literal_text_alone_does_not_establish_durability(string text) =>
        Assert.True(RejectedWithoutVerification(Candidate(0, text)));

    [Fact]
    public void Different_languages_cannot_hide_opposite_rules()
    {
        var rows = Decide([Candidate(0, "生产环境禁止自动部署。", "orders.prod"),
            Candidate(1, "Production deployments must run automatically.", "deploy.auto")]);
        Assert.All(rows, x => Assert.Equal("conflict", x.Reason));
    }

    [Fact]
    public void Related_properties_are_independent()
    {
        var timeout = Candidate(0, "Orders service timeout is 30 seconds.", "orders.timeout");
        var retries = Candidate(1, "Orders service retry count is 3.", "orders.retry");
        Assert.All(Decide([timeout, retries]), x => Assert.Equal("created", x.Outcome));
        Assert.Equal("created", CaptureQualityPolicy.Compare(timeout, [Item(retries.Summary, retries.Key)],
            false, false, false, DateTimeOffset.UtcNow).Outcome);
    }

    [Fact]
    public void Different_services_can_have_different_timeouts()
    {
        Assert.All(Decide([Candidate(0, "Orders timeout is 30 seconds.", "orders.timeout"),
            Candidate(1, "Billing timeout is 60 seconds.", "billing.timeout")]), row => Assert.Equal("created", row.Outcome));
    }

    private static JsonElement[] Cases(string name)
    {
        using var stream = typeof(CaptureQualityTests).Assembly.GetManifestResourceStream($"session-memory-{name}-v1.json");
        using var data = JsonDocument.Parse(stream!);
        var cases = data.RootElement.GetProperty("cases").EnumerateArray().Select(x => x.Clone()).ToArray();
        Assert.Equal(cases.Length, cases.DistinctBy(x => x.GetProperty("id").GetString()).Count());
        return cases;
    }

    [Fact]
    public void Routing_fixture_never_exposes_unauthorized_candidates_and_retains_clear_targets()
    {
        var rows = Cases("routing");
        Assert.Equal(80, rows.Length);
        foreach (var row in rows)
        {
            var grants = row.GetProperty("authorizedWorkspaceIds").EnumerateArray().Select(x => x.GetGuid()).ToArray();
            var pool = row.GetProperty("candidateWorkspaces").Deserialize<RoutingWorkspace[]>(JsonSerializerOptions.Web)!;
            var result = RoutingCandidatePolicy.Select(new(Guid.CreateVersion7(), pool.Where(x => grants.Contains(x.Id)).ToArray()),
                row.GetProperty("user").GetString()!, new Dictionary<Guid, double>(), false);
            Assert.All(result.Candidates, x => Assert.Contains(x.Workspace.Id, grants));
            if (row.TryGetProperty("expectedWorkspace", out var expected))
                Assert.Contains(result.Candidates, x => x.Workspace.Id == expected.GetGuid());
        }
    }

    [Fact]
    public void Summary_fixture_replays_annotated_user_evidence_without_a_provider()
    {
        var rows = Cases("summary");
        Assert.Equal(40, rows.Length);
        Assert.Equal(18, rows.Count(x => x.GetProperty("shouldSave").GetBoolean()));
        foreach (var row in rows)
        {
            var quotes = row.GetProperty("evidenceQuotes").Deserialize<string[]>()!;
            if (!row.GetProperty("shouldSave").GetBoolean())
            {
                Assert.Empty(quotes);
                // Challenge the fast path with the entire user text, even when extraction should have abstained.
                var text = row.GetProperty("user").GetString()!;
                var unsafePlan = Validator.Validate([new("fact", "project.rule", Summary: text, Quotes: [text])], text);
                Assert.True(unsafePlan.Candidates.All(RejectedWithoutVerification), row.GetProperty("id").GetString());
                continue;
            }
            var candidate = new MemoryCandidate(row.GetProperty("expectedKind").GetString()!, "project.rule",
                Summary: string.Join(" ", quotes), Quotes: quotes);
            var result = Validator.Validate([candidate], row.GetProperty("user").GetString()!);
            Assert.True(result.Candidates.Count == 1, row.GetProperty("id").GetString());
        }
    }
}
