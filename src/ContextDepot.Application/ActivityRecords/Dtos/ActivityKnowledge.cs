using System.ComponentModel;

namespace ContextDepot.Application.ActivityRecords.Dtos;

/// <summary>A reference to delivered knowledge, without content.</summary>
/// <param name="Type">The knowledge kind: context or document.</param>
/// <param name="Id">The knowledge identifier.</param>
/// <param name="Title">The current title, if available.</param>
/// <param name="Workspace">The workspace that owned the delivered knowledge.</param>
public sealed record ActivityKnowledge(
    [property: Description("The knowledge kind: context or document.")] string Type,
    [property: Description("The knowledge identifier.")] Guid Id,
    [property: Description("The current title, if available.")] string? Title,
    [property: Description("The workspace that owned the delivered knowledge.")] ActivityWorkspace Workspace);
