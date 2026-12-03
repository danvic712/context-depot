namespace ContextDepot.Domain.ActivityRecords;

/// <summary>Result of a matched Agent invocation.</summary>
public enum ActivityOutcome
{
    /// <summary>The tool invocation completed without error.</summary>
    Succeeded,

    /// <summary>The tool invocation returned an error or threw an exception.</summary>
    Failed,

    /// <summary>The caller or HTTP transport canceled the invocation.</summary>
    Canceled
}
