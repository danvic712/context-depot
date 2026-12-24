using System.Text.Json;
using ContextDepot.Application.AgentSessions.Contracts;
using Moq;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.Shared.Safety;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Infrastructure.AgentSessions;
using Microsoft.AspNetCore.DataProtection;

namespace ContextDepot.Infrastructure.Tests.AgentSessions;

public sealed class MemoryExtractorTests
{
    private readonly ExtractionPlanValidator expanded = new(new HighConfidenceSecretDetector(), new()
    {
        EnableShortSummaries = true, EnableDecisionReview = true, EnableQuoteRecovery = true, EnableEvidenceIds = true
    });

    [Theory]
    [InlineData("preference", "我偏好中文。", "我偏好中文", true)]
    [InlineData("preference", "我偏好中文。", " 我偏好中文。 ", true)]
    [InlineData("decision", "ContextDepot 今后统一使用中文。", "ContextDepot 今后统一使用中文。", true)]
    [InlineData("decision", "考虑统一用中文。", "考虑统一用中文。", false)]
    [InlineData("decision", "还没决定。", "还没决定。", false)]
    [InlineData("decision", "统一用中文吗？", "统一用中文", false)]
    [InlineData("fact", "禁止自动部署。", "自动部署。", false)]
    [InlineData("fact", "版本为 1.2.3。", "版本为 1.2", false)]
    [InlineData("fact", "启用缓存。\\n启用缓存", "启用缓存。", false)]
    [InlineData("fact", "启用缓存", "启用缓存。", false)]
    [InlineData("fact", "？", "？", false)]
    public void Q02_to_Q04_Resolve_only_unique_user_statements(string kind, string raw, string quote, bool valid)
    {
        var user = "😀\n" + raw.Replace("\\n", "\n");
        var plan = expanded.Validate([new(kind, "user.preference", Summary: raw, Quotes: [quote])], user);
        Assert.Equal(valid, plan.Candidates.Count == 1);
        if (valid)
        {
            Assert.Equal(new EvidenceFragment(3, raw.Length, raw), Assert.Single(plan.Candidates[0].Evidence));
            Assert.True(expanded.MatchesSource(plan, user));
        }
    }

    [Fact]
    public void A_question_stays_a_question_when_the_quote_includes_the_next_instruction()
    {
        var validator = new ExtractionPlanValidator(new HighConfidenceSecretDetector(), new() { EnableDecisionReview = true });
        const string user = "ContextDepot 今后统一使用中文吗？请评估。";
        var plan = validator.Validate([new("decision", "ui.lang", Summary: "ContextDepot 今后统一使用中文。", Quotes: [user])], user);
        Assert.Equal("invalid_evidence", Assert.Single(plan.Rejected!).Reason);
    }

    [Fact]
    public void A_negated_exception_with_a_shared_suffix_is_not_a_duplicate()
    {
        const string user = "允许自动部署。生产环境不允许自动部署。";
        var validator = new ExtractionPlanValidator(new HighConfidenceSecretDetector());
        var plan = validator.Validate([new("fact", "deploy.policy", Summary: user, Quotes: [user])], user);
        Assert.Equal(user, Assert.Single(Assert.Single(plan.Candidates).Evidence).Text);
    }

    [Fact]
    public void Short_statements_cannot_hide_duplicates_in_a_larger_quote()
    {
        var validator = new ExtractionPlanValidator(new HighConfidenceSecretDetector(), new() { EnableShortSummaries = true });
        const string text = "我偏好中文。我偏好中文。";
        var plan = validator.Validate([new("preference", "ui.lang", Summary: "我偏好中文。", Quotes: [text])], text);
        Assert.Equal("invalid_evidence", Assert.Single(plan.Rejected!).Reason);
    }

    [Theory]
    [InlineData("！？")]
    [InlineData("？！")]
    [InlineData("?!")]
    [InlineData("!?")]
    [InlineData("。？")]
    [InlineData("。。")]
    public void Terminal_punctuation_stays_attached_to_the_original_sentence(string marks)
    {
        const string claim = "已决定 ContextDepot 统一使用中文";
        var user = claim + marks;
        Assert.Equal(user, Assert.Single(CaptureSentences.Split(user)).Text);
        foreach (var rules in new SessionCaptureOptions[]
            { new() { EnableQuoteRecovery = true }, new() { EnableEvidenceIds = true }, new() { EnableDecisionReview = true } })
        {
            var validator = new ExtractionPlanValidator(new HighConfidenceSecretDetector(), rules);
            foreach (var quote in new[] { claim, user[..^1], user })
            {
                var plan = validator.Validate([new("decision", "ui.lang", Summary: claim, Quotes: [quote])], user);
                if (quote == user && marks == "。。") Assert.Single(plan.Candidates);
                else Assert.Equal("invalid_evidence", Assert.Single(plan.Rejected!).Reason);
            }
        }
    }

