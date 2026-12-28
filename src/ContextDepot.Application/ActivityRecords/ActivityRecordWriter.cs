using System.Text.Json;
using ContextDepot.Application.ActivityRecords.Contracts;
using ContextDepot.Application.ActivityRecords.Dtos;
using ContextDepot.Application.AgentContext;
using ContextDepot.Application.Telemetry;
using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Domain.Telemetry;

namespace ContextDepot.Application.ActivityRecords;

/// <summary>Validates and builds the sole retained Span/Event representation of a tool response.</summary>
public sealed class ActivityRecordWriter(IActivityRecordRepository repository) : IActivityRecordWriter
{
    /// <inheritdoc />
    public async Task<bool> WriteAsync(ActivityCall call, IReadOnlyList<ActivityDeliveryReference> references, DateTimeOffset servedAt,
        CancellationToken cancellationToken, Action<OtlpSpan>? onCommitted = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(call.Outcome) || call.Elapsed < TimeSpan.Zero || call.AccessKeyId == Guid.Empty ||
            string.IsNullOrWhiteSpace(call.ToolName) || call.ToolName.Any(char.IsControl) ||
            (call.AgentSource is { } source && ActivityAgentSource.Normalize(source) != source) ||
            (call.ErrorCategory is { } error && (call.Outcome != ActivityOutcome.Failed || !Enum.IsDefined(error))))
            throw new ArgumentException(paramName: nameof(call), message: null);

        if (references.Count != 0 && (call.Outcome != ActivityOutcome.Succeeded || !AgentToolNames.DeliversKnowledge(call.ToolName) ||
            references.Any(reference => reference.WorkspaceId == Guid.Empty || reference.KnowledgeId == Guid.Empty || !Enum.IsDefined(reference.Presentation))))
            throw new ArgumentException(paramName: nameof(references), message: null);

        var start = UnixNanoTime.FromUtc(call.StartedAt);
        var finish = checked(start + call.Elapsed.Ticks * 100);
        var time = UnixNanoTime.FromUtc(servedAt);
        if (start < 0 || time < 0) throw new ArgumentOutOfRangeException(nameof(servedAt));

        var events = references.GroupBy(reference => (reference.WorkspaceId, reference.KnowledgeId, Kind: reference.Presentation.IsDocument()
                    ? ActivityContentKind.Document : ActivityContentKind.Context))
            .OrderBy(group => group.Key.WorkspaceId).ThenBy(group => group.Key.Kind).ThenBy(group => group.Key.KnowledgeId)
            .Select((group, index) => new OtlpSpanEvent
            {
                TraceId = call.Identity.TraceId,
                SpanId = call.Identity.SpanId,
                EventIndex = index,
                Name = ActivityTelemetry.ReturnedName,
                TimeUnixNano = time,
                Attributes = JsonSerializer.Serialize<OtlpAttribute[]>([
                    OtlpAttribute.Text(ActivityTelemetry.WorkspaceId, group.Key.WorkspaceId.ToString()),
                    OtlpAttribute.Text(ActivityTelemetry.KnowledgeId, group.Key.KnowledgeId.ToString()),
                    OtlpAttribute.Text(ActivityTelemetry.Kind, group.Key.Kind.ToCode()),
                    OtlpAttribute.Text(ActivityTelemetry.Presentation, group.Min(reference => reference.Presentation).ToCode()),
                    OtlpAttribute.TextArray(ActivityTelemetry.Versions, group.Key.Kind == ActivityContentKind.Context ? [] : group
                        .Select(reference => NormalizeVersion(reference.ContentHash)).Distinct().Order(StringComparer.Ordinal))
                ])
            }).ToArray();

        var attributes = new List<OtlpAttribute>
        {
            OtlpAttribute.Text(ActivityTelemetry.KeyId, call.AccessKeyId.ToString()),
            OtlpAttribute.Text(ActivityTelemetry.Tool, call.ToolName),
            OtlpAttribute.Text(ActivityTelemetry.Outcome, call.Outcome.ToCode()),
            OtlpAttribute.Integer(ActivityTelemetry.ReturnedCount, events.Length)
        };
        if (call.AgentSource is not null) attributes.Add(OtlpAttribute.Text(ActivityTelemetry.Source, call.AgentSource));
        if (call.Outcome == ActivityOutcome.Failed)
            attributes.Add(OtlpAttribute.Text(ActivityTelemetry.Error, (call.ErrorCategory ?? ActivityFailureCategory.ToolError).ToCode()));

        var span = new OtlpSpan
        {
            TraceId = call.Identity.TraceId, SpanId = call.Identity.SpanId, ParentSpanId = call.ParentSpanId,
            Resource = ContextDepotTelemetryResource.Resource, InstrumentationScope = ActivityTelemetry.Scope,
            Name = ActivityTelemetry.CallName, Kind = 1, StartTimeUnixNano = start, EndTimeUnixNano = finish,
            Status = call.Outcome == ActivityOutcome.Failed ? "{\"code\":\"STATUS_CODE_ERROR\"}" : null,
            Attributes = JsonSerializer.Serialize(attributes), Events = events
        };
        var inserted = call is { ToolName: "session_capture", Receipt: { } receipt }
            ? await repository.WriteCaptureAsync(span, call.AccessKeyId, receipt, cancellationToken)
            : await repository.WriteAsync(span, cancellationToken);
        if (inserted) onCommitted?.Invoke(span);
        return inserted;
    }

    private static string NormalizeVersion(string? version) =>
        version is not null && ActivityCodes.IsVersionHash(version) ? version.ToLowerInvariant() : ActivityCodes.UnknownVersion;
}
