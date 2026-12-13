using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for result data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewResult(
    [property: Description("Identifier for the issue or target described here.")]
    Guid Id,
    [property: Description("Effective state. The closed filter includes resolved, dismissed and obsolete.")]
    string Status,
    [property: Description("Optimistic issue version. Refresh before resubmitting a stale decision.")]
    int Version,
    [property: Description("One of correct, adopt, keep, dismiss, snooze, archive or supplement.")]
    string Action,
    [property: Description("UTC time of the recorded decision.")]
    DateTimeOffset ActedAt,
    [property: Description("Selected current knowledge identifier, scoped to this issue workspace.")]
    Guid? TargetId,
    [property: Description("Identifier of newly created knowledge, if applicable.")]
    Guid? ResultContextId,
    [property: Description("UTC instant when a deferred issue becomes due.")]
    DateTimeOffset? RemindAt,
    [property: Description("Request identifier used to reconcile a lost decision response.")]
    Guid RequestId);
