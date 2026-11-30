namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A validated UTC calendar interval and the time at which it was evaluated.</summary>
/// <param name="FromDay">Inclusive lower UTC day.</param>
/// <param name="ToDay">Exclusive upper UTC day.</param>
/// <param name="AsOf">The server UTC time observed after acquiring the database snapshot.</param>
public sealed record ActivityWindow(DateOnly FromDay, DateOnly ToDay, DateTimeOffset AsOf)
{
    /// <summary>The inclusive start instant.</summary>
    public DateTimeOffset From => new(FromDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    /// <summary>The exclusive UTC date boundary.</summary>
    public DateTimeOffset To => new(ToDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    /// <summary>The exclusive observed upper bound, clipped to the requested UTC days.</summary>
    public DateTimeOffset ObservedTo => To < AsOf ? To : AsOf;
}
