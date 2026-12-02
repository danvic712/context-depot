namespace ContextDepot.Domain.Telemetry;

/// <summary>A locally retained OTLP span. Resource, scope, status and attributes use OTLP ProtoJSON.</summary>
public sealed class OtlpSpan
{
    /// <summary>The native 16-byte W3C trace identifier.</summary>
    public required byte[] TraceId { get; init; }

    /// <summary>The native 8-byte W3C span identifier.</summary>
    public required byte[] SpanId { get; init; }

    /// <summary>The native parent span identifier, or null for a root span.</summary>
    public byte[]? ParentSpanId { get; init; }

    /// <summary>The OTLP Resource object serialized as ProtoJSON.</summary>
    public required string Resource { get; init; }

    /// <summary>The OTLP InstrumentationScope object serialized as ProtoJSON.</summary>
    public required string InstrumentationScope { get; init; }

    /// <summary>The fixed operation name.</summary>
    public required string Name { get; init; }

    /// <summary>The numeric OTLP SpanKind.</summary>
    public required short Kind { get; init; }

    /// <summary>The UTC start timestamp in Unix nanoseconds.</summary>
    public required long StartTimeUnixNano { get; init; }

    /// <summary>The UTC end timestamp in Unix nanoseconds.</summary>
    public required long EndTimeUnixNano { get; init; }

    /// <summary>The OTLP Status object, or null when unset.</summary>
    public string? Status { get; init; }

    /// <summary>The OTLP KeyValue array serialized as ProtoJSON.</summary>
    public required string Attributes { get; init; }

    /// <summary>The number of span attributes omitted during collection.</summary>
    public long DroppedAttributesCount { get; init; }

    /// <summary>The number of span events omitted during collection.</summary>
    public long DroppedEventsCount { get; init; }

    /// <summary>The retained events in their original span order.</summary>
    public IReadOnlyList<OtlpSpanEvent> Events { get; init; } = [];
}
