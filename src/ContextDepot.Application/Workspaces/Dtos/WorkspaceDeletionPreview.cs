using System.ComponentModel;

namespace ContextDepot.Application.Workspaces.Dtos;

/// <summary>Identifies the reviewed subtree, including archived knowledge.</summary>
/// <param name="Path">Full path of the workspace selected for removal.</param>
/// <param name="Descendants">Number of nested workspaces, excluding the selected workspace.</param>
/// <param name="Contexts">Structured contexts throughout the subtree, including archived contexts.</param>
/// <param name="Documents">Documents throughout the subtree, including archived documents.</param>
/// <param name="Revision">Opaque revision to pass unchanged to DELETE. Obtain a new preview after a conflict.</param>
public sealed record WorkspaceDeletionPreview(
    [property: Description("Full path of the selected workspace.")] string Path,
    [property: Description("All descendants, excluding the selected workspace.")] int Descendants,
    [property: Description("Contexts in the subtree, including archived contexts.")] int Contexts,
    [property: Description("Documents in the subtree, including archived documents.")] int Documents,
    [property: Description("Opaque revision required by DELETE. Refresh the preview after HTTP 409.")] string Revision);
