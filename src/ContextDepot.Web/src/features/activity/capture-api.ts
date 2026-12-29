import { httpRequest } from "@/lib/http-client";
import {
  responseRecord,
  responseText,
  responseDate,
  responseCount,
} from "@/lib/response-values";
import { parsePage } from "./activity-api";
import { activityTimeZone } from "./activity-time";
import type { ActivityDates } from "./activity-query";
import type { ActivitySpanIdentity } from "./activity-identity";

export const resultFilters = [
  "noCreated",
  "hasCreated",
  "hasReused",
  "hasExclusions",
  "unmatched",
  "awaitingWorkspace",
  "waiting",
  "failed",
  "unknown",
] as const;
export type SessionQuery = {
  reason?: string[];
  workspaceId?: string;
  unboundOnly?: boolean;
  dates?: ActivityDates;
  source?: string;
  result?: string;
  accessKeyId?: string;
  page: number;
  pageSize: number;
};
const root = "/activity/capture-sessions";
const headers = { "X-ContextDepot-Management": "web" };

function flag(value: unknown) {
  if (typeof value !== "boolean") throw new Error("Invalid capture flag");
  return value;
}
function text(value: unknown) {
  return value == null ? undefined : responseText(value);
}
function list(value: unknown): unknown[] {
  if (!Array.isArray(value)) throw new Error("Invalid capture list");
  return value;
}
/** Require contiguous candidate indices and recover a shared reason for earlier snapshots. */
function conclusion(value: unknown) {
  const r = responseRecord(value);
  const candidates = list(r.candidates ?? []).map((item, i) => {
    const c = responseRecord(item);
    if (responseCount(c.index) !== i || i > 2)
      throw new Error("Invalid candidate index");
    return {
      index: i,
      outcome: responseText(c.outcome),
      reason: text(c.reason),
    };
  });
  return {
    status: responseText(r.status),
    reason:
      text(r.reason) ??
      (candidates.every((c) => c.reason === candidates[0]?.reason)
        ? candidates[0]?.reason
        : undefined),
    completedAt: r.completedAt ? responseDate(r.completedAt) : undefined,
    createdCount:
      r.createdCount == null ? undefined : responseCount(r.createdCount),
    reusedCount:
      r.reusedCount == null ? undefined : responseCount(r.reusedCount),
    candidates,
  };
}
/** Start the server-granted lifetime before dispatch, including all time in transit. */
export function captureDeadline(
  startedAt: number,
  asOf: string,
  until: string,
) {
  return startedAt + Math.max(0, Date.parse(until) - Date.parse(asOf));
}

/** Allow only the public fields, discarding any unexpected response payload. */
function parseTimeline(value: unknown, startedAt: number, asOf: unknown) {
  const r = responseRecord(value);
  return {
    source: responseText(r.source),
    extractor: text(r.extractor),
    deadline: captureDeadline(
      startedAt,
      responseDate(asOf),
      responseDate(r.until),
    ),
    steps: list(r.steps).map((item) => {
      const step = responseRecord(item);
      return {
        stage: responseText(step.stage),
        state: responseText(step.state),
        reason: text(step.reason),
        at: step.at ? responseDate(step.at) : undefined,
        retryAt: step.retryAt ? responseDate(step.retryAt) : undefined,
        attempts:
          step.attempts == null ? undefined : responseCount(step.attempts, 1),
      };
    }),
  };
}

