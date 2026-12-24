using ContextDepot.Application.Contexts;
using ContextDepot.Application.Reviews;
using ContextDepot.Application.Reviews.Contracts;
using ContextDepot.Application.Reviews.Dtos;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Shared.Runtime.Contracts;
using ContextDepot.Application.Shared.Safety;
using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Domain.Reviews;
using ContextDepot.Domain.Workspaces;
using Moq;

namespace ContextDepot.Application.Tests.Reviews;

public sealed class KnowledgeReviewTests
{
    private readonly DateTimeOffset now = DateTimeOffset.UtcNow;
    private readonly Mock<IReviewRepository> repo = new();
    private readonly Mock<IWorkspaceAccessContext> access = new();
    private readonly ContextItem item;
    private readonly ReviewIssue issue;
    private readonly KnowledgeReviewAppService service;
    private readonly CancellationToken ct = CancellationToken.None;
    private readonly Mock<TimeProvider> clock = new();
    private long revision = 3;

    public KnowledgeReviewTests()
    {
        var workspace = new Workspace(Guid.CreateVersion7(), null, "Orders", "orders", null, now);
        item = new ContextItem(Guid.CreateVersion7(), workspace.Id, ContextKind.Decision, "prod.timeout", null, "Timeout 30 seconds", now);
        issue = ReviewPolicy.Create(workspace.Id, "report", "factualError", [item], now);
        issue.Workspace = workspace;
        access.SetupGet(x => x.HasUnrestrictedAccess).Returns(true);
        var detector = new HighConfidenceSecretDetector();
        var ids = new Mock<IIdGenerator>();
        ids.Setup(x => x.NewId()).Returns(() => Guid.CreateVersion7());
        var contexts = new ContextAppService(null!, null!, new SourceSafetyService(detector, new ProvenancePolicy()), ids.Object, TimeProvider.System);
        clock.Setup(x => x.GetUtcNow()).Returns(() => DateTimeOffset.UtcNow);
        service = new KnowledgeReviewAppService(repo.Object, access.Object, contexts, detector, clock.Object);
        Allow<ReviewPreview>();
        Allow<ReviewResult>();
        Allow<ReviewDetail>();
        Allow<ReviewSummary>();
        repo.Setup(x => x.Seal(It.IsAny<string>())).Returns((string x) => x);
        repo.Setup(x => x.Open(It.IsAny<string>())).Returns((string x) => x);
        repo.Setup(x => x.FindAsync(issue.Id, ct)).ReturnsAsync(issue);
        repo.Setup(x => x.CountsAsync(It.IsAny<ReviewFilter>(), It.IsAny<DateTimeOffset>(), ct))
            .ReturnsAsync(() => new ReviewSummary(ReviewPolicy.Status(issue, DateTimeOffset.UtcNow) == "open" ? 1 : 0, 0, 0, [], []));
        repo.Setup(x => x.ItemAsync(item.Id, workspace.Id, ct)).ReturnsAsync(item);
        repo.Setup(x => x.RevisionAsync(workspace.Id, ct)).ReturnsAsync(() => revision);
        repo.Setup(x => x.EvidenceAsync(issue, It.IsAny<DateTimeOffset>(), ct)).ReturnsAsync(new ReviewEvidence("none", []));
    }

    private void Allow<T>() => repo.Setup(x => x.AtomicAsync(It.IsAny<Func<Task<T>>>(), ct))
        .Returns((Func<Task<T>> action, CancellationToken _) => action());

    [Theory]
    [InlineData("生产允许自动部署", "生产不允许自动部署", "conflict")]
    [InlineData("生产禁止自动部署", "生产允许自动部署", "conflict")]
    [InlineData("生产超时 30 秒", "生产超时 45 秒", "conflict")]
    [InlineData("生产超时 30 秒", "开发超时 45 秒", null)]
    [InlineData("生产超时 30 秒", "生产超时 45 分钟", null)]
    [InlineData("生产超时 30 秒", "生产超时  30 秒", "duplicate")]
    [InlineData("版本 1.2", "版本 1.3", null)]
    [InlineData("2026-12-12", "2026-12-13", null)]
    [InlineData("执行日期为 2025 年 5 月", "执行日期为 2026 年 5 月", null)]
    public void ConservativeComparison(string a, string b, string? expected) => Assert.Equal(expected, ReviewPolicy.Compare(a, b));

