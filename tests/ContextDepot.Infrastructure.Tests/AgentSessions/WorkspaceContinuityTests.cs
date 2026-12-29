using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Infrastructure.AgentSessions;
using Microsoft.Extensions.Configuration;
using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Infrastructure.Tests.AgentSessions;

/// <summary>Offline compatibility, scope and false-assignment regressions.</summary>
public sealed class WorkspaceContinuityTests
{
    private readonly RoutingWorkspace memory = new(Guid.NewGuid(), "ContextDepot", "memory", "session_capture 会话捕获", ["Context Depot"]);
    private readonly RoutingWorkspace trading = new(Guid.NewGuid(), "Portwise", "trades", "交易策略");

    [Theory]
    [InlineData("这个项目默认使用中文。", true)]
    [InlineData("本项目以后日志统一保留 30 天", true)]
    [InlineData("This project must use English.", true)]
    [InlineData("这个项目以后参考 Portwise", false)]
    [InlineData("这个项目以后切换到另一个项目", false)]
    [InlineData("这个项目以后用第二个方案", false)]
    [InlineData("这个项目以后就按上面那个", false)]
    [InlineData("本项目默认用第二个", false)]
    [InlineData("本项目以后要不要统一使用中文", false)]
    [InlineData("This project should use the second one.", false)]
    [InlineData("This project should use that.", false)]
    [InlineData("这个项目默认使用中文吗", false)]
    [InlineData("这个项目默认使用中文还是英文", false)]
    [InlineData("这个项目默认照上次做", false)]
    [InlineData("本项目默认超时多少秒", false)]
    [InlineData("本项目默认使用哪种语言", false)]
    [InlineData("本项目默认请求超时 60 秒", true)]
    [InlineData("继续", false)]
    [InlineData("这个项目", false)]
    [InlineData("这个项目以后默认使用中文吗？", false)]
    [InlineData("改为讨论 Portwise", false)]
    public void Inheritance_is_limited_to_single_subject_preferences(string text, bool expected) =>
        Assert.Equal(expected, WorkspaceContinuity.Inherits(text, new(Guid.NewGuid(), [memory, trading])));

