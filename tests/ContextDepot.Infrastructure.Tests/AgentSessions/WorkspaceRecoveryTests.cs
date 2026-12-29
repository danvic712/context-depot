using ContextDepot.Application.AgentSessions;
using ContextDepot.Application.AgentSessions.Dtos;
using ContextDepot.Application.AgentSessions.Enums;
using ContextDepot.Application.Settings.Validators;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Domain.AgentSessions;
using ContextDepot.Infrastructure.AgentSessions;
using ContextDepot.Infrastructure.Repositories;

namespace ContextDepot.Infrastructure.Tests.AgentSessions;

/// <summary>Exercise the recovery boundaries without connecting to a live capture store.</summary>
public sealed class WorkspaceRecoveryTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-12-28T10:00:00Z");

    [Fact]
    public void Only_an_intact_pair_can_wait_and_retry_with_a_changed_scope_within_budget()
    {
        var settings = new SessionCaptureOptions
        {
            Enabled = true, EnableWorkspaceRecovery = true, RoutingMaxAttempts = 2
        };
        var route = new SessionCaptureTurnRoute
        {
            State = "resolving", AttemptCount = 1, CreatedAt = Start,
            ConfirmationUntil = Start.AddMinutes(5), ExpiresAt = Start.AddDays(1)
        };
        var user = new SessionCaptureInboxEvent { Phase = "user", EncryptedContent = "test" };
        var assistant = new SessionCaptureInboxEvent { Phase = "assistant", EncryptedContent = "test" };
        var decision = new RouteDecision("no_match", ResultCode: "no_candidates") { ProjectRevision = "old" };

        Assert.False(WorkspaceRecoveryPolicy.TryWait(route, decision, [user, user], settings, Start));
        Assert.False(WorkspaceRecoveryPolicy.TryWait(route, decision with { ResultCode = "workspace_no_match" },
            [user, assistant], settings, Start));
        Assert.True(WorkspaceRecoveryPolicy.TryWait(route, decision, [assistant, user], settings, Start));
        Assert.Equal(WorkspaceRecoveryPolicy.Waiting, route.State);
        Assert.Equal("workspace_no_match", route.InitialRouting);
        Assert.Equal("no_candidates", route.LastErrorCode);
        Assert.False(WorkspaceRecoveryPolicy.CanRetry(route, settings, Start, 1, "old"));
        Assert.False(WorkspaceRecoveryPolicy.CanRetry(route, settings, Start, 513, "new"));
        Assert.False(WorkspaceRecoveryPolicy.CanRetry(route, settings, Start.AddMinutes(5), 1, "new"));
        Assert.True(WorkspaceRecoveryPolicy.CanRetry(route, settings, Start, 1, "new"));
        route.AttemptCount = 2;
        Assert.False(WorkspaceRecoveryPolicy.CanRetry(route, settings, Start, 1, "new"));
    }

    [Fact]
    public void Admission_and_deadlines_cannot_be_extended_by_recovery()
    {
        var settings = new SessionCaptureOptions { EnableWorkspaceRecovery = true, RetentionHours = 48 };
        var route = new SessionCaptureTurnRoute { CreatedAt = Start, ExpiresAt = Start.AddDays(2) };
        Assert.False(WorkspaceRecoveryPolicy.CanWait(route, settings, Start));
        route.ConfirmationUntil = Start.AddHours(6);
        Assert.True(WorkspaceRecoveryPolicy.CanWait(route, settings, Start.AddHours(5)));
        Assert.False(WorkspaceRecoveryPolicy.CanWait(route, settings, Start.AddHours(6)));
        settings.WorkspaceRecoveryHours = 2;
        Assert.Equal(Start.AddHours(2), WorkspaceRecoveryPolicy.Deadline(route, settings));
        route.ExpiresAt = Start.AddHours(1);
        Assert.Equal(route.ExpiresAt, WorkspaceRecoveryPolicy.Deadline(route, settings));
        settings.EnableWorkspaceRecovery = false;
        Assert.False(WorkspaceRecoveryPolicy.CanWait(route, settings, Start));
        settings.EnableWorkspaceRecovery = true;
        route.WorkspaceId = Guid.NewGuid();
        Assert.False(WorkspaceRecoveryPolicy.CanWait(route, settings, Start));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(24, true)]
    [InlineData(25, false)]
    public void Settings_accept_one_bounded_window(int hours, bool valid)
    {
        var validator = new SaveAgentSessionSettingsRequestValidator();
        Assert.Equal(valid, validator.Validate(new Application.Settings.Dtos.SaveAgentSessionSettingsRequest(WorkspaceRecoveryHours: hours)).IsValid);
        Assert.False(validator.Validate(new Application.Settings.Dtos.SaveAgentSessionSettingsRequest(
            WorkspaceRecoveryHours: hours, EnableWorkspaceRecovery: true)).IsValid);
    }

    [Fact]
    public void Lock_wait_cannot_extend_confirmation_or_report_resolved_as_a_skip_code()
    {
        var settings = new SessionCaptureOptions { Enabled = true, EnableWorkspaceRecovery = true, RetentionHours = 24 };
        var route = new SessionCaptureTurnRoute { State = WorkspaceRecoveryPolicy.Waiting,
            InitialRouting = "workspace_no_match", CreatedAt = Start, ExpiresAt = Start.AddDays(1),
            ConfirmationUntil = Start.AddMinutes(5) };
        Assert.Equal("workspace_no_match", WorkspaceRecoveryPolicy.CleanupReason(route, 2));
        WorkspaceRecoveryPolicy.Bind(route, Guid.NewGuid(), "assign", Start.AddMinutes(4));
        Assert.True(WorkspaceRecoveryPolicy.WithinWindow(route, settings, Start.AddMinutes(4)));
        Assert.False(WorkspaceRecoveryPolicy.WithinWindow(route, settings, Start.AddMinutes(5)));
        Assert.Equal("skipped_expired", WorkspaceRecoveryPolicy.CleanupReason(route, 2));
        Assert.Throws<ContextDepotApplicationException>(() => WorkspaceRecoveryPolicy.Retry(route, Start));
        route.InitialRouting = "resolved";
        Assert.Equal("skipped_expired", WorkspaceRecoveryPolicy.CleanupReason(route, 2));
    }

    [Fact]
    public void Ignoring_purges_both_messages_and_cannot_promote()
    {
        var route = new SessionCaptureTurnRoute { State = WorkspaceRecoveryPolicy.Waiting, ResultCode = "workspace_ambiguous",
            EncryptedRoutingVector = "private", EncryptedProgress = "private", AttemptCount = 2 };
        var events = new[] { "user", "assistant" }.Select(x => new SessionCaptureInboxEvent
            { Phase = x, EncryptedContent = "private" }).ToArray();
        Assert.Equal(RouteCompletion.AwaitingWorkspace, SessionCaptureInboxRepository.CommittedOutcome(route, false, false));
        SessionCaptureInboxRepository.Terminate(route, events, Start, "skipped", route.ResultCode);
        Assert.Equal(RouteCompletion.Ambiguous, SessionCaptureInboxRepository.CommittedOutcome(route, false, false));
        Assert.Null(route.EncryptedProgress);
        Assert.Null(route.EncryptedRoutingVector);
        Assert.Equal(2, route.AttemptCount);
        Assert.All(events, e => { Assert.Null(e.EncryptedContent); Assert.Equal(Start, e.ContentPurgedAt); });
    }

    [Theory]
    [InlineData("CD and Other use SQL", "CD")]
    [InlineData("Other and Context Depot use SQL", "Context Depot")]
    [InlineData("projects/memory 与 Other 采用 SQL", "projects/memory")]
    [InlineData("CD和Other采用SQL", "CD")]
    public void Joint_subject_cannot_resolve_from_one_authorized_spelling(string user, string quote)
    {
        var project = new RoutingWorkspace(Guid.NewGuid(), "ContextDepot", "projects/memory", null, ["CD", "Context Depot"]);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [project]);
        var set = RoutingCandidatePolicy.Select(scope, user, new Dictionary<Guid, double>(), false);
        var json = System.Text.Json.JsonSerializer.Serialize(new { decision = "resolved", candidateId = "c1", evidence = quote });
        Assert.Equal("ambiguous", AgentFrameworkWorkspaceRouter.ParseResponse(json, user, set, scope).Decision);
    }

    [Fact]
    public void Alias_requires_topic_support_and_collisions_abstain()
    {
        var project = new RoutingWorkspace(Guid.NewGuid(), "ContextDepot", "memory", null, ["context-depot", "Context Depot"]);
        var scope = new AuthorizedWorkspaceSnapshot(Guid.NewGuid(), [project]);
        const string user = "以后 Context Depot 的界面使用中文";
        var set = RoutingCandidatePolicy.Select(scope, user, new Dictionary<Guid,double>(), false);
        var candidate = Assert.Single(set.Candidates);
        Assert.True(candidate.ExactName);
        Assert.True(RoutingEvidence.Supports(user, user, candidate));
        Assert.False(RoutingEvidence.Supports("Context Depot", "Context Depot", candidate));
        Assert.False(RoutingEvidence.Supports("参考 `Context Depot`", "Context Depot", candidate));
        var conflict = scope with { Workspaces = [project, new(Guid.NewGuid(), "Context Depot", "other", null)] };
        Assert.Equal("ambiguous", RoutingCandidatePolicy.Select(conflict, user, new Dictionary<Guid,double>(), false).Outcome?.Decision);
        Assert.NotEqual(WorkspaceRecoveryPolicy.Revision(scope), WorkspaceRecoveryPolicy.Revision(conflict));
    }

    [Fact]
    public void Pinned_workspace_requires_explicit_mode_and_a_real_identity()
    {
        var request = new SessionCaptureRequest(2, "codex", "session", "turn", null, "event", "memory", null,
            "message", [new("user", "Check settings")], ExpectedWorkspaceId: Guid.NewGuid());
        Assert.Equal("explicit", SessionCaptureProtocol.Normalize(request).WorkspaceMode);
        Assert.Throws<ContextDepotApplicationException>(() => SessionCaptureProtocol.Normalize(request with { ExpectedWorkspaceId = Guid.Empty }));
        Assert.Throws<ContextDepotApplicationException>(() => SessionCaptureProtocol.Normalize(request with { WorkspaceMode = "auto", Workspace = null }));
    }
}
