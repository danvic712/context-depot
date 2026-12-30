namespace ContextDepot.Application.AgentSessions.Enums;

/// <summary>Persisted route outcome. Only Resolved permits promotion into an existing workspace.</summary>
public enum RouteCompletion
{
    LeaseLost,
    Resolved,
    Committed,
    Paused,
    Expired,
    Unauthorized,
    Sensitive,
    NoMemory,
    NoMatch,
    Ambiguous,
    BudgetDeferred,
    TransientFailure,
    PermanentFailure,
    AwaitingWorkspace,
    RetryExhausted
}
