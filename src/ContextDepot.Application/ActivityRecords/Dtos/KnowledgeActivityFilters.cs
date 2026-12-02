using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Optional date and version filters for knowledge delivery history.</summary>
public sealed record KnowledgeActivityFilters : ActivityDateFilters
{
    /// <summary>Document version selector: all (default), unknown, or a full SHA-256 hash. Contexts accept only all.</summary>
    [Description("Document version selector: all (default), unknown, or a full SHA-256 hash. Contexts accept only all.")]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Version { get; init; }
}
