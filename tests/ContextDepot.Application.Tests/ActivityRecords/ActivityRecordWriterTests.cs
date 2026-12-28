using System.Diagnostics;
using System.Text.Json;
using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Domain.Telemetry;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using Moq;

namespace ContextDepot.Application.Tests.ActivityRecords;

public sealed class ActivityRecordWriterTests
{
    [Fact]
    public async Task WriteAsync_UsesNativeIdsAndMergesDocumentVersionsAtCompletionTime()
    {
        var call = CreateCall(ActivityOutcome.Succeeded, "context_search");
        var workspace = Guid.CreateVersion7();
        var otherWorkspace = Guid.CreateVersion7();
        var document = Guid.CreateVersion7();
        var hash = new string('a', 64);
        var repository = new Mock<IActivityRecordRepository>(MockBehavior.Strict);
        OtlpSpan? persisted = null;
        repository.Setup(value => value.WriteAsync(It.IsAny<OtlpSpan>(), CancellationToken.None))
            .Callback<OtlpSpan, CancellationToken>((span, _) => persisted = span).ReturnsAsync(true);
        var writer = new ActivityRecordWriter(repository.Object);
        var midnight = call.StartedAt.AddSeconds(1);

        Assert.True(await writer.WriteAsync(call,
            [MakeReference(otherWorkspace, hash), MakeReference(workspace, hash),
             MakeReference(workspace, hash.ToUpperInvariant()), MakeReference(workspace, "invalid")], midnight, CancellationToken.None));

        Assert.NotNull(persisted);
        Assert.Equal(call.Identity.TraceId, persisted.TraceId);
        Assert.Equal(call.Identity.SpanId, persisted.SpanId);
        Assert.Equal(call.ParentSpanId, persisted.ParentSpanId);
        Assert.Equal(ActivityTelemetry.CallName, persisted.Name);
        Assert.Equal(1, persisted.Kind);
        Assert.Null(persisted.Status);
        Assert.Equal(UnixNanoTime.FromUtc(call.StartedAt), persisted.StartTimeUnixNano);
        Assert.Equal(UnixNanoTime.FromUtc(call.StartedAt) + 2_000_100, persisted.EndTimeUnixNano);
        Assert.Equal("2", Value(persisted.Attributes, ActivityTelemetry.ReturnedCount).GetProperty("intValue").GetString());
        Assert.Equal([0, 1], persisted.Events.Select(evt => evt.EventIndex));
        Assert.All(persisted.Events, evt =>
        {
            Assert.Equal(ActivityTelemetry.ReturnedName, evt.Name);
            Assert.Equal(UnixNanoTime.FromUtc(midnight), evt.TimeUnixNano);
            Assert.Equal(persisted.TraceId, evt.TraceId);
            Assert.Equal(persisted.SpanId, evt.SpanId);
        });
        var versions = persisted.Events.ToDictionary(evt => Value(evt.Attributes, ActivityTelemetry.WorkspaceId).GetProperty("stringValue").GetString()!,
            evt => Value(evt.Attributes, ActivityTelemetry.Versions).GetProperty("arrayValue").GetProperty("values").EnumerateArray()
                .Select(item => item.GetProperty("stringValue").GetString()!).ToArray());
        Assert.Equal([hash, "unknown"], versions[workspace.ToString()]);
        Assert.Equal([hash], versions[otherWorkspace.ToString()]);

        ActivityDeliveryReference MakeReference(Guid space, string version) => new(space, document, KnowledgePresentation.Excerpt, version);
    }

