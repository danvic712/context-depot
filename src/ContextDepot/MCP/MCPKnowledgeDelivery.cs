using ContextDepot.Domain.ActivityRecords;
using ContextDepot.Application.ActivityRecords;
using ContextDepot.Application.Bootstrap.Dtos;
using ContextDepot.Application.Contexts.Dtos;

namespace ContextDepot.MCP;

internal static class MCPKnowledgeDelivery
{
    public static void Register(ActivityCallCapture? capture, BootstrapResult? result)
    {
        if (capture is null || result is null)
            return;

        foreach (var context in result.Contexts)
            capture.Add(new(context.WorkspaceId, context.Id, KnowledgePresentation.ContextResult));
        foreach (var document in result.Documents)
            capture.Add(new(document.WorkspaceId, document.DocumentId, KnowledgePresentation.Excerpt, document.IndexedContentHash));
    }

    public static void Register(ActivityCallCapture? capture, ContextSearchResult result)
    {
        if (capture is null)
            return;

        foreach (var context in result.Contexts)
            capture.Add(new(context.WorkspaceId, context.ContextId, KnowledgePresentation.ContextResult));
        foreach (var document in result.Documents)
            capture.Add(new(document.WorkspaceId, document.DocumentId, KnowledgePresentation.Excerpt, document.IndexedContentHash));
    }
}
