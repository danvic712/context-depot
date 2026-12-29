using ContextDepot.Application.AgentContext;
using System.ComponentModel;
using System.Text.Json;
using ContextDepot.Application.AgentSessions.Contracts;
using ContextDepot.Application.AgentSessions.Dtos;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ContextDepot.MCP.Tools;

/// <summary>MCP tools for session memory capture, lifecycle management, recall and status inspection.</summary>
/// <param name="executor">The shared MCP tool executor.</param>
/// <param name="logger">The tool logger.</param>
public sealed class SessionTools(MCPToolExecutor executor, ILogger<SessionTools> logger)
{
    /// <summary>Captures visible user and assistant dialogue for asynchronous session memory processing.</summary>
    /// <param name="service">The session capture application service.</param>
    /// <param name="schemaVersion">The capture payload schema version (1 or 2).</param>
    /// <param name="agent">The client agent identifier.</param>
    /// <param name="eventId">Stable idempotency event identifier.</param>
    /// <param name="workspace">Explicit target workspace path when `workspaceMode` is `explicit`.</param>
    /// <param name="clientSessionId">Client session identifier.</param>
    /// <param name="turnId">Client turn correlation identifier.</param>
    /// <param name="phase">Schema 1 dialogue phase.</param>
    /// <param name="content">Schema 1 dialogue content.</param>
    /// <param name="mode">Schema 2 capture mode (`message` or `turn`).</param>
    /// <param name="messages">Schema 2 visible messages.</param>
    /// <param name="sessionId">Optional bound session identifier from `session_start`.</param>
    /// <param name="expectedWorkspaceId">Optional identity guard for explicit schema 2 bindings.</param>
    /// <param name="workspaceMode">Workspace routing mode (`explicit` or `auto`).</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The MCP tool result containing the capture receipt.</returns>
    [McpServerTool(Name = "session_capture", Title = "Capture visible session memory", Destructive = false,
        Idempotent = true, UseStructuredContent = true, OutputSchemaType = typeof(SessionCaptureReceipt))]
    [Description("Submit visible dialogue only. workspaceMode defaults to explicit and requires workspace; auto requires schema 2 and omits workspace/sessionId, may abstain. Registered hosts can link a direct parent for workspace routing only. A projectSuggestion requires local user confirmation. Server may save evidence-backed summaries of durable user information; unconfirmed assistant claims are not evidence. Supply sessionId from session_start for lifecycle-managed capture; agent, clientSessionId and Workspace must match. No session is created or recalled here. Legacy unbound capture remains supported. Schema 2: mode=message requires clientSessionId, turnId and one messages item (role=user or assistant); mode=turn requires exactly [user, assistant], both nonempty, and allows omitting both native IDs. Each content is at most 20000 characters. Keep eventId stable on retry. Submit a completed visible exchange only when invoking manually. Schema 1 phase/content remains supported; do not mix it with mode/messages. Server opt-in and the current key grant are required. accepted confirms queue persistence only, not saved memory. Never send hidden instructions, reasoning, tools, attachments or transcripts. Agent/role are unverified labels. Do not also automatically context_save the same turn.")]
    public async Task<CallToolResult> CaptureAsync(ISessionCaptureAppService service,
        int schemaVersion, string agent, string eventId, string? workspace = null,
        string? clientSessionId = null, string? turnId = null, string? phase = null, string? content = null,
        string? mode = null, IReadOnlyList<SessionCaptureMessage>? messages = null, Guid? sessionId = null,
        [Description("explicit (default) requires workspace. auto requires schema 2 and omits workspace/sessionId. It waits for both phases and may ensure a root project Workspace with root creation permission or a child under an authorized parent when durable user evidence supports the project. Codex auto message calls return Hook continuation text and a structured capture receipt.")] string? workspaceMode = null,
        [Description("Optional identity check for explicit schema 2. Both the path and ID must match an authorized workspace. Omit for auto.")] Guid? expectedWorkspaceId = null,
        CancellationToken cancellationToken = default)
    {
        var receipt = await executor.ExecuteAsync(() => service.CaptureAsync(new(schemaVersion, agent, clientSessionId, turnId,
            phase, eventId, workspace, content, mode, messages, sessionId, workspaceMode, expectedWorkspaceId), cancellationToken), logger);
        if (executor.ActivityCapture is { } activity) activity.Receipt ??= receipt;
        var structured = JsonSerializer.SerializeToElement(receipt, JsonSerializerOptions.Web);
        // Codex parses the text block as Hook output. MCP clients can still read the structured receipt.
        var text = (agent, workspaceMode, mode) is ("codex", "auto", "message") ||
            agent == "codex" && mode == "message" && expectedWorkspaceId.HasValue
            ? """{"continue":true}"""
            : structured.GetRawText();
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = text }],
            StructuredContent = structured
        };
    }

    /// <summary>Reads the routing and extraction status for a capture or turn receipt.</summary>
    /// <param name="service">The capture status application service.</param>
    /// <param name="receiptId">Optional single capture receipt identifier.</param>
    /// <param name="turnReceiptId">Optional turn receipt identifier.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The capture status result.</returns>
    [McpServerTool(Name = "session_capture_status", Title = "Read capture receipt status", ReadOnly = true,
        Idempotent = true, UseStructuredContent = true)]
    [Description("Read a capture without creating a session or triggering processing. Supply exactly one of receiptId or turnReceiptId. Only the original authenticated key can query receipts; target Workspace authorization must remain valid. Reports routing, processing stage, saved Context IDs and optional per-candidate outcomes, never dialogue, evidence or model output. A skipped conflict leaves the old value active. Do not automatically resubmit it. accepted is not saved; use context_get on saved IDs to verify summaries and evidence.")]
    public Task<SessionCaptureStatusResult> CaptureStatusAsync(ISessionCaptureStatusAppService service,
        Guid? receiptId = null, Guid? turnReceiptId = null, CancellationToken cancellationToken = default) =>
        executor.ExecuteAsync(() => service.GetAsync(new(receiptId, turnReceiptId), cancellationToken), logger);

    /// <summary>Starts or retrieves a memory session bound to an authorized workspace.</summary>
    /// <param name="service">The session application service.</param>
    /// <param name="agent">The client agent identifier.</param>
    /// <param name="clientSessionId">The client session identifier.</param>
    /// <param name="workspace">The exact target workspace path.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The started or existing session binding.</returns>
    [McpServerTool(Name = "session_start", Title = "Start a memory session", Destructive = false, Idempotent = true, UseStructuredContent = true)]
    [Description("Create or retrieve a session bound to the current key and one exact existing Workspace. Stable agent/clientSessionId identify retries. Does not capture text, recall knowledge, or reopen an ended session.")]
    public Task<SessionStartResult> StartAsync(ISessionAppService service, string agent, string clientSessionId,
        string workspace, CancellationToken cancellationToken = default) =>
        executor.ExecuteAsync(() => service.StartAsync(new(agent, clientSessionId, workspace), cancellationToken), logger);

    /// <summary>Closes a memory session to new captures while allowing accepted events to finish processing.</summary>
    /// <param name="service">The session application service.</param>
    /// <param name="sessionId">The session identifier to close.</param>
    /// <param name="reason">The completion reason (`completed`, `interrupted` or `other`).</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The updated session model.</returns>
    [McpServerTool(Name = "session_end", Title = "End a memory session", Destructive = false, Idempotent = true, UseStructuredContent = true)]
    [Description("Close a session to new captures. Existing accepted events continue asynchronous processing. Does not capture a final message, force extraction, delete knowledge or end the client process. Reasons: completed, interrupted, other. Identical retries retain the original end time and reason.")]
    public Task<SessionModel> EndAsync(ISessionAppService service, Guid sessionId, string reason = "completed",
        CancellationToken cancellationToken = default) =>
        executor.ExecuteAsync(() => service.EndAsync(sessionId, reason, cancellationToken), logger);

    /// <summary>Recalls existing knowledge relevant to a query within the session's bound workspace.</summary>
    /// <param name="service">The session application service.</param>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="query">The recall query text.</param>
    /// <param name="maxTokens">Maximum retrieval token budget.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The session recall result.</returns>
    [McpServerTool(Name = AgentToolNames.Recall, Title = "Recall session-related knowledge", ReadOnly = true, Idempotent = true, UseStructuredContent = true)]
    [Description("Read existing knowledge relevant to query inside the session's authorized Workspace, using the shared bootstrap retrieval implementation. Does not start or mutate a session, capture input or inject context into any client. Ended sessions remain readable while authorized.")]
    public Task<SessionRecallResult> RecallAsync(ISessionAppService service, Guid sessionId, string query,
        int maxTokens = 1200, CancellationToken cancellationToken = default) =>
        executor.ExecuteAsync(async () =>
        {
            var result = await service.RecallAsync(sessionId, query, maxTokens, cancellationToken);
            MCPKnowledgeDelivery.Register(executor.ActivityCapture, result.Context);
            return result;
        }, logger);

    /// <summary>Reads lifecycle metadata and event processing counts for a session.</summary>
    /// <param name="service">The session application service.</param>
    /// <param name="sessionId">The session identifier.</param>
    /// <param name="receiptId">Optional capture receipt identifier to inspect.</param>
    /// <param name="cancellationToken">Cancels the asynchronous operation.</param>
    /// <returns>The session processing status result.</returns>
    [McpServerTool(Name = "session_status", Title = "Read session processing status", ReadOnly = true, Idempotent = true, UseStructuredContent = true)]
    [Description("Read lifecycle metadata and event processing counts for the current key's session. Optional receiptId returns one matching capture's diagnostic state. Never returns dialogue or secrets and never triggers processing. Ended does not imply extraction finished; saved turns do not count Context items.")]
    public Task<SessionStatusResult> StatusAsync(ISessionAppService service, Guid sessionId, Guid? receiptId = null,
        CancellationToken cancellationToken = default) =>
        executor.ExecuteAsync(() => service.StatusAsync(sessionId, receiptId, cancellationToken), logger);
}
