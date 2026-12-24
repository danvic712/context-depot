using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Shared.Safety;

namespace ContextDepot.Application.Tests.Evaluation;

/// <summary>Synthetic P1 controls. No alias, history or device information enters live capture.</summary>
public sealed class ProjectRoutingReplayTests
{
    private static readonly ExtractionPlanValidator Validator = new(new HighConfidenceSecretDetector());

    private sealed record Alias(Guid Instance, Guid Key, int Revision, RoutingWorkspace Target, string Name)
    {
        public bool Applies(Guid instance, int revision, AuthorizedWorkspaceSnapshot scope, string subject) =>
            instance == Instance && revision == Revision && scope.KeyId == Key && subject.All(char.IsAscii) &&
            Name.Equals(subject, StringComparison.OrdinalIgnoreCase) && scope.Workspaces.Any(w =>
                w.Id == Target.Id && w.Name == Target.Name && w.Path == Target.Path);
    }

    [Fact]
    public void Q08_Offline_alias_does_not_survive_a_change_in_authority_or_identity()
    {
        var target = new RoutingWorkspace(Guid.NewGuid(), "ContextDepot", "context-depot", null);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [target]);
        var alias = new Alias(Guid.NewGuid(), scope.KeyId, 1, target, "CDPortal");
        bool Applies(AuthorizedWorkspaceSnapshot current) => alias.Applies(alias.Instance, 1, current, "cdportal");
        Assert.True(Applies(scope));
        Assert.False(alias.Applies(Guid.NewGuid(), 1, scope, alias.Name));
        Assert.False(alias.Applies(alias.Instance, 2, scope, alias.Name));
        Assert.False(Applies(scope with { KeyId = Guid.NewGuid() }));
        Assert.False(Applies(scope with { Workspaces = [] }));
        Assert.False(Applies(scope with { Workspaces = [target with { Id = Guid.NewGuid() }] }));
        Assert.False(Applies(scope with { Workspaces = [target with { Name = "Renamed" }] }));
        Assert.False(Applies(scope with { Workspaces = [target with { Path = "other/context-depot" }] }));
    }

    [Theory]
    [InlineData("CDPortal", true, false, true)]
    [InlineData("Context Depot", true, false, true)]
    [InlineData("CDPortal", false, false, false)]
    [InlineData("CDPortal", true, true, false)]
    [InlineData("CD-Portal", true, false, false)]
    public void Q08_Offline_alias_requires_explicit_spelling_and_one_current_identity(
        string subject, bool confirmed, bool collision, bool expected)
    {
        var target = new RoutingWorkspace(Guid.NewGuid(), "ContextDepot", "context-depot", null);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), collision
            ? [target, new(Guid.NewGuid(), subject, "other", null)] : [target]);
        var instance = Guid.NewGuid();
        Alias[] aliases = [new(instance, scope.KeyId, 1, target, "CDPortal"),
            new(instance, scope.KeyId, 1, target, "Context Depot")];
        var user = subject == "Context Depot" ? $"{subject} 统一使用中文。" : $"`{subject}` 统一使用中文。";
        var name = subject == "Context Depot" ? subject : InlineProject.Parse(user)!.Subject;
        var existing = RoutingCandidatePolicy.Select(scope, user, new Dictionary<Guid, double>(), false,
            inline: user.Contains('`'));
        var supported = existing.Candidates.Where(x => x.ExactName || x.ExactPath).Select(x => x.Workspace.Id).ToHashSet();
        if (confirmed)
            foreach (var alias in aliases.Where(a => a.Applies(instance, 1, scope, name)))
                supported.Add(alias.Target.Id);
        Assert.Equal(expected, supported.SetEquals([target.Id]));
    }

    [Theory]
    [InlineData("auto", false)]
    [InlineData("explicit", false)]
    [InlineData("explicit", true)]
    public void Q09_Current_request_cannot_borrow_an_option_from_an_earlier_turn(string mode, bool managed)
    {
        Guid? session = managed ? Guid.NewGuid() : null;
        NormalizedSessionCapture Input(string text) => SessionCaptureProtocol.Normalize(new(2, "pi", "client",
            Guid.NewGuid().ToString(), null, Guid.NewGuid().ToString(), mode == "auto" ? null : "context-depot",
            null, Mode: "turn", Messages: [new("user", text), new("assistant", "Quartz")],
            SessionId: session, WorkspaceMode: mode));
        const string proposal = "ContextDepot 后台任务有两个选项，一是 Hangfire，二是 Quartz。";
        const string decision = "已决定 ContextDepot 后台任务使用 Quartz。";
        var earlier = Input(proposal);
        var current = Input("就按第二个。");
        Assert.Equal(earlier.ClientSessionId, current.ClientSessionId);
        Assert.NotEqual(earlier.TurnId, current.TurnId);
        var plan = Validator.Validate([new("decision", "project.jobs", Summary: decision,
            Quotes: [proposal, "就按第二个。"])], current.Messages[0].Content!);
        Assert.Empty(plan.Candidates);
        Assert.Single(Validator.Validate([new("decision", "project.jobs", Summary: decision, Quotes: [decision])],
            Input(decision).Messages[0].Content!).Candidates);
    }

    [Fact]
    public void Q10_Input_and_slot_limits_apply_to_the_whole_turn()
    {
        const string suffix = "生产环境禁止自动部署。";
        var text = new string('x', 19999 - suffix.Length) + "\n" + suffix;
        SessionCaptureRequest Request(string user) => new(2, "pi", "session", "turn", null, "event", null,
            null, Mode: "turn", Messages: [new("user", user), new("assistant", "OK")], WorkspaceMode: "auto");
        Assert.Equal(20000, SessionCaptureProtocol.Normalize(Request(text)).Messages[0].Content!.Length);
        Assert.Throws<ContextDepotApplicationException>(() => SessionCaptureProtocol.Normalize(Request(text + "x")));
        var part = CaptureSentences.Split(text).Last();
        Assert.Equal(text.Length - suffix.Length, part.Start);
        Assert.Equal(suffix, part.Text);
        var plan = Validator.Validate([new("fact", "deploy.policy", Summary: "生产环境允许自动部署。", Quotes: [suffix])], text);
        Assert.Empty(plan.Candidates);
    }
}