    [Theory]
    [InlineData("[2]")]
    [InlineData("[-1]")]
    [InlineData("[0,0]")]
    [InlineData("[1,0]")]
    [InlineData("[1],\"evidence\":[]")]
    public void Q05_Bad_indices_do_not_displace_the_valid_slot(string ids)
    {
        const string user = "orders 开发环境允许自动部署。orders 生产环境禁止自动部署。";
        var input = $$"""
            {"candidates":[
              {"kind":"fact","key":"a","summary":"bad","evidenceIds":{{ids}}},
              {"kind":"fact","key":"b","summary":"orders 生产环境禁止自动部署。","evidenceIds":[1]}]}
            """;
        var plan = expanded.Validate(AgentFrameworkMemoryExtractor.ParseResponse(input, CaptureSentences.Split(user)), user);
        Assert.Equal(0, Assert.Single(plan.Rejected!).Index);
        var item = Assert.Single(plan.Candidates);
        Assert.Equal(1, item.Index);
        Assert.Equal(new EvidenceFragment(18, 18, user[18..]), Assert.Single(item.Evidence));
        Assert.True(expanded.MatchesSource(plan, user));
        Assert.Throws<JsonException>(() => AgentFrameworkMemoryExtractor.ParseResponse(input));
    }

    [Fact]
    public void Q07_Short_plan_roundtrips_without_weakening_legacy_codecs()
    {
        const string text = "我偏好中文。";
        var plan = expanded.Validate([new("preference", "ui.language", Summary: text, Quotes: [text])], text);
        Assert.Equal(ValidatedExtractionPlan.EvidenceVersion, plan.Version);
        var bytes = CapturePlanCodec.Serialize(plan);
        var restored = CapturePlanCodec.Read(bytes, CapturePlanCodec.Hash(bytes));
        Assert.Equal(text, Assert.Single(restored.Candidates).Summary);
        Assert.True(expanded.MatchesSource(restored, text));
        Assert.False(expanded.MatchesSource(restored, "别的原文。"));
        Assert.Throws<InvalidOperationException>(() =>
            CapturePlanCodec.Serialize(restored with { Version = ValidatedExtractionPlan.CurrentVersion }));
    }

    [Fact]
    public void Q07_Project_checkpoint_retains_hash_slots_and_cached_verdicts()
    {
        const string user = "甲项目使用Go";
        var plan = expanded.Validate([new("fact", "bad", Summary: "?", Quotes: []),
            new("fact", "project.language", Summary: user, Quotes: [user])], user);
        var hash = CapturePlanCodec.Hash(CapturePlanCodec.Serialize(plan));
        var progress = new CaptureProgress
        {
            ProjectPlan = plan, PlanHash = hash, VerificationProfile = "v5", Verdicts = new() { [1] = "supported" }
        };
        var encoded = JsonSerializer.Serialize(progress, CapturePlanCodec.Json);
        var resumed = JsonSerializer.Deserialize<CaptureProgress>(encoded, CapturePlanCodec.Json)!;
        var moved = CapturePlanCodec.Read(CapturePlanCodec.Serialize(resumed.ProjectPlan!), resumed.PlanHash!);
        Assert.Equal(1, Assert.Single(moved.Candidates).Index);
        Assert.Equal(0, Assert.Single(moved.Rejected!).Index);
        Assert.Equal(hash, resumed.PlanHash);
        CaptureVerification.BindProfile(resumed, "v5");
        Assert.Equal("supported", resumed.Verdicts[1]);
        CaptureVerification.BindProfile(resumed, "changed");
        Assert.Empty(resumed.Verdicts);
    }

    [Fact]
    public void Q07_Trial_review_prompt_follows_immutable_plan_version()
    {
        Assert.DoesNotContain("我偏好中文", CaptureVerification.BuildRequest([], "user")[0].Text);
        Assert.Contains("我偏好中文", CaptureVerification.BuildRequest([], "user", new(ValidatedExtractionPlan.EvidenceVersion, []))[0].Text);
    }