    [Theory]
    [InlineData(ActivityOutcome.Failed, true)]
    [InlineData(ActivityOutcome.Canceled, false)]
    public async Task WriteAsync_OnlyFailureHasOtlpErrorStatus(ActivityOutcome outcome, bool hasError)
    {
        var call = CreateCall(outcome, "context_search");
        var repository = new Mock<IActivityRecordRepository>(MockBehavior.Strict);
        repository.Setup(value => value.WriteAsync(It.IsAny<OtlpSpan>(), CancellationToken.None))
            .Callback<OtlpSpan, CancellationToken>((span, _) =>
            {
                Assert.Equal(hasError ? "{\"code\":\"STATUS_CODE_ERROR\"}" : null, span.Status);
                Assert.Empty(span.Events);
                Assert.Equal("0", Value(span.Attributes, ActivityTelemetry.ReturnedCount).GetProperty("intValue").GetString());
                Assert.Equal(outcome.ToCode(), Value(span.Attributes, ActivityTelemetry.Outcome).GetProperty("stringValue").GetString());
            }).ReturnsAsync(true);
        Assert.True(await new ActivityRecordWriter(repository.Object).WriteAsync(call, [], call.StartedAt, CancellationToken.None));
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
        var reference = new ActivityDeliveryReference(Guid.CreateVersion7(), Guid.CreateVersion7(), KnowledgePresentation.ContextResult);
        await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteAsync(call, [reference], call.StartedAt, CancellationToken.None));
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WriteAsync_ObservesTheSameSpanOnlyAfterANewCommit(bool inserted)
    {
        var repository = new Mock<IActivityRecordRepository>(MockBehavior.Strict);
        var commit = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        OtlpSpan? persisted = null;
        OtlpSpan? exported = null;
        repository.Setup(value => value.WriteAsync(It.IsAny<OtlpSpan>(), CancellationToken.None))
            .Callback<OtlpSpan, CancellationToken>((span, _) => persisted = span).Returns(commit.Task);
        var call = CreateCall(ActivityOutcome.Succeeded, "workspace_list");

        var write = new ActivityRecordWriter(repository.Object).WriteAsync(call, [], call.StartedAt, CancellationToken.None,
            span => exported = span);
        Assert.NotNull(persisted);
        Assert.Null(exported);
        commit.SetResult(inserted);
        Assert.Equal(inserted, await write);
        if (inserted) Assert.Same(persisted, exported);
        else Assert.Null(exported);
    }

    [Fact]
    public void Identity_InheritsW3CTraceWithoutAnActivityListener_AndRejectsInvalidHttpIds()
    {
        Assert.True(ActivityContext.TryParse("00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00", null, out var parent));
        var child = SpanIdentity.Create(parent);
        Assert.Equal(parent.TraceId.ToHexString(), SpanIdentity.Format(child.TraceId));
        Assert.NotEqual(parent.SpanId.ToHexString(), SpanIdentity.Format(child.SpanId));
        Assert.NotNull(SpanIdentity.Parse(SpanIdentity.Format(child.TraceId), SpanIdentity.Format(child.SpanId)));
        var root = SpanIdentity.Create(default);
        Assert.NotEqual(child.TraceId, root.TraceId);
        Assert.NotNull(SpanIdentity.Parse(SpanIdentity.Format(root.TraceId), SpanIdentity.Format(root.SpanId)));
        Assert.Null(SpanIdentity.Parse(new string('0', 32), SpanIdentity.Format(root.SpanId)));
        Assert.Null(SpanIdentity.Parse(SpanIdentity.Format(root.TraceId), "ABCDEF1234567890"));
    }

    [Theory]
    [InlineData(ActivityOutcome.Succeeded)]
    [InlineData(ActivityOutcome.Canceled)]
    public async Task Local_capture_receipt_never_enters_exported_span(ActivityOutcome outcome)
    {
        var receipt = new ContextDepot.Application.AgentSessions.Dtos.SessionCaptureReceipt("accepted", Guid.NewGuid(), Guid.NewGuid());
        var call = CreateCall(outcome, "session_capture") with { Receipt = receipt };
        var repository = new Mock<IActivityRecordRepository>(MockBehavior.Strict);
        repository.Setup(r => r.WriteCaptureAsync(It.IsAny<OtlpSpan>(), call.AccessKeyId, receipt, CancellationToken.None))
            .ReturnsAsync(true);
        OtlpSpan? exported = null;
        Assert.True(await new ActivityRecordWriter(repository.Object).WriteAsync(call, [], call.StartedAt, CancellationToken.None,
            span => exported = span));
        Assert.NotNull(exported);
        Assert.Empty(exported.Events);
        Assert.DoesNotContain(receipt.TurnReceiptId.ToString()!, exported.Attributes);
        Assert.DoesNotContain("context-depot.capture", exported.Attributes);
        repository.VerifyAll();
    }

    private static ActivityCall CreateCall(ActivityOutcome outcome, string toolName) => new(SpanIdentity.Create(default),
        Convert.FromHexString("00f067aa0ba902b7"), Guid.CreateVersion7(), "codex", toolName,
        new DateTimeOffset(2026, 11, 29, 23, 59, 59, TimeSpan.Zero), TimeSpan.FromTicks(20_001), outcome, null);

    private static JsonElement Value(string json, string key)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray().Single(item => item.GetProperty("key").GetString() == key).GetProperty("value").Clone();
    }
}