    [Theory]
    [InlineData("my-session_capture-v2")]
    [InlineData("folder/session_capture")]
    [InlineData("session_capture/index")]
    [InlineData("session_capture.md")]
    public void Project_description_must_own_the_whole_identifier(string description)
    {
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [memory with { Description = description }]);
        Assert.Null(WorkspaceContinuity.ClarifiedTarget("上一轮的 session_capture 属于 ContextDepot。", scope));
    }

    [Theory]
    [InlineData("session_capture 默认超时多少秒")]
    [InlineData("session_capture 默认照上次做")]
    [InlineData("session_capture 默认使用中文还是英文")]
    public void Clarification_cannot_turn_a_question_or_reference_into_a_fact(string original)
    {
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [memory, trading]);
        Assert.False(WorkspaceContinuity.SupportsRecovery(original, "session_capture", scope));
    }

    [Fact]
    public void Later_clarification_must_name_the_original_unique_term_and_owner()
    {
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [memory, trading]);
        const string clarification = "上一轮的 session_capture 属于 ContextDepot。";
        var result = WorkspaceContinuity.ClarifiedTarget(clarification, scope);
        Assert.Equal(memory.Id, result?.Target);
        Assert.True(WorkspaceContinuity.SupportsRecovery("session_capture 默认超时 60 秒。", result!.Value.Term, scope));
        Assert.False(WorkspaceContinuity.SupportsRecovery("session_capture_more 默认超时 60 秒。", result.Value.Term, scope));
        Assert.False(WorkspaceContinuity.SupportsRecovery("session_capture 参考 Portwise", result.Value.Term, scope));
        Assert.False(WorkspaceContinuity.SupportsRecovery("好的", result.Value.Term, scope));
        Assert.Null(WorkspaceContinuity.ClarifiedTarget("上一轮的 session_capture 属于 Portwise", scope));
        Assert.Null(WorkspaceContinuity.ClarifiedTarget("ContextDepot", scope));
        Assert.Null(WorkspaceContinuity.ClarifiedTarget(clarification, scope with { Workspaces = [memory with { Description = "my_session_capture" }] }));
        Assert.Null(WorkspaceContinuity.ClarifiedTarget(clarification, scope with { Workspaces = [memory, trading with { Description = "session_capture" }] }));
    }

    [Fact]
    public void Recommendation_requires_repetition_across_sessions_and_no_conflicting_selection()
    {
        var a = memory.Id;
        Assert.Null(WorkspaceContinuity.Recommend([]));
        Assert.Null(WorkspaceContinuity.Recommend([("s", a), ("s", a), ("s", a)]));
        Assert.Null(WorkspaceContinuity.Recommend([("s", a), ("t", a)]));
        Assert.Null(WorkspaceContinuity.Recommend([("s", a), ("t", a), ("u", trading.Id)]));
        Assert.Equal(a, WorkspaceContinuity.Recommend([("s", a), ("s", a), ("t", a)]));
    }

    [Fact]
    public void Clarification_preserves_original_decision_budget_and_deadline_and_cannot_rebind()
    {
        var now = DateTimeOffset.UnixEpoch;
        var waiting = new SessionCaptureTurnRoute
        {
            State = "awaiting_workspace", InitialRouting = "workspace_no_match", ResultCode = "workspace_no_match",
            AttemptCount = 2, ConfirmationUntil = now.AddMinutes(5), ExpiresAt = now.AddHours(1)
        };
        Assert.Throws<ContextDepotApplicationException>(() =>
            WorkspaceRecoveryPolicy.Bind(waiting, trading.Id, "clarified", now.AddMinutes(5)));
        WorkspaceRecoveryPolicy.Bind(waiting, memory.Id, "clarified", now);
        Assert.Throws<ContextDepotApplicationException>(() =>
            WorkspaceRecoveryPolicy.Bind(waiting, trading.Id, "clarified", now));
        Assert.Equal(memory.Id, waiting.WorkspaceId);
        Assert.Equal("resolved", waiting.State);
        Assert.Equal("workspace_no_match", waiting.InitialRouting);
        Assert.Null(waiting.ResultCode);
        Assert.Equal(2, waiting.AttemptCount);
        Assert.Equal(now.AddMinutes(5), waiting.ConfirmationUntil);
    }

    [Fact]
    public void Native_signed_fixture_binds_original_messages_key_host_and_expiration()
    {
        const string host = "11111111111111111111111111111111";
        var prefix = "CaptureHosts:" + host + ":";
        var key = Guid.NewGuid();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            [prefix + "KeyId"] = key.ToString(), [prefix + "Secret"] = new string('2', 64)
        }).Build().GetSection("CaptureHosts").Get<Dictionary<string, CaptureHostRegistration>>()!;
        var now = DateTimeOffset.FromUnixTimeSeconds(1800000000);
        var header = $"v1.{host}.1800000000.{new string('A',64)}.{new string('B',64)}.-.5C5CC67A44E09124DC95FF30C5D0D2D7C91923398C35CD9A269D90539B83A876";
        var user = new SessionCaptureInboxEvent { Phase="user", Agent="pi", AccessKeyId=key, ClientSessionId="S", TurnId="T",
            ContentHash=CaptureHostProof.Digest("这个项目默认使用中文") };
        var response = new SessionCaptureInboxEvent { Phase="assistant", ContentHash=CaptureHostProof.Digest("ok") };
        var pair = new AuthorizedCaptureEnvelope([user,response],false,now.AddHours(1),"E");
        Assert.Equal("3DC9E8C584DB3275133954CE831B0A3B6191F31C620E9473A7AE7AF9DB568CF9",
            CaptureHostProof.Verify(header,configuration,pair,now)?.Revision);
        var proof = Assert.IsType<CaptureHostProof>(CaptureHostProof.Verify(header, configuration, pair, now));
        var child = proof with { Parent = proof.Revision };
        Assert.Equal(proof.Node, child.ParentNode);
        Assert.NotEqual(proof.Node, (child with { Branch = new string('C', 64) }).ParentNode);
        Assert.Null(CaptureHostProof.Verify(header,configuration,pair,now.AddSeconds(31)));
        Assert.Null(CaptureHostProof.Verify(header,configuration,pair with { SourceEventId="other" },now));
        Assert.Null(CaptureHostProof.Verify(header.Replace(".-.", "." + new string('A',64) + "."),configuration,pair,now));
        user.AccessKeyId=Guid.NewGuid();
        Assert.Null(CaptureHostProof.Verify(header,configuration,pair,now));
        user.AccessKeyId=key;
        configuration[host].Secret = "incorrect";
        Assert.Null(CaptureHostProof.Verify(header, configuration, pair, now));
        configuration[host].Secret = new string('2', 64);
        response.ContentHash=CaptureHostProof.Digest("edited");
        Assert.Null(CaptureHostProof.Verify(header,configuration,pair,now));
    }
}
