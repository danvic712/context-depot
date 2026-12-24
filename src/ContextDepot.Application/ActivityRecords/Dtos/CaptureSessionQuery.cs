using ContextDepot.Application.Shared.Dtos;
namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Local calendar bounds, capture host, original key and session-level result filter.</summary>
public sealed record CaptureSessionQuery : PaginationQuery
{
    /// <summary>Inclusive calendar day, default today.</summary>
    public string? FromDay { get; init; }
    /// <summary>Exclusive calendar day.</summary>
    public string? ToDay { get; init; }
    /// <summary>Browser IANA time zone.</summary>
    public string? TimeZone { get; init; }
    /// <summary>codex, pi, thinkrail or unknown.</summary>
    public string? Source { get; init; }
    /// <summary>Original access key identifier.</summary>
    public Guid? AccessKeyId { get; init; }
    /// <summary>noCreated, hasCreated, hasExclusions, unmatched, waiting, failed or unknown.</summary>
    public string? Result { get; init; }
}
