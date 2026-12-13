import { type KnowledgeType } from "@/features/knowledge/knowledge-models";

export function knowledgePath(
  type: KnowledgeType,
  id: string,
  spaceId?: string,
) {
  // Contexts open in the shared reader. Modified clicks fall back to the owning space.
  if (type === "context")
    return spaceId ? spaceContentsPath(spaceId) : "/search";
  const base = spaceId
    ? `/spaces/${encodeURIComponent(spaceId)}`
    : "/knowledge";
  return `${base}/documents/${encodeURIComponent(id)}`;
}

export function spaceContentsPath(spaceId: string, archived = false) {
  return `/spaces/${encodeURIComponent(spaceId)}${archived ? "/archived" : ""}`;
}