/** Parse a visible turn with its opaque reference, observed phases and recorded outcome. */
function parseTurn(value: unknown, startedAt: number, asOf: unknown) {
  const r = responseRecord(value);
  return {
    turnRef: responseText(r.turnRef),
    receivedAt: responseDate(r.receivedAt),
    workspaceLabel: text(r.workspaceLabel),
    matched: flag(r.matched),
    matchedReasons: list(r.matched ? (r.matchedReasons ?? []) : []).map(
      responseText,
    ),
    matchedCandidateIndices: list(
      r.matched ? (r.matchedCandidateIndices ?? []) : [],
    ).map((x) => responseCount(x)),
    timeline: r.timeline
      ? parseTimeline(r.timeline, startedAt, asOf)
      : undefined,
    phases: list(r.phases).map(responseText),
    routingState: text(r.routingState),
    workspaceSource: text(r.workspaceSource),
    processingStage: text(r.processingStage),
    nextAttemptAt: r.nextAttemptAt ? responseDate(r.nextAttemptAt) : undefined,
    result: conclusion(r.result),
  };
}
/** Require one status per visible turn and only expose a summary reason for a single turn. */
function parseSession(value: unknown) {
  const r = responseRecord(value);
  const counts = Object.entries(responseRecord(r.statusCounts)).map(
    ([k, v]) => [k, responseCount(v)] as const,
  );
  const total = responseCount(r.turnCount, 1);
  if (counts.reduce((n, [, v]) => n + v, 0) !== total)
    throw new Error("Invalid turn counts");
  return {
    sessionRef: responseText(r.sessionRef),
    matchedTurnCount:
      r.matchedTurnCount == null
        ? undefined
        : responseCount(r.matchedTurnCount),
    focusTurnRef: text(r.focusTurnRef),
    source: responseText(r.source),
    lastTurnAt: responseDate(r.lastTurnAt),
    workspaceLabel: text(r.workspaceLabel),
    workspaceCount: responseCount(r.workspaceCount),
    hasUnbound: flag(r.hasUnbound),
    turnCount: total,
    reason: total === 1 ? text(r.reason) : undefined,
    createdCount: responseCount(r.createdCount),
    reusedCount: responseCount(r.reusedCount),
    exclusionCount: responseCount(r.exclusionCount),
    counts,
  };
}
/** Drop expired navigation and never infer a conclusion from the call outcome. */
export function parseCaptureDetail(value: unknown, startedAt = Date.now()) {
  const r = responseRecord(value);
  const state = responseText(r.state);
  if (
    !["final", "linked", "unavailable", "disabled", "finalizing"].includes(
      state,
    )
  )
    throw new Error("Invalid capture state");
  const visible = state === "final" || state === "linked";
  return {
    state,
    asOf: r.asOf ? responseDate(r.asOf) : undefined,
    result: visible ? conclusion(r.result) : undefined,
    turn: visible && r.turn ? parseTurn(r.turn, startedAt, r.asOf) : undefined,
    sessionRef: visible ? text(r.sessionRef) : undefined,
    turnRef: visible ? text(r.turnRef) : undefined,
  };
}
/** Validate the snapshot independently of call collection availability. */
export function parseCapturePage<T>(
  value: unknown,
  parse: (item: unknown) => T,
) {
  const r = responseRecord(value);
  const enabled = flag(r.enabled);
  return {
    enabled,
    quality: enabled && r.qualityVersion === 1,
    matchedTurnCount:
      r.matchedTurnCount == null
        ? undefined
        : responseCount(r.matchedTurnCount),
    overview:
      enabled && r.qualityVersion === 1 && r.overview
        ? parseOverview(r.overview)
        : undefined,
    asOf: responseDate(r.asOf),
    currentDay: responseText(r.currentDay),
    retentionHours: responseCount(r.retentionHours),
    data: enabled ? parsePage(responseRecord(r.data), parse) : undefined,
    session: enabled && r.session ? parseSession(r.session) : undefined,
    focusIndex: r.focusIndex == null ? undefined : responseCount(r.focusIndex),
  };
}
export type SessionRow = ReturnType<typeof parseSession>;
/** Compare only list facts. Protected references rotate even for unchanged data. */
export function sameSessionTotals(a: SessionRow, b: SessionRow) {
  return (
    a.lastTurnAt === b.lastTurnAt &&
    a.turnCount === b.turnCount &&
    a.createdCount === b.createdCount &&
    a.reusedCount === b.reusedCount &&
    a.exclusionCount === b.exclusionCount &&
    a.matchedTurnCount === b.matchedTurnCount &&
    a.reason === b.reason &&
    a.workspaceCount === b.workspaceCount &&
    a.hasUnbound === b.hasUnbound &&
    a.counts.length === b.counts.length &&
    a.counts.every(([status, count]) =>
      b.counts.some(([key, n]) => key === status && count === n),
    )
  );
}
export type Round = ReturnType<typeof parseTurn>;
/** Query by call identity or send a transient turn locator only in the request body. */
export function captureDetail(
  target: ActivitySpanIdentity | string,
  signal: AbortSignal,
) {
  const startedAt = Date.now();
  return httpRequest({
    ...(typeof target === "string"
      ? {
          url: root + "/turn",
          method: "POST",
          headers,
          data: { turnRef: target },
        }
      : { url: `/agent-calls/${target.traceId}/${target.spanId}/capture` }),
    signal,
    parse: (value) => parseCaptureDetail(value, startedAt),
  });
}
/** Submit local calendar bounds and session-level filters. */
export function captureSessions(
  { dates, ...query }: SessionQuery,
  signal: AbortSignal,
) {
  return httpRequest({
    url: root,
    params: {
      ...dates,
      ...query,
      includeOverview: true,
      timeZone: activityTimeZone(),
    },
    paramsSerializer: { indexes: null },
    signal,
    parse: (v) => parseCapturePage(v, parseSession),
  });
}
/** Resolve a page or the page containing an explicitly linked turn. */
export function captureTurns(
  sessionRef: string,
  focusTurnRef: string | undefined,
  page: number,
  pageSize: number,
  signal: AbortSignal,
) {
  const startedAt = Date.now();
  return httpRequest({
    url: root + "/turns",
    method: "POST",
    headers,
    data: { sessionRef, focusTurnRef, page, pageSize },
    signal,
    parse: (v) =>
      parseCapturePage(v, (item) =>
        parseTurn(item, startedAt, responseRecord(v).asOf),
      ),
  });
}

