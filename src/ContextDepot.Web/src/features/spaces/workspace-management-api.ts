import {
  responseRecord,
  responseText,
  responseCount,
} from "@/lib/response-values";
import { httpRequest } from "@/lib/http-client";
import { parseWorkspace } from "./workspace-summary";

export interface CreateWorkspace {
  name: string;
  path: string;
  description: string;
}

/** Creates a new workspace without updating an existing path. */
export function createWorkspace(
  data: CreateWorkspace,
  signal?: AbortSignal,
  parentId?: string,
) {
  return httpRequest({
    method: "POST",
    url: parentId
      ? `/workspaces/${encodeURIComponent(parentId)}/children`
      : "/workspaces",
    ...(parentId ? { headers: { "X-ContextDepot-Management": "web" } } : {}),
    data,
    signal,
    parse: parseWorkspace,
  });
}

/**
 * Subtree previews and deletions touch every nested row, so they outlive the default 10 s client limit.
 * The server caps each deletion command at 5 minutes; this limit sits slightly above that.
 */
export const WORKSPACE_DELETION_TIMEOUT_MS = 6 * 60_000;

/** Reads the current scope, including nested spaces and archived items. */
export function previewWorkspaceDeletion(id: string, signal: AbortSignal) {
  return httpRequest({
    url: `/workspaces/${encodeURIComponent(id)}/deletion-preview`,
    headers: { "X-ContextDepot-Management": "web" },
    timeout: WORKSPACE_DELETION_TIMEOUT_MS,
    signal,
    parse(data) {
      const value = responseRecord(data);
      return {
        path: responseText(value.path),
        descendants: responseCount(value.descendants),
        contexts: responseCount(value.contexts),
        documents: responseCount(value.documents),
        revision: responseText(value.revision),
      };
    },
  });
}

/** Removes only the subtree confirmed in the deletion preview. */
export function deleteWorkspace(
  id: string,
  revision: string,
  signal: AbortSignal,
) {
  return httpRequest({
    method: "DELETE",
    url: `/workspaces/${encodeURIComponent(id)}`,
    params: { revision },
    headers: { "X-ContextDepot-Management": "web" },
    timeout: WORKSPACE_DELETION_TIMEOUT_MS,
    signal,
    parse: () => undefined,
  });
}
