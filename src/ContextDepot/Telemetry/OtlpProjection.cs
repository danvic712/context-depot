using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Domain.Telemetry;

namespace ContextDepot.Telemetry;

internal static class OtlpProjection
{
    public static void ProductSpan(Activity span, OtlpSpan record, bool includeKnowledgeDetails)
    {
        if (span.Events.Any() || span.Links.Any() || span.Source.Tags?.Any() == true ||
            !record.TraceId.AsSpan().SequenceEqual(Convert.FromHexString(span.TraceId.ToHexString())) ||
            !record.SpanId.AsSpan().SequenceEqual(Convert.FromHexString(span.SpanId.ToHexString())) ||
            (record.ParentSpanId is { } parent ? !parent.AsSpan().SequenceEqual(Convert.FromHexString(span.ParentSpanId.ToHexString())) : span.ParentSpanId != default))
            throw new InvalidOperationException();

        foreach (var tag in span.TagObjects.ToArray()) span.SetTag(tag.Key, null);
        span.TraceStateString = null;
        span.DisplayName = ActivityTelemetry.CallName;
        span.SetStatus(record.Status is null ? ActivityStatusCode.Unset : ActivityStatusCode.Error);
        // Preserve the writer's UTC + monotonic elapsed interval, not the SDK's real-time Stop() duration.
        span.SetStartTime(UnixNanoTime.ToUtc(record.StartTimeUnixNano).UtcDateTime);
        span.SetEndTime(UnixNanoTime.ToUtc(record.EndTimeUnixNano).UtcDateTime);
        using var attributes = JsonDocument.Parse(record.Attributes);
        foreach (var item in attributes.RootElement.EnumerateArray())
        {
            var key = item.GetProperty("key").GetString()!;
            // Never copy arbitrary stored attributes (especially the local access key ID).
            var value = item.GetProperty("value");
            switch (key)
            {
                case ActivityTelemetry.Tool:
                case ActivityTelemetry.Source:
                case ActivityTelemetry.Outcome:
                case ActivityTelemetry.Error:
                    span.SetTag(key, value.GetProperty("stringValue").GetString());
                    break;
                case ActivityTelemetry.ReturnedCount:
                    span.SetTag(key, long.Parse(value.GetProperty("intValue").GetString()!, CultureInfo.InvariantCulture));
                    break;
            }
        }
        // The writer orders Events by Workspace, kind, and knowledge ID. Omitted events never reach the exporter.
        if (includeKnowledgeDetails)
            foreach (var item in record.Events.Take(20)) span.AddEvent(KnowledgeEvent(item));
    }

    private static ActivityEvent KnowledgeEvent(OtlpSpanEvent record)
    {
        var tags = new ActivityTagsCollection();
        using var attributes = JsonDocument.Parse(record.Attributes);
        foreach (var attribute in attributes.RootElement.EnumerateArray())
        {
            var key = attribute.GetProperty("key").GetString()!;
            var value = attribute.GetProperty("value");
            switch (key)
            {
                case ActivityTelemetry.WorkspaceId:
                case ActivityTelemetry.KnowledgeId:
                case ActivityTelemetry.Kind:
                case ActivityTelemetry.Presentation:
                    tags.Add(key, value.GetProperty("stringValue").GetString());
                    break;
                case ActivityTelemetry.Versions:
                    var versions = value.GetProperty("arrayValue").GetProperty("values");
                    tags.Add(key, versions.EnumerateArray().Take(4).Select(version => version.GetProperty("stringValue").GetString()).ToArray());
                    if (versions.GetArrayLength() > 4) tags.Add("context-depot.knowledge.versions_truncated", true);
                    break;
            }
        }
        return new ActivityEvent(ActivityTelemetry.ReturnedName, UnixNanoTime.ToUtc(record.TimeUnixNano), tags);
    }
}
