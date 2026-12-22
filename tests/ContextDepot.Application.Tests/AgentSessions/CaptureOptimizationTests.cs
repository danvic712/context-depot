using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Shared.Safety;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;

namespace ContextDepot.Application.Tests.AgentSessions;

/// <summary>Replay fixed extraction, verification and recall results without external providers.</summary>
public sealed class CaptureOptimizationTests
{
    private static readonly ExtractionPlanValidator Validator = new(new HighConfidenceSecretDetector());
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private const string Hours = "ContextDepot 的捕获事件保留 24 小时。";
    private const string Day = "ContextDepot 的捕获事件保留 1 天。";
    private const string Limit = "ContextDepot 的捕获每轮最多提取 3 条知识。";
    private const string RetentionKey = "contextdepot.capture.retention";
    private const string LimitKey = "contextdepot.capture.limit";

    private static ValidatedMemoryCandidate Fact(int index, string text, string key = RetentionKey, string? quote = null) =>
        new(index, "fact", key, text, [new(0, (quote ?? text).Length, quote ?? text)]);

    private static ContextItem Item(string text, string key) =>
        new(Guid.NewGuid(), Guid.Empty, ContextKind.Fact, key, null, text, Now);

    private static CaptureCandidateOutcome[] Decide(ValidatedMemoryCandidate[] candidates,
        Func<ValidatedMemoryCandidate, string>? verdict = null,
        Func<ValidatedMemoryCandidate, CaptureCandidateOutcome>? proposed = null, bool allowConversion = true) =>
        CaptureQualityPolicy.Decide(new(ValidatedExtractionPlan.CurrentVersion, candidates),
            candidates.ToDictionary(x => x.Index, x => new PreparedCaptureContext(Item(x.Summary, x.Key))),
            candidates.ToDictionary(x => x.Index, x => proposed?.Invoke(x) ?? new CaptureCandidateOutcome(x.Index, "created")),
            candidates.ToDictionary(x => x.Index, x => verdict?.Invoke(x) ?? "supported"),
            allowConversion);

    [Theory]
    [InlineData("ContextDepot 的检索预算上限为 4096 Token。", "project.rule", "fact")]
    [InlineData("ContextDepot 的检索预算上限为 4096 个词元。", "retrieval.token_budget", "fact")]
    [InlineData("ContextDepot 的推荐列表最多展示 5 条。", "project.rule", "fact")]
    [InlineData("ContextDepot 已决定，如果向量不可用，就退回关键词检索。", "project.rule", "decision")]
    public void E01_E02_E03_Technical_terms_and_confirmed_conditions_reach_review(string text, string key, string kind)
    {
        var plan = Validator.Validate([new(kind, key, Summary: text, Quotes: [text])], text);
        Assert.Equal(text, Assert.Single(plan.Candidates).Summary);
    }

    [Theory]
    [InlineData("我一直偏好深色主题。")]
    [InlineData("我一直偏好深色主题的说法已经过时了。")]
    public void E04_No_literal_preference_can_be_written_without_review(string text)
    {
        var plan = Validator.Validate([new("preference", "user.theme", Summary: text, Quotes: [text])], text);
        var result = CaptureQualityPolicy.Decide(plan,
            new Dictionary<int, PreparedCaptureContext> { [0] = new(Item(text, "user.theme")) },
            new Dictionary<int, CaptureCandidateOutcome> { [0] = new(0, "created") },
            new Dictionary<int, string>());
        Assert.DoesNotContain(result, x => x.Outcome == "created");
    }

    [Theory]
    [InlineData("ContextDepot 建议改成每轮 5 条。")]
    [InlineData("ContextDepot 是否改为每轮 5 条？")]
    [InlineData("如果采用这个方案会怎样？")]
    [InlineData("我一直偏好深色主题的说法已经过时了。")]
    public void E02_E03_E04_Insufficient_verdict_never_creates_a_fact(string text)
    {
        var row = Assert.Single(Decide([Fact(0, text, "project.rule")], _ => "insufficient"));
        Assert.Equal(("rejected", "insufficient_support"), (row.Outcome, row.Reason));
    }

