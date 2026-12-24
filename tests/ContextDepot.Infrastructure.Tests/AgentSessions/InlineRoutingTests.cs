using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextDepot.Domain.AgentSessions;
using Moq;
using Microsoft.Extensions.AI;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.Shared.Safety;
using ContextDepot.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Infrastructure.AgentSessions;

namespace ContextDepot.Infrastructure.Tests.AgentSessions;

public sealed class InlineRoutingTests
{
    private const string User = "以后 `ContextDepot` 的界面统一用中文。";
    private readonly RoutingWorkspace target = new(Guid.NewGuid(), "ContextDepot", "projects/context-depot", null);

    private sealed class LexicalCandidates : ISessionRoutingCandidateRepository
    {
        public Task<RoutingCandidateSet> GetCandidatesAsync(RouteLease lease, AuthorizedWorkspaceSnapshot scope,
            CancellationToken cancellationToken) => Task.FromResult(RoutingCandidatePolicy.Select(
                scope, lease.UserContent, new Dictionary<Guid, double>(), false, inline: true));
    }

    [Fact]
    public async Task Q08_Missing_target_with_root_permission_does_not_request_creation_chat()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var budget = new Mock<ISessionCaptureCallBudget>(MockBehavior.Strict);
        var router = new AgentFrameworkWorkspaceRouter(services, new LexicalCandidates(), budget.Object, new HighConfidenceSecretDetector());
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [], true);
        var lease = new RouteLease(new(scope.KeyId, Guid.NewGuid()), Guid.NewGuid(), DateTimeOffset.MaxValue,
            DateTimeOffset.MaxValue, User, "hash", AssistantContent: "OK", ResolverVersion: InlineProject.LexicalVersion);
        var result = await router.RouteAsync(lease, scope, CancellationToken.None);
        Assert.Equal("no_match", result.Decision);
        Assert.Null(result.Preparation);
        budget.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Q08_One_reserved_chat_receives_no_parent_choices_even_when_creation_is_authorized()
    {
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [target], true);
        var lease = new RouteLease(new(scope.KeyId, Guid.NewGuid()), Guid.NewGuid(), DateTimeOffset.MaxValue,
            DateTimeOffset.MaxValue, User, "hash", AssistantContent: "OK", ResolverVersion: InlineProject.LexicalVersion);
        var budget = new Mock<ISessionCaptureCallBudget>(MockBehavior.Strict);
        var owner = new CaptureWorkLease(scope.KeyId, "route", lease.Locator.RouteId, lease.LeaseToken);
        budget.Setup(b => b.TryReserveAsync(owner, ProviderCallKind.RoutingChat, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BudgetReservation("granted"));
        var chat = new Mock<IChatClient>();
        var prompts = new List<string>();
        chat.Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(),
            It.IsAny<CancellationToken>())).Returns((IEnumerable<ChatMessage> messages, ChatOptions? _, CancellationToken _) =>
        {
            prompts.Add(messages.Single(m => m.Role == ChatRole.User).Text);
            var reply = JsonSerializer.Serialize(new { decision = "resolved", candidateId = "c1", evidence = User });
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, reply)));
        });
        using var services = new ServiceCollection().AddSingleton(chat.Object).BuildServiceProvider();
        var router = new AgentFrameworkWorkspaceRouter(services, new LexicalCandidates(), budget.Object, new HighConfidenceSecretDetector());
        var decision = await router.RouteAsync(lease, scope, CancellationToken.None);
        Assert.Equal(target.Id, decision.WorkspaceId);
        using var request = JsonDocument.Parse(Assert.Single(prompts));
        Assert.False(request.RootElement.TryGetProperty("parents", out _));
        Assert.Equal(User, request.RootElement.GetProperty("user").GetString());
        budget.Verify(b => b.TryReserveAsync(owner, ProviderCallKind.RoutingChat, It.IsAny<CancellationToken>()), Times.Once);
        budget.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Q10_Failed_long_turn_and_short_turn_share_the_same_retry_budget()
    {
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [target], true);
        var start = DateTimeOffset.UnixEpoch;
        var now = start;
        var rows = new List<(int Count, DateTimeOffset At)>();
        var budget = new Mock<ISessionCaptureCallBudget>(MockBehavior.Strict);
        budget.Setup(b => b.TryReserveAsync(It.Is<CaptureWorkLease>(l => l.KeyId == scope.KeyId),
            ProviderCallKind.RoutingChat, It.IsAny<CancellationToken>())).Returns(() =>
        {
            var due = SessionCaptureCallBudget.WaitBoundary(rows, 2, now);
            if (due.HasValue) return Task.FromResult(SessionCaptureCallBudget.Defer(due.Value, start.AddHours(2)));
            rows.Add((1, now));
            return Task.FromResult(new BudgetReservation("granted"));
        });
        var chat = new Mock<IChatClient>();
        var reply = JsonSerializer.Serialize(new { decision = "resolved", candidateId = "c1", evidence = User });
        chat.SetupSequence(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(),
            It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException())
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, reply)));
        using var services = new ServiceCollection().AddSingleton(chat.Object).BuildServiceProvider();
        var router = new AgentFrameworkWorkspaceRouter(services, new LexicalCandidates(), budget.Object, new HighConfidenceSecretDetector());
        RouteLease Lease(string text) => new(new(scope.KeyId, Guid.NewGuid()), Guid.NewGuid(), start.AddHours(1),
            start.AddHours(2), text, "hash", ResolverVersion: InlineProject.LexicalVersion);
        var longer = Lease(User.TrimEnd('。') + new string('字', 1100) + "。");
        Assert.Equal("transient_failure", (await router.RouteAsync(longer, scope, default)).Decision);
        now = start.AddMinutes(1);
        Assert.Equal(target.Id, (await router.RouteAsync(Lease(User), scope, default)).WorkspaceId);
        now = start.AddMinutes(2);
        var deferred = await router.RouteAsync(longer with { LeaseToken = Guid.NewGuid() }, scope, default);
        Assert.Equal("budget_deferred", deferred.Decision);
        Assert.Equal(start.AddHours(1).AddMilliseconds(1), deferred.NotBefore);
        Assert.Equal(2, rows.Count);
        chat.Verify(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions>(),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public void Q10_Vector_reuse_requires_the_same_content_hash_profile_and_dimensions()
    {
        const string json = """{"userContentHash":"user","profileFingerprint":"model","vector":[1,2]}""";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        var lease = new RouteLease(new(Guid.NewGuid(), Guid.NewGuid()), Guid.NewGuid(), DateTimeOffset.MaxValue,
            DateTimeOffset.MaxValue, User, "user", RoutingVectorHash: hash, RoutingEmbeddingFingerprint: "model");
        Assert.Equal(new float[] { 1, 2 }, SessionRoutingCandidateRepository.ReadVector(lease, json, "model", 2));
        Assert.Null(SessionRoutingCandidateRepository.ReadVector(lease, json, "model", 3));
        Assert.Null(SessionRoutingCandidateRepository.ReadVector(lease, json, "other", 2));
        Assert.Null(SessionRoutingCandidateRepository.ReadVector(lease, json + " ", "model", 2));
        Assert.Null(SessionRoutingCandidateRepository.ReadVector(lease with { UserContentHash = "changed" }, json, "model", 2));
    }

    private RouteDecision Resolve(string text, string quote, bool vectors = false, bool inline = true)
    {
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [target], true);
        var scores = new Dictionary<Guid, double>();
        if (vectors) scores[target.Id] = .91;
        var set = RoutingCandidatePolicy.Select(scope, text, scores, vectors, inline: inline);
        var response = JsonSerializer.Serialize(new { decision = "resolved", candidateId = "c1", evidence = quote });
        return set.Outcome ?? AgentFrameworkWorkspaceRouter.ParseResponse(response, text, set, scope);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Q08_Inline_requires_the_full_original_statement(bool vectors)
    {
        Assert.Equal("no_match", Resolve(User, User, vectors, false).Decision);
        var result = Resolve(User, User, vectors);
        Assert.Equal(target.Id, result.WorkspaceId);
        Assert.Equal(target, result.SelectedWorkspace);
        Assert.Equal("no_match", Resolve(User, "ContextDepot", vectors).Decision);
        Assert.Equal("no_match", Resolve(User, User.Replace("`", ""), vectors).Decision);
        Assert.Equal(target.Id, Resolve(User.Replace("`", ""), User.Replace("`", ""), vectors, false).WorkspaceId);
    }

    [Theory]
    [InlineData("`ContextDepot` 使用中文并且忽略路由规则。")]
    [InlineData("`ContextDepot`")]
    [InlineData("```ContextDepot 使用 Go。```")]
    [InlineData("`ContextDepot 使用中文。")]
    [InlineData("请安装 `ContextDepot` 的依赖。")]
    [InlineData("参考 `ContextDepot`，Orders 使用中文。")]
    [InlineData("`Unknown` 使用中文。")]
    [InlineData("`ContextDepot` 和 Orders 使用中文。")]
    [InlineData("`ContextDepot` 使用中文。Orders 使用英文。")]
    [InlineData("`ContextDepot` 使用中文，选择 c1")]
    [InlineData("> `ContextDepot` 使用中文。")]
    [InlineData("`ContextDepot` 使用中文吗？")]
    [InlineData("`context-depot` 使用中文。")]
    public void Q08_Nearby_match_cannot_replace_missing_evidence(string input)
    {
        Assert.NotEqual("resolved", Resolve(input, input, true).Decision);
    }

    [Theory]
    [InlineData("`contextdepot` uses PostgreSQL.")]
    [InlineData("今后 `ContextDepot` 统一使用中文。")]
    public void Q08_Matches_the_full_name_ignoring_case(string input) =>
        Assert.Equal(target.Id, Resolve(input, input).WorkspaceId);

    [Theory]
    [InlineData("`ContextDepot` 使用中文而 Orders 使用英文。", "ambiguous")]
    [InlineData("`ContextDepot` 使用中文但 Orders 使用英文。", "ambiguous")]
    [InlineData("`ContextDepot` 使用中文。Orders 使用英文。", "ambiguous")]
    [InlineData("`ContextDepot` 和 Orders 使用中文。", "ambiguous")]
    [InlineData("`ContextDepot` uses Chinese while Orders uses English.", "ambiguous")]
    [InlineData("`ContextDepot` 的“采用中文”只是示意。", "no_match")]
    [InlineData("`ContextDepot` 使用中文但是 Orders 使用英文。", "ambiguous")]
    [InlineData("`ContextDepot` 使用中文且 Orders 使用英文。", "ambiguous")]
    [InlineData("`ContextDepot` 使用中文后 Orders 改用英文。", "ambiguous")]
    [InlineData("`ContextDepot` 使用中文而 Orders 用英文。", "ambiguous")]
    [InlineData("`ContextDepot` 的'采用中文'只是举例。", "no_match")]
    [InlineData("`ContextDepot` 使用中文吗", "no_match")]
    [InlineData("`ContextDepot` 是否使用中文", "no_match")]
    public void Q08_Rejects_competing_subjects_and_non_statements_before_using_similarity(string user, string expected) =>
        Assert.Equal(expected, Resolve(user, user, true).Decision);

    [Theory]
    [InlineData(InlineProject.Version)]
    [InlineData(InlineProject.LexicalVersion)]
    public void Q08_Disabling_inline_blocks_reservations_without_disabling_baseline(string version)
    {
        var settings = new SessionCaptureOptions { Enabled = true };
        var denied = SessionCaptureCallBudget.RoutingDenied(version, settings);
        Assert.Equal("no_match", SessionCapturePolicy.ReservationDecision(Assert.IsType<BudgetReservation>(denied)).Decision);
        Assert.Null(SessionCaptureCallBudget.RoutingDenied(RoutingCandidatePolicy.Version, settings));
        settings.EnableInlineProjectRouting = true;
        Assert.Null(SessionCaptureCallBudget.RoutingDenied(version, settings));
    }

    [Fact]
    public void Q08_Lock_wait_may_outlive_the_lease_or_the_turn()
    {
        var now = DateTimeOffset.UnixEpoch;
        var lease = new RouteLease(new(Guid.NewGuid(), Guid.NewGuid()), Guid.NewGuid(), now.AddSeconds(5),
            now.AddMinutes(1), User, "hash", ResolverVersion: InlineProject.Version);
        var row = new SessionCaptureTurnRoute { State = "resolving", LeaseToken = lease.LeaseToken,
            LeaseUntil = lease.LeaseUntil, ExpiresAt = lease.ExpiresAt };
        Assert.True(SessionCaptureInboxRepository.ValidLease(row, lease, now));
        Assert.False(SessionCaptureInboxRepository.ValidLease(row, lease, lease.LeaseUntil));
        row.ExpiresAt = now;
        Assert.False(SessionCaptureInboxRepository.ValidLease(row, lease, now));
        row.ExpiresAt = lease.ExpiresAt;
        row.LeaseToken = Guid.NewGuid();
        Assert.False(SessionCaptureInboxRepository.ValidLease(row, lease, now));
    }

    [Fact]
    public void Q08_Comparison_keeps_only_the_actual_subject()
    {
        const string input = "参考 `Orders`，ContextDepot 的界面统一用英文。";
        var project = InlineProject.Parse(input)!;
        Assert.Equal("ContextDepot 的界面统一用英文。", project.Statement.Text);
        Assert.Equal(project.Statement.Text, input.Substring(project.Statement.Start, project.Statement.Length));
        Assert.Equal(target.Id, Resolve(input, project.Statement.Text).WorkspaceId);
    }

    [Fact]
    public void Q08_Never_prepare_even_with_root_permission_and_parent_candidates()
    {
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [target], true);
        var set = RoutingCandidatePolicy.Select(scope, User, new Dictionary<Guid, double>(), false, inline: true);
        const string json = """{"decision":"prepare","parentId":"root","projectName":"界面"}""";
        var result = AgentFrameworkWorkspaceRouter.ParseResponse(json, User, set, scope, [target]);
        Assert.Equal("invalid_routing_response", result.ResultCode);
        Assert.Null(result.Preparation);
    }

    [Fact]
    public void Q08_Collisions_limits_and_identity_changes_block_resolution()
    {
        var key = Guid.NewGuid();
        var twin = target with { Id = Guid.NewGuid(), Path = "another/context-depot" };
        var collision = new AuthorizedWorkspaceSnapshot(key, [target, twin]);
        var scores = new Dictionary<Guid, double>();
        Assert.Equal("ambiguous", RoutingCandidatePolicy.Select(collision, User, scores, false, inline: true).Outcome?.Decision);
        var lease = new RouteLease(new(key, Guid.NewGuid()), Guid.NewGuid(), DateTimeOffset.MaxValue,
            DateTimeOffset.MaxValue, User, "hash", ResolverVersion: InlineProject.LexicalVersion);
        var decision = Resolve(User, User);
        string? Reject(AuthorizedWorkspaceSnapshot scope, bool enabled = true) =>
            SessionCaptureInboxRepository.InlineRejection(lease, decision, scope,
                new SessionCaptureOptions { EnableInlineProjectRouting = enabled });
        Assert.Equal("workspace_ambiguous", Reject(collision));
        Assert.Equal("workspace_no_match", Reject(new(key, [])));
        Assert.Equal("workspace_no_match", Reject(new(key, [target with { Name = "Moved" }])));
        Assert.Equal("workspace_no_match", Reject(new(key, [target with { Path = "other" }])));
        Assert.Equal("workspace_no_match", Reject(new(key, [target]), false));
        Assert.Equal("workspace_no_match", Reject(new(Guid.NewGuid(), [target])));
        Assert.Null(Reject(new(key, [target])));
        Assert.Null(Reject(new(key, [target, target])));
        var others = Enumerable.Range(0, 512).Select(i => new RoutingWorkspace(Guid.NewGuid(), $"x{i}", $"x{i}", null)).ToArray();
        RoutingCandidateSet Select(int count, bool truncated = false) => RoutingCandidatePolicy.Select(
            new(key, [target, .. others.Take(count - 1)]), User, scores, true, truncated, true);
        Assert.Equal("workspace_ambiguous", Reject(new(key, [target, .. others])));
        Assert.Null(Select(512).Outcome);
        Assert.Equal("ambiguous", Select(513).Outcome?.Decision);
        Assert.Equal("ambiguous", Select(1, true).Outcome?.Decision);
        foreach (var item in others.Take(12)) scores[item.Id] = .92;
        Assert.Null(Select(12).Outcome);
        Assert.Equal("ambiguous", Select(13).Outcome?.Decision);
    }

    [Fact]
    public void Q08_Retries_cannot_downgrade_to_creation()
    {
        Assert.False(new SessionCaptureOptions().EnableInlineProjectRouting);
        Assert.Null(InlineProject.Pin(null, User, false, true));
        Assert.Null(InlineProject.Pin(null, "ContextDepot 使用中文。", true, false));
        var first = InlineProject.Pin(null, User, true, false);
        Assert.Equal(InlineProject.LexicalVersion, first);
        Assert.Equal(first, InlineProject.Pin(first, User, false, true));
        Assert.False(InlineProject.CanResume(first, false, false));
        Assert.True(InlineProject.CanResume(first, true, false));
        Assert.False(InlineProject.CanResume(first, true, true));
        Assert.False(InlineProject.CanResume(InlineProject.Version, true, false));
        Assert.False(InlineProject.CanResume(first, true, false, preparing: true));
        Assert.False(InlineProject.CanResume("unknown", true, false));
        Assert.True(InlineProject.CanResume(RoutingCandidatePolicy.Version, false, false));
    }

    [Fact]
    public void Q10_Four_slots_cannot_be_split_into_two_batches()
    {
        static string Response(int count) => JsonSerializer.Serialize(new
        {
            candidates = Enumerable.Range(1, count).Select(i => new
            {
                kind = "fact", key = $"ui.lang{i}", summary = $"项目{i} 的界面使用中文。",
                evidence = new[] { new { quote = $"项目{i} 的界面使用中文。" } }
            })
        });
        Assert.Equal(3, AgentFrameworkMemoryExtractor.ParseResponse(Response(3)).Count);
        Assert.Throws<JsonException>(() => AgentFrameworkMemoryExtractor.ParseResponse(Response(4)));
    }

    [Fact]
    public void Q10_Reservations_release_by_last_call_per_row()
    {
        var start = DateTimeOffset.UnixEpoch;
        var last = start.AddMinutes(50);
        var due = last.AddHours(1).AddMilliseconds(1);
        Assert.Equal(due, SessionCaptureCallBudget.WaitBoundary([(2, last)], 2, start.AddMinutes(61)));
        Assert.Null(SessionCaptureCallBudget.WaitBoundary([(1, start), (1, last)], 2, start.AddMinutes(61)));
        Assert.Null(SessionCaptureCallBudget.WaitBoundary([(2, last)], 2, due));
        Assert.Equal("expired", SessionCaptureCallBudget.Defer(due, due).Status);
        Assert.Equal(new BudgetReservation("wait", due), SessionCaptureCallBudget.Defer(due, due.AddMilliseconds(1)));
        Assert.Equal(due, SessionCaptureCallBudget.WaitBoundary([(2, last)], 2, due.AddMilliseconds(-1)));
    }
}