    [Theory]
    [InlineData(false, false, false, false, false)]
    [InlineData(true, false, false, false, false)]
    [InlineData(false, true, false, false, false)]
    [InlineData(false, false, true, false, false)]
    [InlineData(false, false, false, true, false)]
    [InlineData(false, false, false, false, true)]
    [InlineData(true, true, true, true, true)]
    public void Trial_prompts_are_independent_and_survive_checkpointing(bool shortText, bool decision, bool recover,
        bool ids, bool independent)
    {
        var options = new SessionCaptureOptions
        {
            EnableShortSummaries = shortText, EnableDecisionReview = decision, EnableQuoteRecovery = recover,
            EnableEvidenceIds = ids, EnableIndependentAttributes = independent
        };
        const string user = "ContextDepot 的界面统一使用中文。";
        var extractor = AgentFrameworkMemoryExtractor.Instructions(options);
        Assert.Equal(ids, extractor.Contains("evidenceIds"));
        var response = ids
            ? """{"candidates":[{"kind":"fact","key":"ui.lang","summary":"ContextDepot 的界面统一使用中文。","evidenceIds":[0]}]}"""
            : """{"candidates":[{"kind":"fact","key":"ui.lang","summary":"ContextDepot 的界面统一使用中文。","evidence":[{"quote":"ContextDepot 的界面统一使用中文。"}]}]}""";
        var candidates = AgentFrameworkMemoryExtractor.ParseResponse(response, ids ? CaptureSentences.Split(user) : null);
        var plan = new ExtractionPlanValidator(new HighConfidenceSecretDetector(), options).Validate(candidates, user);
        Assert.Single(plan.Candidates);
        var encoded = CapturePlanCodec.Serialize(plan);
        var saved = CapturePlanCodec.Read(encoded, CapturePlanCodec.Hash(encoded));
        Assert.Equal(shortText || decision || recover || ids, saved.ReviewHints.HasValue);
        var review = CaptureVerification.BuildRequest(saved.Candidates.ToArray(), user, saved)[0].Text!;
        foreach (var prompt in new[] { extractor, review })
        {
            Assert.Equal(shortText, prompt.Contains("我偏好中文"));
            Assert.Equal(decision, prompt.Contains("今后统一使用中文"));
        }
    }

    [Fact]
    public void Original_v3_bytes_keep_the_combined_prompt_and_invalid_hints_fail_closed()
    {
        var plan = new ValidatedExtractionPlan(ValidatedExtractionPlan.EvidenceVersion, []);
        var encoded = CapturePlanCodec.Serialize(plan);
        Assert.DoesNotContain("reviewHints", encoded);
        var read = CapturePlanCodec.Read(encoded, CapturePlanCodec.Hash(encoded));
        Assert.Contains("今后统一使用中文", CaptureVerification.BuildRequest([], "user", read)[0].Text);
        Assert.Throws<InvalidOperationException>(() => CapturePlanCodec.Serialize(plan with
            { ReviewHints = (ContextDepot.Application.AgentSessions.Enums.CaptureReviewHints)8 }));
    }

    [Fact]
    public void Source_recheck_uses_the_saved_semantic_rules()
    {
        var validator = new ExtractionPlanValidator(new HighConfidenceSecretDetector(), new() { EnableDecisionReview = true });
        const string text = "ContextDepot 今后统一使用中文。";
        var plan = validator.Validate([new("decision", "ui.lang", Summary: text, Quotes: [text])], text);
        Assert.Single(plan.Candidates);
        Assert.True(validator.MatchesSource(plan, text));
        Assert.False(validator.MatchesSource(plan with { ReviewHints = ContextDepot.Application.AgentSessions.Enums.CaptureReviewHints.None }, text));
    }

    [Fact]
    public void Each_trial_can_be_enabled_without_the_other_gates()
    {
        static ValidatedExtractionPlan Check(SessionCaptureOptions options, string kind, string text, string quote)
        {
            var validator = new ExtractionPlanValidator(new HighConfidenceSecretDetector(), options);
            var plan = validator.Validate([new(kind, "ui.language", Summary: text, Quotes: [quote])], text);
            Assert.True(validator.MatchesSource(plan, text));
            return plan;
        }

        const string decision = "ContextDepot 今后统一使用中文。";
        const string shortText = "我偏好中文。";
        Assert.Empty(Check(new(), "preference", shortText, shortText).Candidates);
        Assert.Single(Check(new() { EnableShortSummaries = true }, "preference", shortText, shortText).Candidates);
        Assert.Empty(Check(new() { EnableDecisionReview = true }, "preference", shortText, shortText).Candidates);
        Assert.Single(Check(new() { EnableDecisionReview = true }, "decision", decision, decision).Candidates);
        Assert.Empty(Check(new() { EnableQuoteRecovery = true }, "decision", decision, decision).Candidates);
        const string fact = "ContextDepot 的接口超时为 30 秒。";
        Assert.Single(Check(new() { EnableQuoteRecovery = true }, "fact", fact, fact[..^1]).Candidates);
        Assert.Empty(Check(new() { EnableShortSummaries = true }, "fact", fact, fact[..^1]).Candidates);
    }

