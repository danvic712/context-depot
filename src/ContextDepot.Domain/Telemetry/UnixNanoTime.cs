namespace ContextDepot.Domain.Telemetry;

/// <summary>Converts between UTC timestamps and signed OTLP nanoseconds without overflowing.</summary>
public static class UnixNanoTime
{
    /// <summary>Converts a representable timestamp; overflow is rejected.</summary>
    public static long FromUtc(DateTimeOffset utc) => checked((utc.UtcTicks - DateTimeOffset.UnixEpoch.Ticks) * 100);

    /// <summary>Converts a timestamp to an inclusive lower or exclusive upper bound for persisted values.</summary>
    public static long Bound(DateTimeOffset utc)
    {
        var ticks = utc.UtcTicks - DateTimeOffset.UnixEpoch.Ticks;
        return ticks <= 0 ? 0 : ticks > long.MaxValue / 100 ? long.MaxValue : ticks * 100;
    }

    /// <summary>Converts to UTC at the available .NET 100-nanosecond resolution.</summary>
    public static DateTimeOffset ToUtc(long nanos) => DateTimeOffset.UnixEpoch.AddTicks(nanos / 100);
}
