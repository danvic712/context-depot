using System.Text.Json;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Domain.Telemetry;

namespace ContextDepot.Infrastructure.ActivityRecords;

// The nonmaterialized SQL view and write-time projection both read from OTLP attributes.
internal sealed class ActivityEventRead
{
    public required byte[] TraceId { get; init; }
    public required byte[] SpanId { get; init; }
    public required int EventIndex { get; init; }
    public required long TimeUnixNano { get; init; }
    public required string WorkspaceId { get; init; }
    public required string KnowledgeId { get; init; }
    public required string KnowledgeKind { get; init; }
    public required string ToolName { get; init; }
    public required string Presentation { get; init; }
    public required string[] VersionBuckets { get; init; }

    internal static ActivityEventRead FromEvent(OtlpSpanEvent evt, string tool)
    {
        using var json = JsonDocument.Parse(evt.Attributes);
        var values = json.RootElement.EnumerateArray().ToDictionary(item => item.GetProperty("key").GetString()!,
            item => item.GetProperty("value"), StringComparer.Ordinal);
        return new ActivityEventRead
        {
            TraceId = evt.TraceId, SpanId = evt.SpanId, EventIndex = evt.EventIndex, TimeUnixNano = evt.TimeUnixNano,
            WorkspaceId = Text(ActivityTelemetry.WorkspaceId), KnowledgeId = Text(ActivityTelemetry.KnowledgeId), ToolName = tool,
            KnowledgeKind = Text(ActivityTelemetry.Kind), Presentation = Text(ActivityTelemetry.Presentation),
            VersionBuckets = values[ActivityTelemetry.Versions].GetProperty("arrayValue").GetProperty("values").EnumerateArray()
                .Select(item => item.GetProperty("stringValue").GetString()!).ToArray()
        };

        string Text(string key) => values[key].GetProperty("stringValue").GetString()!;
    }
}
