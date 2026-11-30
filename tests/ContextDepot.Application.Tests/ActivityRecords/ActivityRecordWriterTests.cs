using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using Moq;

namespace ContextDepot.Application.Tests.ActivityRecords;

public sealed class ActivityRecordWriterTests
{
    [Fact]
    public async Task WriteAsync_CoalescesTwoDocumentVersionsWithoutCollapsingWorkspaces()
    {
        var call = CreateCall(ActivityOutcome.Succeeded, "context_search");
        var workspace = Guid.CreateVersion7();
        var otherWorkspace = Guid.CreateVersion7();
        var document = Guid.CreateVersion7();
        var hash = new string('a', 64);
        var repository = new Mock<IActivityRecordRepository>(MockBehavior.Strict);
        IReadOnlyList<ActivityDelivery> persisted = [];
        repository.Setup(value => value.WriteAsync(call, It.IsAny<IReadOnlyList<ActivityDelivery>>(), CancellationToken.None))
            .Callback<ActivityCall, IReadOnlyList<ActivityDelivery>, CancellationToken>((_, rows, _) => persisted = rows)
            .Returns(Task.CompletedTask);
        var writer = new ActivityRecordWriter(repository.Object);

        await writer.WriteAsync(call,
            [MakeDelivery(workspace, hash), MakeDelivery(workspace, hash.ToUpperInvariant()), MakeDelivery(workspace, "invalid"),
             MakeDelivery(otherWorkspace, hash)], CancellationToken.None);

        Assert.Equal(2, persisted.Count);
        Assert.Equal(new[] { hash, "unknown" }, Assert.Single(persisted, row => row.WorkspaceId == workspace).VersionBuckets);
        Assert.Equal(new[] { hash }, Assert.Single(persisted, row => row.WorkspaceId == otherWorkspace).VersionBuckets);

        ActivityDelivery MakeDelivery(Guid space, string version) =>
            new(Guid.CreateVersion7(), call.Id, space, null, document, KnowledgePresentation.Excerpt, call.StartedAt.AddMilliseconds(50), [version]);
    }

    [Theory]
    [InlineData(ActivityOutcome.Failed, "context_search")]
    [InlineData(ActivityOutcome.Canceled, "context_search")]
    [InlineData(ActivityOutcome.Succeeded, "document_upsert")]
    public async Task WriteAsync_DoesNotPersistDeliveriesFromIneligibleCalls(ActivityOutcome outcome, string toolName)
    {
        var call = CreateCall(outcome, toolName);
        var repository = new Mock<IActivityRecordRepository>(MockBehavior.Strict);
        var writer = new ActivityRecordWriter(repository.Object);
        var delivery = new ActivityDelivery(Guid.CreateVersion7(), call.Id, Guid.CreateVersion7(), Guid.CreateVersion7(),
            null, KnowledgePresentation.ContextResult, call.StartedAt, []);

        await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteAsync(call, [delivery], CancellationToken.None));
        repository.VerifyNoOtherCalls();
    }

    private static ActivityCall CreateCall(ActivityOutcome outcome, string toolName) => new(Guid.CreateVersion7(), Guid.CreateVersion7(),
        "codex", toolName, new DateTimeOffset(2026, 11, 29, 23, 59, 59, TimeSpan.Zero), 20, outcome, null);
}
