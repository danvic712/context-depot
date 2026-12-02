namespace ContextDepot.Domain.Telemetry;

/// <summary>A locally retained OTLP event; its index is its position in the span's event array.</summary>
public sealed class OtlpSpanEvent
{
    /// <summary>The trace identifier of the owning span.</summary>
    public required byte[] TraceId { get; init; }

    /// <summary>The span identifier of the owning span.</summary>
    public required byte[] SpanId { get; init; }

    /// <summary>The zero-based position in the owning span event array.</summary>
    public required int EventIndex { get; init; }

    /// <summary>The event timestamp in UTC Unix nanoseconds.</summary>
    public required long TimeUnixNano { get; init; }

    /// <summary>The fixed event name.</summary>
    public required string Name { get; init; }

    /// <summary>The OTLP KeyValue array serialized as ProtoJSON.</summary>
    public required string Attributes { get; init; }

    /// <summary>The number of event attributes omitted during collection.</summary>
    public long DroppedAttributesCount { get; init; }
}
