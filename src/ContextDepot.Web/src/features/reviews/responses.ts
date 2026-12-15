import type {
  ReviewBatch,
  ReviewCandidate,
  ReviewCount,
  ReviewDetail,
  ReviewEvidence,
  ReviewOption,
  ReviewPage,
  ReviewPreview,
  ReviewRecord,
  ReviewReported,
  ReviewResult,
  ReviewRow,
  ReviewSummary,
} from "./contracts";
import {
  responseRecord,
  responseDate,
  responseText,
  responseCount,
} from "@/lib/response-values";
function boolean(value: unknown) {
  if (typeof value !== "boolean") throw Error("review.invalid");
  return value;
}
function list<T>(value: unknown, parse: (x: unknown) => T): T[] {
  if (!Array.isArray(value)) throw Error("review.invalid");
  return value.map(parse);
}
/** Validate the ReviewBatch response before exposing it to the UI. */
export function parseReviewBatch(value: unknown): ReviewBatch {
  const x = responseRecord(value);
  return {
    examined: responseCount(x.examined),
    created: responseCount(x.created),
    existing: responseCount(x.existing),
    truncated: boolean(x.truncated),
    nextCursor: x.nextCursor == null ? null : responseText(x.nextCursor),
  };
}
function parseReviewCandidate(value: unknown): ReviewCandidate {
  const x = responseRecord(value);
  return {
    index: responseCount(x.index),
    summary: responseText(x.summary),
    key: responseText(x.key),
    kind: responseText(x.kind),
    fragments: list(x.fragments, responseText),
  };
}
function parseReviewCount(value: unknown): ReviewCount {
  const x = responseRecord(value);
  return {
    workspaceId: responseText(x.workspaceId),
    openCount: responseCount(x.openCount),
  };
}
/** Validate the ReviewDetail response before exposing it to the UI. */
export function parseReviewDetail(value: unknown): ReviewDetail {
  const x = responseRecord(value);
  return {
    issue: parseReviewRow(x.issue),
    ...(x.timeoutChange == null
      ? {}
      : { timeoutChange: responseText(x.timeoutChange) }),
    reason: responseText(x.reason),
    targets: list(x.targets, parseReviewRecord),
    evidence: parseReviewEvidence(x.evidence),
    allowedActions: list(x.allowedActions, parseReviewOption),
    history: list(x.history, parseReviewResult),
    comparisonStatus: responseText(x.comparisonStatus),
    requiresTargetConfirmation: boolean(x.requiresTargetConfirmation),
    conflictOrigin:
      x.conflictOrigin == null ? null : responseText(x.conflictOrigin),
    obsoleteReason:
      x.obsoleteReason == null ? null : responseText(x.obsoleteReason),
    targetToken: x.targetToken == null ? null : responseText(x.targetToken),
    serverNow: responseDate(x.serverNow),
    accessValidUntil:
      x.accessValidUntil == null ? null : responseDate(x.accessValidUntil),
  };
}
function parseReviewEvidence(value: unknown): ReviewEvidence {
  const x = responseRecord(value);
  return {
    state: responseText(x.state),
    candidates: list(x.candidates, parseReviewCandidate),
    expiresAt: x.expiresAt == null ? null : responseDate(x.expiresAt),
  };
}
function parseReviewOption(value: unknown): ReviewOption {
  const x = responseRecord(value);
  return {
    name: responseText(x.name),
    enabled: boolean(x.enabled),
    reason: x.reason == null ? null : responseText(x.reason),
  };
}
/** Validate the ReviewPage response before exposing it to the UI. */
export function parseReviewPage(value: unknown): ReviewPage {
  const x = responseRecord(value);
  return {
    items: list(x.items, parseReviewRow),
    nextCursor: x.nextCursor == null ? null : responseText(x.nextCursor),
  };
}
/** Validate the ReviewPreview response before exposing it to the UI. */
export function parseReviewPreview(value: unknown): ReviewPreview {
  const x = responseRecord(value);
  return {
    previewToken: responseText(x.previewToken),
    expiresAt: responseDate(x.expiresAt),
    before: x.before == null ? null : responseText(x.before),
    after: x.after == null ? null : responseText(x.after),
    retained: list(x.retained, responseText),
    retrievalImpact: responseText(x.retrievalImpact),
    status: responseText(x.status),
    remindAt: x.remindAt == null ? null : responseDate(x.remindAt),
    serverNow: responseDate(x.serverNow),
    accessValidUntil:
      x.accessValidUntil == null ? null : responseDate(x.accessValidUntil),
  };
}
function parseReviewRecord(value: unknown): ReviewRecord {
  const x = responseRecord(value);
  return {
    id: responseText(x.id),
    title: x.title == null ? null : responseText(x.title),
    content: responseText(x.content),
    kind: responseText(x.kind),
    key: x.key == null ? null : responseText(x.key),
    validFrom: x.validFrom == null ? null : responseDate(x.validFrom),
    validUntil: x.validUntil == null ? null : responseDate(x.validUntil),
    expiresAt: x.expiresAt == null ? null : responseDate(x.expiresAt),
    status: responseText(x.status),
    retrievalEligible: boolean(x.retrievalEligible),
    matchReason: responseText(x.matchReason),
  };
}
/** Validate the ReviewReported response before exposing it to the UI. */
export function parseReviewReported(value: unknown): ReviewReported {
  const x = responseRecord(value);
  return {
    id: responseText(x.id),
    status: responseText(x.status),
    created: boolean(x.created),
  };
}
/** Validate the ReviewResult response before exposing it to the UI. */
export function parseReviewResult(value: unknown): ReviewResult {
  const x = responseRecord(value);
  return {
    requestId: responseText(x.requestId),
    id: responseText(x.id),
    status: responseText(x.status),
    version: responseCount(x.version),
    action: responseText(x.action),
    actedAt: responseDate(x.actedAt),
    targetId: x.targetId == null ? null : responseText(x.targetId),
    resultContextId:
      x.resultContextId == null ? null : responseText(x.resultContextId),
    remindAt: x.remindAt == null ? null : responseDate(x.remindAt),
  };
}
function parseReviewRow(value: unknown): ReviewRow {
  const x = responseRecord(value);
  return {
    id: responseText(x.id),
    version: responseCount(x.version),
    workspaceId: responseText(x.workspaceId),
    workspaceName: responseText(x.workspaceName),
    displayTitle: responseText(x.displayTitle),
    targetCount: responseCount(x.targetCount),
    kind: responseText(x.kind),
    priority: responseText(x.priority),
    status: responseText(x.status),
    source: responseText(x.source),
    createdAt: responseDate(x.createdAt),
    remindAt: x.remindAt == null ? null : responseDate(x.remindAt),
    evidenceExpiresAt:
      x.evidenceExpiresAt == null ? null : responseDate(x.evidenceExpiresAt),
  };
}
/** Validate the ReviewSummary response before exposing it to the UI. */
export function parseReviewSummary(value: unknown): ReviewSummary {
  const x = responseRecord(value);
  return {
    openCount: responseCount(x.openCount),
    highPriorityCount: responseCount(x.highPriorityCount),
    expiringWithin24hCount: responseCount(x.expiringWithin24hCount),
    previewItems: list(x.previewItems, parseReviewRow),
    workspaces: list(x.workspaces, parseReviewCount),
  };
}
