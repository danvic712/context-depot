namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A validated calendar interval with UTC boundaries and its observation time.</summary>
/// <param name="FromDay">Inclusive lower calendar day in the query's time zone.</param>
/// <param name="ToDay">Exclusive upper calendar day in the query's time zone.</param>
/// <param name="AsOf">The server UTC time observed after acquiring the database snapshot.</param>
public sealed record ActivityWindow(DateOnly FromDay, DateOnly ToDay, DateTimeOffset AsOf)
{
    /// <summary>The inclusive start instant.</summary>
    public DateTimeOffset From { get; init; } = new(FromDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    /// <summary>The exclusive end instant.</summary>
    public DateTimeOffset To { get; init; } = new(ToDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    /// <summary>The exclusive observed upper bound, clipped to the requested interval.</summary>
    public DateTimeOffset ObservedTo => To < AsOf ? To : AsOf;
}
