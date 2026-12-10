using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>The date interval for a dated activity query.</summary>
public record ActivityDateFilters
{
    /// <summary>The inclusive start day (YYYY-MM-DD), UTC unless the endpoint accepts a timeZone. Omit both days for the last seven days.</summary>
    [Description("The inclusive start day (YYYY-MM-DD), UTC unless the endpoint accepts a timeZone. Omit both days for the last seven days.")]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? FromDay { get; init; }

    /// <summary>The exclusive end day (YYYY-MM-DD), in the same time zone as fromDay. The interval is at most 90 days and cannot end after tomorrow.</summary>
    [Description("The exclusive end day (YYYY-MM-DD), in the same time zone as fromDay. The interval is at most 90 days and cannot end after tomorrow.")]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? ToDay { get; init; }
}
