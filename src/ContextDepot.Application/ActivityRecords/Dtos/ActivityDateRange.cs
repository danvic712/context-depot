using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Parsed calendar dates in the requested time zone, or two nulls for the default range.</summary>
/// <param name="FromDay">Inclusive lower calendar day.</param>
/// <param name="ToDay">Exclusive upper calendar day.</param>
/// <param name="TimeZone">The selected time zone; null preserves UTC for other activity queries.</param>
public sealed record ActivityDateRange(DateOnly? FromDay, DateOnly? ToDay, TimeZoneInfo? TimeZone = null)
{
    /// <summary>Resolves defaults and the latest permitted upper bound using the snapshot observation time.</summary>
    public ActivityWindow Resolve(DateTimeOffset asOf)
    {
        var zone = TimeZone ?? TimeZoneInfo.Utc;
        var today = ActivityCalendar.DayAt(asOf, zone);
        var tomorrow = today == DateOnly.MaxValue ? today : today.AddDays(1);
        var from = FromDay ?? today.AddDays(-Math.Min(today.DayNumber, 6));
        var to = ToDay ?? tomorrow;
        if (to > tomorrow) throw Invalid("toDay");
        return new(from, to, asOf)
        {
            From = ActivityCalendar.StartOfDay(from, zone),
            To = ActivityCalendar.StartOfDay(to, zone)
        };
    }

    internal static ContextDepotApplicationException Invalid(string field) => new(ApplicationErrorCodes.InvalidResourceQuery,
        new Dictionary<string, string[]> { [field] = [ApplicationErrorCodes.InvalidResourceQuery] });
}
