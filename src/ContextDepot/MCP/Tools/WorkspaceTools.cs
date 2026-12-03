using ContextDepot.Application.Workspaces.Enums;
using System.ComponentModel;
using ContextDepot.Application.Shared.Exceptions;
using ContextDepot.Application.Workspaces.Contracts;
using ContextDepot.Application.Workspaces.Dtos;
using ModelContextProtocol.Server;

namespace ContextDepot.MCP.Tools;

/// <summary>MCP tools for listing, creating, updating and ensuring workspaces.</summary>
/// <param name="executor">The shared MCP tool executor.</param>
/// <param name="logger">The tool logger.</param>
public sealed class WorkspaceTools(MCPToolExecutor executor, ILogger<WorkspaceTools> logger)
{
    /// <summary>Lists workspaces visible to the authenticated access key.</summary>
    /// <param name="service">The workspace application service.</param>
    /// <param name="parentPath">Optional parent workspace path filter.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The visible workspace models.</returns>
    [McpServerTool(Name = "workspace_list", Title = "List workspaces", ReadOnly = true, Idempotent = true,
        UseStructuredContent = true)]
    [Description(
        "List the workspaces visible to this access key. Ordinary task retrieval does not require this call.")]
    public async Task<IReadOnlyList<WorkspaceModel>> ListAsync(IWorkspaceAppService service, string? parentPath = null,
        CancellationToken cancellationToken = default)
    {
        return await executor.ExecuteAsync(
            () => service.ListAsync(parentPath, cancellationToken),
            logger);
    }

    /// <summary>Creates, updates or ensures a workspace path within the caller's authorized scope.</summary>
    /// <param name="service">The workspace application service.</param>
    /// <param name="path">The target workspace path.</param>
    /// <param name="name">The workspace display name.</param>
    /// <param name="description">Optional workspace description.</param>
    /// <param name="metadataJson">Optional JSON object metadata.</param>
    /// <param name="createMissingParents">Whether missing parent workspaces may be created in `upsert` mode.</param>
    /// <param name="mode">The write mode (`upsert` or `ensure`).</param>
    /// <param name="subject">Required subject descriptor when `mode` is `ensure`.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The resulting workspace and optional ensure outcome.</returns>
    [McpServerTool(Name = "workspace_upsert", Title = "Create or update workspace", Destructive = false,
        UseStructuredContent = true)]
    [Description(
        "Create or update a stable Workspace path. Use mode=ensure with a declared subject to bind or reuse an authorized target, or atomically create and grant a new Workspace. Ensure never overwrites existing management fields and requires an existing parent. Creation does not grant access to existing ungranted Workspaces.")]
    public async Task<WorkspaceWriteResult> UpsertAsync(IWorkspaceAppService service, string path, string name,
        string? description = null, string metadataJson = "{}", bool createMissingParents = false,
        WorkspaceUpsertMode mode = WorkspaceUpsertMode.Upsert, WorkspaceSubject? subject = null,
        CancellationToken cancellationToken = default)
    {
        return await executor.ExecuteAsync(async () =>
        {
            if (!Enum.IsDefined(mode) || mode == WorkspaceUpsertMode.Ensure && (subject is null || createMissingParents) ||
                mode == WorkspaceUpsertMode.Upsert && subject is not null)
                throw new ContextDepotApplicationException(ApplicationErrorCodes.InvalidRequest);
            return mode == WorkspaceUpsertMode.Ensure
                ? await service.EnsureAsync(new(subject!, path, name, description, metadataJson), cancellationToken)
                : new WorkspaceWriteResult(await service.UpsertAsync(new(path, name, description, metadataJson, createMissingParents), cancellationToken));
        }, logger);
    }
}