    [Fact]
    public async Task Q05_Extraction_format_failure_is_distinct_from_empty_for_both_plan_owners()
    {
        var service = new Mock<IMemoryExtractionService>();
        var metrics = new Mock<ICaptureMetrics>();
        service.SetupSequence(x => x.ExtractAsync("user", "assistant", default))
            .ThrowsAsync(new JsonException()).ReturnsAsync(Array.Empty<MemoryCandidate>());
        Task<ValidatedExtractionPlan?> Extract() => MemoryCaptureProcessor.ExtractPlanAsync(
            service.Object, expanded, "user", "assistant", metrics.Object, default);

        Assert.Null(await Extract());
        var empty = await Extract();
        Assert.NotNull(empty);
        Assert.Empty(empty.Candidates);
        Assert.Empty(empty.Rejected!);
        metrics.Verify(x => x.Observe("extraction", "invalid_response", 0), Times.Once);
    }

    private const string Valid = """{"candidates":[{"kind":"fact","key":"project.database","summary":"用户使用 PostgreSQL 数据库。","evidence":[{"quote":"用户的项目使用 PostgreSQL 数据库。"}]}]}""";

    [Fact]
    public void Provider_schema_contains_summary_and_quotes_not_offsets_or_confidence()
    {
        var candidate = Assert.Single(AgentFrameworkMemoryExtractor.ParseResponse(Valid));
        Assert.Equal("用户使用 PostgreSQL 数据库。", candidate.Summary);
        Assert.Equal("用户的项目使用 PostgreSQL 数据库。", Assert.Single(candidate.Quotes!));
        Assert.Equal("", candidate.Content);
    }

    [Theory]
    [InlineData("{\"candidates\":[],\"candidates\":[]}")]
    [InlineData("{\"candidates\":[],\"workspaceId\":\"override\"}")]
    [InlineData("{\"candidates\":[null]}")]
    [InlineData("{\"candidates\":[{\"kind\":\"fact\",\"key\":\"a\",\"summary\":\"test\",\"summary\":\"other\",\"evidence\":[]}]}")]
    [InlineData("{\"candidates\":[{\"kind\":\"fact\",\"key\":\"a\",\"summary\":\"test\",\"evidence\":[{\"quote\":\"test\",\"start\":0}]}]}")]
    [InlineData("{\"candidates\":[{\"kind\":\"fact\",\"key\":\"a\",\"summary\":\"test\",\"evidence\":[{\"quote\":\"test\",\"quote\":\"other\"}]}]}")]
    public void Extra_or_duplicate_properties_are_rejected(string text) =>
        Assert.Throws<JsonException>(() => AgentFrameworkMemoryExtractor.ParseResponse(text));

    [Fact]
    public void Legacy_provider_schema_is_not_accepted() => Assert.Throws<JsonException>(() =>
        AgentFrameworkMemoryExtractor.ParseResponse("""{"candidates":[{"kind":"fact","key":"a","content":"legacy","evidence":"legacy","confidence":1}]}"""));

    [Fact]
    public void Plan_round_trips_canonically_and_detects_tampering()
    {
        var plan = new ValidatedExtractionPlan(ValidatedExtractionPlan.CurrentVersion,
            [new(0, "fact", "project.database", "用户使用 PostgreSQL 数据库。", [new(0, 4, "原始证据")])]);
        var text = CapturePlanCodec.Serialize(plan);
        var hash = CapturePlanCodec.Hash(text);
        Assert.Equal(text, CapturePlanCodec.Serialize(CapturePlanCodec.Read(text, hash)));
        Assert.Throws<InvalidOperationException>(() => CapturePlanCodec.Read(text + " ", hash));
        Assert.Throws<InvalidOperationException>(() => CapturePlanCodec.Serialize(plan with { Version = "unknown" }));
    }

    [Fact]
    public void Evidence_protection_is_isolated_from_temporary_capture_content()
    {
        var provider = new EphemeralDataProtectionProvider();
        var evidence = new CaptureEvidenceProtector(provider);
        var content = new SessionContentProtector(provider);
        var ciphertext = evidence.Protect("original evidence");
        Assert.Equal("original evidence", evidence.Unprotect(ciphertext));
        Assert.Throws<System.Security.Cryptography.CryptographicException>(() => content.Unprotect(ciphertext));
    }
}