    [Fact]
    public void E05_E06_Unsafe_generated_content_and_wrong_value_do_not_renumber_a_safe_fact()
    {
        var plan = Validator.Validate([
            new("fact", "project.contact", Summary: "Contact: example@example.invalid", Quotes: [Hours]),
            new("fact", LimitKey, Summary: Limit, Quotes: [Limit]),
            new("fact", RetentionKey, Summary: Hours.Replace("24", "48"), Quotes: [Hours])
        ], Hours + Limit);
        Assert.Equal(1, Assert.Single(plan.Candidates).Index);
        Assert.Equal(["safety_rejected", "semantic_mismatch"], plan.Rejected!.Select(x => x.Reason));
    }

    [Theory]
    [InlineData(Hours, RetentionKey, Limit, LimitKey)]
    [InlineData("ContextDepot 后端使用 .NET 10。", "contextdepot.backend.runtime",
        "ContextDepot 前端使用 React 19。", "contextdepot.frontend.runtime")]
    public void R01_Independent_properties_can_coexist_in_one_turn_or_history(string a, string ka, string b, string kb)
    {
        var first = Fact(0, a, ka);
        var second = Fact(1, b, kb);
        Assert.All(Decide([first, second]), row => Assert.Equal("created", row.Outcome));
        Assert.Equal("created", CaptureQualityPolicy.Compare(second, [Item(a, ka)], false, false, false, Now).Outcome);
        Assert.Equal("created", CaptureQualityPolicy.Compare(first, [Item(b, kb)], false, false, false, Now).Outcome);
        Assert.Equal("uncertain_relation", CaptureQualityPolicy.Compare(second, [Item(a, kb)], false, false, false, Now).Reason);
    }

    [Theory]
    [InlineData(Day, RetentionKey, false, true)]
    [InlineData(Day, "other.retention", false, false)]
    [InlineData(Day, RetentionKey, true, false)]
    [InlineData("ContextDepot 的捕获事件保留 1 个自然日。", RetentionKey, false, false)]
    [InlineData("ContextDepot 的捕获事件至少保留 24 小时。", RetentionKey, false, false)]
    [InlineData("ContextDepot 的捕获事件保留 9223372036854775807 天。", RetentionKey, false, false)]
    public void R02_Only_exact_fixed_durations_reuse_the_original(string text, string key, bool degraded, bool reuse)
    {
        var old = Item(Hours, RetentionKey);
        var result = CaptureQualityPolicy.Compare(Fact(0, text, key), [old], false, degraded, false, Now);
        Assert.Equal(reuse ? "reused" : "skipped", result.Outcome);
        Assert.Equal(reuse ? old.Id : (Guid?)null, result.ContextId);
    }

    [Theory]
    [InlineData("ContextDepot 的捕获每轮最多提取 5 条知识。", null, "conflict")]
    [InlineData("ContextDepot 的捕获每轮最多提取 5 条知识。", "ContextDepot 的捕获每轮最多提取的知识从 3 条改为 5 条。", "supersedes")]
    [InlineData("ContextDepot 的捕获每轮最多提取 3 条知识，但批处理除外。", null, "refinement")]
    public void R03_Only_an_explicit_change_supersedes_an_existing_limit(string summary, string? quote, string reason)
    {
        var result = CaptureQualityPolicy.Compare(Fact(0, summary, LimitKey, quote), [Item(Limit, LimitKey)], false, false, false, Now);
        Assert.Equal(("skipped", reason), (result.Outcome, result.Reason));
    }

    [Theory]
    [InlineData("orders 开发环境允许自动部署。", "created", null)]
    [InlineData("orders 生产环境允许自动部署。", "skipped", "conflict")]
    [InlineData("orders 允许自动部署。", "skipped", "uncertain_relation")]
    public void R04_Deployment_scope_must_be_explicit(string summary, string outcome, string? reason)
    {
        var result = CaptureQualityPolicy.Compare(Fact(0, summary, "orders.deploy.policy"),
            [Item("orders 生产环境禁止自动部署。", "orders.deploy.prod")], false, false, false, Now);
        Assert.Equal((outcome, reason), (result.Outcome, result.Reason));
    }

    [Theory]
    [InlineData(false, "conflict")]
    [InlineData(true, "recall_incomplete")]
    public void R06_Equivalent_hit_does_not_hide_conflict_or_truncation(bool truncated, string reason)
    {
        var equivalent = Item(Hours, RetentionKey);
        var conflicting = Item(Hours.Replace("24", "48"), "capture.retention.hours");
        foreach (var old in new[] { new[] { equivalent, conflicting }, new[] { conflicting, equivalent } })
        {
            var result = CaptureQualityPolicy.Compare(Fact(0, Day), old, truncated, false, false, Now);
            Assert.Equal(("skipped", reason), (result.Outcome, result.Reason));
        }
    }

