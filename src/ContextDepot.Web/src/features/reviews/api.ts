import { httpRequest } from "@/lib/http-client";
import * as parse from "./responses";
import { useTranslation } from "react-i18next";
import type { Messages } from "@/lib/i18n";
import axios from "axios";
import type {
  ReviewRow,
  ReviewDetail,
  ReviewSummary,
  ReviewPage,
  ReviewPreview,
  ReviewResult,
  ReviewReported,
  ReviewBatch,
  ReviewCommand,
} from "./contracts";

export const reports = [
  "factualError",
  "scope",
  "evidenceMismatch",
  "outdated",
  "ownership",
  "language",
];
export const kinds = [
  ...reports,
  "conflict",
  "duplicate",
  "supersedes",
  "refinement",
  "uncertain_relation",
  "recall_incomplete",
];
/** Translate server codes through the existing appearance language. */
export function useReviewText() {
  const { t } = useTranslation();
  return (key: string, params: Record<string, string | number> = {}) =>
    t(("review_" + key) as keyof Messages, { ...params, defaultValue: key });
}
/** Map review failures to localized recovery messages without exposing response bodies. */
export function failure(e: unknown) {
  const status = axios.isAxiosError(e) ? e.response?.status : 0;
  return status === 409
    ? "conflictError"
    : status === 403 || status === 404
      ? "forbidden"
      : status === 400
        ? "invalid"
        : "failure";
}
/** Generate a v4 request ID even on LAN HTTP where randomUUID is unavailable. */
export function reviewRequestId(
  source: Pick<Crypto, "getRandomValues"> = crypto,
) {
  const bytes = source.getRandomValues(new Uint8Array(16));
  bytes[6] = (bytes[6]! & 15) | 64;
  bytes[8] = (bytes[8]! & 63) | 128;
  const hex = Array.from(bytes, (x) => x.toString(16).padStart(2, "0")).join(
    "",
  );
  return [
    hex.slice(0, 8),
    hex.slice(8, 12),
    hex.slice(12, 16),
    hex.slice(16, 20),
    hex.slice(20),
  ].join("-");
}
function request<T>(
  path: string,
  parse: (value: unknown) => T,
  signal?: AbortSignal,
  data?: unknown,
  params?: unknown,
) {
  return httpRequest<T>({
    url: "/contexts/reviews" + path,
    method: data ? "POST" : "GET",
    signal,
    params,
    data,
    headers: data ? { "X-ContextDepot-Management": "web" } : undefined,
    parse,
  });
}
/** Protected requests never put evidence, commands or credentials in the URL. */
export const reviews = {
  summary: (signal: AbortSignal, contextId?: string) =>
    request<ReviewSummary>(
      "/summary",
      parse.parseReviewSummary,
      signal,
      undefined,
      {
        contextId,
        includePreview: !contextId,
      },
    ),
  list: (signal: AbortSignal, params: Record<string, string>) =>
    request<ReviewPage>("", parse.parseReviewPage, signal, undefined, params),
  detail: (id: string, signal: AbortSignal, targetId?: string) =>
    request<ReviewDetail>(
      "/" + encodeURIComponent(id),
      parse.parseReviewDetail,
      signal,
      undefined,
      { targetId },
    ),
  report: (contextId: string, kind: string, relatedContextId?: string) =>
    request<ReviewReported>("/reports", parse.parseReviewReported, undefined, {
      contextId,
      kind,
      relatedContextId,
    }),
  scan: (workspaceId: string, cursor?: string | null) =>
    request<ReviewBatch>("/scans", parse.parseReviewBatch, undefined, {
      workspaceId,
      cursor,
    }),
  preview: (id: string, data: ReviewCommand, signal: AbortSignal) =>
    request<ReviewPreview>(
      "/" + encodeURIComponent(id) + "/preview",
      parse.parseReviewPreview,
      signal,
      data,
    ),
  decide: (id: string, data: ReviewCommand, signal: AbortSignal) =>
    request<ReviewResult>(
      "/" + encodeURIComponent(id) + "/decisions",
      parse.parseReviewResult,
      signal,
      data,
    ),
};
/** Use only the authorized display title or the supplied localized fallback. */
export function title(row: ReviewRow, fallback: string) {
  return row.displayTitle || fallback;
}
/** Fail closed on missing or expired server time, accounting for transit time. */
export function leaseMs(detail: ReviewDetail, elapsed: number) {
  if (detail.evidence.state !== "available") return 30000;
  return (
    Math.max(
      0,
      Math.min(
        30000,
        Date.parse(detail.accessValidUntil ?? "") -
          Date.parse(detail.serverNow),
      ) - elapsed,
    ) || 0
  );
}

/** Match ReviewPolicy.Normalize before requesting a change preview. */
export function sameReviewContent(before: string, after: string) {
  const normalize = (text: string) =>
    text
      .normalize("NFC")
      .replace(/[\p{White_Space}]+/gu, " ")
      .replace(/^ | $/g, "");
  return normalize(before) === normalize(after);
}
