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

    /// <summary>The session-level result filter. Possible values are noCreated, hasCreated, hasReused, hasExclusions, unmatched, awaitingWorkspace, waiting, failed and unknown.</summary>
    [Description("The session-level result filter. Possible values are noCreated, hasCreated, hasReused, hasExclusions, unmatched, awaitingWorkspace, waiting, failed and unknown.")]
    public string? Result { get; init; }

    /// <summary>Restrict to one authorized workspace.</summary>
    [Description("Restrict to one authorized workspace.")]
    public Guid? WorkspaceId { get; init; }

    /// <summary>Only include never-bound turns.</summary>
    [Description("Only include never-bound turns.")]
    public bool UnboundOnly { get; init; }

    /// <summary>Request counts before result and reason filtering.</summary>
    [Description("Request counts before result and reason filtering.")]
    public bool IncludeOverview { get; init; }

    /// <summary>Repeated public reason codes prefixed with turn, skipped or rejected and a dot. At most 32 values.</summary>
    [Description("Repeated public reason codes prefixed with turn, skipped or rejected and a dot. At most 32 values.")]
    public string[] Reason { get; init; } = [];
}
