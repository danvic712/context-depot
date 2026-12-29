using ContextDepot.Domain.Contexts;
using ContextDepot.Domain.Documents;
using ContextDepot.Domain.Access;

namespace ContextDepot.Domain.Workspaces;

public sealed class Workspace
{
    private Workspace()
    {
    }

    public Workspace(Guid id, Guid? parentWorkspaceId, string name, string slug, string? description, DateTimeOffset now, string? storagePath = null)
    {
        Id = id;
        StoragePath = storagePath ?? $"workspaces/{id:N}";
        ParentWorkspaceId = parentWorkspaceId;
        Name = name;
        Slug = slug;
        Description = description;
        CreatedAt = now;
        UpdatedAt = now;
        MetadataJson = "{}";
    }

    public Guid Id { get; private set; }

    public Guid? ParentWorkspaceId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string StoragePath { get; private set; } = string.Empty;

    public string Slug { get; private set; } = string.Empty;

    /// <summary>Explicit project spellings for capture routing only.</summary>
    public string[] ProjectAliases { get; private set; } = [];

    /// <summary>Replace confirmed spellings without changing the workspace identity.</summary>
    public void SetProjectAliases(string[] aliases) => ProjectAliases = aliases;

    public string? Description { get; private set; }

    public string MetadataJson { get; private set; } = "{}";

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Workspace? ParentWorkspace { get; private set; }

    public ICollection<Workspace> Children { get; } = new List<Workspace>();

    public ICollection<ContextItem> ContextItems { get; } = new List<ContextItem>();

    public ICollection<Document> Documents { get; } = new List<Document>();

    public ICollection<WorkspaceAccessGrant> AccessKeyGrants { get; } = new List<WorkspaceAccessGrant>();

    public void Update(string name, string? description, string metadataJson, DateTimeOffset now)
    {
        if (Name != name) ProjectAliases = [];
        Name = name;
        Description = description;
        MetadataJson = metadataJson;
        UpdatedAt = now;
    }

    public void UpdateDetails(string name, string slug, string? description, DateTimeOffset now)
    {
        if (Slug != slug) ProjectAliases = [];
        Slug = slug;
        Update(name, description, MetadataJson, now);
    }
}