    [Theory]
    [InlineData("012")]
    [InlineData("021")]
    [InlineData("102")]
    [InlineData("120")]
    [InlineData("201")]
    [InlineData("210")]
    public void R07_Conflict_also_blocks_an_equivalent_supported_candidate(string order)
    {
        var values = new[] { "60 秒", "90 秒", "60000 毫秒" };
        var rows = order.Select((digit, i) => Fact(i, $"orders 生产环境请求超时为 {values[digit - '0']}。", "orders.prod.timeout")).ToArray();
        foreach (var mixed in new[] { false, true })
        {
            var results = Decide(rows, x => mixed && order[x.Index] != '2' ? "conflict" : "supported");
            Assert.Equal(3, results.Length);
            Assert.All(results, x => Assert.Equal(("skipped", "conflict"), (x.Outcome, x.Reason)));
        }
    }

    [Fact]
    public void R07_Conflict_keeps_the_unrelated_retry_rule()
    {
        var rows = new[]
        {
            Fact(0, "orders 生产环境请求超时为 60 秒。", "orders.prod.timeout"),
            Fact(1, "orders 生产环境请求超时为 90 秒。", "orders.prod.timeout"),
            Fact(2, "orders 生产环境最多重试 3 次。", "orders.prod.retry")
        };
        var results = Decide(rows, x => x.Index < 2 ? "conflict" : "supported");
        Assert.Equal(["skipped", "skipped", "created"], results.Select(x => x.Outcome));
    }

    [Fact]
    public void R08_Correction_survives_an_independent_recall_hit()
    {
        var next = Fact(0, Hours.Replace("24", "48"), quote: "ContextDepot 的捕获事件保留时间从 24 小时改为 48 小时。");
        var result = CaptureQualityPolicy.Compare(next, [Item(Hours, RetentionKey), Item(Limit, LimitKey)], false, false, false, Now);
        Assert.Equal(("skipped", "supersedes"), (result.Outcome, result.Reason));
    }

    [Fact]
    public void R05_R09_R10_Merge_requires_agreement_on_history_and_keeps_independent_items()
    {
        var rows = new[] { Fact(0, Hours), Fact(1, Day), Fact(2, Limit, LimitKey) };
        var results = Decide(rows);
        Assert.Equal(["created", "reused", "created"], results.Select(x => x.Outcome));
        Assert.Equal("same_turn", results[1].Reason);
        Assert.Equal(results[0].ContextId, results[1].ContextId);
        var ambiguous = Decide(rows[..2], proposed: x => new(x.Index, "reused", Guid.NewGuid()));
        Assert.All(ambiguous, x => Assert.Equal("uncertain_relation", x.Reason));
    }

    [Fact]
    public void R08_Wrong_change_direction_is_rejected_before_any_model_verdict()
    {
        const string source = "ContextDepot 的捕获事件保留时间从 24 小时改为 48 小时。";
        var result = Validator.Validate([new("fact", RetentionKey, Summary: Hours, Quotes: [source])], source);
        Assert.Equal("semantic_mismatch", Assert.Single(result.Rejected!).Reason);
        var next = Fact(0, Hours.Replace("24", "48"), quote: source);
        Assert.Equal("uncertain_relation", CaptureQualityPolicy.Compare(next,
            [Item(Hours, RetentionKey), Item(Hours, "another.key")], false, false, false, Now).Reason);
    }

    [Fact]
    public void R09_R10_Degraded_or_inconsistent_groups_cannot_authorize_review_targets()
    {
        var rows = new[] { Fact(0, Hours), Fact(1, Day) };
        var results = Decide(rows, allowConversion: false);
        Assert.All(results, x => Assert.Equal("uncertain_relation", x.Reason));
        var basis = ContextDepot.Application.Reviews.ReviewPolicy.AttributeCandidates(new(ValidatedExtractionPlan.CurrentVersion, rows), results,
            new Dictionary<int, string>(), rows.ToDictionary(x => x.Index, x =>
                new ContextDepot.Application.Reviews.ReviewBasis(x.Index, "uncertain_relation", null, new() { [Guid.NewGuid()] = "snapshot" }, false)));
        Assert.Equal(2, basis.Count);
        Assert.All(basis, x => Assert.Empty(x.Targets));
        Assert.All(Decide(rows, proposed: x => x.Index == 0 ? new(0, "created") :
            new(1, "skipped", Reason: "recall_incomplete")), x => Assert.Equal("recall_incomplete", x.Reason));
    }

