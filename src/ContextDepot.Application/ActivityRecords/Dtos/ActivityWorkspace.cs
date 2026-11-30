namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A historical workspace reference with current display metadata, if available.</summary>
/// <param name="Id">The workspace identifier.</param>
/// <param name="Path">The current workspace path, if available.</param>
/// <param name="Label">The current workspace name, if available.</param>
public sealed record ActivityWorkspace(Guid Id, string? Path, string? Label);