/** Request evidence only for the open disclosure. Opaque references stay in the POST body. */
export function captureEvidence(
  request: { turnRef: string; index: number } | { targetRef: string },
  signal: AbortSignal,
) {
  const startedAt = Date.now();
  return httpRequest({
    url: root + ("/turn/" + ("targetRef" in request ? "related" : "candidate")),
    method: "POST",
    headers,
    data: request,
    signal,
    parse: (value) => {
      const r = responseRecord(value);
      return {
        deadline: captureDeadline(
          startedAt,
          responseDate(r.asOf),
          responseDate(r.until),
        ),
        review: r.review ? parseReview(r.review, startedAt) : undefined,
        summary: text(r.summary),
        quote: text(r.quote),
        conflicts: list(r.conflicts ?? []).map((x) => responseCount(x)),
        targets: list(r.targets).map((item) => {
          const target = responseRecord(item);
          const updated = flag(target.updated);
          return {
            targetRef: responseText(target.targetRef),
            updated,
            summary: updated ? undefined : text(target.summary),
          };
        }),
      };
    },
  });
}

/** Only read aggregate metadata, never infer counts from the current page. */
function parseOverview(value: unknown) {
  const r = responseRecord(value);
  const metric = (v: unknown, failure = false) => {
    const m = responseRecord(v);
    return {
      turns: responseCount(m.turnCount),
      count: responseCount(failure ? m.sessionCount : m.itemCount),
    };
  };
  const routing = r.routing ? responseRecord(r.routing) : null;
  return {
    routing: routing
      ? {
          eligible: responseCount(routing.eligible),
          first: responseCount(routing.first),
          current: responseCount(routing.current),
          waiting: responseCount(routing.waiting),
          finished: responseCount(routing.finished),
          recovered: responseCount(routing.recovered),
        }
      : null,
    turnCount: responseCount(r.turnCount),
    sessionCount: responseCount(r.sessionCount),
    created: metric(r.created),
    reused: metric(r.reused),
    excluded: metric(r.exclusions),
    failed: metric(r.failures, true),
    reasons: list(r.reasons).map((x) => {
      const reason = responseRecord(x);
      return {
        code: responseText(reason.code),
        count: responseCount(reason.turnCount, 1),
      };
    }),
  };
}
export type QualityPage = Awaited<ReturnType<typeof captureSessions>>;
export const reasonCodes = [
  "skipped.conflict",
  "skipped.supersedes",
  "skipped.refinement",
  "skipped.uncertain_relation",
  "skipped.recall_incomplete",
  "rejected.invalid_evidence",
  "rejected.semantic_mismatch",
  "rejected.insufficient_support",
  "rejected.safety_rejected",
  "turn.empty",
  "turn.noEligible",
  "turn.noMatch",
  "turn.ambiguous",
  "turn.protected",
  "turn.incomplete",
  "turn.retry_exhausted",
  "turn.content_unavailable",
  "turn.invalid_routing_response",
  "turn.invalid_extraction_response",
  "turn.invalid_verification_response",
  "turn.chat_unavailable",
  "turn.routing_timeout",
  "turn.routing_provider_rejected",
  "turn.routing_unavailable",
  "turn.knowledge_changed",
];
/** Only expose operations backed by a server-issued reference. */
function parseReview(value: unknown, startedAt: number) {
  const r = responseRecord(value);
  return {
    state: responseText(r.state),
    status: text(r.status),
    deadline:
      r.until && r.asOf
        ? captureDeadline(
            startedAt,
            responseDate(r.asOf),
            responseDate(r.until),
          )
        : undefined,
    reviewRef: text(r.reviewRef),
    requestRef: text(r.requestRef),
    requestId: text(r.requestId),
    indices: list(r.candidateIndices ?? []).map((x) => responseCount(x) + 1),
    remind: r.snoozedUntil ? responseDate(r.snoozedUntil) : undefined,
  };
}
export type CandidateReview = ReturnType<typeof parseReview>;
/** Confirm a candidate group or authorize navigation to the existing review. */
export function captureReview(review: CandidateReview, signal: AbortSignal) {
  const startedAt = Date.now();
  const resolve = review.state === "linked";
  return httpRequest({
    url: "/contexts/reviews/" + (resolve ? "resolve-capture" : "from-capture"),
    method: "POST",
    headers,
    signal,
    data: resolve
      ? { reviewRef: review.reviewRef }
      : { requestRef: review.requestRef, requestId: review.requestId },
    parse: (value) => {
      const r = responseRecord(value);
      return {
        outcome: responseText(r.outcome),
        issueId: resolve ? responseText(r.issueId) : undefined,
        review: resolve ? undefined : parseReview(r.review, startedAt),
      };
    },
  });
}

