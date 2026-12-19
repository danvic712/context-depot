import { knowledgeKey } from "./knowledge-models";
import {
  responseRecord as record,
  responseText as text,
  responseDate as date,
} from "@/lib/response-values";
import type {
  KnowledgeType,
  ContextKind,
  KnowledgePreview,
} from "./knowledge-models";
import { httpRequest } from "@/lib/http-client";
import { parseKnowledge } from "./knowledge-summary";

const kinds = [
  "key",
  "title",
  "document_path",
  "content",
  "environment",
  "semantic",
] as const;
type ReasonKind = (typeof kinds)[number];
/** Ignore unknown signals and never display free-form explanations from the service. */
function reasons(value: unknown) {
  if (!Array.isArray(value)) return undefined;
  return value
    .flatMap((item: unknown) => {
      if (!item || typeof item !== "object" || !("kind" in item)) return [];
      const kind = kinds.find((k) => k === item.kind);
      if (!kind) return [];
      const text =
        "text" in item &&
        typeof item.text === "string" &&
        item.text.length <= 32
          ? item.text
          : undefined;
      return [{ kind, text }];
    })
    .slice(0, 2);
}
export interface SearchHit {
  contentHash?: string;
  matchReasons?: { kind: ReasonKind; text?: string }[];
  id: string;
  type: KnowledgeType;
  title: string;
  workspace: string;
  excerpt: string;
  kind: string;
  updatedAt?: string;
}
export interface SearchResponse {
  items: SearchHit[];
  degraded: boolean;
  limit: number;
}
export interface SearchWorkspace {
  id: string;
  name: string;
  path: string;
}
function rows(value: unknown): unknown[] {
  if (!Array.isArray(value)) throw new Error("search.invalid_response");
  return value;
}
export function parseSearch(data: unknown): SearchResponse {
  const value = record(data);
  if (
    typeof value.degraded !== "boolean" ||
    !Number.isInteger(value.limit) ||
    (value.limit as number) < 1 ||
    (value.limit as number) > 50
  )
    throw new Error("search.invalid_response");
  const items = rows(value.items).map((row): SearchHit => {
    const item = record(row);
    if (item.type !== "context" && item.type !== "document")
      throw new Error("search.invalid_response");
    return {
      id: text(item.id),
      type: item.type,
      title: text(item.title),
      workspace: text(item.workspace),
      excerpt: text(item.excerpt),
      ...(item.contentHash == null
        ? {}
        : { contentHash: text(item.contentHash) }),
      kind: text(item.kind),
      ...(item.matchReasons
        ? { matchReasons: reasons(item.matchReasons) }
        : {}),
    };
  });
  // A document can match several chunks. Keep one result per resource, preserving relevance order.
  const unique = new Map<string, SearchHit>();
  for (const item of items)
    if (!unique.has(knowledgeKey(item))) unique.set(knowledgeKey(item), item);
  return {
    items: [...unique.values()],
    degraded: value.degraded,
    limit: value.limit as number,
  };
}
export function parsePreview(data: unknown): KnowledgePreview {
  const item = record(data);
  if (item.type !== "context" && item.type !== "document")
    throw new Error("search.invalid_response");
  const updatedAt = text(item.updatedAt);
  if (!Number.isFinite(Date.parse(updatedAt)))
    throw new Error("search.invalid_response");
  return {
    ...(item.canMove === true ? { canMove: true } : {}),
    id: text(item.id),
    type: item.type,
    title: text(item.title),
    workspace: text(item.workspace),
    content: text(item.content),
    ...(item.contentHash == null
      ? {}
      : { contentHash: text(item.contentHash) }),
    workspaceName:
      item.workspaceName == null ? undefined : text(item.workspaceName),
    updatedAt,
  };
}
export function searchKnowledge(
  query: string,
  workspace: string | undefined,
  signal?: AbortSignal,
  kind?: ContextKind,
) {
  return httpRequest({
    method: "GET",
    url: "/knowledge/search",
    params: { query, workspace, kind },
    signal,
    parse: parseSearch,
  });
}

export const recentKnowledgeLimit = 20;
export function parseRecentKnowledge(data: unknown): SearchResponse {
  const value = record(data);
  date(value.asOf);
  if (typeof value.hasMore !== "boolean")
    throw new Error("search.invalid_response");
  const items = rows(value.items).map((row): SearchHit => {
    const item = parseKnowledge(row);
    return {
      id: item.id,
      type: item.type,
      title: item.title,
      workspace: item.workspace.path,
      kind: item.kind ?? "",
      excerpt: "",
      updatedAt: item.updatedAt,
    };
  });
  if (items.length > recentKnowledgeLimit)
    throw new Error("search.invalid_response");
  return { items, degraded: false, limit: recentKnowledgeLimit };
}
export function getRecentKnowledge(
  workspace?: string,
  type?: string,
  kind?: ContextKind,
  signal?: AbortSignal,
) {
  return httpRequest({
    method: "GET",
    url: "/knowledge/recent",
    params: { workspace, type, kind, limit: recentKnowledgeLimit },
    signal,
    parse: parseRecentKnowledge,
  });
}
export function getSearchWorkspaces(signal?: AbortSignal) {
  return httpRequest({
    method: "GET",
    url: "/knowledge/workspaces",
    signal,
    parse: (data) =>
      rows(data).map((row): SearchWorkspace => {
        const item = record(row);
        const name = text(item.name).trim();
        if (!name) throw new Error("search.invalid_response");
        return { id: text(item.id), name, path: text(item.path) };
      }),
  });
}
export function getKnowledgePreview(
  item: Pick<SearchHit, "id" | "type">,
  signal?: AbortSignal,
  spaceId?: string,
) {
  return httpRequest({
    method: "GET",
    url: spaceId
      ? `/workspaces/${encodeURIComponent(spaceId)}/knowledge/${item.type}/${encodeURIComponent(item.id)}`
      : `/knowledge/${item.type}/${encodeURIComponent(item.id)}`,
    signal,
    parse: (data) => {
      const detail = parsePreview(data);
      if (
        detail.type !== item.type ||
        detail.id.toLowerCase() !== item.id.toLowerCase()
      )
        throw new Error("search.invalid_response");
      return detail;
    },
  });
}
