import { httpRequest } from "@/lib/http-client";
import { type KnowledgePreview } from "@/features/knowledge/knowledge-models";

/** Deletes only the precise revision the user reviewed, using trusted Web management access. */
export function deleteKnowledge(
  item: Pick<KnowledgePreview, "id" | "type" | "updatedAt">,
  signal: AbortSignal,
) {
  return httpRequest({
    method: "DELETE",
    url: `/${item.type === "context" ? "contexts" : "documents"}/${encodeURIComponent(item.id)}`,
    params: { expectedUpdatedAt: item.updatedAt },
    headers: { "X-ContextDepot-Management": "web" },
    signal,
    parse: () => undefined,
  });
}

/** Move only the revision shown in the reader. Paths are resolved on the server. */
export function moveKnowledge(
  item: KnowledgePreview,
  workspaceId: string,
  confirmCleanup: boolean,
  signal: AbortSignal,
) {
  return httpRequest({
    method: "POST",
    url: `/${item.type === "context" ? "contexts" : "documents"}/${encodeURIComponent(item.id)}/move`,
    data: {
      workspaceId,
      expectedUpdatedAt: item.updatedAt,
      contentHash: item.contentHash,
      confirmCleanup: item.type === "context" && confirmCleanup,
    },
    headers: { "X-ContextDepot-Management": "web" },
    signal,
    parse: () => undefined,
  });
}

/** Map management error codes to recovery actions without a second preview request. */
export function moveRecovery(code?: string) {
  switch (code) {
    case "ContextNotFound":
    case "DocumentNotFound":
      return "close";
    case "WorkspaceNotFound":
      return "reloadTargets";
    case "KnowledgeMoveDuplicate":
      return "moveContextConflict";
    case "KnowledgeMoveDestinationOccupied":
      return "moveDocumentConflict";
    case "KnowledgeMoveSourceOutOfSync":
      return "moveOutOfSync";
    case "KnowledgeMoveRecoveryPending":
      return "moveIsolated";
    default:
      return "moveFailed";
  }
}
