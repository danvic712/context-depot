namespace ContextDepot.Application.Workspaces.Dtos;

/// <summary>Identifies a reviewed subtree and counts all knowledge, including archived items.</summary>
public sealed record WorkspaceDeletionPreview(string Path, int Descendants, int Contexts, int Documents, string Revision);