    [Fact]
    public void R07_Review_uses_original_group_and_preserves_incomplete_coverage()
    {
        var rows = new[] { Fact(0, Hours), Fact(1, Hours.Replace("24", "48")), Fact(2, Day) };
        var decisions = Decide(rows, x => x.Index == 2 ? "supported" : "conflict");
        var basis = ContextDepot.Application.Reviews.ReviewPolicy.AttributeCandidates(new(ValidatedExtractionPlan.CurrentVersion, rows), decisions,
            new Dictionary<int, string>(), new Dictionary<int, ContextDepot.Application.Reviews.ReviewBasis> { [2] = new(2, "recall_incomplete", null, [], true) });
        Assert.Equal(3, basis.Count);
        Assert.All(basis, x => Assert.Equal(0, x.Group));
        Assert.True(basis.Single(x => x.Index == 2).Truncated);
    }

    [Theory]
    [InlineData("Bearer synthetic_example")]
    [InlineData("access_token=abc")]
    [InlineData("密码是测试占位值")]
    [InlineData("retrieval.token_budget=4096，token: synthetic")]
    public void E06_Technical_terms_do_not_exempt_credentials(string input) =>
        Assert.False(Validator.CanSend(input));

    [Fact]
    public void U04_Only_the_original_middle_slot_can_write()
    {
        var plan = Validator.Validate([
            new("fact", "bad key", Summary: Hours, Quotes: [Hours]),
            new("fact", LimitKey, Summary: Limit, Quotes: [Limit]),
            new("fact", RetentionKey, Summary: Hours.Replace("24", "48"), Quotes: [Hours])
        ], Hours + Limit);
        var prepared = new Dictionary<int, PreparedCaptureContext> { [1] = new(Item(Limit, LimitKey)) };
        var result = CaptureQualityPolicy.Decide(plan, prepared,
            new Dictionary<int, CaptureCandidateOutcome> { [1] = new(1, "created") },
            new Dictionary<int, string> { [1] = "supported" });
        Assert.Equal([0, 1, 2], result.Select(x => x.Index));
        Assert.Equal(["invalid_evidence", null, "semantic_mismatch"], result.Select(x => x.Reason));
        Assert.Equal(prepared[1].Context.Id, Assert.Single(result, x => x.Outcome == "created").ContextId);
    }

    [Theory]
    [InlineData("apiToken=synthetic_example", false)]
    [InlineData("我的Bearer synthetic_example", false)]
    [InlineData("X-ContextDepot-Key: synthetic_example", false)]
    [InlineData("X-ContextDepot-Key", true)]
    [InlineData("2026-12-21", true)]
    [InlineData("2026-12-21 08:00", true)]
    [InlineData("v1.20.30", true)]
    [InlineData("2026-12-21 13812345678", false)]
    [InlineData("2026-12-21，电话 010-12345678", false)]
    [InlineData("2026-12-211", false)]
    [InlineData("4096 Token", true)]
    [InlineData("accessToken: synthetic_example", false)]
    [InlineData("我的token是synthetic_value", false)]
    [InlineData("{\"accessToken\":\"synthetic_example\"}", false)]
    public void E06_Check_dates_and_assignments_independently(string text, bool expected) =>
        Assert.Equal(expected, Validator.CanSend(text));

