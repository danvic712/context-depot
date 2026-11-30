using ContextDepot.Application.Shared.Exceptions;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Parsed UTC dates, or two nulls for the default range.</summary>
public sealed record ActivityDateRange(DateOnly? FromDay, DateOnly? ToDay)
{
    /// <summary>Resolves defaults and the latest permitted upper bound using the snapshot observation time.</summary>
    public ActivityWindow Resolve(DateTimeOffset asOf)
    {
        var today = DateOnly.FromDateTime(asOf.UtcDateTime);
        var tomorrow = today == DateOnly.MaxValue ? today : today.AddDays(1);
        if (FromDay is not { } from || ToDay is not { } to)
            return new(today.AddDays(-Math.Min(today.DayNumber, 6)), tomorrow, asOf);
        if (to > tomorrow) throw Invalid("toDay");
        return new(from, to, asOf);
    }

    internal static ContextDepotApplicationException Invalid(string field) => new(ApplicationErrorCodes.InvalidResourceQuery,
        new Dictionary<string, string[]> { [field] = [ApplicationErrorCodes.InvalidResourceQuery] });
}
