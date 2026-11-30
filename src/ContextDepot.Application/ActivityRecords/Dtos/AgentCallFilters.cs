using System.ComponentModel.DataAnnotations;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Optional filters for the call list.</summary>
public sealed record AgentCallFilters : ActivityDateFilters
{
    /// <summary>The exact historical access key identifier.</summary>
    public Guid? AccessKeyId { get; init; }

    /// <summary>The agent tag; unknown selects calls without a valid tag.</summary>
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? AgentSource { get; init; }

    /// <summary>The exact registered tool name recorded on the call.</summary>
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? ToolName { get; init; }

    /// <summary>The exact outcome: succeeded, failed or canceled.</summary>
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Outcome { get; init; }
}
