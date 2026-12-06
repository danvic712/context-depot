using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Optional filters for the call list.</summary>
public sealed record AgentCallFilters : ActivityDateFilters
{
    /// <summary>The IANA time zone in which the day fields are interpreted; defaults to UTC.</summary>
    [Description("IANA time zone for fromDay and toDay, for example Asia/Shanghai. Defaults to UTC.")]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? TimeZone { get; init; }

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

    /// <summary>The returned knowledge type: context or document. Requires knowledgeId.</summary>
    [Description("The returned knowledge type: context or document. Requires knowledgeId.")]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? KnowledgeType { get; init; }

    /// <summary>The UUID of the returned knowledge. Requires knowledgeType.</summary>
    [Description("The UUID of the returned knowledge. Requires knowledgeType.")]
    public Guid? KnowledgeId { get; init; }

    /// <summary>The returned version: all (default), or for documents, unknown or a 64-digit hexadecimal SHA-256 hash. Requires knowledgeType and knowledgeId.</summary>
    [Description("The returned version: all (default), or for documents, unknown or a 64-digit hexadecimal SHA-256 hash. Requires knowledgeType and knowledgeId.")]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Version { get; init; }
}
