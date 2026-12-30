using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Infrastructure.AgentSessions;
using ContextDepot.Infrastructure.Repositories;

namespace ContextDepot.Infrastructure.Tests.AgentSessions;

public sealed class WorkspaceRouterTests
{
    [Theory]
    [InlineData("上一轮讨论了 CloudPort，现在改为 GreenLeaf 的通知设置。", "GreenLeaf 的通知设置。")]
    [InlineData("不是 CloudPort 的需求，请给 GreenLeaf 的订单增加筛选。", "GreenLeaf 的订单增加筛选。")]
    public void Correction_requires_verbatim_evidence_from_the_current_project(string user, string current)
    {
        var previous = new RoutingWorkspace(Guid.NewGuid(), "云港", "port", null, ["CloudPort"]);
        var target = new RoutingWorkspace(Guid.NewGuid(), "青叶", "leaf", null, ["GreenLeaf"]);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [previous, target], true);
        var scores = new Dictionary<Guid, double> { [previous.Id] = .99 };
        var set = RoutingCandidatePolicy.Select(scope, user, scores, true);
        Assert.Equal(target.Id, Assert.Single(set.Candidates).Workspace.Id);
        Assert.Equal(current, RoutingEvidence.Topic(user));
        RouteDecision Resolve(string evidence) => AgentFrameworkWorkspaceRouter.ParseResponse(
            System.Text.Json.JsonSerializer.Serialize(new { decision = "resolved", candidateId = "c1", evidence }),
            user, set, scope);
        Assert.Equal(target.Id, Resolve(current).WorkspaceId);
        Assert.Null(Resolve("CloudPort").WorkspaceId);
        Assert.Null(Resolve(user).WorkspaceId);
        Assert.Empty(RoutingCandidatePolicy.Select(scope with { Workspaces = [previous] }, user, scores, true).Candidates);
        Assert.Equal("ambiguous", RoutingCandidatePolicy.Select(scope with
        {
            Workspaces = [previous, target, target with { Id = Guid.NewGuid() }]
        }, user, scores, true).Outcome?.Decision);
    }

    [Theory]
    [InlineData("这轮记录不要分配给 GreenLeaf。")]
    [InlineData("本轮对话，请不要自动分配给 GreenLeaf。")]
    [InlineData("请不要把这次对话分配给 GreenLeaf。")]
    [InlineData("这轮不要分配空间。")]
    [InlineData("暂时不要给 GreenLeaf 分配这轮记录。")]
    [InlineData("这个项目默认不要分配这轮记录。")]
    [InlineData("请勿将这条记录归入 GreenLeaf。")]
    public void Refusal_cannot_use_a_semantic_match_or_inherit_a_parent(string user)
    {
        var workspace = new RoutingWorkspace(Guid.NewGuid(), "青叶", "leaf", null, ["GreenLeaf"]);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [workspace]);
        Assert.True(RoutingEvidence.RefusesAssignment(user));
        Assert.False(WorkspaceContinuity.Inherits(user, scope));
        Assert.Empty(RoutingCandidatePolicy.Select(scope, user,
            new Dictionary<Guid, double> { [workspace.Id] = .99 }, true).Candidates);
    }

    [Fact]
    public void Later_clarification_cannot_override_an_original_refusal()
    {
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(),
            [new(Guid.NewGuid(), "青叶", "leaf", "api_timeout")]);
        Assert.False(WorkspaceContinuity.SupportsRecovery("api_timeout 默认不要分配这轮记录。", "api_timeout", scope));
    }

    [Theory]
    [InlineData("CloudPort 不要给订单分配库存并记录日志。")]
    [InlineData("不要自动分配 CloudPort 的订单。")]
    [InlineData("CloudPort 不要根据操作记录分配订单。")]
    [InlineData("CloudPort 不要分配这条订单。")]
    [InlineData("CloudPort 不要分配这个任务。")]
    [InlineData("CloudPort 禁止分配订单给未激活的用户。")]
    public void Business_assignment_rules_still_have_a_workspace(string user)
    {
        var workspace = new RoutingWorkspace(Guid.NewGuid(), "云港", "port", null, ["CloudPort"]);
        Assert.False(RoutingEvidence.RefusesAssignment(user));
        var set = RoutingCandidatePolicy.Select(new(Guid.NewGuid(), [workspace]), user,
            new Dictionary<Guid, double>(), false);
        Assert.Equal(workspace.Id, Assert.Single(set.Candidates).Workspace.Id);
    }

    [Fact]
    public void Quoted_refusals_and_business_rules_do_not_cancel_capture()
    {
        Assert.False(RoutingEvidence.RefusesAssignment("GreenLeaf 中的示例：“不要给这轮记录分配空间”。"));
        Assert.False(RoutingEvidence.RefusesAssignment("GreenLeaf 的订单不要自动分配给客服。"));
        Assert.True(WorkspaceContinuity.Inherits("这个项目默认不要显示头像。",
            new(Guid.NewGuid(), [new(Guid.NewGuid(), "青叶", "leaf", null)])));
    }

    [Theory]
    [InlineData("wait", "budget_deferred", "budget_deferred")]
    [InlineData("expired", "expired", "skipped_expired")]
    [InlineData("lease_lost", "transient_failure", "lease_lost")]
    public void Budget_outcomes_preserve_wait_deadline(string status, string decision, string code)
    {
        var deadline = DateTimeOffset.UtcNow.AddHours(1);
        var result = SessionCapturePolicy.ReservationDecision(new(status, deadline));
        Assert.Equal(decision, result.Decision);
        Assert.Equal(code, result.ResultCode);
        Assert.Equal(status == "wait" ? deadline : (DateTimeOffset?)null, result.NotBefore);
    }

    [Fact]
    public void Two_explicit_projects_cannot_be_resolved_by_quoting_just_one()
    {
        var first = new RoutingWorkspace(Guid.NewGuid(), "Alpha", "alpha", null);
        var second = new RoutingWorkspace(Guid.NewGuid(), "Beta", "beta", null);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [first, second]);
        var set = new RoutingCandidateSet([new(first, true, true, 0, 0), new(second, true, true, 0, 0)]);
        const string json = """{"decision":"resolved","candidateId":"c1","evidence":"Alpha"}""";
        Assert.Equal("ambiguous", AgentFrameworkWorkspaceRouter.ParseResponse(json, "Alpha and Beta both use UTC.", set, scope).Decision);
    }

    [Fact]
    public void Neither_similarity_nor_an_example_can_replace_a_missing_target()
    {
        var beta = new RoutingWorkspace(Guid.NewGuid(), "Beta", "beta", null);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [beta]);
        foreach (var user in new[] { "Alpha 使用 PostgreSQL。", "Alpha 使用 PostgreSQL，例如 Beta 的做法。" })
        {
            var set = RoutingCandidatePolicy.Select(scope, user, new Dictionary<Guid, double> { [beta.Id] = .91 }, true);
            var quote = user.Contains("Beta") ? "Beta" : user;
            var json = $$"""{"decision":"resolved","candidateId":"c1","evidence":"{{quote}}"}""";
            Assert.Equal("no_match", AgentFrameworkWorkspaceRouter.ParseResponse(json, user, set, scope).Decision);
        }
    }

    [Fact]
    public void Project_creation_rejects_a_second_topic()
    {
        var beta = new RoutingWorkspace(Guid.NewGuid(), "Beta", "beta", null);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [beta], true);
        const string user = "Alpha 和 Beta 都使用 UTC。";
        var set = RoutingCandidatePolicy.Select(scope, user, new Dictionary<Guid, double>(), false);
        const string json = """{"decision":"prepare","parentId":"root","projectName":"Alpha"}""";
        Assert.Equal("ambiguous", AgentFrameworkWorkspaceRouter.ParseResponse(json, user, set, scope, [beta]).Decision);
    }

    [Fact]
    public void Selection_requires_current_authorization_and_actual_support()
    {
        var workspace = new RoutingWorkspace(Guid.NewGuid(), "photos", "photos", null);
        var authorized = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [workspace]);
        var json = "{\"decision\":\"resolved\",\"candidateId\":\"c1\",\"evidence\":\"photos\"}";
        var supported = new RoutingCandidateSet([new(workspace, true, false, 0, 0)]);
        Assert.Equal("permanent_failure", AgentFrameworkWorkspaceRouter.ParseResponse(json, "photos", supported,
            authorized with { Workspaces = [] }).Decision);
        var unsupported = new RoutingCandidateSet([new(workspace, false, false, 1, .81)]);
        Assert.Equal("permanent_failure", AgentFrameworkWorkspaceRouter.ParseResponse(json, "photos", unsupported, authorized).Decision);
        Assert.Equal("permanent_failure", AgentFrameworkWorkspaceRouter.ParseResponse(new string(' ', 8193), "photos", supported, authorized).Decision);
    }

    [Theory]
    [InlineData("{\"decision\":\"resolved\",\"candidateId\":\"c1\",\"evidence\":\"photos\"}", "resolved")]
    [InlineData("{\"decision\":\"no_match\"}", "no_match")]
    [InlineData("{\"decision\":\"ambiguous\"}", "ambiguous")]
    [InlineData("{\"decision\":\"no_match\",\"evidence\":\"photos\"}", "permanent_failure")]
    [InlineData("{\"decision\":\"no_match\",\"decision\":\"no_match\"}", "permanent_failure")]
    [InlineData("{\"decision\":\"resolved\",\"candidateId\":\"c2\",\"evidence\":\"photos\"}", "permanent_failure")]
    [InlineData("{\"decision\":\"resolved\",\"candidateId\":\"c1\",\"evidence\":\"invented\"}", "permanent_failure")]
    [InlineData("{\"decision\":\"no_match\",\"confidence\":1}", "permanent_failure")]
    [InlineData("[]", "permanent_failure")]
    public void Strict_response_contract(string json, string expected)
    {
        var workspace = new RoutingWorkspace(Guid.NewGuid(), "photos", "photos", null);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [workspace]);
        var set = new RoutingCandidateSet([new(workspace, false, true, 0, 0)]);
        Assert.Equal(expected, AgentFrameworkWorkspaceRouter.ParseResponse(json, "I use photos", set, scope).Decision);
    }

    [Theory]
    [InlineData("p1", "SampleProject", true, "prepare")]
    [InlineData("p1", "SampleProject", false, "permanent_failure")]
    [InlineData("p2", "SampleProject", true, "permanent_failure")]
    [InlineData("p1", "InventedProject", true, "permanent_failure")]
    [InlineData("p1", "Sample", true, "permanent_failure")]
    public void Preparation_requires_an_allowed_parent_and_a_project_name_from_the_user(string parentId,
        string name, bool allowPreparation, string expected)
    {
        var parent = new RoutingWorkspace(Guid.NewGuid(), "Development", "development", null);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [parent]);
        var json = $$"""{"decision":"prepare","parentId":"{{parentId}}","projectName":"{{name}}"}""";
        var outcome = AgentFrameworkWorkspaceRouter.ParseResponse(json, "SampleProject uses PostgreSQL.",
            new([]), scope, allowPreparation ? [parent] : null);
        Assert.Equal(expected, outcome.Decision);
        if (expected == "prepare") Assert.Equal(new WorkspacePreparation(parent.Id, name), outcome.Preparation);
    }

    [Theory]
    [InlineData(true, true, "prepare")]
    [InlineData(false, true, "permanent_failure")]
    [InlineData(true, false, "permanent_failure")]
    public void Root_preparation_requires_the_creation_capability(bool canCreateRoot, bool allowPreparation, string expected)
    {
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [], canCreateRoot);
        const string json = """{"decision":"prepare","parentId":"root","projectName":"SampleProject"}""";
        var outcome = AgentFrameworkWorkspaceRouter.ParseResponse(json, "SampleProject uses PostgreSQL.",
            new([]), scope, allowPreparation ? [] : null);
        Assert.Equal(expected, outcome.Decision);
        if (expected == "prepare") Assert.Equal(new WorkspacePreparation(null, "SampleProject"), outcome.Preparation);
    }
}
