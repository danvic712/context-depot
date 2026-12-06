using ContextDepot.Application.ActivityRecords.Dtos;

namespace ContextDepot.Application.ActivityRecords;

/// <summary>Projects activity instants and calendar boundaries in a caller-selected time zone.</summary>
internal static class ActivityCalendar
{
    /// <summary>Resolves an IANA identifier, defaulting to UTC for existing clients.</summary>
    internal static TimeZoneInfo ResolveZone(string? id)
    {
        if (id is null or "UTC") return TimeZoneInfo.Utc;
        if (id.Length is 0 or > 128 || id.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('/' or '_' or '-' or '+')) ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) || !zone.HasIanaId)
            throw ActivityDateRange.Invalid("timeZone");
        return zone;
    }

    /// <summary>Returns the calendar date containing the observation instant in the selected zone.</summary>
    internal static DateOnly DayAt(DateTimeOffset instant, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);

    /// <summary>Returns the first valid UTC instant of the day, choosing the earlier instant at an overlap.</summary>
    internal static DateTimeOffset StartOfDay(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
        if (zone.IsAmbiguousTime(local))
            return new DateTimeOffset(local, zone.GetAmbiguousTimeOffsets(local).Max()).ToUniversalTime();
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone));
    }
}
