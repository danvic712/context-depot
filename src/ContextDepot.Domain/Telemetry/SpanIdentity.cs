using System.Diagnostics;

namespace ContextDepot.Domain.Telemetry;

/// <summary>The native W3C identity of a span, represented in network byte order.</summary>
/// <param name="TraceId">The native 16-byte W3C trace identifier.</param>
/// <param name="SpanId">The native 8-byte W3C span identifier.</param>
public sealed record SpanIdentity(byte[] TraceId, byte[] SpanId)
{
    /// <summary>Creates a child of a valid runtime parent or starts a new trace without a listener.</summary>
    public static SpanIdentity Create(ActivityContext parent) => new(
        Convert.FromHexString((parent.TraceId != default && parent.SpanId != default
            ? parent.TraceId : ActivityTraceId.CreateRandom()).ToHexString()),
        Convert.FromHexString(ActivitySpanId.CreateRandom().ToHexString()));

    /// <summary>Accepts only canonical lowercase, nonzero W3C IDs.</summary>
    public static SpanIdentity? Parse(string traceId, string spanId) =>
        IsValidTraceId(traceId) && IsValidSpanId(spanId)
            ? new(Convert.FromHexString(traceId), Convert.FromHexString(spanId)) : null;

    /// <summary>Formats a native ID as lowercase hexadecimal for public APIs.</summary>
    public static string Format(byte[] id) => Convert.ToHexStringLower(id);

    /// <summary>Checks the canonical HTTP encoding for a trace ID.</summary>
    public static bool IsValidTraceId(string value) => IsHex(value, 32);

    /// <summary>Checks the canonical HTTP encoding for a span ID.</summary>
    public static bool IsValidSpanId(string value) => IsHex(value, 16);

    private static bool IsHex(string value, int length) => value.Length == length &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') && value.Any(c => c != '0');
}