    [Fact]
    public async Task Timeout_change_requires_a_single_verified_original_and_live_evidence()
    {
        var current = await service.DetailAsync(issue.Id, null, ct);
        var detail = current with
        {
            Issue = current.Issue with { Source = "capture" },
            Targets = [current.Targets.Single() with { MatchReason = "capture", Content = "orders 生产环境请求超时为 60 秒。" }],
            Evidence = new("available", [new(0, "orders 生产环境请求超时为 90000 毫秒。", "prod.timeout", "decision", [])]),
            AllowedActions = [new("adopt", true, null)],
            RequiresTargetConfirmation = false
        };
        Assert.Equal("orders · 生产环境 · 60 s → 90 s", detail.TimeoutChange);
        Assert.Null((detail with { RequiresTargetConfirmation = true }).TimeoutChange);
        Assert.Null((detail with { Evidence = detail.Evidence with { State = "expired" } }).TimeoutChange);
        Assert.Null((detail with { Targets = [detail.Targets.Single() with { MatchReason = "recommended" }] }).TimeoutChange);
    }

    [Fact]
    public async Task Correction_preserves_history_and_replays_without_writing_twice()
    {
        var cmd = new ReviewCommand(1, "correct", item.Id, "Timeout 45 seconds");
        var preview = await service.PreviewAsync(issue.Id, cmd, ct);
        Assert.Equal(ContextStatus.Active, item.Status);
        Assert.Empty(issue.Actions);
        var submit = cmd with { RequestId = Guid.CreateVersion7(), PreviewToken = preview.PreviewToken };
        var result = await service.DecideAsync(issue.Id, submit, ct);
        Assert.Equal(ContextStatus.Superseded, item.Status);
        Assert.Equal(result, await service.DecideAsync(issue.Id, submit, ct));
        Assert.Single(issue.Actions);
        repo.Verify(r => r.SaveAsync(It.Is<ContextItem>(x => x.SupersedesId == item.Id && x.Id == result.ResultContextId &&
            x.SourceType == SourceType.User && x.VerificationStatus == VerificationStatus.Explicit &&
            x.Key == item.Key && x.Content == "Timeout 45 seconds"), ct), Times.Once);
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.DecideAsync(issue.Id, submit with { Content = "other" }, ct));
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.DecideAsync(issue.Id, submit with { RequestId = Guid.CreateVersion7() }, ct));
    }

    [Fact]
    public async Task Stale_workspace_revision_rejects_archive()
    {
        var cmd = new ReviewCommand(1, "archive", item.Id);
        var preview = await service.PreviewAsync(issue.Id, cmd, ct);
        revision++;
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.DecideAsync(issue.Id,
            cmd with { RequestId = Guid.CreateVersion7(), PreviewToken = preview.PreviewToken }, ct));
        Assert.Equal(ContextStatus.Active, item.Status);
        Assert.Empty(issue.Actions);
    }

    [Fact]
    public async Task Snooze_hides_until_due_without_changing_knowledge()
    {
        var cmd = new ReviewCommand(1, "snooze", Days: 1);
        var preview = await service.PreviewAsync(issue.Id, cmd, ct);
        var request = Guid.CreateVersion7();
        var result = await service.DecideAsync(issue.Id, cmd with { RequestId = request, PreviewToken = preview.PreviewToken }, ct);
        Assert.Equal(preview.RemindAt, result.RemindAt);
        Assert.Equal(request, result.RequestId);
        Assert.Equal(0, (await service.SummaryAsync(new(), ct)).OpenCount);
        Assert.Equal("open", ReviewPolicy.Status(issue, now.AddDays(2)));
        Assert.Equal(ContextStatus.Active, item.Status);
    }

    [Fact]
    public async Task Access_keys_cannot_review_even_when_a_workspace_is_granted()
    {
        access.SetupGet(x => x.AccessKeyId).Returns(Guid.NewGuid());
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.SummaryAsync(new(), ct));
        repo.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("sameTurn", "complete")]
    [InlineData("unknown", "complete")]
    [InlineData("existingKnowledge", "truncated")]
    public async Task Uncertain_comparison_blocks_direct_adoption(string origin, string comparison)
    {
        issue.Source = "capture";
        issue.Kind = "conflict";
        issue.ConflictOrigin = origin;
        issue.ComparisonStatus = comparison;
        repo.Setup(x => x.EvidenceAsync(issue, It.IsAny<DateTimeOffset>(), ct)).ReturnsAsync(
            new ReviewEvidence("available", [new ReviewCandidate(0, "Timeout 60 seconds", "prod.timeout", "decision", ["60 seconds"])], now.AddHours(1)));
        repo.Setup(x => x.MatchesAsync(item.WorkspaceId, It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<DateTimeOffset>(), ct)).ReturnsAsync([item]);
        var detail = await service.DetailAsync(issue.Id, item.Id, ct);
        Assert.True(detail.RequiresTargetConfirmation);
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.PreviewAsync(issue.Id, new(1, "correct", item.Id, "Timeout 90 seconds"), ct));
        Assert.False(detail.AllowedActions.Single(a => a.Name == "adopt").Enabled);
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.PreviewAsync(issue.Id, new(1, "adopt", item.Id), ct));
    }

    [Fact]
    public async Task Paging_requests_a_bounded_window_and_rejects_a_changed_anchor()
    {
        Allow<ReviewPage>();
        var filter = new ReviewFilter(Limit: 1);
        var second = ReviewPolicy.Create(issue.WorkspaceId, "report", "scope", [item], now);
        second.Workspace = issue.Workspace;
        repo.Setup(x => x.PageAsync(filter, It.IsAny<DateTimeOffset>(), 0, 2, ct)).ReturnsAsync([issue, second]);
        var first = await service.ListAsync(filter, ct);
        Assert.NotNull(first.NextCursor);
        var more = filter with { Cursor = first.NextCursor };
        repo.Setup(x => x.PageAsync(more, It.IsAny<DateTimeOffset>(), 0, 3, ct)).ReturnsAsync([issue, second]);
        Assert.Equal(second.Id, Assert.Single((await service.ListAsync(more, ct)).Items).Id);
        foreach (var changed in new[] { more with { Q = "prod" }, more with { Source = "scan" },
            more with { CreatedDays = 7 }, more with { Expiry = "none" }, more with { Targets = "single" } })
            await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.ListAsync(changed, ct));
        issue.Version++;
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.ListAsync(more, ct));
    }

    [Fact]
    public async Task Invalid_review_search_filters_are_rejected_before_accessing_rows()
    {
        Allow<ReviewPage>();
        ReviewFilter[] filters = [new(Q: new string('x', 121)), new(Source: "other"), new(CreatedDays: -1),
            new(Expiry: "today"), new(Targets: "all"), new(Q: "a\0b")];
        foreach (var filter in filters)
            await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.ListAsync(filter, ct));
        repo.Verify(x => x.PageAsync(It.IsAny<ReviewFilter>(), It.IsAny<DateTimeOffset>(),
            It.IsAny<int>(), It.IsAny<int>(), ct), Times.Never);
    }

    [Fact]
    public void Archive_precedes_evidence_expiry()
    {
        issue.EvidenceExpiresAt = now;
        Assert.Equal("evidenceExpired", ReviewPolicy.Obsolete(issue, now));
        item.MarkArchived(now);
        Assert.Equal("targetArchived", ReviewPolicy.Obsolete(issue, now));
    }

    [Fact]
    public async Task Keep_rejects_an_unselected_target_expiring_during_save()
    {
        var other = new ContextItem(Guid.NewGuid(), item.WorkspaceId, ContextKind.Fact, null, null, "other", now);
        other.SetValidity(null, now.AddMinutes(1), null);
        issue.Targets.Add(new ReviewTarget { ContextId = other.Id, Context = other, SnapshotHash = ReviewPolicy.Snapshot(other) });
        var cmd = new ReviewCommand(1, "keep");
        var preview = await service.PreviewAsync(issue.Id, cmd, ct);
        repo.Setup(r => r.SaveAsync(null, ct)).Callback(() => clock.Setup(x => x.GetUtcNow()).Returns(now.AddMinutes(2)))
            .Returns(Task.CompletedTask);
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.DecideAsync(issue.Id,
            cmd with { RequestId = Guid.NewGuid(), PreviewToken = preview.PreviewToken }, ct));
        repo.Verify(r => r.SaveAsync(null, ct), Times.Once);
    }

    [Fact]
    public async Task Recall_includes_matches_from_later_candidates_without_duplicates()
    {
        issue.Source = "capture";
        issue.ConflictOrigin = "sameTurn";
        var other = new ContextItem(Guid.NewGuid(), item.WorkspaceId, ContextKind.Fact, null, null, "other", now);
        repo.Setup(x => x.EvidenceAsync(issue, It.IsAny<DateTimeOffset>(), ct)).ReturnsAsync(
            new ReviewEvidence("available", [new(0, "first", "a", "fact", []), new(1, "second", "b", "fact", [])]));
        repo.Setup(x => x.MatchesAsync(item.WorkspaceId, "first", "a", It.IsAny<DateTimeOffset>(), ct)).ReturnsAsync([item]);
        repo.Setup(x => x.MatchesAsync(item.WorkspaceId, "second", "b", It.IsAny<DateTimeOffset>(), ct)).ReturnsAsync([item, other]);
        var detail = await service.DetailAsync(issue.Id, null, ct);
        Assert.Equal(2, detail.Targets.Length);
        Assert.Contains(detail.Targets, t => t.Id == other.Id && t.MatchReason == "recommended");
    }

    [Theory]
    [InlineData("orders 生产环境请求超时为 60 秒。", "billing 生产环境请求超时为 90 秒。")]
    [InlineData("orders 生产环境禁止自动部署。", "billing 生产环境允许自动部署。")]
    public async Task Same_key_cannot_authorize_a_different_service_in_an_older_capture(string history, string claim)
    {
        var original = new ContextItem(Guid.CreateVersion7(), item.WorkspaceId, ContextKind.Fact,
            "project.prod.rule", null, history, now);
        var prior = ReviewPolicy.Create(item.WorkspaceId, "capture", "supersedes", [original], now);
        prior.Workspace = issue.Workspace;
        repo.Setup(x => x.FindAsync(prior.Id, ct)).ReturnsAsync(prior);
        repo.Setup(x => x.EvidenceAsync(prior, It.IsAny<DateTimeOffset>(), ct)).ReturnsAsync(
            new ReviewEvidence("available", [new(0, claim, original.Key!, "fact", [claim])], now.AddHours(1)));
        repo.Setup(x => x.MatchesAsync(item.WorkspaceId, It.IsAny<string>(), It.IsAny<string?>(),
            It.IsAny<DateTimeOffset>(), ct)).ReturnsAsync([original]);
        var detail = await service.DetailAsync(prior.Id, original.Id, ct);
        Assert.True(detail.RequiresTargetConfirmation);
        foreach (var action in new[] { "adopt", "supplement", "archive" })
        {
            Assert.False(detail.AllowedActions.Single(x => x.Name == action).Enabled);
            var cmd = new ReviewCommand(1, action, original.Id, action == "supplement" ? claim : null,
                CoexistenceConfirmed: action == "supplement", TargetConfirmed: true, TargetToken: detail.TargetToken);
            var error = await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.PreviewAsync(prior.Id, cmd, ct));
            Assert.Equal(ApplicationErrorCodes.ContextConcurrencyConflict, error.ErrorCode);
            await Assert.ThrowsAsync<ContextDepotApplicationException>(() => service.DecideAsync(prior.Id,
                cmd with { RequestId = Guid.CreateVersion7(), PreviewToken = "stale" }, ct));
        }
        Assert.Empty(prior.Actions);
        Assert.Equal(ContextStatus.Active, original.Status);
    }
}