/** Inspect or apply a single versioned workspace decision. Never put references in URLs. */
export function recoverWorkspace(
  turnRef: string,
  signal: AbortSignal,
  operation?: {
    action: "assign" | "retry" | "ignore";
    confirmation: string;
    requestId: string;
    workspaceId?: string;
  },
) {
  const startedAt = Date.now();
  return httpRequest({
    url: root + "/turn/workspace",
    method: "POST",
    headers,
    signal,
    data: { turnRef, ...(operation ?? { action: "inspect" }) },
    parse: (value) => {
      const r = responseRecord(value);
      const status = responseText(r.status);
      if (operation) {
        if (status !== (operation.action === "ignore" ? "ignored" : "accepted"))
          throw new Error("Unavailable");
        return null;
      }
      const until = responseDate(r.until);
      const ticketUntil = responseDate(r.ticketUntil);
      if (status !== "waiting" || Date.parse(ticketUntil) > Date.parse(until))
        throw new Error("Invalid recovery ticket");
      return {
        topic: text(r.topic),
        suggestedWorkspaceId: text(r.suggestedWorkspaceId),
        confirmation: responseText(r.confirmation),
        until,
        ticketUntil,
        deadline:
          r.asOf == null
            ? Date.parse(ticketUntil)
            : captureDeadline(startedAt, responseDate(r.asOf), ticketUntil),
        reason:
          r.reason === "no_subject" || r.reason === "no_candidates"
            ? r.reason
            : undefined,
        ambiguous: flag(r.ambiguous),
        canRetry: flag(r.canRetry),
        choices: Object.entries(responseRecord(r.choices)).map(
          ([value, path]) => ({ value, label: responseText(path) }),
        ),
      };
    },
  });
}
