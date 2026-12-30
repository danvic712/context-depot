namespace ContextDepot.Application.ActivityRecords;

/// <summary>Stable filter codes shared by session queries and turn match indicators.</summary>
public static class CaptureResultFilter
{
    /// <summary>All turns have a known terminal outcome without new knowledge.</summary>
    public const string NoCreated = "noCreated";

    /// <summary>At least one turn created knowledge.</summary>
    public const string HasCreated = "hasCreated";

    /// <summary>At least one turn reused knowledge.</summary>
    public const string HasReused = "hasReused";

    /// <summary>At least one candidate was skipped or rejected.</summary>
    public const string HasExclusions = "hasExclusions";

    /// <summary>Workspace routing found no match or multiple matches.</summary>
    public const string Unmatched = "unmatched";

    /// <summary>Currently waiting for a workspace choice.</summary>
    public const string Awaiting = "awaitingWorkspace";

    /// <summary>At least one turn is still in progress.</summary>
    public const string Waiting = "waiting";

    /// <summary>At least one turn failed or ended with an incomplete pair.</summary>
    public const string Failed = "failed";

    /// <summary>At least one turn has an unknown outcome.</summary>
    public const string Unknown = "unknown";

    /// <summary>Accepts an omitted filter or one of the public wire values.</summary>
    public static bool IsValid(string? value) => value is null or NoCreated or HasCreated or HasReused or HasExclusions
        or Unmatched or Awaiting or Waiting or Failed or Unknown;
}
