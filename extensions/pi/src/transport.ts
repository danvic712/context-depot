import manifest from "../package.json" with { type: "json" };
import { Client, StreamableHTTPClientTransport, UnsupportedProtocolVersionError, SdkError, SdkErrorCode, SdkHttpError } from "@modelcontextprotocol/client";
import { withActivitySourceHeader } from "./agent-source-headers.ts";
import type { CaptureConnection } from "./CaptureConnection.ts";
import type { CapturedTurn } from "./CapturedTurn.ts";
import type { CaptureDelivery } from "./CaptureDelivery.ts";

const TOTAL_BUDGET_MS = 5_000;
const FIRST_ATTEMPT_MS = 2_000;
const MAX_IN_FLIGHT = 4;
let inFlightCount = 0;

/**
 * Delivers one turn within a shared time budget, including both host authorization checks.
 * Only a 2026-07-28 peer may receive the turn. Never retry a write over a legacy connection.
 */
export async function deliverTurn(
  connection: CaptureConnection,
  agent: string,
  turn: CapturedTurn,
  hostSignal: AbortSignal | undefined,
  canSend: () => Promise<boolean>,
  assertion?: string,
): Promise<CaptureDelivery> {
  if (inFlightCount >= MAX_IN_FLIGHT) return { outcome: "busy" };
  inFlightCount++;

  const startedAt = Date.now();
  const deadline = startedAt + TOTAL_BUDGET_MS;
  let outcome: CaptureDelivery = { outcome: "unknown" };
  try {
    for (let attempt = 0; attempt < 2; attempt++) {
      if (hostSignal?.aborted) return { outcome: "cancelled" };
      const remaining = deadline - Date.now();
      if (remaining <= 0) return outcome;
      const attemptBudget = Math.min(attempt === 0 ? FIRST_ATTEMPT_MS : TOTAL_BUDGET_MS - FIRST_ATTEMPT_MS, remaining);
      const controller = new AbortController();
      const abortFromHost = () => controller.abort(hostSignal?.reason);
      hostSignal?.addEventListener("abort", abortFromHost, { once: true });
      const timeout = setTimeout(() => controller.abort(new Error("capture_attempt_timeout")), attemptBudget);

      let client: Client | undefined;
      try {
        if (!await authorized(canSend, controller.signal)) return { outcome: "cancelled" };
        const endpoint = new URL(connection.endpoint);
        const transport = new StreamableHTTPClientTransport(endpoint, {
          requestInit: {
            headers: connection.headers,
            signal: controller.signal,
          },
          redirectPolicy: "same-origin",
          fetch: async (input, init) => {
            const request = input instanceof Request ? input : undefined;
            const { headers } = withActivitySourceHeader({
              endpoint: request?.url ?? String(input),
              boundEndpoint: endpoint,
              sender: agent,
              headers: init?.headers ?? request?.headers ?? {},
              declaredHeaderNames: connection.headers.keys(),
            });
            headers.delete("X-ContextDepot-Continuity");
            if (assertion && connection.host && !connection.project && headers.get("mcp-method") === "tools/call") {
              if (new URL(request?.url ?? String(input)).href !== endpoint.href ||
                  !await authorized(canSend,controller.signal)) throw new Error("Host state changed");
              headers.set("X-ContextDepot-Continuity",assertion);
            }
            return globalThis.fetch(input, {
              ...init,
              headers,
              signal: init?.signal ? AbortSignal.any([controller.signal, init.signal]) : controller.signal,
              redirect: "error",
            });
          },
        });
        client = new Client(
          { name: "context-depot-pi-session-memory", version: manifest.version },
          { listMaxPages: 20, versionNegotiation: { mode: { pin: "2026-07-28" } } },
        );
        await client.connect(transport, requestOptions(controller.signal, attemptBudget));
        if (client.getProtocolEra() !== "modern") return { outcome: "unavailable" };

        if (!await hasCaptureTool(client, controller.signal, attemptBudget, !!connection.project)) {
          return { outcome: "unavailable" };
        }

        // A host reload or disconnect may have happened while the MCP connection was opening.
        if (!await authorized(canSend, controller.signal)) return { outcome: "cancelled" };
        const result = await client.callTool({
          name: "session_capture",
          arguments: {
            schemaVersion: 2,
            agent,
            eventId: turn.eventId,
            clientSessionId: turn.clientSessionId,
            turnId: turn.turnId,
            ...(connection.project ? { workspaceMode: "explicit", ...connection.project } : { workspaceMode: "auto" }),
            mode: "turn",
            messages: turn.messages,
          },
        }, requestOptions(controller.signal, attemptBudget));

        if (result.isError) return { outcome: "rejected" };
        const receipt = parseReceipt(result.structuredContent, result.content, !!connection.project);
        if (!receipt) return { outcome: "rejected" };
        if (receipt.status !== "accepted" && receipt.status !== "skipped") return { outcome: "rejected" };
        outcome = { outcome: receipt.status, receiptId: receipt.receiptId, turnReceiptId: receipt.turnReceiptId };
        const hint = isRecord(result.structuredContent) ? result.structuredContent.projectSuggestion : undefined;
        if (assertion && receipt.status === "accepted" && isRecord(hint) &&
            typeof hint.id === "string" && /^[a-f0-9-]{36}$/i.test(hint.id) &&
            typeof hint.path === "string" && /^[\p{L}\p{N}._/-]{1,500}$/u.test(hint.path) &&
            typeof hint.confirmations === "number" && Number.isInteger(hint.confirmations) && hint.confirmations >= 3)
          outcome = { ...outcome, suggestion: {id:hint.id,path:hint.path,confirmations:hint.confirmations} };
        return outcome;
      } catch (error) {
        if (hostSignal?.aborted) return { outcome: "cancelled" };
        if (error instanceof UnsupportedProtocolVersionError ||
            (error instanceof SdkError && error.code === SdkErrorCode.ListPaginationExceeded)) return { outcome: "unavailable" };
        if (error instanceof SdkHttpError && [401, 403].includes(error.status)) return { outcome: "rejected" };
        if (error instanceof SdkError && !(error instanceof SdkHttpError) &&
            error.code === SdkErrorCode.EraNegotiationFailed && error.cause === undefined) return { outcome: "unavailable" };
        outcome = { outcome: "unknown" };
        if (attempt === 0 && (controller.signal.aborted || isRetryable(error))) continue;
        return outcome;
      } finally {
        clearTimeout(timeout);
        hostSignal?.removeEventListener("abort", abortFromHost);
        await client?.close().catch(() => undefined);
      }
    }
    return outcome;
  } finally {
    inFlightCount--;
  }
}

