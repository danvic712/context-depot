using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>The date interval for a dated activity query.</summary>
public record ActivityDateFilters
{
    /// <summary>The inclusive UTC start day, formatted as YYYY-MM-DD; omit both days for the default last seven days.</summary>
    [Description("The inclusive UTC start day, formatted as YYYY-MM-DD; omit both days for the default last seven days.")]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? FromDay { get; init; }

    /// <summary>The exclusive UTC end day, formatted as YYYY-MM-DD; the interval is at most 90 days and ends no later than tomorrow.</summary>
    [Description("The exclusive UTC end day, formatted as YYYY-MM-DD; the interval is at most 90 days and ends no later than tomorrow.")]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? ToDay { get; init; }
}
