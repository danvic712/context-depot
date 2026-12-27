using System.Text.Json;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Infrastructure.AgentSessions;
using ContextDepot.Infrastructure.Repositories;

namespace ContextDepot.Infrastructure.Tests.AgentSessions;

public sealed class CaptureVerificationTests
{
    [Theory]
    [InlineData("hash", "old", false)]
    [InlineData(null, "current", false)]
    [InlineData("hash", "current", true)]
    public void U01_Only_bound_current_verdicts_resume(string? hash, string profile, bool reuse)
    {
        var progress = new CaptureProgress
        {
            VerifiedAt = DateTimeOffset.UnixEpoch, PlanHash = hash, VerificationProfile = profile, Verdicts = { [1] = "supported" }, VectorSlots = [1]
        };
        CaptureVerification.BindProfile(progress, "current");
        Assert.Equal(reuse, progress.Verdicts.ContainsKey(1));
        Assert.Equal(reuse, progress.VerifiedAt.HasValue);
        Assert.Equal(hash, progress.PlanHash);
        Assert.Equal(1, Assert.Single(progress.VectorSlots));
    }

    [Fact]
    public void Only_unambiguous_indices_are_checkpointed()
    {
        const string json = """{"results":[{"index":1,"verdict":"supported"},{"index":0,"verdict":"supported"},{"index":1,"verdict":"contradicted"}]}""";
        var item = Assert.Single(CaptureVerification.Parse(json, [0, 1, 2]));
        Assert.Equal(0, item.Key);
        Assert.Equal("supported", item.Value);
        Assert.Empty(CaptureVerification.Parse(json, [0]));
        Assert.Empty(CaptureVerification.Parse("""{"results":[{"index":0,"verdict":"true"}]}""", [0]));
        Assert.Empty(CaptureVerification.Parse("not JSON", [1]));
    }

    [Fact]
    public void A_one_sided_conflict_must_not_leave_the_peer_approved()
    {
        var progress = new CaptureProgress();
        Assert.False(CaptureVerification.Checkpoint(progress, new() { [0] = "supported" }, 2));
        Assert.False(CaptureVerification.Checkpoint(progress, new() { [1] = "conflict" }, 1));
        Assert.Empty(progress.Verdicts);
        var paired = CaptureVerification.Parse(
            """{"results":[{"index":0,"verdict":"conflict"},{"index":1,"verdict":"conflict"}]}""", [0, 1]);
        Assert.True(CaptureVerification.Checkpoint(progress, paired, 2));
        Assert.All(progress.Verdicts.Values, verdict => Assert.Equal("conflict", verdict));
    }

    [Fact]
    public void Legacy_plan_remains_byte_identical_and_new_plan_keeps_rejected_slots()
    {
        const string old = """{"version":"capture-summary-v1","candidates":[]}""";
        Assert.Equal(old, CapturePlanCodec.Serialize(CapturePlanCodec.Read(old, CapturePlanCodec.Hash(old))));
        var plan = new ValidatedExtractionPlan(ValidatedExtractionPlan.CurrentVersion,
            [new(1, "fact", "project.rule", "Use UTC time.", [new(0, 13, "Use UTC time.")])],
            [new(0, "rejected", "invalid_evidence")]);
        var text = CapturePlanCodec.Serialize(plan);
        Assert.Equal(1, Assert.Single(CapturePlanCodec.Read(text, CapturePlanCodec.Hash(text)).Candidates).Index);
        Assert.Throws<InvalidOperationException>(() => CapturePlanCodec.Serialize(plan with { Rejected = [] }));
    }

    [Fact]
    public void Public_receipt_does_not_leak_prior_ids()
    {
        var prior = Guid.CreateVersion7();
        var json = JsonSerializer.Serialize(new CaptureCandidateOutcome[] { new(1,"reused",prior),
            new(0,"skipped",Reason:"conflict") }, CapturePlanCodec.Json);
        var results = SessionCaptureStatusRepository.PublicResults(json);
        Assert.Equal("conflict", results[0].Reason);
        Assert.DoesNotContain(prior.ToString(), JsonSerializer.Serialize(results));
    }

    [Fact]
    public void Verification_checks_the_main_request_language_independently_of_quoted_text()
    {
        const string user = "请记住以下偏好。I always prefer dark mode.";
        const string quote = "I always prefer dark mode.";
        var request = CaptureVerification.BuildRequest([new(1, "preference", "user.theme", quote,
            [new(user.IndexOf(quote, StringComparison.Ordinal), quote.Length, quote)])], user);
        Assert.Contains("main language of the user", request[0].Text);
        Assert.Contains("wrong-language summary insufficient", request[0].Text);
        using var input = JsonDocument.Parse(request[1].Text);
        Assert.Equal(user, input.RootElement.GetProperty("user").GetString());
        Assert.Equal(1, input.RootElement.GetProperty("candidates")[0].GetProperty("index").GetInt32());
    }
}
