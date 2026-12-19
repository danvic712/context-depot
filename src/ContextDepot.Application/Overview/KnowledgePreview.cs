namespace ContextDepot.Application.Overview;

/// <summary>
/// Contains canonical knowledge content and the revision used for optimistic concurrency.
/// </summary>
/// <param name="Id">
/// The context or document identifier.
/// </param>
/// <param name="Type">
/// The resource type: context or document.
/// </param>
/// <param name="Title">
/// The display title, including the resource-specific fallback when no title was saved.
/// </param>
/// <param name="Workspace">
/// The full path of the workspace that owns the resource.
/// </param>
/// <param name="Content">
/// The canonical content to render as Markdown.
/// </param>
/// <param name="UpdatedAt">
/// The precise observed revision required for revision-checked deletion.
/// </param>
/// <param name="WorkspaceName">The readable owning workspace's display name, when available.</param>
/// <param name="ContentHash">Document revision for checking the indexed hit against the canonical preview.</param>
/// <param name="CanMove">Whether the resource is active and eligible for transfer.</param>
public sealed record KnowledgePreview(Guid Id, string Type, string Title, string Workspace,
    string Content, DateTimeOffset UpdatedAt, string? WorkspaceName = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? ContentHash = null, bool CanMove = false);