/** Stop waiting for host configuration reads on cancellation, even if the host cannot abort its read. */
async function authorized(canSend: () => Promise<boolean>, signal: AbortSignal): Promise<boolean> {
  signal.throwIfAborted();
  let abort: () => void;
  const cancelled = new Promise<never>((_, reject) => {
    abort = () => reject(signal.reason);
    signal.addEventListener("abort", abort, { once: true });
  });
  try {
    const granted = await Promise.race([canSend(), cancelled]);
    signal.throwIfAborted();
    return granted;
  } finally {
    signal.removeEventListener("abort", abort!);
  }
}

async function hasCaptureTool(client: Client, signal: AbortSignal, attemptBudget: number, pinned: boolean): Promise<boolean> {
  // Without a cursor the SDK aggregates pages up to the client's listMaxPages limit.
  const result = await client.listTools({}, requestOptions(signal, attemptBudget));
  return result.tools.some(tool => tool.name === "session_capture" &&
    (!pinned || Object.hasOwn(tool.inputSchema.properties ?? {}, "expectedWorkspaceId")));
}

function requestOptions(signal: AbortSignal, attemptBudget: number) {
  return { signal, timeout: Math.max(1, Math.min(attemptBudget, TOTAL_BUDGET_MS - FIRST_ATTEMPT_MS)) };
}

function parseReceipt(
  structured: unknown,
  content: unknown,
  pinned: boolean,
): { status: string; receiptId: string; turnReceiptId?: string } | undefined {
  let value = structured;
  if (!isRecord(value)) {
    const text = Array.isArray(content)
      ? content.find((item): item is { type: string; text?: string } =>
        isRecord(item) && item.type === "text" && typeof item.text === "string")?.text
      : undefined;
    if (!text) return undefined;
    try {
      value = JSON.parse(text);
    } catch {
      return undefined;
    }
  }
  if (!isRecord(value) || typeof value.status !== "string" ||
      typeof value.receiptId !== "string") return undefined;
  if (pinned && value.turnReceiptId == null) return { status: value.status, receiptId: value.receiptId };
  if (typeof value.turnReceiptId !== "string") return undefined;
  return { status: value.status, receiptId: value.receiptId, turnReceiptId: value.turnReceiptId };
}

function isRetryable(error: unknown): boolean {
  if (error instanceof SdkError && error.cause instanceof TypeError) return true;
  if (error instanceof SdkHttpError && [502, 503, 504].includes(error.status)) return true;
  if (!isRecord(error)) return error instanceof TypeError;
  const name = error.name;
  const code = error.code ?? error.status;
  return name === "AbortError" || name === "TimeoutError" || code === SdkErrorCode.RequestTimeout ||
    [502, 503, 504].includes(typeof code === "number" ? code : -1) || error instanceof TypeError;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}
