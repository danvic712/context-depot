using System.ComponentModel;

namespace ContextDepot.Application.Reviews.Dtos;

/// <summary>Trusted management contract for command data. Identifiers are scoped to the authorized workspace.</summary>
public sealed record ReviewCommand(
    [property: Description("Optimistic issue version. Refresh before resubmitting a stale decision.")]
    int Version,
    [property: Description("One of correct, adopt, keep, dismiss, snooze, archive or supplement.")]
    string Action,
    [property: Description("Selected current knowledge identifier, scoped to this issue workspace.")]
    Guid? TargetId = null,
    [property: Description("Authorized record body, or user-entered text for correct and supplement only.")]
    string? Content = null,
    [property: Description("Delay in days for snooze only, either 1 or 7.")]
    int? Days = null,
    [property: Description("Required only for an independent supplemental fact.")]
    bool CoexistenceConfirmed = false,
    [property: Description("Explicit acknowledgement after verifying an ambiguous target.")]
    bool TargetConfirmed = false,
    [property: Description("Short-lived selection proof from the latest authorized detail.")]
    string? TargetToken = null,
    [property: Description("Client UUID reused for retries of the same decision.")]
    Guid? RequestId = null,
    [property: Description("Time-limited proof of the exact previewed command, required on commit.")]
    string? PreviewToken = null);
