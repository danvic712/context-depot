using System.ComponentModel;
using ContextDepot.Application.Shared.Dtos;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>Local calendar bounds, capture host, original key and session-level result filter.</summary>
public sealed record CaptureSessionQuery : PaginationQuery
{
    /// <summary>The inclusive local start day (YYYY-MM-DD). Omit both dates to query today.</summary>
    [Description("The inclusive local start day (YYYY-MM-DD). Omit both dates to query today.")]
    public string? FromDay { get; init; }

    /// <summary>The exclusive local end day (YYYY-MM-DD). Supply both dates together.</summary>
    [Description("The exclusive local end day (YYYY-MM-DD). Supply both dates together.")]
    public string? ToDay { get; init; }

    /// <summary>The browser's IANA time zone identifier.</summary>
    [Description("The browser's IANA time zone identifier.")]
    public string? TimeZone { get; init; }

    /// <summary>The capture host. Possible values are codex, pi, thinkrail and unknown.</summary>
    [Description("The capture host. Possible values are codex, pi, thinkrail and unknown.")]
    public string? Source { get; init; }

    /// <summary>The identifier of the access key used for the original call.</summary>
    [Description("The identifier of the access key used for the original call.")]
    public Guid? AccessKeyId { get; init; }

    /// <summary>The session-level result filter. Possible values are noCreated, hasCreated, hasExclusions, unmatched, waiting, failed and unknown.</summary>
    [Description("The session-level result filter. Possible values are noCreated, hasCreated, hasExclusions, unmatched, waiting, failed and unknown.")]
    public string? Result { get; init; }
}
