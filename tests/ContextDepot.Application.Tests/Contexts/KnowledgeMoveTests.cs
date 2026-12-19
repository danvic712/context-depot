using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Contexts.Enums;
using ContextDepot.Domain.Documents;
using ContextDepot.Domain.Reviews;
using ContextDepot.Application.Contexts.Contracts;
using ContextDepot.Application.Contexts.Dtos;
using ContextDepot.Application.Contexts;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Shared.Runtime.Contracts;
using Moq;

namespace ContextDepot.Application.Tests.Contexts;

public sealed class KnowledgeMoveTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Move_requires_trusted_access_and_a_complete_snapshot(bool document)
    {
        var access = new Mock<IWorkspaceAccessContext>();
        var repository = new Mock<IKnowledgeMoveRepository>(MockBehavior.Strict);
        var service = new KnowledgeMoveService(access.Object, repository.Object);
        var id = Guid.NewGuid();
        var move = new KnowledgeMove(Guid.NewGuid(), DateTimeOffset.UtcNow, document ? "hash" : null, !document);
        Task Move(KnowledgeMove request) => service.MoveAsync(id, request, document, default);
        Assert.Equal(ApplicationErrorCodes.SettingsForbidden,
            (await Assert.ThrowsAsync<ContextDepotApplicationException>(() => Move(move))).ErrorCode);
        access.SetupGet(x => x.HasUnrestrictedAccess).Returns(true);
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => Move(move with { WorkspaceId = Guid.Empty }));
        await Assert.ThrowsAsync<ContextDepotApplicationException>(() => Move(move with { ExpectedUpdatedAt = default }));
        if (document)
            await Assert.ThrowsAsync<ContextDepotApplicationException>(() => Move(move with { ContentHash = null }));
        else
            await Assert.ThrowsAsync<ContextDepotApplicationException>(() => Move(move with { ConfirmCleanup = false }));
        repository.VerifyNoOtherCalls();
        if (document) repository.Setup(x => x.MoveDocumentAsync(id, move, default)).Returns(Task.CompletedTask);
        else repository.Setup(x => x.MoveContextAsync(id, move, default)).Returns(Task.CompletedTask);
        await Move(move);
        repository.VerifyAll();
    }

    [Theory]
    [InlineData(ContextKind.Fact)]
    [InlineData(ContextKind.Preference)]
    [InlineData(ContextKind.Decision)]
    [InlineData(ContextKind.Goal)]
    [InlineData(ContextKind.Event)]
    public void Destination_preserves_unkeyed_save_identity(ContextKind kind)
    {
        var target = Guid.NewGuid();
        ContextItem Item(Guid workspace, string text, string source)
        {
            var row = new ContextItem(Guid.NewGuid(), workspace, kind, null, null, text, DateTimeOffset.UnixEpoch);
            row.ConfigureProvenance(default, default, SourceType.Agent, null, source);
            return row;
        }
        var original = Item(Guid.NewGuid(), "a", "ref");
        var conflict = KnowledgeMovePolicy.Conflicts(original, target).Compile();
        Assert.False(conflict(original));
        Assert.True(conflict(Item(target, kind == ContextKind.Event ? "b" : "a", "ref")));
        Assert.False(conflict(Item(target, "b", "other")));
    }

    [Fact]
    public async Task Invalidate_both_capture_snapshots_once()
    {
        var source = Guid.NewGuid();
        var target = Guid.NewGuid();
        var changed = new List<Guid>();
        await KnowledgeMovePolicy.AdvanceRevisionsAsync(source, target, (space, _) =>
        {
            changed.Add(space);
            return Task.CompletedTask;
        }, default);
        Assert.Equal([source, target], changed);
    }

    [Fact]
    public void Move_boundaries_preserve_other_workspaces_and_archived_paths()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var now = DateTimeOffset.UnixEpoch;
        void Check(Guid destination, bool active, DateTimeOffset revision) =>
            KnowledgeMovePolicy.RequireCurrent(a, destination, active, now, revision);
        Check(b, true, now);
        Assert.Throws<ContextDepotApplicationException>(() => Check(a, true, now));
        Assert.Throws<ContextDepotApplicationException>(() => Check(b, false, now));
        Assert.Throws<ContextDepotApplicationException>(() => Check(b, true, now.AddDays(1)));
        var doc = new Document(Guid.NewGuid(), b, "guide.md", "Guide", now);
        doc.MarkArchived(now);
        Assert.True(KnowledgeMovePolicy.Occupied(b, doc.Path).Compile()(doc));
        var row = new ContextItem(Guid.NewGuid(), a, ContextKind.Fact, "a.b", null, "old", now);
        Assert.True(KnowledgeMovePolicy.Conflicts(row, b).Compile()(
            new ContextItem(Guid.NewGuid(), b, ContextKind.Fact, row.Key, null, "new", now)));
        var affects = KnowledgeMovePolicy.RelatedReviews(a, row.Id).Compile();
        var issue = new ReviewIssue { WorkspaceId = a };
        Assert.False(affects(issue));
        issue.Targets.Add(new ReviewTarget { ContextId = row.Id });
        Assert.True(affects(issue));
        issue.WorkspaceId = b;
        Assert.False(affects(issue));
    }
}
