using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Optional filters for the call list.</summary>
public sealed record AgentCallFilters : ActivityDateFilters
{
    /// <summary>The exact historical access key identifier.</summary>
    [Description("The exact historical access key identifier.")]
    public Guid? AccessKeyId { get; init; }

    /// <summary>The agent tag; unknown selects calls without a valid tag.</summary>
    [Description("The agent tag; unknown selects calls without a valid tag.")]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? AgentSource { get; init; }

    /// <summary>The exact registered tool name recorded on the call.</summary>
    [Description("The exact registered tool name recorded on the call.")]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? ToolName { get; init; }

    /// <summary>The exact outcome: succeeded, failed or canceled.</summary>
    [Description("The exact outcome: succeeded, failed or canceled.")]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Outcome { get; init; }
}
