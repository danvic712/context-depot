namespace ContextDepot.Application.Reviews;

/// <summary>Minimal protected attribution for a skipped candidate, never included in the receipt.</summary>
public sealed record ReviewBasis(int Index, string Reason, string? Origin, Dictionary<Guid, string> Targets, bool Truncated, int? Group = null);
