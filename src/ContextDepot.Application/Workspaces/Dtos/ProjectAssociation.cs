using System.ComponentModel;

namespace ContextDepot.Application.Workspaces.Dtos;

/// <summary>Management-only project spellings and descriptive routing keywords.</summary>
public sealed record ProjectAssociation(
    [property: Description("Up to 12 confirmed project spellings, each at most 80 characters.")] string[] Aliases,
    [property: Description("Workspace description including optional business and technical keywords.")] string? Description,
    [property: Description("UTC modification timestamp returned by the last read.")] DateTimeOffset UpdatedAt);
