namespace ContextDepot.Application.AgentSessions.Dtos;

/// <summary>Authorized target repeatedly selected by a manager, never an automatic binding.</summary>
public sealed record ProjectSuggestion(Guid Id, string Path, int Confirmations);
