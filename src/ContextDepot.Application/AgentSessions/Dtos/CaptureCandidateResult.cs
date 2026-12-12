namespace ContextDepot.Application.AgentSessions.Dtos;

/// <summary>Public candidate decision, without prior knowledge identifiers or source text.</summary>
public sealed record CaptureCandidateResult(int Index, string Outcome, string? Reason = null);
