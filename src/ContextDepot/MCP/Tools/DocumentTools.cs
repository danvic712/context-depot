using ContextDepot.Application.AgentContext;
using ContextDepot.Domain.ActivityRecords;
using System.ComponentModel;
using ContextDepot.Application.Documents.Contracts;
using ContextDepot.Application.Documents.Dtos;
using ModelContextProtocol.Server;

namespace ContextDepot.MCP.Tools;

/// <summary>MCP tools for creating, updating, reading and archiving canonical Markdown documents.</summary>
/// <param name="executor">The shared MCP tool executor.</param>
/// <param name="logger">The tool logger.</param>
public sealed class DocumentTools(MCPToolExecutor executor, ILogger<DocumentTools> logger)
{
    /// <summary>Creates or updates a canonical Markdown document in an authorized workspace.</summary>
    /// <param name="service">The document application service.</param>
    /// <param name="workspace">The target workspace path.</param>
    /// <param name="path">The document path within the workspace.</param>
    /// <param name="title">The document title.</param>
    /// <param name="content">The full Markdown content.</param>
    /// <param name="expectedContentHash">Optional concurrency hash required when overwriting changed content.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The saved document metadata and link validation result.</returns>
    [McpServerTool(Name = "document_upsert", Title = "Write canonical Markdown", Destructive = false,
        UseStructuredContent = true)]
    [Description(
        "Create or update canonical Markdown. Updates require the latest content hash when changed. " +
        "For same-Workspace document links, prefer [label](/known/path.md#heading) using actual saved paths. " +
        "Unsafe link protocols and invalid paths reject the entire write with linkErrors. " +
        "Success returns linkValidation.warnings for missing/archived targets or missing headings; save targets, fix links, " +
        "then document_get the source to recheck. Warnings do not mean the write failed.")]
    public async Task<DocumentModel> UpsertAsync(
        IDocumentAppService service,
        string workspace,
        string path,
        string title,
        string content,
        string? expectedContentHash = null,
        CancellationToken cancellationToken = default)
    {
        return await executor.ExecuteAsync(
            () => service.UpsertAsync(new UpsertDocumentCommand(workspace, path, title, content, expectedContentHash),
                cancellationToken),
            logger);
    }

    /// <summary>Reads the full canonical Markdown content and current link validation for a known document identifier.</summary>
    /// <param name="service">The document application service.</param>
    /// <param name="documentId">The document identifier.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The full document content and metadata, or <see langword="null"/> when not found.</returns>
    [McpServerTool(Name = AgentToolNames.DocumentGet, Title = "Read canonical Markdown", ReadOnly = true, Idempotent = true,
        UseStructuredContent = true)]
    [Description(
        "Read known canonical Markdown by ID when the full document is needed. " +
        "metadata.linkValidation rechecks current link targets and headings; use it after a related document batch " +
        "or to confirm a link fix. Ordinary tasks should prefer context_bootstrap excerpts.")]
    public async Task<DocumentContentModel?> GetAsync(IDocumentAppService service, Guid documentId,
        CancellationToken cancellationToken = default)
    {
        return await executor.ExecuteAsync(async () =>
        {
            var result = await service.GetAsync(documentId, cancellationToken);
            if (result is not null)
                executor.ActivityCapture?.Add(new(result.Metadata.WorkspaceId, result.Metadata.Id,
                    KnowledgePresentation.FullDocument, result.ContentHash));
            return result;
        }, logger);
    }

    /// <summary>Archives a known Markdown document while retaining its canonical file on disk.</summary>
    /// <param name="service">The document application service.</param>
    /// <param name="documentId">The document identifier to archive.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The archive confirmation result.</returns>
    [McpServerTool(Name = "document_archive", Title = "Archive Markdown", Destructive = true,
        UseStructuredContent = true)]
    [Description("Archive a known Markdown document in an authorized workspace and retain its canonical file.")]
    public async Task<ArchiveDocumentResult> ArchiveAsync(IDocumentAppService service, Guid documentId,
        CancellationToken cancellationToken = default)
    {
        return await executor.ExecuteAsync(async () =>
        {
            await service.ArchiveAsync(documentId, cancellationToken);
            return new ArchiveDocumentResult(true, documentId);
        }, logger);
    }
}