    [Theory]
    [InlineData("ContextDepot 的捕获事件保留时间从 24 小时改为 48 小时。", "ContextDepot 的捕获事件保留时间从 48 小时改为 24 小时。")]
    [InlineData("ContextDepot 的捕获每轮最多提取的知识从 3 条改为 5 条。", "ContextDepot 的捕获每轮最多提取的知识从 5 条改为 3 条。")]
    [InlineData("orders 生产环境请求超时从 60 秒改为 90 秒。", "orders 生产环境请求超时从 90 秒改为 60 秒。")]
    [InlineData("生产超时从30秒改为60秒。", "生产超时从60秒改为30秒。")]
    [InlineData("生产超时从30秒改为60秒。", "生产超时为30秒。")]
    [InlineData("Production timeout changed from 30 seconds to 60 seconds.", "Production timeout is 30 seconds.")]
    [InlineData("Production timeout changed from 30 seconds to 60 seconds.", "Production timeout changed from 60 seconds to 30 seconds.")]
    [InlineData("orders 生产环境禁止自动部署。orders 开发环境允许自动部署。", "orders 开发环境禁止自动部署。")]
    [InlineData("ContextDepot 的捕获每轮最多提取 3 条知识。ContextDepot 的检索每轮最多返回 5 条知识。", "ContextDepot 的捕获每轮最多提取 5 条知识。")]
    [InlineData("ContextDepot 的捕获每轮最多提取 3 条知识。ContextDepot 的检索每轮最多返回 5 条知识。", "ContextDepot 的检索每轮最多返回 3 条知识。")]
    [InlineData("orders production deployment is not allowed. billing production deployment is allowed.", "billing production deployment is not allowed.")]
    public void E05_R08_Reject_wrong_direction_or_clause_before_review(string user, string summary)
    {
        var plan = Validator.Validate([new("fact", "project.rule", Summary: summary, Quotes: [user])], user);
        Assert.Equal("semantic_mismatch", Assert.Single(plan.Rejected!).Reason);
        Assert.Empty(plan.Candidates);
        var resumed = Assert.Single(Decide([Fact(0, summary, "project.rule", user)]));
        Assert.Equal(("rejected", "semantic_mismatch"), (resumed.Outcome, resumed.Reason));
    }

    [Theory]
    [InlineData("orders production deployment is not allowed. orders development deployment is allowed.", "orders development deployment is allowed.")]
    [InlineData("orders 生产环境禁止自动部署。orders 开发环境允许自动部署。", "orders 开发环境允许自动部署。")]
    [InlineData("orders 生产环境禁止自动部署。orders 开发环境允许自动部署。", "orders 生产环境禁止自动部署。")]
    [InlineData("ContextDepot 的捕获事件保留时间从 24 小时改为 48 小时。", "ContextDepot 的捕获事件保留 48 小时。")]
    [InlineData("生产超时从30秒改为60秒。", "生产超时为60秒。")]
    [InlineData("Production timeout changed from 30 seconds to 60 seconds.", "Production timeout is 60 seconds.")]
    public void E05_R08_Correct_clause_can_reach_review(string user, string summary)
    {
        var plan = Validator.Validate([new("fact", "project.rule", Summary: summary, Quotes: [user])], user);
        Assert.Equal(summary, Assert.Single(plan.Candidates).Summary);
    }

    [Theory]
    [InlineData("billing", "uncertain_relation", 0)]
    [InlineData("orders", "supersedes", 1)]
    public void R08_Only_a_matching_subject_can_be_an_original_target(string service, string reason, int count)
    {
        const string key = "project.prod.timeout";
        var original = Item("orders 生产环境请求超时为 60 秒。", key);
        var next = Fact(0, $"{service} 生产环境请求超时为 90 秒。", key, $"{service} 生产环境请求超时从 60 秒改为 90 秒。");
        var blockers = new List<ContextItem>();
        var result = CaptureQualityPolicy.Compare(next, [original], false, false, false, Now, blockers);
        Assert.Equal(("skipped", reason), (result.Outcome, result.Reason));
        Assert.Equal(count, blockers.Count);
        Assert.Equal(count == 1 ? original.Id : (Guid?)null, result.Blocker);
    }

    [Fact]
    public void E06_Full_local_key_is_sensitive_but_its_public_prefix_is_safe()
    {
        var prefix = "cdk_" + new string('a', 16);
        var fake = prefix + "." + new string('b', 43);
        Assert.True(Validator.CanSend(prefix));
        Assert.False(Validator.CanSend($"我的密钥 {fake}"));
        Assert.True(new HighConfidenceSecretDetector().Detect(fake).IsSecret);
    }

    [Theory]
    [InlineData("orders 生产环境禁止自动部署。", "billing 生产环境允许自动部署。")]
    [InlineData("orders production deployment is not allowed.", "billing production deployment is allowed.")]
    [InlineData("orders 生产环境禁止自动部署。", "orders 开发环境允许自动部署。")]
    public void Occupied_key_is_not_a_review_target_for_another_service_or_environment(string history, string claim)
    {
        const string key = "project.prod.deploy";
        var blockers = new List<ContextItem>();
        var result = CaptureQualityPolicy.Compare(Fact(0, claim, key), [Item(history, key)], false, false, false, Now, blockers);
        Assert.Equal("uncertain_relation", result.Reason);
        Assert.Null(result.Blocker);
        Assert.Empty(blockers);
    }
}
