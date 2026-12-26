using System.Text.Json;
using ContextDepot.Infrastructure.ActivityRecords;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Infrastructure.Exceptions;
using ContextDepot.Domain.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace ContextDepot.Infrastructure.Telemetry;

// Stages the span/event graph in the caller's transaction.
internal sealed class OtlpSpanStore(ContextDepotDbContext db)
{
    public const string PrimaryKey = "pk_spans";

    public async Task<bool> StageAsync(OtlpSpan span, CancellationToken cancellationToken)
    {
        var existing = await db.Spans.AsNoTracking()
            .SingleOrDefaultAsync(row => row.TraceId == span.TraceId && row.SpanId == span.SpanId, cancellationToken);
        if (existing is null)
        {
            db.Spans.Add(span);
            db.SpanEvents.AddRange(span.Events);
            return true;
        }

        var events = await db.SpanEvents.AsNoTracking()
            .Where(row => row.TraceId == span.TraceId && row.SpanId == span.SpanId)
            .OrderBy(row => row.EventIndex).ToArrayAsync(cancellationToken);
        if (!IsReplay(existing, events, span))
            throw new InvalidOperationException(InfrastructureErrorCodes.OtlpSpanIdentityConflict);
        return false;
    }

    // The worker owns the next due time and the transition to final. Never overwrite either on replay.
    internal static bool IsReplay(OtlpSpan existing, OtlpSpanEvent[] events, OtlpSpan span)
    {
        if (events is [{ EventIndex: 0, Name: CaptureLinks.Final or CaptureLinks.Pending }] &&
            span.Events is [{ EventIndex: 0, Name: CaptureLinks.Pending } pending] &&
            (events[0].Name == CaptureLinks.Final ||
                CaptureLinks.Value(pending.Attributes, "anchor") is { } token &&
                CaptureLinks.Value(events[0].Attributes, "anchor") == token) &&
            span.Name == ActivityTelemetry.CallName && span.InstrumentationScope == ActivityTelemetry.Scope &&
            CaptureLinks.Value(span.Attributes, ActivityTelemetry.Tool) == "session_capture" &&
            CaptureLinks.Value(span.Attributes, CaptureLinks.Reference) is not null)
            events = span.Events.ToArray();
        return SameContent(existing, events, span);
    }

    private static bool SameContent(OtlpSpan left, IReadOnlyList<OtlpSpanEvent> events, OtlpSpan right) =>
        (left.ParentSpanId is null) == (right.ParentSpanId is null) &&
        left.ParentSpanId.AsSpan().SequenceEqual(right.ParentSpanId) &&
        left.Name == right.Name && left.Kind == right.Kind && left.StartTimeUnixNano == right.StartTimeUnixNano &&
        left.EndTimeUnixNano == right.EndTimeUnixNano && left.DroppedAttributesCount == right.DroppedAttributesCount &&
        left.DroppedEventsCount == right.DroppedEventsCount && SameJson(left.Attributes, right.Attributes) &&
        SameJson(left.Resource, right.Resource) && SameJson(left.InstrumentationScope, right.InstrumentationScope) &&
        SameJson(left.Status, right.Status) && events.Count == right.Events.Count &&
        events.Zip(right.Events).All(pair =>
            pair.First.EventIndex == pair.Second.EventIndex && pair.First.TimeUnixNano == pair.Second.TimeUnixNano &&
            pair.First.Name == pair.Second.Name && pair.First.DroppedAttributesCount == pair.Second.DroppedAttributesCount &&
            SameJson(pair.First.Attributes, pair.Second.Attributes));

    private static bool SameJson(string? left, string? right)
    {
        if (left is null || right is null) return left == right;
        using var a = JsonDocument.Parse(left);
        using var b = JsonDocument.Parse(right);
        return JsonElement.DeepEquals(a.RootElement, b.RootElement);
    }
}
