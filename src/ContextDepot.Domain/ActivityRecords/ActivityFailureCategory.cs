namespace ContextDepot.Domain.ActivityRecords;

/// <summary>Allowlisted failure metadata without error text.</summary>
public enum ActivityFailureCategory
{
    /// <summary>Invalid or missing tool arguments or query parameters.</summary>
    InvalidArgument,

    /// <summary>Access to the target workspace was denied.</summary>
    WorkspaceDenied,

    /// <summary>The requested resource was not found.</summary>
    NotFound,

    /// <summary>A concurrency or uniqueness conflict occurred.</summary>
    Conflict,

    /// <summary>An unclassified tool or dependency error occurred.</summary>
    ToolError
}
