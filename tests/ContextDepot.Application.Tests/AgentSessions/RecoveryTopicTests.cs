using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Shared.Safety;

namespace ContextDepot.Application.Tests.AgentSessions;

/// <summary>Only bounded, locally derived clues can be displayed during assignment.</summary>
public sealed class RecoveryTopicTests
{
    private readonly ExtractionPlanValidator safety = new(new HighConfidenceSecretDetector());
    private readonly RoutingWorkspace target = new(Guid.NewGuid(), "ContextDepot", "memory", null, ["CD"]);

    [Theory]
    [InlineData("QA 示例：导出报告默认按日期降序排列。", "导出报告 · 日期降序排列")]
    [InlineData("QA 示例：测试环境请求超时为 60 秒。", "测试环境请求超时为 60 秒")]
    [InlineData("修复登录页闪烁", "修复 · 登录页闪烁")]
    [InlineData("继续", null)]
    [InlineData("CD 默认使用 alice@example.org", null)]
    [InlineData("CD 默认使用 token=placeholder", null)]
    [InlineData("参考 CD 的设计", null)]
    public void Only_available_workspace_is_not_evidence(string text, string? expected)
    {
        var hint = RecoveryTopic.Describe(text, new(Guid.NewGuid(), [target]), safety);
        Assert.Equal(expected, hint.Topic);
        Assert.Null(hint.Suggested);
    }

    [Fact]
    public void Recommendation_requires_one_exact_non_joint_subject()
    {
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [target]);
        const string user = "CD 的日志默认保留 30 天";
        Assert.Equal(target.Id, RecoveryTopic.Describe(user, scope, safety).Suggested);
        Assert.Null(RecoveryTopic.Describe("CD 和 Other 的日志默认保留 30 天", scope, safety).Suggested);
        Assert.Null(RecoveryTopic.Describe(user, scope with { Workspaces = [target, target with { Id = Guid.NewGuid() }] }, safety).Suggested);
    }

    [Theory]
    [InlineData("上一轮讨论了 CloudPort，现在改为 GreenLeaf 的通知设置。", true)]
    [InlineData("不是 CloudPort 的需求，请给 GreenLeaf 的订单增加筛选。", true)]
    [InlineData("GreenLeaf 的通知不要显示头像。", true)]
    [InlineData("暂时不要给 GreenLeaf 分配这轮记录。", false)]
    [InlineData("请勿将这条记录归入 GreenLeaf。", false)]
    [InlineData("不是 GreenLeaf 的需求，请给其他项目增加筛选。", false)]
    [InlineData("上一轮讨论了 GreenLeaf，现在改为其他项目。", false)]
    [InlineData("上一轮讨论了 CloudPort，现在改为 GreenLeaf 和 CD 的通知。", false)]
    [InlineData("不是 CloudPort 的需求，请给“GreenLeaf”增加筛选。", false)]
    public void Only_current_affirmative_subject_can_be_suggested(string user, bool suggest)
    {
        var leaf = new RoutingWorkspace(Guid.NewGuid(), "青叶", "leaf", null, ["GreenLeaf"]);
        var port = new RoutingWorkspace(Guid.NewGuid(), "云港", "port", null, ["CloudPort"]);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [target, leaf, port]);
        var hint = RecoveryTopic.Describe(user, scope, safety);
        Assert.Equal(suggest ? leaf.Id : (Guid?)null, hint.Suggested);
        if (suggest) Assert.DoesNotContain("CloudPort", hint.Topic);
    }
}
